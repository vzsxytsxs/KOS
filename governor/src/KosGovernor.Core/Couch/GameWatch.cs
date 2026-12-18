namespace KosGovernor.Core;

/// <summary>A library game with a process running now: its processes and when the first of them started (unix seconds).</summary>
public sealed record RunningGame(LibraryGame Game, List<int> Pids, long SinceUnix);

/// <summary>Which library game runs now, for the couch's "playing now" (pure).</summary>
public static class CouchRunning
{
    const long UnixEpochFileTime = 116444736000000000;

    /// <summary>
    /// The game whose program (<paramref name="programs"/>: program name to game, helpers already left out) runs in the user's
    /// <paramref name="session"/>: the one asked for (<paramref name="prefer"/>, the game the couch opened) when it runs, else the one
    /// whose process started last. Null: none. Several games can have a program of the same name, and <paramref name="programs"/>
    /// knows one game per name (the others never learn it): a process whose program file (<paramref name="path"/>, by process id) is
    /// not that game's (<see cref="IsOf"/>) and is in the folder of another of the <paramref name="games"/> is that other game's.
    /// </summary>
    public static RunningGame? Find(IReadOnlyList<ProcessEntry> snapshot, int session, IReadOnlyDictionary<string, LibraryGame> programs, string? prefer,
        IReadOnlyList<LibraryGame>? games = null, Func<int, string?>? path = null)
    {
        Dictionary<string, (LibraryGame Game, List<int> Pids, long First, long Last)>? found = null;
        foreach (var p in snapshot)
        {
            if (p.SessionId != session || p.Pid <= 4 || !programs.TryGetValue(GameList.Key(p.Name), out var game)) continue;
            if (games is not null && path?.Invoke(p.Pid) is { } file && !IsOf(games, game, file) && GameLibrary.Owner(games, file) is { } owner) game = owner;
            found ??= new(StringComparer.Ordinal);
            if (found.TryGetValue(game.Id, out var g)) { g.Pids.Add(p.Pid); found[game.Id] = (g.Game, g.Pids, Math.Min(g.First, p.CreateTime), Math.Max(g.Last, p.CreateTime)); }
            else found[game.Id] = (game, [p.Pid], p.CreateTime, p.CreateTime);
        }
        if (found is null) return null;
        var pick = prefer is not null && found.TryGetValue(prefer, out var wanted) ? wanted : found.Values.MaxBy(g => g.Last);
        return new(pick.Game, pick.Pids, Math.Max(0, (pick.First - UnixEpochFileTime) / TimeSpan.TicksPerSecond));
    }

    /// <summary>
    /// Whether the program file at <paramref name="path"/> is <paramref name="game"/>'s, for closing it: it runs from that game's own
    /// folder (the deepest game folder that holds it), or it is that game's program file. A name alone (<see cref="Find"/>) is not enough.
    /// </summary>
    public static bool IsOf(IReadOnlyList<LibraryGame> games, LibraryGame game, string path) =>
        GameLibrary.Owner(games, path)?.Id == game.Id || string.Equals(path, game.Exe, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The game the couch stepped aside for (opened from it, or gone back to): the couch comes back when that game has closed. A launcher
/// may take a while to start the game, and may hand over from one process to another, so "closed" is the game seen running and then
/// gone for <see cref="GoneMs"/>; a game never seen within <see cref="StartMs"/> is forgotten without bringing the couch back. Pure:
/// time comes only from the caller.
/// </summary>
public sealed class GameWatch
{
    public const int StartMs = 120_000, GoneMs = 2_000;

    bool _seen;
    long _at;

    /// <summary>The watched game's library id; null: none.</summary>
    public string? Id { get; private set; }

    /// <summary><paramref name="running"/>: it runs already (the couch goes back to it); false: it was just asked to start.</summary>
    public void Watch(string id, long nowMs, bool running) => (Id, _seen, _at) = (id, running, nowMs);

    public void Forget() => Id = null;

    /// <summary>True once: the watched game ran and is gone. <paramref name="running"/>: one of its processes is there now.</summary>
    public bool Tick(long nowMs, bool running)
    {
        if (Id is null) return false;
        if (running) { (_seen, _at) = (true, nowMs); return false; }
        if (!_seen) { if (nowMs - _at >= StartMs) Id = null; return false; }
        if (nowMs - _at < GoneMs) return false;
        Id = null;
        return true;
    }
}
