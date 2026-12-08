using KosToolbox.Core.Text;
using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.Latency;

/// <summary>One run's numbers: each metric the source measured once.</summary>
public delegate Task<IReadOnlyList<(AbMetric Metric, double Value)>> AbMeasure(CancellationToken ct);

/// <summary>What an A/B session found: the tweak, the option applied and the state it replaced, how each run was measured, each metric compared, the evidence.</summary>
public sealed record AbOutcome(string TweakId, string Option, string Source, int Runs, DateTime When, IReadOnlyList<AbResult> Results, Evidence Evidence, string? Before = null,
    string? OptionLabel = null)
{
    /// <summary>The catalog entry's "evidence" for data\tweaks (a JSON property to paste into the entry), from the metrics that moved
    /// or, when none did, all of them. Null when nothing could be measured: that is no evidence at all.</summary>
    public string? EvidenceJson()
    {
        if (Evidence == Evidence.NotMeasured) return null;
        var level = Evidence switch { Evidence.Proven => "proven", Evidence.Marginal => "marginal", _ => "placebo" };
        var shown = Results.Where(r => r.Verdict is AbVerdict.Better or AbVerdict.Worse).ToList();
        if (shown.Count == 0) shown = Results.Where(r => r.Verdict != AbVerdict.NotEnoughRuns).ToList();
        var parts = shown.Select(r => string.Format(CultureInfo.InvariantCulture, "{0} {1:+0.0;-0.0} % (95 % interval {2:+0.0;-0.0}..{3:+0.0;-0.0}, p {4:0.####})",
            r.Metric.Label, r.ChangePercent, r.CiLowPercent, r.CiHighPercent, r.PValue));
        // labels on both sides (the state before is a label: it may match no option)
        var change = Before is null ? $"option \"{OptionLabel ?? Option}\"" : $"option \"{OptionLabel ?? Option}\" (was \"{Before}\")";
        var note = $"A/B {When:yyyy-MM-dd}, {change}, {Source}, {Runs}+{Runs} runs: {string.Join("; ", parts)}";
        return "\"evidence\": " + JsonSerializer.Serialize(new { level, note }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}

/// <summary>
/// Measure → apply → measure: <paramref name="runs"/> runs of the source, the option applied once, the same number of runs again, then
/// every metric compared (<see cref="AbTest.Compare"/>). Nothing is restored here: the caller offers that afterwards. The apply step
/// says false when nothing was applied (declined, refused, failed): the session stops there and returns null.
/// </summary>
public static class AbSession
{
    public const int MinRuns = AbTest.MinRuns, MaxRuns = 30;

    public static async Task<AbOutcome?> RunAsync(string tweakId, string option, string source, int runs, AbMeasure measure, Func<Task<bool>> apply,
        IProgress<string>? progress, CancellationToken ct, Func<DateTime>? now = null, string? before = null, string? optionLabel = null)
    {
        if (runs is < MinRuns or > MaxRuns) throw new ArgumentOutOfRangeException(nameof(runs), $"{MinRuns} to {MaxRuns} runs.");
        var baseRuns = await Collect("before", runs, measure, progress, ct);
        progress?.Report("applying");
        if (!await apply()) return null;
        var after = await Collect("after", runs, measure, progress, ct);
        return Compare(tweakId, option, source, runs, baseRuns, after, (now ?? (() => DateTime.Now))(), before, optionLabel);
    }

    /// <summary>Every metric of the "before" runs compared with the "after" runs: the outcome of a session (also one resumed after a restart).</summary>
    public static AbOutcome Compare(string tweakId, string option, string source, int runs, IReadOnlyDictionary<AbMetric, List<double>> baseRuns,
        IReadOnlyDictionary<AbMetric, List<double>> after, DateTime when, string? before, string? optionLabel)
    {
        var results = baseRuns.Keys.Select(m => AbTest.Compare(m, baseRuns[m], after.TryGetValue(m, out var a) ? a : new List<double>())).ToList();
        return new AbOutcome(tweakId, option, source, runs, when, results, AbTest.EvidenceOf(results), before, optionLabel);
    }

    /// <summary>The runs of one phase ("before" or "after"), each metric's values in run order.</summary>
    public static async Task<Dictionary<AbMetric, List<double>>> Collect(string phase, int runs, AbMeasure measure, IProgress<string>? progress, CancellationToken ct)
    {
        var values = new Dictionary<AbMetric, List<double>>();
        for (var i = 1; i <= runs; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(Txt.AbRunProgress(phase == "after", i, runs));
            foreach (var (m, v) in await measure(ct))
            {
                if (!values.TryGetValue(m, out var list)) values[m] = list = new List<double>();
                list.Add(v);
            }
        }
        return values;
    }

    /// <summary>Sleep(1) precision as a program that asks for no timer resolution gets it (1000 calls a run).</summary>
    public static AbMeasure Timer(Func<CancellationToken, SleepRun> run) => ct => Task.Run<IReadOnlyList<(AbMetric, double)>>(() => new[] { (AbTest.Sleep1, run(ct).MeanMs) }, ct);

    /// <summary>Thread wake latency on every processor (<see cref="WakeLatency"/>): the 99th percentile and the mean of how late the wakes ran.</summary>
    public static AbMeasure Wake(Func<CancellationToken, WakeRun> run) => ct => Task.Run<IReadOnlyList<(AbMetric, double)>>(() =>
    {
        var all = run(ct).All;
        return new[] { (AbTest.WakeP99, all?.P99Us ?? double.NaN), (AbTest.WakeMean, all?.MeanUs ?? double.NaN) };
    }, ct);

    /// <summary>A frame capture of the program for the given seconds (PresentMon): average, 1 % and 0.1 % low FPS, median frame time.</summary>
    public static AbMeasure Frames(Func<CancellationToken, Task<FrameReport>> capture) => async ct =>
    {
        var r = await capture(ct);
        return new[] { (AbTest.AverageFps, r.AverageFps), (AbTest.Low1Fps, r.Low1Fps), (AbTest.Low01Fps, r.Low01Fps), (AbTest.FrameTime, r.MedianMs) };
    };

    /// <summary>A DPC/ISR trace for the given time: the longest single DPC or ISR of any driver. A trace that saw no driver at all
    /// is a broken run, not a 0 µs one: NaN, which the comparison leaves out.</summary>
    public static AbMeasure Dpc(Func<CancellationToken, Task<LatencyReport>> trace) => async ct =>
    {
        var r = await trace(ct);
        return new[] { (AbTest.DpcMax, r.Drivers.Count == 0 ? double.NaN : r.Drivers.Max(d => d.MaxUs)) };
    };
}
