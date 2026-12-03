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
        if (!Rtss.IsGameName(exe)) { _main.Report("Type the program name of the game, for example game.exe (letters, digits, spaces and . _ ( ) - only).", true); Raise(nameof(RtssGameRows)); return false; }
        if (!int.TryParse(fpsText.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fps) || fps is < 10 or > 1000)
        { _main.Report("Type the frame limit as a whole number of FPS, 10 to 1000.", true); Raise(nameof(RtssGameRows)); return false; }
        return Mutate(c =>
        {
            var list = c.Active.System.RtssGameLimits;
            var at = list.FindIndex(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) list[at].Fps = fps;
            else if (!replaceOnly) list.Add(new RtssGameLimit { Exe = exe, Fps = fps });
        }, $"{exe}: {fps} FPS while gamemode is on.");
    }

    void RemoveGameLimit(string exe) => Mutate(c => c.Active.System.RtssGameLimits.RemoveAll(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)), $"{exe}'s frame limit removed.");

    public sealed record LimiterOption(string Label, RtssLimiterMode Value, string Description = "");

    /// <summary>The limiter modes side by side, each with one line (the long comparison is in the page's (i)).</summary>
    public IReadOnlyList<LimiterOption> LimiterModeOptions { get; } = new LimiterOption[]
    {
        new("RTSS's own setting", RtssLimiterMode.Own, "Leave the mode as RTSS has it."), new("Async", RtssLimiterMode.Async, "Strictest limit, lowest latency."),
        new("Front edge sync", RtssLimiterMode.FrontEdgeSync, "Most even frame times, some latency."),
        new("Back edge sync", RtssLimiterMode.BackEdgeSync, "Even frame starts, close to async."), new("NVIDIA Reflex", RtssLimiterMode.Reflex, "Driver limiter (D3D11/12, works with DLSS FG)."),
    };

    /// <summary>RTSS installed / running, read when the page shows (the status card on top).</summary>
    public string RtssStatus
    {
        get
        {
            var (installed, running) = Rtss.State();
            return !installed ? "Not installed" : running ? "Installed · running" : "Installed · not running";
        }
    }

    /// <summary>What the overlay would show with the chosen items, with made-up values (a preview: nothing is read from the game).</summary>
    public IReadOnlyList<string> OsdPreview => RtssOsdPreview.Lines(Sys.RtssOsdItems);

    public RtssLimiterMode SysRtssLimiterMode
    {
        get => Sys.RtssLimiterMode;
        set { if (value != Sys.RtssLimiterMode) SetSystem(s => s.RtssLimiterMode = value, "Saved."); }
    }

    public bool SysDirector
    {
        get => Sys.ThreadDirector;
        set { if (value != Sys.ThreadDirector) SetSystem(s => s.ThreadDirector = value, "Saved."); }
    }

    public IReadOnlyList<int> HeavyThreadOptions { get; } = new[] { 1, 2, 3, 4 };

    public int SysHeavyThreads
    {
        get => Sys.HeavyThreads;
        set { if (value != Sys.HeavyThreads) SetSystem(s => s.HeavyThreads = value, "Saved."); }
    }

    public bool SysMoveBackground
    {
        get => Sys.MoveBackground;
        set { if (value != Sys.MoveBackground) SetSystem(s => s.MoveBackground = value, "Saved."); }
    }

    public bool SysNormalizePriorities
    {
        get => Sys.NormalizePriorities;
        set { if (value != Sys.NormalizePriorities) SetSystem(s => s.NormalizePriorities = value, "Saved."); }
    }

    public bool SysAvoidInterrupts
    {
        get => Sys.AvoidInterrupts;
        set { if (value != Sys.AvoidInterrupts) SetSystem(s => s.AvoidInterrupts = value, "Saved."); }
    }

    public bool SysWifi
    {
        get => Sys.WifiLowLatency;
        set { if (value != Sys.WifiLowLatency) SetSystem(s => s.WifiLowLatency = value, "Saved."); }
    }

    public bool SysAudio
    {
        get => Sys.LowLatencyAudio;
        set { if (value != Sys.LowLatencyAudio) SetSystem(s => s.LowLatencyAudio = value, "Saved."); }
    }

    // ---------- timer resolution (all profiles) ----------

    public sealed record TimerModeOption(string Label, TimerMode Value);

    public IReadOnlyList<TimerModeOption> TimerModeOptions { get; } = new TimerModeOption[]
    {
        new("Off (Windows decides)", Core.TimerMode.Off), new("While gamemode is on", Core.TimerMode.Gamemode), new("Always", Core.TimerMode.Always),
    };

    public IReadOnlyList<IntOption> TimerResolutionOptions => new[] { 5000, 5040, 5070, 5100, 5200, 5500, 6000, 7500, 10000 }
        .Union(new[] { _config.Timer.Resolution }).Order().Select(v => new IntOption($"{v / 10000.0:0.0###} ms", v)).ToList();

    public TimerMode TimerMode
    {
        get => _config.Timer.Mode;
        set
        {
            if (value == _config.Timer.Mode) return;
            Mutate(c => c.Timer.Mode = value, value switch
            {
                Core.TimerMode.Off => "Timer resolution left to Windows.",
                Core.TimerMode.Gamemode => "The engine raises the timer resolution while gamemode is on.",
                _ => "The engine keeps the timer resolution raised.",
            });
        }
    }

    public int TimerResolution
    {
        get => _config.Timer.Resolution;
        set { if (value != _config.Timer.Resolution) Mutate(c => c.Timer.Resolution = value, "Saved."); }
    }

    public bool TimerOn => _config.Timer.Mode != Core.TimerMode.Off;

    /// <summary>Without "Global timer resolution requests", Windows 11 applies a process's request to that process only.</summary>
    public string? TimerNote => TimerOn && !Core.TimerResolution.GlobalRequests
        ? "\"Global timer resolution requests\" is off (KOS Toolbox › Windows › Performance): Windows only applies the engine's request to the engine itself. Turn it on there and restart for the timer to apply to games."
        : null;

    public bool SysBackgroundEfficiency
    {
        get => Sys.BackgroundEfficiency;
        set { if (value != Sys.BackgroundEfficiency) SetSystem(s => s.BackgroundEfficiency = value, "Saved."); }
    }

    public sealed record CoresOption(string Label, string Spec);

    /// <summary>This CPU's presets and the saved masks (the same choices as a rule's CPU sets, without "All" and "None").</summary>
    public IReadOnlyList<CoresOption> GameCoresOptions =>
        CpuSpec.Presets(_main.Topology).Select(p => new CoresOption(p.Label, p.Spec))
            .Concat(_config.Masks.Select(m => new CoresOption($"Mask: {m.Name}", CpuSpec.MaskPrefix + m.Name))).ToList();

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
            if (value && pick is null) { _main.Report("This processor has no core groups to pick; make a mask first."); Raise(nameof(SysGameCores)); return; }
            SetSystem(s => { s.GameCores = value; s.GameCoresSpec ??= pick; }, value ? "Games get these cores in gamemode." : "Games keep all cores in gamemode.");
        }
    }

    public string? SysGameCoresSpec
    {
        get => Sys.GameCoresSpec;
        set { if (value is not null && value != Sys.GameCoresSpec) SetSystem(s => s.GameCoresSpec = value, "Saved."); }
    }

    GameListWindow? _gameList;

    /// <summary>Full list (single window; clicking again brings it to the front).</summary>
    void ShowGameList()
    {
        if (_gameList is { IsLoaded: true }) { _gameList.Activate(); return; }
        _gameList = new GameListWindow(_main) { Owner = Application.Current.MainWindow };
        _gameList.Closed += (_, _) => _gameList = null;
        _gameList.Show();
    }

    void AddGame()
    {
        var (ok, name) = Dialog.Prompt("Add game", "Program name of the game (as in Task Manager › Details), like game.exe.", "", Validation.GameNameProblem);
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
                _main.Report(value ? "KOS Governor starts with Windows (rules apply after sign-in)." : "KOS Governor no longer starts with Windows.");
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
