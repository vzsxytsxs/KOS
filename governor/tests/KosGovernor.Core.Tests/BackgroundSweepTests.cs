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
    public void Dispose() { foreach (var p in _started) using (p) { try { p.Kill(); } catch (InvalidOperationException) { /* already closed */ } } }

    static ProcessEntry P(int pid, string name, long create = 100, int parent = 1) => new(pid, parent, name, create, 8, 0, 1, 0, Array.Empty<ThreadEntry>());

    // ---------- who ----------

    sealed class Fake
    {
        public int Front;
        public readonly Dictionary<int, string?> Paths = new();
        public readonly List<string> Calls = new();
        public readonly GamemodeSystemState State = new();
        public readonly BackgroundSweep<LoweredProcess> Sweep;
        public Fake() => Sweep = new("test", s => s.LoweredDiskMemory, p => new LoweredProcess { Pid = p.Pid, Create = p.CreateTime, Io = true },
            c => { Calls.Add("on " + c.Pid); return true; }, c => { Calls.Add("off " + c.Pid); return true; })
        { Front = () => Front, ImagePath = pid => Paths.TryGetValue(pid, out var p) ? p : @"D:\Apps\app.exe", Save = _ => Calls.Add("save") };
        public void Tick(params ProcessEntry[] open) => Sweep.Tick(State, open, p => p.Name != "refused.exe");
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
        Assert.Equal(["off 20", "off 21", "save"], f.Calls);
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
    public void WhatTheGameOpenedAtAnyDepthIsTheGamesButItsLauncherIsNot()
    {
        ProcessEntry[] open = [P(5, "launcher.exe", 10), P(10, "game.exe", 20, 5), P(11, "child.exe", 30, 10), P(12, "grandchild.exe", 40, 11), P(13, "other.exe", 40, 5)];
        Assert.Equal([10, 11, 12], Engine.GameTree(open, n => n == "game.exe", launchers: false).Order());
        Assert.Equal([5, 10, 11, 12], Engine.GameTree(open, n => n == "game.exe").Order());
    }

    // ---------- the priorities, for real ----------

    ProcessEntry Waiting()
    {
        var p = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        _started.Add(p);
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
        sweep.Tick(state, [p], _ => true);
        Assert.Equal(Normal, atSave); // journaled first
        Assert.Equal(Low, Read(p));
        front = p.Pid;
        sweep.Tick(state, [p], _ => true);
        Assert.Equal(Normal, Read(p));
        Assert.Empty(state.LoweredDiskMemory);
    }

    [Fact]
    public void AfterACrashTheJournalAloneBringsThemBack()
    {
        var p = Waiting();
        var state = new GamemodeSystemState();
        string? file = null;
        Real(s => file = JsonSerializer.Serialize(s, GovernorJson.Default.GamemodeSystemState)).Tick(state, [p], _ => true);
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
        sweep.Tick(state, [p], _ => true);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Low), Read(p));
        sweep.Stop(state);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Normal), Read(p));

        Set(IoPriority.Low); // its own choice is the very value gamemode uses: still its own afterwards
        sweep.Tick(state, [p], _ => true);
        Assert.Equal(Low, Read(p));
        sweep.Stop(state);
        Assert.Equal((IoPriority.Low, MemoryPriority.Normal), Read(p));

        Set(IoPriority.Normal);
        sweep.Tick(state, [p], _ => true);
        Assert.Equal(Low, Read(p));
        Set(IoPriority.VeryLow); // changed during the game
        sweep.Stop(state);
        Assert.Equal((IoPriority.VeryLow, MemoryPriority.Normal), Read(p));
    }

    [Fact]
    public void ItIsOffByDefaultAndCountsAsAGamemodeChange()
    {
        Assert.False(new GamemodeSystemSettings().BackgroundLowDiskMemory);
        Assert.True(new GamemodeSystemSettings { BackgroundEfficiency = false, BackgroundLowDiskMemory = true }.Any);
        Assert.False(new GamemodeSystemSettings { BackgroundEfficiency = false }.Any);
    }

    [Fact]
    public void TheWatchCanBeStartedAndEndedAgainAndAgain()
    {
        for (var i = 0; i < 3; i++) using (new ForegroundWatch(() => { })) { } // Dispose waits for its thread: a lost quit message would take 2 s each
    }
}
