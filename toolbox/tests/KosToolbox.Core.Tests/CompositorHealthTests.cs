using System.Text.Json;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

public class CompositorHealthTests
{
    const double Hz240 = 1000.0 / 240, Hz60 = 1000.0 / 60;

    /// <summary>Frames on one monitor at refreshes <paramref name="start"/>, +<paramref name="step"/>…; the ones in <paramref name="late"/> land one refresh late.</summary>
    static List<CompositorFrame> Frames(int count, int step = 1, double period = Hz240, ISet<int>? late = null, double compose = 0.6, int target = 1, long start = 1000)
    {
        var list = new List<CompositorFrame>();
        for (var i = 0; i < count; i++)
        {
            var r = start + i * step;
            var isLate = late?.Contains(i) == true;
            list.Add(new CompositorFrame(target, r, isLate ? r + 1 : r, compose, period, isLate ? period : -0.01));
        }
        return list;
    }

    static CompositorReading Judge(List<CompositorFrame> f, double cpu = 0.05, double thread = 0.02, double stuck = 0, bool available = true) =>
        CompositorHealth.Judge(f, available, cpu, thread, stuck);

    [Fact]
    public void AnIdleDesktopWithSparseLateFramesIsGood()
    {
        // the item 0 probe: an idle desktop composes now and then and about one in five lands a refresh late
        var r = Judge(Frames(44, step: 20, late: new HashSet<int> { 3, 9, 15, 21, 27, 33, 39, 40 }));
        Assert.Equal(CompositorState.Good, r.State);
        Assert.Equal(0, r.Continuous);
        Assert.Equal(1, r.WorstLateRefreshes);
    }

    [Fact]
    public void BackToBackFramesLateOverTheShareAreDegraded()
    {
        var some = Judge(Frames(101, late: Enumerable.Range(0, 9).Select(i => i * 10 + 5).ToHashSet())); // 9 of 100 back-to-back frames late
        Assert.Equal(CompositorState.Good, some.State);
        Assert.Equal(100, some.Continuous);
        Assert.Equal(9, some.Late);
        var many = Judge(Frames(101, late: Enumerable.Range(0, 10).Select(i => i * 10 + 5).ToHashSet()));
        Assert.Equal((CompositorState.Degraded, CompositorWhy.LateFrames), (many.State, many.Why));
    }

    [Fact]
    public void TooFewBackToBackFramesAreNotJudged()
    {
        var r = Judge(Frames(CompositorHealth.MinFrames, late: Enumerable.Range(1, 40).ToHashSet())); // 59 back-to-back frames, most late
        Assert.Equal(CompositorHealth.MinFrames - 1, r.Continuous);
        Assert.Equal(CompositorState.Good, r.State);
    }

    [Fact]
    public void VrrMovingTheRefreshIsNotLate()
    {
        // with VRR the frame can reach the screen on a later refresh count while on time: under half a period after the meant refresh
        var vrr = Enumerable.Range(0, 200).Select(i => new CompositorFrame(1, 1000 + i, 1000 + i + 1, 0.6, Hz240, Hz240 / 3)).ToList();
        var r = Judge(vrr);
        Assert.Equal(0, r.Late);
        Assert.Equal(CompositorState.Good, r.State);
        Assert.False(CompositorHealth.IsLate(new CompositorFrame(1, 5, 6, 0.5, Hz240, Hz240 / 2 - 0.01)));
        Assert.True(CompositorHealth.IsLate(new CompositorFrame(1, 5, 6, 0.5, Hz240, Hz240 / 2)));
        Assert.False(CompositorHealth.IsLate(new CompositorFrame(1, 5, 5, 0.5, Hz240, Hz240))); // same refresh: on time whatever the clock says
    }

    [Fact]
    public void EachMonitorIsComparedWithItsOwnClock()
    {
        // 6 ms after the meant refresh is late at 240 Hz but on time at 60 Hz
        Assert.True(CompositorHealth.IsLate(new CompositorFrame(1, 5, 6, 0.5, Hz240, 6)));
        Assert.False(CompositorHealth.IsLate(new CompositorFrame(2, 5, 6, 0.5, Hz60, 6)));
        // two monitors whose refresh counters overlap: back-to-back is decided per monitor, not across them
        var a = Frames(100, step: 4, target: 1, start: 1000);     // 60 fps video on a 240 Hz monitor: not back to back
        var b = Frames(100, step: 4, target: 2, start: 1001);     // the same on another monitor, counters interleaved with the first
        var both = Judge(a.Concat(b).ToList());
        Assert.Equal(2, both.Monitors);
        Assert.Equal(0, both.Continuous);
        var sixty = Frames(100, period: Hz60, target: 2, late: Enumerable.Range(0, 20).Select(i => i * 5).ToHashSet());
        var mixed = Judge(a.Concat(sixty).ToList());
        Assert.Equal(99, mixed.Continuous);
        Assert.Equal((CompositorState.Degraded, CompositorWhy.LateFrames), (mixed.State, mixed.Why));
    }

