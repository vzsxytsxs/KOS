using KosToolbox.Core.Gpu;
using Xunit;

namespace KosToolbox.Core.Tests;

public class VfCurveEditTests
{
    const int Min = -1_000_000, Max = 1_000_000;

    // Stock curve: rises up to point 4 and stays flat at 1950 MHz.
    static readonly GpuVfPoint[] Points =
    {
        new(0, 700_000, 1_365_000, 0), new(1, 800_000, 1_600_000, 0), new(2, 900_000, 1_800_000, 0),
        new(3, 1_000_000, 1_900_000, 0), new(4, 1_043_000, 1_950_000, 0), new(5, 1_100_000, 1_950_000, 0), new(6, 1_200_000, 1_950_000, 0),
    };

    static Dictionary<int, int> Zero() => Points.ToDictionary(p => p.Index, _ => 0);
    static long Freq(Dictionary<int, int> d, int i) => Points[i].FrequencyKhz + d[i];

    [Fact]
    public void RaisingAPointFlattensThePointsAfterIt()
    {
        var d = VfCurveEdit.Move(Points, Zero(), new HashSet<int> { 4 }, 256_000, Min, Max);
        Assert.Equal(2_206_000, Freq(d, 4));
        Assert.Equal(2_206_000, Freq(d, 5));
        Assert.Equal(2_206_000, Freq(d, 6));
        Assert.Equal(0, d[3]); // to the left it doesn't change
    }

    [Fact]
    public void LoweringAPointLeavesTheOthersAlone()
    {
        var d = VfCurveEdit.Move(Points, Zero(), new HashSet<int> { 4 }, -30_000, Min, Max);
        Assert.Equal(-30_000, d[4]); // 1920, still above point 3
        Assert.Equal(0, d[5]);
        Assert.Equal(0, d[3]);
    }

    [Fact]
    public void PointsLoweredBelowAnEarlierPointStayAtItsLevel()
    {
        // Pulling the end of the curve below point 3 leaves everything flat at 1900 MHz.
        var d = VfCurveEdit.Move(Points, Zero(), new HashSet<int> { 4, 5, 6 }, -300_000, Min, Max);
        Assert.All(new[] { 4, 5, 6 }, i => Assert.Equal(1_900_000, Freq(d, i)));
        Assert.Equal(0, d[3]);
    }

    [Fact]
    public void FlattenRaisesOnlyWhatDropsBelowAnEarlierPoint()
    {
        var lowered = Zero();
        foreach (var i in new[] { 2, 3, 4, 5, 6 }) lowered[i] = -200_000;
        lowered[3] = 0; // Reset of point 3 only: the following ones can't stay below it
        var d = VfCurveEdit.Flatten(Points, lowered, Min, Max);
        Assert.Equal(-200_000, d[2]);
        Assert.Equal(1_900_000, Freq(d, 4));
        Assert.Equal(1_900_000, Freq(d, 6));
    }

    [Fact]
    public void TheSelectionMovesTogetherAndStopsAtTheDriverLimit()
    {
        var start = Zero();
        start[3] = 200_000;
        var d = VfCurveEdit.Move(Points, start, new HashSet<int> { 2, 3 }, 900_000, Min, 300_000);
        Assert.Equal(300_000, d[3]); // reached the maximum
        Assert.Equal(100_000, d[2]); // moved by the same amount (100 MHz)
    }

    [Fact]
    public void TheFirstPointAndAZeroMoveChangeNothing()
    {
        Assert.Equal(Zero(), VfCurveEdit.Move(Points, Zero(), new HashSet<int> { 0 }, 50_000, Min, Max));
        Assert.Equal(Zero(), VfCurveEdit.Move(Points, Zero(), new HashSet<int> { 3 }, 0, Min, Max));
    }

    // Measured layout of a GTX 1650 SUPER: a point every 6.25 mV, clocks in 15 MHz steps; flat at the top.
    static readonly GpuVfPoint[] Fine =
    {
        new(0, 700_000, 1_365_000, 0), new(1, 706_250, 1_395_000, 0), new(2, 712_500, 1_425_000, 0), new(3, 718_750, 1_455_000, 0),
        new(4, 725_000, 1_485_000, 0), new(5, 731_250, 1_500_000, 0), new(6, 737_500, 1_500_000, 0),
    };
    const int Step = 15_000;
    static Dictionary<int, int> FineZero() => Fine.ToDictionary(p => p.Index, _ => 0);
    static long[] Clocks(Dictionary<int, int> d) => Fine.Select(p => p.FrequencyKhz - p.DeltaKhz + (long)d[p.Index]).ToArray();

