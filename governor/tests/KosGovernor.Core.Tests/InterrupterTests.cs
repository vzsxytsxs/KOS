using KosToolbox.Core.SystemInfo;
using Xunit;
using static KosToolbox.Core.SystemInfo.InterrupterKind;

namespace KosGovernor.Core.Tests;

/// <summary>Who takes the processor from the game (made-up thread switches), what each program is, and holding one back and putting it back.</summary>
[Collection("ConfigStore.Root")] // the journal and the log go to the test's own folder
public class InterrupterTests
{
    // ---------- counting ----------
    const int Game = 100, Backup = 200, Sys = 4;
    static readonly Dictionary<int, int> Owner = new() { [1] = Game, [2] = Game, [3] = Game, [20] = Backup, [40] = Sys };

    /// <summary>The game's thread 1 runs on processor 0 for a second; <paramref name="more"/> comes in time order between.</summary>
    static Dictionary<int, (double Ms, int Times)> Count(params Switch[] more) =>
        Interruptions.Count([new(0, 0, 1, 0, false), .. more, new(1000, 0, 0, 1, false)], Owner, Game).By;

    [Fact]
    public void AProgramThatPutsABusyThreadAsideIsCountedUntilItRunsAgain()
    {
        var by = Count(new(500, 0, 20, 1, true), new(512, 0, 1, 20, false));
        Assert.Equal((12, 1), by[Backup]);
        Assert.Single(by);
    }

    [Fact]
    public void AThreadThatWentToSleepByItselfWasNotInterrupted() => Assert.Empty(Count(new(500, 0, 20, 1, false), new(512, 0, 1, 20, false)));

    [Fact]
    public void WhenItGoesOnElsewhereTheCountStops()
    {
        var by = Count(new(500, 0, 20, 1, true), new(503, 1, 1, 0, false), new(600, 0, 0, 20, false), new(601, 1, 0, 1, false), new(602, 0, 1, 0, false));
        Assert.Empty(by); // it had another, idle processor 3 ms later: the program kept nobody waiting
    }

    [Fact]
    public void EachOfTwoInARowGetsItsOwnTime()
    {
        var by = Count(new(500, 0, 20, 1, true), new(510, 0, 40, 20, false), new(515, 0, 1, 40, false));
        Assert.Equal((10, 1), by[Backup]);
        Assert.Equal((5, 1), by[Sys]);
    }

    [Fact]
    public void OneThatRanTwiceInTheSameWaitInterruptedOnce()
    {
        var by = Count(new(500, 0, 20, 1, true), new(505, 0, 40, 20, false), new(510, 0, 20, 40, false), new(520, 0, 1, 20, false));
        Assert.Equal((15, 1), by[Backup]);
    }

    [Fact]
    public void TheGamesOwnThreadsAnIdleProcessorAndAnotherProcessorDontCount()
    {
        Assert.Empty(Count(new(500, 0, 2, 1, true), new(520, 0, 1, 2, false)));
        Assert.Empty(Count(new(500, 0, 0, 1, true), new(520, 0, 1, 0, false)));
        Assert.Empty(Count(new(500, 1, 20, 0, false), new(520, 1, 0, 20, false)));
    }

    [Fact]
    public void AThreadThatHardlyRunsIsNotOneTheGameWaitsFor() =>
        Assert.Empty(Count(new(500, 1, 3, 0, false), new(501, 1, 20, 3, true), new(520, 1, 3, 20, false), new(521, 1, 0, 3, false)));

    [Fact]
    public void AThreadThatWokeUpAndHadToWaitCountsFromThen()
    {
        var by = Count(new(500, 0, 20, 1, false), Switch.Woke(507, 1), new(512, 0, 1, 20, false));
        Assert.Equal((5, 1), by[Backup]);
        Assert.Empty(Count(Switch.Woke(500, 20), new(501, 1, 20, 0, false), new(520, 1, 0, 20, false))); // somebody else's thread waking up
    }

    [Fact]
    public void AGameThatHardlyGetsToRunIsTheWorstCaseNotNone()
    {
        // 1 ms of the game, then 97 of another program, over and over: the game wants the processor all the time and has it 1 % of it.
        var list = new List<Switch>();
        for (double t = 1; t < 900; t += 98) { list.Add(new(t, 0, 20, 1, true)); list.Add(new(t + 97, 0, 1, 20, false)); }
        var by = Count([.. list]);
        Assert.Equal((970, 10), by[Backup]);
    }

