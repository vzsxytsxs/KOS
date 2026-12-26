using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The stutter report's judgement on made-up sessions: what counts as a stutter, and what may be named as happening with it.</summary>
public class StutterTests
{
    // ---------- finding them ----------

    /// <summary>Presents at a steady pace for a while; <paramref name="long"/> puts frames of other lengths at some moments (ms → length).</summary>
    static StutterFinder Play(double pace, double until, params (double At, double Ms)[] @long)
    {
        var f = new StutterFinder();
        var waits = new Queue<(double At, double Ms)>(@long);
        for (double t = 0; t < until;)
        {
            f.Add(t);
            t += waits.TryPeek(out var w) && t >= w.At ? waits.Dequeue().Ms : pace;
        }
        return f;
    }

    [Theory]
    [InlineData(4.2, 60)]     // 240 FPS: a short one is already seen
    [InlineData(16.7, 180)]
    [InlineData(33.3, 180)]
    public void ALongFrameInASteadyPaceIsAStutter(double pace, double ms)
    {
        var s = Assert.Single(Play(pace, 20_000, (10_000, ms)).Take(20_000));
        Assert.Equal(ms, s.Ms, 1);
        Assert.InRange(s.Start, 10_000, 10_000 + pace);
        Assert.False(s.Frozen);
    }

    [Theory]
    [InlineData(4.2, 18)]     // three times longer, but nobody sees 14 ms
    [InlineData(33.3, 60)]    // 60 ms is long at 240 FPS, not at 30
    public void LongIsAgainstTheNormalOfTheMomentNotAFixedNumber(double pace, double ms) => Assert.Empty(Play(pace, 20_000, (10_000, ms)).Take(20_000));

    [Fact]
    public void EachIsReturnedOnceAndOnlyWhenWhatCameAfterIsKnown()
    {
        var f = Play(10, 20_000, (10_000, 200));
        Assert.Empty(f.Take(10_300 + StutterFinder.SettleMs - 200));
        Assert.Single(f.Take(20_000));
        Assert.Empty(f.Take(21_000));
    }

    [Fact]
    public void LongFramesRightAfterEachOtherAreOneStutter()
    {
        var s = Assert.Single(Play(10, 20_000, (10_000, 180), (10_300, 90)).Take(20_000));
        Assert.Equal(180, s.Ms, 1);
        Assert.InRange(s.End - s.Start, 380, 420);
    }

    [Fact]
    public void ALoadingScreenIsNot() =>
        Assert.Empty(Play(10, 30_000, (10_000, 400), (10_450, 350), (10_850, 500), (11_400, 300), (11_750, 450)).Take(30_000));

    [Theory]
    [InlineData(33.3)]        // a menu capped at 30 FPS, or the game paused
    [InlineData(2)]
    public void TheFrameWhereThePaceItselfChangesIsNot(double after)
    {
        var f = new StutterFinder();
        double t = 0;
        for (; t < 10_000; t += 10) f.Add(t);
        for (t += 150; t < 20_000; t += after) f.Add(t);
        Assert.Empty(f.Take(20_000));
    }

    [Theory]
    [InlineData(9_000, 0)]    // the game came back to the front a second before
    [InlineData(10_500, 0)]   // left it right after
    [InlineData(5_000, 1)]
    public void AltTabAndAMenuOpeningAreNot(double disturbed, int stutters)
    {
        var f = Play(10, 20_000, (10_000, 200));
        f.Disturb(disturbed);
        Assert.Equal(stutters, f.Take(20_000).Count);
    }

    [Fact]
    public void SecondsWithoutAFrameAreMarkedAndHalfAMinuteIsNothing()
    {
        Assert.True(Assert.Single(Play(10, 30_000, (10_000, 3_000)).Take(30_000)).Frozen);
        Assert.Empty(Play(10, 60_000, (10_000, 25_000)).Take(60_000));
    }

    [Fact]
    public void AGameThatJustStartedHasNoNormalYet() => Assert.Empty(Play(10, 10_000, (100, 300)).Take(10_000));

    // ---------- what was happening ----------

