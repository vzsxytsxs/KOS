using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosBuilder.Core;

/// <summary>What prepare-base.ps1 did with an ISO file: its SHA-256 and the base folder it filled, or why it didn't.</summary>
/// <summary>A base folder made from an ISO file (with that file's SHA-256) or from a Microsoft ESD (with the build it holds).</summary>
public sealed record BaseIsoResult(string? Sha256, string? Destination, int Files, string? Error)
{
    public string? Build { get; init; }
    public bool Succeeded => Error is null && Destination is not null;
}

/// <summary>A base ISO folder made from a Windows ISO the user already has (the engine's prepare-base.ps1 does the work).</summary>
public static class BaseIso
{
    /// <summary>Why this ISO and destination can't be used, before anything runs; null when they can.</summary>
    public static string? Problem(string iso, string destination)
    {
        foreach (var (label, value) in new[] { (Txt.BuilderIsoFile, iso), (Txt.BuilderBaseDestination, destination) })
        {
            if (string.IsNullOrWhiteSpace(value)) return Txt.BuilderPathEmpty(label);
            if (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || value.Contains('"') || value.IndexOf('*') >= 0 || value.IndexOf('?') >= 0
                || !Path.IsPathFullyQualified(value)) return Txt.BuilderPathInvalid(label, value);
        }
        if (!iso.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)) return Txt.BuilderNotAnIso(iso);
        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any()) return Txt.BuilderBaseNotEmpty(destination);
        return null;
    }

    /// <summary>Why a new base folder can't be made here (empty, not a full path, not empty on disk); null when it can.</summary>
    public static string? DestinationProblem(string destination)
    {
        if (string.IsNullOrWhiteSpace(destination)) return Txt.BuilderPathEmpty(Txt.BuilderBaseDestination);
        if (destination.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || destination.Contains('"') || destination.IndexOf('*') >= 0 || destination.IndexOf('?') >= 0
            || !Path.IsPathFullyQualified(destination) || Path.GetDirectoryName(Path.GetFullPath(destination)) is null)
            return Txt.BuilderPathInvalid(Txt.BuilderBaseDestination, destination);
        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any()) return Txt.BuilderBaseNotEmpty(destination);
        return null;
    }

    /// <summary>A base folder from a Media Creation Tool ESD (already checked against its catalog SHA-256): the engine's esd-to-base.ps1.</summary>
    public static async Task<BaseIsoResult> FromEsdAsync(Engine engine, string esd, string destination, IScriptRunner runner, CancellationToken ct = default)
    {
        if (DestinationProblem(destination) is { } problem) return new(null, null, 0, problem);
        var file = Path.Combine(Path.GetTempPath(), $"kos-esd-{Guid.NewGuid():N}.json");
        try
        {
            var r = await runner.RunAsync(engine.EsdToBaseScript, ["-Esd", esd, "-Destination", destination, "-ResultFile", file], null, TimeSpan.FromHours(2), ct).ConfigureAwait(false);
            if (r.TimedOut) return new(null, null, 0, Txt.BuilderPrepareTimedOut);
            if (!File.Exists(file)) return new(null, null, 0, Txt.BuilderPreflightNoResult(r.ExitCode, r.Output.Trim()));
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
            string? S(string n) => doc.RootElement.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var error = S("error") ?? (r.ExitCode == 0 ? null : Txt.BuilderPreflightNoResult(r.ExitCode, ""));
            // The ESD's SHA-256 was checked against Microsoft's catalog before it got here.
            return error is null && S("destination") is { } d ? new(null, d, 0, null) { Build = S("build") } : new(null, null, 0, error ?? Txt.BuilderPreflightUnreadable("no destination"));
        }
        catch (JsonException e) { return new(null, null, 0, Txt.BuilderPreflightUnreadable(e.Message)); }
        finally
        {
            try { File.Delete(file); }
            catch (IOException) { /* a temp file left behind is harmless; the next run uses a new name */ }
        }
    }

    internal static BaseIsoResult Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new BaseIsoResult(S("sha256"), S("destination"), r.TryGetProperty("files", out var f) && f.TryGetInt32(out var n) ? n : 0, S("error"));
    }

    public static async Task<BaseIsoResult> PrepareAsync(Engine engine, string iso, string destination, IScriptRunner runner, Action<string>? onLine = null, CancellationToken ct = default)
    {
        if (Problem(iso, destination) is { } problem) return new(null, null, 0, problem);
        var file = Path.Combine(Path.GetTempPath(), $"kos-base-{Guid.NewGuid():N}.json");
        try
        {
            // Hashing and copying a 7 GB ISO takes minutes, more on a slow disk.
            var r = await runner.RunAsync(engine.PrepareBaseScript, ["-Iso", iso, "-Destination", destination, "-ResultFile", file], onLine, TimeSpan.FromHours(1), ct).ConfigureAwait(false);
            if (r.TimedOut) return new(null, null, 0, Txt.BuilderPrepareTimedOut);
            if (!File.Exists(file)) return new(null, null, 0, Txt.BuilderPreflightNoResult(r.ExitCode, r.Output.Trim()));
            try
            {
                var result = Parse(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
                // A result that says it worked while the script failed, or without the ISO's hash, is not believed.
                if (r.ExitCode != 0 && result.Error is null) return result with { Error = Txt.BuilderPreflightNoResult(r.ExitCode, "") };
                if (result.Error is null && result.Sha256 is not { Length: 64 }) return result with { Error = Txt.BuilderPreflightUnreadable("no SHA-256") };
                return result;
            }
            catch (JsonException e) { return new(null, null, 0, Txt.BuilderPreflightUnreadable(e.Message)); }
        }
        finally
        {
            try { File.Delete(file); }
            catch (IOException) { /* a temp file left behind is harmless; the next run uses a new name */ }
        }
    }
}
