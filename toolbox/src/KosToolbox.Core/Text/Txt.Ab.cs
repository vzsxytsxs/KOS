namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Latency › A/B (measure → apply → measure) ----------
    public const string AbNote = "Measures a tweak's effect: the chosen measurement runs several times, the option is applied once, the measurement runs the same number of times again, and the medians are compared. \"Better\" or \"worse\" only when the difference is beyond the run-to-run noise (95 %) and at least 2 %; otherwise \"no measurable difference\". Keep the PC as it is during the runs (same game, scene and settings). Tweaks that need a restart aren't listed.";
    public const string AbTweak = "Tweak", AbOption = "Apply", AbSource = "Measure", AbProgram = "Program", AbSeconds = "Each run", AbRuns = "Runs (before and after)";
    public const string AbStart = "Measure, apply, measure", AbCancel = "Cancel", AbRestore = "Restore the previous state", AbCopy = "Copy evidence for the catalog";
    public const string AbSourceTimer = "Timer: Sleep(1) precision", AbSourceFrames = "Frames: a game's FPS (PresentMon)", AbSourceDpc = "DPC / ISR: the longest routine (administrator)";
    public const string AbResults = "Result", AbMetric = "Metric", AbBefore = "Before (median ± spread)", AbAfter = "After", AbChange = "Change (95 % interval)", AbVerdictHeader = "Verdict";
    public const string AbNoProgram = "Start the game first and choose it.", AbNeedsAdmin = "Measuring DPC/ISR needs the toolbox as administrator.", AbNoPresentMon = "PresentMon isn't in the KOS tools folder.";
    public const string AbNotApplied = "Nothing was applied: the A/B stopped after the first runs.", AbCancelled = "A/B cancelled.";
    public const string AbCancelledApplied = "A/B cancelled after applying: the option stays applied. Restore the previous state if you don't keep it.";
    public const string LatencyTraceBusy = "A latency trace is already running in the toolbox (Latency › DPC / ISR or an A/B run): stop it first.";
    public const string AbDeclined ="Not started: the confirmation was declined.";
    public const string AbMetricAvgFps = "Average FPS", AbMetricLow1 = "1 % low FPS", AbMetricLow01 = "0.1 % low FPS", AbMetricFrameTime = "Median frame time",
        AbMetricDpc = "Highest DPC/ISR time", AbMetricSleep1 = "Sleep(1) mean";
    public const string AbLabelTimer = "Sleep(1) × 1000";
    public static string AbLabelFrames(string program, int seconds) => $"{program}, {seconds} s each";
    public static string AbLabelDpc(int seconds) => $"DPC/ISR, {seconds} s each";
    public static string AbSecondsChoice(int seconds) => $"{seconds} s";
    public static string AbAlreadySet(string option) => $"Not started: the tweak is already \"{option}\". Choose the option it isn't set to.";
    public static string AbCantChange(string why) => $"Not started: the tweak can't be changed now ({why}).";
    public static string AbNotConfirmed(string now) => $"The tweak was changed but doesn't read back as the chosen option (it reads \"{now}\" now): the A/B stopped. Restore the previous state.";
    public static string AbFailedApplied(string error) => $"{error} The option stays applied: restore the previous state if you don't keep it.";
    public static string AbRestored(string tweak, string now) => $"{tweak}: {now}";
    public const string AbCopied = "The evidence line was copied: paste it into the entry in data\\tweaks and run data\\Generate-Catalog.ps1.";
    public static string AbProgress(string step) => step == "applying" ? "Applying…" : $"Measuring: {step}";
    public static string AbVerdict(Latency.AbVerdict v) => v switch
    {
        Latency.AbVerdict.Better => "Better",
        Latency.AbVerdict.Worse => "Worse",
        Latency.AbVerdict.NoDifference => "No measurable difference",
        _ => "Not enough runs",
    };
    public static string AbEvidence(Tweaks.Evidence e) => e switch
    {
        Tweaks.Evidence.Proven => "Evidence: proven (a clear gain, 5 % or more)",
        Tweaks.Evidence.Marginal => "Evidence: marginal (a real but small gain)",
        Tweaks.Evidence.Placebo => "Evidence: placebo (no measurable gain, or something got worse)",
        _ => "Evidence: not measured",
    };
    public static string AbDone(string tweak, string option) => $"A/B finished: {tweak} is now \"{option}\". Keep it, or restore the previous state.";
}
