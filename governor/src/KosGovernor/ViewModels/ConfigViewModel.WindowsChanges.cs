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
        nameof(GameCoresOptions), nameof(SysCleanDelay), nameof(SysPurgeStandby), nameof(SysPurgeStandbyMb), nameof(SysPurgeFreeMb), nameof(SysRestrain),
        nameof(SysKeepAwake), nameof(SysDwmMmcss), nameof(SysDirector), nameof(SysHeavyThreads), nameof(SysMoveBackground),
        nameof(SysNormalizePriorities), nameof(SysAvoidInterrupts), nameof(SysWifi), nameof(SysAudio), nameof(SysRtssOsd), nameof(SysRtssFrameLimit), nameof(SysRtssKeepRunning), nameof(RtssOsdOptions), nameof(OsdPreview), nameof(RtssStatus), nameof(SysRtssLimiterMode), nameof(SelectedOsdLayout), nameof(SysRtssOsdColor), nameof(RtssGameRows),
        nameof(TimerMode), nameof(TimerResolution), nameof(TimerOn), nameof(TimerNote) };
    GamemodeSystemSettings Sys => _config.Active.System;

    void SetSystem(Action<GamemodeSystemSettings> set, string done) => Mutate(c => set(c.Active.System), done);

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
            // No plan chosen: High performance, if it exists; otherwise the first one that isn't active.
            var plans = PowerPlanOptions;
            var pick = Sys.PowerPlanId ?? plans.FirstOrDefault(p => p.Id == HighPerformance)?.Id ?? plans.FirstOrDefault(p => !p.IsActive)?.Id;
            SetSystem(s => { s.PowerPlan = value; s.PowerPlanId ??= pick; }, value ? "Gamemode switches the power plan." : "Gamemode leaves the power plan alone.");
        }
    }

    public Guid? SysPowerPlanId
    {
        get => Sys.PowerPlanId;
        set { if (value is { } id && id != Sys.PowerPlanId) SetSystem(s => s.PowerPlanId = id, "Gamemode power plan saved."); }
    }

    public bool SysStopUpdate
    {
        get => Sys.StopWindowsUpdate;
        set { if (value != Sys.StopWindowsUpdate) SetSystem(s => s.StopWindowsUpdate = value, "Saved."); }
    }

    public bool SysStopSearch
    {
        get => Sys.StopSearch;
        set { if (value != Sys.StopSearch) SetSystem(s => s.StopSearch = value, "Saved."); }
    }

    public bool SysTransparency
    {
        get => Sys.TransparencyOff;
        set { if (value != Sys.TransparencyOff) SetSystem(s => s.TransparencyOff = value, "Saved."); }
    }

    public bool SysCStates
    {
        get => Sys.CStatesOff;
        set { if (value != Sys.CStatesOff) SetSystem(s => s.CStatesOff = value, "Saved."); }
    }

    public bool SysCleanMemory
    {
        get => Sys.CleanMemory;
        set { if (value != Sys.CleanMemory) SetSystem(s => s.CleanMemory = value, "Saved."); }
    }

    public sealed record IntOption(string Label, int Value);

    public IReadOnlyList<IntOption> CleanDelayOptions { get; } = new[] { 0, 15, 30, 60, 120, 300 }
        .Select(s => new IntOption(s == 0 ? "Right away" : s % 60 == 0 ? $"{s / 60} min" : $"{s} s", s)).ToList();

    public int SysCleanDelay
    {
        get => Sys.CleanMemoryDelaySeconds;
        set { if (value != Sys.CleanMemoryDelaySeconds) SetSystem(s => s.CleanMemoryDelaySeconds = value, "Saved."); }
    }

    public IReadOnlyList<int> MemoryMbOptions { get; } = new[] { 512, 1024, 2048, 4096, 8192 };

    public bool SysPurgeStandby
    {
        get => Sys.PurgeStandby;
        set { if (value != Sys.PurgeStandby) SetSystem(s => s.PurgeStandby = value, "Saved."); }
    }

    public int SysPurgeStandbyMb
    {
        get => Sys.PurgeStandbyMb;
        set { if (value != Sys.PurgeStandbyMb) SetSystem(s => s.PurgeStandbyMb = value, "Saved."); }
    }

    public int SysPurgeFreeMb
    {
        get => Sys.PurgeFreeMb;
        set { if (value != Sys.PurgeFreeMb) SetSystem(s => s.PurgeFreeMb = value, "Saved."); }
    }

    public bool SysRestrain
    {
        get => Sys.RestrainBackground;
        set { if (value != Sys.RestrainBackground) SetSystem(s => s.RestrainBackground = value, "Saved."); }
    }

    public bool SysKeepAwake
    {
        get => Sys.KeepAwake;
        set { if (value != Sys.KeepAwake) SetSystem(s => s.KeepAwake = value, "Saved."); }
    }

    public bool SysDwmMmcss
    {
        get => Sys.DwmMmcss;
        set { if (value != Sys.DwmMmcss) SetSystem(s => s.DwmMmcss = value, "Saved."); }
    }

    /// <summary>Why the DWM switch can't work on this PC (MMCSS off); null when it can. Read when the page is built.</summary>
    public string? DwmMmcssProblem { get; } = Mmcss.Problem() is { } why ? $"No effect on this PC: {why}. Change it on KOS Toolbox's Windows page." : null;

    public bool SysRtssKeepRunning
    {
        get => Sys.RtssKeepRunning;
        set { if (value != Sys.RtssKeepRunning) SetSystem(s => s.RtssKeepRunning = value, "Saved."); }
    }

    public bool SysRtssOsd
    {
        get => Sys.RtssOsd;
        set { if (value != Sys.RtssOsd) SetSystem(s => s.RtssOsd = value, "Saved."); }
    }

    static readonly (RtssOsdItems Item, string Label)[] OsdItems =
    {
        (RtssOsdItems.Fps, "FPS"), (RtssOsdItems.FrameTime, "Frame time"), (RtssOsdItems.FrametimeGraph, "Frame time graph"),
        (RtssOsdItems.GpuLoad, "GPU load"), (RtssOsdItems.GpuTemperature, "GPU temperature"), (RtssOsdItems.GpuClock, "GPU clock"),
        (RtssOsdItems.GpuPower, "GPU power"), (RtssOsdItems.Vram, "VRAM"), (RtssOsdItems.Cpu, "CPU load"), (RtssOsdItems.Ram, "Memory"),
    };

    /// <summary>One check box per item of the OSD (the GPU ones need an NVIDIA card).</summary>
    public IReadOnlyList<ColumnOption> RtssOsdOptions => OsdItems.Select(o => new ColumnOption(o.Label, (Sys.RtssOsdItems & o.Item) != 0,
        (_, on) => SetSystem(s => s.RtssOsdItems = on ? s.RtssOsdItems | o.Item : s.RtssOsdItems & ~o.Item, "Saved."))).ToList();

    /// <summary>The frame limit as typed: empty or 0 keeps RTSS's own; the range is checked by <see cref="Validation"/> when saving.</summary>
    public string SysRtssFrameLimit
    {
        get => Sys.RtssFrameLimit == 0 ? "" : Sys.RtssFrameLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            var text = value?.Trim() ?? "";
            if (!int.TryParse(text.Length == 0 ? "0" : text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fps))
            {
                _main.Report("Type the frame limit as a whole number of FPS (10–1000), or leave it empty for RTSS's own.", true);
                Raise(nameof(SysRtssFrameLimit));
                return;
            }
            if (fps != Sys.RtssFrameLimit) SetSystem(s => s.RtssFrameLimit = fps, fps == 0 ? "Saved: RTSS's own frame limit stays." : $"Saved: {fps} FPS while gamemode is on.");
            else Raise(nameof(SysRtssFrameLimit)); // "0141" shows as 141 again
        }
    }

    /// <summary>A layout of the on-screen display, after the presets of TroyMetrics' benchmark overlays: which items, on one line or several.</summary>
    public sealed record OsdLayoutOption(string Label, RtssOsdItems Items, bool Compact, RtssOsdStyle Style = RtssOsdStyle.Classic);

    public IReadOnlyList<OsdLayoutOption> OsdLayouts { get; } = new OsdLayoutOption[]
    {
        new("Standard", RtssOsdItems.Default, false),
        new("Minimal (FPS)", RtssOsdItems.Fps, false),
        new("Compact (one line)", RtssOsdItems.Default, true),
        new("Frame time focus", RtssOsdItems.Fps | RtssOsdItems.FrameTime | RtssOsdItems.FrametimeGraph | RtssOsdItems.GpuLoad | RtssOsdItems.Cpu, false),
        new("Full (everything and the graph)", RtssOsdItems.All, false),
        // Looks of their own: a big FPS number over small grey labels, and sections with a bar per CPU core.
        new("Steam style", RtssOsdItems.Fps | RtssOsdItems.FrameTime | RtssOsdItems.FrametimeGraph | RtssOsdItems.GpuLoad | RtssOsdItems.GpuTemperature | RtssOsdItems.Vram | RtssOsdItems.Cpu | RtssOsdItems.Ram, false, RtssOsdStyle.Steam),
        new("Benchmark (TroyMetrics style)", RtssOsdItems.All, false, RtssOsdStyle.Benchmark),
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
        new("RTSS's own color", RtssOsdColor.None), new("Ghostly green", RtssOsdColor.GhostlyGreen), new("Pure green", RtssOsdColor.PureGreen),
        new("Electric blue", RtssOsdColor.ElectricBlue), new("Bright yellow", RtssOsdColor.BrightYellow), new("Hot pink", RtssOsdColor.HotPink), new("Pure orange", RtssOsdColor.PureOrange),
    };

    public RtssOsdColor SysRtssOsdColor
    {
        get => Sys.RtssOsdColor;
        set { if (value != Sys.RtssOsdColor) SetSystem(s => s.RtssOsdColor = value, "Saved."); }
    }
}
