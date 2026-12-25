namespace KosGovernor.Core;

/// <summary>
/// Anti-cheat compatibility on Automatic: whether the games open now may run without safe mode. They may only when every one of them is marked by the user as
/// having no anti-cheat (<see cref="PerGameSettings.NoAntiCheat"/>), none was found in its folder (<see cref="GameAntiCheats"/>), Riot Vanguard and FACEIT aren't
/// loaded and no anti-cheat's program runs. Anything not known yet, or that can't be read, is safe mode, and so is having no game open. A game's folder is
/// looked through once per opening, on a thread of its own with low disk priority: the game starts in safe mode and leaves it when the answer is in.
/// </summary>
internal sealed class AntiCheatGuard
{
    sealed class Folder { public volatile AntiCheatScan? Scan; }
    /// <summary>A process of this session: the folder to look through (null: its path can't be read), whether only the program's own, and its library game.</summary>
    sealed record Place(string? Folder, bool Above, LibraryGame? Game);

    readonly Func<int, string?> _imagePath;
    readonly Func<string, bool, AntiCheatScan> _scan;
    readonly Func<IReadOnlyList<string>> _loaded;
    readonly Action<Action> _run;
    readonly Dictionary<(int Pid, long Create), Place> _places = new();
    readonly Dictionary<string, Folder> _folders = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<LibraryGame>? _libraryUsed;

    /// <summary>A folder's answer is in (pool thread): the engine looks again at once.</summary>
    public event Action? Answered;

    public AntiCheatGuard(Func<int, string?>? imagePath = null, Func<string, bool, AntiCheatScan>? scan = null, Func<IReadOnlyList<string>>? loaded = null, Action<Action>? run = null)
    {
        _imagePath = imagePath ?? ProcessControl.ImagePath;
        _scan = scan ?? ((folder, above) => GameAntiCheats.Scan(folder, above));
        _loaded = loaded ?? (() => GameAntiCheats.Loaded());
        _run = run ?? InBackground;
    }

    /// <summary>Why the games open now run in safe mode; null = they don't.</summary>
    /// <param name="library">The library's games: a program running from the folder of one that doesn't turn gamemode on is looked at too (it needs no mark).</param>
    public string? Reason(IReadOnlyList<ProcessEntry> snapshot, int session, Func<string, bool> isGame, AutoGamemodeSettings settings, IReadOnlyList<LibraryGame> library)
    {
        Forget(snapshot, library);
        string? why = null;
        var any = false;
        foreach (var p in snapshot)
        {
            if (p.SessionId != session || !isGame(p.Name)) continue;
            any = true;
            var place = At(p, library);
            why ??= !Marked(settings, p.Name, place.Game) ? $"{p.Name} isn't marked as having no anti-cheat" : null;
            var found = Found(p, place); // looked through even when another reason holds: the answer is ready when that one ends
            why ??= found;
        }
        if (!any) return "no game is open";
        if (why is not null) return why;
        foreach (var p in snapshot)
            if (library.Count > 0 && p.SessionId == session && p.Pid > 4 && !isGame(p.Name) && !GameLibrary.IsHelper(p.Name) && At(p, library) is { Game: not null } place && Found(p, place) is { } hidden) return hidden;
        return OnThePc(snapshot);
    }

    /// <summary>Riot Vanguard or FACEIT loaded, or an anti-cheat's program running, whichever game brought it; null = none.</summary>
    public string? OnThePc(IReadOnlyList<ProcessEntry> snapshot)
    {
        foreach (var p in snapshot) if (GamemodeSystem.IsAntiCheat(p.Name)) return $"{p.Name} is running";
        IReadOnlyList<string> loaded;
        try { loaded = _loaded(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return $"whether an anti-cheat is loaded couldn't be read ({ex.Message})"; }
        return loaded.Count > 0 ? $"{string.Join(", ", loaded)} is loaded" : null;
    }

    /// <summary>The mark is kept under the game's main program; a library game's other programs are the same game.</summary>
    internal static bool Marked(AutoGamemodeSettings settings, string program, LibraryGame? game) =>
        settings.SettingsFor(program)?.NoAntiCheat == true || game is not null && (game.Programs.Any(p => settings.SettingsFor(p)?.NoAntiCheat == true)
            || game.Program is { } main && settings.SettingsFor(main)?.NoAntiCheat == true);

    string? Found(ProcessEntry p, Place place)
    {
        if (place.Folder is not { } path) return $"where {p.Name} runs from couldn't be read";
        if (!_folders.TryGetValue(path, out var folder))
        {
            _folders[path] = folder = new Folder();
            var mine = folder;
            _run(() =>
            {
                try { mine.Scan = _scan(path, place.Above); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { mine.Scan = new([], ex.Message); }
                Answered?.Invoke();
            });
        }
        return folder.Scan switch
        {
            null => $"{p.Name}'s folder is still being looked through",
            { Found.Count: > 0 } s => $"{string.Join(", ", s.Found)} is in {p.Name}'s folder",
            { Problem: { } problem } => $"{p.Name}'s folder couldn't be checked ({problem})",
            _ => null,
        };
    }

    Place At(ProcessEntry p, IReadOnlyList<LibraryGame> library)
    {
        var key = (p.Pid, p.CreateTime);
        if (_places.TryGetValue(key, out var place)) return place;
        var path = _imagePath(p.Pid);
        var game = path is null ? null : GameLibrary.Owner(library, path);
        var (folder, above) = game is not null ? GameAntiCheats.Where(game) : (path is null ? null : Path.GetDirectoryName(path), true);
        return _places[key] = new(folder, above, game);
    }

    /// <summary>Closed processes, and the answers of folders nothing runs from anymore: the next opening looks again, so a game that updated is looked at with its new files.</summary>
    void Forget(IReadOnlyList<ProcessEntry> snapshot, IReadOnlyList<LibraryGame> library)
    {
        // The library changed: which game a process belongs to is looked up again (the folders' answers stay).
        if (!ReferenceEquals(library, _libraryUsed)) { _libraryUsed = library; _places.Clear(); return; }
        if (_places.Count == 0) return;
        var alive = new HashSet<(int, long)>(snapshot.Count);
        foreach (var p in snapshot) alive.Add((p.Pid, p.CreateTime));
        var closed = _places.Keys.Where(k => !alive.Contains(k)).ToList();
        if (closed.Count == 0) return;
        foreach (var k in closed) _places.Remove(k);
        foreach (var f in _folders.Keys.Where(f => !_places.Values.Any(p => f.Equals(p.Folder, StringComparison.OrdinalIgnoreCase))).ToList()) _folders.Remove(f);
    }

    static void InBackground(Action look) => new Thread(() =>
    {
        SetThreadPriority(GetCurrentThread(), 0x10000); // THREAD_MODE_BACKGROUND_BEGIN: low CPU, disk and memory priority, so the game that is loading comes first
        look();
    }) { IsBackground = true, Name = "Anti-cheat search" }.Start();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr thread, int priority);
}
