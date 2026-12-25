namespace KosGovernor.Core;

/// <summary>A change gamemode made to another program, as the journal keeps it.</summary>
public interface IProcessChange { int Pid { get; } long Create { get; } }

/// <summary>A background program's disk (I/O) and memory (page) priority lowered from Normal to Low; each only when it was Normal.</summary>
public sealed class LoweredProcess : IProcessChange
{
    public int Pid { get; set; }
    public long Create { get; set; }
    public bool Io { get; set; }
    public bool Memory { get; set; }
}

/// <summary>What gamemode may do to a program behind the game.</summary>
public enum Behind
{
    /// <summary>Never touched, not even opened: a game or what it opened, an anti-cheat, a program with a rule, another session's.</summary>
    Never,
    /// <summary>Not changed, but what it inherited from a changed program is taken back: a launcher, KOS's own, voice and capture, above-normal priority.</summary>
    LeftAlone,
    Changed,
}

/// <summary>
/// One gamemode change to every program behind the game, once per start: journaled before it is made, taken back at once from a program that comes to the front
/// (which then keeps it off, as with efficiency mode), and undone only where it is still as KOS left it. Left alone besides what <c>kind</c> says (the engine): the
/// program in front with its other processes, anti-cheats, voice, capture and peripheral makers' programs, Windows' own (Windows folder) and ones whose path
/// can't be read. Nothing here opens the game.
/// A new process gets some of these values from the one that opened it, so a program that is left alone gives back what it inherited from a changed one, and one
/// that opens games must not be changed at all (<see cref="Opens"/>).
/// </summary>
/// <param name="journal">The change's list in the journal.</param>
/// <param name="plan">What would change in a program (true: its opener was changed, so the changed value there is inherited, not chosen); null = nothing.</param>
/// <param name="apply">Makes a planned change; true when it holds then.</param>
/// <param name="undo">Takes it back where it is still as left.</param>
public sealed class BackgroundSweep<T>(string what, Func<GamemodeSystemState, List<T>> journal, Func<ProcessEntry, bool, T?> plan, Func<T, bool> apply, Func<T, bool> undo) where T : class, IProcessChange
{
    static readonly string Windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
    static readonly string Kos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KOS") + Path.DirectorySeparatorChar;
    /// <summary>Programs already looked at (pid, start): each is decided once.</summary>
    readonly HashSet<(int Pid, long Create)> _decided = new();
    /// <summary>Every program changed since this began, also the ones closed or put back since: what they opened may have inherited it (pid → start).</summary>
    readonly Dictionary<int, long> _changed = new();

    /// <summary>Tests hand these in; the product asks Windows.</summary>
    internal Func<int> Front { get; init; } = ForegroundWatch.FrontPid;
    internal Func<int, string?> ImagePath { get; init; } = ProcessControl.ImagePath;
    internal Action<GamemodeSystemState> Save { get; init; } = GamemodeSystem.Save;

    /// <summary>
    /// Programs that open games: the launchers, with their helpers, and KOS's own (KOS Start, couch mode and the toolbox open games too). By name prefix, or by
    /// KOS's folder. A program inside a game's folder is the engine's to say (it has the library).
    /// </summary>
    internal static bool Opens(string name, string path) => path.StartsWith(Kos, StringComparison.OrdinalIgnoreCase) || Launchers.Any(l => name.StartsWith(l, StringComparison.OrdinalIgnoreCase));
    static readonly string[] Launchers =
    [
        "steam", "gameoverlayui", "epicgameslauncher", "epicwebhelper", "epiconlineservices", "riotclient", "riot client", "eadesktop", "ealauncher", "ealocalhostsvc", "eabackgroundservice", "origin", "upc",
        "ubisoft", "uplay", "galaxyclient", "goggalaxy", "battle.net", "agent.exe", "blizzard", "xboxpcapp", "xboxapp", "gamingservices", "rockstar", "socialclub", "launcher", "playnite", "heroic", "itch", "amazon games",
        "minecraft", "bethesda", "wargaming", "lutris", "robloxplayerlauncher",
    ];

