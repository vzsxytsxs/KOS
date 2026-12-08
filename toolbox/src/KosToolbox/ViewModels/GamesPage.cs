using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosGovernor.Core;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Storage;
using KosToolbox.Core.Text;
using KosToolbox.Views;
using KosToolbox.Wpf;
using Log = KosToolbox.Core.Persistence.Log;

namespace KosToolbox.ViewModels;

/// <summary>What the Games page reads and changes; the tests hand in a fake (nothing on the system then).</summary>
internal interface IGamesHost
{
    /// <summary>KOS Engine's library cache; null when the engine hasn't written one.</summary>
    GameLibraryFile? Library();
    GovernorConfig LoadGovernor();
    void SaveGovernor(GovernorConfig config);
    /// <summary>The GPU page's saved profiles, or why none can be used here (no NVIDIA card).</summary>
    (IReadOnlyList<string> Names, string? Unavailable) GpuProfiles();
    /// <summary>Writes (or with null removes) the game's own GPU profile in gamemode-gpu.json, built for this card.</summary>
    void SetGameGpu(string program, string? profile);
    /// <summary>Null when the main screen's vibrance / HDR can be set; otherwise why not.</summary>
    string? VibranceUnavailable();
    string? HdrUnavailable();
    IReadOnlyList<string> EqualizerProfiles();
    IReadOnlyList<DisplayModeSetting> DisplayModes();
    /// <summary>Starts the command as the signed-in user without administrator rights; null = started, else why not.</summary>
    string? Start(LaunchCommand command);
    void OpenFolder(string folder);
    /// <summary>Asks KOS Engine to read its files again (and the launchers with them).</summary>
    void WakeEngine();
    Task<ImageSource?> Image(LibraryGame game);
    /// <summary>A program chosen in a file dialog that opens in <paramref name="folder"/>; null = cancelled.</summary>
    string? PickProgram(string? folder);
    /// <summary>KOS Engine's per-game session history.</summary>
    GameHistoryFile History();
}

/// <summary>One game in the grid.</summary>
public sealed class GameTile : ObservableObject
{
    ImageSource? _image;
    public GameTile(LibraryGame game, string? program) => (Game, Program) = (game, program);
    public LibraryGame Game { get; }
    /// <summary>The program the settings and gamemode use: the library's, else one the user chose (marked a game in KOS Governor's list).</summary>
    public string? Program { get; set; }
    public string Name => Game.Name;
    public string Launcher => Game.Launcher;
    public string Initial => Game.Name.Length > 0 ? char.ToUpperInvariant(Game.Name[0]).ToString() : "?";
    public ImageSource? Image { get => _image; set { if (Set(ref _image, value)) { Raise(nameof(HasImage)); Raise(nameof(Cover)); Raise(nameof(Icon)); } } }
    public bool HasImage => _image is not null;
    /// <summary>A launcher's cover fills the tile; a program's icon stays its own size in the middle.</summary>
    public bool IsCover => Game.Cover is not null;
    public ImageSource? Cover => IsCover ? _image : null;
    public ImageSource? Icon => IsCover ? null : _image;
    public string Tooltip => $"{Game.Name} · {Game.Launcher}\n{Txt.GameLastPlayed(Game.LastPlayed)}";
}

/// <summary>
/// Games: the library KOS Engine keeps (games.json: every launcher's installed games, read from their own files), as a grid with
/// covers, search and sorting. A game opens its panel: Play through its launcher, its folder, and what gamemode does for it, the same
/// per-game settings KOS Governor's game list edits (config.json AutoGamemode.PerGame: one source).
/// </summary>
public sealed class GamesPageViewModel : PageViewModel
{
    readonly IGamesHost _host;
    List<GameTile> _all = new();
    string _search = "";
    int _sort;
    GameTile? _selected;
    GamePanel? _panel;
    string? _status;

    /// <summary>Where the real host reads the library: KOS Engine's cache (the ui-shot probe can read the launchers instead).</summary>
    public static Func<GameLibraryFile?> LibrarySource { get; set; } = GameLibrary.Load;
    public static Func<GameHistoryFile> HistorySource { get; set; } = () => GameHistory.Load();

    public GamesPageViewModel() : this(new GamesHost()) { }

