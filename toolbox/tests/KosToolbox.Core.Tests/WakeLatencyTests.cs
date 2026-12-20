using KosToolbox.Core.Latency;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The real run asks this process whether it holds a timer-resolution request, so it runs alone: on the CI runner Media Foundation
/// holds one while the KOS Video tests encode, cut or play (KosVideoEditTests, VideoNetworkTests), and a test beside it saw 0.
/// </summary>
[CollectionDefinition(nameof(ProcessTimerResolution), DisableParallelization = true)]
public sealed class ProcessTimerResolution;

[Collection(nameof(ProcessTimerResolution))]
public class WakeLatencyTests
{
    [Fact]
    public void StatisticsOfTheLateness()
    {
        // 1000 wakes: 990 at 10 µs, 9 at 200 µs, one at 5000 µs
        var v = Enumerable.Repeat(10.0, 990).Concat(Enumerable.Repeat(200.0, 9)).Append(5000).ToList();
        var s = WakeLatency.Stats(v)!;
        Assert.Equal(1000, s.Count);
        Assert.Equal((990 * 10 + 9 * 200 + 5000) / 1000.0, s.MeanUs, 6);
        Assert.Equal(10, s.P50Us);
        Assert.Equal(10 + (200 - 10) * 0.01, s.P99Us, 6);      // rank 989.01: between the last 10 and the first 200
        Assert.Equal(200 + (5000 - 200) * 0.001, s.P999Us, 6); // rank 998.001
        Assert.Equal(5000, s.MaxUs);
        Assert.Null(WakeLatency.Stats(Array.Empty<double>()));
    }

    [Fact]
    public void ARunGroupsByProcessorAndTotalsThemAll()
    {
        var run = new WakeRun(new[] { (0, new[] { 10.0, 20, 30 }), (3, new[] { 100.0 }) });
        Assert.Equal(4, run.All!.Count);
        Assert.Equal(100, run.All.MaxUs);
        Assert.Equal(new[] { 0, 3 }, run.Cpus.Select(c => c.Cpu));
        Assert.Equal(20, run.Cpus.First().Stats.P50Us);
    }

    [Fact]
    public async Task TheAbSourceGivesThe99thPercentileAndTheMeanOfAllProcessors()
    {
        var run = new WakeRun(new[] { (0, Enumerable.Range(1, 100).Select(i => (double)i).ToArray()), (1, new[] { 1000.0 }) });
        var values = (await AbSession.Wake(_ => run)(CancellationToken.None)).ToDictionary(v => v.Metric, v => v.Value);
        Assert.Equal(run.All!.P99Us, values[AbTest.WakeP99]);
        Assert.Equal(run.All.MeanUs, values[AbTest.WakeMean]);
        Assert.NotEqual(values[AbTest.WakeP99], values[AbTest.WakeMean]);
        var empty = (await AbSession.Wake(_ => new WakeRun(Array.Empty<(int, double[])>()))(CancellationToken.None)).ToList();
        Assert.All(empty, v => Assert.True(double.IsNaN(v.Value))); // nothing measured is a broken run, left out of the comparison
    }

    [Fact]
    public void ARealShortRunOnTheFirstProcessorStaysPinnedAndRestoresNothingGlobal()
    {
        var run = WakeLatency.Run(50, CancellationToken.None, new[] { 0 });
        var (cpu, lateness) = Assert.Single(run.PerCpu);
        Assert.Equal(0, cpu);
        Assert.Equal(50, lateness.Length);
        Assert.All(lateness, l => Assert.InRange(l, 0, 200_000)); // never early, never absurd
        // The run asked for no timer resolution: this process has no request to give back. Asked of this process itself, not read off the
        // global resolution, which another program (a VM starting, a browser, a game) can change during the run.
        Assert.Equal(TimerResolutionNotSet, NtSetTimerResolution(0, false, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => WakeLatency.Run(0, CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => WakeLatency.Run(10, cancelled.Token, new[] { 0 }));
    }

    const int TimerResolutionNotSet = unchecked((int)0xC0000245); // STATUS_TIMER_RESOLUTION_NOT_SET: a release without a request of this process
    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    static extern int NtSetTimerResolution(uint desired, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] bool set, out uint current);
}