    static readonly FoundStutter S = new(100_000, 100_180, 180);
    static StutterEvidence Quiet()
    {
        // Everything measured and ordinary, before, during and after.
        var e = new StutterEvidence { TraceFrom = 90_000 };
        for (double t = 90_000; t < 104_000; t += 10) e.Routines.Add(new(t, t + 0.05, 0, "ndis.sys"));
        for (double t = 90_000; t < 104_000; t += 100) e.Disk.Add(new(t, t + 1));
        for (double t = 90_000; t < 104_000; t += 250) e.Cpu.Add(new(t, t + 250, 60, [("Discord.exe", 3)]));
        for (double t = 90_000; t < 104_000; t += 1000) e.Pc.Add(new(t, 0x4, 1800, 98, false, 40, 6000, 10));
        for (double t = 90_000; t < 104_000; t += 250) { e.Probes.Add(new(t, "", 2)); e.Probes.Add(new(t, "1.1.1.1", 20)); }
        return e;
    }

    [Fact]
    public void AQuietPcNamesNothing() => Assert.Empty(Quiet().Judge(S));

    [Fact]
    public void NothingMeasuredNamesNothing() => Assert.Empty(new StutterEvidence().Judge(S));

    [Fact]
    public void ADriverThatHeldAProcessorIsNamedAndOneThatAlwaysDoesIsNot()
    {
        var e = Quiet();
        for (var i = 0; i < 6; i++) e.Routines.Add(new(100_010 + i * 20, 100_025 + i * 20, 2, "nvlddmkm.sys"));
        Assert.Equal(new StutterReason(StutterCause.Interrupts, "nvlddmkm.sys", 90), Assert.Single(e.Judge(S)));

        for (double t = 95_000; t < 100_000; t += 20) e.Routines.Add(new(t, t + 15, 2, "nvlddmkm.sys"));
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void WhatTheRingNoLongerHoldsIsNotEvidence()
    {
        var e = Quiet();
        e.Routines.Add(new(100_010, 100_150, 2, "nvlddmkm.sys"));
        e.Disk.Add(new(100_000, 100_170));
        e.TraceFrom = 100_005;
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void TheDiskIsNamedWhenTheGameWasAtItForHalfTheStutterInOneOperationOrMany()
    {
        var e = Quiet();
        for (var i = 0; i < 4; i++) e.Disk.Add(new(100_005, 100_045)); // four at once are 40 ms, not 160
        Assert.Empty(e.Judge(S));
        for (double t = 100_050; t < 100_170; t += 4) e.Disk.Add(new(t, t + 4)); // a big read, as Windows splits it (and 1 ms of the quiet ones)
        Assert.Equal(new StutterReason(StutterCause.Disk, "", 161), Assert.Single(e.Judge(S)));

        for (double t = 97_000; t < 99_900; t += 100) e.Disk.Add(new(t, t + 60)); // this game reads all the time
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void FullMemoryIsNamedOnlyWhileItIsReadBackFromTheDisk()
    {
        var e = Quiet();
        e.Pc.Add(new(100_100, 0x4, 1800, 98, false, 2, 300, 0));
        Assert.Empty(e.Judge(S));
        e.Pc.Add(new(100_500, 0x4, 1800, 98, false, 2, 320, 5000));
        Assert.Equal(new StutterReason(StutterCause.Memory, "", 320), Assert.Single(e.Judge(S)));
    }

    [Fact]
    public void TheCardsPowerLimitIsNormalUnlessItsClockFellAndHeatIsNamedWhenItStarts()
    {
        var e = Quiet(); // the power limit bit is on all along
        e.Pc.Add(new(100_100, 0x4, 1300, 97));
        Assert.Equal(new StutterReason(StutterCause.GpuLimit, "power"), Assert.Single(e.Judge(S)));

        e = Quiet();
        e.Pc.Add(new(100_100, 0x40, 1700, 97));
        Assert.Equal(new StutterReason(StutterCause.GpuLimit, "heat"), Assert.Single(e.Judge(S)));
        e.Pc.RemoveAll(p => p.At < 100_000);
        for (double t = 90_000; t < 98_000; t += 1000) e.Pc.Add(new(t, 0x40, 1700, 97)); // hot the whole session: that isn't about this stutter
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void AHotProcessorIsNamedWhenItStarts()
    {
        var e = Quiet();
        e.Pc.Add(new(100_100, 0, 1800, 98, true));
        Assert.Equal(StutterCause.CpuLimit, Assert.Single(e.Judge(S)).Cause);
    }

    [Fact]
    public void ABusyProgramIsNamedOnlyWithTheProcessorFull()
    {
        var e = Quiet();
        e.Cpu.Add(new(99_950, 100_200, 70, [("backup.exe", 45)]));
        Assert.Empty(e.Judge(S));
        e.Cpu.Add(new(99_950, 100_200, 99, [("backup.exe", 45), ("Discord.exe", 3)]));
        Assert.Equal(new StutterReason(StutterCause.Program, "backup.exe", 45), Assert.Single(e.Judge(S)));
        Assert.Empty(e.Judge(new(103_000, 103_100, 100))); // it was over by then

        e.Cpu = e.Cpu.Where(c => c.From >= 99_950).ToList();
        Assert.Empty(e.Judge(S)); // nothing before to compare with
        for (double t = 90_000; t < 99_900; t += 250) e.Cpu.Add(new(t, t + 250, 99, [("backup.exe", 40)]));
        Assert.Empty(e.Judge(S)); // like that all session
    }

    [Fact]
    public void LostPingsAreNamedTheRouterFirstAndOneAloneIsNot()
    {
        var e = Quiet();
        Lose(e, "1.1.1.1", 100_050);
        Assert.Empty(e.Judge(S));
        Lose(e, "1.1.1.1", 100_050, 100_800); // as the watch sends them: half a second waiting, then a quarter
        Assert.Equal(new StutterReason(StutterCause.Network, "1.1.1.1", 2), Assert.Single(e.Judge(S)));
        Lose(e, "", 100_050, 100_800);
        Assert.Equal("", Assert.Single(e.Judge(S)).Name);
    }

    /// <summary>The replies of the seconds around the stutter gone, and these probes without one instead.</summary>
    static void Lose(StutterEvidence e, string target, params double[] at)
    {
        e.Probes.RemoveAll(p => p.Target == target && p.At >= at[0] && p.At <= at[^1] + 750);
        e.Probes.AddRange(at.Select(t => new Probe(t, target, null)));
    }

    [Fact]
    public void AConnectionThatIsAlwaysLikeThatIsNotNamed()
    {
        var e = Quiet();
        e.Probes = e.Probes.Select((p, i) => i % 12 < 2 ? p with { Ms = null } : p).ToList(); // one in six lost, all along
        Assert.True(e.Probes.Count(p => p.Target == "" && p.At is >= 99_000 and <= 101_180 && p.Ms is null) >= 1);
        e.Probes.Add(new(100_060, "", null));
        Assert.Empty(e.Judge(S));

        e = Quiet();
        e.Probes.Add(new(95_000, "1.1.1.1", 230)); // it was that slow a moment ago too
        e.Probes.Add(new(100_050, "1.1.1.1", 240));
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void ASlowReplyIsNamedAndAPingThatNeverWorkedIsNoLoss()
    {
        var e = Quiet();
        e.Probes.Add(new(100_050, "1.1.1.1", 240));
        Assert.Equal(new StutterReason(StutterCause.Network, "1.1.1.1|slow", 240), Assert.Single(e.Judge(S)));

        e = Quiet();
        e.Probes = e.Probes.Select(p => p with { Ms = null }).ToList(); // a firewall refuses them: every one is "lost"
        Assert.Empty(e.Judge(S));
    }

    [Fact]
    public void TwoAtOnceAreBothNamed()
    {
        var e = Quiet();
        e.Disk.Add(new(100_000, 100_170));
        e.Cpu.Add(new(99_950, 100_200, 99, [("backup.exe", 45)]));
        Assert.Equal([StutterCause.Disk, StutterCause.Program], e.Judge(S).Select(r => r.Cause));
    }

    [Fact]
    public void OldSamplesAreDropped()
    {
        var e = Quiet();
        e.Trim(140_000);
        Assert.Equal((0, 0, 0), (e.Cpu.Count, e.Pc.Count, e.Probes.Count));
    }

    // ---------- the report ----------

    static readonly DateTime Day = new(2026, 12, 25, 21, 0, 0);
    static SessionStutters Report(StutterLog log, bool measured = true, StutterPing ping = StutterPing.Off, params double[] resets) => log.Report(measured, ping, resets, ms => Day.AddMilliseconds(ms));

    [Fact]
    public void TheReportCountsPerCauseAndSaysWhen()
    {
        var log = new StutterLog();
        foreach (var at in new[] { 1000.0, 5000, 9000 }) log.Add(new(at, at + 100, 100), [new(StutterCause.Network, "", 3)]);
        log.Add(new(12_000, 12_180, 180), []);
        var r = Report(log);
        Assert.Equal((4, 3), (r.Count, Assert.Single(r.Causes).Count));
        Assert.Equal(Day.AddSeconds(12), r.List[^1].Time);
        Assert.Equal(180, r.List[^1].Ms);
        Assert.Equal("4 stutters; 3 together with a network drop", Txt.GameStutterSummary(r));
        Assert.Equal("The network lost packets: the router didn't answer in time 3 times.", Txt.GameStutterWhat(r.List[0].Reasons[0]));
    }

    [Fact]
    public void NothingFoundNothingMeasuredAndNothingKnownAreThreeDifferentThings()
    {
        Assert.Equal(Txt.GameStutterNone, Txt.GameStutterSummary(Report(new())));
        var log = new StutterLog();
        log.Add(S, []);
        Assert.Equal("1 stutter; it isn't known what happened", Txt.GameStutterSummary(Report(log)));
        var none = Report(log, measured: false);
        Assert.Equal((false, 0, 0), (none.Measured, none.Count, none.List.Count));
        Assert.Equal(Txt.GameStutterNotMeasured, Txt.GameStutterSummary(none));
    }

    [Fact]
    public void ADropOrADriverResetAroundItIsNamedAndOneElsewhereIsNot()
    {
        var log = new StutterLog();
        log.Add(S, []);
        log.Add(new(200_000, 200_100, 100), []);
        log.Dropped(40_000, 100_050, "Mouse", link: false); // some time in a minute says nothing
        log.Dropped(97_000, 100_050, "Headphones", link: false);
        var r = Report(log, resets: 203_000);
        Assert.Equal(new StutterReason(StutterCause.Device, "Headphones"), Assert.Single(r.List[0].Reasons));
        Assert.Equal(StutterCause.DriverReset, Assert.Single(r.List[1].Reasons).Cause);
        Assert.Empty(Report(log, resets: 150_000).List[1].Reasons);
        Assert.Equal([StutterCause.Device], r.NotWatched); // the mouse's drop couldn't be placed: said, not hidden
        Assert.Empty(Report(new()).NotWatched);
    }

    [Fact]
    public void ALinkThatWentDownIsTheNetworkNotADevice()
    {
        var log = new StutterLog();
        log.Add(S, []);
        log.Dropped(99_000, 100_050, "Wi-Fi", link: true);
        var why = Assert.Single(Report(log).List[0].Reasons);
        Assert.Equal((StutterCause.Network, "The network link Wi-Fi went down."), (why.Cause, Txt.GameStutterWhat(why)));
    }

    [Fact]
    public unsafe void APresentIsReadFromBothKindsOfGameAndATestPresentIsNoFrame()
    {
        var data = stackalloc byte[16];
        var record = stackalloc byte[112];
        ulong? Read(bool wide, uint flags, int pid = 7, bool dxgi = true)
        {
            new Span<byte>(data, 16).Clear(); new Span<byte>(record, 112).Clear();
            *(uint*)data = 0x1234;
            *(uint*)(data + (wide ? 8 : 4)) = flags;
            *(int*)(data + (wide ? 12 : 8)) = 1; // vsync: next to the flags, and not one of them
            *(ushort*)(record + 4) = (ushort)(wide ? 0x40 : 0x20);
            *(int*)(record + 12) = 7;
            *(Guid*)(record + 24) = dxgi ? new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9") : new("802EC45A-1E99-4B83-9920-87C98277BA9D");
            *(ushort*)(record + 86) = (ushort)(wide ? 16 : 12);
            *(byte**)(record + 96) = data;
            return StutterTrace.Present(record, pid);
        }
        foreach (var wide in new[] { true, false })
        {
            Assert.Equal(0x1234ul, Read(wide, 0));
            Assert.Equal(0x1234ul, Read(wide, 0x200)); // tearing allowed
            Assert.Null(Read(wide, 1));
            Assert.Null(Read(wide, 0, pid: 8));
        }
        Assert.Equal(0ul, Read(true, 1, dxgi: false));
    }

    [Theory]
    [InlineData(false, 10_000, true)]
    [InlineData(false, 9_000, false)]  // a launcher's window, or a game closed at once
    [InlineData(true, 60_000, false)]  // the watch stopped on an error
    public void NoStuttersIsSaidOnlyOfAGameThatWasWatched(bool failed, double judged, bool measured) => Assert.Equal(measured, StutterWatch.Measured(failed, judged));

    [Fact]
    public void HowMuchWasLookedAtIsKnown()
    {
        var f = Play(10, 9_000);
        f.Take(9_000);
        Assert.InRange(f.JudgedMs, 5_000, 6_000);
        Assert.Equal(0, new StutterFinder().JudgedMs);
    }

    [Fact]
    public void ALongFreezeCountsOnlyWithSomethingThatBroke()
    {
        var log = new StutterLog();
        log.Add(new(10_000, 14_000, 4000, Frozen: true), [new(StutterCause.Disk, "", 900)]); // a level loading reads the disk too
        Assert.Equal(0, Report(log).Count);
        Assert.Equal(1, Report(log, resets: 12_000).Count);
    }

    [Fact]
    public void TheListKeepsTheLongestInOrderAndTheCountIsWhole()
    {
        var log = new StutterLog();
        for (var i = 0; i < StutterLog.MaxKept + 25; i++) log.Add(new(i * 1000, i * 1000 + 50 + i, 50 + i), []);
        var r = Report(log);
        Assert.Equal((StutterLog.MaxKept + 25, StutterLog.MaxListed), (r.Count, r.List.Count));
        Assert.Equal(50 + StutterLog.MaxKept - StutterLog.MaxListed, r.List[0].Ms);
        Assert.Equal(r.List.OrderBy(s => s.Time), r.List);
        var counts = r.CountsOnly();
        Assert.Equal((r.Count, 0), (counts.Count, counts.List.Count));
    }

    [Fact]
    public void TheSessionReportCarriesThemToTheFileTheSummaryAndTheGamesHistory()
    {
        var log = new StutterLog();
        log.Add(S, [new(StutterCause.Program, "backup.exe", 45)]);
        var rec = new SessionRecorder("Default", live: false) { Stutters = Report(log) };
        var r = rec.Build(DateTime.Now, []);
        Assert.Contains("1 stutter", r.Summary);
        var json = System.Text.Json.JsonSerializer.Serialize(new GameHistoryFile { Games = { ["game"] = [new GameSessionSummary { Stutters = r.Stutters!.CountsOnly() }] } }, GovernorJson.Default.GameHistoryFile);
        var back = System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GameHistoryFile)!.Games["game"][0].Stutters!;
        Assert.Equal((1, StutterCause.Program, 0), (back.Count, back.Causes[0].Cause, back.List.Count));
        Assert.Null(new SessionRecorder("Default", live: false).Build(DateTime.Now, []).Stutters);
    }

    [Fact]
    public void TheBusiestProgramsAreOutsideTheGameAndAddedUpByName()
    {
        static ProcessEntry P(int pid, string name, long cpuMs) => new(pid, 0, name, 1, 8, 0, 1, 0, [], cpuMs * 10_000);
        var top = StutterWatch.Busiest([P(1, "game.exe", 0), P(2, "a.exe", 100), P(3, "a.exe", 0), P(4, "b.exe", 0)],
            [P(1, "game.exe", 900), P(2, "a.exe", 300), P(3, "a.exe", 100), P(4, "b.exe", 50)], 1000, [1]);
        Assert.Equal([("a.exe", 30), ("b.exe", 5)], top);
    }

    [Theory]
    [InlineData("1.1.1.1", true)]
    [InlineData("example.com", true)]
    [InlineData("http://example.com", false)]
    [InlineData("", false)]
    public void ThePingIsOffByDefaultAndItsAddressIsChecked(string host, bool valid)
    {
        Assert.False(new GovernorConfig().General.StutterPing);
        var c = new GovernorConfig { General = { StutterPingHost = host } };
        Assert.Equal(!valid, Validation.Problems(c, CpuTopology.Current).Contains(Txt.GameStutterPingInvalid));
    }
}