    internal GamesPageViewModel(IGamesHost host) : base("games", Txt.PageGames, "", Txt.PageGamesSubtitle)
    {
        _host = host;
        AddCommand = new RelayCommand(Add);
        ReloadCommand = new RelayCommand(() => { _host.WakeEngine(); Toasts.Show(Txt.GamesRefresh + "…", ToastKind.Info); });
        CloseCommand = new RelayCommand(() => Selected = null);
    }

    public ObservableCollection<GameTile> Tiles { get; } = new();
    public IReadOnlyList<string> Sorts { get; } = [Txt.GamesSortLastPlayed, Txt.GamesSortName, Txt.GamesSortLauncher];
    public ICommand AddCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand CloseCommand { get; }
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public string CountText => Txt.GameCount(Tiles.Count, _all.Count);
    public string NotReadNote => Txt.GamesNotRead;

    public string SearchText { get => _search; set { if (Set(ref _search, value ?? "")) Fill(); } }
    public int SortIndex { get => _sort; set { if (value is >= 0 and <= 2 && Set(ref _sort, value)) Fill(); } }

    public GameTile? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Panel = value is null ? null : new GamePanel(this, _host, value);
        }
    }

    public GamePanel? Panel { get => _panel; private set { if (Set(ref _panel, value)) Raise(nameof(HasPanel)); } }
    public bool HasPanel => _panel is not null;

    public override async Task RefreshAsync()
    {
        var (library, config) = await Task.Run(() => (_host.Library(), Load()));
        GovernorConfig? Load() { try { return _host.LoadGovernor(); } catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return null; } }
        var chosen = config?.AutoGamemode.Games ?? [];
        _all = (library?.Games ?? []).Select(g => new GameTile(g, g.Program ?? Chosen(chosen, g))).ToList();
        Status = library is null ? Txt.GamesNoEngine : _all.Count == 0 ? Txt.GamesEmpty : null;
        var keep = _selected?.Game.Id;
        Fill();
        Selected = keep is null ? null : _all.FirstOrDefault(t => t.Game.Id == keep);
        foreach (var t in _all) _ = LoadImage(t);
    }

    /// <summary>A program the user chose for a game: marked a game in KOS Governor's list with the game's name.</summary>
    static string? Chosen(List<GameEntry> list, LibraryGame g) =>
        list.FirstOrDefault(e => !e.IsBlacklisted && string.Equals(e.DisplayName, g.Name, StringComparison.OrdinalIgnoreCase))?.Name;

    async Task LoadImage(GameTile t)
    {
        try { t.Image = await _host.Image(t.Game); }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { } // a cover that can't be read: the tile shows the name instead
    }

    /// <summary>The grid as searched and sorted.</summary>
    internal void Fill()
    {
        var words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<GameTile> list = _all.Where(t => words.All(w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || t.Launcher.Contains(w, StringComparison.OrdinalIgnoreCase)));
        list = _sort switch
        {
            1 => list.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => list.OrderBy(t => t.Launcher, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => list.OrderByDescending(t => t.Game.LastPlayed ?? DateTime.MinValue).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase),
        };
        Tiles.Clear();
        foreach (var t in list) Tiles.Add(t);
        Raise(nameof(CountText));
    }

    void Add()
    {
        if (_host.PickProgram(null) is not { } path) return;
        if (SteamLibrary.LocalFolder(path) is not { } local || !local.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { Toasts.Show(Txt.GamesAddTitle + ": a local .exe only.", ToastKind.Warning); return; }
        var name = Path.GetFileNameWithoutExtension(local);
        if (Mutate(c =>
            {
                var list = c.AutoGamemode.AddedGames ??= new();
                if (!list.Any(a => a.Path.Equals(local, StringComparison.OrdinalIgnoreCase))) list.Add(new AddedGame { Name = name, Path = local });
            }) is { } problem) Toasts.Show(problem, ToastKind.Error);
        else Toasts.Show(Txt.GameAdded(name), ToastKind.Success);
    }

    /// <summary>Reads the config, changes it, saves it (validated), wakes the engine. Null when saved, else why not.</summary>
    internal string? Mutate(Action<GovernorConfig> change)
    {
        try
        {
            var c = _host.LoadGovernor();
            change(c);
            _host.SaveGovernor(c);
            _host.WakeEngine();
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Games: the Governor config wasn't saved: {ex.Message}");
            return ex.Message;
        }
    }
}

