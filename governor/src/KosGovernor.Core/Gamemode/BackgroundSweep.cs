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

/// <summary>
/// One gamemode change to every program behind the game, once per start: journaled before it is made, taken back at once from a program that comes to the front
/// (which then keeps it off, as with efficiency mode), and undone only where it is still as KOS left it. Left alone: what <c>eligible</c> refuses (the engine:
/// games and all they opened, programs with a rule, other sessions, above-normal priority), the program in front with its other processes, anti-cheats, voice,
/// capture and peripheral makers' programs, Windows' own (Windows folder) and ones whose path can't be read. Nothing here opens the game.
/// </summary>
/// <param name="journal">The change's list in the journal.</param>
/// <param name="plan">What would change in a program; null = nothing (it chose its own value, or can't be read).</param>
/// <param name="apply">Makes a planned change.</param>
/// <param name="undo">Takes it back where it is still as left.</param>
public sealed class BackgroundSweep<T>(string what, Func<GamemodeSystemState, List<T>> journal, Func<ProcessEntry, T?> plan, Func<T, bool> apply, Func<T, bool> undo) where T : class, IProcessChange
{
    static readonly string Windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
    /// <summary>Programs already looked at (pid, start): each is decided once.</summary>
    readonly HashSet<(int Pid, long Create)> _decided = new();

    /// <summary>Tests hand these in; the product asks Windows.</summary>
    internal Func<int> Front { get; init; } = Native.ForegroundPid;
    internal Func<int, string?> ImagePath { get; init; } = ProcessControl.ImagePath;
    internal Action<GamemodeSystemState> Save { get; init; } = GamemodeSystem.Save;

    public void Tick(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, Func<ProcessEntry, bool> eligible)
    {
        var changes = journal(state);
        var front = Front();
        var frontName = front == 0 ? null : snapshot.FirstOrDefault(p => p.Pid == front)?.Name;
        var alive = new HashSet<(int, long)>(snapshot.Count);
        foreach (var p in snapshot) alive.Add((p.Pid, p.CreateTime));
        _decided.RemoveWhere(d => !alive.Contains(d));
        var dirty = changes.RemoveAll(c => !alive.Contains((c.Pid, c.Create))) > 0;
        var planned = new List<(T Change, string Name)>();
        foreach (var p in snapshot)
        {
            var key = (p.Pid, p.CreateTime);
            if (frontName is not null && p.Name.Equals(frontName, StringComparison.OrdinalIgnoreCase))
            {
                _decided.Add(key);
                if (changes.Find(c => c.Pid == p.Pid && c.Create == p.CreateTime) is not { } mine) continue;
                undo(mine);
                changes.Remove(mine);
                dirty = true;
                continue;
            }
            if (!_decided.Add(key) || p.Pid is 0 or 4 || p.Pid == Environment.ProcessId || GamemodeSystem.IsAntiCheat(p.Name) || GamemodeSystem.NeverThrottled(p.Name) || !eligible(p)) continue;
            // No path (protected processes): can't tell if it's a Windows one, so it stays.
            if (ImagePath(p.Pid) is not { } path || path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase)) continue;
            if (plan(p) is { } change) planned.Add((change, p.Name));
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

    /// <summary>Turned off (or gamemode ends): undoes what is still as left, and a later <see cref="Tick"/> starts over.</summary>
    public void Stop(GamemodeSystemState state)
    {
        _decided.Clear();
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
        { Front = front ?? Native.ForegroundPid, Save = save ?? GamemodeSystem.Save, ImagePath = imagePath ?? ProcessControl.ImagePath };

    static bool Raise(LoweredProcess c) => Swap(c, IoLow, IoNormal, MemoryLow, MemoryNormal);

    static LoweredProcess? Plan(ProcessEntry p)
    {
        using var h = Open(p.Pid, p.CreateTime);
        if (h is null) return null;
        var c = new LoweredProcess { Pid = p.Pid, Create = p.CreateTime, Io = Io(h) == IoNormal, Memory = Memory(h) == MemoryNormal };
        return c.Io || c.Memory ? c : null;
    }

    /// <summary>Each part that is still at its "from" value; whether any changed.</summary>
    static bool Swap(LoweredProcess c, int ioFrom, int ioTo, uint memoryFrom, uint memoryTo)
    {
        using var h = Open(c.Pid, c.Create);
        if (h is null) return false;
        var io = c.Io && Io(h) == ioFrom && Native.NtSetInformationProcess(h, Native.ProcessIoPriority, ref ioTo, 4) >= 0;
        var memory = c.Memory && Memory(h) == memoryFrom && Native.SetProcessInformation(h, Native.ProcessMemoryPriority, ref memoryTo, 4);
        return io || memory;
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