    [Fact]
    public void SlowCompositionIsDegraded()
    {
        var fine = Judge(Frames(30, compose: Hz240 * 0.49));
        Assert.Equal(CompositorState.Good, fine.State);
        var slow = Judge(Frames(30, compose: Hz240 * 0.5));
        Assert.Equal((CompositorState.Degraded, CompositorWhy.SlowCompose), (slow.State, slow.Why));
        Assert.Equal(Math.Round(Hz240 * 0.5, 3), slow.ComposeAvgMs);
    }

    [Fact]
    public void ABusyCompositorIsDegraded()
    {
        Assert.Equal(CompositorState.Good, Judge(Frames(10), thread: 0.59, cpu: 0.99).State);
        Assert.Equal((CompositorState.Degraded, CompositorWhy.BusyThread), (Judge(Frames(10), thread: 0.6).State, Judge(Frames(10), thread: 0.6).Why));
        var process = Judge(Frames(10), thread: 0.3, cpu: 1.0);
        Assert.Equal((CompositorState.Degraded, CompositorWhy.BusyProcess), (process.State, process.Why));
    }

    [Fact]
    public void StuckFramesOrSpinningWithoutFramesAreStalled()
    {
        Assert.Equal(CompositorState.Good, Judge(Frames(10), stuck: 1.99).State);
        var stuck = Judge(Frames(10), stuck: 2);
        Assert.Equal((CompositorState.Stalled, CompositorWhy.Stuck), (stuck.State, stuck.Why));
        var spinning = Judge(new(), thread: 0.95);
        Assert.Equal((CompositorState.Stalled, CompositorWhy.BusyWithoutFrames), (spinning.State, spinning.Why));
        // without frame statistics no frames proves nothing: busy, not stalled
        Assert.Equal((CompositorState.Degraded, CompositorWhy.BusyThread), (Judge(new(), thread: 0.95, available: false).State, Judge(new(), thread: 0.95, available: false).Why));
        // drawing frames while busy: degraded, not stalled
        Assert.Equal(CompositorState.Degraded, Judge(Frames(5), thread: 0.97).State);
    }

    [Fact]
    public void DegradedNeedsTwoReadingsInARow()
    {
        CompositorReading Late() => Judge(Frames(101, late: Enumerable.Range(0, 50).Select(i => i * 2).ToHashSet()));
        var once = Late();
        CompositorHealth.Settle(once, CompositorState.Good);
        Assert.Equal((CompositorState.Good, CompositorWhy.None), (once.State, once.Why));
        var twice = Late();
        CompositorHealth.Settle(twice, CompositorState.Degraded);
        Assert.Equal((CompositorState.Degraded, CompositorWhy.LateFrames), (twice.State, twice.Why));
        var afterStall = Late();
        CompositorHealth.Settle(afterStall, CompositorState.Stalled);
        Assert.Equal(CompositorState.Degraded, afterStall.State);
        var stalled = Judge(Frames(10), stuck: 3);
        CompositorHealth.Settle(stalled, CompositorState.Good);
        Assert.Equal(CompositorState.Stalled, stalled.State);
    }

    [Fact]
    public void LeakIsMemoryOrCpuForAWhile()
    {
        Assert.False(CompositorHealth.Leaking(CompositorHealth.LeakBytes - 1, CompositorHealth.LeakSeconds - 1));
        Assert.True(CompositorHealth.Leaking(CompositorHealth.LeakBytes, 0));
        Assert.True(CompositorHealth.Leaking(200L << 20, CompositorHealth.LeakSeconds));
    }

    [Fact]
    public void TheReadingRoundTripsThroughTheEnginesJson()
    {
        var r = Judge(Frames(101, late: Enumerable.Range(0, 20).ToHashSet()));
        (r.Pid, r.PrivateBytes, r.Mpo, r.Leak, r.At) = (1196, 123_456_789, true, true, new DateTime(2026, 12, 11, 23, 0, 0));
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(r, KosJson.Default.CompositorReading), KosJson.Default.CompositorReading)!;
        Assert.Equal(JsonSerializer.Serialize(r, KosJson.Default.CompositorReading), JsonSerializer.Serialize(back, KosJson.Default.CompositorReading));
        Assert.Equal(CompositorState.Degraded, back.State);
    }
}
