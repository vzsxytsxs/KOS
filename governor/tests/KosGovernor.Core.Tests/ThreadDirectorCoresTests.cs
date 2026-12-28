using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The director at work: when a core leaves the game and comes back, who takes it, the load and what is opened. The process is a sleeping one and the
/// "game's" threads are parked threads of this test process with an invented CPU use, so every change to them is real and read back.
/// </summary>
public sealed class ThreadDirectorCoresTests : IDisposable
{
    // This PC's processors, each as a core of its own (their CPU set ids are real): the same numbers with SMT on or off.
    static readonly CpuTopology Topo = new(CpuTopology.Current.Cpus.Select(c => new LogicalCpu(c.Index, c.CpuSetId, c.Index, 0)));
    /// <summary>With fewer than four cores no two threads can get one (CI's runner has four).</summary>
    static bool TooSmall => Topo.Cores.Count < 4;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern int GetCurrentThreadId();

    readonly ManualResetEventSlim _end = new();
    readonly Process _process = Process.Start(new ProcessStartInfo("ping.exe", "-n 300 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
    readonly List<Process> _others = new();
    readonly GamemodeSystemState _state = new();
    readonly List<(int Tid, uint Access)> _opened = new();
    readonly GamemodeSystemSettings _settings = new() { ThreadDirector = true, HeavyThreads = 1, MoveBackground = false, NormalizePriorities = false };
    readonly ThreadDirector _director;
    readonly List<ProcessEntry> _background = new();
    ProcessEntry _game;
    long _now;
    bool _refuse;
    readonly FakeFrames _frames = new();
    int _traces;
    string _journal = "";

    public ThreadDirectorCoresTests()
    {
        var names = new[] { "Render", "Main", "Audio", "Worker 1" };
        var tids = new int[names.Length];
        using var ready = new CountdownEvent(names.Length);
        for (var i = 0; i < names.Length; i++)
        {
            var n = i;
            new Thread(() => { tids[n] = GetCurrentThreadId(); ready.Signal(); _end.Wait(); }) { IsBackground = true, Name = names[n] }.Start();
        }
        ready.Wait();
        var all = Snapshot.Take();
        var mine = all.Single(p => p.Pid == Environment.ProcessId).Threads;
        _game = all.Single(p => p.Pid == _process.Id) with { Threads = tids.Select(t => mine.Single(m => m.Tid == t) with { CpuTime = 0, ContextSwitches = 0 }).ToList() };
        _director = new ThreadDirector(Topo)
        {
            Frames = _ => { _traces++; _frames.Open = true; return _frames; },
            SaveJournal = s => _journal = JsonSerializer.Serialize(s, GovernorJson.Default.GamemodeSystemState),
            OpenThread = (tid, access) =>
            {
                _opened.Add((tid, access));
                return _refuse && (access & Native.ThreadSetLimited) != 0 ? null : ThreadControl.Open(tid, access);
            },
        };
        Tick();
    }

    public void Dispose()
    {
        ThreadDirector.Restore(_state);
        _end.Set();
        foreach (var p in _others.Append(_process)) { p.Kill(); p.Dispose(); }
    }

    void Tick() => _director.Tick(_state, _settings, _background.Append(_game).ToList(), _game, _ => false, (_, _) => false, null, _now);

    /// <summary>Seconds in which the threads use these shares of a core (in order; the rest nothing).</summary>
    void Run(int seconds, params double[] busy)
    {
        for (var s = 0; s < seconds; s++)
        {
            _now += 1000;
            _game = _game with { Threads = _game.Threads.Select((t, i) => t with { CpuTime = t.CpuTime + (long)((i < busy.Length ? busy[i] : 0) * 10_000_000), ContextSwitches = t.ContextSwitches + 1000 }).ToList() };
            Tick();
        }
    }

    static ulong Sets(Process p) { using var h = ProcessControl.Open(p.Id, Native.ProcessQueryLimited)!; return ProcessControl.ReadCpuSets(h, Topo) ?? 99; }
    ulong GameSets => Sets(_process);
    ulong Core(int thread) { using var h = ThreadControl.Open(_game.Threads[thread].Tid, Native.ThreadQueryLimited)!; return ThreadControl.ReadCpuSets(h, Topo) ?? 99; }

    sealed class FakeFrames : IFrameThread
    {
        public int? Tid;
        public bool Open;
        public int? Take() => Tid;
        public void Dispose() => Open = false;
    }

    [Fact]
    public void TheFrameThreadOptionIsOffAndNothingIsTracedWithoutIt()
    {
        Assert.False(new GamemodeSystemSettings().FrameThread);
        Assert.False(new GovernorConfig().Active.System.FrameThread);
        _frames.Tid = _game.Threads[1].Tid;
        Run(3, 0.9, 0.85);
        Assert.Equal(0, _traces);
        if (TooSmall) return;
        Assert.NotEqual(0UL, Core(0)); // the busiest, as without the option
        _settings.FrameThread = true;
        Run(3, 0.9, 0.85);
        Assert.Equal((1, true), (_traces, _frames.Open));
        _settings.FrameThread = false; // turned off during the game: closed at once
        Run(1, 0.9, 0.85);
        Assert.False(_frames.Open);
        _settings.FrameThread = true;
        Run(1, 0.9, 0.85);
        _director.Stop(_state);        // and with the game
        Assert.Equal((2, false), (_traces, _frames.Open));
    }

    [Fact]
    public void TheFrameThreadGoesFirstOnlyAmongThreadsAboutAsBusy()
    {
        if (TooSmall) return;
        _settings.FrameThread = true;
        _frames.Tid = _game.Threads[1].Tid;
        Run(2, 0.9, 0.85);
        Assert.Equal(0UL, Core(0));
        Assert.NotEqual(0UL, Core(1));
        Assert.Equal(new[] { 1, 2, 3 }, ThreadDirector.FrameFirst([1, 2, 3], 2, t => t == 1 ? 0.9 : 0.7)); // clearly less busy: the order stays
        Assert.Equal(new[] { 2, 1, 3 }, ThreadDirector.FrameFirst([1, 2, 3], 2, t => t == 1 ? 0.9 : 0.8));
        Assert.Equal(new[] { 1, 3 }, ThreadDirector.FrameFirst([1, 3], 2, _ => 0.9));                      // not busy enough to be there
    }

    [Fact]
    public void ALightFrameThreadGetsNoCore()
    {
        _settings.FrameThread = true;
        _frames.Tid = _game.Threads[0].Tid;
        Run(20, 0.3);
        Assert.Equal((0UL, 0UL), (Core(0), GameSets));
    }

    [Fact]
    public void TheFrameThreadKeepsItsCoreWhileItDeliversFrames()
    {
        if (TooSmall) return;
        _settings.FrameThread = true;
        _frames.Tid = _game.Threads[0].Tid;
        Run(2, 0.9);
        var core = Core(0);
        Assert.NotEqual(0UL, core);
        Run(40, 0.05, 1.0);            // calm, and another one far busier: without the option it would lose the core both ways
        Assert.Equal((core, 0UL), (Core(0), Core(1)));
        _frames.Tid = null;            // no frames any more: the usual rules
        Run(12, 0.05, 1.0);
        Assert.Equal(0UL, Core(0));
        Assert.NotEqual(0UL, Core(1));
    }

    [Fact]
    public void NothingIsTracedForAGameThatCantBeChanged()
    {
        _settings.FrameThread = true;
        _game = _game with { CreateTime = _game.CreateTime + 1 }; // not the process it was: refused, as a protected game is
        Run(3, 0.9);
        Assert.NotNull(_director.Game);
        Assert.Equal(0, _traces);
    }

    [Fact]
    public void ATraceThatDoesntStartIsTriedOnceAndTheRestWorks()
    {
        if (TooSmall) return;
        var tries = 0;
        var director = new ThreadDirector(Topo) { Frames = _ => { tries++; throw new InvalidOperationException("no"); }, SaveJournal = _ => { } };
        _settings.FrameThread = true;
        for (var i = 0; i < 5; i++) director.Tick(_state, _settings, new[] { _game }, _game, _ => false, (_, _) => false, null, _now += 1000);
        Assert.Equal(1, tries);
        Assert.NotNull(director.Game);
        director.Stop(_state);
    }

    [Fact]
    public void TheThreadThatCalledPresentWinsOverTheDriversOwn()
    {
        var t = new FrameTrace(1);
        Assert.Null(t.Take());
        for (var i = 0; i < 9; i++) t.Add(kernel: true, 70);
        t.Add(kernel: false, 50); t.Add(kernel: false, 60); t.Add(kernel: false, 60);
        Assert.Equal(60, t.Take());
        Assert.Null(t.Take());         // each answer is about the time since the last
        t.Add(kernel: true, 70);
        Assert.Equal(70, t.Take());    // no API seen: the kernel's present
    }

    [Fact]
    public void NothingLeavesTheGameWhileNoThreadIsBusyEnough()
    {
        Assert.Equal(0UL, GameSets);
        Run(20, 0.39, 0.39);
        Assert.Equal(0UL, GameSets);
        Assert.Empty(_state.Isolated);
        Assert.Empty(_state.Placed);
        Assert.DoesNotContain(_director.Snapshot(_state).Cores, c => c.Role is "Free" or "Own");
    }

    [Fact]
    public void ACoreLeavesTheGameWithItsThreadAndComesBackAWhileAfterItIsEmpty()
    {
        if (TooSmall) return;
        Run(2, 0.9);
        var core = Core(0);
        Assert.NotEqual(0UL, core);
        Assert.Equal(Topo.AllMask & ~core, GameSets);
        // it calms down: released after five low samples (the smoothing takes three seconds to get there), the core kept 15 s from its last use
        Run(8, 0.0);
        Assert.Equal(0UL, Core(0));
        Assert.Equal(Topo.AllMask & ~core, GameSets);
        Assert.Contains(_director.Snapshot(_state).Cores, c => c.Role == "Free");
        // busy again in time: the same core, never given back
        Run(2, 0.9);
        Assert.Equal(core, Core(0));
        Run(30, 0.0);
        Assert.Equal(0UL, GameSets);
        Assert.DoesNotContain(_director.Snapshot(_state).Cores, c => c.Role is "Free" or "Own");
        // nothing of the director's is left: CPU sets something else gives the game now stay
        Assert.Empty(_state.Placed);
        var first = 1UL << Topo.Cpus[0].Index;
        using (var h = ProcessControl.Open(_process.Id, Native.ProcessQueryLimited | Native.ProcessSetLimited)!)
        {
            var ids = Topo.CpuSetIds(first);
            Assert.True(Native.SetProcessDefaultCpuSets(h, ids, (uint)ids.Length));
        }
        Run(25, 0.0);
        Assert.Equal(first, GameSets);
    }

    [Fact]
    public void OnAutomaticABusyThreadReallyGetsACore()
    {
        if (TooSmall) return;
        _director.Stop(_state);
        _settings.HeavyThreads = 0;
        Tick();
        Run(2, 0.9, 0.8, 0.7);
        var given = ThreadDirector.HeavyCount(0, Topo, Topo.AllMask);
        Assert.Equal(Math.Min(given, Topo.Cores.Count - 2), _state.Isolated.Count);
        Assert.NotEqual(0UL, Core(0));
        Assert.Equal(Topo.AllMask & ~Core(0) & ~Core(1), GameSets);
    }

    [Fact]
    public void AThreadAroundTheLimitKeepsItsCoreInsteadOfTradingItEverySecond()
    {
        if (TooSmall) return;
        Run(3, 0.45);
        var core = Core(0);
        Assert.NotEqual(0UL, core);
        for (var i = 0; i < 20; i++) { Run(1, 0.3); Run(1, 0.5); Assert.Equal(core, Core(0)); }
        for (var i = 0; i < 5; i++) { Run(2, 0.1); Run(2, 0.4); Assert.Equal(core, Core(0)); }     // under 20 %, never five samples in a row
        Assert.Equal(2, _director.Snapshot(_state).History.Count);                                  // started, got the core: nothing since
    }

    [Fact]
    public void ARefusedThreadKeepsNothingBackAndIsNotTriedAgain()
    {
        _refuse = true;
        Run(5, 0.9);
        Assert.Empty(_state.Isolated);
        Assert.Empty(_state.Placed);
        Assert.Equal(0UL, GameSets);
        if (TooSmall) return;
        Assert.Equal(2, _opened.Count(o => (o.Access & Native.ThreadSetLimited) != 0)); // full access, then the limited one, once
    }

    [Fact]
    public void AClosedThreadsCoreAndTheUndoGiveEverythingBack()
    {
        if (TooSmall) return;
        Run(2, 0.9);
        var core = Core(0);
        _game = _game with { Threads = _game.Threads.Skip(1).ToList() };                             // the thread ended
        Run(5);
        Assert.Equal(Topo.AllMask & ~core, GameSets);
        Run(12);
        Assert.Equal(0UL, GameSets);
        Run(2, 0.9);
        Assert.NotEqual(0UL, Core(0));
        _director.Stop(_state);
        Assert.Equal((0UL, 0UL), (GameSets, Core(0)));
        Run(2, 0.9);                                                                                 // directed again from the start
        Assert.NotEqual(0UL, GameSets);
    }

    [Fact]
    public void ACrashWithACoreGivenIsUndoneFromTheJournal()
    {
        if (TooSmall) return;
        Run(2, 0.9);
        Assert.NotEqual(0UL, Core(0));
        var saved = JsonSerializer.Deserialize(_journal, GovernorJson.Default.GamemodeSystemState)!;
        ThreadDirector.Restore(saved);                                                               // what the next start does; the director itself is gone
        Assert.Equal((0UL, 0UL), (GameSets, Core(0)));
    }

    [Fact]
    public void TheCompositorsCoreStaysKeptWhateverTheThreadsDo()
    {
        if (ThreadDirector.CompositorCoreProblem(Topo, Topo.Cpus.Count) != CompositorRefusal.None) return; // six cores: this PC, not CI
        _director.Stop(_state);
        _settings.CompositorCore = true;
        Tick();
        var kept = Topo.AllMask & ~GameSets;
        Assert.Equal(1, System.Numerics.BitOperations.PopCount(kept));
        Run(2, 0.9);
        Assert.Equal(Topo.AllMask & ~kept & ~Core(0), GameSets);
        Run(30);
        Assert.Equal(Topo.AllMask & ~kept, GameSets);
    }

    [Fact]
    public void OtherProgramsLeaveOnlyTheCoresReallyGiven()
    {
        if (TooSmall) return;
        _settings.MoveBackground = true;
        var other = Process.Start(new ProcessStartInfo("ping.exe", "-n 300 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        _others.Add(other);
        _background.Add(Snapshot.Take().Single(p => p.Pid == other.Id));
        Run(3, 0.1);
        Assert.Equal(0UL, Sets(other));
        Run(3, 0.9);
        Assert.Equal(Topo.AllMask & ~Core(0), Sets(other));
        Run(30);
        Assert.Equal(0UL, Sets(other));
        Assert.DoesNotContain(_state.Placed, p => p.Pid == other.Id);
    }

    [Fact]
    public void AFarBusierThreadTakesTheCoreAfterFiveSecondsAndNotAgainForTen()
    {
        if (TooSmall) return;
        Run(4, 0.42);
        var core = Core(0);
        Assert.NotEqual(0UL, core);
        Run(10, 0.42, 0.7);                                                                          // busier, not twice as busy: waits
        Assert.Equal((core, 0UL), (Core(0), Core(1)));
        Run(1, 0.42, 0.99);
        Run(1, 0.42, 0.1);                                                                           // a dip starts over
        Run(5, 0.42, 1.0);
        Assert.Equal(core, Core(0));
        for (var s = 0; Core(1) == 0 && s < 4; s++) Run(1, 0.42, 1.0);
        Assert.Equal((0UL, core), (Core(0), Core(1)));
        Assert.Equal(Topo.AllMask & ~core, GameSets);
        // the other way round at once: five seconds of it are over by the eighth, but the core stays until ten after the last change
        Run(9, 1.0, 0.21);
        Assert.Equal((0UL, core), (Core(0), Core(1)));
        Run(1, 1.0, 0.21);
        Assert.Equal((core, 0UL), (Core(0), Core(1)));
    }

    [Fact]
    public void ARefusedNewcomerLeavesTheCoreWhereItIs()
    {
        if (TooSmall) return;
        Run(4, 0.42);
        var core = Core(0);
        _refuse = true;
        Run(15, 0.42, 1.0);
        Assert.Equal((core, 0UL), (Core(0), Core(1)));
        Assert.Single(_state.Isolated);
    }

    [Fact]
    public void TheWaitForSomeonesCoreIsCountedPerThread()
    {
        var over = new Dictionary<int, long>();
        List<int> At(long ms, double weakest, long? swapped, params (int, double)[] waiting) => ThreadDirector.Outgrown(over, waiting, weakest, swapped, ms);
        Assert.Empty(At(0, 0.3, null, (1, 0.6), (2, 0.59)));                                         // twice as busy counts, just under doesn't
        Assert.Empty(At(4_999, 0.3, null, (1, 0.6), (2, 0.9)));
        Assert.Equal(new[] { 1 }, At(5_000, 0.3, null, (1, 0.6), (2, 0.9)));
        Assert.Empty(At(9_999, 0.3, 0, (1, 0.6), (2, 0.9)));                                         // a core changed hands under 10 s ago
        Assert.Equal(new[] { 2, 1 }, At(10_000, 0.3, 0, (2, 0.9), (1, 0.6)));
    }

    [Fact]
    public void OnlyTheThreadsThatMayGetACoreAreOpened()
    {
        Run(60, 0.005, 0.005, 0.005, 0.005);
        Assert.Empty(_opened);                                                                       // a minute of a calm game: none
        Run(60, 0.3, 0.2, 0.1, 0.05);
        Assert.Equal(4, _opened.Count);                                                              // once each, for the name the page shows
        Assert.Equal(new[] { "Render", "Main", "Audio", "Worker 1" }, _director.Snapshot(_state).Threads.Select(t => t.Name));
        if (TooSmall) return;
        _opened.Clear();
        Run(60, 0.9, 0.7, 0.1, 0.8);
        Assert.Equal(2, _opened.Count(o => o.Tid == _game.Threads[0].Tid));                          // looked at, then changed
        Assert.InRange(_opened.Count(o => o.Tid == _game.Threads[3].Tid), 0, 3);
        Assert.DoesNotContain(_opened, o => o.Tid == _game.Threads[1].Tid || o.Tid == _game.Threads[2].Tid); // waiting for a core, or calm
    }

    [Fact]
    public void AWorkerIsLeftAloneAndLookedAtAgainOnlyEveryHalfMinute()
    {
        if (TooSmall) return;
        Run(60, 0.0, 0.0, 0.0, 0.9);
        Assert.Empty(_state.Isolated);
        Assert.InRange(_opened.Count, 2, 4);
        Assert.Contains("worker", _director.Snapshot(_state).Threads[0].Decision, StringComparison.OrdinalIgnoreCase);
        Run(2, 0.8, 0.0, 0.0, 0.9);                                                                  // and it doesn't stand in another's way
        Assert.NotEqual(0UL, Core(0));
    }

    [Fact]
    public void TheLoadLeavesOutTheThreadsWithACoreOfTheirOwn()
    {
        // V-Cache CCD of 8 cores with SMT, one core given: 14 processors shared. The own thread at 100 % and the rest at 11.2.
        var used = new (int, double)[] { (1, 1.0), (2, 11.2) };
        Assert.Equal(0.8, ThreadDirector.SharedLoad(used, new HashSet<int> { 1 }, 0xFFFC), 3);
        // under 85 %: the game stays on the V-Cache. With the own thread counted (12.2 of 14 = 87 %) it would have left it.
        double hot = 0, cool = 0;
        var wide = false;
        for (var s = 0; s < 60; s++) wide = ThreadDirector.Widen(wide, ThreadDirector.SharedLoad(used, new HashSet<int> { 1 }, 0xFFFC), 1, ref hot, ref cool);
        Assert.False(wide);
        Assert.True(ThreadDirector.SharedLoad(used, new HashSet<int>(), 0xFFFC) >= ThreadDirector.WidenAt);
        // SMT off: the same with one processor per core (7 shared)
        Assert.Equal(0.8, ThreadDirector.SharedLoad(new[] { (1, 1.0), (2, 5.6) }, new HashSet<int> { 1 }, 0xFE), 3);
        Assert.Equal(1.0, ThreadDirector.SharedLoad(new[] { (2, 1.0) }, new HashSet<int>(), 0), 3); // never a division by zero
    }

    [Fact]
    public void TheGamesLoadIsWhatIsMeasuredOnItsSharedCores()
    {
        if (TooSmall) return;
        // the first half of this PC's cores as a V-Cache CCD, three at least (one to give, two shared): CI's four are three and one
        var half = Math.Max(3, Topo.Cpus.Count / 2);
        var x3d = new CpuTopology(Topo.Cpus.Select((c, i) => c with { Cache = i < half ? 0 : 1 }), new Dictionary<int, long> { [0] = 96L << 20, [1] = 32L << 20 });
        var vcache = x3d.VCacheMask!.Value;
        var director = new ThreadDirector(x3d) { SaveJournal = _ => { } };
        var state = new GamemodeSystemState();
        try
        {
            void Go() => director.Tick(state, _settings, new[] { _game }, _game, _ => false, (_, _) => false, null, _now);
            Go();
            Assert.Equal(vcache, GameSets);
            for (var s = 0; s < 30; s++)
            {
                _now += 1000;
                var rest = (half - 1) * 0.8 / 3; var busy = new[] { 1.0, rest, rest, rest };                                    // 80 % of what is shared; 87 % or more with the own one counted
                _game = _game with { Threads = _game.Threads.Select((t, i) => t with { CpuTime = t.CpuTime + (long)(busy[i] * 10_000_000), ContextSwitches = t.ContextSwitches + 1000 }).ToList() };
                Go();
            }
            var now = director.Snapshot(state);
            Assert.Single(state.Isolated);
            Assert.False(now.Widened);
            Assert.Equal(0, (GameSets & ~vcache) == 0 ? 0 : 1);
            Assert.InRange(now.Load, 0.79, 0.81);                                                        // over the shared processors only
        }
        finally { ThreadDirector.Restore(state); }
    }

    static CpuTopology Cores(int count, bool smt) => new(Enumerable.Range(0, smt ? count * 2 : count).Select(i => new LogicalCpu(i, (uint)(256 + i), smt ? i / 2 : i, 0)));

    [Theory]
    [InlineData(4, false, 1)]
    [InlineData(6, false, 1)]
    [InlineData(6, true, 1)]   // 12 processors, 6 cores
    [InlineData(8, false, 2)]
    [InlineData(8, true, 2)]
    public void AutomaticGoesByTheGamesPhysicalCores(int cores, bool smt, int threads)
    {
        var topo = Cores(cores, smt);
        Assert.Equal(threads, ThreadDirector.HeavyCount(0, topo, topo.AllMask));
        for (var n = 1; n <= 4; n++) Assert.Equal(n, ThreadDirector.HeavyCount(n, topo, topo.AllMask)); // a number chosen is kept
        Assert.Equal(threads, ThreadDirector.Reserve(topo, topo.AllMask, threads, null).Count);
    }

    [Fact]
    public void AutomaticCountsOnlyTheGamesOwnCores()
    {
        var hybrid = new CpuTopology(Enumerable.Range(0, 16).Select(i => new LogicalCpu(i, (uint)(256 + i), i, i < 6 ? 1 : 0)));
        Assert.Equal(1, ThreadDirector.HeavyCount(0, hybrid, ThreadDirector.GameCores(hybrid, 0)));   // 6 P-cores of 16
        var x3d = new CpuTopology(Enumerable.Range(0, 32).Select(i => new LogicalCpu(i, (uint)(256 + i), i / 2, 0, i < 16 ? 0 : 16)), new Dictionary<int, long> { [0] = 96L << 20, [16] = 32L << 20 });
        Assert.Equal(2, ThreadDirector.HeavyCount(0, x3d, ThreadDirector.GameCores(x3d, 0)));         // the 8 of the V-Cache CCD
    }

    [Fact]
    public void AutomaticIsTheDefaultAndASavedNumberStays()
    {
        Assert.Equal(0, new GovernorConfig().Active.System.HeavyThreads);
        var saved = JsonSerializer.Deserialize("""{ "Profiles": [ { "Name": "A", "System": { "ThreadDirector": true, "HeavyThreads": 2 } } ] }""", GovernorJson.Default.GovernorConfig)!;
        Assert.Equal(2, saved.Profiles.Single().System.HeavyThreads);
        var config = new GovernorConfig();
        config.Active.System.HeavyThreads = 5;
        Assert.NotEmpty(Validation.Problems(config, Topo));
        config.Active.System.HeavyThreads = -1;
        Assert.NotEmpty(Validation.Problems(config, Topo));
        config.Active.System.HeavyThreads = 0;
        Assert.Empty(Validation.Problems(config, Topo));
    }
}
