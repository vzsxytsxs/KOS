using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.Views;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>What Windows changes while gamemode is on (the active profile), and the RTSS overlay choices.</summary>
public sealed partial class ConfigViewModel
{
    // ---------- Windows changes while gamemode is on (active profile) ----------

    static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    static readonly string[] SystemNames = { nameof(SysPowerPlan), nameof(SysPowerPlanId), nameof(PowerPlanOptions), nameof(SysStopUpdate), nameof(SysStopSearch),
        nameof(SysTransparency), nameof(SysCStates), nameof(SysCleanMemory), nameof(SysBackgroundEfficiency), nameof(SysGameCores), nameof(SysGameCoresSpec),
        nameof(GameCoresOptions), nameof(SysCleanDelay), nameof(SysPurgeStandby), nameof(SysPurgeStandbyMb), nameof(SysPurgeFreeMb), nameof(SysRestrain), nameof(SysLowDisk), nameof(SysKeepOff), nameof(KeepOffProblem),
        nameof(SysKeepAwake), nameof(SysBarOff), nameof(SysDwmMmcss), nameof(SysDirector), nameof(SysHeavyThreads), nameof(SysMoveBackground),
        nameof(SysNormalizePriorities), nameof(SysAvoidInterrupts), nameof(SysFrameThread), nameof(SysWifi), nameof(SysAudio), nameof(SysRtssOsd), nameof(SysRtssFrameLimit), nameof(SysRtssKeepRunning), nameof(RtssOsdOptions), nameof(OsdPreview), nameof(RtssStatus), nameof(SysRtssLimiterMode), nameof(SelectedOsdLayout), nameof(SysRtssOsdColor), nameof(RtssGameRows),
        nameof(TimerMode), nameof(TimerResolution), nameof(TimerOn), nameof(TimerNote), nameof(TimerSummary),
        nameof(GmCpuOn), nameof(GmMemoryOn), nameof(GmWindowsOn), nameof(GmDisplayOn) };
    GamemodeSystemSettings Sys => _config.Active.System;

    void SetSystem(Action<GamemodeSystemSettings> set, string done) => Mutate(c => set(c.Active.System), done);

    // The line of each group on What it changes: how many of the group's switches are on.
    public string GmCpuOn => OnOf(SysCStates, SysGameCores, SysBackgroundEfficiency, SysRestrain, SysKeepOff, SysLowDisk);
    public string GmMemoryOn => OnOf(SysCleanMemory, SysPurgeStandby);
    public string GmWindowsOn => OnOf(SysStopUpdate, SysStopSearch, SysPowerPlan);
    public string GmDisplayOn => OnOf(SysDwmMmcss, SysTransparency, SysKeepAwake, SysBarOff, SysAudio, SysWifi);
    internal static string OnOf(params bool[] on) => Txt.GvOnOf(on.Count(b => b), on.Length);

    public IReadOnlyList<KosToolbox.Core.Power.PowerPlan> PowerPlanOptions
    {
        get
        {
            try { return KosToolbox.Core.Power.PowerPlans.List(); }
            catch (Exception ex) { Log.Warn($"Listing power plans failed: {ex.Message}"); return Array.Empty<KosToolbox.Core.Power.PowerPlan>(); }
        }
    }

    public bool SysPowerPlan
    {
        get => Sys.PowerPlan;
        set
        {
            if (value == Sys.PowerPlan) return;
            var pick = Sys.PowerPlanId ?? SuggestPlan(PowerPlanOptions, KosToolbox.Core.Power.KosPowerPlans.ForThisPc()?.Scheme);
            SetSystem(s => { s.PowerPlan = value; s.PowerPlanId ??= pick; }, Txt.GcPowerPlan(value));
        }
    }

