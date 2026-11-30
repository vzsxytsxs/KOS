using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosBuilder.Core;

public enum CheckStatus { Ok, Warn, Fail, Skip }

/// <summary>One preflight check: the engine's id (admin, dism, oscdimg, base, "space D:\", boot-2023, image, plus the builder's own "windows").</summary>
public sealed record PreflightCheck(string Id, CheckStatus Status, string Detail)
{
    public string Label => Id switch
    {
        "admin" => Txt.BuilderCheckAdmin,
        "dism" => Txt.BuilderCheckDism,
        "oscdimg" => Txt.BuilderCheckOscdimg,
        "base" => Txt.BuilderCheckBase,
        "boot-2023" => Txt.BuilderCheckBoot2023,
        "mount" => Txt.BuilderCheckMount,
        "image" => Txt.BuilderCheckImage,
        "windows" => Txt.BuilderCheckWindows,
        "preflight" => Txt.BuilderCheckPreflight,
        "paths" => Txt.BuilderCheckPaths,
        _ when Id.StartsWith("space ", StringComparison.Ordinal) => Txt.BuilderCheckSpace(Id[6..]),
        _ => Id,
    };
}

/// <summary>What preflight.ps1 found, plus the version gate: a build fails when any check failed.</summary>
public sealed record PreflightReport(IReadOnlyList<PreflightCheck> Checks, string? Build, string? Edition)
{
    public bool Failed => Checks.Any(c => c.Status == CheckStatus.Fail);
    /// <summary>The image's build is in data\validated-windows-builds.json; when not, building it needs a typed confirmation.</summary>
    public ValidatedBuild? Validated { get; init; }

    /// <summary>The engine's JSON. A status the builder doesn't know counts as a failure, never as a pass.</summary>
    internal static PreflightReport Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var checks = root.GetProperty("checks").EnumerateArray().Select(c => new PreflightCheck(
            c.GetProperty("id").GetString() ?? "",
            c.GetProperty("status").GetString() switch { "ok" => CheckStatus.Ok, "warn" => CheckStatus.Warn, "skip" => CheckStatus.Skip, _ => CheckStatus.Fail },
            c.TryGetProperty("detail", out var d) ? d.GetString() ?? "" : "")).ToList();
        string? Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new PreflightReport(checks, Text("build"), Text("edition"));
    }

    /// <summary>Adds the version gate as a check: verified (ok), not verified (warn: building it asks for a typed confirmation), or unknown when the image wasn't read.</summary>
    internal PreflightReport WithGate(IReadOnlyList<ValidatedBuild>? list = null)
    {
        if (Build is null) return this;
        var found = WindowsBuilds.Find(Build, list);
        var gate = found is not null
            ? new PreflightCheck("windows", CheckStatus.Ok, Txt.BuilderWindowsVerified(Build, found.Name, found.Verified))
            : new PreflightCheck("windows", CheckStatus.Warn, Txt.BuilderWindowsNotVerified(Build));
        return this with { Checks = [.. Checks, gate], Validated = found };
    }

    static PreflightReport Broken(string why) => new([new PreflightCheck("preflight", CheckStatus.Fail, why)], null, null);

    /// <summary>Runs preflight.ps1 (it only reads) and returns its checks with the version gate.</summary>
    public static async Task<PreflightReport> RunAsync(Engine engine, BuildPaths paths, IScriptRunner runner, CancellationToken ct = default)
    {
        if (paths.Problem() is { } problem) return new([new PreflightCheck("paths", CheckStatus.Fail, problem)], null, null);
        var file = Path.Combine(Path.GetTempPath(), $"kos-preflight-{Guid.NewGuid():N}.json");
        try
        {
            var result = await runner.RunAsync(engine.PreflightScript,
                ["-IsoDir", paths.IsoDir, "-MountDir", paths.MountDir, "-OutIso", paths.OutIso, "-ResultFile", file],
                null, TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
            if (result.TimedOut) return Broken(Txt.BuilderPreflightTimedOut);
            if (!File.Exists(file)) return Broken(Txt.BuilderPreflightNoResult(result.ExitCode, LastLines(result.Output)));
            try { return Parse(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false)).WithGate(); }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return Broken(Txt.BuilderPreflightUnreadable(e.Message)); }
        }
        finally
        {
            try { File.Delete(file); }
            catch (IOException) { /* a temp file left behind is harmless; the next run uses a new name */ }
        }
    }

    static string LastLines(string output) => string.Join(" ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));
}
