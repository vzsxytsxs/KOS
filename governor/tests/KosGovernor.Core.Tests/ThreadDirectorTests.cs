using System.Diagnostics;
using System.Text.Json;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

public class ThreadDirectorTests
{
    // Two CCDs of 4 cores with SMT (core = CPU / 2); CCD 0 has the V-Cache.
    static readonly CpuTopology X3d = new(Enumerable.Range(0, 16).Select(i => new LogicalCpu(i, (uint)(256 + i), i / 2, 0, i < 8 ? 0 : 8)),
        new Dictionary<int, long> { [0] = 96L << 20, [8] = 32L << 20 });
    // 6 P-cores and 6 E-cores, no SMT.
    static readonly CpuTopology Hybrid = new(Enumerable.Range(0, 12).Select(i => new LogicalCpu(i, (uint)(256 + i), i, i < 6 ? 1 : 0)));
    static readonly CpuTopology Plain = new(Enumerable.Range(0, 4).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0)));

    [Fact]
    public void GameCoresFollowTheProcessor()
    {
        Assert.Equal(0x00FFUL, ThreadDirector.GameCores(X3d, 0));
        Assert.Equal(0x3FUL, ThreadDirector.GameCores(Hybrid, 0));
        Assert.Equal(0xFUL, ThreadDirector.GameCores(Plain, 0));
        Assert.Equal(0xF0UL, ThreadDirector.GameCores(X3d, 0xF0)); // CPU sets the game already has win
    }

    [Fact]
    public void ReservesWholeCoresAwayFromInterrupts()
    {
        // Without a trace the core of CPU 0 comes last.
        Assert.Equal(new[] { 0x0CUL, 0x30UL }, ThreadDirector.Reserve(X3d, 0x00FF, 2, null));
        // The trace saw most interrupt work on CPUs 2 and 3 (core 1) and a little on CPU 0: cores 2 and 3.
        var irq = new Dictionary<int, double> { [0] = 1, [2] = 40, [3] = 5 };
        Assert.Equal(new[] { 0x30UL, 0xC0UL }, ThreadDirector.Reserve(X3d, 0x00FF, 2, irq));
        // At least two cores stay for the rest of the game.
        Assert.Equal(2, ThreadDirector.Reserve(X3d, 0x00FF, 4, null).Count);
        Assert.Empty(ThreadDirector.Reserve(Plain, 0x3, 1, null));
        // Windows' best-rated cores first among quiet ones (scheduling class), before CPU 0's rule and the index; real interrupt work still wins.
        var ranked = new CpuTopology(Enumerable.Range(0, 6).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0, 0, i is 3 or 5 ? 2 : 1)));
        Assert.Equal(new[] { 0x08UL, 0x20UL }, ThreadDirector.Reserve(ranked, 0x3F, 2, null));
        Assert.Equal(new[] { 0x20UL, 0x02UL }, ThreadDirector.Reserve(ranked, 0x3F, 2, new Dictionary<int, double> { [3] = 30 }));
        // Only whole cores among the game's CPUs: CPU 1 alone isn't one.
        Assert.DoesNotContain(0x2UL, ThreadDirector.Reserve(X3d, 0x00FE, 3, null));
    }

    [Fact]
    public void OtherProgramsGoWhereTheGameIsnt()
    {
        Assert.Equal(0xFF00UL, ThreadDirector.OthersMask(0xFFFF, 0x00FF, 0x0030)); // the other CCD
        Assert.Equal(0xFC0UL, ThreadDirector.OthersMask(0xFFF, 0x3F, 0x6));       // the E-cores
        Assert.Equal(0xBUL, ThreadDirector.OthersMask(0xF, 0xF, 0x4));            // one CCD: off the busiest threads' cores
    }

    [Fact]
    public void BusiestThreadsGetTheFreeCoresAndKeepThem()
    {
        var measured = new List<(int, double, ulong)> { (1, 0.9, 900), (2, 0.6, 1200), (3, 0.3, 300), (4, 0.5, 500) };
        var (release, add) = ThreadDirector.Choose<int>(measured, new HashSet<int>(), 2);
        Assert.Empty(release);
        Assert.Equal(new[] { 2, 1 }, add); // most cycles first, at least 40 % of a core
        // Thread 3 keeps its core at 30 % (over 20 %); thread 9 is gone: its core goes to the busiest newcomer.
        (release, add) = ThreadDirector.Choose<int>(measured, new HashSet<int> { 3, 9 }, 2);
        Assert.Equal(new[] { 9 }, release);
        Assert.Equal(new[] { 2 }, add);
    }

    [Fact]
    public void JournalSurvivesTheStateFile()
    {
        var state = new GamemodeSystemState();
        state.Isolated.Add(new DirectedThread { Pid = 10, Tid = 11, Create = 12, Mask = 0x30, Ideal = 4 });
        state.Placed.Add(new PlacedProcess { Pid = 20, Create = 21, Mask = 0xFF00, Previous = 0xF });
        state.LoweredRealtime.Add(new ThrottledProcess { Pid = 30, Create = 31 });
        state.LoweredThreads.Add(new DirectedThread { Pid = 40, Tid = 41, Create = 42 });
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(state, GovernorJson.Default.GamemodeSystemState), GovernorJson.Default.GamemodeSystemState)!;
        Assert.Equal((11, 0x30UL, 4), (back.Isolated.Single().Tid, back.Isolated.Single().Mask, back.Isolated.Single().Ideal));
        Assert.Equal((0xFF00UL, 0xFUL), (back.Placed.Single().Mask, back.Placed.Single().Previous));
        Assert.Equal(30, back.LoweredRealtime.Single().Pid);
        Assert.Equal(-1, back.LoweredThreads.Single().Ideal);
    }
    // Two equal CCDs of 4 cores without SMT; core 5 (CCD 1) is Windows' best-rated.
    static readonly CpuTopology Ranked = new(Enumerable.Range(0, 8).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0, i < 4 ? 0 : 4, i == 5 ? 3 : 1)),
        new Dictionary<int, long> { [0] = 32L << 20, [4] = 32L << 20 });

    [Fact]
    public void EqualCcdsGiveTheGameTheBestRatedOne()
    {
        Assert.Equal(0xF0UL, Ranked.BestRankedCcdMask);
        Assert.Equal(0xF0UL, ThreadDirector.GameCores(Ranked, 0));
        Assert.Null(X3d.BestRankedCcdMask);                       // the V-Cache CCD decides there
        var flat = new CpuTopology(Enumerable.Range(0, 8).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0, i < 4 ? 0 : 4)),
            new Dictionary<int, long> { [0] = 32L << 20, [4] = 32L << 20 });
        Assert.Equal(0xFFUL, ThreadDirector.GameCores(flat, 0)); // all rated the same: every core, as before
    }

    [Fact]
    public void InputCoresComeLastForTheBusiestThreads()
    {
        // CPU 2 ran the USB/input stack: its core is avoided even though the trace saw nothing else there.
        Assert.Equal(new[] { 0x08UL, 0x10UL }, ThreadDirector.Reserve(Plain6, 0x3F, 2, null, new HashSet<int> { 1, 2 }));
    }

    static readonly CpuTopology Plain6 = new(Enumerable.Range(0, 6).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0)));

    [Theory]
    [InlineData(0.9, 50.0, true)]     // busy and barely switching: spins
    [InlineData(0.9, 2000.0, false)]  // busy but waits a lot: real work
    [InlineData(0.3, 10.0, false)]    // not busy enough
    [InlineData(0.9, null, false)]    // first sample: unknown
    public void SpinnersAreBusyThreadsThatBarelySwitch(double busy, double? switches, bool spinner) =>
        Assert.Equal(spinner, ThreadDirector.IsSpinner(busy, switches));

    // ---- the core kept for the compositor (Phase 19 item 3) ----
    // One CCD of 8 cores without SMT; 2 P-cores and 8 E-cores.
    static readonly CpuTopology Plain8 = new(Enumerable.Range(0, 8).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0)));
    static readonly CpuTopology SmallHybrid = new(Enumerable.Range(0, 10).Select(i => new LogicalCpu(i, (uint)(256 + i), i, i < 2 ? 1 : 0)));

    [Fact]
    public void TheCompositorCoreFollowsTheTopology()
    {
        // two CCDs (X3D): the last core of the CCD without the V-Cache, outside the game's
        Assert.Equal(0xC000UL, ThreadDirector.CompositorCore(X3d, 0x00FF, ThreadDirector.Reserve(X3d, 0x00FF, 2, null)));
        // hybrid: the last P-core, taken out of the game's
        Assert.Equal(0x20UL, ThreadDirector.CompositorCore(Hybrid, 0x3F, ThreadDirector.Reserve(Hybrid, 0x3F, 2, null)));
        // one CCD: the last core not given to a busy thread
        Assert.Equal(0x80UL, ThreadDirector.CompositorCore(Plain8, 0xFF, ThreadDirector.Reserve(Plain8, 0xFF, 2, null)));
        Assert.Equal(0x20UL, ThreadDirector.CompositorCore(Plain8, 0xFF, new[] { 0x80UL, 0x40UL }));
        Assert.Equal(0x20UL, ThreadDirector.CompositorCore(Plain6, 0x3F, ThreadDirector.Reserve(Plain6, 0x3F, 2, null)));
        // a game on CPU sets of its own: the last core outside them
        Assert.Equal(0x80UL, ThreadDirector.CompositorCore(Plain8, 0x0F, ThreadDirector.Reserve(Plain8, 0x0F, 2, null)));
        // the game would keep fewer than three cores: none kept
        Assert.Equal(0UL, ThreadDirector.CompositorCore(SmallHybrid, 0x3, new List<ulong>()));
        Assert.Equal(0UL, ThreadDirector.CompositorCore(Plain8, 0x0F, ThreadDirector.Reserve(Plain8, 0x0F, 2, null)) & 0x0F);
    }

    [Fact]
    public void TheCompositorCoreNeedsSixCoresAndAtMost64Processors()
    {
        Assert.Equal(CompositorRefusal.TooFewCores, ThreadDirector.CompositorCoreProblem(Plain, 4));
        Assert.Equal(CompositorRefusal.TooFewCores, ThreadDirector.CompositorCoreProblem(new CpuTopology(Enumerable.Range(0, 10).Select(i => new LogicalCpu(i, (uint)(256 + i), i / 2, 0))), 10));
        Assert.Equal(CompositorRefusal.None, ThreadDirector.CompositorCoreProblem(Plain6, 6));
        Assert.Equal(CompositorRefusal.None, ThreadDirector.CompositorCoreProblem(X3d, 16));
        Assert.Equal(CompositorRefusal.TooManyProcessors, ThreadDirector.CompositorCoreProblem(X3d, 65));
    }

    [Fact]
    public void TheBusyThreadsAndOtherProgramsStayOffTheCompositorCore()
    {
        foreach (var (topo, game) in new[] { (X3d, 0x00FFUL), (Hybrid, 0x3FUL), (Plain8, 0xFFUL), (Plain6, 0x3FUL) })
        {
            var comp = ThreadDirector.CompositorCore(topo, game, ThreadDirector.Reserve(topo, game, 4, null));
            Assert.NotEqual(0UL, comp);
            var busy = ThreadDirector.Reserve(topo, game & ~comp, 4, null);
            Assert.All(busy, c => Assert.Equal(0UL, c & comp));
            Assert.True(topo.Cores.Count(c => c.All(l => ((game & ~comp & ~busy.Aggregate(0UL, (m, x) => m | x)) >> l.Index & 1) == 1)) >= 2); // two cores still for the rest of the game
        }
    }

    [Fact]
    public void TheCompositorCoreStaysKeptForTheGameWideOrNotAndForOtherPrograms()
    {
        // X3D: the game on CCD 0 minus two busy cores; wide = every core but those and the compositor's
        Assert.Equal(0x00CFUL, ThreadDirector.GameMask(0xFFFF, 0x00FF, 0x0030, 0xC000));
        Assert.Equal(0x3FCFUL, ThreadDirector.GameMask(0xFFFF, 0xFFFF, 0x0030, 0xC000));
        // one CCD: the compositor's core inside the game's is taken out too
        Assert.Equal(0x79UL, ThreadDirector.GameMask(0xFF, 0xFF, 0x06, 0x80));
        // other programs: the other CCD without the compositor's core; on one CCD off the busy and the compositor's cores
        Assert.Equal(0x3F00UL, ThreadDirector.OthersMask(0xFFFF, 0x00FF, 0x0030, 0xC000));
        Assert.Equal(0x79UL, ThreadDirector.OthersMask(0xFF, 0xFF, 0x06, 0x80));
        Assert.Equal(0xFC0UL, ThreadDirector.OthersMask(0xFFF, 0x1F, 0x6, 0x20)); // hybrid: the E-cores
    }

    [Fact]
    public void OnlyWindowsOwnCompositorIsPlaced()
    {
        Assert.True(ThreadDirector.IsWindowsCompositor(Path.Combine(Environment.SystemDirectory, "dwm.exe")));
        Assert.True(ThreadDirector.IsWindowsCompositor(Path.Combine(Environment.SystemDirectory, "DWM.EXE")));
        Assert.False(ThreadDirector.IsWindowsCompositor(@"C:\Users\Public\dwm.exe"));
        Assert.False(ThreadDirector.IsWindowsCompositor(Path.Combine(Environment.SystemDirectory, "dwm.exe.bak")));
        Assert.False(ThreadDirector.IsWindowsCompositor(null));
    }

    static Process Sleeper() => Process.Start(new ProcessStartInfo("ping.exe", "-n 120 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
    static ProcessEntry Entry(Process p) => KosGovernor.Core.Snapshot.Take().Single(e => e.Pid == p.Id);

    [Fact]
    public void NowShowsTheCompositorCoreAndAFakeCompositorIsLeftAlone()
    {
        using var game = Sleeper();
        using var fake = Sleeper();
        try
        {
            var director = new ThreadDirector(X3d);
            var state = new GamemodeSystemState();
            var s = new GamemodeSystemSettings { ThreadDirector = true, CompositorCore = true, MoveBackground = false, NormalizePriorities = false };
            var g = Entry(game);
            var dwm = Entry(fake) with { Name = "dwm.exe" }; // same session, not System32\dwm.exe
            director.Tick(state, s, new[] { g, dwm }, g, _ => false, (_, _) => false, null, 0);
            var now = director.Snapshot(state);
            Assert.Equal(new[] { 14, 15 }, now.Cores.Where(c => c.Role == "Compositor").Select(c => c.Cpu));
            Assert.DoesNotContain(now.Cores, c => c.Role == "Game" && c.Cpu >= 8);
            Assert.DoesNotContain(state.Placed, p => p.Pid == fake.Id);
            using var h = ProcessControl.Open(fake.Id, Native.ProcessQueryLimited);
            Assert.Equal(0UL, ProcessControl.ReadCpuSets(h!, CpuTopology.Current));
            // off: no core kept
            var off = new ThreadDirector(X3d);
            off.Tick(new GamemodeSystemState(), new GamemodeSystemSettings { ThreadDirector = true, MoveBackground = false, NormalizePriorities = false },
                new[] { g }, g, _ => false, (_, _) => false, null, 0);
            Assert.DoesNotContain(off.Snapshot(null).Cores, c => c.Role == "Compositor");
        }
        finally { game.Kill(); fake.Kill(); }
    }

    [Fact]
    public void TheCompositorIsPlacedOncePerStartAndOnlyWithoutCpuSetsOfItsOwn()
    {
        var topo = CpuTopology.Current;
        // a PC the option refuses (fewer than 6 cores: CI's runner): the same start must leave the compositor alone
        var refused = ThreadDirector.CompositorCoreProblem(topo, (int)Native.GetActiveProcessorCount(0xFFFF)) != CompositorRefusal.None;
        using var game = Sleeper();
        using var dwm1 = Sleeper();
        using var dwm2 = Sleeper();
        using var dwm3 = Sleeper();
        try
        {
            var director = new ThreadDirector(topo) { CompositorImage = _ => true }; // stand-ins for Windows' dwm.exe: the host's is never touched
            var state = new GamemodeSystemState();
            var s = new GamemodeSystemSettings { ThreadDirector = true, CompositorCore = true, MoveBackground = false, NormalizePriorities = false };
            var g = Entry(game);
            ProcessEntry Dwm(Process p) => Entry(p) with { Name = "dwm.exe" };
            ulong Sets(Process p) { using var h = ProcessControl.Open(p.Id, Native.ProcessQueryLimited)!; return ProcessControl.ReadCpuSets(h, topo) ?? 99; }

            director.Tick(state, s, new[] { g, Dwm(dwm1) }, g, _ => false, (_, _) => false, null, 0);
            var kept = director.Snapshot(state).Cores.Where(c => c.Role == "Compositor").Aggregate(0UL, (m, c) => m | 1UL << c.Cpu);
            if (refused)
            {
                Assert.Equal(0UL, kept);
                Assert.Equal(0UL, Sets(dwm1));
                Assert.DoesNotContain(state.Placed, p => p.Pid == dwm1.Id);
                return; // the placing itself needs 6 cores: proved on the development PC, not on CI
            }
            Assert.NotEqual(0UL, kept);
            Assert.Equal(kept, Sets(dwm1));
            Assert.Contains(state.Placed, p => p.Pid == dwm1.Id && p.Previous == 0);
            ThreadDirector.Restore(state);                                      // put back: no CPU sets again
            Assert.Equal(0UL, Sets(dwm1));
            director.Tick(state, s, new[] { g, Dwm(dwm1) }, g, _ => false, (_, _) => false, null, 1);
            Assert.Equal(0UL, Sets(dwm1));                                      // once per start: the same dwm isn't placed again

            director.Tick(state, s, new[] { g, Dwm(dwm2) }, g, _ => false, (_, _) => false, null, 2);
            Assert.Equal(kept, Sets(dwm2));                                     // a restarted compositor is placed again

            using (var h3 = ProcessControl.Open(dwm3.Id, Native.ProcessQueryLimited | Native.ProcessSetLimited)!)
            {
                var ids = topo.CpuSetIds(1UL << topo.Cpus[0].Index);
                Assert.True(Native.SetProcessDefaultCpuSets(h3, ids, (uint)ids.Length));
            }
            director.Tick(state, s, new[] { g, Dwm(dwm3) }, g, _ => false, (_, _) => false, null, 3);
            Assert.Equal(1UL << topo.Cpus[0].Index, Sets(dwm3));                // CPU sets of its own (a rule's): left as it is
            Assert.DoesNotContain(state.Placed, p => p.Pid == dwm3.Id);
            ThreadDirector.Restore(state);
        }
        finally { game.Kill(); dwm1.Kill(); dwm2.Kill(); dwm3.Kill(); }
    }

    [Fact]
    public void ThePlacedCompositorGetsBackWhatItHadOnlyWhileStillAsLeft()
    {
        var topo = CpuTopology.Current;
        var first = 1UL << topo.Cpus[0].Index;
        var last = 1UL << topo.Cpus[^1].Index;
        using var p = Sleeper();
        try
        {
            var e = Entry(p);
            using var h = ProcessControl.Open(p.Id, Native.ProcessQueryLimited | Native.ProcessSetLimited)!;
            void Set(ulong mask) { var ids = topo.CpuSetIds(mask); Assert.True(Native.SetProcessDefaultCpuSets(h, ids, (uint)ids.Length)); }
            // as the director left it: back to no CPU sets
            Set(last);
            var state = new GamemodeSystemState();
            state.Placed.Add(new PlacedProcess { Pid = p.Id, Create = e.CreateTime, Mask = last, Previous = 0 });
            ThreadDirector.Restore(state);
            Assert.Equal(0UL, ProcessControl.ReadCpuSets(h, topo));
            Assert.Empty(state.Placed);
            // changed since by something else: left as it is
            Set(first | last);
            state.Placed.Add(new PlacedProcess { Pid = p.Id, Create = e.CreateTime, Mask = last, Previous = 0 });
            ThreadDirector.Restore(state);
            Assert.Equal(first | last, ProcessControl.ReadCpuSets(h, topo));
        }
        finally { p.Kill(); }
    }

    [Fact]
    public void TheGameWidensAfterTenBusySecondsAndNarrowsAfterThirtyCalmOnes()
    {
        double hot = 0, cool = 0;
        var wide = false;
        for (var s = 0; s < 9; s++) wide = ThreadDirector.Widen(wide, 0.9, 1, ref hot, ref cool);
        Assert.False(wide);
        wide = ThreadDirector.Widen(wide, 0.5, 1, ref hot, ref cool);    // a dip starts over
        for (var s = 0; s < 10; s++) wide = ThreadDirector.Widen(wide, 0.9, 1, ref hot, ref cool);
        Assert.True(wide);
        for (var s = 0; s < 29; s++) wide = ThreadDirector.Widen(wide, 0.4, 1, ref hot, ref cool);
        Assert.True(wide);
        wide = ThreadDirector.Widen(wide, 0.4, 1, ref hot, ref cool);
        Assert.False(wide);
    }
}
