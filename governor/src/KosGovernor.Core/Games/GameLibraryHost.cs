namespace KosGovernor.Core;

/// <summary>
/// KOS Engine's copy of the game library: read at start (on a pool thread) and again when a launcher's files change (folder
/// watchers, debounced), written to games.json for the toolbox, KOS Start and the phone. Between changes it costs nothing per tick
/// but a flag check: no polling of the launchers.
/// </summary>
public sealed class GameLibraryHost : IDisposable
{
    /// <summary>Quiet time after the last file change before the launchers are read again (an install writes many files).</summary>
    internal static readonly TimeSpan Debounce = TimeSpan.FromSeconds(3);

    readonly Func<GovernorConfig> _config;
    readonly Func<LibraryRoots> _roots;
    readonly Func<GameLibraryFile, bool> _save;
    readonly List<FileSystemWatcher> _watchers = new();
    readonly object _lock = new();
    GameLibraryFile _file = new();
    long _dirtyAt = -1, _learnedAt = -1;
    int _scanning;
    string _addedKey = "";

    /// <summary>Raised (pool thread) after a scan or a learned program changed the library.</summary>
    public event Action? Changed;

    readonly CoverDownload? _covers;

    /// <param name="covers">The Steam store's covers, asked after a scan while the option is on (null: never, as in the tests that don't say).</param>
    public GameLibraryHost(Func<GovernorConfig> config, Func<LibraryRoots>? roots = null, Func<GameLibraryFile, bool>? save = null, CoverDownload? covers = null)
    {
        _config = config;
        _roots = roots ?? LibraryRoots.Local;
        _save = save ?? GameLibrary.Save;
        _covers = covers;
    }

    /// <summary>The library now (any thread; replaced whole, never changed in place).</summary>
    public IReadOnlyList<LibraryGame> Games { get { lock (_lock) return _file.Games; } }
    public GameLibraryFile File { get { lock (_lock) return _file; } }

    /// <summary>The library as given (tests: the cache as read at start, without a scan).</summary>
    internal void Use(GameLibraryFile file) { lock (_lock) _file = file; }

    /// <summary>Starts with what the cache had, then reads the launchers on a pool thread and starts watching their folders.</summary>
    public void Start()
    {
        if (GameLibrary.Load() is { } cached) lock (_lock) _file = cached;
        _addedKey = AddedKey(_config());
        Scan(watch: true);
    }

    /// <summary>Every engine tick: a change seen long enough ago, or added programs changed in the config, reads the launchers again; programs learned are saved.</summary>
    public void Sync(long nowMs)
    {
        var added = AddedKey(_config());
        if (added != _addedKey) { _addedKey = added; Interlocked.Exchange(ref _dirtyAt, nowMs - (long)Debounce.TotalMilliseconds); }
        var dirty = Interlocked.Read(ref _dirtyAt);
        if (dirty >= 0 && nowMs - dirty >= Debounce.TotalMilliseconds && Interlocked.CompareExchange(ref _dirtyAt, -1, dirty) == dirty) Scan(watch: false);
        var learned = Interlocked.Read(ref _learnedAt);
        if (learned >= 0 && nowMs - learned >= Debounce.TotalMilliseconds && Interlocked.CompareExchange(ref _learnedAt, -1, learned) == learned)
            ThreadPool.QueueUserWorkItem(_ => Write(File));
    }

    /// <summary>The toolbox asked for a fresh read (its Games page's Refresh), or a test.</summary>
    public void Refresh() => Interlocked.Exchange(ref _dirtyAt, Environment.TickCount64 - (long)Debounce.TotalMilliseconds);

    static string AddedKey(GovernorConfig c) => string.Join("|", (c.AutoGamemode.AddedGames ?? []).Select(a => a.Path + "*" + a.Name));