    [Fact]
    public void ShiftingRightGivesEachPointTheClockOfTheVoltageBelow()
    {
        var d = VfCurveEdit.Shift(Fine, FineZero(), 6_250, Step, Min, Max);
        Assert.Equal(new long[] { 1_365_000, 1_365_000, 1_395_000, 1_425_000, 1_455_000, 1_485_000, 1_500_000 }, Clocks(d));
        Assert.Equal(0, d[0]); // point 0 never changes
    }

    [Fact]
    public void ShiftingLeftIsAnUndervoltAndTheTopStaysFlat()
    {
        var d = VfCurveEdit.Shift(Fine, FineZero(), -6_250, Step, Min, Max);
        // Point 6 looks past the last point: it keeps the last clock.
        Assert.Equal(new long[] { 1_365_000, 1_425_000, 1_455_000, 1_485_000, 1_500_000, 1_500_000, 1_500_000 }, Clocks(d));
    }

    [Fact]
    public void ShiftingInterpolatesBetweenTheNeighbours()
    {
        // 5 mV right: 1.25 mV past the point to the left, 20 % of the 30 MHz rise = +6 MHz (with no driver rounding).
        var d = VfCurveEdit.Shift(Fine, FineZero(), 5_000, 1_000, Min, Max);
        Assert.Equal(1_371_000, Clocks(d)[1]);
        Assert.Equal(1_431_000, Clocks(d)[3]);
        Assert.Equal(1_488_000, Clocks(d)[5]); // 1485 + 20 % of 15
        // 5 mV left: 80 % of the way up to the next point.
        var left = VfCurveEdit.Shift(Fine, FineZero(), -5_000, 1_000, Min, Max);
        Assert.Equal(1_419_000, Clocks(left)[1]);
    }

    [Fact]
    public void ShiftedClocksAreRoundedToTheDriverStep()
    {
        // The same 5 mV, now rounded to 15 MHz: +6 MHz rounds down to the point on the left, 80 % (+24) rounds up to the next.
        var right = VfCurveEdit.Shift(Fine, FineZero(), 5_000, Step, Min, Max);
        Assert.Equal(new long[] { 1_365_000, 1_365_000, 1_395_000, 1_425_000, 1_455_000, 1_485_000, 1_500_000 }, Clocks(right));
        Assert.All(Clocks(right), c => Assert.Equal(0, c % Step));
        var left = VfCurveEdit.Shift(Fine, FineZero(), -5_000, Step, Min, Max);
        Assert.Equal(1_425_000, Clocks(left)[1]);
        // 7.5 MHz is a half step: away from zero.
        var half = VfCurveEdit.Shift(Fine, FineZero(), 3_125, Step, Min, Max);
        Assert.Equal(1_380_000, Clocks(half)[1]);
        Assert.Equal(1_500_000, Clocks(half)[5]); // 1492.5 rounds up
    }

    [Fact]
    public void ShiftingStartsFromTheBaseSoPlusAndMinusGoBackExactly()
    {
        // A base that isn't on the step grid (a point dragged by 7 MHz) is left exactly as it was.
        var start = FineZero();
        start[2] = 7_000;
        Assert.Equal(start, VfCurveEdit.Shift(Fine, start, 0, Step, Min, Max));
        var plus = VfCurveEdit.Shift(Fine, start, 5_000, Step, Min, Max);
        Assert.NotEqual(start, plus);
        // −5 after +5 is a total of 0 from the same base: the start, not −5 applied to the +5 result.
        Assert.Equal(start, VfCurveEdit.Shift(Fine, start, 5_000 - 5_000, Step, Min, Max));
        Assert.NotEqual(start, VfCurveEdit.Shift(Fine, plus, -5_000, Step, Min, Max));
    }