    /// <summary>
    /// No plan chosen: the KOS plan made for this PC, else the KOS plan of older versions. Windows' High performance, which turns USB and NVMe power
    /// saving back on, only without a KOS plan.
    /// </summary>
    internal static Guid? SuggestPlan(IReadOnlyList<KosToolbox.Core.Power.PowerPlan> plans, Guid? kos) =>
        new[] { kos, KosToolbox.Core.Power.KosPowerPlans.Previous, HighPerformance }.FirstOrDefault(id => plans.Any(p => p.Id == id)) ?? plans.FirstOrDefault(p => !p.IsActive)?.Id;

    public Guid? SysPowerPlanId
    {
        get => Sys.PowerPlanId;
        set { if (value is { } id && id != Sys.PowerPlanId) SetSystem(s => s.PowerPlanId = id, Txt.GcPowerPlanSaved); }
    }

    public bool SysStopUpdate
    {
        get => Sys.StopWindowsUpdate;
        set { if (value != Sys.StopWindowsUpdate) SetSystem(s => s.StopWindowsUpdate = value, Txt.GcSaved); }
    }

    public bool SysStopSearch
    {
        get => Sys.StopSearch;
        set { if (value != Sys.StopSearch) SetSystem(s => s.StopSearch = value, Txt.GcSaved); }
    }

    public bool SysTransparency
    {
        get => Sys.TransparencyOff;
        set { if (value != Sys.TransparencyOff) SetSystem(s => s.TransparencyOff = value, Txt.GcSaved); }
    }

    public bool SysCStates
    {
        get => Sys.CStatesOff;
        set { if (value != Sys.CStatesOff) SetSystem(s => s.CStatesOff = value, Txt.GcSaved); }
    }

    public bool SysCleanMemory
    {
        get => Sys.CleanMemory;
        set { if (value != Sys.CleanMemory) SetSystem(s => s.CleanMemory = value, Txt.GcSaved); }
    }

    public sealed record IntOption(string Label, int Value);

    public IReadOnlyList<IntOption> CleanDelayOptions { get; } = new[] { 0, 15, 30, 60, 120, 300 }
        .Select(s => new IntOption(s == 0 ? Txt.GcRightAway :s % 60 == 0 ? $"{s / 60} min" : $"{s} s", s)).ToList();

    public int SysCleanDelay
    {
        get => Sys.CleanMemoryDelaySeconds;
        set { if (value != Sys.CleanMemoryDelaySeconds) SetSystem(s => s.CleanMemoryDelaySeconds = value, Txt.GcSaved); }
    }

    public IReadOnlyList<int> MemoryMbOptions { get; } = new[] { 512, 1024, 2048, 4096, 8192 };

    public bool SysPurgeStandby
    {
        get => Sys.PurgeStandby;
        set { if (value != Sys.PurgeStandby) SetSystem(s => s.PurgeStandby = value, Txt.GcSaved); }
    }

    public int SysPurgeStandbyMb
    {
        get => Sys.PurgeStandbyMb;
        set { if (value != Sys.PurgeStandbyMb) SetSystem(s => s.PurgeStandbyMb = value, Txt.GcSaved); }
    }

    public int SysPurgeFreeMb
    {
        get => Sys.PurgeFreeMb;
        set { if (value != Sys.PurgeFreeMb) SetSystem(s => s.PurgeFreeMb = value, Txt.GcSaved); }
    }

    public bool SysRestrain
    {
        get => Sys.RestrainBackground;
        set { if (value != Sys.RestrainBackground) SetSystem(s => s.RestrainBackground = value, Txt.GcSaved); }
    }

    public bool SysKeepOff
    {
        get => Sys.MoveBackgroundAlone;
        set { if (value != Sys.MoveBackgroundAlone) SetSystem(s => s.MoveBackgroundAlone = value, Txt.GcSaved); }
    }

