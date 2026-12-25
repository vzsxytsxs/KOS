namespace KosGovernor.Core;

/// <summary>
/// Anti-cheat compatibility on Automatic: whether the games open now may run without safe mode. They may only when every one of them is a library game the user
/// marked as having no anti-cheat (<see cref="AutoGamemodeSettings.NoAntiCheat"/>, by the game's id: the process runs from that game's folder), none was found in
/// its folder (<see cref="GameAntiCheats"/>), Riot Vanguard and FACEIT aren't loaded and no anti-cheat's program runs. Anything not known yet, or that can't be
/// read, is safe mode, and so is having no game open. A game's folder is looked through once per opening of its program, one at a time on a thread with low
/// disk priority: the game starts in safe mode and leaves it when the answer is in.
/// </summary>
internal sealed class AntiCheatGuard
{
    /// <summary>One look through a folder. <see cref="Started"/>: it saw the files as they were from then on.</summary>
    sealed class Look(long started)
    {
        public long Started => started;
        public volatile AntiCheatScan? Answer;
        /// <summary>No open program needs it anymore: it isn't started, or ends early.</summary>
        public volatile bool Dropped;
    }
    /// <summary>A process of this session: the folder to look through, whether only the program's own, its library game, and whether that game's mark covers it.</summary>
    sealed record Place(string Folder, bool Above, LibraryGame? Game, bool Markable);

    readonly Func<int, string?> _imagePath;
    readonly Func<string, bool, Func<bool>, AntiCheatScan> _scan;
    readonly Func<IReadOnlyList<string>> _loaded;
    readonly Action<Action> _run;
    readonly Dictionary<(int Pid, long Create), Place> _places = new();
    /// <summary>By folder and program name: a program that closed and opened again is a new opening, even while the game's launcher stays open.</summary>
    readonly Dictionary<(string Folder, string Program), Look> _looks = new();
    IReadOnlyList<LibraryGame>? _libraryUsed;

    /// <summary>A folder's answer is in (another thread): the engine looks again at once.</summary>
    public event Action? Answered;

    public AntiCheatGuard(Func<int, string?>? imagePath = null, Func<string, bool, Func<bool>, AntiCheatScan>? scan = null, Func<IReadOnlyList<string>>? loaded = null, Action<Action>? run = null)
    {
        _imagePath = imagePath ?? ProcessControl.ImagePath;
        _scan = scan ?? ((folder, above, stop) => GameAntiCheats.Scan(folder, above, stop: stop));
        _loaded = loaded ?? (() => GameAntiCheats.Loaded());
        _run = run ?? InBackground;
    }

