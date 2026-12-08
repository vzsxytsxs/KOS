using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.Views;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

public sealed class RuleRow
{
    public string Title { get; init; } = "";
    public string Summary { get; init; } = "";
    public Thickness Indent { get; init; }
    public FontWeight Weight { get; init; } = FontWeights.Normal;
    public bool IsProcess { get; init; }
    public ICommand? EditCommand { get; init; }
    public ICommand? DeleteCommand { get; init; }
    public ICommand? AddServiceCommand { get; init; }
    public ICommand? AddThreadCommand { get; init; }
    /// <summary>A program gamemode opens: <see cref="Summary"/> is its path, shown as text, not as chips.</summary>
    public bool IsStart { get; init; }
    /// <summary>The summary's parts, one chip each (Gamemode tab).</summary>
    public string[] Chips => IsStart ? [] : Summary.Split(" · ", StringSplitOptions.RemoveEmptyEntries);
}

public sealed class ColumnOption(string key, bool visible, Action<string, bool> changed, string? label = null) : ObservableObject
{
    bool _visible = visible;
    /// <summary>The name saved in the settings (English, never shown translated).</summary>
    public string Key => key;
    /// <summary>What the check box shows.</summary>
    public string Label => label ?? key;
    public bool IsVisible { get => _visible; set { if (Set(ref _visible, value)) changed(key, value); } }
}

/// <summary>
/// Configuration screens (Rules, Masks, Gamemode, General) of the active profile. Every change rereads the file, applies the
/// change, validates and saves right away: the engine rereads on its own and nothing the tray changed is overwritten.
/// </summary>
public sealed partial class ConfigViewModel : ObservableObject
{
    public static readonly string[] ProcessColumns = { "Icon", "PID", "CPU %", "Memory", "GPU %", "VRAM", "CPU Priority", "I/O Priority", "Memory Priority", "Threads", "Status", "Boost", "Eco", "Affinity", "CPU Sets" };
    public static readonly string[] ThreadColumns = { "Description", "Priority", "Base", "I/O", "Memory", "Ideal CPU", "Status", "Boost", "Module" };

    /// <summary>The shown name of a column key above (the keys are saved in the settings, so they stay English).</summary>
    public static string ColumnLabel(string key) => key switch
    {
        "Icon" => Txt.GcColIcon, "Memory" => Txt.GcMemory, "CPU Priority" => Txt.GcCpuPriority, "I/O Priority" => Txt.GcIoPriority,
        "Memory Priority" => Txt.GcMemoryPriority, "Status" => Txt.ColStatus, "Affinity" => Txt.GcAffinity, "Description" => Txt.GcDescription,
        "Priority" => Txt.ColPriority, "Ideal CPU" => Txt.GcIdealCpu, "Module" => Txt.GcModule,
        _ => key, // PID, CPU %, GPU %, VRAM, Threads, Boost, Eco, CPU Sets, Base, I/O: the same in both languages
    };

    readonly MainViewModel _main;
    GovernorConfig _config = new();
    string _tab = "Rules", _search = "";
    bool _enablePhase = true, _capturing;
    /// <summary>Which hotkey "Change" is capturing: gamemode, killswitch, region or full (the screenshot keys).</summary>
    string _captureFor = "gamemode";
    bool? _signIn;
    string? _loadProblem;

