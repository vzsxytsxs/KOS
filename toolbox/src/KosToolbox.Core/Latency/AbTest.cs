using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.Latency;

/// <summary>What one measured number is and which way is better.</summary>
public sealed record AbMetric(string Key, string Label, string Unit, bool HigherIsBetter);

public enum AbVerdict { NotEnoughRuns, NoDifference, Better, Worse }

/// <summary>One metric compared between the runs before and after applying: medians, the change of the median in % with its
/// 95 % bootstrap interval, the permutation test's p-value and the verdict.</summary>
public sealed record AbResult(AbMetric Metric, int BaseRuns, int AfterRuns, double BaseMedian, double AfterMedian, double BaseSpread, double AfterSpread,
    double ChangePercent, double CiLowPercent, double CiHighPercent, double PValue, AbVerdict Verdict);

/// <summary>
/// Measure → apply → measure: N runs of each metric before and N after, compared without trusting a single run. A verdict says
/// "better" or "worse" only when the medians differ beyond run-to-run noise (permutation test p &lt; 0.05, the 95 % interval of the
/// change excludes 0) and by at least <see cref="PracticalPercent"/> (smaller changes nobody notices); otherwise "no measurable
/// difference". The resampling uses a fixed seed, so the same runs always give the same answer.
/// </summary>
public static class AbTest
{
    public const int MinRuns = 5;
    public const double Alpha = 0.05, PracticalPercent = 2, ProvenPercent = 5;
    const int Resamples = 10000;

    public static readonly AbMetric AverageFps = new("avg-fps", Txt.AbMetricAvgFps, "FPS", true);
    public static readonly AbMetric Low1Fps = new("low1-fps", Txt.AbMetricLow1, "FPS", true);
    public static readonly AbMetric Low01Fps = new("low01-fps", Txt.AbMetricLow01, "FPS", true);
    public static readonly AbMetric FrameTime = new("frametime", Txt.AbMetricFrameTime, "ms", false);
    public static readonly AbMetric DpcMax = new("dpc-max", Txt.AbMetricDpc, "µs", false);
    public static readonly AbMetric Sleep1 = new("sleep1", Txt.AbMetricSleep1, "ms", false);
    public static readonly AbMetric WakeP99 = new("wake-p99", Txt.AbMetricWakeP99, "µs", false);
    public static readonly AbMetric WakeMean = new("wake-mean", Txt.AbMetricWakeMean, "µs", false);

    /// <summary>Every metric, by its key (a saved session names them by key).</summary>
    public static readonly IReadOnlyDictionary<string, AbMetric> MetricsByKey =
        new[] { AverageFps, Low1Fps, Low01Fps, FrameTime, DpcMax, Sleep1, WakeP99, WakeMean }.ToDictionary(m => m.Key, StringComparer.Ordinal);

    /// <summary>The frame metrics of one capture.</summary>
    public static IEnumerable<(AbMetric Metric, double Value)> FromFrames(FrameStats s) =>
        new[] { (AverageFps, s.AverageFps), (Low1Fps, s.P1LowFps), (Low01Fps, s.P01LowFps), (FrameTime, s.MedianMs) };

    public static AbResult Compare(AbMetric metric, IReadOnlyList<double> before, IReadOnlyList<double> after)
    {
        var b = before.Where(double.IsFinite).ToArray();
        var a = after.Where(double.IsFinite).ToArray();
        if (b.Length < MinRuns || a.Length < MinRuns)
            return new AbResult(metric, b.Length, a.Length, Median(b), Median(a), Spread(b), Spread(a), double.NaN, double.NaN, double.NaN, double.NaN, AbVerdict.NotEnoughRuns);

        double mb = Median(b), ma = Median(a);
        var change = Change(mb, ma);
        var rng = new Random(20261204);

        // Bootstrap: resample each group with replacement, the 2.5th and 97.5th percentile of the change of the medians.
        var boot = new double[Resamples];
        var rb = new double[b.Length];
        var ra = new double[a.Length];
        for (var i = 0; i < Resamples; i++)
        {
            for (var j = 0; j < rb.Length; j++) rb[j] = b[rng.Next(b.Length)];
            for (var j = 0; j < ra.Length; j++) ra[j] = a[rng.Next(a.Length)];
            boot[i] = Change(Median(rb), Median(ra));
        }
        Array.Sort(boot);
        double lo = boot[(int)(0.025 * Resamples)], hi = boot[(int)(0.975 * Resamples) - 1];

        // Permutation test on the difference of the medians (two-sided): how often shuffled labels differ at least as much.
        var all = b.Concat(a).ToArray();
        var observed = Math.Abs(ma - mb);
        var hits = 0;
        var pb = new double[b.Length];
        var pa = new double[a.Length];
        for (var i = 0; i < Resamples; i++)
        {
            for (var k = all.Length - 1; k > 0; k--) { var r = rng.Next(k + 1); (all[k], all[r]) = (all[r], all[k]); }
            Array.Copy(all, 0, pb, 0, pb.Length);
            Array.Copy(all, pb.Length, pa, 0, pa.Length);
            if (Math.Abs(Median(pa) - Median(pb)) >= observed - 1e-12) hits++;
        }
        var p = (hits + 1.0) / (Resamples + 1);

        var real = p < Alpha && (lo > 0 || hi < 0) && Math.Abs(change) >= PracticalPercent;
        var verdict = !real ? AbVerdict.NoDifference : (change > 0) == metric.HigherIsBetter ? AbVerdict.Better : AbVerdict.Worse;
        return new AbResult(metric, b.Length, a.Length, mb, ma, Spread(b), Spread(a), change, lo, hi, p, verdict);
    }

    /// <summary>The catalog evidence the results support: a metric worse → never more than Placebo; better by ≥ 5 % (and its
    /// whole interval past 2 %) → Proven; better otherwise → Marginal; nothing measurable → Placebo; no usable runs → NotMeasured.</summary>
    public static Evidence EvidenceOf(IReadOnlyList<AbResult> results)
    {
        var usable = results.Where(r => r.Verdict != AbVerdict.NotEnoughRuns).ToList();
        if (usable.Count == 0) return Evidence.NotMeasured;
        if (usable.Any(r => r.Verdict == AbVerdict.Worse)) return Evidence.Placebo;
        var better = usable.Where(r => r.Verdict == AbVerdict.Better).ToList();
        if (better.Count == 0) return Evidence.Placebo;
        bool Clear(AbResult r) => Math.Abs(r.ChangePercent) >= ProvenPercent && Math.Min(Math.Abs(r.CiLowPercent), Math.Abs(r.CiHighPercent)) >= PracticalPercent;
        return better.Any(Clear) ? Evidence.Proven : Evidence.Marginal;
    }

    /// <summary>Median absolute deviation, the run-to-run noise shown next to each median.</summary>
    public static double Spread(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return double.NaN;
        var m = Median(v);
        return Median(v.Select(x => Math.Abs(x - m)).ToArray());
    }

    public static double Median(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return double.NaN;
        var s = v.Order().ToArray();
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
    }

    static double Change(double before, double after) => before == 0 ? double.NaN : (after - before) / Math.Abs(before) * 100;
}