    [Fact]
    public void OneStillWaitingAtTheEndWaitedForItsOldProcessor()
    {
        var by = Interruptions.Count([new(0, 0, 1, 0, false), new(100, 0, 20, 1, true), new(900, 0, 40, 20, false), new(1000, 0, 20, 40, false)], Owner, Game).By;
        Assert.Equal((800, 100), (by[Backup].Ms, by[Sys].Ms));
    }

    [Fact]
    public void NothingRecordedOrAGameThatNeverRanSaysNothing()
    {
        Assert.Equal(0, Interruptions.Count([], Owner, Game).Seconds);
        Assert.Equal(0, Interruptions.Count([new(0, 0, 20, 40, false), new(500, 0, 40, 20, true), new(1000, 0, 20, 40, true)], Owner, Game).Seconds);
        Assert.Equal(1, Interruptions.Count([new(0, 0, 1, 0, false), new(1000, 0, 0, 1, false)], Owner, Game).Seconds);
    }

    [Fact]
    public void OnlyWhatCanMatterIsListedMostFirst()
    {
        var all = Enumerable.Range(1, 12).Select(i => new Interrupter { Exe = $"p{i}.exe", Ms = i }).Append(new() { Exe = "tiny.exe", Ms = 0.4 });
        var top = StutterWatch.Top(2, 10, all);
        Assert.Equal((StutterWatch.MaxInterrupters, "p12.exe"), (top.List.Count, top.List[0].Exe));
        Assert.DoesNotContain(StutterWatch.Top(2, 10, all.TakeLast(1)).List, i => i.Exe == "tiny.exe");
    }

    [Fact]
    public unsafe void ASwitchIsReadFromItsEvent()
    {
        var data = stackalloc byte[24]; var record = stackalloc byte[112];
        Switch? Read(byte state, byte opcode = 36)
        {
            new Span<byte>(data, 24).Clear(); new Span<byte>(record, 112).Clear();
            *(int*)data = 11; *(int*)(data + 4) = 22; data[12] = 1; data[14] = state;
            record[45] = opcode; record[80] = 3;
            *(Guid*)(record + 24) = new("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c");
            *(ushort*)(record + 86) = 24; *(byte**)(record + 96) = data;
            return StutterTrace.SwitchOf(record);
        }
        Assert.Equal((3, 11, 22, true), (Read(1)!.Value.Cpu, Read(1)!.Value.New, Read(1)!.Value.Old, Read(1)!.Value.Preempted));
        Assert.False(Read(5)!.Value.Preempted); // waiting: it had nothing to do
        Assert.Null(Read(1, opcode: 1));
        Assert.Equal((-1, 11), (Read(1, opcode: 50)!.Value.Cpu, Read(1, opcode: 50)!.Value.New)); // it woke up
    }

