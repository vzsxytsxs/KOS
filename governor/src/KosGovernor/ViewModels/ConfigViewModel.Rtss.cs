using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.Views;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>The RTSS frame limit per game, the timer resolution and the cores options.</summary>
public sealed partial class ConfigViewModel
{
    // ---------- RTSS frame limit per game ----------

    /// <summary>A game's RTSS frame limit: the program name and the limit as typed (saved on Enter or when the box loses focus); Remove drops it.</summary>
    public sealed class RtssGameRow(string exe, int fps, ConfigViewModel owner) : ObservableObject
    {
        public string Exe => exe;
        public string Fps
        {
            get => fps.ToString(System.Globalization.CultureInfo.InvariantCulture);
            set => owner.SetGameLimit(exe, value, replaceOnly: true);
        }
        public ICommand RemoveCommand { get; } = new RelayCommand(() => owner.RemoveGameLimit(exe));
    }

    public IReadOnlyList<RtssGameRow> RtssGameRows => Sys.RtssGameLimits.OrderBy(g => g.Exe, StringComparer.OrdinalIgnoreCase).Select(g => new RtssGameRow(g.Exe, g.Fps, this)).ToList();

    string _newGameExe = "", _newGameFps = "";
    public string NewGameExe { get => _newGameExe; set => Set(ref _newGameExe, value ?? ""); }
    public string NewGameFps { get => _newGameFps; set => Set(ref _newGameFps, value ?? ""); }
    public ICommand AddGameLimitCommand => new RelayCommand(() =>
    {
        if (SetGameLimit(_newGameExe.Trim(), _newGameFps, replaceOnly: false)) { NewGameExe = ""; NewGameFps = ""; }
    });

    bool SetGameLimit(string exe, string fpsText, bool replaceOnly)
    {
        exe = exe.Trim();
        if (exe.Length > 0 && !exe.Contains('.')) exe += ".exe";
        if (!Rtss.IsGameName(exe)) { _main.Report(Txt.GcTypeGameName, true); Raise(nameof(RtssGameRows)); return false; }
        if (!int.TryParse(fpsText.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fps) || fps is < 10 or > 1000)
        { _main.Report(Txt.GcTypeFrameLimit, true); Raise(nameof(RtssGameRows)); return false; }
        return Mutate(c =>
        {
            var list = c.Active.System.RtssGameLimits;
            var at = list.FindIndex(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) list[at].Fps = fps;
            else if (!replaceOnly) list.Add(new RtssGameLimit { Exe = exe, Fps = fps });
        }, Txt.GcGameFps(exe, fps));
    }

