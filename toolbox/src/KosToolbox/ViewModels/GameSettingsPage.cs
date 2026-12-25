using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using KosGovernor.Core;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Storage;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using Log = KosToolbox.Core.Persistence.Log;

namespace KosToolbox.ViewModels;

/// <summary>A device the Games page can set in gamemode, as read from it now: DPI range (0 = none), polling rates, light effects.</summary>
public sealed record GameDevice(ushort VendorId, ushort ProductId, string Name, string Kind, int DpiMin, int DpiMax, IReadOnlyList<int> PollingRates,
    IReadOnlyList<LightingEffect> Effects, bool CanTurnLightOff, bool IsDock)
{
    public bool HasDpi => DpiMax > 0;
    public bool HasLight => CanTurnLightOff || Effects.Count > 0;
}

/// <summary>An output device the equalizer is on for: its profiles and the one it plays in gamemode (null = its usual one).</summary>
public sealed record EqOutput(string EndpointId, string Name, IReadOnlyList<string> Profiles, string? Gamemode);

/// <summary>One session in the history's FPS trend: its height (the highest = 48), its line, whether a driver or Windows change came before it.</summary>
public sealed record HistoryBar(double Height, string Tooltip, bool Marked);

/// <summary>Option of a choice box: its text and the value it stands for (null = inherited / don't change).</summary>
public sealed record GameChoice(string Text, object? Value)
{
    public override string ToString() => Text;
}

/// <summary>
/// Every game (no tile) or one game's page. The same tabs (Performance, Display, Peripherals, Audio; a game also has Overview) and the same
/// fields; a game keeps only what differs from Every game. Every game is the one editor of what gamemode does for any game: the GPU profiles
/// for gamemode on and off (gamemode-gpu.json), each device's DPI, polling rate and lighting (gamemode-peripheral.json), each output device's
/// equalizer profile (equalizer.json) and the screen (config.json EveryGame). A game's settings are config.json AutoGamemode.PerGame (and
/// its GPU profile for this card in gamemode-gpu.json). The files are the same as before Phase 17; only where they are edited changed.
/// </summary>
public sealed class GameSettingsPage : ObservableObject
{
    readonly GamesPageViewModel _page;
    readonly IGamesHost _host;
    readonly GameTile? _tile;
    bool _auto, _busy;
    int _pending;
    Dictionary<GameField, string> _loaded = new();
    string? _progress;
    GameTab? _tab;

    // what the fields were built from
    GovernorConfig _config = new();
    PerGameSettings? _own;
    bool _ownConverted;
    GamemodePeripheral? _peripherals;
    List<(GameDevice Device, bool Connected, NumberField? Dpi, ChoiceField? Polling, LightingField? Light)> _devices = new();
    List<(EqOutput Output, ChoiceField Field)> _outputs = new();
    ChoiceField? _profile, _gpu, _gpuOff, _replay, _hdr, _mode, _eq, _latency;
    KosToolbox.Core.Gpu.LowLatency _latencyNow;
    string? _latencyOf; // the program they were read for: another can be chosen before the page is read again
    /// <summary>The driver takes over a second for a change, so it runs beside the window, one at a time.</summary>
    internal Task Driving { get; private set; } = Task.CompletedTask;
    NumberField? _fps;
    SliderField? _vibrance;

    internal GameSettingsPage(GamesPageViewModel page, IGamesHost host, GameTile? tile)
    {
        (_page, _host, _tile) = (page, host, tile);
        PlayCommand = new RelayCommand(Play, () => tile is not null && Launch is not null);
        OpenFolderCommand = new RelayCommand(() => _host.OpenFolder(Game!.Folder), () => tile is not null && Directory.Exists(Game!.Folder));
        StorageCommand = new RelayCommand(() => { if (GameLaunch.Storage(Game!) is { } c) Report(_host.Start(c)); }, () => tile is not null && GameLaunch.Storage(Game!) is not null);
        CompressCommand = new AsyncCommand(() => Compress("XPRESS8K"), () => tile is not null && !_busy && FolderCompression.Problem(Game!.Folder) is null);
        UncompressCommand = new AsyncCommand(() => Compress(null), () => tile is not null && !_busy && FolderCompression.Problem(Game!.Folder) is null);
        ChooseProgramCommand = new RelayCommand(ChooseProgram);
        ChooseImageCommand = new AsyncCommand(() => SetImage(pick: true), () => tile is not null);
        RemoveImageCommand = new AsyncCommand(() => SetImage(pick: false), () => tile is not null && _host.HasOwnImage(tile.Game));
        SaveCommand = new RelayCommand(Save, () => tile is null || Program is not null);
        ResetAllCommand = new RelayCommand(ResetAll, () => tile is not null && Program is not null);
        RemoveCommand = new RelayCommand(Remove, () => tile is not null && Game!.Launcher == "Added");
        SelectTabCommand = new RelayCommand(p => { if (p is GameTab t) SelectedTab = t; });
        OpenGovernorCommand = new RelayCommand(() => _host.OpenGovernor());
        BackCommand = new RelayCommand(() => _page.Detail = null);
    }