/// <summary>One session in the panel's FPS trend: its height (the highest = 48), its line, whether a driver or Windows change came before it.</summary>
public sealed record HistoryBar(double Height, string Tooltip, bool Marked);

/// <summary>Option of a choice box: its text and the value it stands for (null = unchanged).</summary>
public sealed record GameChoice(string Text, object? Value)
{
    public override string ToString() => Text;
}

/// <summary>A game's panel: Play, its folder, whether it turns gamemode on, and its own gamemode settings.</summary>
public sealed class GamePanel : ObservableObject
{
    readonly GamesPageViewModel _page;
    readonly IGamesHost _host;
    readonly GameTile _tile;
    bool _auto, _busy;
    string? _progress;

    internal GamePanel(GamesPageViewModel page, IGamesHost host, GameTile tile)
    {
        (_page, _host, _tile) = (page, host, tile);
        PlayCommand = new RelayCommand(Play, () => Launch is not null);
        OpenFolderCommand = new RelayCommand(() => _host.OpenFolder(Game.Folder), () => Directory.Exists(Game.Folder));
        StorageCommand = new RelayCommand(() => { if (GameLaunch.Storage(Game) is { } c) Report(_host.Start(c)); }, () => GameLaunch.Storage(Game) is not null);
        CompressCommand = new AsyncCommand(() => Compress("XPRESS8K"), () => !_busy && FolderCompression.Problem(Game.Folder) is null);
        UncompressCommand = new AsyncCommand(() => Compress(null), () => !_busy && FolderCompression.Problem(Game.Folder) is null);
        ChooseProgramCommand = new RelayCommand(ChooseProgram);
        SaveCommand = new RelayCommand(Save, () => Program is not null);
        ResetCommand = new RelayCommand(Reset, () => Program is not null);
        RemoveCommand = new RelayCommand(Remove, () => Game.Launcher == "Added");
        Load();
    }

    public LibraryGame Game => _tile.Game;
    public string Name => Game.Name;
    public ImageSource? Cover => _tile.Cover;
    public ImageSource? Icon => _tile.Icon;
    public string Initial => _tile.Initial;
    public string Subtitle => $"{Game.Launcher} · {Txt.GameLastPlayed(Game.LastPlayed)}";
    public string? Program => _tile.Program;
    public string ProgramText => Program is { } p ? Txt.GameProgram(p) : Txt.GameProgramUnknown(Game.Launcher);
    public bool ProgramKnown => Program is not null;
    public string Folder => Game.Folder;
    public LaunchCommand? Launch => GameLaunch.For(Game, out _);
    public string? Progress { get => _progress; private set => Set(ref _progress, value); }

    public ICommand PlayCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand StorageCommand { get; }
    public ICommand CompressCommand { get; }
    public ICommand UncompressCommand { get; }
    public ICommand ChooseProgramCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand RemoveCommand { get; }
    public bool HasStorage => GameLaunch.Storage(Game) is not null;
    public bool IsAdded => Game.Launcher == "Added";

    // ---------- turns gamemode on ----------
    public bool AutoGamemode
    {
        get => _auto;
        set
        {
            if (_auto == value) return;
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
            Toasts.Show(value ? Txt.GameAutoOn(Name) : Txt.GameAutoOff(Name), ToastKind.Success);
        }
    }