    // ---------- what a program is ----------
    static readonly string Windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    [Theory]
    [InlineData("backup.exe", Program)]
    [InlineData("chrome.exe", Program)]
    [InlineData("vgc.exe", AntiCheat)]
    [InlineData("EasyAntiCheat_EOS.exe", AntiCheat)]
    [InlineData("BEService.exe", AntiCheat)]
    [InlineData("steam.exe", Launcher)]
    [InlineData("steamwebhelper.exe", Launcher)]
    [InlineData("EpicGamesLauncher.exe", Launcher)]
    [InlineData("RiotClientServices.exe", Launcher)]
    [InlineData("RTSS.exe", Overlay)]
    [InlineData("NVIDIA Overlay.exe", Overlay)]
    [InlineData("Discord.exe", VoiceOrRecording)]
    [InlineData("obs64.exe", VoiceOrRecording)]
    [InlineData("ms-teams.exe", VoiceOrRecording)]
    [InlineData("lghub_agent.exe", Peripheral)]
    [InlineData("Razer Synapse 3.exe", Peripheral)]
    [InlineData("AutoHotkey64.exe", Peripheral)]
    [InlineData("KosEngine.exe", Kos)]
    [InlineData("KosReplay.exe", Kos)]
    [InlineData("nvda.exe", Accessibility)]
    [InlineData("AvastUI.exe", Security)]
    [InlineData("mbam.exe", Security)]
    [InlineData("NordVPN.exe", Security)]
    [InlineData("msedgewebview2.exe", Shared)]
    [InlineData("DSX.exe", Peripheral)]
    [InlineData("LogiPluginService.exe", Peripheral)]
    [InlineData("LogiAiPromptBuilder.exe", Peripheral)]
    [InlineData("ETDGesture.exe", Peripheral)]
    [InlineData("OpenTabletDriver.Daemon.exe", Peripheral)]
    [InlineData("Obsidian.exe", Program)]      // not OBS
    [InlineData("CiscoCollabHost.exe", Program)] // not Comodo's cis.exe
    [InlineData("Kostal.exe", Program)]        // not KOS
    [InlineData("AgentRansack.exe", Program)]  // not Battle.net's Agent.exe
    [InlineData("Agent.exe", Launcher)]
    public void WhatEachProgramIsAndOnlyAnOrdinaryOneMayBeSuspended(string exe, InterrupterKind kind)
    {
        Assert.Equal(kind, Interruptions.KindOf(exe, @"C:\Program Files\x\" + exe, false, true));
        Assert.Equal(kind == Program, Interrupter.MaySuspend(kind));
        Assert.Equal(kind == Program ? null : kind, Interruptions.RuledOut(exe));
    }

    [Fact]
    public void WindowsServicesTheGamesOwnAndProtectedProgramsAreNoOrdinaryPrograms()
    {
        Assert.Equal(InterrupterKind.Windows, Interruptions.KindOf("explorer.exe", Windir + @"\explorer.exe", false, true));
        Assert.Equal(InterrupterKind.Windows, Interruptions.KindOf("System", null, false, false));
        Assert.Equal(Service, Interruptions.KindOf("helper.exe", @"C:\Program Files\x\helper.exe", false, false));
        Assert.Equal(Launcher, Interruptions.KindOf("anything.exe", @"C:\Games\anything.exe", true, true));
        Assert.Equal(Unknown, Interruptions.KindOf("anything.exe", null, false, true));
        Assert.Equal(Accessibility, Interruptions.KindOf("anything.exe", @"C:\Apps\anything.exe", false, true, uiAccess: true)); // a screen reader under any name
        Assert.Equal([Program], Enum.GetValues<InterrupterKind>().Where(Interrupter.MaySuspend));
        Assert.Equal([Program, Launcher, Overlay], Enum.GetValues<InterrupterKind>().Where(Interrupter.MayThrottle));
    }

    // ---------- the rule ----------

    [Fact]
    public void AChoiceIsAGamemodeRuleOfTheSessionsProfileAndNothingTakesItAway()
    {
        var c = new GovernorConfig { Profiles = [new() { Name = "A" }, new() { Name = "B" }] };
        Assert.Equal(InterrupterChoice.Nothing, InterrupterRules.Of(c.Profiles[1], "backup.exe"));
        InterrupterRules.Choose(c, "B", "backup.exe", InterrupterChoice.Suspend);
        Assert.Equal((InterrupterChoice.Suspend, 0), (InterrupterRules.Of(c.Profiles[1], "BACKUP.exe"), c.Profiles[0].OnEnable.Rules.Count));
        InterrupterRules.Choose(c, "B", "backup.exe", InterrupterChoice.Efficiency);
        var r = Assert.Single(c.Profiles[1].OnEnable.Rules);
        Assert.Equal((RuleAction.Apply, Efficiency.On, true), (r.Action, r.Efficiency, r.UndoAtEnd));
        Assert.Empty(Validation.Problems(c, CpuTopology.Current));
        InterrupterRules.Choose(c, "B", "backup.exe", InterrupterChoice.Nothing);
        Assert.Empty(c.Profiles[1].OnEnable.Rules);
        InterrupterRules.Choose(c, "gone", "backup.exe", InterrupterChoice.Suspend); // the session's profile was deleted
        Assert.Single(c.Active.OnEnable.Rules);
    }

    [Fact]
    public void ARuleTheUserWroteStays()
    {
        var mine = new ProcessRule { Exe = "backup.exe", Priority = CpuPriority.Idle };
        var c = new GovernorConfig { Profiles = [new() { Name = "A", OnEnable = new() { Rules = [mine] } }] };
        Assert.True(InterrupterRules.HasOwnRule(c.Active, "backup.exe"));
        Assert.Throws<InvalidOperationException>(() => InterrupterRules.Choose(c, "A", "backup.exe", InterrupterChoice.Suspend));
        Assert.Same(mine, Assert.Single(c.Active.OnEnable.Rules));
    }

    [Theory]
    [InlineData("vgc.exe", RuleAction.Suspend, false)]
    [InlineData("steam.exe", RuleAction.Suspend, false)]
    [InlineData("Discord.exe", RuleAction.Suspend, false)]
    [InlineData("KosEngine.exe", RuleAction.Suspend, false)]
    [InlineData("backup.exe", RuleAction.Suspend, true)]
    [InlineData("backup.exe", RuleAction.Terminate, false)] // nothing brings it back
    [InlineData("steam.exe", RuleAction.Apply, true)]
    [InlineData("vgc.exe", RuleAction.Apply, false)]
    public void AnImportedOrEditedFileCantHoldWhatTheReportWouldntOffer(string exe, RuleAction action, bool valid)
    {
        var r = new ProcessRule { Exe = exe, UndoAtEnd = true, Action = action, Efficiency = action == RuleAction.Apply ? Efficiency.On : null };
        Assert.Equal(valid, Validation.RuleProblem(r, [r], [], CpuTopology.Current) is null);
    }

    [Fact]
    public void ItAddsToTheProgramsOtherRuleInsteadOfReplacingIt()
    {
        var always = new ProcessRule { Exe = "backup.exe", Priority = CpuPriority.BelowNormal };
        var p = new Profile { Rules = [always], OnEnable = new() { Rules = [new() { Exe = "backup.exe", UndoAtEnd = true, Action = RuleAction.Suspend }] } };
        Assert.Same(always, Engine.ActiveRules(p, gamemode: true)["backup.exe"]);
    }

    // ---------- holding back ----------

    sealed class FakeHold : HeldPrograms.IHold
    {
        public List<string> Did = [];
        public bool Refuses, WontResume, Helps;
        public string? PathOf = @"C:\Apps\backup.exe";
        public string? Path(ProcessEntry p) => PathOf;
        bool Do(string what) { if (Refuses) return false; Did.Add(what); return true; }
        public bool Suspend(ProcessEntry p) => Do($"suspend {p.Pid}");
        public bool HelpsSomebody(ProcessEntry p) => Helps;
        public bool Resume(ProcessEntry p) => !WontResume && Do($"resume {p.Pid}");
        public bool Efficiency(ProcessEntry p, bool on) => Do($"eco {(on ? "on" : "off")} {p.Pid}");
    }

    static ProcessEntry P(int pid, string name = "backup.exe", bool suspended = false, long create = 5) =>
        new(pid, 0, name, create, 8, 0, 1, 0, [new(pid * 10, 1, 8, 8, 5, suspended ? 5 : 6)]);
    static readonly ProcessRule Suspend = new() { Exe = "backup.exe", UndoAtEnd = true, Action = RuleAction.Suspend }, Eco = new() { Exe = "backup.exe", UndoAtEnd = true, Efficiency = Efficiency.On };
    readonly GamemodeSystemState _state = new();
    readonly FakeHold _hold = new();
    int _saves;
    HeldPrograms? _held;
    void Tick(ProcessRule? rule, bool front = true, bool game = true, params ProcessEntry[] running) =>
        (_held ??= new(_hold, s => { _saves++; })).Tick(_state, running, rule is null ? [] : [rule], game ? [1] : [], front, 1);

    [Fact]
    public void ASuspendedProgramComesBackWhenTheGameLeavesTheFrontAndStopsAgainWithIt()
    {
        Tick(Suspend, running: P(7));
        Tick(Suspend, running: P(7, suspended: true));       // still so: nothing more
        Tick(Suspend, front: false, running: P(7, suspended: true));
        Assert.Empty(_state.Held);
        Tick(Suspend, running: P(7));
        Tick(Suspend, game: false, front: false, running: P(7, suspended: true));
        Assert.Equal(["suspend 7", "resume 7", "suspend 7", "resume 7"], _hold.Did);
    }

    [Fact]
    public void EfficiencyModeLastsAsLongAsTheGameIsOpen()
    {
        Tick(Eco, running: P(7));
        Tick(Eco, front: false, running: P(7));
        Assert.Equal(["eco on 7"], _hold.Did);
        Tick(Eco, game: false, front: false, running: P(7));
        Assert.Equal(["eco on 7", "eco off 7"], _hold.Did);
    }

    [Fact]
    public void ItIsWrittenDownBeforeItIsDone()
    {
        var order = new List<string>();
        var hold = new FakeHold();
        new HeldPrograms(hold, s => order.Add($"saved {s.Held.Count} after {hold.Did.Count}")).Tick(_state, [P(7)], [Suspend], [1], true, 1);
        Assert.Equal("saved 1 after 0", order[0]);
    }

    [Fact]
    public void ChangingTheChoiceOrTakingItBackUndoesTheOldOne()
    {
        Tick(Suspend, running: P(7));
        Tick(Eco, running: P(7, suspended: true));
        Tick(null, running: P(7));
        Assert.Equal(["suspend 7", "resume 7", "eco on 7", "eco off 7"], _hold.Did);
    }

    [Fact]
    public void WhatWasAlreadySuspendedOrIsNoOrdinaryProgramIsLeftAlone()
    {
        Tick(Suspend, running: P(7, suspended: true));
        _hold.PathOf = Windir + @"\System32\backup.exe";
        Tick(Suspend, running: P(8));
        _hold.PathOf = null;
        Tick(Suspend, running: P(9));
        (_hold.PathOf, _hold.Helps) = (@"C:\Apps\backup.exe", true);
        Tick(Suspend, running: P(10));
        Assert.Empty(_hold.Did);
        Assert.Empty(_state.Held);
    }

    [Fact]
    public void ARefusalIsNotKeptAndNotAskedAgain()
    {
        _hold.Refuses = true;
        Tick(Suspend, running: P(7));
        Assert.Empty(_state.Held);
        _hold.Refuses = false;
        Tick(Suspend, running: P(7));
        Assert.Empty(_hold.Did);
    }

    [Fact]
    public void AnotherProcessWithTheSameNumberIsNotResumedAndRestorePutsTheRestBack()
    {
        Tick(Suspend, running: [P(7), P(8)]);
        _held!.Restore(_state, [P(7, suspended: true), P(8, suspended: true, create: 99)]);
        Assert.Equal(["suspend 7", "suspend 8", "resume 7"], _hold.Did);
        Assert.Empty(_state.Held);
        _state.Held.Add(new() { Pid = 7, Create = 5, Exe = "backup.exe", Suspended = true });
        _held.Restore(_state, [P(7)]); // not shown as suspended (yet, or anymore): still resumed, or it could stay frozen
        Assert.Equal("resume 7", _hold.Did[3]);
    }

    [Fact]
    public void OneThatWontResumeIsKeptAndTriedAgain()
    {
        Tick(Suspend, running: P(7));
        _hold.WontResume = true;
        Tick(Suspend, front: false, running: P(7, suspended: true));
        _held!.Restore(_state, [P(7, suspended: true)]);
        Assert.Equal(7, Assert.Single(_state.Held).Pid);
        _hold.WontResume = false;
        _held.Restore(_state, [P(7, suspended: true)]);
        Assert.Empty(_state.Held);
        Assert.Equal(["suspend 7", "resume 7"], _hold.Did);
    }

    [Fact]
    public void WhatCouldntBeWrittenDownIsNotDone()
    {
        var hold = new FakeHold();
        var held = new HeldPrograms(hold, _ => throw new IOException("disk full"));
        Assert.Throws<IOException>(() => held.Tick(_state, [P(7)], [Suspend], [1], true, 1));
        Assert.Empty(hold.Did);
        Assert.Empty(_state.Held);
    }

    [Fact]
    public void TheRuleOnlyWorksAmongTheGamemodeRulesAndDoesNothingElse()
    {
        static ProcessRule Rule() => new() { Exe = "backup.exe", UndoAtEnd = true, Action = RuleAction.Suspend };
        IEnumerable<string> Problems(Profile p) => Validation.Problems(new GovernorConfig { Profiles = [p] }, CpuTopology.Current);
        Assert.Empty(Problems(new() { OnEnable = new() { Rules = [Rule()] } }));
        Assert.NotEmpty(Problems(new() { Rules = [Rule()] }));
        Assert.NotEmpty(Problems(new() { OnDisable = new() { Rules = [Rule()] } }));
        Assert.DoesNotContain("backup.exe", Engine.ActiveRules(new() { Rules = [Rule()] }, false).Keys); // nor if one gets there anyway
        var more = Rule();
        more.Priority = CpuPriority.Idle;
        Assert.NotNull(Validation.RuleProblem(more, [more], [], CpuTopology.Current));
    }

    // ---------- the engine around it ----------

    const string GameExe = "kostestgamea.exe";
    static readonly int Session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
    static ProcessEntry R(int pid, string name, bool suspended = false) => P(pid, name, suspended) with { SessionId = Session };
    int _front = 10;
    Engine NewEngine(params ProcessRule[] rules)
    {
        var engine = new Engine { SystemEffects = false, HeldBack = new(_hold, GamemodeSystem.Save), Foreground = () => _front };
        engine.Use(new() { Profiles = [new() { Name = "A", System = new() { BackgroundEfficiency = false }, OnEnable = new() { Rules = [.. rules] } }],
            AutoGamemode = new() { OffDelaySeconds = 0, Games = [new GameEntry("kostestgamea", "Game A", false)] } });
        return engine;
    }

    [Fact]
    public void TheEngineHoldsTheChosenProgramWhileTheGameIsInFrontAndPutsItBackWhenGamemodeEnds()
    {
        var engine = NewEngine(Suspend);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe")], held = [R(10, GameExe), R(7, "backup.exe", true)];
        engine.Hold(open);
        Assert.Empty(_hold.Did); // no gamemode
        engine.Automatic(open);
        engine.Hold(open);       // every other gamemode option is off: it works all the same
        Assert.True(engine.Directing); // looked at every second from now on
        _front = 99;
        engine.Hold(held);
        _front = 10;
        engine.Hold(open);
        Assert.Equal(["suspend 7", "resume 7", "suspend 7"], _hold.Did);
        Assert.Contains("backup.exe", File.ReadAllText(GamemodeSystem.StatePath)); // journaled
        engine.Automatic([R(7, "backup.exe", true)]);
        engine.RestoreSystem([R(7, "backup.exe", true)]);
        Assert.Equal("resume 7", _hold.Did[^1]);
        Assert.Null(engine.State);
        Assert.False(File.Exists(GamemodeSystem.StatePath));
    }

    [Fact]
    public void TheGameItselfIsNeverHeldAndNobodyElsePutsAChosenProgramInAnotherMode()
    {
        var game = new ProcessRule { Exe = GameExe, UndoAtEnd = true, Efficiency = Efficiency.On };
        var engine = NewEngine(game, Suspend);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe"), R(8, "other.exe")];
        var byPid = open.ToDictionary(p => p.Pid);
        Assert.True(engine.Throttleable(open[1], byPid));
        engine.Automatic(open);
        engine.Hold(open);
        Assert.Equal(["suspend 7"], _hold.Did);
        Assert.False(engine.Throttleable(open[1], byPid));
        Assert.True(engine.Throttleable(open[2], byPid));
        engine.RestoreSystem(open);
    }

    [Fact]
    public void WhatGamemodesEndCouldntResumeStaysInTheJournalAndIsTriedOnAndByTheNextGamemode()
    {
        var engine = NewEngine(Suspend);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe")], left = [R(7, "backup.exe", true)];
        engine.Automatic(open);
        engine.Hold(open);
        _hold.WontResume = true;
        engine.Automatic(left);
        engine.RestoreSystem(left);
        Assert.Contains("backup.exe", File.ReadAllText(GamemodeSystem.StatePath)); // a crash now still finds it
        engine.Hold(left);
        Assert.Contains("backup.exe", File.ReadAllText(GamemodeSystem.StatePath));
        File.Delete(GamemodeSystem.StatePath); // the next gamemode writes a journal of its own...
        engine.TakeUnreleased();
        Assert.Equal(7, Assert.Single(engine.State!.Held).Pid);
        Assert.Contains("backup.exe", File.ReadAllText(GamemodeSystem.StatePath)); // ...and this is in it at once
        engine.RestoreSystem(left);
        _hold.WontResume = false;
        engine.Hold(left);
        Assert.Equal(["suspend 7", "resume 7"], _hold.Did);
        Assert.False(File.Exists(GamemodeSystem.StatePath));
    }

    static readonly ProcessRule Ordinary = new() { Exe = "backup.exe", Action = RuleAction.Suspend };

    [Fact]
    public void AnOrdinarySuspendRuleAppliedDuringTheGameIsUndoneWhenItCloses()
    {
        var engine = NewEngine(Ordinary);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe")];
        engine.Automatic(open);
        engine.ApplyProcess(open[1], Ordinary, null);
        Assert.Contains("backup.exe", File.ReadAllText(GamemodeSystem.StatePath)); // a crash puts it back too
        engine.ApplyProcess(open[1], Ordinary, null); // the configuration read again before the process list shows it stopped
        _front = 99;
        engine.Hold(open); // unlike the report's choice, leaving the game doesn't bring it back
        Assert.False(engine.Directing);
        Assert.Equal(["suspend 7"], _hold.Did);
        engine.Automatic([R(7, "backup.exe", true)]);
        engine.RestoreSystem([R(7, "backup.exe", true)]);
        Assert.Equal(["suspend 7", "resume 7"], _hold.Did);
        Assert.False(File.Exists(GamemodeSystem.StatePath));
    }

    [Fact]
    public void WhatWasSuspendedBeforeTheGameOpenedStaysSuspended()
    {
        var engine = NewEngine(Ordinary);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe", true)];
        engine.Automatic(open);
        engine.ApplyProcess(open[1], Ordinary, null);
        engine.Automatic([open[1]]);
        engine.RestoreSystem([open[1]]);
        Assert.Empty(_hold.Did);
    }

    [Fact]
    public void ARuleThatSuspendsWithoutGamemodeTooIsNotUndoneByItsEnd()
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            ProcessEntry Now() => Snapshot.Take().First(x => x.Pid == p.Id);
            var always = new ProcessRule { Exe = "ping.exe", Action = RuleAction.Suspend };
            var engine = NewEngine();
            engine.Config.Active.Rules.Add(always);
            engine.Use(engine.Config);
            engine.Automatic([R(10, GameExe)]);
            engine.ApplyProcess(Now(), always, null); // it opened during the game
            Assert.True(SpinWait.SpinUntil(() => Now().Suspended, 5000));
            Assert.True(engine.State is null or { Held.Count: 0 });
            Assert.Empty(_hold.Did);
        }
        finally { p.Kill(); }
    }

