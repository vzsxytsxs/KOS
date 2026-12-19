namespace KosToolbox.Core.Gpu;

/// <summary>V/F curve editing (no I/O, testable).</summary>
public static class VfCurveEdit
{
    /// <summary>
    /// Moves the <paramref name="selected"/> points together by <paramref name="diff"/> kHz from
    /// <paramref name="baseDeltas"/> (index → offset). The step stops when the first point reaches the end of the driver's range,
    /// so the group keeps its shape. Then the curve is flattened (<see cref="Flatten"/>). Point 0 never changes
    /// (the driver does not allow it). Returns the new offsets.
    /// </summary>
    public static Dictionary<int, int> Move(IReadOnlyList<GpuVfPoint> points, IReadOnlyDictionary<int, int> baseDeltas,
        IReadOnlySet<int> selected, long diff, int minDelta, int maxDelta)
    {
        var result = new Dictionary<int, int>(baseDeltas);
        var moving = points.Where(p => p.Index > 0 && selected.Contains(p.Index)).ToList();
        if (moving.Count == 0) return result;
        var lo = moving.Max(p => (long)minDelta - baseDeltas[p.Index]);
        var hi = moving.Min(p => (long)maxDelta - baseDeltas[p.Index]);
        diff = lo <= hi ? Math.Clamp(diff, lo, hi) : 0;
        if (diff == 0) return result;
        foreach (var p in moving) result[p.Index] = (int)(baseDeltas[p.Index] + diff);
        return Flatten(points, result, minDelta, maxDelta);
    }

    /// <summary>
    /// No point stays below a point to its left; those that would rise to the highest one before
    /// them (within the driver's range). Point 0 never changes.
    /// </summary>
    public static Dictionary<int, int> Flatten(IReadOnlyList<GpuVfPoint> points, IReadOnlyDictionary<int, int> deltas, int minDelta, int maxDelta)
    {
        var result = new Dictionary<int, int>(deltas);
        var top = long.MinValue;
        foreach (var p in points.Where(p => p.Index > 0))
        {
            var stock = (long)p.FrequencyKhz - p.DeltaKhz;
            var d = (long)result[p.Index];
            if (stock + d < top) d = Math.Clamp(top - stock, minDelta, maxDelta);
            top = Math.Max(top, stock + d);
            result[p.Index] = (int)d;
        }
        return result;
    }

    /// <summary>
    /// Shifts the curve along the voltage axis by <paramref name="shiftUv"/> µV, always from <paramref name="baseDeltas"/> (the curve
    /// before the first shift), so +5 then −5 mV gives the base back exactly. The driver only changes a point's clock, so each point
    /// (except 0) takes the clock the base curve had at (its voltage − shift), interpolated between the two neighbours; beyond either
    /// end, the clock of that end. The clock is then rounded to the driver's <paramref name="stepKhz"/> (nearest), clamped to the
    /// driver's range and flattened. Negative = to the left: the same clock at a lower voltage (undervolt).
    /// The driver rounds a point's clock down to its step (measured on a GTX 1650 SUPER, 581.80: 15 MHz, +14 MHz kept the point,
    /// +15 moved it), so a clock already on the step is what the card gets. shortcut: the stock clock is read as clock − offset; a
    /// point held at the card's top clock with an offset hides its real stock clock, so a shift there may read back higher than shown.
    /// </summary>
    public static Dictionary<int, int> Shift(IReadOnlyList<GpuVfPoint> points, IReadOnlyDictionary<int, int> baseDeltas, int shiftUv,
        int stepKhz, int minDelta, int maxDelta)
    {
        var result = new Dictionary<int, int>(baseDeltas);
        if (shiftUv == 0 || points.Count < 2) return result;
        var clock = points.Select(p => (long)p.FrequencyKhz - p.DeltaKhz + baseDeltas.GetValueOrDefault(p.Index, p.DeltaKhz)).ToArray();
        long At(long uv)
        {
            if (uv <= points[0].VoltageUv) return clock[0];
            if (uv >= points[^1].VoltageUv) return clock[^1];
            var j = 0;
            while (points[j + 1].VoltageUv <= uv) j++;
            var span = points[j + 1].VoltageUv - points[j].VoltageUv;
            var rise = (clock[j + 1] - clock[j]) * (uv - points[j].VoltageUv);
            return clock[j] + (long)Math.Round(rise / (double)span, MidpointRounding.AwayFromZero);
        }
        var step = Math.Max(1, stepKhz);
        foreach (var p in points.Where(p => p.Index > 0))
        {
            var khz = (long)Math.Round(At((long)p.VoltageUv - shiftUv) / (double)step, MidpointRounding.AwayFromZero) * step;
            result[p.Index] = (int)Math.Clamp(khz - ((long)p.FrequencyKhz - p.DeltaKhz), minDelta, maxDelta);
        }
        return Flatten(points, result, minDelta, maxDelta);
    }

    /// <summary>
    /// The driver's clock step: the greatest common divisor of the clocks it reports (they are already rounded), in whole MHz
    /// steps of at least 1 MHz.
    /// </summary>
    public static int ClockStepKhz(IReadOnlyList<GpuVfPoint> points)
    {
        static long Gcd(long a, long b) { while (b != 0) (a, b) = (b, a % b); return a; }
        var gcd = points.Aggregate(0L, (g, p) => Gcd(g, Math.Abs((long)p.FrequencyKhz)));
        return gcd >= 1000 && gcd % 1000 == 0 && gcd <= 100_000 ? (int)gcd : 1000;
    }
}