    void RemoveGameLimit(string exe) => Mutate(c => c.Active.System.RtssGameLimits.RemoveAll(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)), Txt.GcGameFpsRemoved(exe));

    public sealed record LimiterOption(string Label, RtssLimiterMode Value, string Description = "");

    /// <summary>The limiter modes side by side, each with one line (the long comparison is in the page's (i)).</summary>
    public IReadOnlyList<LimiterOption> LimiterModeOptions { get; } = new LimiterOption[]
    {
        // the mode names are RTSS's own (it has no Portuguese)
        new(Txt.GcLimiterOwn, RtssLimiterMode.Own, Txt.GcLimiterOwnHelp), new("Async", RtssLimiterMode.Async, Txt.GcLimiterAsyncHelp),
        new("Front edge sync", RtssLimiterMode.FrontEdgeSync, Txt.GcLimiterFrontHelp),
        new("Back edge sync", RtssLimiterMode.BackEdgeSync, Txt.GcLimiterBackHelp), new("NVIDIA Reflex", RtssLimiterMode.Reflex, Txt.GcLimiterReflexHelp),
    };

    /// <summary>RTSS installed / running, read when the page shows (the status card on top).</summary>
    public string RtssStatus
    {
        get
        {
            var (installed, running) = Rtss.State();
            return !installed ? Txt.GcRtssNotInstalled : running ? Txt.GcRtssRunning : Txt.GcRtssNotRunning;
        }
    }

    /// <summary>What the overlay would show with the chosen items, with made-up values (a preview: nothing is read from the game).</summary>
    public IReadOnlyList<string> OsdPreview => RtssOsdPreview.Lines(Sys.RtssOsdItems);

    public RtssLimiterMode SysRtssLimiterMode
    {
        get => Sys.RtssLimiterMode;
        set { if (value != Sys.RtssLimiterMode) SetSystem(s => s.RtssLimiterMode = value, Txt.GcSaved); }
    }

    public bool SysDirector
    {
        get => Sys.ThreadDirector;
        set { if (value != Sys.ThreadDirector) SetSystem(s => s.ThreadDirector = value, Txt.GcSaved); }
    }

    public IReadOnlyList<IntOption> HeavyThreadOptions { get; } =
        Enumerable.Range(0, 5).Select(n => new IntOption(n == 0 ? Txt.GvHeavyAuto : string.Format(Txt.GvBusiestThreads, n), n)).ToArray();

    public int SysHeavyThreads
    {
        get => Sys.HeavyThreads;
        set { if (value != Sys.HeavyThreads) SetSystem(s => s.HeavyThreads = value, Txt.GcSaved); }
    }

    public bool SysMoveBackground
    {
        get => Sys.MoveBackground;
        set { if (value != Sys.MoveBackground) SetSystem(s => s.MoveBackground = value, Txt.GcSaved); }
    }

    public bool SysNormalizePriorities
    {
        get => Sys.NormalizePriorities;
        set { if (value != Sys.NormalizePriorities) SetSystem(s => s.NormalizePriorities = value, Txt.GcSaved); }
    }

    public bool SysAvoidInterrupts
    {
        get => Sys.AvoidInterrupts;
        set { if (value != Sys.AvoidInterrupts) SetSystem(s => s.AvoidInterrupts = value, Txt.GcSaved); }
    }

    public bool SysFrameThread
    {
        get => Sys.FrameThread;
        set { if (value != Sys.FrameThread) SetSystem(s => s.FrameThread = value, Txt.GcSaved); }
    }

    public bool SysWifi
    {
        get => Sys.WifiLowLatency;
        set { if (value != Sys.WifiLowLatency) SetSystem(s => s.WifiLowLatency = value, Txt.GcSaved); }
    }

    public bool SysAudio
    {
        get => Sys.LowLatencyAudio;
        set { if (value != Sys.LowLatencyAudio) SetSystem(s => s.LowLatencyAudio = value, Txt.GcSaved); }
    }

    // ---------- timer resolution (all profiles) ----------

    public sealed record TimerModeOption(string Label, TimerMode Value);

    public IReadOnlyList<TimerModeOption> TimerModeOptions { get; } = new TimerModeOption[]
    {
        new(Txt.GcTimerOff, Core.TimerMode.Off), new(Txt.GcWhileGamemode, Core.TimerMode.Gamemode), new(Txt.GcAlways, Core.TimerMode.Always),
    };

    public IReadOnlyList<IntOption> TimerResolutionOptions => new[] { 5000, 5040, 5070, 5100, 5200, 5500, 6000, 7500, 10000 }
        .Union(new[] { _config.Timer.Resolution }).Order().Select(v => new IntOption(Ms(v), v)).ToList();
    static string Ms(int resolution) => $"{resolution / 10000.0:0.0###} ms";

    /// <summary>The timer group's line: the resolution and when the engine asks for it, or that it is left to Windows.</summary>
    public string TimerSummary => TimerLine(_config.Timer.Mode, _config.Timer.Resolution);
    internal static string TimerLine(TimerMode mode, int resolution) => mode switch
    {
        Core.TimerMode.Off => Txt.GcTimerOff,
        Core.TimerMode.Gamemode => $"{Ms(resolution)} · {Txt.GcWhileGamemode}",
        _ => $"{Ms(resolution)} · {Txt.GcAlways}",
    };

    public TimerMode TimerMode
    {
        get => _config.Timer.Mode;
        set
        {
            if (value == _config.Timer.Mode) return;
            Mutate(c => c.Timer.Mode = value, value switch
            {
                Core.TimerMode.Off => Txt.GcTimerLeft,
                Core.TimerMode.Gamemode => Txt.GcTimerGamemode,
                _ => Txt.GcTimerAlways,
            });
        }
    }

    public int TimerResolution
    {
        get => _config.Timer.Resolution;
        set { if (value != _config.Timer.Resolution) Mutate(c => c.Timer.Resolution = value, Txt.GcSaved); }
    }

    public bool TimerOn => _config.Timer.Mode != Core.TimerMode.Off;

    /// <summary>Without "Global timer resolution requests", Windows 11 applies a process's request to that process only.</summary>
    public string? TimerNote => TimerOn && !Core.TimerResolution.GlobalRequests ? Txt.GcTimerNote : null;

    public bool SysBackgroundEfficiency
    {
        get => Sys.BackgroundEfficiency;
        set { if (value != Sys.BackgroundEfficiency) SetSystem(s => s.BackgroundEfficiency = value, Txt.GcSaved); }
    }

    public sealed record CoresOption(string Label, string Spec);

    /// <summary>This CPU's presets and the saved masks (the same choices as a rule's CPU sets, without "All" and "None").</summary>
    public IReadOnlyList<CoresOption> GameCoresOptions =>
        CpuSpec.Presets(_main.Topology).Select(p => new CoresOption(p.Label, p.Spec))
            .Concat(_config.Masks.Select(m => new CoresOption(Txt.GcMaskOption(m.Name), CpuSpec.MaskPrefix + m.Name))).ToList();

    public bool SysGameCores
    {
        get => Sys.GameCores;
        set
        {
            if (value == Sys.GameCores) return;
            // Nothing chosen yet: the V-Cache CCD, else the P-cores, else the first option.
            var options = GameCoresOptions;
            var pick = Sys.GameCoresSpec ?? options.FirstOrDefault(o => o.Spec == CpuSpec.VCache)?.Spec ?? options.FirstOrDefault(o => o.Spec == CpuSpec.PCores)?.Spec
                ?? options.FirstOrDefault()?.Spec;
            if (value && pick is null) { _main.Report(Txt.GcNoCoreGroups); Raise(nameof(SysGameCores)); return; }
            SetSystem(s => { s.GameCores = value; s.GameCoresSpec ??= pick; }, Txt.GcGameCores(value));
        }
    }

    public string? SysGameCoresSpec
    {
        get => Sys.GameCoresSpec;
        set { if (value is not null && value != Sys.GameCoresSpec) SetSystem(s => s.GameCoresSpec = value, Txt.GcSaved); }
    }

    void AddGame()
    {
        var (ok, name) = Dialog.Prompt(Txt.GcAddGame, Txt.GcAddGameAsk, "", Validation.GameNameProblem);
        if (ok) SetGame(name, true);
    }

    public int GuiInterval
    {
        get => _config.General.GuiIntervalMs;
        set { if (value != _config.General.GuiIntervalMs) Mutate(c => c.General.GuiIntervalMs = value); }
    }

    public int EngineInterval
    {
        get => _config.General.EngineIntervalMs;
        set { if (value != _config.General.EngineIntervalMs) Mutate(c => c.General.EngineIntervalMs = value); }
    }

    public bool SessionReport
    {
        get => _config.General.SessionReport;
        set { if (value != _config.General.SessionReport) Mutate(c => c.General.SessionReport = value); }
    }

    public bool StutterPing
    {
        get => _config.General.StutterPing;
        set { if (value != _config.General.StutterPing) Mutate(c => c.General.StutterPing = value); }
    }

    public string StutterPingHost
    {
        get => _config.General.StutterPingHost;
        set { if (value.Trim() is var host && host != _config.General.StutterPingHost) Mutate(c => c.General.StutterPingHost = host); }
    }

    /// <summary>0 English, 1 Portuguese (Brazil): KOS's one language choice (UiLanguage, shared with KOS Toolbox). This window keeps the language it opened with.</summary>
    public int LanguageIndex
    {
        get => KosToolbox.Core.Text.UiLanguage.ReadSaved() ? 1 : 0;
        set
        {
            try { KosToolbox.Core.Text.UiLanguage.Save(value == 1); _main.Report(Txt.LanguageSaved); }
            catch (Exception ex) { _main.Report(Txt.LanguageNotSaved(ex.Message), true); }
            Raise();
        }
    }

    public string? SignInProblem => SignIn.FolderProblem(Environment.ProcessPath ?? "");
    public bool CanStartWithWindows => SignInProblem is null || StartWithWindows;

    public bool StartWithWindows
    {
        get => _signIn ??= SafeEnabled();
        set
        {
            try
            {
                if (value) SignIn.Enable(); else SignIn.Disable();
                _main.Report(Txt.GcStartsWithWindows(value));
            }
            catch (Exception ex) { _main.Report(ex.Message, true); }
            _signIn = SafeEnabled();
            Raise();
        }
    }

    static bool SafeEnabled()
    {
        try { return SignIn.Enabled(); }
        catch { return false; }
    }
}