    [Fact]
    public void ARuleForAlwaysMadeDuringTheGameKeepsTheProgramSuspended()
    {
        var engine = NewEngine(Ordinary);
        List<ProcessEntry> open = [R(10, GameExe), R(7, "backup.exe")];
        engine.Automatic(open);
        engine.ApplyProcess(open[1], Ordinary, null);
        engine.Config.Active.Rules.Add(new() { Exe = "Backup.exe", Action = RuleAction.Suspend });
        engine.Use(engine.Config);
        engine.Automatic([R(7, "backup.exe", true)]);
        engine.RestoreSystem([R(7, "backup.exe", true)]);
        Assert.Equal(["suspend 7"], _hold.Did);
        Assert.False(File.Exists(GamemodeSystem.StatePath));
    }

    [Fact]
    public void AnOrdinaryRuleThatFailsLeavesNothingToUndo()
    {
        _hold.Refuses = true;
        Assert.NotEmpty(new HeldPrograms(_hold, _ => { }).SuspendUntilEnd(_state, P(7)));
        Assert.Empty(_state.Held);
        _hold.Refuses = false;
        Assert.NotEmpty(new HeldPrograms(_hold, _ => throw new IOException("full")).SuspendUntilEnd(_state, P(7)));
        Assert.Empty(_state.Held);
        Assert.Empty(_hold.Did); // not written down, not done
    }

