using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>
/// The Governor section of a .kosprofile: every profile as the Governor's own export writes one (with the masks its rules use), and
/// on import each added the way the Governor's own import adds one (<see cref="ConfigStore.Import"/>: masks merged, the name made
/// unique, the whole configuration validated against this PC's processors). Programs a profile would open (On enable / On disable,
/// and opening them on automatic gamemode) are left out: a profile from a file never starts programs. Rules that end or pause
/// programs are kept and listed in the preview. Hotkeys, the game list and the other settings stay this PC's.
/// </summary>
public static class ProfileTransfer
{
    /// <summary>One profile of the file: the name it gets here, what it holds, what was left out, or why it can't be added.</summary>
    public sealed record Item(string Name, int Rules, int Masks, IReadOnlyList<string> EndsOrPauses, IReadOnlyList<string> DroppedPrograms, string? Problem)
    {
        /// <summary>What the profile changes in Windows while gamemode is on (only when it is the active profile).</summary>
        public IReadOnlyList<string> SystemChanges { get; init; } = [];
    }

    public static List<string> ExportAll(GovernorConfig config) => config.Profiles.Select(p => ConfigStore.Export(config, p)).ToList();

    /// <summary>The configuration with the file's profiles added (a copy: <paramref name="current"/> isn't changed) and one item per profile.</summary>
    public static (GovernorConfig Result, List<Item> Items) Plan(GovernorConfig current, IEnumerable<string> profiles)
    {
        var result = Clone(current);
        var items = new List<Item>();
        foreach (var json in profiles)
        {
            ConfigStore.ProfileFile? file;
            try { file = JsonSerializer.Deserialize(json, GovernorJson.Default.ProfileFile); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException) { items.Add(new("?", 0, 0, [], [], ex.Message)); continue; }
            if (file?.Profile is not { } p) { items.Add(new("?", 0, 0, [], [], Txt.ProfileGovernorEmpty)); continue; }
            var name = string.IsNullOrWhiteSpace(p.Name) ? "?" : p.Name.Trim();
            if (NullPart(file) is { } part) { items.Add(new(name, 0, 0, [], [], Txt.ProfileGovernorNull(part))); continue; }
            var dropped = p.OnEnable.Start.Concat(p.OnDisable.Start).Select(s => Path.GetFileName(s.Path ?? "")).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (p.System.RtssKeepRunning) dropped.Add("RTSS");
            p.OnEnable.Start.Clear();
            p.OnDisable.Start.Clear();
            p.AutoOpensPrograms = false;
            p.System.RtssKeepRunning = false; // it starts RTSS: a profile from a file never starts programs
            var ends = Validation.AllRules(p).OfType<ProcessRule>().Where(r => r.Action is RuleAction.Terminate or RuleAction.Suspend)
                .Select(r => r.Exe).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            try
            {
                // on a copy: whatever fails, result keeps only the profiles that were added whole
                var trial = Clone(result);
                var added = ConfigStore.Import(trial, JsonSerializer.Serialize(file, GovernorJson.Default.ProfileFile));
                result = trial;
                items.Add(new(added.Name, p.Rules.Count + p.OnEnable.Rules.Count + p.OnDisable.Rules.Count, file.Masks.Count, ends, dropped, null) { SystemChanges = SystemChanges(p) });
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException) { items.Add(new(name, 0, 0, ends, dropped, ex.Message)); }
        }
        return (result, items);
    }

    /// <summary>
    /// The first part of a profile from a file that is null where the Governor's types expect a value (JSON allows null anywhere; the
    /// types say non-null), or null. Every non-nullable reference that import and validation read is checked here (the profile's name
    /// and the Start entries' paths are read null-safe, and Start is cleared anyway).
    /// </summary>
    internal static string? NullPart(ConfigStore.ProfileFile file)
    {
        var p = file.Profile!;
        if (file.Masks is null || file.Masks.Any(m => m is null || m.Name is null || m.Cpus is null)) return "Masks";
        if (p.System is null) return "System";
        if (p.System.RtssGameLimits is null || p.System.RtssGameLimits.Any(l => l is null || l.Exe is null)) return "System.RtssGameLimits";
        if (RulesNull(p.Rules)) return "A rule in Rules (its program, services or threads)";
        foreach (var (phase, label) in new[] { (p.OnEnable, "OnEnable"), (p.OnDisable, "OnDisable") })
        {
            if (phase is null) return label;
            if (RulesNull(phase.Rules)) return $"A rule in {label}.Rules (its program, services or threads)";
            if (phase.Start is null || phase.Start.Any(s => s is null)) return label + ".Start";
        }
        return null;

        static bool RulesNull(List<ProcessRule>? rules) => rules is null || rules.Any(r => r is null || r.Exe is null
            || r.Services is null || r.Services.Any(s => s is null || s.Service is null) || r.Threads is null || r.Threads.Any(t => t is null));
    }

    /// <summary>What a profile's gamemode changes beyond its own programs' priorities, by name: every setting <see cref="GamemodeSystemSettings.Any"/>
    /// covers, the game cores, and the rules' extras (a power plan, a CPU limit, a display mode).</summary>
    internal static List<string> SystemChanges(Profile p)
    {
        var s = p.System;
        var on = new List<string>();
        void Add(bool set, string what) { if (set) on.Add(what); }
        Add(s.PowerPlan, Txt.GovSysPowerPlan); Add(s.StopWindowsUpdate, Txt.GovSysStopWindowsUpdate); Add(s.StopSearch, Txt.GovSysStopSearch);
        Add(s.TransparencyOff, Txt.GovSysTransparencyOff); Add(s.CStatesOff, Txt.GovSysCStatesOff); Add(s.CleanMemory, Txt.GovSysCleanMemory);
        Add(s.BackgroundEfficiency, Txt.GovSysBackgroundEfficiency); Add(s.RestrainBackground, Txt.GovSysRestrainBackground);
        Add(s.PurgeStandby, Txt.GovSysPurgeStandby); Add(s.KeepAwake, Txt.GovSysKeepAwake); Add(s.WifiLowLatency, Txt.GovSysWifi);
        Add(s.LowLatencyAudio, Txt.GovSysAudio); Add(s.DwmMmcss, Txt.GovSysDwm); Add(s.ThreadDirector, Txt.GovSysThreadDirector);
        Add(s.GameCores, Txt.GovSysGameCores); Add(s.RtssOsd, Txt.GovSysRtssOsd);
        Add(s.RtssFrameLimit > 0 || s.RtssGameLimits.Count > 0 || s.RtssLimiterMode != RtssLimiterMode.Own, Txt.GovSysRtssLimits);
        var rules = p.Rules.Concat(p.OnEnable.Rules).Concat(p.OnDisable.Rules).ToList();
        Add(rules.Any(r => r.PowerPlan is not null), Txt.GovSysRulePowerPlan);
        Add(rules.Any(r => r.CpuLimit is not null), Txt.GovSysRuleCpuLimit);
        Add(rules.Any(r => r.DisplayMode is not null), Txt.GovSysRuleDisplayMode);
        return on;
    }

    static GovernorConfig Clone(GovernorConfig c) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
}