    [Fact]
    public void BeyondTheEndsTheCurveIsFlatAndTheDriverRangeHolds()
    {
        Assert.All(Clocks(VfCurveEdit.Shift(Fine, FineZero(), 100_000, Step, Min, Max)), c => Assert.Equal(1_365_000, c));
        Assert.All(Clocks(VfCurveEdit.Shift(Fine, FineZero(), -100_000, Step, Min, Max)).Skip(1), c => Assert.Equal(1_500_000, c));
        // A driver that only allows −20 MHz: the points stop there and stay in order.
        var d = VfCurveEdit.Shift(Fine, FineZero(), 100_000, Step, -20_000, Max);
        Assert.Equal(-20_000, d[1]);
        Assert.All(d.Where(x => x.Key > 0), x => Assert.InRange(x.Value, -20_000, Max));
        var c = Clocks(d);
        for (var i = 2; i < c.Length; i++) Assert.True(c[i] >= c[i - 1]);
    }

    [Fact]
    public void ShiftingAfterAnEditFlattensWhatWouldDropBelowAnEarlierPoint()
    {
        var start = FineZero();
        start[3] = 60_000; // a point raised by hand: 1515, above the flat top
        var d = VfCurveEdit.Shift(Fine, start, -6_250, Step, Min, Max);
        // Point 2 takes 1515 from point 3; the points after it can't be lower.
        Assert.Equal(new long[] { 1_365_000, 1_425_000, 1_515_000, 1_515_000, 1_515_000, 1_515_000, 1_515_000 }, Clocks(d));
    }

    [Fact]
    public void TheClockStepComesFromTheClocksTheDriverReports()
    {
        Assert.Equal(15_000, VfCurveEdit.ClockStepKhz(Fine));
        Assert.Equal(1_000, VfCurveEdit.ClockStepKhz(Fine.Append(new GpuVfPoint(7, 743_750, 1_501_000, 0)).ToArray()));
        Assert.Equal(1_000, VfCurveEdit.ClockStepKhz(new[] { new GpuVfPoint(0, 700_000, 1_365_500, 0) })); // half-kHz: no step
    }

    [Fact]
    public void ClockLockIsValidated()
    {
        var supported = new GpuState { BusId = "00000000:04:00.0", ClockLockMhz = 0 };
        Assert.Null(GpuTuner.Problem(new GpuTuning { PciBusId = supported.BusId, ClockLockMhz = 1950 }, supported));
        Assert.Null(GpuTuner.Problem(new GpuTuning { PciBusId = supported.BusId, ClockLockMhz = 0 }, supported));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = supported.BusId, ClockLockMhz = 50 }, supported));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = supported.BusId, ClockLockMhz = 1950 },
            new GpuState { BusId = supported.BusId, ClockLockProblem = "not exported" }));
    }

    [Fact]
    public void MinimumClockIsValidatedAgainstTheCardsHighestClock()
    {
        var state = new GpuState { BusId = "00000000:01:00.0", ClockLockMhz = 0, MinClockMhz = 0, MaxClockMhz = 2115 };
        GpuTuning Min(int mhz, int? lockMhz = null) => new() { PciBusId = state.BusId, MinClockMhz = mhz, ClockLockMhz = lockMhz };
        Assert.Null(GpuTuner.Problem(Min(1245), state));
        Assert.Null(GpuTuner.Problem(Min(0), state));
        Assert.Null(GpuTuner.Problem(Min(2115), state));
        Assert.NotNull(GpuTuner.Problem(Min(50), state));
        Assert.NotNull(GpuTuner.Problem(Min(2116), state));
        // One NVML lock: a clock lock and a minimum clock can't both be on, but a lock being turned off with a minimum is fine.
        Assert.NotNull(GpuTuner.Problem(Min(1245, lockMhz: 1500), state));
        Assert.Null(GpuTuner.Problem(Min(1245, lockMhz: 0), state));
        Assert.NotNull(GpuTuner.Problem(Min(1245), new GpuState { BusId = state.BusId, ClockLockProblem = "not exported" }));
        Assert.NotNull(GpuTuner.Problem(Min(1245), new GpuState { BusId = state.BusId, ClockLockMhz = 0, MinClockMhz = 0 })); // highest clock unknown
    }

    [Fact]
    public void AMinimumClockThatDidNotStickIsReported()
    {
        var applied = new GpuState { BusId = "00000000:01:00.0", ClockLockMhz = 0, MinClockMhz = 1245, MaxClockMhz = 2115 };
        Assert.Empty(GpuTuner.Unconfirmed(new GpuTuning { PciBusId = applied.BusId, MinClockMhz = 1245 }, applied));
        Assert.Single(GpuTuner.Unconfirmed(new GpuTuning { PciBusId = applied.BusId, MinClockMhz = 1500 }, applied));
    }
}