    public bool IsGame => _tile is not null;
    public bool IsEveryGame => _tile is null;
    public LibraryGame? Game => _tile?.Game;
    public string Title => _tile?.Name ?? Txt.EveryGame;
    public string Subtitle => _tile is null ? Txt.EveryGameSubtitle
        : string.Join(" · ", new[] { Game!.Launcher, Txt.GameLastPlayed(Game.LastPlayed), Program is { } p ? p + ".exe" : null }.OfType<string>());
    public ImageSource? Cover => _tile?.Cover;
    public ImageSource? Icon => _tile?.Icon;
    public string Initial => _tile?.Initial ?? "";
    public string? Program => _tile?.Program;
    public string ProgramText => Program is { } p ? Txt.GameProgram(p) : Txt.GameProgramUnknown(Game?.Launcher ?? "");
    public bool ProgramKnown => Program is not null;
    public string Folder => Game?.Folder ?? "";
    public LaunchCommand? Launch => Game is null ? null : GameLaunch.For(Game, out _);
    public bool HasStorage => Game is not null && GameLaunch.Storage(Game) is not null;
    public bool IsAdded => Game?.Launcher == "Added";
    public string? Progress { get => _progress; private set => Set(ref _progress, value); }

    public ICommand PlayCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand StorageCommand { get; }
    public ICommand CompressCommand { get; }
    public ICommand UncompressCommand { get; }
    public ICommand ChooseProgramCommand { get; }
    public ICommand ChooseImageCommand { get; }
    public ICommand RemoveImageCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand ResetAllCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand SelectTabCommand { get; }
    public ICommand OpenGovernorCommand { get; }
    public ICommand BackCommand { get; }

    public IReadOnlyList<GameTab> Tabs { get; private set; } = [];
    public GameTab? SelectedTab
    {
        get => _tab;
        set
        {
            if (value is null || !Set(ref _tab, value)) return;
            foreach (var t in Tabs) t.IsSelected = t == value;
            // Every game is one list: the subject named is the one open
            if (IsEveryGame) foreach (var t in Tabs) foreach (var g in t.Groups) g.IsOpen = t == value;
        }
    }
    /// <summary>Opens a tab by its key (links from the GPU and Peripherals pages, the equalizer, the command line).</summary>
    public void SelectTab(string key) { if (Tabs.FirstOrDefault(t => t.Key == key) is { } t) SelectedTab = t; }
    /// <summary>How many of the game's settings are its own (the grid's badge shows the same number).</summary>
    public int OwnCount => Tabs.Sum(t => t.OwnCount);
    /// <summary>Every game's list: every subject's groups, in the tabs' order.</summary>
    public IReadOnlyList<FieldGroup> Groups { get; private set; } = [];
    /// <summary>How many fields differ from what was read (or last saved): what the page's pending bar counts.</summary>
    public int PendingCount { get => _pending; private set { if (Set(ref _pending, value)) PendingChanged?.Invoke(); } }
    public event Action? PendingChanged;

    void Loaded()
    {
        _loaded = Tabs.SelectMany(t => t.Fields).ToDictionary(f => f, f => f.Token);
        PendingCount = 0;
    }

    // ---------- turns gamemode on ----------
    public bool AutoGamemode
    {
        get => _auto;
        set
        {
            if (_auto == value || Game is null) return;
            var id = Game.Id;
            if (_page.Mutate(c =>
                {
                    var off = c.AutoGamemode.LibraryOff ??= new();
                    off.RemoveAll(x => x == id);
                    if (!value) off.Add(id);
                    if (off.Count == 0) c.AutoGamemode.LibraryOff = null;
                }) is { } problem) { Toasts.Show(problem, ToastKind.Error); Raise(); return; }
            _auto = value;
            Raise();
            Toasts.Show(value ? Txt.GameAutoOn(Title) : Txt.GameAutoOff(Title), ToastKind.Success);
        }
    }

    // ---------- anti-cheat (Overview) ----------
    bool _noAntiCheat;
    GameAntiCheatState? _antiCheat;
    string _antiCheatText = Txt.GameAntiCheatChecking;
    /// <summary>The user says this library game has none (AutoGamemode.NoAntiCheat); saved at once, like the switch above.</summary>
    public bool NoAntiCheat
    {
        get => _noAntiCheat;
        set
        {
            if (_noAntiCheat == value || Game is null) return;
            var id = Game.Id;
            if (_page.Mutate(c => c.AutoGamemode.SetNoAntiCheat(id, value)) is { } problem) { Toasts.Show(problem, ToastKind.Error); Raise(); return; }
            _noAntiCheat = value;
            Raise();
            ShowAntiCheat();
            Toasts.Show(Txt.GameAntiCheatSaved(Title, value), ToastKind.Success);
        }
    }
    /// <summary>It can always be taken back; it is asked for only where it can matter (nothing found in the folder).</summary>
    public bool CanSayNoAntiCheat => Game is not null && (_noAntiCheat || _antiCheat?.Scan.Clean == true);
    public string AntiCheatText { get => _antiCheatText; private set => Set(ref _antiCheatText, value); }

    void ShowAntiCheat()
    {
        AntiCheatText = _antiCheat is not { } a ? Txt.GameAntiCheatChecking : AntiCheatLine(a, _noAntiCheat);
        Raise(nameof(CanSayNoAntiCheat));
    }