    /// <summary>Why <see cref="SysKeepOff"/> does nothing here: no core is left over with the game's cores as chosen now; null when some are.</summary>
    public string? KeepOffProblem => KeepOffNote(Sys, _config.Masks, CpuTopology.Current, KosToolbox.Core.SystemInfo.AntiCheatCompat.Mode() != KosToolbox.Core.SystemInfo.AntiCheatMode.Off);
    internal static string? KeepOffNote(GamemodeSystemSettings s, IReadOnlyList<CpuMask> masks, CpuTopology topo, bool safeMode = false)
    {
        if (s.ThreadDirector && !safeMode) return null; // the director moves them, also off its busiest threads' cores
        var chosen = s.GameCores && s.GameCoresSpec is { } spec ? CpuSpec.Resolve(spec, topo, masks, out _) : null;
        return BackgroundChanges.LeftOver(topo, chosen) != 0 ? null : chosen is null ? Txt.GmKeepOffNone : Txt.GmKeepOffTaken;
    }

    public bool SysLowDisk
    {
        get => Sys.BackgroundLowDiskMemory;
        set { if (value != Sys.BackgroundLowDiskMemory) SetSystem(s => s.BackgroundLowDiskMemory = value, Txt.GcSaved); }
    }

    public bool SysKeepAwake
    {
        get => Sys.KeepAwake;
        set { if (value != Sys.KeepAwake) SetSystem(s => s.KeepAwake = value, Txt.GcSaved); }
    }

    public bool SysBarOff
    {
        get => Sys.BarOff;
        set { if (value != Sys.BarOff) SetSystem(s => s.BarOff = value, Txt.GcSaved); }
    }

    public bool SysDwmMmcss
    {
        get => Sys.DwmMmcss;
        set { if (value != Sys.DwmMmcss) SetSystem(s => s.DwmMmcss = value, Txt.GcSaved); }
    }

    /// <summary>Why the DWM switch can't work on this PC (MMCSS off); null when it can. Read when the page is built.</summary>
    public string? DwmMmcssProblem { get; } = Mmcss.Problem() is { } why ? Txt.GcDwmNoEffect(why) : null;

    public bool SysRtssKeepRunning
    {
        get => Sys.RtssKeepRunning;
        set { if (value != Sys.RtssKeepRunning) SetSystem(s => s.RtssKeepRunning = value, Txt.GcSaved); }
    }

    public bool SysRtssOsd
    {
        get => Sys.RtssOsd;
        set { if (value != Sys.RtssOsd) SetSystem(s => s.RtssOsd = value, Txt.GcSaved); }
    }

    static (RtssOsdItems Item, string Label)[] OsdItems =>
    [
        (RtssOsdItems.Fps, "FPS"), (RtssOsdItems.FrameTime, Txt.EngOsdFrameTime), (RtssOsdItems.FrametimeGraph, Txt.GcOsdFrameTimeGraph),
        (RtssOsdItems.GpuLoad, Txt.GpuLoad), (RtssOsdItems.GpuTemperature, Txt.GcOsdGpuTemperature), (RtssOsdItems.GpuClock, Txt.GcOsdGpuClock),
        (RtssOsdItems.GpuPower, Txt.GcOsdGpuPower), (RtssOsdItems.Vram, "VRAM"), (RtssOsdItems.Cpu, Txt.GcOsdCpuLoad), (RtssOsdItems.Ram, Txt.GcMemory),
    ];

    /// <summary>One check box per item of the OSD (the GPU ones need an NVIDIA card).</summary>
    public IReadOnlyList<ColumnOption> RtssOsdOptions => OsdItems.Select(o => new ColumnOption(o.Label, (Sys.RtssOsdItems & o.Item) != 0,
        (_, on) => SetSystem(s => s.RtssOsdItems = on ? s.RtssOsdItems | o.Item : s.RtssOsdItems & ~o.Item, Txt.GcSaved))).ToList();

