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
using GamemodeGpu_ = KosToolbox.Core.Gpu.GamemodeGpu;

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
    /// <summary>An image file chosen in a file dialog; null = cancelled.</summary>
    string? PickImage();
    /// <summary>Makes <paramref name="path"/> the game's own image (a reduced copy in KOS's data folder), or with null removes it; null = done, else why not.</summary>
    string? SetOwnImage(LibraryGame game, string? path);
    bool HasOwnImage(LibraryGame game);
    /// <summary>A program chosen in a file dialog that opens in <paramref name="folder"/>; null = cancelled.</summary>
    string? PickProgram(string? folder);
    /// <summary>KOS Engine's per-game session history.</summary>
    GameHistoryFile History();
    /// <summary>The gamemode GPU profiles by name (gamemode-gpu.json On and Off); nulls = none.</summary>
    (string? On, string? Off) GamemodeGpu();
    /// <summary>Writes the gamemode GPU profiles (null = don't change / back to how it was), built for this card, as the GPU page did.</summary>
    void SetGamemodeGpu(string? on, string? off);
    /// <summary>The connected devices with something gamemode can set, read from them now.</summary>
    IReadOnlyList<GameDevice> Devices();
    GamemodePeripheral? PeripheralConfig();
    void SavePeripheralConfig(GamemodePeripheral config);
    /// <summary>The output devices the equalizer is on for, and each one's gamemode profile.</summary>
    IReadOnlyList<EqOutput> EqOutputs();
    /// <summary>Sets each listed device's gamemode equalizer profile (null = its usual one) and plays what it should play now.</summary>
    void SetEqGamemode(IReadOnlyDictionary<string, string?> byEndpoint);
    (bool Installed, bool Running) Rtss();
    /// <summary>Starts RivaTuner as the signed-in user; null = started (or already running), else why not.</summary>
    string? StartRtss();
    bool IsAdmin { get; }
    /// <summary>The folder is on a hard disk (Windows' seek penalty).</summary>
    bool OnHardDisk(string folder);
    void OpenGovernor();
    /// <summary>What the engine decides anti-cheat compatibility on, read now: the switch, what is in the game's folder, which anti-cheats are loaded.</summary>
    GameAntiCheatState AntiCheat(LibraryGame game);
}

/// <summary>See <see cref="IGamesHost.AntiCheat"/>.</summary>
internal sealed record GameAntiCheatState(KosToolbox.Core.SystemInfo.AntiCheatMode Mode, AntiCheatScan Scan, IReadOnlyList<string> Loaded);

/// <summary>One game in the grid.</summary>
public sealed class GameTile : ObservableObject
{
    ImageSource? _image;
    public GameTile(LibraryGame game, string? program) => (Game, Program) = (game, program);
    public LibraryGame Game { get; }
    /// <summary>The program the settings and gamemode use: the library's, else one the user chose (marked a game in KOS Governor's list).</summary>
    public string? Program { get; set; }
    public string Name => Game.Name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public string Launcher => Game.Launcher;
    public string Initial => Game.Name.Length > 0 ? char.ToUpperInvariant(Game.Name[0]).ToString() : "?";
    public ImageSource? Image { get => _image; set { if (Set(ref _image, value)) { Raise(nameof(HasImage)); Raise(nameof(Cover)); Raise(nameof(Icon)); } } }
    public bool HasImage => _image is not null;
    /// <summary>The user's own image (Choose image), shown instead of the launcher's cover or the icon.</summary>
    public bool OwnImage { get; set; }
    /// <summary>A launcher's cover (or the user's image) fills the tile; a program's icon stays its own size in the middle.</summary>
    public bool IsCover => OwnImage || Game.Cover is { } c && !GameLibrary.InFolder(c, GameCovers.Folder); // a removed own image may still be the library's cover until the engine reads again
    public ImageSource? Cover => IsCover ? _image : null;
    public ImageSource? Icon => IsCover ? null : _image;
    /// <summary>Installed on a hard disk: said on the tile and on its page. Nothing is moved.</summary>
    public bool OnHardDisk { get; init; }
    public string Tooltip => $"{Game.Name} · {Game.Launcher}\n{Txt.GameLastPlayed(Game.LastPlayed)}{(OnHardDisk ? "\n" + Txt.GameOnHdd : "")}";
    int _own;
    /// <summary>How many settings of its own the game has (its page shows the same per tab).</summary>
    public int OwnCount { get => _own; set { if (Set(ref _own, value)) { Raise(nameof(HasOwn)); Raise(nameof(OwnText)); Raise(nameof(OwnTip)); } } }
    public bool HasOwn => _own > 0;
    public string OwnText => Txt.GameOwnCount(_own);
    public string OwnTip => Txt.GameOwnCountTip(_own);
}