    /// <summary>What holds in this game and why, the strongest reason first.</summary>
    internal static string AntiCheatLine(GameAntiCheatState a, bool marked) => a.Mode switch
    {
        AntiCheatMode.Off => Txt.GameAntiCheatOff,
        AntiCheatMode.On => Txt.GameAntiCheatAlwaysOn,
        _ => a.Scan.Found.Count > 0 ? Txt.GameAntiCheatFound(a.Scan.Found) : a.Scan.Problem is { } why ? Txt.GameAntiCheatUnread(why)
            : a.Loaded.Count > 0 ? Txt.GameAntiCheatLoaded(a.Loaded) : marked ? Txt.GameAntiCheatNoneFree : Txt.GameAntiCheatNoneSafe,
    };

    internal Task AntiCheatRead { get; private set; } = Task.CompletedTask;

    /// <summary>Looks through the game's folder (seconds for a big one): the page is already open meanwhile.</summary>
    async Task LoadAntiCheatAsync()
    {
        if (Game is not { } game) return;
        try { _antiCheat = await Task.Run(() => _host.AntiCheat(game)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Games: anti-cheats of {game.Name} not read: {ex.Message}"); _antiCheat = new(AntiCheatMode.Auto, new([], ex.Message), []); }
        ShowAntiCheat();
    }

    // ---------- history (Overview) ----------
    public IReadOnlyList<string> HistoryLines { get; private set; } = [];
    public IReadOnlyList<string> HistoryMarks { get; private set; } = [];
    public IReadOnlyList<HistoryBar> Trend { get; private set; } = [];
    public bool HasHistory => HistoryLines.Count > 0;
    public bool HasTrend => Trend.Count > 1;
    const int ShownSessions = 12, TrendSessions = 20;

    void LoadHistory()
    {
        if (Game is null) return;
        GameHistoryFile file;
        try { file = _host.History(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { file = new(); }
        var sessions = GameHistory.For(file, Program is { } p ? Game.Programs.Append(p) : Game.Programs);
        HistoryLines = sessions.Take(ShownSessions).Select(s => Txt.GameHistoryLine(s.Start, s.Minutes, s.Fps, s.Low1, s.CpuTemp, s.GpuTemp)).ToList();
        var marks = GameHistory.Marks(sessions);
        HistoryMarks = marks.Select(m => m.Dropped ? Txt.GameHistoryDrop(m.What, m.To, m.FpsBefore!.Value, m.FpsAfter!.Value) : Txt.GameHistoryChange(m.What, m.From, m.To)).ToList();
        var measured = sessions.Where(s => s.Fps is not null).Take(TrendSessions).Reverse().ToList();
        var max = measured.Count == 0 ? 1 : measured.Max(s => s.Fps!.Value);
        var changed = marks.Select(m => m.Start).ToHashSet();
        Trend = measured.Select(s => new HistoryBar(Math.Max(2, 48 * s.Fps!.Value / max), Txt.GameHistoryLine(s.Start, s.Minutes, s.Fps, s.Low1, s.CpuTemp, s.GpuTemp), changed.Contains(s.Start))).ToList();
    }

    // ---------- reading ----------
    /// <summary>What the page is built from, read off the UI thread (devices are asked what they can do).</summary>
    sealed record Snapshot(GovernorConfig Config, (IReadOnlyList<string> Names, string? Unavailable) Gpu, (string? On, string? Off) GamemodeGpu,
        string? VibranceWhy, string? HdrWhy, IReadOnlyList<DisplayModeSetting> Modes, IReadOnlyList<GameDevice> Devices, GamemodePeripheral? Peripherals,
        IReadOnlyList<EqOutput> Outputs, IReadOnlyList<string> EqProfiles, (bool Installed, bool Running) Rtss, (KosToolbox.Core.Gpu.LowLatency Now, IReadOnlyList<KosToolbox.Core.Gpu.LowLatency> Offers)? LowLatency);

    Snapshot Read()
    {
        GovernorConfig config;
        try { config = _host.LoadGovernor(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { config = new GovernorConfig(); Log.Warn($"Games: the Governor config can't be read: {ex.Message}"); }
        return new(config, _host.GpuProfiles(), _host.GamemodeGpu(), _host.VibranceUnavailable(), _host.HdrUnavailable(), _host.DisplayModes(), _host.Devices(),
            _host.PeripheralConfig(), _host.EqOutputs(), _host.EqualizerProfiles(), _host.Rtss(), Program is { } p ? _host.LowLatency(p) : null);
    }

    /// <summary>Reads everything and builds the tabs (the tab that was open stays open).</summary>
    public async Task LoadAsync()
    {
        var s = await Task.Run(Read);
        Build(s);
        AntiCheatRead = LoadAntiCheatAsync(); // not waited for: a big folder takes seconds
    }

    void Build(Snapshot s)
    {
        var key = _tab?.Key;
        var open = Groups.Where(g => g.IsOpen).Select(g => g.Heading).ToHashSet();
        _config = s.Config;
        _peripherals = s.Peripherals;
        var game = _tile is not null;
        _own = Program is { } p ? Copy(_config.AutoGamemode.SettingsFor(p)) : null;
        // an old one-for-every-device value is shown and saved per device (the devices it reached); where they can't be read it stays as it is
        _ownConverted = _own?.Migrate(_peripherals?.Devices) == true;
        _auto = Game is null || _config.AutoGamemode.LibraryOff?.Contains(Game.Id) != true;
        _noAntiCheat = Game is not null && _config.AutoGamemode.NoAntiCheat?.Contains(Game.Id) == true;
        var every = _config.EveryGame ?? new();
        var own = _own ?? new PerGameSettings();

        var tabs = new List<GameTab>();
        if (game) tabs.Add(new GameTab("overview", Txt.TabOverview, []));

        // Performance
        var perf = new List<GameField>();
        var gpuWhy = s.Gpu.Unavailable ?? (s.Gpu.Names.Count == 0 ? Txt.GameGpuNoProfiles : null);
        var gpus = s.Gpu.Names.Select(n => new GameChoice(n, n)).ToList();
        _profile = _gpuOff = _replay = _latency = null;
        _fps = null;
        if (game)
        {
            _profile = new ChoiceField(Txt.GameProfileLabel, true, _config.Active.Name, _config.Profiles.Where(x => x != _config.Active).Select(x => new GameChoice(x.Name, x.Name)), own.Profile);
            perf.Add(_profile);
            _gpu = new ChoiceField(Txt.GameGpuLabel, true, s.GamemodeGpu.On ?? Txt.GpuGamemodeNone, gpus, own.GpuProfile, gpuWhy);
            perf.Add(_gpu);
            _fps = new NumberField(Txt.GameFpsLabel, true, Txt.GameFpsDefault(_config.Active.System.RtssFrameLimit), own.FpsLimit, 10, 1000);
            RtssNote(_fps, s.Rtss);
            perf.Add(_fps);
            _replay = new ChoiceField(Txt.GameReplayLabel, true, Txt.GameReplayAsSet, [new(Txt.GameReplayOn, true), new(Txt.GameReplayOff, false)], own.Replay);
            perf.Add(_replay);
            // Kept in the driver, not in the Governor's config, so it doesn't count among the game's own settings; no NVIDIA card, no line.
            if (s.LowLatency is { } latency)
            {
                (_latencyNow, _latencyOf) = (latency.Now, Program);
                _latency = new ChoiceField(Txt.GameLowLatencyLabel, false, Txt.GameLowLatencyDefault, latency.Offers.Where(m => m != KosToolbox.Core.Gpu.LowLatency.Default).Select(m => new GameChoice(m == KosToolbox.Core.Gpu.LowLatency.On ? Txt.GameLowLatencyOn : "Ultra", m)),
                    latency.Now == KosToolbox.Core.Gpu.LowLatency.Default ? null : latency.Now);
                perf.Add(_latency);
            }
        }
        else
        {
            _gpu = new ChoiceField(Txt.EveryGpuOn, false, Txt.GpuGamemodeNone, gpus, s.GamemodeGpu.On, gpuWhy);
            _gpuOff = new ChoiceField(Txt.EveryGpuOff, false, Txt.GpuGamemodeBack, gpus, s.GamemodeGpu.Off, gpuWhy);
            perf.Add(_gpu);
            perf.Add(_gpuOff);
        }
        var perfNote = s.LowLatency is { } l && _latency is not null ? Txt.GameLowLatencyNote(Program + ".exe", l.Offers.Contains(KosToolbox.Core.Gpu.LowLatency.Ultra)) + "\n\n" + Txt.PerfFooter : Txt.PerfFooter;
        tabs.Add(new GameTab("performance", Txt.TabPerformance, [new FieldGroup(null, null, perf)], perfNote));

        // Display
        string Pct(int? v) => v is { } x ? $"{x} %" : Txt.DontChange;
        string OnOff(bool? v) => v is { } x ? x ? Txt.GameHdrOn : Txt.GameHdrOff : Txt.DontChange;
        _vibrance = new SliderField(Txt.GameVibranceLabel, game, game ? every.Vibrance : null, game ? Pct(every.Vibrance) : Txt.DontChange, game ? own.Vibrance : every.Vibrance, s.VibranceWhy);
        _hdr = new ChoiceField(Txt.GameHdrLabel, game, game ? OnOff(every.Hdr) : Txt.DontChange, [new(Txt.GameHdrOn, true), new(Txt.GameHdrOff, false)], game ? own.Hdr : every.Hdr, s.HdrWhy);
        _mode = new ChoiceField(Txt.GameModeLabel, game, game ? every.DisplayMode?.ToString() ?? Txt.DontChange : Txt.DontChange,
            s.Modes.Select(m => new GameChoice(m.ToString(), m)), game ? own.DisplayMode : every.DisplayMode, s.Modes.Count == 0 ? Txt.DisplayModesNone : null);
        tabs.Add(new GameTab("display", Txt.TabDisplay, [new FieldGroup(null, null, [_vibrance, _hdr, _mode])]));

        // Peripherals: the connected devices, then those only the files name (not connected: dimmed, kept)
        _devices = new();
        var cards = new List<FieldGroup>();
        var known = s.Devices.Select(d => (d, true)).ToList();
        foreach (var e in _peripherals?.Devices ?? [])
            if (!known.Any(k => k.d.VendorId == e.VendorId && k.d.ProductId == e.ProductId)) known.Add((Offline(e.VendorId, e.ProductId, e.Name, e), false));
        foreach (var g in own.Devices ?? [])
            if (!known.Any(k => k.d.VendorId == g.VendorId && k.d.ProductId == g.ProductId)) known.Add((Offline(g.VendorId, g.ProductId, g.Name, null), false));
        foreach (var (d, connected) in known)
        {
            var entry = _peripherals?.Devices.FirstOrDefault(e => e.VendorId == d.VendorId && e.ProductId == d.ProductId);
            var mine = own.OwnDevice(d.VendorId, d.ProductId);
            var fields = new List<GameField>();
            NumberField? dpi = null;
            ChoiceField? polling = null;
            LightingField? light = null;
            if (d.HasDpi && (connected || entry?.Dpi is not null || mine?.Dpi is not null))
                fields.Add(dpi = new NumberField(Txt.GameDpiField, game, game ? entry?.Dpi?.ToString() ?? Txt.DontChange : Txt.DontChange, game ? mine?.Dpi : entry?.Dpi, d.DpiMin, d.DpiMax));
            if (d.PollingRates.Count > 0 && (connected || entry?.PollingHz is not null || mine?.PollingHz is not null))
                fields.Add(polling = new ChoiceField(Txt.GamePollingLabel, game, game ? Hz(entry?.PollingHz) : Txt.DontChange,
                    d.PollingRates.Select(hz => new GameChoice($"{hz} Hz", hz)), game ? mine?.PollingHz : entry?.PollingHz));
            if (d.IsDock && !game) fields.Add(light = DockRing(entry));
            else if (!d.IsDock && d.HasLight && (connected || entry?.Effect is not null || entry?.Brightness == 0 || mine?.Lighting is not null))
                fields.Add(light = Light(d, game, entry, mine));
            if (fields.Count == 0) continue;
            _devices.Add((d, connected, dpi, polling, light));
            cards.Add(new FieldGroup(d.Name, connected ? d.Kind : Txt.PeriDeviceOff(d.Kind), fields, isOff: !connected));
        }
        tabs.Add(new GameTab("peripherals", Txt.TabPeripherals, cards, empty: Txt.PeriNoneForGamemode));

        // Audio
        _outputs = new();
        _eq = null;
        var audio = new List<FieldGroup>();
        if (game)
        {
            _eq = new ChoiceField(Txt.EqProfileField, true, Txt.EqEachDevice, s.EqProfiles.Select(n => new GameChoice(n, n)), own.Equalizer);
            audio.Add(new FieldGroup(Txt.AudioEveryOutput, Txt.AudioPlayback, [_eq]));
        }
        else
            foreach (var o in s.Outputs)
            {
                var f = new ChoiceField(Txt.EqProfileField, false, Txt.DontChange, o.Profiles.Select(n => new GameChoice(n, n)), o.Gamemode);
                _outputs.Add((o, f));
                audio.Add(new FieldGroup(o.Name, Txt.AudioPlayback, [f]));
            }
        tabs.Add(new GameTab("audio", Txt.TabAudio, audio, game ? Txt.AudioEveryOutputNote : null, game ? null : Txt.EqNoDevices));

        Tabs = tabs;
        foreach (var t in tabs) foreach (var g in t.Groups) g.Heading = g.Title ?? t.Title;
        Groups = tabs.SelectMany(t => t.Groups).ToList();
        foreach (var f in tabs.SelectMany(t => t.Fields))
            f.Changed += () => { Raise(nameof(OwnCount)); PendingCount = _loaded.Count(p => p.Key.Token != p.Value); };
        Loaded();
        LoadHistory();
        Raise(string.Empty);
        SelectedTab = tabs.FirstOrDefault(t => t.Key == key) ?? tabs[0];
        // read again after a save or a discard: the groups the user had open stay open
        if (open.Count > 0) foreach (var g in Groups) g.IsOpen = open.Contains(g.Heading);
    }

    static string Hz(int? hz) => hz is { } x ? $"{x} Hz" : Txt.DontChange;

    /// <summary>A device only the files name: what it was set to is all that's known; its card is shown dimmed and kept as it is.</summary>
    static GameDevice Offline(ushort vid, ushort pid, string name, GamemodePeripheralEntry? e) =>
        new(vid, pid, name, Txt.PeriKindOther, Validation.MinDpi, Validation.MaxDpi, Validation.PollingRates, [LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum], true, e?.DockBattery is not null);

    static LightingField Light(GameDevice d, bool game, GamemodePeripheralEntry? entry, PerGameDevice? mine)
    {
        var options = new List<GameChoice>();
        if (d.CanTurnLightOff || d.Effects.Count > 0) options.Add(new(Txt.LightingEffectName(LightingEffect.Off), LightingEffect.Off));
        options.AddRange(d.Effects.Where(e => e is not LightingEffect.Off and not LightingEffect.Other).Select(e => new GameChoice(Txt.LightingEffectName(e), e)));
        LightingEffect? every = entry?.Brightness == 0 ? LightingEffect.Off : entry?.Effect;
        var everyText = every is { } fx ? Txt.LightingEffectName(fx) + (entry?.Color is { } c && fx is LightingEffect.Static or LightingEffect.Breathing ? $" · {c:X6}" : "") : Txt.DontChange;
        return game
            ? new LightingField(Txt.GameLightingLabel, true, everyText, options, mine?.Lighting, mine?.Color ?? entry?.Color)
            : new LightingField(Txt.GameLightingLabel, false, Txt.DontChange, options, every, entry?.Color);
    }

    /// <summary>A dock's ring (Every game only): off, the mouse battery level, or its own light.</summary>
    static LightingField DockRing(GamemodePeripheralEntry? e)
    {
        object? value = e?.Brightness == 0 ? "off" : e?.DockBattery switch { true => "battery", false => "own", _ => null };
        return new LightingField(Txt.PeriDockRing, false, Txt.DontChange,
            [new(Txt.PeripheralGamemodeRingOffShort, "off"), new(Txt.PeriRingBattery, "battery"), new(Txt.PeriRingOwn, "own")], value, null);
    }

    void RtssNote(NumberField fps, (bool Installed, bool Running) rtss)
    {
        if (!rtss.Installed) { fps.Note = Txt.RtssNotInstalled; return; }
        if (rtss.Running) return;
        fps.Note = Txt.RtssNotRunning;
        fps.NoteAction = Txt.RtssStart;
        // the Governor's own way: RivaTuner started as the signed-in user
        fps.NoteCommand = new RelayCommand(() =>
        {
            if (_host.StartRtss() is { } why) { Toasts.Show(Txt.RtssNotStarted(why), ToastKind.Error); return; }
            Toasts.Show(Txt.RtssStarted, ToastKind.Success);
            fps.Note = null;
            fps.NoteAction = null;
        });
    }

    static PerGameSettings? Copy(PerGameSettings? g) => g is null ? null
        : System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(g, GovernorJson.Default.PerGameSettings), GovernorJson.Default.PerGameSettings);

    // ---------- saving ----------
    /// <summary>The game's settings from the fields; null with the problem when a value isn't one.</summary>
    internal PerGameSettings? GameSettings(out string? problem)
    {
        problem = null;
        string? bad = null;
        int? Number(NumberField? f) { if (f is null) return null; var v = f.Value(out var why); bad ??= why; return v; }
        var s = new PerGameSettings
        {
            Name = GameList.Key(Program!), Profile = _profile?.Value as string, GpuProfile = _gpu!.Available ? _gpu.Value as string : null,
            FpsLimit = Number(_fps), Replay = _replay?.Value as bool?,
            Vibrance = _vibrance!.Available ? _vibrance.Value : null, Hdr = _hdr!.Available ? _hdr.Value as bool? : null,
            DisplayMode = _mode!.Value as DisplayModeSetting, Equalizer = _eq?.Value as string,
        };
        if (!_ownConverted && _own?.HasOldDeviceValues == true) (s.Dpi, s.PollingHz, s.Lighting, s.Color) = (_own.Dpi, _own.PollingHz, _own.Lighting, _own.Color); // couldn't be converted: kept as they were
        foreach (var (d, connected, dpi, polling, light) in _devices)
        {
            if (!connected) { if (_own?.OwnDevice(d.VendorId, d.ProductId) is { } kept) (s.Devices ??= new()).Add(kept); continue; } // not connected: kept as it is
            var mine = new PerGameDevice { VendorId = d.VendorId, ProductId = d.ProductId, Name = d.Name, Dpi = Number(dpi), PollingHz = polling?.Value as int?, Lighting = light?.Value as LightingEffect? };
            if (light?.HasColor == true) mine.Color = light.ColorValue() ?? Bad(Txt.PeripheralColorInvalid);
            if (!mine.IsEmpty) (s.Devices ??= new()).Add(mine);
        }
        // a device the game names but this PC doesn't list at all (no card): kept as it is
        foreach (var kept in _own?.Devices ?? [])
            if (!_devices.Any(x => x.Device.VendorId == kept.VendorId && x.Device.ProductId == kept.ProductId)) (s.Devices ??= new()).Add(kept);
        problem = bad;
        return bad is null ? s : null;

        int? Bad(string why) { bad ??= why; return null; }
    }

    /// <summary>The pending bar's Apply.</summary>
    internal void Save()
    {
        if (_tile is null) { SaveEveryGame(); return; }
        if (Program is null) { Toasts.Show(Txt.GameNeedsProgram, ToastKind.Warning); return; }
        if (GameSettings(out var problem) is not { } s) { Toasts.Show(problem!, ToastKind.Warning); return; }
        if (Store(s) is { } failed) { Toasts.Show(failed, ToastKind.Error); return; }
        var latency = _latency?.Value as KosToolbox.Core.Gpu.LowLatency? ?? KosToolbox.Core.Gpu.LowLatency.Default;
        var changed = _latency is not null && _latencyOf == Program && latency != _latencyNow;
        _latencyNow = latency;
        _page.Recount();
        Loaded();
        if (changed) Driving = SetLatencyAsync(Driving, Program, latency, Txt.GamePanelSaved(Title));
        else Toasts.Show(Txt.GamePanelSaved(Title), ToastKind.Success);
    }

    async Task SetLatencyAsync(Task before, string program, KosToolbox.Core.Gpu.LowLatency mode, string done, bool reload = false)
    {
        await before;
        try { await Task.Run(() => _host.SetLowLatency(program, mode)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Toasts.Show(ex.Message, ToastKind.Error); if (Program == program) await LoadAsync(); return; } // the rest is saved; the page shows what the driver has
        Toasts.Show(done, ToastKind.Success);
        // Default puts back what was there, which can be a mode itself.
        if (Program == program && (reload || mode == KosToolbox.Core.Gpu.LowLatency.Default && PendingCount == 0)) await LoadAsync();
    }

    void ResetAll()
    {
        if (Program is null) return;
        if (Store(new PerGameSettings { Name = GameList.Key(Program) }) is { } failed) { Toasts.Show(failed, ToastKind.Error); return; }
        _page.Recount();
        if (_latency is not null && _latencyOf == Program && _latencyNow != KosToolbox.Core.Gpu.LowLatency.Default) Driving = SetLatencyAsync(Driving, Program, KosToolbox.Core.Gpu.LowLatency.Default, Txt.GamePanelCleared(Title), reload: true);
        else { _ = LoadAsync(); Toasts.Show(Txt.GamePanelCleared(Title), ToastKind.Success); }
    }

    /// <summary>Replaces the game's settings (empty ones remove them), then its GPU profile for this card. Null when saved, else why not.</summary>
    string? Store(PerGameSettings s)
    {
        var key = s.Name;
        var problem = _page.Mutate(c =>
        {
            c.AutoGamemode.PerGame?.RemoveAll(g => GameList.Key(g.Name).Equals(key, StringComparison.OrdinalIgnoreCase));
            if (!s.IsEmpty) (c.AutoGamemode.PerGame ??= new()).Add(s);
            if (c.AutoGamemode.PerGame is { Count: 0 }) c.AutoGamemode.PerGame = null;
        });
        if (problem is not null) return problem;
        try { _host.SetGameGpu(key, s.GpuProfile); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return ex.Message; }
        _own = Copy(s);
        _ownConverted = false;
        return null;
    }

    /// <summary>Every game: each file only where its fields changed something, the admin files only as administrator.</summary>
    void SaveEveryGame()
    {
        try
        {
            if (!_host.IsAdmin) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            // the screen (config.json)
            var display = new EveryGameSettings { Vibrance = _vibrance!.Available ? _vibrance.Value : _config.EveryGame?.Vibrance, Hdr = _hdr!.Available ? _hdr.Value as bool? : _config.EveryGame?.Hdr, DisplayMode = _mode!.Value as DisplayModeSetting };
            if (_page.Mutate(c => c.EveryGame = display.IsEmpty ? null : display) is { } failed) throw new InvalidOperationException(failed);
            // the GPU profiles (gamemode-gpu.json)
            if (_gpu!.Available) _host.SetGamemodeGpu(_gpu.Value as string, _gpuOff!.Value as string);
            // each connected device's DPI, polling rate and light (gamemode-peripheral.json): its other gamemode values stay
            var config = _host.PeripheralConfig() ?? new GamemodePeripheral();
            var changed = false;
            foreach (var (d, connected, dpi, polling, light) in _devices)
            {
                if (!connected) continue;
                var e = config.Devices.FirstOrDefault(x => x.VendorId == d.VendorId && x.ProductId == d.ProductId) ?? new GamemodePeripheralEntry { VendorId = d.VendorId, ProductId = d.ProductId, Name = d.Name };
                var before = (e.Dpi, e.PollingHz, e.Brightness, e.Effect, e.Color, e.DockBattery);
                if (dpi is not null) { e.Dpi = dpi.Value(out var why); if (why is not null) throw new InvalidOperationException(why); }
                if (polling is not null) e.PollingHz = polling.Value as int?;
                if (light is not null && d.IsDock)
                {
                    e.Brightness = light.Value as string == "off" ? 0 : null;
                    e.DockBattery = light.Value as string switch { "battery" => true, "own" => false, _ => null };
                }
                else if (light is not null)
                {
                    var fx = light.Value as LightingEffect?;
                    e.Brightness = fx == LightingEffect.Off ? 0 : null;
                    e.Effect = fx is LightingEffect.Off ? null : fx;
                    e.Color = light.HasColor ? light.ColorValue() ?? throw new InvalidOperationException(Txt.PeripheralColorInvalid) : null;
                }
                e.Name = d.Name;
                if ((e.Dpi, e.PollingHz, e.Brightness, e.Effect, e.Color, e.DockBattery) == before) continue;
                changed = true;
                config.Devices.RemoveAll(x => x.VendorId == d.VendorId && x.ProductId == d.ProductId);
                if (!Empty(e)) config.Devices.Add(e);
            }
            if (changed) { config.Suspended = false; _host.SavePeripheralConfig(config); } // choosing again lifts a pause
            // each output device's gamemode equalizer profile (equalizer.json)
            var eq = _outputs.Where(o => !Equals(o.Output.Gamemode, o.Field.Value as string)).ToDictionary(o => o.Output.EndpointId, o => o.Field.Value as string);
            if (eq.Count > 0) _host.SetEqGamemode(eq);
            Toasts.Show(Txt.EveryGameSaved, ToastKind.Success);
            _page.Recount();
            _ = LoadAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Games: Every game not saved: {ex.Message}");
            Toasts.Show(ex.Message, ToastKind.Error);
        }
    }

    /// <summary>An entry that sets nothing at all (no value of any kind): removed rather than kept empty.</summary>
    static bool Empty(GamemodePeripheralEntry e) => e is { Dpi: null, PollingHz: null, Brightness: null, Effect: null, DockBattery: null, RapidTrigger: null,
        LightBar: null, KeyboardLight: null, KeyboardSwitches: null, AngleSnap: null, Ripple: null, DebounceMs: null, WinLock: null };

    // ---------- Overview ----------
    void Play()
    {
        if (Game is null) return;
        if (GameLaunch.For(Game, out var why) is not { } command) { Toasts.Show(Txt.GameNotStarted(Title, why ?? ""), ToastKind.Warning); return; }
        if (_host.Start(command) is { } failed) Toasts.Show(Txt.GameNotStarted(Title, failed), ToastKind.Error);
        else Toasts.Show(Txt.GameStarted(Title), ToastKind.Success);
    }

    void Report(string? failed) { if (failed is not null) Toasts.Show(failed, ToastKind.Error); }

    /// <summary>Choose image (a file the user picks, saved as a reduced copy) or Remove image (back to the launcher's cover or the icon).</summary>
    internal async Task SetImage(bool pick)
    {
        if (_tile is null) return;
        string? path = null;
        if (pick && (path = _host.PickImage()) is null) return;
        var game = _tile.Game;
        if (await Task.Run(() => _host.SetOwnImage(game, path)) is { } why) { Toasts.Show(Txt.GameImageNotSaved(why), ToastKind.Error); return; }
        _host.WakeEngine(); // the engine names the image in games.json: KOS Start, the phone and couch mode show it too
        await _page.LoadImage(_tile);
        Raise(nameof(Cover)); Raise(nameof(Icon));
        CommandManager.InvalidateRequerySuggested();
        Toasts.Show(pick ? Txt.GameImageSet(Title) : Txt.GameImageRemoved(Title), ToastKind.Success);
    }

    void ChooseProgram()
    {
        if (_tile is null) return;
        if (_host.PickProgram(Directory.Exists(Game!.Folder) ? Game.Folder : null) is not { } path) return;
        var program = GameList.Key(Path.GetFileName(path));
        if (GameLibrary.IsHelper(program)) { Toasts.Show(Txt.GameHelperProgram(program), ToastKind.Warning); return; }
        if (_page.Mutate(c =>
            {
                c.AutoGamemode.Games.RemoveAll(g => GameList.Key(g.Name).Equals(program, StringComparison.OrdinalIgnoreCase));
                c.AutoGamemode.Games.Add(new GameEntry(program, Game.Name, false));
            }) is { } problem) { Toasts.Show(problem, ToastKind.Error); return; }
        _tile.Program = program;
        _ = LoadAsync();
        Raise(nameof(Program)); Raise(nameof(ProgramText)); Raise(nameof(ProgramKnown)); Raise(nameof(Subtitle));
    }

    void Remove()
    {
        var id = Game!.Id;
        if (_page.Mutate(c =>
            {
                c.AutoGamemode.AddedGames?.RemoveAll(a => GameLibrary.AddedId(a.Path) == id);
                if (c.AutoGamemode.AddedGames is { Count: 0 }) c.AutoGamemode.AddedGames = null;
            }) is { } problem) Toasts.Show(problem, ToastKind.Error);
        else _page.Detail = null;
    }

    async Task Compress(string? algorithm)
    {
        _busy = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            var progress = new Progress<int>(n => Progress = Txt.CompressFilesProcessed(n));
            var (before, after, code) = await FolderCompression.RunAsync(Game!.Folder, algorithm, progress);
            var saved = before.OnDisk - after.OnDisk;
            Toasts.Show(Txt.GameCompressResult(Title, Txt.Size(before.OnDisk), Txt.Size(after.OnDisk), saved > 0 ? Txt.Size(saved) : null, code)
                , code != 0 && saved == 0 ? ToastKind.Warning : ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error($"Compression of {Game!.Folder} failed", ex);
            Toasts.Show(ex.Message, ToastKind.Error);
        }
        finally
        {
            _busy = false;
            Progress = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>How many settings of its own a game has (the grid's badge), counted the way the page's tabs count them.</summary>
    internal static int CountOwn(PerGameSettings? g) => g is null ? 0
        : new object?[] { g.Profile, g.GpuProfile, g.FpsLimit, g.Replay, g.Vibrance, g.Hdr, g.DisplayMode, g.Equalizer }.Count(v => v is not null)
          + (g.Devices ?? []).Sum(d => new object?[] { d.Dpi, d.PollingHz, d.Lighting }.Count(v => v is not null))
          + new object?[] { g.Dpi, g.PollingHz, g.Lighting }.Count(v => v is not null);
}