    [Fact]
    public void AnEngineThatCrashedPutsBackARealProgramAtItsNextStart()
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            ProcessEntry Now() => Snapshot.Take().First(x => x.Pid == p.Id);
            GamemodeSystem.Save(new() { Held = [new() { Pid = p.Id, Create = Now().CreateTime, Exe = "PING.EXE", Suspended = true }] });
            Assert.True(new HeldPrograms.Windows().Suspend(Now()));
            Assert.True(SpinWait.SpinUntil(() => Now().Suspended, 5000));
            GamemodeSystem.RecoverAtStart();
            Assert.True(SpinWait.SpinUntil(() => !Now().Suspended, 5000));
            Assert.False(File.Exists(GamemodeSystem.StatePath));
        }
        finally { p.Kill(); }
    }

    [Fact]
    public void RulesThatCantBeUsedAnymoreLeaveWithTheLoadSoTheFileCanBeSaved()
    {
        static ProcessRule Hold(string exe) => new() { Exe = exe, UndoAtEnd = true, Action = RuleAction.Suspend };
        var mine = new ProcessRule { Exe = "Discord.exe", Action = RuleAction.Suspend }; // the user's own: not this one's business
        var c = new GovernorConfig { Profiles = [new() { Rules = [Hold("backup.exe")], OnEnable = new() { Rules = [Hold("steam.exe"), Hold("nvda.exe"), Hold("backup.exe"), mine] } }] };
        Assert.NotEmpty(Validation.Problems(c, CpuTopology.Current));
        ConfigStore.DropBrokenHolds(c);
        Assert.Empty(Validation.Problems(c, CpuTopology.Current));
        Assert.Equal(["backup.exe", "Discord.exe"], c.Active.OnEnable.Rules.Select(r => r.Exe));
        Assert.Empty(c.Active.Rules);
    }

    [Fact]
    public void ThePartsAreConnected()
    {
        // The calls the tests above make themselves: without one of them everything here is dead and green.
        static string Source(params string[] path) => File.ReadAllText(Path.Combine([Root(), "src", "KosGovernor.Core", .. path]));
        static string Root() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (!File.Exists(Path.Combine(d.FullName, "KosGovernor.sln"))) d = d.Parent!; return d.FullName; }
        var engine = Source("Engine", "Engine.cs");
        Assert.Contains("        Hold(snapshot);", engine);
        Assert.Contains("                ApplyProcess(p, rule, services);", engine);
        Assert.Contains("            TakeUnreleased();", engine);
        Assert.Contains("            Look(now);", Source("Gamemode", "StutterWatch.cs"));
        Assert.Contains("Interrupters = _stutters?.Interrupters();", Source("Gamemode", "SessionRecorder.cs"));
    }

    // ---------- when it looks, and the report ----------

    [Fact]
    public void ItLooksAfterAMinuteInFrontThenEveryFiveAndAtMostTwelveTimes()
    {
        var s = new LookSchedule();
        var starts = new List<double>();
        for (double t = 0; t < 3 * 3_600_000; t += 250) if (s.Next(t, 0) == LookStep.Start) starts.Add(t);
        Assert.Equal((LookSchedule.MaxLooks, 60_000, 365_000), (starts.Count, starts[0], starts[1])); // five minutes after the first ended
    }

    [Fact]
    public void LeavingTheGameThrowsTheLookAwayAndARefusalEndsThem()
    {
        var s = new LookSchedule();
        Assert.Equal(LookStep.None, s.Next(59_000, 0));
        Assert.Equal(LookStep.Start, s.Next(60_000, 0));
        Assert.Equal(LookStep.Wait, s.Next(62_000, 0));
        Assert.Equal(LookStep.Discard, s.Next(63_000, double.NaN));
        Assert.Equal(LookStep.None, s.Next(124_000, 100_000));
        Assert.Equal(LookStep.Start, s.Next(160_000, 100_000));
        Assert.Equal(LookStep.Discard, s.Next(166_000, 161_000)); // out and back in during it
        Assert.Equal(LookStep.Start, s.Next(300_000, 161_000));
        Assert.Equal(LookStep.Read, s.Next(305_000, 161_000));
        s = new LookSchedule();
        s.Next(60_000, 0);
        s.GiveUp();
        Assert.False(s.Looking);
        Assert.Equal(LookStep.None, s.Next(10_000_000, 0));
    }

    [Fact]
    public void TheSessionReportCarriesThem()
    {
        var rec = new SessionRecorder("Default", live: false) { Interrupters = new() { Samples = 2, Seconds = 10, List = [new() { Exe = "backup.exe", Kind = Security, Ms = 5, Times = 3 }] } };
        var json = System.Text.Json.JsonSerializer.Serialize(new GamemodeSessionList { Sessions = [rec.Build(DateTime.Now, [])] });
        var back = System.Text.Json.JsonSerializer.Deserialize<GamemodeSessionList>(json)!.Sessions[0].Interrupters!;
        Assert.Equal((2, "backup.exe", Security, 3), (back.Samples, back.List[0].Exe, back.List[0].Kind, back.List[0].Times));
    }

    [Fact]
    public void TheJournalSurvivesTheEngine()
    {
        _state.Held.Add(new() { Pid = 7, Create = 5, Exe = "backup.exe", Suspended = true, UntilEnd = true });
        var json = System.Text.Json.JsonSerializer.Serialize(_state, GovernorJson.Default.GamemodeSystemState);
        var back = Assert.Single(System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GamemodeSystemState)!.Held);
        Assert.Equal((7, 5L, "backup.exe", true, true), (back.Pid, back.Create, back.Exe, back.Suspended, back.UntilEnd));
    }

    [Fact]
    public void ARealProgramStopsAndGoesOn()
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            ProcessEntry Now() => Snapshot.Take().First(x => x.Pid == p.Id);
            var hold = new HeldPrograms.Windows();
            Assert.True(hold.Suspend(Now()));
            Assert.True(SpinWait.SpinUntil(() => Now().Suspended, 5000)); // its threads stop as they leave the kernel
            Assert.True(hold.Resume(Now()));
            Assert.True(SpinWait.SpinUntil(() => !Now().Suspended, 5000));
            Assert.True(hold.Resume(Now())); // one more on a running program changes nothing
            Assert.True(hold.Suspend(Now()));
            Assert.True(hold.Resume(Now())); // at once, before the process list shows it
            Thread.Sleep(300);
            Assert.False(Now().Suspended);
            Assert.True(hold.Suspend(Now()));
            Assert.True(hold.Resume(Now() with { CreateTime = 1 })); // another process with that number: nothing is done to it
            Assert.True(SpinWait.SpinUntil(() => Now().Suspended, 5000));
            Assert.True(hold.Resume(Now()));
            Assert.False(hold.HelpsSomebody(Now()));
            var works = ProcessControl.EfficiencyWorks(); // not with power throttling off, as on a KOS install
            Assert.Equal(works, hold.Efficiency(Now(), true));
            Assert.False(hold.Efficiency(Now(), true)); // already in it, or never
            Assert.Equal(works, hold.Efficiency(Now(), false));
        }
        finally { p.Kill(); }
    }
}