    public ConfigViewModel(MainViewModel main)
    {
        _main = main;
        AddRuleCommand = new RelayCommand(() => EditRule(RulesList, null));
        AddFromOpenCommand = new RelayCommand(AddFromOpen);
        AddGamemodeRuleCommand = new RelayCommand(() => EditRule(PhaseList, null));
        AddStartCommand = new RelayCommand(AddStart);
        AddMaskCommand = new RelayCommand(() => EditMask(null));
        AddGameCommand = new RelayCommand(AddGame);
        ShowGameListCommand = new RelayCommand(ShowGameList);
        ShowGameSettingsCommand = new RelayCommand(() => GameSettingsWindow.ShowSingle(_main));
        OpenGamesCommand = new RelayCommand(() =>
        {
            try { KosToolbox.Core.Execution.KosApps.Start("toolbox", "KosToolbox.exe", "--page", "games"); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { _main.Report(ex.Message, true); }
        });
        ImportCommand = new RelayCommand(Import);
        ExportCommand = new RelayCommand(Export);
        ChangeHotkeyCommand = new RelayCommand(() => Capture("gamemode"));
        ResetHotkeyCommand = new RelayCommand(() => Mutate(c => c.Hotkey = new Hotkey(), Txt.GcHotkeyReset));
        ChangeKillswitchHotkeyCommand = new RelayCommand(() => Capture("killswitch"));
        ResetKillswitchHotkeyCommand = new RelayCommand(() => Mutate(c => c.KillswitchHotkey = new GovernorConfig().KillswitchHotkey, Txt.GcKillswitchHotkeyReset));
        StartEngineCommand = new RelayCommand(() => { EngineHost.EnsureRunning(); _main.Report(Txt.GcEngineStarted); });
        StopEngineCommand = new RelayCommand(() => { Names.Signal(Names.Stop); _main.Report(Txt.GcEngineStopped); });
        ChangeRegionHotkeyCommand = new RelayCommand(() => Capture("region"));
        ChangeFullHotkeyCommand = new RelayCommand(() => Capture("full"));
        ResetScreenshotHotkeysCommand = new RelayCommand(ResetScreenshotHotkeys);
        ChooseScreenshotFolderCommand = new RelayCommand(ChooseScreenshotFolder);
        DefaultScreenshotFolderCommand = new RelayCommand(() => Mutate(c => c.Screenshots.Folder = null, Txt.GcScreenshotsGoTo(Txt.GcScreenshotsDefaultFolder)));
        InitReplay();
        InitPanel();
        Load(firstRun: true);
    }

    void Capture(string what) { _captureFor = what; CapturingHotkey = true; }

    public GovernorConfig Config => _config;
    public event Action? ColumnsChanged;

    public ICommand AddRuleCommand { get; }
    public ICommand AddFromOpenCommand { get; }
    public ICommand AddGamemodeRuleCommand { get; }
    public ICommand AddStartCommand { get; }
    public ICommand AddMaskCommand { get; }
    public ICommand AddGameCommand { get; }
    public ICommand ShowGameListCommand { get; }
    public ICommand ShowGameSettingsCommand { get; }
    /// <summary>KOS Toolbox › Games: peripherals, lighting, equalizer, screen and each game's settings in gamemode.</summary>
    public ICommand OpenGamesCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ChangeHotkeyCommand { get; }
    public ICommand ResetHotkeyCommand { get; }
    public ICommand StartEngineCommand { get; }
    public ICommand StopEngineCommand { get; }

    public string? LoadProblem { get => _loadProblem; private set => Set(ref _loadProblem, value); }
    public string ProfileName => _config.Active.Name;

    // ---------- tabs ----------
    public string Tab
    {
        get => _tab;
        set { if (Set(ref _tab, value)) foreach (var n in new[] { nameof(IsRules), nameof(IsMasks), nameof(IsGamemode), nameof(IsRtss), nameof(IsGeneral), nameof(IsDirector), nameof(IsReplay), nameof(IsPanel) }) Raise(n); if (value == "Replay") ProbeReplay(); }
    }
    public bool IsRules { get => _tab == "Rules"; set { if (value) Tab = "Rules"; } }
    public bool IsMasks { get => _tab == "Masks"; set { if (value) Tab = "Masks"; } }
    public bool IsGamemode { get => _tab == "Gamemode"; set { if (value) Tab = "Gamemode"; } }
    public bool IsRtss { get => _tab == "Rtss"; set { if (value) Tab = "Rtss"; } }
    public bool IsDirector { get => _tab == "Director"; set { if (value) Tab = "Director"; } }
    public bool IsGeneral { get => _tab == "General"; set { if (value) Tab = "General"; } }
    public bool IsReplay { get => _tab == "Replay"; set { if (value) Tab = "Replay"; } }
    public bool IsPanel { get => _tab == "Panel"; set { if (value) Tab = "Panel"; } }

    public string RuleSearch { get => _search; set { if (Set(ref _search, value ?? "")) Raise(nameof(RuleRows)); } }

    static List<ProcessRule> RulesList(Profile p) => p.Rules;
    List<ProcessRule> PhaseList(Profile p) => _enablePhase ? p.OnEnable.Rules : p.OnDisable.Rules;
    GamemodePhase Phase(Profile p) => _enablePhase ? p.OnEnable : p.OnDisable;

    public IReadOnlyList<RuleRow> RuleRows => Rows(RulesList, _search).ToList();
    public IReadOnlyList<RuleRow> GamemodeRows => StartRows().Concat(Rows(PhaseList, "")).ToList();

    // Gamemode tabs: "While it is on" (the Windows actions) or one of the two rule phases. View only, not saved.
    bool _showActions = true;
    public bool ShowGamemodeActions { get => _showActions; set { if (value && !_showActions) { _showActions = true; RaisePhase(); } } }
    public bool IsEnableTab { get => !_showActions && _enablePhase; set { if (value) { _showActions = false; _enablePhase = true; RaisePhase(); } } }
    public bool IsDisableTab { get => !_showActions && !_enablePhase; set { if (value) { _showActions = false; _enablePhase = false; RaisePhase(); } } }

    public bool IsEnablePhase { get => _enablePhase; set { if (value && !_enablePhase) { _enablePhase = true; RaisePhase(); } } }
    public bool IsDisablePhase { get => !_enablePhase; set { if (value && _enablePhase) { _enablePhase = false; RaisePhase(); } } }
    public string PhaseHint => _enablePhase ? Txt.GcPhaseHintOn : Txt.GcPhaseHintOff;

    void RaisePhase()
    {
        Raise(nameof(IsEnablePhase));
        Raise(nameof(IsDisablePhase));
        Raise(nameof(ShowGamemodeActions));
        Raise(nameof(IsEnableTab));
        Raise(nameof(IsDisableTab));
        Raise(nameof(GamemodeRows));
        Raise(nameof(PhaseHint));
    }

    // ---------- load and save ----------

    void Load(bool firstRun = false)
    {
        try
        {
            var fresh = !File.Exists(ConfigStore.FilePath);
            _config = ConfigStore.Load();
            LoadProblem = null;
            if (firstRun && fresh) ImportToolboxRules();
        }
        catch (Exception ex)
        {
            _config = new GovernorConfig();
            LoadProblem = Txt.GcConfigUnreadable(ex.Message);
            Log.Error("Loading the configuration failed", ex);
        }
        RaiseAll();
    }

    void ImportToolboxRules()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KOS", "Toolbox", "process-rules.json");
        var rules = ConfigStore.FromToolbox(path);
        if (rules.Count == 0) return;
        try
        {
            _config.Active.Rules.AddRange(rules);
            ConfigStore.Save(_config);
            Log.Info($"Imported {rules.Count} rule(s) from the toolbox's Processes page.");
        }
        catch (Exception ex)
        {
            _config = new GovernorConfig();
            Log.Warn($"The toolbox's rules weren't imported: {ex.Message}");
        }
    }