/// <summary>
/// Games: the library KOS Engine keeps (games.json: every launcher's installed games, read from their own files), as a grid with
/// covers, search and sorting, under the Every game row (what gamemode changes for any game). A game opens its own page with the same
/// tabs, keeping only what differs from Every game (<see cref="GameSettingsPage"/>).
/// </summary>
public sealed class GamesPageViewModel : PageViewModel
{
    readonly IGamesHost _host;
    List<GameTile> _all = new();
    string _search = "";
    int _sort;
    GameTile? _selected;
    GameSettingsPage? _detail;
    readonly PendingBar _bar;
    string? _status, _everyText;

    /// <summary>Where the real host reads the library: KOS Engine's cache (the ui-shot probe can read the launchers instead).</summary>
    public static Func<GameLibraryFile?> LibrarySource { get; set; } = GameLibrary.Load;
    public static Func<GameHistoryFile> HistorySource { get; set; } = () => GameHistory.Load();
    /// <summary>Opens Games › Every game on a tab (the GPU and Peripherals pages' "In gamemode" links); set by the main window.</summary>
    public static Action<string>? OpenEveryGame { get; set; }

    static string Root(LibraryGame g) => Path.GetPathRoot(g.Folder) ?? "";
    /// <summary>The drives of these games that are hard disks, each asked once. shortcut: a disk mounted into a folder of another drive counts as that drive; ask per folder if someone has one.</summary>
    HashSet<string> HardDisks(IEnumerable<LibraryGame> games) => games.Select(Root).Distinct(StringComparer.OrdinalIgnoreCase).Where(r => r.Length > 0 && _host.OnHardDisk(r)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Home's cards: the games played last (covers read as the grid's are) and the last gamemode session's line. Two small files
    /// are read (the engine's library and the history): no launcher is scanned, and the grid is not filled.</summary>
    internal async Task<(IReadOnlyList<GameTile> Recent, string? LastSession)> HomeAsync(int count = 5)
    {
        var (library, history) = await Task.Run(() =>
        {
            try { return (_host.Library(), _host.History()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return ((GameLibraryFile?)null, new GameHistoryFile()); }
        });
        var games = library?.Games ?? [];
        var played = games.Where(g => g.LastPlayed is not null).OrderByDescending(g => g.LastPlayed).Take(count).ToList();
        var hdd = await Task.Run(() => HardDisks(played));
        var recent = played.Select(g => new GameTile(g, g.Program) { OnHardDisk = hdd.Contains(Root(g)) }).ToList();
        foreach (var t in recent) _ = LoadImage(t);
        var last = history.Games.SelectMany(g => g.Value.Select(s => (Program: g.Key, Session: s))).OrderByDescending(x => x.Session.Start).FirstOrDefault();
        if (last.Session is not { } s) return (recent, null);
        var name = games.FirstOrDefault(g => GameHistory.For(history, g.Program is { } p ? g.Programs.Append(p) : g.Programs).Contains(s))?.Name ?? last.Program;
        return (recent, Txt.HomeLastSession(name, Txt.GameHistoryLine(s.Start, s.Minutes, s.Fps, s.Low1, s.CpuTemp, s.GpuTemp)));
    }

    public GamesPageViewModel() : this(new GamesHost()) { }

    internal GamesPageViewModel(IGamesHost host) : base("games", Txt.PageGames, "", Txt.PageGamesSubtitle)
    {
        _host = host;
        AddCommand = new RelayCommand(Add);
        ReloadCommand = new RelayCommand(() => { _host.WakeEngine(); Toasts.Show(Txt.GamesRefresh + "…", ToastKind.Info); });
        CloseCommand = new RelayCommand(() => { Detail = null; Selected = null; });
        _bar = UsePending(() => { Detail?.Save(); return Task.CompletedTask; }, () => { if (Detail is { } d) MainViewModel.Fire(d.LoadAsync()); });
        EveryGameCommand = new AsyncCommand(() => OpenAsync(null));
        DownloadCoversCommand = new RelayCommand(ToggleDownloadCovers);
    }

    bool _downloadCovers;
    /// <summary>Covers the launchers don't keep come from the Steam store (KOS Engine downloads them; off by default).</summary>
    public bool DownloadCovers { get => _downloadCovers; private set => Set(ref _downloadCovers, value); }
    public ICommand DownloadCoversCommand { get; }

    void ToggleDownloadCovers()
    {
        var on = !_downloadCovers;
        if (Mutate(c => c.AutoGamemode.DownloadCovers = on) is { } problem) { Raise(nameof(DownloadCovers)); Toasts.Show(problem, ToastKind.Error); return; } // the switch goes back
        DownloadCovers = on;
        Toasts.Show(on ? Txt.GamesDownloadCoversOn : Txt.GamesDownloadCoversOff, ToastKind.Success);
    }

    public ObservableCollection<GameTile> Tiles { get; } = new();
    public IReadOnlyList<string> Sorts { get; } = [Txt.GamesSortLastPlayed, Txt.GamesSortName, Txt.GamesSortLauncher];
    public ICommand AddCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand EveryGameCommand { get; }
    /// <summary>The Every game row's line: what gamemode changes for any game.</summary>
    public string EveryGameText { get => _everyText ?? Txt.EveryGameRow(Txt.EveryGameNothing); private set => Set(ref _everyText, value); }
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public string CountText => Txt.GameCount(Tiles.Count, _all.Count);
    /// <summary>There are games and the search hides them all.</summary>
    public bool NoMatches => Tiles.Count == 0 && _all.Count > 0;
    public string NotReadNote => Txt.GamesNotRead;

    public string SearchText { get => _search; set { if (Set(ref _search, value ?? "")) Fill(); } }
    public int SortIndex { get => _sort; set { if (value is >= 0 and <= 2 && Set(ref _sort, value)) Fill(); } }

    /// <summary>The game whose page is open; choosing one in the grid opens its page.</summary>
    public GameTile? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            if (value is null) Detail = null;
            else _ = OpenAsync(value);
        }
    }

    /// <summary>The open page (a game's, or Every game's); null = the grid.</summary>
    public GameSettingsPage? Detail
    {
        get => _detail;
        internal set
        {
            var before = _detail;
            if (!Set(ref _detail, value)) return;
            if (before is not null) before.PendingChanged -= Pending;
            if (value is not null) value.PendingChanged += Pending;
            Pending();
            Raise(nameof(HasDetail)); Raise(nameof(ShowsGrid));
            if (value is null && _selected is not null) { _selected = null; Raise(nameof(Selected)); }
        }
    }
    public bool HasDetail => _detail is not null;
    /// <summary>The open page's changed fields wait on the pending bar: Apply saves them (as Save did), Discard reads the page again.</summary>
    void Pending() => _bar.Count = _detail?.PendingCount ?? 0;
    public bool ShowsGrid => _detail is null;

    /// <summary>Opens a game's page (or Every game's with null), on a tab when one is named.</summary>
    internal async Task OpenAsync(GameTile? tile, string? tab = null)
    {
        var page = new GameSettingsPage(this, _host, tile);
        await page.LoadAsync();
        if (tab is not null) page.SelectTab(tab);
        if (tile is not null && _selected != tile) { _selected = tile; Raise(nameof(Selected)); }
        Detail = page;
    }

    /// <summary>Opens Every game on a tab (the GPU and Peripherals pages' links, the equalizer, the command line).</summary>
    public Task OpenEveryGameAsync(string? tab = null) => OpenAsync(null, tab);

    /// <summary>Opens the page of the game whose program (or library id) is <paramref name="game"/>; false when the library has no such game.</summary>
    public async Task<bool> OpenGameAsync(string game, string? tab = null)
    {
        if (_all.Count == 0) await RefreshAsync();
        var key = GameList.Key(game);
        var tile = _all.FirstOrDefault(t => t.Game.Id == game)
            ?? _all.FirstOrDefault(t => t.Program is { } p && GameList.Key(p).Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? _all.FirstOrDefault(t => t.Game.Programs.Any(p => GameList.Key(p).Equals(key, StringComparison.OrdinalIgnoreCase)));
        if (tile is null) return false;
        await OpenAsync(tile, tab);
        return true;
    }

    public override async Task RefreshAsync()
    {
        var (library, config, hdd) = await Task.Run(() =>
        {
            var read = _host.Library();
            return (read, Load(), HardDisks(read?.Games ?? []));
        });
        GovernorConfig? Load() { try { return _host.LoadGovernor(); } catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return null; } }
        var chosen = config?.AutoGamemode.Games ?? [];
        DownloadCovers = config?.AutoGamemode.DownloadCovers ?? false;
        _all = (library?.Games ?? []).Select(g => new GameTile(g, g.Program ?? Chosen(chosen, g)) { OnHardDisk = hdd.Contains(Root(g)) }).ToList();
        Status = library is null ? Txt.GamesNoEngine : _all.Count == 0 ? Txt.GamesEmpty : null;
        Fill();
        if (config is not null) Count(config);
        if (_selected is { } open && _all.FirstOrDefault(t => t.Game.Id == open.Game.Id) is { } again) { _selected = again; Raise(nameof(Selected)); }
        foreach (var t in _all) _ = LoadImage(t);
    }

    /// <summary>The badges (each game's own settings) and the Every game line, from the config as saved.</summary>
    void Count(GovernorConfig config)
    {
        IReadOnlyCollection<GamemodePeripheralEntry>? devices = null;
        try { devices = _host.PeripheralConfig()?.Devices; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { Log.Warn($"Games: gamemode's peripherals can't be read: {ex.Message}"); }
        foreach (var t in _all)
        {
            var g = t.Program is { } p ? config.AutoGamemode.SettingsFor(p) : null;
            g?.Migrate(devices); // counted the way its page shows it (this config copy is never saved)
            t.OwnCount = GameSettingsPage.CountOwn(g);
        }
        EveryGameText = Txt.EveryGameRow(EverySummary(config));
    }

    /// <summary>After a save: the badges and the Every game line again.</summary>
    internal void Recount()
    {
        try { Count(_host.LoadGovernor()); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { Log.Warn($"Games: the Governor config can't be read: {ex.Message}"); }
    }

    /// <summary>Every game in a line: the GPU profile, each device's values, the equalizer and the screen (what's set only).</summary>
    string EverySummary(GovernorConfig config)
    {
        var parts = new List<string>();
        try
        {
            if (_host.GamemodeGpu().On is { } gpu) parts.Add("GPU " + gpu);
            foreach (var e in _host.PeripheralConfig()?.Devices ?? [])
                if (Txt.PeripheralGamemodeValues(e, e.DockBattery is not null) is { Length: > 0 } v) parts.Add($"{e.Name} {v}");
            foreach (var o in _host.EqOutputs())
                if (o.Gamemode is { } eq) parts.Add($"{Txt.GameEqLabel} {eq}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { Log.Warn($"Games: Every game can't be read: {ex.Message}"); }
        if (config.EveryGame is { } d)
        {
            if (d.Vibrance is { } v) parts.Add($"{Txt.GameVibranceLabel} {v} %");
            if (d.Hdr is { } h) parts.Add($"HDR {(h ? Txt.GameHdrOn : Txt.GameHdrOff)}");
            if (d.DisplayMode is { } m) parts.Add(m.ToString());
        }
        return parts.Count == 0 ? Txt.EveryGameNothing : string.Join(" · ", parts.Distinct());
    }

    /// <summary>A program the user chose for a game: marked a game in KOS Governor's list with the game's name.</summary>
    static string? Chosen(List<GameEntry> list, LibraryGame g) =>
        list.FirstOrDefault(e => !e.IsBlacklisted && string.Equals(e.DisplayName, g.Name, StringComparison.OrdinalIgnoreCase))?.Name;

    internal async Task LoadImage(GameTile t)
    {
        try
        {
            t.OwnImage = _host.HasOwnImage(t.Game);
            t.Image = null; // the cover or the icon may change places (Raise)
            t.Image = await _host.Image(t.Game);
        }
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
        Raise(nameof(NoMatches));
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

/// <summary>The real host: the engine's files, the Governor config, the card, the screen, the launchers.</summary>
internal sealed class GamesHost : IGamesHost
{
    public bool OnHardDisk(string folder) => DriveNotices.IsHardDisk(folder);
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
        var config = GamemodeGpu_.Load() ?? new GamemodeGpu_();
        var key = GamemodeGpu_.GameKey(program);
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
        if (GameCovers.Own(GameCovers.Folder, game.Id) is { } own && await Task.Run(() => Cover(own)) is { } mine) return mine;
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

    public (string? On, string? Off) GamemodeGpu() => GamemodeGpu_.Load() is { } g ? (g.On?.Name, g.Off?.Name) : (null, null);

    public void SetGamemodeGpu(string? on, string? off)
    {
        if (!Core.Execution.Elevation.IsAdmin) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
        var saved = GamemodeGpu_.Load() ?? new GamemodeGpu_(); // the games' own profiles stay
        if (saved.On?.Name == on && saved.Off?.Name == off && !saved.Suspended) return;
        var profiles = GpuProfileStore.Load().Profiles;
        if (GpuTuner.List().FirstOrDefault() is not { } card) throw new InvalidOperationException(Txt.GameGpuNoCard);
        GamemodeGpuProfile? Build(string? name, GamemodeGpuProfile? kept, GpuState state) => name is null ? null
            : profiles.FirstOrDefault(p => p.Name == name) is { } p ? GpuPageViewModel.Build(p, state)
            : kept?.Name == name ? kept : throw new InvalidOperationException(string.Format(Txt.GameGpuNoProfile, name));
        using (GpuTuner.UseNvml())
        {
            var state = GpuTuner.ReadState(card.BusId);
            (saved.On, saved.Off, saved.Suspended) = (Build(on, saved.On, state), Build(off, saved.Off, state), false); // choosing again lifts a pause
        }
        saved.Save();
        Log.Info($"Gamemode GPU profiles saved from Games › Every game: on = {on ?? "none"}; off = {off ?? "back to how it was"}.");
    }

    public IReadOnlyList<GameDevice> Devices()
    {
        var list = new List<GameDevice>();
        try
        {
            foreach (var d in Core.Peripherals.Hid.HidDevices.List().Select(PeripheralRegistry.Claim).OfType<PeripheralDriver>())
            {
                if (d.BatteryOnly) continue;
                try { if (Capabilities(d, d.Read()) is { } g && !list.Any(x => x.VendorId == g.VendorId && x.ProductId == g.ProductId)) list.Add(g); }
                catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { Log.Info($"Games: {d.Device.Product} not read ({ex.Message})."); }
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { Log.Warn($"Games: the devices can't be listed: {ex.Message}"); }
        return list;
    }

    /// <summary>What gamemode can set on a device, decided as the Peripherals page's gamemode card did: live DPI, a polling rate, its light
    /// (off, or an effect where the driver writes one live or stores everything; a dock's ring). Null when nothing.</summary>
    internal static GameDevice? Capabilities(PeripheralDriver d, PeripheralState s)
    {
        var dock = d is Core.Peripherals.Razer.RazerDriver { IsDock: true };
        var writable = d.Writable;
        var dpi = (d.HasLiveDpi || d is Core.Peripherals.AttackShark.AttackSharkDriver) && writable.Contains(PeripheralSetting.Dpi) && s.Dpi is { } x ? x : null;
        var rates = writable.Contains(PeripheralSetting.PollingRate) && s.Polling is { } p ? p.Supported : [];
        var off = d.HasLiveBrightness || d is Core.Peripherals.Royuan.RoyuanDriver || d is Core.Peripherals.AttackShark.AttackSharkDriver && (s.Brightness is not null || s.Lighting is not null);
        var effects = writable.Contains(PeripheralSetting.Lighting) && !dock
            && d is Core.Peripherals.Razer.RazerDriver or Core.Peripherals.Royuan.RoyuanDriver or Core.Peripherals.AttackShark.AttackSharkDriver
            ? d.Effects.Where(e => e is not LightingEffect.Off and not LightingEffect.Other).ToList() : [];
        if (dpi is null && rates.Count == 0 && !off && effects.Count == 0) return null;
        var kind = dock ? Txt.PeriKindDock : d.Kind switch { PeripheralKind.Mouse => Txt.PeriKindMouse, PeripheralKind.Keyboard => Txt.PeriKindKeyboard, _ => Txt.PeriKindOther };
        return new GameDevice(d.Device.VendorId, d.Device.ProductId, d.Model ?? s.Name ?? d.Device.Product ?? $"{d.Device.VendorId:X4}:{d.Device.ProductId:X4}", kind,
            dpi?.Min ?? 0, dpi?.Max ?? 0, rates, effects, off, dock);
    }

    public GamemodePeripheral? PeripheralConfig() => GamemodePeripheral.Load();

    public void SavePeripheralConfig(GamemodePeripheral config)
    {
        if (!Core.Execution.Elevation.IsAdmin) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
        config.Save();
        Log.Info($"Gamemode peripheral profiles saved from Games › Every game: {string.Join("; ", config.Devices.Select(e => $"{e.Name} {Txt.PeripheralGamemodeValues(e, e.DockBattery is not null)}"))}.");
    }

    public IReadOnlyList<EqOutput> EqOutputs()
    {
        try
        {
            var presets = EqPresets.All().Select(p => p.Name).ToList();
            return EqConfig.Load().Devices.Select(d => new EqOutput(d.EndpointId, d.Name, d.Profiles.Select(p => p.Name).Concat(presets).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), d.Gamemode)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { Log.Warn($"Games: the equalizer's devices can't be read: {ex.Message}"); return []; }
    }

    public void SetEqGamemode(IReadOnlyDictionary<string, string?> byEndpoint)
    {
        if (!Core.Execution.Elevation.IsAdmin) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
        var config = EqConfig.Load();
        var changed = config.Devices.Where(d => byEndpoint.TryGetValue(d.EndpointId, out var g) && d.Gamemode != g).ToList();
        foreach (var d in changed) d.Gamemode = byEndpoint[d.EndpointId];
        if (changed.Count == 0) return;
        config.Save();
        foreach (var d in changed) EqConfig.Play(d); // what it plays now (the gamemode profile while gamemode is on)
        Log.Info($"Equalizer gamemode profiles saved from Games › Every game: {string.Join("; ", changed.Select(d => $"{d.Name} = {d.Gamemode ?? "its usual one"}"))}.");
    }

    public (bool Installed, bool Running) Rtss() => KosGovernor.Core.Rtss.State();
    public string? StartRtss() => KosGovernor.Core.Rtss.EnsureRunning();
    public GameAntiCheatState AntiCheat(LibraryGame game) => new(KosToolbox.Core.SystemInfo.AntiCheatCompat.Mode(), GameAntiCheats.ScanGame(game), GameAntiCheats.Loaded());
    public bool IsAdmin => Core.Execution.Elevation.IsAdmin;
    public void OpenGovernor() => Core.Execution.KosApps.Start("governor", "KosGovernor.exe");

    public string? PickImage()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Txt.GameImageFilter, Title = Txt.GameChooseImage, RestoreDirectory = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool HasOwnImage(LibraryGame game) => GameCovers.Own(GameCovers.Folder, game.Id) is not null;

    /// <summary>Whether this Toolbox runs as administrator (a test sets it).</summary>
    internal Func<bool> Elevated { get; init; } = () => Core.Execution.Elevation.IsAdmin;

    public string? SetOwnImage(LibraryGame game, string? path)
    {
        // The folder is the user's own: as administrator a link planted in it could send the write or the delete anywhere
        if (Elevated()) return Txt.GameImageNotAsAdmin;
        var folder = GameCovers.Folder;
        try
        {
            // a new name for a new image (what keeps pictures by path shows it), then the game's older files go
            string? target = null;
            if (path is not null && SaveOwnImage(path, target = GameCovers.NewPath(folder, game.Id)) is { } why) return why;
            foreach (var old in GameCovers.Others(folder, game.Id, target)) File.Delete(old);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    internal const int OwnImageMaxBytes = 20 * 1024 * 1024, OwnImageMaxPixels = 25_000_000, OwnImageWidth = 600, OwnImageHeight = 900;

    /// <summary>
    /// A file the user chose, as a game's image: only PNG, JPEG, BMP or GIF (by their first bytes, each through its own decoder: no other
    /// installed image codec is ever loaded), at most 20 MB and 25 million pixels (what decoding it takes is bounded too), read through one handle; the first frame is reduced to fit
    /// 600 × 900 and saved again as a PNG (nothing of the file but its pixels is kept). Null = saved, else why not.
    /// </summary>
    internal static string? SaveOwnImage(string source, string target, long maxPixels = OwnImageMaxPixels)
    {
        byte[] bytes;
        using (var f = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (f.Length > OwnImageMaxBytes) return Txt.GameImageTooBig(OwnImageMaxBytes / 1024 / 1024);
            if (f.Length < 8) return Txt.GameImageNotImage;
            bytes = new byte[f.Length];
            f.ReadExactly(bytes);
        }
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            BitmapDecoder? decoder =
                bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None)
                : bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None)
                : bytes[0] == 'B' && bytes[1] == 'M' ? new BmpBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None)
                : bytes.AsSpan(0, 4).SequenceEqual("GIF8"u8) ? new GifBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None)
                : null;
            if (decoder is null || decoder.Frames.Count == 0) return Txt.GameImageNotImage;
            var frame = decoder.Frames[0]; // its size comes from the header; the pixels are decoded only below, once it's checked
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0) return Txt.GameImageNotImage;
            if ((long)frame.PixelWidth * frame.PixelHeight > maxPixels) return Txt.GameImageTooManyPixels(OwnImageMaxPixels / 1_000_000);
            var scale = Math.Min(1, Math.Min((double)OwnImageWidth / frame.PixelWidth, (double)OwnImageHeight / frame.PixelHeight));
            BitmapSource image = scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : frame;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0)));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) encoder.Save(f);
            File.Move(temp, target, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return Txt.GameImageNotImage;
        }
    }

    public string? PickProgram(string? folder)
    {
        // RestoreDirectory: the dialog would leave this (elevated) process's current folder in the game's folder
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Txt.ProgramsExeFilter, Title = Txt.GamesAddTitle, RestoreDirectory = true };
        if (folder is not null) dialog.InitialDirectory = folder;
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
