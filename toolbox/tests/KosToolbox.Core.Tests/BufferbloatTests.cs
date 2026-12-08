using KosToolbox.Core.Latency;
using Xunit;

namespace KosToolbox.Core.Tests;

public class BufferbloatTests
{
    [Fact]
    public void StatsTakeTheMedianThe95thPercentileAndTheLosses()
    {
        var s = Bufferbloat.Stats(new double?[] { 10, null, 12, 11, 30, null, 13, 14, 12, 11, 10, 12 });
        Assert.Equal(12, s.Sent);
        Assert.Equal(10, s.Received);
        Assert.Equal(12, s.MedianMs);                 // 10 10 11 11 12 12 12 13 14 30
        Assert.Equal(22.8, s.P95Ms!.Value, 6);        // rank 8.55 between 14 and 30
        Assert.Equal(100 * 2 / 12.0, s.LossPercent, 6);
        var none = Bufferbloat.Stats(new double?[] { null, null });
        Assert.Null(none.MedianMs);
        Assert.Equal(100, none.LossPercent);
        Assert.Equal(0, Bufferbloat.Stats(Array.Empty<double?>()).LossPercent);
    }

    [Theory]
    [InlineData(0, BloatGrade.APlus)]
    [InlineData(4.9, BloatGrade.APlus)]
    [InlineData(5, BloatGrade.A)]
    [InlineData(29.9, BloatGrade.A)]
    [InlineData(30, BloatGrade.B)]
    [InlineData(60, BloatGrade.C)]
    [InlineData(199, BloatGrade.C)]
    [InlineData(200, BloatGrade.D)]
    [InlineData(400, BloatGrade.F)]
    public void TheScale(double added, BloatGrade grade) => Assert.Equal(grade, Bufferbloat.Grade(added));

    static BloatStats S(double median, int sent = 80, int received = 80) => new(sent, received, median, median + 5);

    [Fact]
    public void AddedLatencyAndTheGradeOfALoadedPhase()
    {
        Assert.Equal(45, Bufferbloat.Added(S(15), S(60)));
        Assert.Equal(0, Bufferbloat.Added(S(15), S(12)));  // faster under load is still nothing added
        Assert.Null(Bufferbloat.Added(new BloatStats(80, 0, null, null), S(12)));
        Assert.Equal(BloatGrade.B, Bufferbloat.GradeOf(S(15), S(60)));
        // a queue that drops a tenth of the pings fails whatever the replies that came back say
        Assert.Equal(BloatGrade.F, Bufferbloat.GradeOf(S(15), S(16, received: 70)));
        // losses that were there at idle too aren't the load's
        Assert.Equal(BloatGrade.APlus, Bufferbloat.GradeOf(S(15, received: 68), S(16, received: 70)));
        Assert.Equal(BloatGrade.F, Bufferbloat.GradeOf(S(15), new BloatStats(80, 0, null, null)));
    }

    [Fact]
    public void ThroughputAndWhereTheQueueIs()
    {
        Assert.Equal(80, Bufferbloat.Mbps(0, 200_000_000, 20), 6);
        Assert.Equal(0, Bufferbloat.Mbps(500, 100, 20));   // a counter that went back (adapter reset)
        Assert.Equal(0, Bufferbloat.Mbps(0, 100, 0));
        Assert.True(Bufferbloat.LocalLinkQueues(S(2), S(20)));
        Assert.False(Bufferbloat.LocalLinkQueues(S(2), S(10)));
        Assert.Equal(2.5, Bufferbloat.Percentile(new double[] { 1, 2, 3, 4 }, 0.5), 6);
    }
}
