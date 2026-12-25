using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// What gamemode changes in the programs behind the game: who is left alone, who comes to the front, the journal. The disk and memory priority is changed for real,
/// on a process these tests start (a waiting ping); the front window, the paths and the journal's file are handed in.
/// </summary>
[Collection("ConfigStore.Root")] // the sweep logs, and the log folder follows ConfigStore.Root
public sealed class BackgroundSweepTests : IDisposable
{
    readonly List<Process> _started = new();
    public void Dispose() { foreach (var p in _started) using (p) { try { p.Kill(); } catch (InvalidOperationException) { /* already closed */ } p.WaitForExit(5000); } try { Directory.Delete(_folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup: left to Windows */ } }

    static ProcessEntry P(int pid, string name, long create = 100, int parent = 1) => new(pid, parent, name, create, 8, 0, 1, 0, Array.Empty<ThreadEntry>());

    // ---------- who ----------

    sealed class Fake
    {
        public int Front;
        public readonly Dictionary<int, string?> Paths = new();
        public readonly List<string> Calls = new();
        public readonly GamemodeSystemState State = new();
        public readonly BackgroundSweep<LoweredProcess> Sweep;
        public Fake() => Sweep = new("test", s => s.LoweredDiskMemory, (p, inherited) => { if (inherited) Calls.Add("inherited " + p.Pid); return new LoweredProcess { Pid = p.Pid, Create = p.CreateTime, Io = true }; },
            c => { Calls.Add("on " + c.Pid); return true; }, c => { Calls.Add("off " + c.Pid); return true; })
        { Front = () => Front, ImagePath = pid => Paths.TryGetValue(pid, out var p) ? p : @"D:\Apps\app.exe", Save = _ => Calls.Add("save") };
        public void Tick(params ProcessEntry[] open) => Sweep.Tick(State, open, p => p.Name switch { "refused.exe" => Behind.Never, "alone.exe" => Behind.LeftAlone, _ => Behind.Changed });
        public int[] Changed => State.LoweredDiskMemory.Select(c => c.Pid).ToArray();
    }

    [Theory]
    [InlineData("app.exe", @"D:\Apps\app.exe", true)]
    [InlineData("refused.exe", @"D:\Apps\refused.exe", false)]        // the engine's own list: games, rules, other sessions
    [InlineData("EasyAntiCheat_EOS.exe", @"D:\Apps\e.exe", false)]     // anti-cheats, wherever they are
    [InlineData("BEService.exe", @"D:\Apps\e.exe", false)]
    [InlineData("vgc.exe", @"D:\Apps\e.exe", false)]
    [InlineData("Discord.exe", @"D:\Apps\d.exe", false)]               // voice and capture
    [InlineData("obs64.exe", @"D:\Apps\o.exe", false)]
    [InlineData("AttackShark.exe", @"D:\Apps\a.exe", false)]           // a peripheral maker's app
    [InlineData("TP3Helper.exe", @"D:\Apps\e.exe", false)]
    [InlineData("BlackCipher64.aes", @"D:\Apps\e.exe", false)]
    [InlineData("BlackCall64.aes", @"D:\Apps\e.exe", false)]
    [InlineData("alone.exe", @"D:\Apps\a.exe", false)]
    [InlineData("steam.exe", @"D:\Steam\steam.exe", false)]            // what opens games: a game gets its opener's priority
    [InlineData("steamwebhelper.exe", @"D:\Steam\bin\w.exe", false)]
    [InlineData("RiotClientServices.exe", @"D:\Riot\r.exe", false)]
    [InlineData("EpicGamesLauncher.exe", @"D:\Epic\e.exe", false)]
    [InlineData("KosStart.exe", @"C:\Program Files\KOS\engine\KosStart.exe", false)]
    [InlineData("KosReplay.exe", @"C:\Program Files\KOS\engine\KosReplay.exe", false)]
    [InlineData("app.exe", @"C:\Windows\System32\app.exe", false)]     // Windows' own
    [InlineData("app.exe", null, false)]                              // a path that can't be read
    public void EveryExceptionIsLeftAlone(string name, string? path, bool changed)
    {
        var f = new Fake();
        f.Paths[10] = path;
        f.Tick(P(10, name));
        Assert.Equal(changed ? [10] : [], f.Changed);
    }

    [Fact]
    public void WindowsOwnProcessesAndThisOneAreLeftAlone()
    {
        var f = new Fake();
        f.Tick(P(0, "Idle"), P(4, "System"), P(Environment.ProcessId, "me.exe"));
        Assert.Empty(f.Calls);
    }

    [Fact]
    public void TheProgramInFrontIsLeftAloneAndOneThatComesToTheFrontIsPutBackAndStays()
    {
        var f = new Fake { Front = 10 };
        ProcessEntry[] open = [P(10, "game.exe"), P(20, "browser.exe"), P(21, "browser.exe"), P(30, "other.exe")];
        f.Tick(open);
        Assert.Equal([20, 21, 30], f.Changed);
        f.Calls.Clear();
        f.Front = 21; // the browser, with its other process
        f.Tick(open);
        Assert.Equal(["off 20", "off 21", "save"], f.Calls.Where(c => !c.StartsWith("inherited")));
        Assert.Equal([30], f.Changed);
        f.Front = 10;
        f.Tick(open);
        Assert.Equal([30], f.Changed); // back behind the game: not again
    }

    [Fact]
    public void EachProgramIsDecidedOnceJournaledBeforeItChangesAndForgottenWhenItCloses()
    {
        var f = new Fake();
        f.Tick(P(10, "app.exe"));
        Assert.Equal(["save", "on 10"], f.Calls);
        f.Tick(P(10, "app.exe"));
        Assert.Equal(2, f.Calls.Count);
        f.Tick(P(10, "app.exe", create: 200)); // the pid is another program now
        Assert.Equal(200, f.State.LoweredDiskMemory.Single().Create);
        f.Tick();
        Assert.Empty(f.Changed);
        f.Tick(P(10, "app.exe"));
        f.Sweep.Stop(f.State);
        Assert.Empty(f.Changed);
        Assert.Contains("off 10", f.Calls);
        f.Tick(P(10, "app.exe")); // turned on again: a new start
        Assert.Equal([10], f.Changed);
    }

    [Fact]
    public void WhatAChangedProgramOpenedGivesBackWhatItInheritedAndAGameIsNeverTouched()
    {
        var f = new Fake();
        f.Tick(P(10, "shell.exe", 100));
        f.Calls.Clear();
        ProcessEntry[] open = [P(10, "shell.exe", 100), P(11, "child.exe", 200, 10), P(12, "alone.exe", 200, 10), P(13, "refused.exe", 200, 10), P(14, "BEService.exe", 200, 10), P(15, "obs64.exe", 200, 10), P(16, "other.exe", 200)];
        f.Tick(open);
        // changed like any other, but as inherited; left alone: only given back; a game or an anti-cheat: not even looked at
        Assert.Equal(["inherited 11", "inherited 12", "off 12", "inherited 15", "off 15", "save", "on 11", "on 16"], f.Calls);
        Assert.Equal([10, 11, 16], f.Changed.Order());
        f.Calls.Clear();
        f.Tick([.. open[1..], P(20, "obs64.exe", 300, 12)]); // the one that opened them closed; one it had opened, through another
        Assert.Contains("off 20", f.Calls);
        f.Calls.Clear();
        f.Tick([.. open[1..], P(20, "obs64.exe", 300, 12), P(21, "obs64.exe", 50, 11)]); // older than its "parent": that pid was another program's
        Assert.DoesNotContain("inherited 21", f.Calls);
    }

    [Fact]
    public void ALauncherFoundOutLaterIsPutBackAndAUsedAgainPidIsNoOpener()
    {
        var f = new Fake();
        var launcher = P(10, "unknown.exe", 100);
        f.Tick(launcher);
        Assert.Equal([10], f.Changed);
        f.Calls.Clear();
        f.Sweep.Tick(f.State, [launcher, P(11, "refused.exe", 200, 10)], p => p.Pid == 10 ? Behind.LeftAlone : Behind.Never); // it opened a game
        Assert.Equal(["off 10", "save"], f.Calls);
        Assert.Empty(f.Changed);

        f = new Fake();
        f.Tick(P(10, "shell.exe", 100));
        f.Calls.Clear();
        f.Tick(P(10, "obs32.exe", 300), P(11, "obs64.exe", 400, 10)); // the shell closed and its pid is another program's
        Assert.DoesNotContain("inherited 11", f.Calls);
    }

    [Fact]
    public void WhatAnUntouchedProgramOpenedGivesBackWhatItInheritedThroughIt()
    {
        var f = new Fake();
        f.Tick(P(10, "shell.exe", 100));
        f.Tick(P(10, "shell.exe", 100), P(11, "refused.exe", 200, 10), P(12, "obs64.exe", 300, 11));
        Assert.Contains("off 12", f.Calls);
        Assert.DoesNotContain("off 11", f.Calls);
    }

    [Fact]
    public void AProgramThatGetsARuleIsPutBackBeforeTheRuleApplies()
    {
        var f = new Fake();
        ProcessEntry[] open = [P(10, "a.exe"), P(11, "b.exe")];
        f.Tick(open);
        f.Calls.Clear();
        f.Sweep.Leave(f.State, open, n => n == "a.exe");
        Assert.Equal(["off 10", "save"], f.Calls);
        Assert.Equal([11], f.Changed);
        f.Sweep.Leave(f.State, open, n => n == "a.exe");
        Assert.Equal(2, f.Calls.Count);
    }

    [Fact]
    public void TheEngineKeepsGamesTheirFoldersAndTheirOpenersOut()
    {
        var session = Process.GetCurrentProcess().SessionId;
        ProcessEntry S(int pid, string name, long create, int parent = 1, int priority = 8, int? s = null) => new(pid, parent, name, create, priority, 0, s ?? session, 0, Array.Empty<ThreadEntry>());
        var library = new GameLibraryHost(() => new GovernorConfig(), save: _ => true);
        library.Use(new GameLibraryFile { Games = [new LibraryGame { Id = "steam:1", Launcher = "Steam", Name = "G", Folder = @"D:\Lib\G", Programs = ["kostestgame"] }] });
        var engine = new Engine { SystemEffects = false, Library = library };
        engine.Use(new GovernorConfig { Profiles = [new Profile { Rules = [new ProcessRule { Exe = "kostestruled.exe", Io = IoPriority.Low }] }], AutoGamemode = new() { Games = [new GameEntry("kostestgame", "G", false)] } });
        ProcessEntry[] open = [S(5, "opener.exe", 10), S(10, "kostestgame.exe", 20, 5), S(11, "child.exe", 30, 10), S(12, "grandchild.exe", 40, 11), S(13, "inside.exe", 40), S(14, "kostestruled.exe", 40),
            S(15, "high.exe", 40, priority: 13), S(16, "elsewhere.exe", 40, s: session + 1), S(17, "plain.exe", 40)];
        var kind = engine.Behindable(open, pid => pid == 13 ? @"D:\Lib\G\tools\inside.exe" : @"D:\Apps\x.exe");
        Assert.Equal([Behind.LeftAlone, Behind.Never, Behind.Never, Behind.Never, Behind.Never, Behind.Never, Behind.LeftAlone, Behind.Never, Behind.Changed], open.Select(kind));
    }

    [Fact]
    public void WhatTheGameOpenedAtAnyDepthIsTheGamesButItsLauncherIsNot()
    {
        ProcessEntry[] open = [P(5, "launcher.exe", 10), P(10, "game.exe", 20, 5), P(11, "child.exe", 30, 10), P(12, "grandchild.exe", 40, 11), P(13, "other.exe", 40, 5)];
        Assert.Equal([10, 11, 12], Engine.GameTree(open, n => n == "game.exe", launchers: false).Order());
        Assert.Equal([5, 10, 11, 12], Engine.GameTree(open, n => n == "game.exe").Order());
    }

    // ---------- the priorities, for real ----------

    /// <summary>Whoever runs the tests may be Low itself, and hands that on.</summary>
    static void Normally(int pid) => Assert.Empty(ProcessControl.Apply(pid, new ProcessRule { Exe = "x", Io = IoPriority.Normal, Memory = MemoryPriority.Normal }, [], CpuTopology.Current));

    ProcessEntry Waiting()
    {
        var p = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        _started.Add(p);
        Normally(p.Id);
        return P(p.Id, "kostestping.exe", p.StartTime.ToUniversalTime().ToFileTimeUtc());
    }

    static (IoPriority?, MemoryPriority?) Read(ProcessEntry p) { var d = ProcessControl.Read(p.Pid, false, CpuTopology.Current); return (d.Io, d.Memory); }
    static readonly (IoPriority?, MemoryPriority?) Normal = (IoPriority.Normal, MemoryPriority.Normal), Low = (IoPriority.Low, MemoryPriority.Low);

    static BackgroundSweep<LoweredProcess> Real(Action<GamemodeSystemState>? save = null, Func<int>? front = null) =>
        BackgroundChanges.DiskAndMemory(front ?? (() => 0), save ?? (_ => { }), _ => @"D:\Apps\ping.exe");

    [Fact]
    public void ThePrioritiesGoLowAndComeBack()
    {
        var p = Waiting();
        Assert.Equal(Normal, Read(p));
        var state = new GamemodeSystemState();
        var front = 0;
        (IoPriority?, MemoryPriority?)? atSave = null;
        var sweep = Real(_ => atSave ??= Read(p), () => front);
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Normal, atSave); // journaled first
        Assert.Equal(Low, Read(p));
        front = p.Pid;
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Normal, Read(p));
        Assert.Empty(state.LoweredDiskMemory);
    }

    [Fact]
    public void AChildIsBornWithItsOpenersPrioritiesAndIsPutRight()
    {
        // cmd opens a second program after the first: by then cmd is Low, and Windows hands that on. (Not ping: UserLaunchTests looks at every ping under this process.)
        var signal = $"KosTest{Environment.ProcessId}";
        var cmd = Process.Start(new ProcessStartInfo("cmd.exe", $"/c waitfor /t 2 {signal}a >nul 2>nul & waitfor /t 60 {signal}b >nul 2>nul") { CreateNoWindow = true })!;
        _started.Add(cmd);
        Normally(cmd.Id);
        var parent = P(cmd.Id, "kostestshell.exe", cmd.StartTime.ToUniversalTime().ToFileTimeUtc());
        var (state, sweep) = (new GamemodeSystemState(), Real());
        sweep.Tick(state, [parent], _ => Behind.Changed);
        Assert.Equal(Low, Read(parent));
        ProcessEntry? child = null;
        for (var i = 0; i < 100 && child is null; i++)
        {
            Thread.Sleep(100);
            child = Snapshot.Take().FirstOrDefault(p => p.ParentPid == cmd.Id && p.Name.Equals("waitfor.exe", StringComparison.OrdinalIgnoreCase) && p.CreateTime > parent.CreateTime + 15_000_000);
        }
        Assert.NotNull(child);
        _started.Add(Process.GetProcessById(child!.Pid));
        Assert.Equal(Low, Read(child)); // inherited: what this test is about
        sweep.Tick(state, [parent, child], p => p.Pid == child.Pid ? Behind.Never : Behind.Changed);
        Assert.Equal(Low, Read(child)); // a game: not touched
        sweep.Stop(state);
        sweep.Tick(state, [parent], _ => Behind.Changed);
        sweep.Tick(state, [parent, child], p => p.Pid == child.Pid ? Behind.LeftAlone : Behind.Changed);
        Assert.Equal(Normal, Read(child)); // left alone: gives back what it was born with
        Assert.Equal(Low, Read(parent));
        sweep.Stop(state);
        Assert.Equal(Normal, Read(parent));
    }

    [Fact]
    public void AfterACrashTheJournalAloneBringsThemBack()
    {
        var p = Waiting();
        var state = new GamemodeSystemState();
        string? file = null;
        Real(s => file = JsonSerializer.Serialize(s, GovernorJson.Default.GamemodeSystemState)).Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Low, Read(p));
        var read = JsonSerializer.Deserialize(file!, GovernorJson.Default.GamemodeSystemState)!; // what the next engine finds
        Assert.Equal(1, BackgroundChanges.DiskAndMemory().Undo(read));
        Assert.Equal(Normal, Read(p));
    }

    [Fact]
    public void AValueTheProgramChoseOrTheUserChangedMeanwhileStays()
    {
        var p = Waiting();
        void Set(IoPriority io) => Assert.Empty(ProcessControl.Apply(p.Pid, new ProcessRule { Exe = "x", Io = io }, [], CpuTopology.Current));
        Set(IoPriority.VeryLow); // its own choice, before gamemode
        var state = new GamemodeSystemState();
        var sweep = Real();
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Low), Read(p));
        sweep.Stop(state);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Normal), Read(p));

        Set(IoPriority.Low); // its own choice is the very value gamemode uses: still its own afterwards
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Low, Read(p));
        sweep.Stop(state);
        Assert.Equal((IoPriority.Low, MemoryPriority.Normal), Read(p));

        Set(IoPriority.Normal);
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Low, Read(p));
        Set(IoPriority.VeryLow); // changed during the game
        sweep.Stop(state);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Normal), Read(p));
    }

    // ---------- off the game's cores ----------

    static readonly CpuTopology X3d = new(Enumerable.Range(0, 16).Select(i => new LogicalCpu(i, (uint)(256 + i), i / 2, 0, i < 8 ? 0 : 8)), new Dictionary<int, long> { [0] = 96L << 20, [8] = 32L << 20 });
    static readonly CpuTopology Hybrid = new(Enumerable.Range(0, 12).Select(i => new LogicalCpu(i, (uint)(256 + i), i, i < 6 ? 1 : 0)));
    static readonly CpuTopology Alike = new(Enumerable.Range(0, 6).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0)));

    [Fact]
    public void WhatIsLeftOverFollowsTheChosenCoresElseTheDirectorsOwnRule()
    {
        Assert.Equal(0xFF00UL, BackgroundChanges.LeftOver(X3d, null));   // the CCD without the V-Cache
        Assert.Equal(0xFC0UL, BackgroundChanges.LeftOver(Hybrid, null)); // the E-cores
        Assert.Equal(0UL, BackgroundChanges.LeftOver(Alike, null));      // nothing to spare
        Assert.Equal(0x01UL, BackgroundChanges.LeftOver(Alike, 0x3E));
        Assert.Equal(0xFFUL, BackgroundChanges.LeftOver(X3d, 0xFF00));   // the chosen ones win
        Assert.Equal(0UL, BackgroundChanges.LeftOver(Alike, 0x3F));
        Assert.Equal(0UL, BackgroundChanges.LeftOver(X3d, 0x5555));      // one thread of every core: no whole core is free
        Assert.Equal(0xFFF0UL, BackgroundChanges.LeftOver(X3d, 0x5));    // two cores, by one thread each
    }

    static ulong? Sets(ProcessEntry p) => ProcessControl.Read(p.Pid, false, CpuTopology.Current).CpuSets;

    [Fact]
    public void AProgramIsKeptOffTheGamesCoresAndGetsThemBack()
    {
        var topo = CpuTopology.Current;
        if (topo.Cpus.Count < 2) return; // nowhere to move it
        var p = Waiting();
        var target = topo.AllMask & (~topo.AllMask + 1); // one processor
        var (state, front) = (new GamemodeSystemState(), 0);
        ulong? atSave = null;
        string? file = null;
        var sweep = BackgroundChanges.OffGameCores(topo, () => target, () => front, s => { atSave ??= Sets(p); file = JsonSerializer.Serialize(s, GovernorJson.Default.GamemodeSystemState); }, _ => @"D:\Apps\ping.exe");
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(0UL, atSave); // journaled first
        Assert.Equal(target, Sets(p));
        // after a crash the journal alone brings it back
        Assert.Equal(1, BackgroundChanges.OffGameCores(topo, () => 0).Undo(JsonSerializer.Deserialize(file!, GovernorJson.Default.GamemodeSystemState)!));
        Assert.Equal(0UL, Sets(p));

        sweep.Stop(state);
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(target, Sets(p));
        front = p.Pid;
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(0UL, Sets(p)); // in front: every core again
    }

    [Fact]
    public void CoresTheProgramHasOrTheUserGaveItMeanwhileStay()
    {
        var topo = CpuTopology.Current;
        if (topo.Cpus.Count < 3) return;
        var p = Waiting();
        void Give(string spec) => Assert.Empty(ProcessControl.Apply(p.Pid, new ProcessRule { Exe = "x", CpuSets = spec }, [], topo));
        var state = new GamemodeSystemState();
        var sweep = BackgroundChanges.OffGameCores(topo, () => 1UL, () => 0, _ => { }, _ => @"D:\Apps\ping.exe");
        Give("1");
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Empty(state.KeptOff);
        Assert.Equal(2UL, Sets(p));
        Give("0"); // its own choice is the very one gamemode would make: still its own afterwards
        sweep.Stop(state);
        sweep.Tick(state, [p], _ => Behind.Changed);
        sweep.Stop(state);
        Assert.Equal(1UL, Sets(p));
        Give(CpuSpec.All);
        sweep.Stop(state);
        sweep.Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(1UL, Sets(p));
        Give("2"); // during the game
        sweep.Stop(state);
        Assert.Equal(4UL, Sets(p));
    }

    [Fact]
    public void AGameWithARuleIsWhereItsRuleSaysAndSeveralGamesAddUp()
    {
        var engine = new Engine { SystemEffects = false };
        engine.Use(new GovernorConfig
        {
            Profiles = [new Profile { Rules = [new ProcessRule { Exe = "kostestruled.exe", CpuSets = "1" }] }],
            AutoGamemode = new() { Games = [new GameEntry("kostestgame", "Game", false), new GameEntry("kostestruled", "Ruled", false)] },
        });
        var topo = CpuTopology.Current;
        ulong Core(int cpu) => topo.Cores.First(c => c.Any(l => l.Index == cpu)).Aggregate(0UL, (m, l) => m | 1UL << l.Index);
        ProcessEntry G(int pid, string name) => new(pid, 1, name, 100, 8, 0, Session, 0, Array.Empty<ThreadEntry>());
        var s = new GamemodeSystemSettings { MoveBackgroundAlone = true, GameCores = true, GameCoresSpec = "0" };
        Assert.Equal(topo.AllMask & ~Core(0), engine.LeftOver(s, [G(10, "kostestgame.exe")]));
        Assert.Equal(topo.AllMask & ~Core(1), engine.LeftOver(s, [G(11, "kostestruled.exe")])); // its rule, not Game cores
        Assert.Equal(topo.AllMask & ~Core(0) & ~Core(1), engine.LeftOver(s, [G(10, "kostestgame.exe"), G(11, "kostestruled.exe")]));
        var opened = G(12, "kostestgame.exe"); // by a launcher whose rule includes what it opens
        engine._tree[12] = (opened.CreateTime, new ProcessRule { Exe = "launcher.exe", CpuSets = "2", IncludeChildren = true });
        Assert.Equal(topo.AllMask & ~Core(2), engine.LeftOver(s, [opened]));
        engine._tree[12] = (opened.CreateTime + 1, new ProcessRule { Exe = "launcher.exe", CpuSets = "2" }); // another program's number, used again
        Assert.Equal(topo.AllMask & ~Core(0), engine.LeftOver(s, [opened]));
    }

    [Fact]
    public void WithTheDirectorOnEitherOptionMakesItMoveThem()
    {
        Assert.True(ThreadDirector.Moves(new() { MoveBackground = true })); // as before
        Assert.True(ThreadDirector.Moves(new() { MoveBackground = false, MoveBackgroundAlone = true }));
        Assert.False(ThreadDirector.Moves(new() { MoveBackground = false }));
        Assert.Contains("if (Moves(s)) changed |= Move(", File.ReadAllText(Path.Combine(Path.GetDirectoryName(Source())!, "..", "..", "src", "KosGovernor.Core", "Director", "ThreadDirector.cs")));
    }

    static readonly int Session = Process.GetCurrentProcess().SessionId;

    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(false, false, true, false)] // not turned on
    [InlineData(true, true, true, false)]   // the director does it
    [InlineData(true, false, false, false)] // no game open
    public void TheEngineKeepsThemOffOnlyWithoutTheDirectorAndWithAGameOpen(bool alone, bool director, bool game, bool kept)
    {
        var engine = new Engine { SystemEffects = false };
        engine.Use(new GovernorConfig { AutoGamemode = new() { Games = [new GameEntry("kostestgame", "Game", false)] } });
        List<ProcessEntry> open = game ? [new(10, 1, "kostestgame.exe", 100, 8, 0, Session, 0, Array.Empty<ThreadEntry>())] : [];
        var first = CpuTopology.Current.Cores.First(c => c.Any(l => l.Index == 0)).Aggregate(0UL, (m, l) => m | 1UL << l.Index); // the whole core
        var s = new GamemodeSystemSettings { MoveBackgroundAlone = alone, ThreadDirector = director, GameCores = true, GameCoresSpec = "0" };
        Assert.Equal(kept ? CpuTopology.Current.AllMask & ~first : 0UL, engine.LeftOver(s, open));
    }

    // ---------- the engine, with a real program behind a made-up game ----------

    readonly string _folder = Directory.CreateTempSubdirectory("kos-behind-").FullName;

    /// <summary>A program outside the Windows folder (Windows' own are left alone) that waits for its input.</summary>
    ProcessEntry Program_()
    {
        var exe = Path.Combine(_folder, "kostestbehind.exe");
        if (!File.Exists(exe)) File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
        var p = Process.Start(new ProcessStartInfo(exe, "/k") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })!;
        _started.Add(p);
        Normally(p.Id);
        return Entry(p.Id, "kostestbehind.exe", p.StartTime.ToUniversalTime().ToFileTimeUtc());
    }

    static ProcessEntry Entry(int pid, string name, long create = 100, int parent = 1) => new(pid, parent, name, create, 8, 0, Process.GetCurrentProcess().SessionId, 0, Array.Empty<ThreadEntry>());

    static string Source([System.Runtime.CompilerServices.CallerFilePath] string self = "") => self;

    static GovernorConfig Playing(Action<GamemodeSystemSettings> set, params ProcessRule[] rules)
    {
        var profile = new Profile { Rules = [.. rules] };
        set(profile.System);
        return new GovernorConfig { Profiles = [profile], AutoGamemode = new() { Games = [new GameEntry("kostestgame", "Game", false)] } };
    }

    [Fact]
    public void TheEngineChangesThemWhileTheOptionIsOnAndPutsThemBackWhenItGoesOff()
    {
        var p = Program_();
        List<ProcessEntry> open = [Entry(int.MaxValue - 3, "kostestgame.exe"), p];
        var engine = new Engine { SystemEffects = false, Gamemode = true, _system = new(), _snapshot = open };
        engine.Use(Playing(s => s.BackgroundLowDiskMemory = true));
        engine.Behind(open);
        Assert.Equal(Low, Read(p));
        Assert.NotNull(engine._front);
        engine.Use(Playing(s => s.BackgroundLowDiskMemory = false));
        engine.Behind(open);
        Assert.Equal(Normal, Read(p));
        Assert.Null(engine._front);
        Assert.Empty(engine._system.LoweredDiskMemory);

        engine.Use(Playing(s => s.BackgroundLowDiskMemory = true));
        engine.Behind(open);
        engine.Use(Playing(s => s.BackgroundLowDiskMemory = true, new ProcessRule { Exe = p.Name, Priority = CpuPriority.BelowNormal })); // a rule covers it from now on
        Assert.Equal(Normal, Read(p));
        engine.Behind(open);
        Assert.Equal(Normal, Read(p));

        engine.Use(Playing(s => s.BackgroundLowDiskMemory = false)); // each program is decided once while the option is on
        engine.Behind(open);
        engine.Use(Playing(s => s.BackgroundLowDiskMemory = true));
        engine.Behind(open);
        Assert.Equal(Low, Read(p));
        engine._tree[1] = (50, new ProcessRule { Exe = "opener.exe", Io = IoPriority.VeryLow, IncludeChildren = true }); // the rule of the one that opened it
        Assert.True(engine.Inherit(p, new() { [1] = 50, [p.Pid] = p.CreateTime }, DateTime.UtcNow.ToFileTimeUtc()));
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Normal), Read(p));
        Assert.Empty(engine._system.LoweredDiskMemory);

        // gamemode off, and on again: every program is looked at anew
        Normally(p.Pid);
        engine._tree.Clear();
        engine.RestoreSystem();
        engine._system = new();
        engine.Behind(open);
        Assert.Equal(Low, Read(p));
        engine.RestoreSystem();
        Assert.Equal(Normal, Read(p));
        Assert.Null(engine._front);
    }

    [Fact]
    public void TheEngineKeepsThemOffTheCoresOfTheGameWhileTheOptionIsOn()
    {
        if (CpuTopology.Current.Cores.Count() < 2) return; // nowhere to move it
        ulong Off(int cpu) => CpuTopology.Current.AllMask & ~CpuTopology.Current.Cores.First(c => c.Any(l => l.Index == cpu)).Aggregate(0UL, (m, l) => m | 1UL << l.Index);
        var (one, other) = (CpuTopology.Current.Cores.First().First().Index, CpuTopology.Current.Cores.Last().First().Index);
        void Cores(GamemodeSystemSettings s, int cpu, bool director = false) => (s.MoveBackgroundAlone, s.GameCores, s.GameCoresSpec, s.ThreadDirector) = (true, true, cpu.ToString(), director);
        var p = Program_();
        List<ProcessEntry> open = [Entry(int.MaxValue - 3, "kostestgame.exe"), p];
        var engine = new Engine { SystemEffects = false, Gamemode = true, _system = new(), _snapshot = open };
        engine.Use(Playing(s => Cores(s, one)));
        engine.Behind(open);
        Assert.Equal(Off(one), Sets(p));
        Assert.NotNull(engine._front);
        engine.Use(Playing(s => Cores(s, other))); // other cores chosen during the game
        engine.Behind(open);
        Assert.Equal(Off(other), Sets(p));
        engine.Behind([p]); // the game closed
        Assert.Equal(0UL, Sets(p));
        Assert.Null(engine._front);
        engine.Behind(open);
        Assert.Equal(Off(other), Sets(p));
        engine.Use(Playing(s => Cores(s, other, director: true))); // the director moves them itself
        engine.Behind(open);
        Assert.Equal(0UL, Sets(p));
        engine.Use(Playing(s => Cores(s, other)));
        engine.Behind(open);
        engine.Use(Playing(s => Cores(s, other), new ProcessRule { Exe = p.Name, Priority = CpuPriority.BelowNormal })); // a rule covers it from now on
        Assert.Equal(0UL, Sets(p));
        engine.Use(Playing(s => s.MoveBackgroundAlone = false));
        engine.Behind(open);
        engine.Use(Playing(s => Cores(s, other)));
        engine.Behind(open);
        Assert.Equal(Off(other), Sets(p));
        engine._tree[1] = (50, new ProcessRule { Exe = "opener.exe", Priority = CpuPriority.BelowNormal, IncludeChildren = true }); // the rule of the one that opened it
        Assert.True(engine.Inherit(p, new() { [1] = 50, [p.Pid] = p.CreateTime }, DateTime.UtcNow.ToFileTimeUtc()));
        Assert.Equal(0UL, Sets(p));
        // gamemode off, and on again: every program is looked at anew
        engine._tree.Clear();
        engine.RestoreSystem();
        engine._system = new();
        engine.Behind(open);
        Assert.Equal(Off(other), Sets(p));
        GamemodeSystem.Restore(engine._system); // what the next engine does with the journal
        Assert.Equal(0UL, Sets(p));
    }

    /// <summary>Unlike the disk and memory priority, so what a moved program opens needs nothing put back.</summary>
    [Fact]
    public void AProgramDoesNotGetItsOpenersCpuSets()
    {
        var signal = $"KosSets{Environment.ProcessId}";
        var cmd = Process.Start(new ProcessStartInfo("cmd.exe", $"/c waitfor /t 2 {signal}a >nul 2>nul & waitfor /t 60 {signal}b >nul 2>nul") { CreateNoWindow = true })!;
        _started.Add(cmd);
        Assert.Empty(ProcessControl.Apply(cmd.Id, new ProcessRule { Exe = "x", CpuSets = "0" }, [], CpuTopology.Current));
        var since = cmd.StartTime.ToUniversalTime().ToFileTimeUtc() + 15_000_000;
        ProcessEntry? child = null;
        for (var i = 0; i < 100 && child is null; i++)
        {
            Thread.Sleep(100);
            child = Snapshot.Take().FirstOrDefault(p => p.ParentPid == cmd.Id && p.Name.Equals("waitfor.exe", StringComparison.OrdinalIgnoreCase) && p.CreateTime > since);
        }
        Assert.NotNull(child);
        _started.Add(Process.GetProcessById(child!.Pid));
        Assert.NotEqual(0UL, ProcessControl.Read(cmd.Id, false, CpuTopology.Current).CpuSets);
        Assert.Equal(0UL, Sets(child));
    }

    [Fact]
    public void TheNextEnginesRestoreBringsThemBack()
    {
        var p = Waiting();
        var state = new GamemodeSystemState();
        Real().Tick(state, [p], _ => Behind.Changed);
        Assert.Equal(Low, Read(p));
        GamemodeSystem.Restore(JsonSerializer.Deserialize(JsonSerializer.Serialize(state, GovernorJson.Default.GamemodeSystemState), GovernorJson.Default.GamemodeSystemState)!);
        Assert.Equal(Normal, Read(p));
    }

    /// <summary>"It never opens the game": who is in front comes from the window, and no path of a game is asked for.</summary>
    [Fact]
    public void TheGameInFrontIsNeverOpened()
    {
        var asked = new List<int>();
        var sweep = new BackgroundSweep<LoweredProcess>("test", s => s.LoweredDiskMemory, (p, _) => new LoweredProcess { Pid = p.Pid, Create = p.CreateTime }, _ => true, _ => true)
        { Front = () => 10, ImagePath = pid => { asked.Add(pid); return @"D:\Apps\x.exe"; }, Save = _ => { } };
        var engine = new Engine { SystemEffects = false };
        engine.Use(Playing(_ => { }));
        ProcessEntry[] open = [Entry(10, "kostestgame.exe"), Entry(11, "plain.exe")];
        sweep.Tick(new(), open, engine.Behindable(open, pid => { asked.Add(pid); return @"D:\Apps\x.exe"; }));
        Assert.Equal([11], asked.Distinct());
        Assert.DoesNotContain("ProcessControl", File.ReadAllText(Path.Combine(Path.GetDirectoryName(Source())!, "..", "..", "src", "KosGovernor.Core", "Gamemode", "ForegroundWatch.cs")));
    }

    [Fact]
    public void ItIsOffByDefaultAndCountsAsAGamemodeChange()
    {
        Assert.False(new GamemodeSystemSettings().BackgroundLowDiskMemory || new GamemodeSystemSettings().MoveBackgroundAlone);
        Assert.True(new GamemodeSystemSettings { BackgroundEfficiency = false, MoveBackgroundAlone = true }.Any);
        Assert.True(new GamemodeSystemSettings { BackgroundEfficiency = false, BackgroundLowDiskMemory = true }.Any);
        Assert.False(new GamemodeSystemSettings { BackgroundEfficiency = false }.Any);
    }

    [Fact]
    public void TheWatchCallsWhenAWindowComesToTheFrontAndEndsAtOnce()
    {
        for (var i = 0; i < 3; i++)
        {
            using var called = new ManualResetEventSlim();
            var watch = new ForegroundWatch(called.Set);
            NotifyWinEvent(3, GetDesktopWindow(), 0, 0); // EVENT_SYSTEM_FOREGROUND, as Windows sends it: no window is moved
            Assert.True(called.Wait(5000));
            var ending = Stopwatch.StartNew();
            watch.Dispose();
            Assert.True(ending.ElapsedMilliseconds < 1500, "the quit message was lost: Dispose gave up waiting for its thread");
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void NotifyWinEvent(uint @event, IntPtr window, int objectId, int childId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
}