    void Scan(bool watch)
    {
        if (Interlocked.Exchange(ref _scanning, 1) == 1) { Refresh(); return; } // one at a time; the change is read after it
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var started = Environment.TickCount64;
                var config = _config();
                var download = config.AutoGamemode.DownloadCovers;
                var roots = _roots();
                roots = roots with { Downloaded = download ? roots.Downloaded ?? CoverDownload.Folder : null }; // off: the ones kept aren't shown
                var file = GameLibrary.Scan(roots, config.AutoGamemode.AddedGames, File);
                lock (_lock) _file = file;
                Write(file);
                Log.Info($"Game library: {file.Games.Count} game(s) from {(file.Launchers.Count == 0 ? "no launcher" : string.Join(", ", file.Launchers))} in {Environment.TickCount64 - started} ms.");
                if (watch) Watch(roots, file);
                Changed?.Invoke();
                if (download && _covers is { } covers) _ = Download(covers, file);
            }
            catch (Exception ex) { Log.Error("Game library: reading the launchers failed", ex); }
            finally { Volatile.Write(ref _scanning, 0); EngineMemory.TrimSoon(); } // the launchers' files as text, and at the start all that starting left
        });
    }

    /// <summary>A round of downloads after a scan; covers saved = the library is read again (it then finds them in the folder, so no new round asks).</summary>
    async Task Download(CoverDownload covers, GameLibraryFile file)
    {
        try { if (await covers.RunAsync(file.Games) > 0) Refresh(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Covers: the download stopped ({ex.GetType().Name}: {ex.Message})."); } // a pool thread: never ends the engine
    }

    void Write(GameLibraryFile file)
    {
        try { _save(file); }
        // InvalidOperationException: the folder isn't KOS's own (a link, another owner); thrown on a pool thread it would end the engine
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Warn($"Game library: games.json not written ({ex.Message})."); }
    }

    /// <summary>The folders whose files name the games: each launcher's that exists now (a launcher installed later is read at the next start or Refresh).</summary>
    internal static List<(string Folder, string Filter, bool Subfolders)> Watched(LibraryRoots roots, GameLibraryFile file)
    {
        var list = new List<(string, string, bool)>();
        if (roots.SteamPath is { } steam)
            foreach (var lib in SteamLibrary.Libraries(steam, GameLibrary.ReadSmall(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))))
                list.Add((Path.Combine(lib, "steamapps"), "*.*", false)); // appmanifest_*.acf and libraryfolders.vdf
        foreach (var (folder, filter, sub) in LauncherReaders.Watched(roots)) list.Add((folder, filter, sub));
        return list.Where(w => Directory.Exists(w.Item1)).ToList();
    }

    void Watch(LibraryRoots roots, GameLibraryFile file)
    {
        foreach (var (folder, filter, sub) in Watched(roots, file))
            try
            {
                var w = new FileSystemWatcher(folder, filter) { IncludeSubdirectories = sub, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName, InternalBufferSize = 8192 };
                FileSystemEventHandler changed = (_, e) => Touch(e.Name);
                w.Created += changed; w.Changed += changed; w.Deleted += changed;
                w.Renamed += (_, e) => Touch(e.Name);
                w.Error += (_, _) => Refresh(); // the buffer overflowed: read everything again
                w.EnableRaisingEvents = true;
                lock (_lock) _watchers.Add(w);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { Log.Warn($"Game library: {folder} can't be watched ({ex.Message})."); }
    }

    void Touch(string? name)
    {
        if (Counts(name)) Interlocked.Exchange(ref _dirtyAt, Environment.TickCount64);
    }

    /// <summary>Only the launchers' list files count (Steam's downloading\ and temp\ change all the time during a download).</summary>
    internal static bool Counts(string? name)
    {
        var ext = Path.GetExtension(name ?? "").ToLowerInvariant();
        return ext is ".acf" or ".vdf" or ".yaml" or ".item" or ".json" or ".info" or ".dat";
    }

    /// <summary>
    /// A process the engine saw running from <paramref name="game"/>'s folder: its program joins the game's programs (the first one is
    /// the main one, its path the game's program when the launcher didn't name it). Saved a few seconds later. Returns whether it was new.
    /// </summary>
    public bool Learn(LibraryGame game, string program, string imagePath)
    {
        var key = GameList.Key(program);
        lock (_lock)
        {
            var current = _file.Games.FirstOrDefault(g => g.Id == game.Id);
            if (current is null || current.Programs.Contains(key, StringComparer.OrdinalIgnoreCase) || current.Programs.Count >= GameLibrary.MaxPrograms) return false;
            // replaced, not changed in place: readers on other threads keep the list they have
            var copy = new LibraryGame
            {
                Id = current.Id, Launcher = current.Launcher, Name = current.Name, Folder = current.Folder, Cover = current.Cover, Icon = current.Icon,
                LastPlayed = current.LastPlayed, Storage = current.Storage, LaunchData = current.LaunchData,
                Exe = current.Exe ?? imagePath, Programs = [.. current.Programs, key],
            };
            _file = new GameLibraryFile { Version = _file.Version, Updated = DateTime.UtcNow, Launchers = _file.Launchers, Games = _file.Games.Select(g => g.Id == game.Id ? copy : g).ToList() };
        }
        Interlocked.Exchange(ref _learnedAt, Environment.TickCount64);
        Log.Info($"Game library: {key}.exe runs from {game.Name}'s folder; it counts as that game.");
        Changed?.Invoke();
        return true;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
        }
    }
}