    /// <summary>Why the games open now run in safe mode; null = they don't.</summary>
    /// <param name="library">The library's games: a program running from the folder of one that isn't a game to gamemode is looked at too. It needs no mark only when the user
    /// took the game out of automatic gamemode, or the program is a helper's or "never a game" (<paramref name="neverGame"/>); else it is one the engine hasn't learned yet.</param>
    public string? Reason(IReadOnlyList<ProcessEntry> snapshot, int session, Func<string, bool> isGame, AutoGamemodeSettings settings, IReadOnlyList<LibraryGame> library, Func<string, bool>? neverGame = null)
    {
        Forget(snapshot, library);
        string? why = null;
        var any = false;
        foreach (var p in snapshot)
        {
            if (p.SessionId != session || !isGame(p.Name)) continue;
            any = true;
            if (At(p, library) is not { } place) { why ??= $"where {p.Name} runs from couldn't be read"; continue; }
            var found = Found(p, place); // looked through even when another reason holds: the answer is ready when that one ends
            why ??= !Marked(place) ? $"{p.Name} isn't a game marked as having no anti-cheat" : found;
        }
        if (!any) return "no game is open";
        if (why is not null) return why;
        if (library.Count > 0)
            foreach (var p in snapshot)
            {
                if (p.SessionId != session || p.Pid <= 4 || isGame(p.Name) || At(p, library) is not { Game: { } hidden } place) continue;
                if (settings.LibraryOff?.Contains(hidden.Id) != true && !GameLibrary.IsHelper(p.Name) && neverGame?.Invoke(p.Name) != true && !Marked(place)) return $"{p.Name} isn't a game marked as having no anti-cheat";
                if (Found(p, place) is { } found) return found;
            }
        return OnThePc(snapshot);

        bool Marked(Place p) => p is { Markable: true, Game: { } game } && settings.NoAntiCheat?.Contains(game.Id) == true;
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

    string? Found(ProcessEntry p, Place place)
    {
        var key = Key(place.Folder, p.Name);
        if (!_looks.TryGetValue(key, out var look))
        {
            // Another program of the game, opened after this one, already has the folder looked through: the same files.
            look = _looks.FirstOrDefault(l => l.Key.Folder == key.Folder && l.Value.Started >= p.CreateTime).Value;
            if (look is null)
            {
                var mine = look = new Look(DateTime.UtcNow.ToFileTimeUtc());
                _run(() =>
                {
                    if (mine.Dropped) return;
                    try { mine.Answer = _scan(place.Folder, place.Above, () => mine.Dropped); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { mine.Answer = new([], ex.Message); }
                    Answered?.Invoke();
                });
            }
            _looks[key] = look;
        }
        return look.Answer switch
        {
            null => $"{p.Name}'s folder is still being looked through",
            { Found.Count: > 0 } s => $"{string.Join(", ", s.Found)} is in {p.Name}'s folder",
            { Problem: { } problem } => $"{p.Name}'s folder couldn't be checked ({problem})",
            _ => null,
        };
    }

    static (string Folder, string Program) Key(string folder, string program) => (folder.ToUpperInvariant(), program.ToUpperInvariant());

    /// <summary>Null: its path can't be read now (asked again at the next tick).</summary>
    Place? At(ProcessEntry p, IReadOnlyList<LibraryGame> library)
    {
        var key = (p.Pid, p.CreateTime);
        if (_places.TryGetValue(key, out var place)) return place;
        if (_imagePath(p.Pid) is not { } path || Path.GetDirectoryName(path) is not { Length: > 0 } own) return null;
        var game = GameLibrary.Owner(library, path);
        var (folder, above) = game is not null ? GameAntiCheats.Where(game) : (own, true);
        // A program added by hand can sit in a folder with other games in it (D:\Games): its mark is for that very program.
        var markable = game is not null && (game.Launcher != "Added" || path.Equals(game.Exe, StringComparison.OrdinalIgnoreCase));
        return _places[key] = new(folder ?? own, above, game, markable);
    }

    /// <summary>Drops closed processes, and the answers no open program needs: the next opening looks again, so a game that updated is looked at with its new files.</summary>
    void Forget(IReadOnlyList<ProcessEntry> snapshot, IReadOnlyList<LibraryGame> library)
    {
        if (_places.Count == 0 && _looks.Count == 0) { _libraryUsed = library; return; }
        var alive = new Dictionary<(int, long), ProcessEntry>(snapshot.Count);
        foreach (var p in snapshot) alive[(p.Pid, p.CreateTime)] = p;
        var closed = _places.Keys.Where(k => !alive.ContainsKey(k)).ToList();
        foreach (var k in closed) _places.Remove(k);
        if (closed.Count > 0)
        {
            var needed = _places.Select(p => Key(p.Value.Folder, alive[p.Key].Name)).ToHashSet();
            var dropped = _looks.Where(l => !needed.Contains(l.Key)).ToList();
            foreach (var l in dropped) _looks.Remove(l.Key);
            foreach (var l in dropped) if (!_looks.ContainsValue(l.Value)) l.Value.Dropped = true;
        }
        // The library changed: which game a process belongs to is looked up again (the answers of what stays open stay).
        if (ReferenceEquals(library, _libraryUsed)) return;
        _libraryUsed = library;
        var open = _places.Keys.ToList();
        _places.Clear();
        foreach (var k in open) At(alive[k], library);
    }

    /// <summary>One look at a time, whatever opens and closes meanwhile.</summary>
    static readonly object OneAtATime = new();

    static void InBackground(Action look) => new Thread(() =>
    {
        SetThreadPriority(GetCurrentThread(), 0x10000); // THREAD_MODE_BACKGROUND_BEGIN: low CPU, disk and memory priority, so the game that is loading comes first
        lock (OneAtATime) look();
    }) { IsBackground = true, Name = "Anti-cheat search" }.Start();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr thread, int priority);
}
