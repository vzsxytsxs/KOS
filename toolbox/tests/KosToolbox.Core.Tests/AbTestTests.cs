using KosToolbox.Core.Latency;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

public class AbTestTests
{
    // Synthetic runs: a level with a fixed ±noise pattern, so every test is exact.
    static double[] Runs(double level, double noise, int n = 8) =>
        Enumerable.Range(0, n).Select(i => level + noise * ((i * 7 % 5) - 2) / 2.0).ToArray();

    [Fact]
    public void SameLevelIsNoDifference()
    {
        var r = AbTest.Compare(AbTest.AverageFps, Runs(240, 6), Runs(240, 6).Reverse().ToArray());
        Assert.Equal(AbVerdict.NoDifference, r.Verdict);
        Assert.True(r.PValue > 0.5);
        Assert.Equal(Evidence.Placebo, AbTest.EvidenceOf(new[] { r }));
    }

    [Fact]
    public void ClearFpsGainIsBetterAndProven()
    {
        var r = AbTest.Compare(AbTest.AverageFps, Runs(200, 4), Runs(220, 4));
        Assert.Equal(AbVerdict.Better, r.Verdict);
        Assert.InRange(r.ChangePercent, 9.9, 10.1);
        Assert.True(r.CiLowPercent > 5 && r.CiHighPercent < 15);
        Assert.True(r.PValue < 0.01);
        Assert.Equal(Evidence.Proven, AbTest.EvidenceOf(new[] { r }));
    }

    [Fact]
    public void LowerFrameTimeIsBetter()
    {
        var r = AbTest.Compare(AbTest.FrameTime, Runs(5.0, 0.05), Runs(4.5, 0.05));
        Assert.Equal(AbVerdict.Better, r.Verdict);
        Assert.True(r.ChangePercent < 0);
    }

    [Fact]
    public void FpsLossIsWorseAndNeverMoreThanPlacebo()
    {
        var worse = AbTest.Compare(AbTest.Low1Fps, Runs(150, 2), Runs(135, 2));
        var better = AbTest.Compare(AbTest.AverageFps, Runs(200, 2), Runs(230, 2));
        Assert.Equal(AbVerdict.Worse, worse.Verdict);
        Assert.Equal(AbVerdict.Better, better.Verdict);
        Assert.Equal(Evidence.Placebo, AbTest.EvidenceOf(new[] { better, worse }));
    }

    [Fact]
    public void ConsistentButTinyChangeIsNoDifference()
    {
        // +1 % with almost no noise: real, but below the practical threshold.
        var r = AbTest.Compare(AbTest.AverageFps, Runs(300, 0.2), Runs(303, 0.2));
        Assert.True(r.PValue < 0.05);
        Assert.Equal(AbVerdict.NoDifference, r.Verdict);
    }

    [Fact]
    public void SmallClearGainIsMarginal()
    {
        var r = AbTest.Compare(AbTest.AverageFps, Runs(200, 0.5), Runs(206, 0.5));
        Assert.Equal(AbVerdict.Better, r.Verdict);
        Assert.Equal(Evidence.Marginal, AbTest.EvidenceOf(new[] { r }));
    }

    [Fact]
    public void OneOutlierRunDoesNotMakeAVerdict()
    {
        var r = AbTest.Compare(AbTest.AverageFps, new double[] { 100, 101, 99, 100, 100, 101 }, new double[] { 100, 99, 101, 100, 160, 99 });
        Assert.Equal(AbVerdict.NoDifference, r.Verdict);
    }

    [Fact]
    public void NoisyRunsHideASmallGain()
    {
        var r = AbTest.Compare(AbTest.AverageFps, Runs(200, 30, 6), Runs(206, 30, 6));
        Assert.Equal(AbVerdict.NoDifference, r.Verdict);
    }

    [Fact]
    public void TooFewRunsIsNotMeasured()
    {
        var r = AbTest.Compare(AbTest.AverageFps, Runs(200, 1, 4), Runs(260, 1, 8));
        Assert.Equal(AbVerdict.NotEnoughRuns, r.Verdict);
        Assert.Equal(Evidence.NotMeasured, AbTest.EvidenceOf(new[] { r }));
        Assert.Equal(Evidence.NotMeasured, AbTest.EvidenceOf(Array.Empty<AbResult>()));
    }

    [Fact]
    public void SameRunsGiveTheSameAnswer()
    {
        var x = AbTest.Compare(AbTest.Sleep1, Runs(1.5, 0.3), Runs(1.2, 0.3));
        var y = AbTest.Compare(AbTest.Sleep1, Runs(1.5, 0.3), Runs(1.2, 0.3));
        Assert.Equal(x, y);
    }

    [Fact]
    public void FrameMetricsComeFromTheCapture()
    {
        var s = FrameStats.Of(Enumerable.Repeat(4.0, 990).Concat(Enumerable.Repeat(10.0, 10)).ToArray())!;
        var m = AbTest.FromFrames(s).ToDictionary(x => x.Metric.Key, x => x.Value);
        Assert.Equal(s.AverageFps, m["avg-fps"]);
        Assert.Equal(s.P1LowFps, m["low1-fps"]);
        Assert.Equal(4.0, m["frametime"]);
    }