    /// <summary>The frame limit as typed: empty or 0 keeps RTSS's own; the range is checked by <see cref="Validation"/> when saving.</summary>
    public string SysRtssFrameLimit
    {
        get => Sys.RtssFrameLimit == 0 ? "" : Sys.RtssFrameLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            var text = value?.Trim() ?? "";
            if (!int.TryParse(text.Length == 0 ? "0" : text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fps))
            {
                _main.Report(Txt.GcTypeFrameLimitOrEmpty, true);
                Raise(nameof(SysRtssFrameLimit));
                return;
            }
            if (fps != Sys.RtssFrameLimit) SetSystem(s => s.RtssFrameLimit = fps, fps == 0 ? Txt.GcRtssOwnLimitSaved : Txt.GcFpsSaved(fps));
            else Raise(nameof(SysRtssFrameLimit)); // "0141" shows as 141 again
        }
    }

    /// <summary>A layout of the on-screen display, after the presets of TroyMetrics' benchmark overlays: which items, on one line or several.</summary>
    public sealed record OsdLayoutOption(string Label, RtssOsdItems Items, bool Compact, RtssOsdStyle Style = RtssOsdStyle.Classic);

    public IReadOnlyList<OsdLayoutOption> OsdLayouts { get; } = new OsdLayoutOption[]
    {
        new(Txt.Standard, RtssOsdItems.Default, false),
        new(Txt.GcLayoutMinimal, RtssOsdItems.Fps, false),
        new(Txt.GcLayoutCompact, RtssOsdItems.Default, true),
        new(Txt.GcLayoutFrameTime,RtssOsdItems.Fps | RtssOsdItems.FrameTime | RtssOsdItems.FrametimeGraph | RtssOsdItems.GpuLoad | RtssOsdItems.Cpu, false),
        new(Txt.GcLayoutFull, RtssOsdItems.All, false),
        // Looks of their own: a big FPS number over small grey labels, and sections with a bar per CPU core.
        new(Txt.GcLayoutSteam,RtssOsdItems.Fps | RtssOsdItems.FrameTime | RtssOsdItems.FrametimeGraph | RtssOsdItems.GpuLoad | RtssOsdItems.GpuTemperature | RtssOsdItems.Vram | RtssOsdItems.Cpu | RtssOsdItems.Ram, false, RtssOsdStyle.Steam),
        new(Txt.GcLayoutBenchmark,RtssOsdItems.All, false, RtssOsdStyle.Benchmark),
    };

    /// <summary>The layout the current items and line style match; null when the items were mixed by hand.</summary>
    public OsdLayoutOption? SelectedOsdLayout
    {
        get => OsdLayouts.FirstOrDefault(o => o.Items == Sys.RtssOsdItems && o.Compact == Sys.RtssOsdCompact && o.Style == Sys.RtssOsdStyle);
        set
        {
            if (value is not { } v || v.Items == Sys.RtssOsdItems && v.Compact == Sys.RtssOsdCompact && v.Style == Sys.RtssOsdStyle) return;
            SetSystem(s => (s.RtssOsdItems, s.RtssOsdCompact, s.RtssOsdStyle) = (v.Items, v.Compact, v.Style), $"Layout: {v.Label}.");
        }
    }

    public sealed record OsdColorOption(string Label, RtssOsdColor Value);

    public IReadOnlyList<OsdColorOption> OsdColors { get; } = new OsdColorOption[]
    {
        new(Txt.GcColorOwn, RtssOsdColor.None), new(Txt.GcColorGhostlyGreen, RtssOsdColor.GhostlyGreen), new(Txt.GcColorPureGreen, RtssOsdColor.PureGreen),
        new(Txt.GcColorElectricBlue, RtssOsdColor.ElectricBlue), new(Txt.GcColorBrightYellow, RtssOsdColor.BrightYellow), new(Txt.GcColorHotPink, RtssOsdColor.HotPink), new(Txt.GcColorPureOrange, RtssOsdColor.PureOrange),
    };

    public RtssOsdColor SysRtssOsdColor
    {
        get => Sys.RtssOsdColor;
        set { if (value != Sys.RtssOsdColor) SetSystem(s => s.RtssOsdColor = value, Txt.GcSaved); }
    }
}
