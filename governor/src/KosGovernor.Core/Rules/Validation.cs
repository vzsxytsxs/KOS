using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>Checks everything that comes from the file, the import or the interface. Messages in the interface's language (Txt; they appear in the interface).</summary>
public static class Validation
{
    public const int MinGuiMs = 100, MaxGuiMs = 5000, MinEngineMs = 250, MaxEngineMs = 60000, MinOffDelay = 0, MaxOffDelay = 600, MaxRuleDelay = 600;

    /// <summary>Program name from the game list (with or without ".exe").</summary>
    public static string? GameNameProblem(string name) =>
        GameList.Key(name) is { Length: > 0 and <= 255 } key && name.Trim() == name && key.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? null : Txt.EngVGameName;

    public static IEnumerable<RuleBase> AllRules(Profile p) =>
        p.Rules.Concat(p.OnEnable.Rules).Concat(p.OnDisable.Rules).SelectMany(r => new RuleBase[] { r }.Concat(r.Services).Concat(r.Threads));

    public static IEnumerable<string> Problems(GovernorConfig c, CpuTopology topo)
    {
        if (c.Profiles.Count == 0) yield return Txt.EngVNoProfile;
        if (c.ActiveProfile < 0 || c.ActiveProfile >= c.Profiles.Count) yield return Txt.EngVActiveProfile;
        foreach (var p in c.Profiles)
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 60) yield return Txt.EngVProfileName;
        foreach (var dup in c.Profiles.GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            yield return Txt.EngVTwoProfiles(dup.Key);
        foreach (var m in c.Masks)
            if (MaskProblem(m, c.Masks, topo) is { } e) yield return e;
        if ((c.Hotkey.Modifiers & ~0xFu) != 0 || c.Hotkey.Key is < 0x08 or > 0xFE) yield return Txt.EngVGamemodeHotkey;
        if ((c.KillswitchHotkey.Modifiers & ~0xFu) != 0 || c.KillswitchHotkey.Modifiers == 0 || c.KillswitchHotkey.Key is < 0x08 or > 0xFE)
            yield return Txt.EngVKillswitchHotkey;
        else if (c.KillswitchHotkey.Modifiers == c.Hotkey.Modifiers && c.KillswitchHotkey.Key == c.Hotkey.Key)
            yield return Txt.EngVSameHotkeys;
        foreach (var e in ScreenshotSettings.Problems(c)) yield return e;
        foreach (var e in ReplaySettings.Problems(c)) yield return e;
        foreach (var e in QuickPanelSettings.Problems(c)) yield return e;
        foreach (var e in Hotkeys.Problems(c)) yield return e;
        if (c.General.GuiIntervalMs is < MinGuiMs or > MaxGuiMs) yield return Txt.EngVGuiRefresh(MinGuiMs, MaxGuiMs);
        if (c.General.EngineIntervalMs is < MinEngineMs or > MaxEngineMs) yield return Txt.EngVTrayRefresh(MinEngineMs, MaxEngineMs);
        if (!KosToolbox.Core.Latency.PingTest.ValidHost(c.General.StutterPingHost ?? "")) yield return Txt.GameStutterPingInvalid;
        if (c.AutoGamemode.OffDelaySeconds is < MinOffDelay or > MaxOffDelay) yield return Txt.EngVAutoDelay(MinOffDelay, MaxOffDelay);
        if (!Enum.IsDefined(c.Timer.Mode) || c.Timer.Resolution is < TimerResolution.Finest or > TimerResolution.Coarsest)
            yield return Txt.EngVTimer;
        foreach (var g in c.AutoGamemode.Games)
            if (GameNameProblem(g.Name) is { } e) yield return Txt.EngVGameList(e);
        foreach (var dup in c.AutoGamemode.Games.GroupBy(g => GameList.Key(g.Name), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            yield return Txt.EngVGameListTwice(dup.Key);
        foreach (var e in GameSettingsProblems(c)) yield return e;
        foreach (var p in c.Profiles)
        {
            foreach (var list in new[] { p.Rules, p.OnEnable.Rules, p.OnDisable.Rules })
            {
                if (list != p.OnEnable.Rules && list.FirstOrDefault(r => r.UndoAtEnd) is { } lost) yield return $"{p.Name}: {lost.Exe}: {Txt.InterrupterOnlyGamemode}"; // nothing would undo it there
                foreach (var r in list)
                    if (RuleProblem(r, list, c.Masks, topo) is { } e) yield return $"{p.Name}: {r.Exe}: {e}";
            }
            if (p.System.PowerPlan && p.System.PowerPlanId is null) yield return Txt.EngVPowerPlan(p.Name);
            if (p.System.GameCores && GameCoresProblem(p.System.GameCoresSpec, c.Masks, topo) is { } cores) yield return $"{p.Name}: {cores}";
            if (p.System.HeavyThreads is < 1 or > 4) yield return Txt.EngVHeavyThreads(p.Name);
            if (p.System.CleanMemoryDelaySeconds is < 0 or > MaxRuleDelay) yield return Txt.EngVCleanDelay(p.Name, MaxRuleDelay);
            if (p.System.PurgeStandbyMb is < 64 or > 1 << 20 || p.System.PurgeFreeMb is < 64 or > 1 << 20) yield return Txt.EngVStandby(p.Name);
            if (p.System.RtssFrameLimit is < 0 or > 0 and < 10 or > 1000) yield return Txt.EngVRtssLimit(p.Name);
            if (!Enum.IsDefined(p.System.RtssLimiterMode)) yield return Txt.EngVRtssMode(p.Name);
            if ((p.System.RtssOsdItems & ~RtssOsdItems.All) != 0) yield return Txt.EngVRtssOsdItem(p.Name);
            if (!Enum.IsDefined(p.System.RtssOsdColor)) yield return Txt.EngVRtssOsdColor(p.Name);
            if (!Enum.IsDefined(p.System.RtssOsdStyle)) yield return Txt.EngVRtssOsdStyle(p.Name);
            foreach (var g in p.System.RtssGameLimits)
            {
                if (!Rtss.IsGameName(g.Exe)) yield return Txt.EngVRtssGameName(p.Name, g.Exe);
                else if (g.Fps is < 10 or > 1000) yield return Txt.EngVRtssGameLimit(p.Name, g.Exe);
            }
            var dup = p.System.RtssGameLimits.GroupBy(g => g.Exe, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (dup is not null) yield return Txt.EngVRtssTwoLimits(p.Name, dup.Key);
            foreach (var s in p.OnEnable.Start.Concat(p.OnDisable.Start))
                if (StartProblem(s) is { } e) yield return $"{p.Name}: {e}";
        }
    }

    public const int MaxPerGame = 500, MinDpi = 50, MaxDpi = 50000, MaxGameDevices = 32;

    /// <summary>A device name shown in the import preview and the engine log: up to 120 characters, no control, formatting (right-to-left
    /// override, zero-width) or line/paragraph separator character.</summary>
    static bool OneLineName(string? name) => name is { Length: <= 120 } && !name.Any(c => char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Control
        or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator);

    /// <summary>The per-game settings: a program name each, once; a profile that exists; values in range.</summary>
    public static IEnumerable<string> GameSettingsProblems(GovernorConfig c)
    {
        if (c.EveryGame is { } every)
        {
            if (every.Vibrance is < 0 or > 100) yield return Txt.EngVVibrance(Txt.EveryGame);
            if (ModeOutOfRange(every.DisplayMode)) yield return Txt.EngVScreenModeRange(Txt.EveryGame);
        }
        if (c.AutoGamemode.PerGame is not { } list) yield break;
        if (list.Count > MaxPerGame) yield return Txt.EngVPerGameMax(MaxPerGame);
        foreach (var g in list)
        {
            if (g is null || g.Name is null) { yield return Txt.EngVPerGameNoProgram; continue; }
            var who = Txt.EngVPerGameWho(GameList.Key(g.Name));
            if (GameNameProblem(g.Name) is { } e) yield return $"{who}: {e}";
            if (g.Profile is { } p && !c.Profiles.Any(x => x.Name.Equals(p, StringComparison.OrdinalIgnoreCase))) yield return Txt.EngVNoProfileNamed(who, p);
            if (g.Dpi is < MinDpi or > MaxDpi) yield return Txt.EngVDpi(who, MinDpi, MaxDpi);
            if (g.PollingHz is { } hz && !PollingRates.Contains(hz)) yield return Txt.EngVPolling(who, string.Join(", ", PollingRates));
            if (g.Equalizer is { } eq && (eq.Trim().Length == 0 || eq.Length > 60)) yield return Txt.EngVEqName(who);
            if (g.FpsLimit is < 10 or > 1000) yield return Txt.EngVFpsLimit(who);
            if (g.Vibrance is < 0 or > 100) yield return Txt.EngVVibrance(who);
            if (g.GpuProfile is { } gp && (gp.Trim().Length == 0 || gp.Length > 60)) yield return Txt.EngVGpuProfileName(who);
            if (g.Lighting is { } fx && (!Enum.IsDefined(fx) || fx == KosToolbox.Core.Peripherals.LightingEffect.Other)) yield return Txt.EngVLighting(who);
            if (g.Color is < 0 or > 0xFFFFFF) yield return Txt.EngVColor(who);
            if (ModeOutOfRange(g.DisplayMode)) yield return Txt.EngVScreenModeRange(who);
            if (g.Devices is { } devices)
            {
                if (devices.Count > MaxGameDevices) yield return Txt.EngVGameDevicesMax(who, MaxGameDevices);
                foreach (var dev in devices)
                {
                    if (dev is null || dev.VendorId == 0 && dev.ProductId == 0 || !OneLineName(dev.Name)) { yield return Txt.EngVGameDeviceBad(who); continue; }
                    var on = $"{who} ({dev.Name})";
                    if (dev.Dpi is < MinDpi or > MaxDpi) yield return Txt.EngVDpi(on, MinDpi, MaxDpi);
                    if (dev.PollingHz is { } dhz && !PollingRates.Contains(dhz)) yield return Txt.EngVPolling(on, string.Join(", ", PollingRates));
                    if (dev.Lighting is { } dfx && (!Enum.IsDefined(dfx) || dfx == KosToolbox.Core.Peripherals.LightingEffect.Other)) yield return Txt.EngVLighting(on);
                    if (dev.Color is < 0 or > 0xFFFFFF) yield return Txt.EngVColor(on);
                }
                foreach (var twice in devices.Where(x => x is not null && OneLineName(x.Name)).GroupBy(x => (x.VendorId, x.ProductId)).Where(x => x.Count() > 1))
                    yield return Txt.EngVGameDeviceTwice(who, twice.First().Name);
            }
        }
        foreach (var dup in list.Where(g => g?.Name is not null).GroupBy(g => GameList.Key(g.Name), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            yield return Txt.EngVPerGameTwice(dup.Key);
    }

    static bool ModeOutOfRange(DisplayModeSetting? d) => d is not null && (d.Width is < 320 or > 16384 || d.Height is < 200 or > 16384 || d.RefreshHz is < 24 or > 1000);

    public static readonly int[] PollingRates = { 125, 250, 500, 1000, 2000, 4000, 8000 };

    public static string? MaskProblem(CpuMask m, IEnumerable<CpuMask> all, CpuTopology topo)
    {
        if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 40) return Txt.EngVMaskName;
        if (all.Any(o => !ReferenceEquals(o, m) && o.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))) return Txt.EngVTwoMasks(m.Name);
        return CpuSpec.ParseList(m.Cpus, topo, out var error) is { } mask && mask != 0 ? null : Txt.EngVMask(m.Name, error ?? Txt.EngVPickProcessor);
    }

    public static string? ExeProblem(string exe) =>
        exe.Length is 0 or > 260 || exe.Trim() != exe || exe.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? Txt.EngVExe : null;

    /// <summary>Null when the rule (with its service and thread rules) is valid; <paramref name="siblings"/> checks for a duplicate name.</summary>
    public static string? RuleProblem(ProcessRule r, IEnumerable<ProcessRule> siblings, IReadOnlyList<CpuMask> masks, CpuTopology topo)
    {
        if (ExeProblem(r.Exe) is { } exe) return exe;
        if (siblings.Any(o => !ReferenceEquals(o, r) && o.Exe.Equals(r.Exe, StringComparison.OrdinalIgnoreCase))) return Txt.EngVRuleExists(r.Exe);
        if (CommonProblem(r, masks, topo, allowNone: false) is { } common) return common;
        if (r.UndoAtEnd && HeldProblem(r) is { } held) return held;
        if (r.IncludeChildren && r.Action != RuleAction.Apply) return Txt.EngVChildrenNeedApply;
        if (r.DelaySeconds is < 0 or > MaxRuleDelay) return Txt.EngVDelay(MaxRuleDelay);
        if (r.CpuLimit is { } l && (l.Percent is < 1 or > 100 || l.OverSeconds is < 1 or > MaxRuleDelay || l.Cores < 1 || l.Cores >= topo.Cpus.Count || l.ForSeconds is < 1 or > 3600))
            return Txt.EngVCpuLimiter(MaxRuleDelay, topo.Cpus.Count - 1);
        if (r.DisplayMode is { } d && (d.Width is < 320 or > 16384 || d.Height is < 200 or > 16384 || d.RefreshHz is < 1 or > 1000))
            return Txt.EngVScreenMode;
        if (r.HasExtras && r.Action != RuleAction.Apply) return Txt.EngVExtrasNeedApply;
        foreach (var s in r.Services)
        {
            if (s.Service.Length is 0 or > 256) return Txt.EngVServiceName;
            if (s.Action != RuleAction.Apply) return Txt.EngVServiceApplyOnly;
            if (r.Services.Count(o => o.Service.Equals(s.Service, StringComparison.OrdinalIgnoreCase)) > 1) return Txt.EngVTwoServiceRules(s.Service);
            if (CommonProblem(s, masks, topo, allowNone: false) is { } e) return $"{s.Service}: {e}";
        }
        foreach (var t in r.Threads)
        {
            if (string.IsNullOrWhiteSpace(t.Description) && string.IsNullOrWhiteSpace(t.Module)) return Txt.EngVThreadNeeds;
            if (t.IdealCpu is { } cpu && topo.Cpus.All(c => c.Index != cpu)) return Txt.EngVNoProcessor(cpu);
            if (CommonProblem(t, masks, topo, allowNone: true) is { } e) return Txt.EngVThread((t.Description ?? t.Module)!, e);
        }
        return null;
    }

    /// <summary>A rule undone after the game only suspends an ordinary program or puts one in efficiency mode: nothing else of it could be put back.</summary>
    internal static string? HeldProblem(ProcessRule r)
    {
        var suspend = r.Action == RuleAction.Suspend;
        if (!suspend && (r.Action != RuleAction.Apply || r.Efficiency != Efficiency.On) || suspend && r.Efficiency is not null || r.Priority is not null || r.GpuPriority is not null || r.Io is not null
            || r.Memory is not null || r.Boost is not null || r.Affinity is not null || r.CpuSets is not null || r.IncludeChildren || r.DelaySeconds != 0 || r.HasExtras || r.Services.Count > 0 || r.Threads.Count > 0)
            return Txt.InterrupterOnlyThat;
        return Interruptions.RuledOut(r.Exe) is not { } kind || !suspend && KosToolbox.Core.SystemInfo.Interrupter.MayThrottle(kind) ? null : suspend ? Txt.InterrupterNoSuspend(r.Exe) : Txt.InterrupterNoChange(r.Exe);
    }

    static string? CommonProblem(RuleBase r, IReadOnlyList<CpuMask> masks, CpuTopology topo, bool allowNone)
    {
        // An empty rule is valid (shows "—"): it serves as parent for service and thread rules.
        if (!Enum.IsDefined(r.Action)) return Txt.EngVUnknownAction;
        if (r is ProcessLevelRule { GpuPriority: { } gpu } && !Enum.IsDefined(gpu)) return Txt.EngVUnknownGpuPriority;
        // a value outside the enum (a hand-edited or imported file) would index past the engine's tables: refused here
        if (r is ProcessLevelRule { Priority: { } cpu } && !Enum.IsDefined(cpu)) return Txt.EngVUnknownCpuPriority;
        if (r is ProcessLevelRule { Efficiency: { } eff } && !Enum.IsDefined(eff)) return Txt.EngVUnknownEfficiency;
        if (r is ThreadRule { Priority: { } tp } && !Enum.IsDefined(tp)) return Txt.EngVUnknownThreadPriority;
        if (r.Io is { } io && !Enum.IsDefined(io)) return Txt.EngVUnknownIo;
        if (r.Memory is { } mem && !Enum.IsDefined(mem)) return Txt.EngVUnknownMemory;
        if ((Spec(r.Affinity, none: false) ?? Spec(r.CpuSets, allowNone)) is { } e) return e;
        return null;

        string? Spec(string? spec, bool none)
        {
            if (spec is null) return null;
            if (spec == CpuSpec.None && !none) return Txt.EngVNoneOnlyThreads;
            return CpuSpec.Resolve(spec, topo, masks, out var error) is null ? error : null;
        }
    }

    /// <summary>The cores games get in gamemode (<see cref="GamemodeSystemSettings.GameCoresSpec"/>).</summary>
    public static string? GameCoresProblem(string? spec, IReadOnlyList<CpuMask> masks, CpuTopology topo) =>
        spec is null or CpuSpec.None ? Txt.EngVPickGameCores
        : CpuSpec.Resolve(spec, topo, masks, out var error) is null ? Txt.EngVGameCores(error ?? "") : null;

    public static string? StartProblem(StartEntry s) =>
        !Path.IsPathFullyQualified(s.Path) || !s.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Txt.EngVStartPath(s.Path)
        : s.Arguments is { Length: > 1000 } ? Txt.EngVArgumentsLong : null;
}
