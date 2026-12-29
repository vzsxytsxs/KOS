using KosToolbox.Core.Text;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// Journal of a thread the director changed. Isolated: <see cref="Mask"/> is the core it was given and <see cref="Ideal"/> its ideal
/// processor before (-1 = unknown). Lowered: it was time-critical and is now Highest.
/// </summary>
public sealed class DirectedThread
{
    public int Pid { get; set; }
    public int Tid { get; set; }
    public long Create { get; set; }
    public ulong Mask { get; set; }
    public int Ideal { get; set; } = -1;
}

/// <summary>Why the thread director can't keep a core for the compositor on this PC.</summary>
public enum CompositorRefusal { None, TooFewCores, TooManyProcessors }

/// <summary>Journal of a process given default CPU sets (<see cref="Mask"/>); <see cref="Previous"/> comes back on restore (0 = none).</summary>
public sealed class PlacedProcess : IProcessChange
{
    public int Pid { get; set; }
    public long Create { get; set; }
    public ulong Mask { get; set; }
    public ulong Previous { get; set; }
}

/// <summary>
/// Thread director, while gamemode is on and a listed game runs (the busiest of this session without a CPU rule of its own). The game runs
/// on the game cores (CPU sets it already has, else the V-Cache CCD, the P-cores, the CCD with Windows' best-rated core or all). Every
/// second its threads' CPU use is measured (smoothed) and the busiest (<see cref="GamemodeSystemSettings.HeavyThreads"/>) get a core of
/// their own that the rest of the game stays off, picked away from the processors where the last interrupt trace saw the input stack or the
/// most DPC/ISR work. Left alone: worker and pool threads (by description), spin-waiting threads, threads the game pinned itself and threads
/// with a rule. A game that keeps its cores busy widens to the others and narrows back once it calms down. Optionally other programs move off the game cores, and other
/// programs' Realtime priority and time-critical threads are lowered. Every change is journaled in the gamemode state and undone when the
/// game closes, gamemode turns off or, after a crash, at the next start; only what is still as the director left it.
/// </summary>
public sealed class ThreadDirector(CpuTopology topo)
{
    const long WindowMs = 1_000;
    /// <summary>Share of one core a thread must use to get a core of its own, and to keep it (released after <see cref="ReleaseSamples"/> low samples in a row).</summary>
    internal const double HeavyShare = 0.4, KeepShare = 0.2;
    internal const int ReleaseSamples = 5;
    /// <summary>How long a core no thread has any more stays off the rest of the game, so it isn't given and taken back all the time.</summary>
    internal const long EmptyCoreMs = 15_000;
    /// <summary>With every core taken, a thread at least this many times as busy as the weakest one with a core takes it, once it has been so for
    /// <see cref="SwapAfterMs"/>; at most one change every <see cref="SwapEveryMs"/>.</summary>
    internal const double SwapFactor = 2;
    /// <summary>With the frame thread option, the thread that delivers the frames goes first among busy ones when it is within this share of the busiest.</summary>
    internal const double FrameTie = 0.1;
    internal const long SwapAfterMs = 5_000, SwapEveryMs = 10_000;
    /// <summary>A thread busier than this with fewer context switches per second spins on a wait: a core of its own would be wasted on it.</summary>
    internal const double SpinShare = 0.5, SpinSwitches = 200;
    /// <summary>Load of the cores the game's threads share (<see cref="SharedLoad"/>) that widens it to the other cores after <see cref="WidenSeconds"/>, and narrows it back after <see cref="NarrowSeconds"/>.</summary>
    internal const double WidenAt = 0.85, NarrowAt = 0.6, WidenSeconds = 10, NarrowSeconds = 30;
    const uint Realtime = 0x100, High = 0x80;
    const int TimeCritical = 15, Highest = 2;
    static readonly string[] PoolWords = { "worker", "pool", "taskgraph", "job" };
    /// <summary>Kernel, session and security processes, the compositor and the audio engine: never moved.</summary>
    static readonly HashSet<string> NeverMoved = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Memory Compression", "Secure System", "smss.exe", "csrss.exe", "wininit.exe", "services.exe", "lsass.exe", "LsaIso.exe",
        "winlogon.exe", "dwm.exe", "fontdrvhost.exe", "audiodg.exe",
    };

    (int Pid, long Create)? _game;
    string _gameName = "";
    ulong _gameCores;
    /// <summary>The core kept for the compositor (<see cref="GamemodeSystemSettings.CompositorCore"/>); 0 = none.</summary>
    ulong _compositor;
    (int Pid, long Create)? _dwm;
    /// <summary>Whether an image is Windows' own compositor (the tests let a stand-in process pass, so the host's dwm.exe is never placed).</summary>
    internal Func<string?, bool> CompositorImage { get; init; } = IsWindowsCompositor;
    /// <summary>The cores the busiest threads may get. The game keeps them until one is really given: only <see cref="_held"/> are taken from it.</summary>
    List<ulong> _cores = new();
    /// <summary>The cores taken from the rest of the game, and when a thread last had each (ms): an empty one goes back after <see cref="EmptyCoreMs"/>.</summary>
    readonly Dictionary<ulong, long> _held = new();
    /// <summary>The CPU sets the game has now (0 = none), and where other programs were last moved (0 = nowhere).</summary>
    ulong _placed, _others;
    long _windowStart;
    bool _refusedLogged, _dirty, _widened;
    double _hot, _cool;
    Dictionary<(int, long), long> _last = new();
    Dictionary<(int, long), double> _smooth = new();
    Dictionary<(int, long), uint> _switches = new();
    readonly Dictionary<(int, long), int> _low = new();
    /// <summary>Since when (ms) each waiting thread has been far busier than the weakest one with a core, and when a core last changed hands.</summary>
    readonly Dictionary<(int Tid, long Create), long> _over = new();
    long? _swapped;
    readonly HashSet<(int, long)> _moved = new(), _classChecked = new(), _threadsChecked = new(), _refused = new();
    readonly Dictionary<(int, long), bool> _leftAlone = new();
    // ---- what the Director page shows (DirectorSnapshot): reasons, avoided cores, the last decisions, programs changed ----
    const int HistoryLength = 20, ThreadsShown = 12;
    /// <summary>A thread shown on the page is opened for its name from this share of a core on.</summary>
    const double NamedShare = 0.01;
    readonly List<DirectorEvent> _history = new();
    readonly Dictionary<(int, long), string> _reasons = new();
    readonly SortedSet<string> _movedNames = new(StringComparer.OrdinalIgnoreCase), _loweredNames = new(StringComparer.OrdinalIgnoreCase);
    List<DirectorThread> _threadView = new();
    Dictionary<int, string> _avoided = new();
    DateTime _since;
    double _load;
    int _loweredThreads;
    /// <summary>The threads' names already read (null = none), and the busy ones left alone: why, and when that was read (ms). Both so that a thread isn't opened every second.</summary>
    readonly Dictionary<(int, long), string?> _names = new();
    readonly Dictionary<(int, long), long> _reasonAt = new();
    /// <summary>How long a thread left alone, and the game's CPU sets, stay unread before they are looked at again.</summary>
    internal const long RecheckMs = 30_000, PlacementCheckMs = 10_000;
    long _placementAt;
    /// <summary>Opens a thread of the game to read or change it (a test counts and refuses them).</summary>
    internal Func<int, uint, SafeAccessTokenHandle?> OpenThread { get; init; } = ThreadControl.Open;
    /// <summary>Which thread delivers the game's frames, with <see cref="GamemodeSystemSettings.FrameThread"/> on: nothing is traced without it.</summary>
    internal Func<int, IFrameThread> Frames { get; init; } = FrameTrace.Start;
    IFrameThread? _frames;
    bool _framesFailed;
    /// <summary>Writes the journal (a test keeps its own, not the one file every test would share).</summary>
    internal Action<GamemodeSystemState> SaveJournal { get; init; } = GamemodeSystem.Save;
    /// <summary>Clock of the history and the snapshot (a test sets it).</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>The game being directed (pid, start); the engine keeps it while it runs, so two listed processes don't trade places.</summary>
    public (int Pid, long Create)? Game => _game;

    public void Tick(GamemodeSystemState state, GamemodeSystemSettings s, IReadOnlyList<ProcessEntry> snapshot, ProcessEntry? game,
        Func<ProcessEntry, bool> leaveAlone, Func<int, long, bool> threadHasRule, InterruptLoad? interrupts, long nowMs)
    {
        // A step that throws after earlier changes, or a save that failed, still gets the journal written (now or next tick).
        try { _dirty |= TickCore(state, s, snapshot, game, leaveAlone, threadHasRule, interrupts, nowMs); }
        catch { _dirty = true; throw; }
        finally
        {
            if (_dirty)
            {
                SaveJournal(state);
                _dirty = false;
            }
        }
    }

    bool TickCore(GamemodeSystemState state, GamemodeSystemSettings s, IReadOnlyList<ProcessEntry> snapshot, ProcessEntry? game,
        Func<ProcessEntry, bool> leaveAlone, Func<int, long, bool> threadHasRule, InterruptLoad? interrupts, long nowMs)
    {
        var changed = Prune(state, snapshot);
        (int, long)? now = game is null ? null : (game.Pid, game.CreateTime);
        if (_game != now)
        {
            if (_game is not null)
            {
                Log.Info($"Thread director: {_gameName} closed or is no longer the game; undoing its changes.");
                changed |= Undo(state);
            }
            if (game is not null) changed |= Start(state, game, s.HeavyThreads, s.AvoidInterrupts ? interrupts : null, s.CompositorCore, nowMs);
        }
        if (game is not null && _game is not null)
        {
            FollowFrames(s.FrameThread && _cores.Count > 0, game); // with no core to give, nothing asks who delivers them
            if (_compositor != 0) changed |= KeepCompositor(state, snapshot, game.SessionId);
            if (nowMs - _windowStart >= WindowMs) changed |= Rebalance(state, game, threadHasRule, nowMs);
            if (Moves(s)) changed |= Move(state, snapshot, leaveAlone);
            if (s.NormalizePriorities) changed |= Lower(state, snapshot, leaveAlone);
        }
        return changed;
    }

    /// <summary>The trace of who delivers the frames: opened once per game while the option is on, closed as soon as it is off.</summary>
    void FollowFrames(bool wanted, ProcessEntry game)
    {
        if (!wanted) { StopFrames(); return; }
        if (_frames is not null || _framesFailed) return;
        try { _frames = Frames(game.Pid); }
        catch (Exception ex)
        {
            _framesFailed = true;
            Log.Warn($"Thread director: the thread that delivers {game.Name}'s frames can't be followed ({ex.Message}); decided by CPU use alone.");
        }
    }

    void StopFrames()
    {
        _frames?.Dispose();
        _frames = null;
        _framesFailed = false;
    }

    /// <summary>Other programs leave the game's cores: the director's own option, or the one that also works without it.</summary>
    internal static bool Moves(GamemodeSystemSettings s) => s.MoveBackground || s.MoveBackgroundAlone;

    /// <summary>Turned off while gamemode is on: undoes what it did.</summary>
    public void Stop(GamemodeSystemState state)
    {
        if (_game is null && !Journaled(state)) return;
        if (Undo(state)) SaveJournal(state);
    }

    /// <summary>Gamemode off: the journal is undone by <see cref="Restore"/>; this forgets the rest.</summary>
    public void Reset()
    {
        StopFrames();
        _game = null;
        _compositor = 0;
        _dwm = null;
        _cores = new();
        _held.Clear();
        _placed = _others = 0;
        _last = new();
        _smooth = new();
        _switches = new();
        _low.Clear();
        _over.Clear();
        _swapped = null;
        _widened = false;
        _hot = _cool = 0;
        _moved.Clear(); _classChecked.Clear(); _threadsChecked.Clear(); _refused.Clear(); _leftAlone.Clear();
        _refusedLogged = false;
        _reasons.Clear(); _reasonAt.Clear(); _names.Clear(); _movedNames.Clear(); _loweredNames.Clear(); _threadView = new(); _avoided = new();
        _load = 0; _loweredThreads = 0;
    }

    /// <summary>One line of the Director page's "last decisions" (newest first, the last <see cref="HistoryLength"/>).</summary>
    internal void Note(string text)
    {
        _history.Insert(0, new DirectorEvent { Time = Now(), Text = text });
        if (_history.Count > HistoryLength) _history.RemoveRange(HistoryLength, _history.Count - HistoryLength);
    }

    /// <summary>What the director is doing now (the engine publishes it through <see cref="DirectorChannel"/>).</summary>
    public DirectorSnapshot Snapshot(GamemodeSystemState? state)
    {
        var s = new DirectorSnapshot { At = Now(), History = _history.ToList() };
        if (_game is not { } g) return s;
        var reserved = Reserved;
        var mask = GameMask(topo.AllMask, _widened ? topo.AllMask : _gameCores, reserved, _compositor);
        var own = state?.Isolated.Where(t => t.Pid == g.Pid).ToList() ?? new();
        s.Active = true;
        s.Game = _gameName; s.Pid = g.Pid; s.Since = _since;
        s.GameCores = CpuSpec.FormatList(_gameCores);
        s.Widened = _widened; s.Load = _load; s.HotSeconds = _hot; s.CoolSeconds = _cool;
        s.Threads = _threadView.ToList();
        s.Moved = _movedNames.ToList(); s.Lowered = _loweredNames.ToList(); s.LoweredThreads = _loweredThreads;
        foreach (var cpu in Enumerable.Range(0, 64).Where(i => (topo.AllMask >> i & 1) == 1))
        {
            var bit = 1UL << cpu;
            var core = new DirectorCore { Cpu = cpu };
            if (own.Find(t => (t.Mask & bit) != 0) is { } t)
            {
                core.Role = "Own"; core.Tid = t.Tid;
                var view = _threadView.Find(v => v.Tid == t.Tid);
                core.Thread = view?.Name; core.Busy = view?.Busy ?? 0;
            }
            else if ((_compositor & bit) != 0) core.Role = "Compositor";
            else if ((reserved & bit) != 0) core.Role = "Free";
            else if ((mask & bit) != 0) core.Role = "Game";
            else core.Role = "Other";
            if (_avoided.TryGetValue(cpu, out var why) && core.Role == "Game") { core.Role = "Avoided"; core.Reason = why; }
            s.Cores.Add(core);
        }
        return s;
    }

    /// <summary>The decision shown for a thread of the game: its own core, or why it was left alone or waits.</summary>
    internal static string Decision(bool own, ulong core, double busy, bool refused, bool spinner, string? ineligible) =>
        own ? Txt.EngDirOwnCore(CpuSpec.FormatList(core))
        : refused ? Txt.EngDirRefused
        : ineligible is not null ? Txt.EngDirLeftAlone(ineligible)
        : spinner ? Txt.EngDirSpins
        : busy < HeavyShare ? Txt.EngDirWaitsUnder($"{HeavyShare:P0}")
        : Txt.EngDirWaitsFree;

    bool Undo(GamemodeSystemState state)
    {
        var any = Journaled(state);
        Restore(state);
        Reset();
        return any;
    }

    static bool Journaled(GamemodeSystemState s) => s.Isolated.Count + s.Placed.Count + s.LoweredRealtime.Count + s.LoweredThreads.Count > 0;

    bool Start(GamemodeSystemState state, ProcessEntry game, int heavy, InterruptLoad? interrupts, bool compositor, long nowMs)
    {
        Reset();
        _game = (game.Pid, game.CreateTime);
        _gameName = game.Name;
        _windowStart = _placementAt = nowMs;
        using var h = ProcessControl.Open(game.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
        if (h is null || !Affinity.Same(h, game.CreateTime) || ProcessControl.ReadCpuSets(h, topo) is not { } current)
        {
            Log.Warn($"Thread director: {game.Name}'s CPU sets can't be read or changed; left as it is.");
            _cores = new();
            _gameCores = topo.AllMask;
            return false;
        }
        _gameCores = GameCores(topo, current == topo.AllMask ? 0 : current);
        List<ulong> Plan(ulong cores) => Reserve(topo, cores, HeavyCount(heavy, topo, cores), interrupts?.CpuMs, interrupts?.InputCpus);
        _cores = Plan(_gameCores);
        if (compositor)
        {
            var problem = CompositorCoreProblem(topo, (int)Native.GetActiveProcessorCount(0xFFFF));
            _compositor = problem == CompositorRefusal.None ? CompositorCore(topo, _gameCores, _cores) : 0;
            if (_compositor != 0) _cores = Plan(_gameCores & ~_compositor);
            Log.Info(_compositor != 0 ? $"Thread director: CPUs {CpuSpec.FormatList(_compositor)} kept for the desktop compositor."
                     : $"Thread director: no core kept for the desktop compositor ({(problem == CompositorRefusal.None ? "the game would keep too few cores" : problem)}).");
        }
        _since = Now();
        _avoided = Avoided(topo, _gameCores, _cores.Aggregate(0UL, (m, c) => m | c), interrupts?.CpuMs, interrupts?.InputCpus);
        _placed = current == topo.AllMask ? 0 : current;
        var changed = PlaceGame(state, game);
        Log.Info($"Thread director: {game.Name} on CPUs {CpuSpec.FormatList(_gameCores)}"
                 + (_cores.Count == 0 ? " (too few cores to give its busiest threads their own)." : $"; its {_cores.Count} busiest thread(s) can get CPUs {CpuSpec.FormatList(_cores.Aggregate(0UL, (m, c) => m | c))}.")
                 + (interrupts is null ? "" : $" Most interrupt work: {interrupts.Busiest()}."));
        Note(Txt.EngDirStarted(game.Name, CpuSpec.FormatList(_gameCores)));
        Measure(game, 0); // the starting point of the first window
        return changed;
    }

    /// <summary>The game's cores: CPU sets it already has (its own, or Cores for games), else the V-Cache CCD, the P-cores, the CCD with
    /// Windows' best-rated core (several equal CCDs) or all.</summary>
    internal static ulong GameCores(CpuTopology topo, ulong current) =>
        current != 0 ? current : topo.VCacheMask ?? (topo.IsHybrid ? topo.PCoreMask : topo.BestRankedCcdMask ?? topo.AllMask);

    /// <summary>With up to this many whole cores for the game, <see cref="GamemodeSystemSettings.HeavyThreads"/> on Automatic gives one thread a core; with more, two.</summary>
    internal const int OneThreadCores = 6;

    /// <summary>How many threads may get a core: the number chosen (1–4), or on Automatic (0) by the whole physical cores the game has.</summary>
    internal static int HeavyCount(int setting, CpuTopology topo, ulong game) =>
        setting is >= 1 and <= 4 ? setting : topo.Cores.Count(c => c.All(l => (game >> l.Index & 1) == 1)) <= OneThreadCores ? 1 : 2;

    /// <summary>
    /// Cores for the busiest threads, one mask per physical core with all its processors among <paramref name="game"/>: at most
    /// <paramref name="heavy"/>, leaving at least two to the rest of the game. Cores where the input stack ran come last, whatever their
    /// load; then cores with no real interrupt work (under 1 ms in the trace, about 0.5 ms/s) first, then Windows' best-rated cores
    /// (scheduling class), then the least interrupt work, then any but the core of CPU 0, which takes most interrupts by default.
    /// </summary>
    const double QuietInterruptMs = 1;

    internal static List<ulong> Reserve(CpuTopology topo, ulong game, int heavy, IReadOnlyDictionary<int, double>? interrupts,
        IReadOnlySet<int>? inputCpus = null)
    {
        var cores = topo.Cores.Where(c => c.All(l => (game >> l.Index & 1) == 1)).ToList();
        var count = Math.Min(heavy, cores.Count - 2);
        if (count <= 0) return new();
        double Work(IReadOnlyList<LogicalCpu> c) => interrupts is null ? 0 : c.Sum(l => interrupts.GetValueOrDefault(l.Index));
        return cores.OrderBy(c => inputCpus is not null && c.Any(l => inputCpus.Contains(l.Index)) ? 1 : 0)
            .ThenBy(c => Work(c) >= QuietInterruptMs ? 1 : 0).ThenByDescending(c => c.Max(l => l.SchedulingClass)).ThenBy(Work)
            .ThenBy(c => c.Any(l => l.Index == 0) ? 1 : 0).ThenBy(c => c[0].Index)
            .Take(count).Select(c => c.Aggregate(0UL, (m, l) => m | 1UL << l.Index)).ToList();
    }

    /// <summary>The game's processors a busy thread was kept off (not given as its own core), and why: the input stack ran there in the
    /// last trace, or it had real interrupt work.</summary>
    internal static Dictionary<int, string> Avoided(CpuTopology topo, ulong game, ulong reserved, IReadOnlyDictionary<int, double>? interrupts, IReadOnlySet<int>? inputCpus)
    {
        var result = new Dictionary<int, string>();
        foreach (var c in topo.Cores.Where(c => c.All(l => (game >> l.Index & 1) == 1 && (reserved >> l.Index & 1) == 0)))
        {
            var input = inputCpus is not null && c.Any(l => inputCpus.Contains(l.Index));
            var work = interrupts is null ? 0 : c.Sum(l => interrupts.GetValueOrDefault(l.Index));
            if (!input && work < QuietInterruptMs) continue;
            var why = input ? Txt.EngDirInputStack : Txt.EngDirInterruptWork($"{work:0.#}");
            foreach (var l in c) result[l.Index] = why;
        }
        return result;
    }

    /// <summary>Where other programs go: off the game cores when there are others (E-cores, the other CCD), else off the busiest threads' cores.</summary>
    internal static ulong OthersMask(ulong all, ulong gameCores, ulong reserved, ulong compositor = 0)
    {
        var rest = all & ~gameCores & ~compositor;
        return rest != 0 ? rest : all & ~reserved & ~compositor;
    }

    /// <summary>The cores the rest of the game stays off now.</summary>
    ulong Reserved => _held.Keys.Aggregate(0UL, (m, c) => m | c);

    /// <summary>Which cores stay off the rest of the game: those a thread has (<paramref name="used"/>), and one left empty until it has been so for <see cref="EmptyCoreMs"/>.</summary>
    internal static void Hold(Dictionary<ulong, long> held, IEnumerable<ulong> used, long nowMs)
    {
        foreach (var core in used) held[core] = nowMs;
        foreach (var core in held.Where(h => nowMs - h.Value >= EmptyCoreMs).Select(h => h.Key).ToList()) held.Remove(core);
    }

    /// <summary>Gives the game the CPU sets that go with the cores held and whether it is wide; false when nothing changed (tried again at the next sample).</summary>
    bool PlaceGame(GamemodeSystemState state, ProcessEntry game)
    {
        var mask = PlacedMask(_widened);
        if (mask == _placed) return false;
        using var h = ProcessControl.Open(game.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
        if (h is null || !Affinity.Same(h, game.CreateTime) || ProcessControl.ReadCpuSets(h, topo) is not { } current) return false;
        var previous = state.Placed.Find(p => p.Pid == game.Pid && p.Create == game.CreateTime)?.Previous ?? current;
        if (!Place(state, h, game.Pid, game.CreateTime, mask, previous)) return false;
        // Back to what the game had: nothing left to keep or undo. CPU sets something else gives it later stay until a thread gets a core again, and come back when the game closes.
        if (mask == previous) state.Placed.RemoveAll(p => p.Pid == game.Pid && p.Create == game.CreateTime);
        _placed = mask;
        return true;
    }

    /// <summary>The game's CPU sets, narrow or wide (0 = none: every core).</summary>
    ulong PlacedMask(bool wide) => GameMask(topo.AllMask, wide ? topo.AllMask : _gameCores, Reserved, _compositor) is var m && m == topo.AllMask ? 0 : m;

    /// <summary>The game's CPU sets: its cores (or all of them, wide) without the busiest threads' and the compositor's.</summary>
    internal static ulong GameMask(ulong all, ulong cores, ulong busy, ulong compositor) => all & cores & ~busy & ~compositor;

    /// <summary>Windows' own compositor: System32\dwm.exe, nothing else named dwm.exe.</summary>
    internal static bool IsWindowsCompositor(string? imagePath) =>
        string.Equals(imagePath, Path.Combine(Environment.SystemDirectory, "dwm.exe"), StringComparison.OrdinalIgnoreCase);

    /// <summary>Fewer physical cores than this: no core is kept for the compositor (the KOS's own number).</summary>
    internal const int CompositorMinCores = 6;
    /// <summary>The game keeps at least this many whole cores of its own besides the compositor's, or none is kept.</summary>
    const int CompositorGameCores = 3;

    /// <summary>Why the compositor core can't be kept on this PC; <see cref="CompositorRefusal.None"/> = it can.</summary>
    public static CompositorRefusal CompositorCoreProblem(CpuTopology topo, int logicalProcessors) =>
        logicalProcessors > 64 ? CompositorRefusal.TooManyProcessors
        : topo.Cores.Count < CompositorMinCores ? CompositorRefusal.TooFewCores
        : CompositorRefusal.None;

    /// <summary>
    /// The physical core kept for the desktop compositor, outside the game's: on a hybrid CPU the last P-core (taken out of the game's); else
    /// the last core outside the game's (on a two-CCD X3D, the last core of the CCD without the V-Cache); else, all cores being the game's,
    /// the last one not given to a busy thread (<paramref name="busy"/>). 0 when the game would keep fewer than three whole cores.
    /// </summary>
    internal static ulong CompositorCore(CpuTopology topo, ulong game, IReadOnlyList<ulong> busy)
    {
        static ulong Mask(IReadOnlyList<LogicalCpu> c) => c.Aggregate(0UL, (m, l) => m | 1UL << l.Index);
        bool Inside(ulong mask, IReadOnlyList<LogicalCpu> c) => c.All(l => (mask >> l.Index & 1) == 1);
        var taken = busy.Aggregate(0UL, (m, c) => m | c);
        var core = topo.IsHybrid ? topo.Cores.Where(c => Inside(topo.PCoreMask, c)).Select(Mask).LastOrDefault()
            : topo.Cores.Where(c => c.All(l => (game >> l.Index & 1) == 0)).Select(Mask).LastOrDefault() is var outside and not 0 ? outside
            : topo.Cores.Where(c => Inside(game, c) && (Mask(c) & taken) == 0).Select(Mask).LastOrDefault();
        return topo.Cores.Count(c => Inside(game & ~core, c)) >= CompositorGameCores ? core : 0;
    }

    /// <summary>
    /// The compositor goes on its core, once per dwm.exe start (a restarted one is placed again): only the session's System32\dwm.exe,
    /// without CPU sets or an affinity of its own (what a rule with cores would have given it; the default dwm.exe rule only sets thread
    /// priorities, so a rule alone doesn't stop it); journaled like the programs moved off the game's cores, so it gets back what it
    /// had (no CPU sets) only while still as left. A named exception to <see cref="NeverMoved"/>, only with the option on.
    /// </summary>
    bool KeepCompositor(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, int session)
    {
        // Windows' own only, chosen by its path before anything is remembered: a program renamed dwm.exe listed first never hides it.
        // Exactly one, as the restart picks: a second System32\dwm.exe the user started in this session is never guessed between.
        var found = snapshot.Where(p => p.SessionId == session && p.Name.Equals("dwm.exe", StringComparison.OrdinalIgnoreCase)
                                        && (_dwm == (p.Pid, p.CreateTime) || CompositorImage(ProcessControl.ImagePath(p.Pid)))).Take(2).ToList();
        if (found.Count != 1) return false;
        var dwm = found[0];
        if (_dwm == (dwm.Pid, dwm.CreateTime)) return false;
        _dwm = (dwm.Pid, dwm.CreateTime);
        using var h = ProcessControl.Open(dwm.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
        if (h is null || !Affinity.Same(h, dwm.CreateTime) || ProcessControl.ReadCpuSets(h, topo) is not 0
            || !Native.GetProcessAffinityMask(h, out var mask, out var system) || mask != system)
        {
            Log.Info("Thread director: the desktop compositor can't be read or already has CPU sets or an affinity; left as it is.");
            return false;
        }
        if (!Place(state, h, dwm.Pid, dwm.CreateTime, _compositor, 0)) return false;
        Log.Info($"Thread director: the desktop compositor (pid {dwm.Pid}) is on CPUs {CpuSpec.FormatList(_compositor)}.");
        Note(Txt.EngDirCompositor(CpuSpec.FormatList(_compositor)));
        return true;
    }

    /// <summary>
    /// Which threads lose their core, and which may get one, busiest first: an isolated one keeps it while it uses at least <see cref="KeepShare"/>
    /// of a core, and the free cores go to the others using at least <see cref="HeavyShare"/>. Stable on purpose: a busier newcomer waits for a free core, or takes the weakest one's (<see cref="Outgrown"/>).
    /// </summary>
    internal static (List<T> Release, List<T> Add) Choose<T>(IReadOnlyList<(T Key, double Busy)> measured, IReadOnlySet<T> isolated)
        where T : notnull
    {
        var busy = measured.ToDictionary(m => m.Key, m => m.Busy);
        var release = isolated.Where(k => busy.GetValueOrDefault(k) < KeepShare).ToList();
        var add = measured.Where(m => m.Busy >= HeavyShare && !isolated.Contains(m.Key)).OrderByDescending(m => m.Busy).Select(m => m.Key).ToList();
        return (release, add);
    }

    /// <summary>A spin-waiting thread: busy, yet it barely waits (few context switches). Unknown switches = not a spinner.</summary>
    internal static bool IsSpinner(double busy, double? switchesPerSecond) => busy >= SpinShare && switchesPerSecond is { } s && s < SpinSwitches;

    /// <summary>
    /// Whether the game should be wide (on every core but the busiest threads') after a sample of <paramref name="seconds"/> at
    /// <paramref name="load"/>: it widens after <see cref="WidenSeconds"/> at <see cref="WidenAt"/> or more, and narrows after
    /// <see cref="NarrowSeconds"/> under <see cref="NarrowAt"/>.
    /// </summary>
    internal static bool Widen(bool wide, double load, double seconds, ref double hot, ref double cool)
    {
        if (!wide)
        {
            cool = 0;
            hot = load >= WidenAt ? hot + seconds : 0;
            return hot >= WidenSeconds;
        }
        hot = 0;
        cool = load < NarrowAt ? cool + seconds : 0;
        return cool < NarrowSeconds;
    }

    /// <summary>Share of a core each of the game's threads used since the last call, from the process list the engine already read: no thread is opened.</summary>
    List<((int Tid, long Create) Key, double Busy)> Measure(ProcessEntry game, double seconds)
    {
        var next = new Dictionary<(int, long), long>();
        var result = new List<((int, long), double)>();
        foreach (var t in game.Threads)
        {
            var key = (t.Tid, t.CreateTime);
            next[key] = t.CpuTime;
            if (seconds > 0 && _last.TryGetValue(key, out var before)) result.Add((key, (t.CpuTime - before) / (seconds * 10_000_000)));
        }
        _last = next;
        return result;
    }

    bool Rebalance(GamemodeSystemState state, ProcessEntry game, Func<int, long, bool> threadHasRule, long nowMs)
    {
        var changed = false;
        if (nowMs - _placementAt >= PlacementCheckMs)
        {
            _placementAt = nowMs;
            changed = KeepPlacement(state, game);
        }
        var seconds = (nowMs - _windowStart) / 1000.0;
        var raw = Measure(game, seconds);
        _windowStart = nowMs;
        var switches = new Dictionary<(int, long), uint>();
        var rates = new Dictionary<(int, long), double>();
        foreach (var t in game.Threads)
        {
            var key = (t.Tid, t.CreateTime);
            switches[key] = t.ContextSwitches;
            if (seconds > 0 && _switches.TryGetValue(key, out var before)) rates[key] = (t.ContextSwitches - before) / seconds;
        }
        _switches = switches;
        // Smoothed share of a core: half the new sample, half the old (a new thread starts at its first sample).
        var smooth = new Dictionary<(int, long), double>();
        var measured = raw.Select(m => (m.Key, Busy: smooth[m.Key] = _smooth.TryGetValue(m.Key, out var old) ? (old + m.Busy) / 2 : m.Busy)).ToList();
        _smooth = smooth;
        var isolated = state.Isolated.Where(t => t.Pid == game.Pid).ToList();
        var ids = isolated.Select(t => (t.Tid, t.Create)).ToHashSet();
        changed |= WidenOrNarrow(state, game, SharedLoad(raw, ids, GameMask(topo.AllMask, _gameCores, Reserved, _compositor)), seconds);
        if (_cores.Count == 0) return changed;
        var frame = _frames?.Take() is { } presenter ? game.Threads.Where(t => t.Tid == presenter).Select(t => ((int, long)?)(t.Tid, t.CreateTime)).FirstOrDefault() : null;
        // The one that delivers the frames, with that option on, keeps its core however little it uses.
        // An isolated thread keeps its core until it has been under the keep share ReleaseSamples times in a row.
        foreach (var key in ids) _low[key] = key == frame || measured.Any(m => m.Key == key && m.Busy >= KeepShare) ? 0 : _low.GetValueOrDefault(key) + 1;
        foreach (var key in _low.Keys.Where(k => !ids.Contains(k)).ToList()) _low.Remove(key);
        measured = measured.Select(m => ids.Contains(m.Key) && _low.GetValueOrDefault(m.Key) < ReleaseSamples ? (m.Key, Math.Max(m.Busy, KeepShare)) : m).ToList();
        var candidates = measured.Where(m => ids.Contains(m.Key)
            || m.Busy >= HeavyShare && !_refused.Contains(m.Key) && !IsSpinner(m.Busy, rates.TryGetValue(m.Key, out var r) ? r : null)).ToList();
        var (release, add) = Choose(candidates, ids);
        if (frame is { } f) add = FrameFirst(add, f, k => smooth[k]);
        ulong? affinity = null;
        // Opened only when a core is there for it.
        bool Allowed((int, long) key) => Eligible(key, () => affinity ??= Affinity.Read(game.Pid, game.CreateTime), threadHasRule, nowMs);
        foreach (var key in release)
        {
            var t = isolated.First(i => (i.Tid, i.Create) == key);
            Unpin(t, topo);
            state.Isolated.Remove(t);
            changed = true;
            Log.Info($"Thread director: {game.Name} thread {t.Tid} calmed down; back to the game's cores.");
            Note(Txt.EngDirCalmed(t.Tid));
        }
        var free = new Queue<ulong>(_cores.Where(c => !state.Isolated.Exists(t => t.Pid == game.Pid && t.Mask == c))
            .OrderBy(c => _held.ContainsKey(c) ? 0 : 1)); // one already off the rest of the game first
        foreach (var key in add)
        {
            if (!free.TryPeek(out var core)) break;
            if (!Allowed(key)) continue;
            var (tid, created) = key;
            if (!Pin(state, game, tid, created, core)) { _refused.Add(key); continue; }
            free.Dequeue();
            changed = true;
        }
        changed |= Swap(state, game, candidates, Allowed, frame, nowMs);
        // Only now, with the thread really on its core, the rest of the game leaves it; a core left empty goes back to the game after a while.
        Hold(_held, state.Isolated.Where(t => t.Pid == game.Pid).Select(t => t.Mask), nowMs);
        changed |= PlaceGame(state, game);
        // the Director page: the busiest threads with what was decided and why
        var view = new List<DirectorThread>();
        foreach (var m in measured.OrderByDescending(m => m.Busy).Take(ThreadsShown))
        {
            if (!_names.ContainsKey(m.Key) && m.Busy >= NamedShare) _names[m.Key] = Name(m.Key.Tid); // read once: a thread that does next to nothing isn't opened for it
            var name = _names.GetValueOrDefault(m.Key);
            var mine = state.Isolated.Find(t => t.Pid == game.Pid && (t.Tid, t.Create) == m.Key);
            double? rate = rates.TryGetValue(m.Key, out var rr) ? rr : null;
            view.Add(new DirectorThread
            {
                Tid = m.Key.Tid, Name = name, Busy = Math.Round(m.Busy, 3), Switches = rate is { } x ? Math.Round(x) : null,
                Decision = Decision(mine is not null, mine?.Mask ?? 0, m.Busy, _refused.Contains(m.Key), IsSpinner(m.Busy, rate),
                    _reasons.GetValueOrDefault(m.Key) ?? (IsWorker(name) ? Txt.EngDirWorker : null)),
            });
        }
        _threadView = view;
        return changed;
    }

    /// <summary>
    /// No core is free: a waiting thread takes the weakest one's when it has stayed far busier for long enough (<see cref="Outgrown"/>). The
    /// newcomer goes first: refused, the other keeps its core.
    /// </summary>
    bool Swap(GamemodeSystemState state, ProcessEntry game, List<((int Tid, long Create) Key, double Busy)> candidates, Func<(int, long), bool> allowed, (int, long)? frame, long nowMs)
    {
        var own = state.Isolated.Where(t => t.Pid == game.Pid).ToList();
        if (own.Count < _cores.Count) { _over.Clear(); return false; }
        double Busy(DirectedThread t) => _smooth.GetValueOrDefault((t.Tid, t.Create)); // the measured one is held up at the keep share
        if (own.Where(t => (t.Tid, t.Create) != frame).MinBy(Busy) is not { } weakest) { _over.Clear(); return false; } // the frame thread's core is never taken
        var waiting = candidates.Where(c => !own.Exists(t => (t.Tid, t.Create) == c.Key)).OrderByDescending(c => c.Busy).ToList();
        foreach (var key in Outgrown(_over, waiting, Busy(weakest), _swapped, nowMs))
        {
            if (!allowed(key)) continue;
            if (!Pin(state, game, key.Tid, key.Create, weakest.Mask)) { _refused.Add(key); continue; }
            Unpin(weakest, topo);
            state.Isolated.Remove(weakest);
            _swapped = nowMs;
            _over.Clear();
            Log.Info($"Thread director: {game.Name} thread {weakest.Tid} gave its core to thread {key.Tid}, far busier for {SwapAfterMs / 1000} s.");
            Note(Txt.EngDirSwapped(weakest.Tid, key.Tid));
            return true;
        }
        return false;
    }

    /// <summary>The busy threads in the order they get a core, with the one that delivers the frames first when it is about as busy as the busiest (<see cref="FrameTie"/>).</summary>
    internal static List<T> FrameFirst<T>(List<T> busiest, T frame, Func<T, double> busy) where T : notnull =>
        busiest.Contains(frame) && busy(frame) >= busy(busiest[0]) - FrameTie ? busiest.Where(t => t.Equals(frame)).Concat(busiest.Where(t => !t.Equals(frame))).ToList() : busiest;

    /// <summary>
    /// The waiting threads that may take the weakest one's core now, busiest first: at least <see cref="SwapFactor"/> times as busy in every
    /// sample for <see cref="SwapAfterMs"/> (<paramref name="over"/> keeps since when), and none while a core changed hands under <see cref="SwapEveryMs"/> ago.
    /// </summary>
    internal static List<T> Outgrown<T>(Dictionary<T, long> over, IEnumerable<(T Key, double Busy)> waiting, double weakest, long? swapped, long nowMs) where T : notnull
    {
        var far = waiting.Where(w => w.Busy >= SwapFactor * weakest).Select(w => w.Key).ToList();
        foreach (var key in over.Keys.Except(far).ToList()) over.Remove(key);
        foreach (var key in far) over.TryAdd(key, nowMs);
        return swapped is { } s && nowMs - s < SwapEveryMs ? new() : far.Where(k => nowMs - over[k] >= SwapAfterMs).ToList();
    }

    /// <summary>
    /// How busy the cores the game's other threads share are (0..1): what those threads used, over those logical processors. A thread with a
    /// core of its own counts on neither side: it neither uses the shared cores nor needs more of them.
    /// </summary>
    internal static double SharedLoad<T>(IEnumerable<(T Key, double Busy)> used, IReadOnlySet<T> own, ulong shared) =>
        used.Where(u => !own.Contains(u.Key)).Sum(u => u.Busy) / Math.Max(1, BitOperations.PopCount(shared));

    /// <summary>The game keeps its cores busy (<see cref="Widen"/>): its CPU sets go to every core but the busiest threads'; back once it calms down.</summary>
    bool WidenOrNarrow(GamemodeSystemState state, ProcessEntry game, double load, double seconds)
    {
        var (wideMask, narrowMask) = (PlacedMask(true), PlacedMask(false)); // the compositor's core stays kept while wide
        if (wideMask == narrowMask || seconds <= 0) return false; // already on every core it could get
        _load = load;
        var wide = Widen(_widened, load, seconds, ref _hot, ref _cool);
        if (wide == _widened) return false;
        _widened = wide;
        if (!PlaceGame(state, game)) { _widened = !wide; return false; }
        Log.Info(wide ? $"Thread director: {game.Name} kept its cores {load:P0} busy for {WidenSeconds:0} s; widened to CPUs {CpuSpec.FormatList(wideMask == 0 ? topo.AllMask : wideMask)}."
                      : $"Thread director: {game.Name} calmed down; back to CPUs {CpuSpec.FormatList(narrowMask == 0 ? topo.AllMask : narrowMask)}.");
        Note(wide ? Txt.EngDirWidened($"{load:P0}", $"{WidenSeconds:0}") : Txt.EngDirNarrowed(CpuSpec.FormatList(narrowMask == 0 ? topo.AllMask : narrowMask)));
        return true;
    }

    /// <summary>Whether a busy thread may get a core of its own; when not, why (kept for the Director page, and not read again for <see cref="RecheckMs"/>).</summary>
    bool Eligible((int Tid, long Create) key, Func<ulong?> processAffinity, Func<int, long, bool> threadHasRule, long nowMs)
    {
        if (_reasonAt.TryGetValue(key, out var at) && nowMs - at < RecheckMs) return false;
        var why = Ineligible(key, processAffinity, threadHasRule);
        if (why is null) { _reasons.Remove(key); _reasonAt.Remove(key); }
        else { _reasons[key] = why; _reasonAt[key] = nowMs; }
        return why is null;
    }

    /// <summary>A worker or pool thread, by its name.</summary>
    static bool IsWorker(string? name) => name is not null && PoolWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    string? Name(int tid)
    {
        using var h = OpenThread(tid, Native.ThreadQueryLimited);
        return h is null ? null : ThreadControl.Description(h);
    }

    /// <summary>Why a thread is no candidate for a core of its own: a thread rule, a worker or pool thread, or pinned by the game (CPU sets or a narrower affinity).</summary>
    string? Ineligible((int Tid, long Create) key, Func<ulong?> affinity, Func<int, long, bool> threadHasRule)
    {
        if (threadHasRule(key.Tid, key.Create)) return Txt.EngDirHasRule;
        using var h = OpenThread(key.Tid, Native.ThreadQueryLimited);
        if (h is null) return Txt.EngDirUnreadable;
        if (IsWorker(_names[key] = ThreadControl.Description(h))) return Txt.EngDirWorker;
        if (affinity() is not { } processAffinity) return Txt.EngDirUnreadable;
        if (ThreadControl.ReadCpuSets(h, topo) is not 0) return Txt.EngDirPinned;
        var basic = new Native.ThreadBasicInformation();
        return Native.NtQueryInformationThread(h, Native.ThreadBasicInformationClass, ref basic, Marshal.SizeOf<Native.ThreadBasicInformation>(), out _) >= 0
               && (ulong)basic.AffinityMask == processAffinity ? null : Txt.EngDirPinned;
    }

    bool Pin(GamemodeSystemState state, ProcessEntry game, int tid, long created, ulong core)
    {
        // Full access also sets the ideal processor; some games allow only the limited rights, enough for the CPU sets.
        using var h = OpenThread(tid, Native.ThreadQueryLimited | Native.ThreadSetLimited | Native.ThreadSetInformation)
                      ?? OpenThread(tid, Native.ThreadQueryLimited | Native.ThreadSetLimited);
        if (h is null)
        {
            if (!_refusedLogged) Log.Warn($"Thread director: {game.Name}'s threads can't be changed ({Native.Win32Message(Marshal.GetLastWin32Error())}); an anti-cheat may protect them.");
            _refusedLogged = true;
            return false;
        }
        if (!(Native.GetThreadTimes(h, out var c, out _, out _, out _) && c == created)) return false;
        var ids = topo.CpuSetIds(core);
        if (!Native.SetThreadSelectedCpuSets(h, ids, (uint)ids.Length)) return false;
        var ideal = Native.GetThreadIdealProcessorEx(h, out var before) && before.Group == 0 ? before.Number : -1;
        var n = new Native.ProcessorNumber { Number = (byte)BitOperations.TrailingZeroCount(core) };
        Native.SetThreadIdealProcessorEx(h, ref n, out _);
        state.Isolated.Add(new DirectedThread { Pid = game.Pid, Tid = tid, Create = created, Mask = core, Ideal = ideal });
        var name = _names.GetValueOrDefault((tid, created)) is { } d ? $" ({d})" : "";
        Log.Info($"Thread director: {game.Name} thread {tid}{name} gets CPUs {CpuSpec.FormatList(core)} to itself.");
        Note(Txt.EngDirGotCore(tid, name, CpuSpec.FormatList(core)));
        return true;
    }

    /// <summary>The game's CPU sets were changed by something else (a rule applied again): set them back.</summary>
    bool KeepPlacement(GamemodeSystemState state, ProcessEntry game)
    {
        if (state.Placed.Find(p => p.Pid == game.Pid && p.Create == game.CreateTime) is not { } entry) return false;
        using var h = ProcessControl.Open(game.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
        if (h is null || !Affinity.Same(h, game.CreateTime) || ProcessControl.ReadCpuSets(h, topo) is not { } now || now == entry.Mask) return false;
        Log.Info($"Thread director: {game.Name}'s CPU sets were changed to CPUs {CpuSpec.FormatList(now)}; set back.");
        return Place(state, h, game.Pid, game.CreateTime, entry.Mask, entry.Previous);
    }

    bool Place(GamemodeSystemState state, SafeProcessHandle h, int pid, long created, ulong mask, ulong previous)
    {
        var ids = mask == 0 ? null : topo.CpuSetIds(mask);
        if (!Native.SetProcessDefaultCpuSets(h, ids, (uint)(ids?.Length ?? 0))) return false;
        if (state.Placed.Find(p => p.Pid == pid && p.Create == created) is { } entry) entry.Mask = mask;
        else state.Placed.Add(new PlacedProcess { Pid = pid, Create = created, Mask = mask, Previous = previous });
        return true;
    }

    /// <summary>Other programs, once per start, off the game's cores; when no core is left over but the busiest threads', off those, moved again whenever
    /// one is given or goes back. Left as they are: the game and what it opened, programs with a rule, anti-cheats,
    /// voice and capture programs, the processes in <see cref="NeverMoved"/>, and ones with CPU sets or an affinity of their own.</summary>
    bool Move(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, Func<ProcessEntry, bool> leaveAlone)
    {
        var target = OthersMask(topo.AllMask, _gameCores, Reserved, _compositor);
        if (target == topo.AllMask) target = 0;
        var undone = false;
        if (target != _others)
        {
            undone = state.Placed.RemoveAll(p =>
            {
                if (p.Pid == _game?.Pid || p.Pid == _dwm?.Pid) return false;
                Unplace(p, topo);
                return true;
            }) > 0;
            _moved.Clear();
            _others = target;
        }
        if (target == 0) return undone;
        var moved = 0;
        foreach (var p in snapshot)
        {
            if (!_moved.Add((p.Pid, p.CreateTime)) || p.Pid is 0 or 4 || p.Pid == Environment.ProcessId || p.Pid == _game?.Pid || NeverMoved.Contains(p.Name)
                || GamemodeSystem.IsAntiCheat(p.Name) || GamemodeSystem.NeverThrottled(p.Name) || leaveAlone(p)) continue;
            using var h = ProcessControl.Open(p.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
            if (h is null || !Affinity.Same(h, p.CreateTime) || ProcessControl.ReadCpuSets(h, topo) is not 0
                || !Native.GetProcessAffinityMask(h, out var mask, out var system) || mask != system) continue;
            if (Place(state, h, p.Pid, p.CreateTime, target, 0)) { moved++; _movedNames.Add(p.Name); }
        }
        if (moved > 0) Log.Info($"Thread director: {moved} other program(s) moved to CPUs {CpuSpec.FormatList(target)}.");
        if (moved > 0) Note($"{moved} other program(s) moved off the game's cores");
        return undone || moved > 0;
    }

    /// <summary>
    /// Other programs at Realtime priority drop to High, and time-critical threads to Highest (once per start). Left alone: the game and
    /// what it opened, programs with a rule, other sessions, anti-cheats, voice and capture programs, Windows' own (Windows folder, or no
    /// readable path) and MMCSS users (avrt.dll loaded).
    /// </summary>
    bool Lower(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, Func<ProcessEntry, bool> leaveAlone)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in snapshot)
        {
            if (p.Pid is 0 or 4 || p.Pid == Environment.ProcessId) continue;
            var key = (p.Pid, p.CreateTime);
            var realtime = p.BasePriority >= 24 && _classChecked.Add(key);
            var critical = new List<ThreadEntry>();
            if (p.BasePriority < 24)
                foreach (var t in p.Threads)
                    if (t.BasePriority == TimeCritical && _threadsChecked.Add((t.Tid, t.CreateTime))) critical.Add(t);
            if (!realtime && critical.Count == 0 || LeftAlone(p, leaveAlone)) continue;
            if (realtime)
            {
                using var h = ProcessControl.Open(p.Pid, Native.ProcessQueryLimited | Native.ProcessSetInformation);
                if (h is not null && Affinity.Same(h, p.CreateTime) && Native.GetPriorityClass(h) == Realtime && Native.SetPriorityClass(h, High))
                {
                    state.LoweredRealtime.Add(new ThrottledProcess { Pid = p.Pid, Create = p.CreateTime });
                    names.Add(p.Name);
                }
            }
            foreach (var t in critical)
            {
                using var h = ThreadControl.Open(t.Tid, Native.ThreadQueryLimited | Native.ThreadSetLimited);
                if (h is null || !(Native.GetThreadTimes(h, out var c, out _, out _, out _) && c == t.CreateTime)) continue;
                if (Native.GetThreadPriority(h) != TimeCritical || !Native.SetThreadPriority(h, Highest)) continue;
                state.LoweredThreads.Add(new DirectedThread { Pid = p.Pid, Tid = t.Tid, Create = t.CreateTime });
                names.Add(p.Name);
                _loweredThreads++;
            }
        }
        if (names.Count > 0) Log.Info($"Thread director: Realtime priority or time-critical threads lowered in {string.Join(", ", names)}.");
        if (names.Count > 0) { _loweredNames.UnionWith(names); Note(Txt.EngDirLowered(string.Join(", ", names))); }
        return names.Count > 0;
    }

    bool LeftAlone(ProcessEntry p, Func<ProcessEntry, bool> leaveAlone)
    {
        var key = (p.Pid, p.CreateTime);
        if (_leftAlone.TryGetValue(key, out var alone)) return alone;
        var windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
        return _leftAlone[key] = leaveAlone(p) || GamemodeSystem.IsAntiCheat(p.Name) || GamemodeSystem.NeverThrottled(p.Name)
                                 || ProcessControl.ImagePath(p.Pid) is not { } path || path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)
                                 || ModuleMap.Read(p.Pid).Has("avrt.dll") != false;
    }

    /// <summary>Drops what closed from the journal and the per-start sets.</summary>
    bool Prune(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot)
    {
        var alive = new HashSet<(int, long)>(snapshot.Count);
        var threads = new HashSet<(int, long)>();
        foreach (var p in snapshot)
        {
            alive.Add((p.Pid, p.CreateTime));
            foreach (var t in p.Threads) threads.Add((t.Tid, t.CreateTime));
        }
        _moved.RemoveWhere(k => !alive.Contains(k));
        _classChecked.RemoveWhere(k => !alive.Contains(k));
        foreach (var k in _leftAlone.Keys.Where(k => !alive.Contains(k)).ToList()) _leftAlone.Remove(k);
        _threadsChecked.RemoveWhere(k => !threads.Contains(k));
        _refused.RemoveWhere(k => !threads.Contains(k));
        foreach (var k in _names.Keys.Where(k => !threads.Contains(k)).ToList()) _names.Remove(k);
        foreach (var k in _reasonAt.Keys.Where(k => !threads.Contains(k)).ToList()) { _reasonAt.Remove(k); _reasons.Remove(k); }
        return state.Placed.RemoveAll(p => !alive.Contains((p.Pid, p.Create))) + state.LoweredRealtime.RemoveAll(p => !alive.Contains((p.Pid, p.Create)))
               + state.Isolated.RemoveAll(t => !threads.Contains((t.Tid, t.Create))) + state.LoweredThreads.RemoveAll(t => !threads.Contains((t.Tid, t.Create))) > 0;
    }

    /// <summary>Undoes the journal (gamemode off, the game closed, or a crash at the next start); only what is still as the director left it.</summary>
    public static void Restore(GamemodeSystemState state)
    {
        if (!Journaled(state)) return;
        var topo = CpuTopology.Current;
        var threads = state.Isolated.Count(t => Unpin(t, topo));
        var processes = state.Placed.Count(p => Unplace(p, topo));
        var priorities = state.LoweredRealtime.Count(RaiseClass) + state.LoweredThreads.Count(RaiseThread);
        Log.Info($"Thread director undone: {threads} thread(s) back to the game's cores, {processes} program(s) back to their CPU sets, "
                 + $"{priorities} priority change(s) undone (the rest closed or changed since).");
        state.Isolated.Clear();
        state.Placed.Clear();
        state.LoweredRealtime.Clear();
        state.LoweredThreads.Clear();
    }

    static bool Unpin(DirectedThread t, CpuTopology topo)
    {
        using var h = ThreadControl.Open(t.Tid, Native.ThreadQueryLimited | Native.ThreadSetLimited | Native.ThreadSetInformation)
                      ?? ThreadControl.Open(t.Tid, Native.ThreadQueryLimited | Native.ThreadSetLimited);
        if (h is null || !(Native.GetThreadTimes(h, out var c, out _, out _, out _) && c == t.Create) || ThreadControl.ReadCpuSets(h, topo) != t.Mask) return false;
        if (!Native.SetThreadSelectedCpuSets(h, null, 0)) return false;
        if (t.Ideal >= 0)
        {
            var n = new Native.ProcessorNumber { Number = (byte)t.Ideal };
            Native.SetThreadIdealProcessorEx(h, ref n, out _);
        }
        return true;
    }

    internal static bool Unplace(PlacedProcess p, CpuTopology topo)
    {
        using var h = ProcessControl.Open(p.Pid, Native.ProcessQueryLimited | Native.ProcessSetLimited);
        if (h is null || !Affinity.Same(h, p.Create) || ProcessControl.ReadCpuSets(h, topo) != p.Mask) return false;
        var ids = p.Previous == 0 ? null : topo.CpuSetIds(p.Previous);
        return Native.SetProcessDefaultCpuSets(h, ids, (uint)(ids?.Length ?? 0));
    }

    static bool RaiseClass(ThrottledProcess p)
    {
        using var h = ProcessControl.Open(p.Pid, Native.ProcessQueryLimited | Native.ProcessSetInformation);
        return h is not null && Affinity.Same(h, p.Create) && Native.GetPriorityClass(h) == High && Native.SetPriorityClass(h, Realtime);
    }

    static bool RaiseThread(DirectedThread t)
    {
        using var h = ThreadControl.Open(t.Tid, Native.ThreadQueryLimited | Native.ThreadSetLimited);
        return h is not null && Native.GetThreadTimes(h, out var c, out _, out _, out _) && c == t.Create
               && Native.GetThreadPriority(h) == Highest && Native.SetThreadPriority(h, TimeCritical);
    }
}