    // ---------- the settings (the same PerGameSettings KOS Governor's dialog edits) ----------
    public IReadOnlyList<GameChoice> Profiles { get; private set; } = [];
    public GameChoice? Profile { get; set; }
    public IReadOnlyList<GameChoice> GpuProfiles { get; private set; } = [];
    public GameChoice? GpuProfile { get; set; }
    public string? GpuUnavailable { get; private set; }
    public bool GpuAvailable => GpuUnavailable is null;
    bool _vibranceOn;
    /// <summary>The slider's IsEnabled follows it, so it has to notify (a plain property left the slider stuck).</summary>
    public bool VibranceOn { get => _vibranceOn; set => Set(ref _vibranceOn, value); }
    int _vibrance = 50;
    /// <summary>The "N %" next to the slider reads it too: it notifies, or the number stays behind the slider.</summary>
    public int Vibrance { get => _vibrance; set => Set(ref _vibrance, value); }
    public string? VibranceUnavailable { get; private set; }
    public bool VibranceAvailable => VibranceUnavailable is null;
    public IReadOnlyList<GameChoice> HdrChoices { get; } = [new(Txt.GameUnchanged, null), new(Txt.GameHdrOn, true), new(Txt.GameHdrOff, false)];
    public GameChoice? Hdr { get; set; }
    public string? HdrUnavailable { get; private set; }
    public bool HdrAvailable => HdrUnavailable is null;
    public string Dpi { get; set; } = "";
    public IReadOnlyList<GameChoice> PollingChoices { get; } =
        [new(Txt.GameUnchanged, null), .. Validation.PollingRates.Select(hz => new GameChoice($"{hz} Hz", hz))];
    public GameChoice? Polling { get; set; }
    public IReadOnlyList<GameChoice> LightingChoices { get; } =
        [new(Txt.GameUnchanged, null), .. new[] { LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum }.Select(e => new GameChoice(e.ToString(), e))];
    public GameChoice? Lighting { get; set; }
    public string Color { get; set; } = "";
    public IReadOnlyList<GameChoice> EqChoices { get; private set; } = [];
    public GameChoice? Equalizer { get; set; }
    public string Fps { get; set; } = "";
    public IReadOnlyList<GameChoice> Modes { get; private set; } = [];
    public GameChoice? Mode { get; set; }
    public IReadOnlyList<GameChoice> ReplayChoices { get; } = [new(Txt.GameReplayAsSet, null), new(Txt.GameReplayOn, true), new(Txt.GameReplayOff, false)];
    public GameChoice? Replay { get; set; }
    public string LightingHelp => Txt.GameLightingHelp;
    public string DpiHelp => Txt.GamePanelDpiHelp;

    // ---------- history ----------
    public IReadOnlyList<string> HistoryLines { get; private set; } = [];
    public IReadOnlyList<string> HistoryMarks { get; private set; } = [];
    public IReadOnlyList<HistoryBar> Trend { get; private set; } = [];
    public bool HasHistory => HistoryLines.Count > 0;
    public bool HasTrend => Trend.Count > 1;
    const int ShownSessions = 12, TrendSessions = 20;