    public void Reload() => Load();

    void RaiseAll()
    {
        foreach (var n in new[] { nameof(ProfileName), nameof(RuleRows), nameof(GamemodeRows), nameof(MaskRows), nameof(HotkeyText), nameof(KillswitchHotkeyText), nameof(GuiInterval), nameof(AutoGamemode),
                     nameof(AutoOffDelay), nameof(AutoOpensPrograms), nameof(GameListText), nameof(GameRows),
                     nameof(EngineInterval), nameof(SessionReport), nameof(ProcessColumnOptions), nameof(ThreadColumnOptions), nameof(StartWithWindows), nameof(SignInProblem),
                     nameof(ScreenshotsOn), nameof(RegionHotkeyText), nameof(FullHotkeyText), nameof(ScreenshotFolderText), nameof(ScreenshotFormat) })
            Raise(n);
        foreach (var n in SystemNames) Raise(n);
        RaiseReplay();
        RaisePanel();
        ColumnsChanged?.Invoke();
        _main.ApplyInterval(_config.General.GuiIntervalMs);
    }

    /// <summary>Rereads the file, applies <paramref name="change"/>, validates and saves. False (with the message in the bar) if it failed.</summary>
    public bool Mutate(Action<GovernorConfig> change, string? done = null)
    {
        try
        {
            var fresh = ConfigStore.Load();
            change(fresh);
            ConfigStore.Save(fresh);
            _config = fresh;
            LoadProblem = null;
            RaiseAll();
            if (done is not null) _main.Report(done);
            return true;
        }
        catch (Exception ex)
        {
            _main.Report(ex.Message, true);
            Load();
            return false;
        }
    }

    static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, ConfigStore.Json), ConfigStore.Json)!;

}
