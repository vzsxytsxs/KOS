using System.Text.Json;
using System.Text.Json.Serialization;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Latency;

/// <summary>
/// An A/B session of a tweak that needs a restart: the "before" runs are done and the option applied; the "after" runs wait for
/// Windows to restart. Saved in the Toolbox's data folder so that the Toolbox, reopened after the restart, can finish it. Before is
/// what the tweak read before the apply (a label: it may match no option). A file that can't be read, from another version or with
/// values out of range is never trusted: <see cref="Load"/> says why and the session can only be discarded.
/// </summary>
public sealed record AbPending(int Version, string TweakId, string Option, string OptionLabel, string Before, string Source, string? Program,
    int Seconds, int Runs, DateTime AppliedUtc, Dictionary<string, List<double>> BaseRuns, long? AppliedBootId = null)
{
    public const int CurrentVersion = 1;
    public static string FilePath => System.IO.Path.Combine(AppPaths.DataRoot, "ab-pending.json");

    // the DPC source writes NaN for a run that saw no driver: JSON has no NaN, so it is written as the string "NaN"
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    /// <summary>
    /// Windows hasn't restarted since the option was applied. Fails closed: a restart needs both the boot time after the apply (the rule
    /// of the Toolbox's pending restarts; uptime keeps running through a Fast Startup shutdown, which applies no BCD change) and, when it
    /// was readable then and now, another Windows boot counter (a clock set forward can't fake a restart).
    /// </summary>
    public bool WaitsForRestart(DateTime bootUtc, DateTime nowUtc, long? bootId = null) =>
        PendingRebootStore.IsPending(AppliedUtc, bootUtc, nowUtc) || (AppliedBootId is { } applied && bootId == applied);

    /// <summary>Windows' boot counter (incremented at every boot), or null when it can't be read.</summary>
    public static long? CurrentBootId()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters");
            return key?.GetValue("BootId") is int id ? id : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The "before" runs by metric (the keys were checked by <see cref="Load"/>).</summary>
    public Dictionary<AbMetric, List<double>> BaseRunsByMetric() => BaseRuns.ToDictionary(kv => AbTest.MetricsByKey[kv.Key], kv => kv.Value);

    public static AbPending Create(string tweakId, string option, string optionLabel, string before, string source, string? program, int seconds, int runs,
        DateTime appliedUtc, IReadOnlyDictionary<AbMetric, List<double>> baseRuns, long? bootId = null) =>
        new(CurrentVersion, tweakId, option, optionLabel, before, source, program, seconds, runs, appliedUtc, baseRuns.ToDictionary(kv => kv.Key.Key, kv => kv.Value), bootId);

    /// <summary>Saves to <paramref name="path"/> (the data folder's file by default; tests give their own).</summary>
    public void Save(string? path = null) => JsonFile.Save(path ?? FilePath, this, Options);

    public static void Delete(string? path = null)
    {
        try { File.Delete(path ?? FilePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"A/B: the saved session couldn't be deleted: {ex.Message}"); }
    }

    /// <summary>The saved session (null when there is none), or why it can't be used.</summary>
    public static (AbPending? Session, string? Problem) Load(string? path = null)
    {
        path ??= FilePath;
        string text;
        try
        {
            if (!File.Exists(path)) return (null, null);
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, Txt.AbPendingUnreadable(ex.Message)); }
        AbPending? p;
        try
        {
            // the version is read first: a file from another version may not even have this shape
            using (var doc = JsonDocument.Parse(text))
                if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty(nameof(Version), out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != CurrentVersion)
                    return (null, Txt.AbPendingOtherVersion);
            p = JsonSerializer.Deserialize<AbPending>(text, Options);
        }
        catch (JsonException ex) { return (null, Txt.AbPendingUnreadable(ex.Message)); }
        return p is null ? (null, Txt.AbPendingUnreadable("empty")) : p.Problem() is { } problem ? (null, Txt.AbPendingUnreadable(problem)) : (p, null);
    }

    /// <summary>What's wrong with a session read from disk, or null.</summary>
    string? Problem()
    {
        if (string.IsNullOrEmpty(TweakId) || string.IsNullOrEmpty(Option) || OptionLabel is null || Before is null) return "no tweak or option";
        // no apply time, or one from the future (the clock was ahead and set back since, or an edited file), would read as "restarted" at once
        // and in UTC, as the Toolbox writes it ("Z"): an offset would be read as local time and compared with UTC boot times
        if (AppliedUtc == default || AppliedUtc.Kind != DateTimeKind.Utc || AppliedUtc > DateTime.UtcNow.AddMinutes(2)) return "apply time not valid";
        if (Source is not ("timer" or "frames" or "dpc" or "wake")) return "unknown measurement";
        if (Source == "frames" && (string.IsNullOrEmpty(Program) || !FrameCapture.ValidProgram(Program))) return "no valid program";
        if (Seconds is < 1 or > 600) return "run length out of range";
        if (Runs is < AbSession.MinRuns or > AbSession.MaxRuns) return "number of runs out of range";
        if (BaseRuns is null || BaseRuns.Count == 0) return "no runs before";
        foreach (var (key, values) in BaseRuns)
        {
            if (!AbTest.MetricsByKey.ContainsKey(key)) return $"unknown metric {key}";
            if (values is null || values.Count != Runs) return $"{key}: {values?.Count ?? 0} values for {Runs} runs";
        }
        return null;
    }
}