    void LoadHistory()
    {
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

    void Load()
    {
        GovernorConfig config;
        try { config = _host.LoadGovernor(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { config = new GovernorConfig(); Log.Warn($"Games: the Governor config can't be read: {ex.Message}"); }
        _auto = config.AutoGamemode.LibraryOff?.Contains(Game.Id) != true;
        var own = Program is { } p ? config.AutoGamemode.SettingsFor(p) : null;

        Profiles = [new(Txt.GamePanelActiveProfile, null), .. config.Profiles.Select(x => new GameChoice(x.Name, x.Name))];
        Profile = Pick(Profiles, own?.Profile);
        var (gpus, gpuWhy) = _host.GpuProfiles();
        GpuUnavailable = gpuWhy ?? (gpus.Count == 0 ? Txt.GameGpuNoProfiles : null);
        GpuProfiles = [new(Txt.GameUnchanged, null), .. gpus.Select(n => new GameChoice(n, n))];
        GpuProfile = Pick(GpuProfiles, own?.GpuProfile);
        VibranceUnavailable = _host.VibranceUnavailable();
        (VibranceOn, Vibrance) = own?.Vibrance is { } v ? (true, v) : (false, 50);
        HdrUnavailable = _host.HdrUnavailable();
        Hdr = Pick(HdrChoices, own?.Hdr);
        Dpi = own?.Dpi?.ToString() ?? "";
        Polling = Pick(PollingChoices, own?.PollingHz);
        Lighting = Pick(LightingChoices, own?.Lighting);
        Color = own?.Color is { } c ? c.ToString("X6") : "";
        EqChoices = [new(Txt.GameUnchanged, null), .. _host.EqualizerProfiles().Select(n => new GameChoice(n, n))];
        Equalizer = Pick(EqChoices, own?.Equalizer);
        Fps = own?.FpsLimit?.ToString() ?? "";
        Modes = [new(Txt.GameUnchanged, null), .. _host.DisplayModes().Select(m => new GameChoice(m.ToString(), m))];
        Replay = Pick(ReplayChoices, own?.Replay);
        Mode = own?.DisplayMode is { } mode ?Modes.FirstOrDefault(m => m.Value is DisplayModeSetting d && d.ToString() == mode.ToString()) ?? Modes[0] : Modes[0];
        LoadHistory();
        Raise(string.Empty);
    }

    static GameChoice Pick(IReadOnlyList<GameChoice> list, object? value) => list.FirstOrDefault(c => Equals(c.Value, value)) ?? list[0];

    /// <summary>The fields as settings; null with the problem when a number isn't one.</summary>
    internal PerGameSettings? Settings(out string? problem)
    {
        problem = null;
        int? Number(string text, string field, ref string? why, System.Globalization.NumberStyles style = System.Globalization.NumberStyles.None)
        {
            if (text.Trim().Length == 0) return null;
            if (int.TryParse(text.Trim(), style, System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
            why ??= Txt.GameBadNumber(field);
            return null;
        }
        string? bad = null;
        var s = new PerGameSettings
        {
            Name = GameList.Key(Program!), Profile = Profile?.Value as string, GpuProfile = GpuAvailable ? GpuProfile?.Value as string : null,
            Vibrance = VibranceAvailable && VibranceOn ? Math.Clamp(Vibrance, 0, 100) : null, Hdr = HdrAvailable ? Hdr?.Value as bool? : null,
            Dpi = Number(Dpi, Txt.GameDpiLabel, ref bad), PollingHz = Polling?.Value as int?,
            Lighting = Lighting?.Value as LightingEffect?, Color = Number(Color.TrimStart('#'), Txt.GameColorLabel, ref bad, System.Globalization.NumberStyles.AllowHexSpecifier),
            Equalizer = Equalizer?.Value as string, FpsLimit = Number(Fps, Txt.GameFpsLabel, ref bad), DisplayMode = Mode?.Value as DisplayModeSetting,
            Replay = Replay?.Value as bool?,
        };
        if (s.Lighting is null) s.Color = null;
        problem = bad;
        return bad is null ? s : null;
    }

    void Save()
    {
        if (Program is null) { Toasts.Show(Txt.GameNeedsProgram, ToastKind.Warning); return; }
        if (Settings(out var problem) is not { } s) { Toasts.Show(problem!, ToastKind.Warning); return; }
        if (Store(s) is { } failed) { Toasts.Show(failed, ToastKind.Error); return; }
        Toasts.Show(Txt.GamePanelSaved(Name), ToastKind.Success);
    }

    void Reset()
    {
        if (Program is null) return;
        if (Store(new PerGameSettings { Name = GameList.Key(Program) }) is { } failed) { Toasts.Show(failed, ToastKind.Error); return; }
        Load();
        Toasts.Show(Txt.GamePanelCleared(Name), ToastKind.Success);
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
        return null;
    }

    void Play()
    {
        if (GameLaunch.For(Game, out var why) is not { } command) { Toasts.Show(Txt.GameNotStarted(Name, why ?? ""), ToastKind.Warning); return; }
        if (_host.Start(command) is { } failed) Toasts.Show(Txt.GameNotStarted(Name, failed), ToastKind.Error);
        else Toasts.Show(Txt.GameStarted(Name), ToastKind.Success);
    }

    void Report(string? failed) { if (failed is not null) Toasts.Show(failed, ToastKind.Error); }

    void ChooseProgram()
    {
        if (_host.PickProgram(Directory.Exists(Game.Folder) ? Game.Folder : null) is not { } path) return;
        var program = GameList.Key(Path.GetFileName(path));
        if (GameLibrary.IsHelper(program)) { Toasts.Show(Txt.GameHelperProgram(program), ToastKind.Warning); return; }
        if (_page.Mutate(c =>
            {
                c.AutoGamemode.Games.RemoveAll(g => GameList.Key(g.Name).Equals(program, StringComparison.OrdinalIgnoreCase));
                c.AutoGamemode.Games.Add(new GameEntry(program, Game.Name, false));
            }) is { } problem) { Toasts.Show(problem, ToastKind.Error); return; }
        _tile.Program = program;
        Load();
        Raise(nameof(Program)); Raise(nameof(ProgramText)); Raise(nameof(ProgramKnown));
    }

    void Remove()
    {
        var id = Game.Id;
        if (_page.Mutate(c =>
            {
                c.AutoGamemode.AddedGames?.RemoveAll(a => GameLibrary.AddedId(a.Path) == id);
                if (c.AutoGamemode.AddedGames is { Count: 0 }) c.AutoGamemode.AddedGames = null;
            }) is { } problem) Toasts.Show(problem, ToastKind.Error);
        else _page.Selected = null;
    }

    async Task Compress(string? algorithm)
    {
        _busy = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            var progress = new Progress<int>(n => Progress = Txt.CompressFilesProcessed(n));
            var (before, after, code) = await FolderCompression.RunAsync(Game.Folder, algorithm, progress);
            var saved = before.OnDisk - after.OnDisk;
            Toasts.Show(Txt.GameCompressResult(Name, Txt.Size(before.OnDisk), Txt.Size(after.OnDisk), saved > 0 ? Txt.Size(saved) : null, code)
                , code != 0 && saved == 0 ? ToastKind.Warning : ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error($"Compression of {Game.Folder} failed", ex);
            Toasts.Show(ex.Message, ToastKind.Error);
        }
        finally
        {
            _busy = false;
            Progress = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

/// <summary>The real host: the engine's files, the Governor config, the card, the screen, the launchers.</summary>
internal sealed class GamesHost : IGamesHost
{
    public GameLibraryFile? Library() => GamesPageViewModel.LibrarySource();
    public GameHistoryFile History() => GamesPageViewModel.HistorySource();
    public GovernorConfig LoadGovernor() => ConfigStore.Load();
    public void SaveGovernor(GovernorConfig config) => ConfigStore.Save(config);

    public (IReadOnlyList<string> Names, string? Unavailable) GpuProfiles()
    {
        try
        {
            if (GpuTuner.List().Count == 0) return ([], Txt.GameGpuNoCard);
            return (GpuProfileStore.Load().Profiles.Select(p => p.Name).ToList(), null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ([], Txt.GameGpuNoCard); }
    }

    public void SetGameGpu(string program, string? profile)
    {
        var config = GamemodeGpu.Load() ?? new GamemodeGpu();
        var key = GamemodeGpu.GameKey(program);
        if (profile is null)
        {
            if (config.Games?.Remove(key) != true) return;
            if (config.Games.Count == 0) config.Games = null;
        }
        else
        {
            if (GpuProfileStore.Load().Profiles.FirstOrDefault(p => p.Name == profile) is not { } p) throw new InvalidOperationException(string.Format(Txt.GameGpuNoProfile, profile));
            if (GpuTuner.List().FirstOrDefault() is not { } card) throw new InvalidOperationException(Txt.GameGpuNoCard);
            using (GpuTuner.UseNvml())
                (config.Games ??= new())[key] = GpuPageViewModel.Build(p, GpuTuner.ReadState(card.BusId));
        }
        config.Save();
    }

    public string? VibranceUnavailable()
    {
        try
        {
            if (WindowsDisplays.List().FirstOrDefault(d => d.Primary) is not { } primary) return Txt.GameVibranceNone;
            DisplaySettings.ReadVibrance(primary.GdiName);
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Info($"Games: vibrance unavailable ({ex.GetType().Name}: {ex.Message})."); return Txt.GameVibranceNone; }
    }

    public string? HdrUnavailable()
    {
        try
        {
            if (WindowsDisplays.List().FirstOrDefault(d => d.Primary) is not { } primary) return Txt.GameHdrNone;
            var t = DisplaySettings.Targets().FirstOrDefault(x => x.GdiName.Equals(primary.GdiName, StringComparison.OrdinalIgnoreCase));
            return t is not null && DisplaySettings.ReadHdr(t).Supported ? null : Txt.GameHdrNone;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return Txt.GameHdrNone; }
    }

    public IReadOnlyList<string> EqualizerProfiles()
    {
        try { return EqConfig.Load().Devices.SelectMany(d => d.Profiles).Select(p => p.Name).Concat(EqPresets.All().Select(p => p.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return EqPresets.All().Select(p => p.Name).ToList(); }
    }

    public IReadOnlyList<DisplayModeSetting> DisplayModes()
    {
        try
        {
            if (WindowsDisplays.List().FirstOrDefault(d => d.Primary) is not { } primary) return [];
            return WindowsDisplays.Modes(primary.GdiName).OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Hz)
                .Select(m => new DisplayModeSetting { Width = m.Width, Height = m.Height, RefreshHz = m.Hz }).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    public string? Start(LaunchCommand command)
    {
        try { UserLaunch.Launch(command); return null; }
        catch (InvalidOperationException ex) { Log.Warn($"Games: {command.Program} {command.Arguments} not started: {ex.Message}"); return ex.Message; }
    }

    // the full path: with UseShellExecute off a bare name is looked up in the current folder first, and this process is elevated
    public void OpenFolder(string folder) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), KosToolbox.Core.Execution.ProcessRunner.Quote(folder)) { UseShellExecute = false });

    public void WakeEngine() => GovernorFanCurve.WakeEngine();

    /// <summary>The launcher's cached cover (decoded small, off the UI thread), else the program's icon, else the launcher's .ico.</summary>
    public async Task<ImageSource?> Image(LibraryGame game)
    {
        if (game.Cover is { } cover && File.Exists(cover) && await Task.Run(() => Cover(cover)) is { } image) return image;
        if (game.Exe is null && game.Icon is { } ico && ico.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(ico))
            return await Task.Run(() => LauncherIcon(ico));
        return await IconCache.GetAsync(game.Exe ?? game.Icon, large: true);
    }

    /// <summary>
    /// A launcher's cached cover, 240 px wide at most. The file can be any account's and the toolbox runs as administrator: only a JPEG or a
    /// PNG by its first bytes, at most 4 MB and 40 megapixels, decoded by Windows' own JPEG/PNG decoder (no other format, no added codec).
    /// Null when it isn't one.
    /// </summary>
    internal static ImageSource? Cover(string path)
    {
        const int maxBytes = 4 * 1024 * 1024, width = 240;
        byte[] bytes;
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (f.Length is <= 8 or > maxBytes) return null;
            bytes = new byte[f.Length];
            f.ReadExactly(bytes);
        }
        var jpeg = bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        var png = bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        if (!jpeg && !png) return null;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            BitmapDecoder decoder = jpeg ? new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None)
                                         : new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None);
            var frame = decoder.Frames[0]; // its size is read from the header; the pixels are decoded below, once it's checked
            if (frame.PixelWidth <= 0 || (long)frame.PixelWidth * frame.PixelHeight > 40_000_000) return null;
            BitmapSource source = frame.PixelWidth > width ? new TransformedBitmap(frame, new ScaleTransform((double)width / frame.PixelWidth, (double)width / frame.PixelWidth)) : frame;
            var done = new CachedBitmap(source, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            done.Freeze();
            return done;
        }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or InvalidOperationException or OverflowException) { return null; } // a broken cover: the icon is shown instead
    }

    /// <summary>
    /// The largest frame of a launcher's .ico, with the cover's limits (the file can be any account's, the toolbox runs as administrator):
    /// Windows' icon decoder only (anything else is refused), at most 4 MB, no frame over 1024 px (an icon's frame is 256 at most; a PNG frame could claim more).
    /// </summary>
    internal static ImageSource? LauncherIcon(string path)
    {
        if (Small(path, 4 * 1024 * 1024) is not { } bytes) return null;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None).Frames;
            if (frames.Count == 0 || frames.Any(f => f.PixelWidth > 1024 || f.PixelHeight > 1024)) return null;
            var done = new CachedBitmap(frames.MaxBy(f => f.PixelWidth)!, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            done.Freeze();
            return done;
        }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or InvalidOperationException or OverflowException) { return null; } // a broken icon: none shown
    }

    /// <summary>A file's bytes read through one handle, or null when it is over <paramref name="max"/> or can't be read.</summary>
    static byte[]? Small(string path, int max)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (f.Length > max) return null;
            var bytes = new byte[f.Length];
            f.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public string? PickProgram(string? folder)
    {
        // RestoreDirectory: the dialog would leave this (elevated) process's current folder in the game's folder
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Txt.ProgramsExeFilter, Title = Txt.GamesAddTitle, RestoreDirectory = true };
        if (folder is not null) dialog.InitialDirectory = folder;
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