    public void Tick(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, Func<ProcessEntry, Behind> kind)
    {
        var changes = journal(state);
        var front = Front();
        var frontName = front == 0 ? null : snapshot.FirstOrDefault(p => p.Pid == front)?.Name;
        var alive = new Dictionary<int, ProcessEntry>(snapshot.Count);
        foreach (var p in snapshot) alive[p.Pid] = p;
        bool Open(int pid, long create) => alive.TryGetValue(pid, out var p) && p.CreateTime == create;
        _decided.RemoveWhere(d => !Open(d.Pid, d.Create));
        var dirty = changes.RemoveAll(c => !Open(c.Pid, c.Create)) > 0;
        // One that turned out to open a game, or to be one, since it was changed: put back, and it stays out.
        foreach (var c in changes.Where(c => kind(alive[c.Pid]) != Behind.Changed).ToList())
        {
            undo(c);
            changes.Remove(c);
            dirty = true;
        }
        var planned = new List<(T Change, string Name)>();
        // By start time: what a changed program opened is looked at after it, knowing where its values come from.
        foreach (var p in snapshot.OrderBy(p => p.CreateTime))
        {
            var key = (p.Pid, p.CreateTime);
            var inFront = frontName is not null && p.Name.Equals(frontName, StringComparison.OrdinalIgnoreCase);
            if (inFront && changes.Find(c => c.Pid == p.Pid && c.Create == p.CreateTime) is { } mine)
            {
                undo(mine);
                changes.Remove(mine);
                dirty = true;
            }
            if (!_decided.Add(key) || p.Pid is 0 or 4 || p.Pid == Environment.ProcessId) continue;
            // Its opener was changed: that very one while it is open (a pid can be used again), else the last that had the pid.
            var inherited = _changed.TryGetValue(p.ParentPid, out var opened) && opened <= p.CreateTime && (!alive.TryGetValue(p.ParentPid, out var parent) || parent.CreateTime == opened);
            var may = GamemodeSystem.IsAntiCheat(p.Name) ? Behind.Never : kind(p);
            if (may == Behind.Never)
            {
                if (inherited) _changed[p.Pid] = p.CreateTime; // not touched, but what it opens has it too
                continue;
            }
            if (may == Behind.Changed && !inFront && !GamemodeSystem.NeverThrottled(p.Name)
                // No path (protected processes): can't tell if it's a Windows one, so it stays.
                && ImagePath(p.Pid) is { } path && !path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase) && !Opens(p.Name, path))
            {
                if (plan(p, inherited) is not { } change) continue;
                planned.Add((change, p.Name));
                _changed[p.Pid] = p.CreateTime;
            }
            else if (inherited)
            {
                if (plan(p, true) is { } got) undo(got); // nothing it chose itself: the value it was born with
                _changed[p.Pid] = p.CreateTime;          // and what it opened before this may have it too
            }
        }
        if (planned.Count > 0)
        {
            changes.AddRange(planned.Select(c => c.Change));
            Save(state); // before the change: a crash in between undoes nothing that isn't there
            dirty = false;
            var done = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (change, name) in planned) if (apply(change)) done.Add(name); else { undo(change); changes.Remove(change); dirty = true; }
            if (done.Count > 0) Log.Info($"Gamemode: {what}: {string.Join(", ", done)}.");
        }
        if (dirty) Save(state);
    }

    /// <summary>A rule covers these programs from now on (also one that covers what its program opened): undone before the rule applies, so what the rule sets is never taken for this change.</summary>
    public void Leave(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, Func<string, bool> ruled)
    {
        var changes = journal(state);
        var names = snapshot.Where(p => ruled(p.Name)).Select(p => (p.Pid, p.CreateTime)).ToHashSet();
        var mine = changes.Where(c => names.Contains((c.Pid, c.Create))).ToList();
        if (mine.Count == 0) return;
        foreach (var c in mine) { undo(c); changes.Remove(c); }
        Save(state);
    }

    /// <summary>Turned off (or gamemode ends): undoes what is still as left, and a later <see cref="Tick"/> starts over.</summary>
    public void Stop(GamemodeSystemState state)
    {
        _decided.Clear();
        _changed.Clear();
        if (Undo(state) > 0) Save(state);
    }

    /// <summary>Undoes the journal's changes (also a crashed engine's, at the next start). How many there were.</summary>
    internal int Undo(GamemodeSystemState state)
    {
        var changes = journal(state);
        var count = changes.Count;
        if (count == 0) return 0;
        var undone = changes.Count(undo);
        changes.Clear();
        Log.Info($"Gamemode: {what}: undone on {undone} program(s) ({count - undone} closed or changed since).");
        return count;
    }
}

/// <summary>The changes gamemode makes with <see cref="BackgroundSweep{T}"/>.</summary>
public static class BackgroundChanges
{
    const int IoNormal = 2, IoLow = 1;
    const uint MemoryNormal = 5, MemoryLow = 2;

    /// <summary>Disk and memory priority from Normal to Low, each only when the program has it at Normal (one it chose itself stays).</summary>
    internal static BackgroundSweep<LoweredProcess> DiskAndMemory(Func<int>? front = null, Action<GamemodeSystemState>? save = null, Func<int, string?>? imagePath = null) =>
        new("disk and memory priority low", s => s.LoweredDiskMemory, Plan, c => Swap(c, IoNormal, IoLow, MemoryNormal, MemoryLow), Raise)
        { Front = front ?? ForegroundWatch.FrontPid, Save = save ?? GamemodeSystem.Save, ImagePath = imagePath ?? ProcessControl.ImagePath };