    [Fact]
    public void MedianAndSpread()
    {
        Assert.Equal(2.5, AbTest.Median(new double[] { 4, 1, 3, 2 }));
        Assert.Equal(1, AbTest.Spread(new double[] { 1, 2, 3, 4, 100 }));
    }
    // A fake source: average FPS from a queue of values, recording when it ran relative to the apply step.
    static AbMeasure Fake(Queue<double> fps, List<string> log) => ct =>
    {
        log.Add("measure");
        return Task.FromResult<IReadOnlyList<(AbMetric, double)>>(new[] { (AbTest.AverageFps, fps.Dequeue()) });
    };

    [Fact]
    public async Task ASessionMeasuresAppliesOnceAndMeasuresAgain()
    {
        var log = new List<string>();
        var fps = new Queue<double>(Runs(200, 4).Concat(Runs(220, 4)));
        var o = await AbSession.RunAsync("sample", "on", "game.exe, 30 s", 8, Fake(fps, log), () => { log.Add("apply"); return Task.FromResult(true); },
            null, default, () => new DateTime(2026, 12, 4), before: "Off");
        Assert.NotNull(o);
        Assert.Equal(Enumerable.Repeat("measure", 8).Append("apply").Concat(Enumerable.Repeat("measure", 8)), log);
        Assert.Equal(AbVerdict.Better, o!.Results.Single().Verdict);
        Assert.Equal(Evidence.Proven, o.Evidence);
        using var doc = System.Text.Json.JsonDocument.Parse("{" + o.EvidenceJson() + "}");
        var ev = doc.RootElement.GetProperty("evidence");
        Assert.Equal("proven", ev.GetProperty("level").GetString());
        Assert.StartsWith("A/B 2026-12-04, option \"on\" (was \"Off\"), game.exe, 30 s, 8+8 runs: Average FPS +10.0 % (95 % interval +", ev.GetProperty("note").GetString());
    }

    [Fact]
    public async Task NothingMeasuredGivesNoEvidenceLine()
    {
        // every run broken (NaN): not measured, and no "placebo" line to copy into the catalog
        var o = await AbSession.RunAsync("sample", "on", "dpc", 5, _ => Task.FromResult<IReadOnlyList<(AbMetric, double)>>(new[] { (AbTest.DpcMax, double.NaN) }),
            () => Task.FromResult(true), null, default);
        Assert.Equal(Evidence.NotMeasured, o!.Evidence);
        Assert.Null(o.EvidenceJson());
    }

    [Fact]
    public void OnlyOneLatencyTraceRunsAtATime()
    {
        // the session name is shared: a second Start would silently stop the first trace, so it is refused before touching ETW
        Assert.True(LatencyTrace.TryEnter());
        try
        {
            Assert.True(LatencyTrace.Running);
            Assert.Equal(KosToolbox.Core.Text.Txt.LatencyTraceBusy, Assert.Throws<InvalidOperationException>(LatencyTrace.Start).Message);
            Assert.False(LatencyTrace.TryEnter());
        }
        finally { LatencyTrace.Leave(); }
        Assert.False(LatencyTrace.Running);
    }

    [Fact]
    public async Task NothingAppliedMeansNoAfterRunsAndNoOutcome()
    {
        var log = new List<string>();
        var o = await AbSession.RunAsync("sample", "on", "timer", 5, Fake(new Queue<double>(Runs(200, 1, 5)), log), () => Task.FromResult(false), null, default);
        Assert.Null(o);
        Assert.Equal(5, log.Count);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(31)]
    public async Task RunsOutsideTheRangeAreRefused(int runs) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => AbSession.RunAsync("s", "on", "t", runs, Fake(new Queue<double>(), new List<string>()), () => Task.FromResult(true), null, default));

    [Fact]
    public async Task SourcesTurnTheirReportsIntoMetrics()
    {
        var timer = await AbSession.Timer(_ => new SleepRun(0, 15.6, 1.9, 1, 3, 0.2, Array.Empty<double>()))(default);
        Assert.Equal((AbTest.Sleep1, 1.9), timer.Single());
        var frames = await AbSession.Frames(_ => Task.FromResult(new FrameReport("g.exe", 100, 1, 144, 100, 80, 6.9, 20, 0, Array.Empty<PresentModeShare>(), 0, Array.Empty<double>())))(default);
        Assert.Equal(new[] { 144.0, 100, 80, 6.9 }, frames.Select(f => f.Value));
        var row = new LatencyRow("a.sys", new RunTimes(1, 50, 1), new RunTimes(1, 120, 1));
        var dpc = await AbSession.Dpc(_ => Task.FromResult(new LatencyReport(TimeSpan.FromSeconds(1), 0, 0, 0, new[] { row }, Array.Empty<LatencyRow>(), 0, Array.Empty<FaultRow>())))(default);
        Assert.Equal((AbTest.DpcMax, 120.0), dpc.Single());
        var empty = await AbSession.Dpc(_ => Task.FromResult(new LatencyReport(TimeSpan.FromSeconds(1), 0, 0, 0, Array.Empty<LatencyRow>(), Array.Empty<LatencyRow>(), 0, Array.Empty<FaultRow>())))(default);
        Assert.True(double.IsNaN(empty.Single().Value));   // a trace that saw no driver is a broken run, never 0 µs
    }
}