    /// <summary>
    /// Where the programs behind the game go: every processor but the game's, which are the ones chosen in Game cores (<paramref name="chosen"/>), else the ones the
    /// thread director would give it (<see cref="ThreadDirector.GameCores"/>), with both threads of each core: beside the game on the same core is no place for others.
    /// 0 = none left over: nothing to do on this CPU.
    /// </summary>
    public static ulong LeftOver(CpuTopology topo, ulong? chosen)
    {
        var game = chosen is { } c and not 0 ? c : ThreadDirector.GameCores(topo, 0);
        foreach (var core in topo.Cores)
        {
            var whole = core.Aggregate(0UL, (m, l) => m | 1UL << l.Index);
            if ((whole & game) != 0) game |= whole;
        }
        return topo.AllMask & ~game;
    }

    /// <summary>CPU sets on the processors <paramref name="target"/> says, for a program that has no CPU sets or affinity of its own.</summary>
    internal static BackgroundSweep<PlacedProcess> OffGameCores(CpuTopology topo, Func<ulong> target, Func<int>? front = null, Action<GamemodeSystemState>? save = null, Func<int, string?>? imagePath = null) =>
        new("kept off the game's cores", s => s.KeptOff, (p, _) => // CPU sets aren't inherited: nothing to tell apart
        {
            using var h = ProcessControl.Open(p.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
            return h is not null && Affinity.Same(h, p.CreateTime) && ProcessControl.ReadCpuSets(h, topo) is 0 && Native.GetProcessAffinityMask(h, out var mask, out var system) && mask == system
                ? new PlacedProcess { Pid = p.Pid, Create = p.CreateTime, Mask = target() } : null;
        }, c =>
        {
            using var h = ProcessControl.Open(c.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
            if (h is null || !Affinity.Same(h, c.Create) || ProcessControl.ReadCpuSets(h, topo) is not 0) return false;
            var ids = topo.CpuSetIds(c.Mask);
            return Native.SetProcessDefaultCpuSets(h, ids, (uint)ids.Length);
        }, c => ThreadDirector.Unplace(c, topo))
        { Front = front ?? ForegroundWatch.FrontPid, Save = save ?? GamemodeSystem.Save, ImagePath = imagePath ?? ProcessControl.ImagePath };

    static bool Raise(LoweredProcess c) => Swap(c, IoLow, IoNormal, MemoryLow, MemoryNormal);

    static LoweredProcess? Plan(ProcessEntry p, bool inherited)
    {
        using var h = Open(p.Pid, p.CreateTime);
        if (h is null) return null;
        var c = new LoweredProcess { Pid = p.Pid, Create = p.CreateTime, Io = Io(h) is IoNormal || inherited && Io(h) is IoLow, Memory = Memory(h) is MemoryNormal || inherited && Memory(h) is MemoryLow };
        return c.Io || c.Memory ? c : null;
    }

    /// <summary>Each part that is still at its "from" value; whether any is at its "to" value then (one it was born with counts).</summary>
    static bool Swap(LoweredProcess c, int ioFrom, int ioTo, uint memoryFrom, uint memoryTo)
    {
        using var h = Open(c.Pid, c.Create);
        if (h is null) return false;
        var (ioSet, memorySet) = (ioTo, memoryTo);
        if (c.Io && Io(h) == ioFrom) Native.NtSetInformationProcess(h, Native.ProcessIoPriority, ref ioSet, 4);
        if (c.Memory && Memory(h) == memoryFrom) Native.SetProcessInformation(h, Native.ProcessMemoryPriority, ref memorySet, 4);
        return c.Io && Io(h) == ioTo || c.Memory && Memory(h) == memoryTo;
    }

    static Microsoft.Win32.SafeHandles.SafeProcessHandle? Open(int pid, long created)
    {
        var h = ProcessControl.Open(pid, Native.ProcessQueryLimited | Native.ProcessQueryInformation | Native.ProcessSetInformation);
        if (h is null || Affinity.Same(h, created)) return h;
        h.Dispose(); // the pid is another program's now
        return null;
    }

    static int? Io(Microsoft.Win32.SafeHandles.SafeProcessHandle h) { var v = 0; return Native.NtQueryInformationProcess(h, Native.ProcessIoPriority, ref v, 4, out _) >= 0 ? v : null; }
    static uint? Memory(Microsoft.Win32.SafeHandles.SafeProcessHandle h) { uint v = 0; return Native.GetProcessInformation(h, Native.ProcessMemoryPriority, ref v, 4) ? v : null; }
}
