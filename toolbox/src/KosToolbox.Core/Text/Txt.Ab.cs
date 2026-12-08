namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Latency › A/B (measure → apply → measure) ----------
    public const string AbNote = "Measures a tweak's effect: the chosen measurement runs several times, the option is applied once, the measurement runs the same number of times again, and the medians are compared. \"Better\" or \"worse\" only when the difference is beyond the run-to-run noise (95 %) and at least 2 %; otherwise \"no measurable difference\". Keep the PC as it is during the runs (same game, scene and settings). Only the tweaks that can change performance or latency are listed. One that needs a restart is measured across it: the runs before, the apply, a restart, then the Toolbox offers the runs after.";
    public const string AbContinue = "Measure after the restart", AbDiscard = "Discard the saved session", AbRestartNow = "Restart now";
    public const string AbPendingNotRestarted = "Windows hasn't restarted since the option was applied: restart first, then measure after.";
    public const string AbPendingOtherVersion = "A saved A/B session is from another Toolbox version and can't be used: discard it.";
    public const string AbPendingCancelled = "Cancelled: the saved session stays, measure after the restart again when ready.";
    public const string AbDiscarded = "The saved A/B session was discarded. The tweak keeps its current state: restore the previous one from here or from its card.";
    public static string AbPendingUnreadable(string why) => $"A saved A/B session can't be used ({why}): discard it.";
    public static string AbPendingUnknownTweak(string id) => $"The saved A/B session names a tweak this Toolbox doesn't have ({id}): discard it.";
    public static string AbPendingNotApplied(string now) => $"After the restart the tweak reads \"{now}\", not the option the A/B applied: the runs after would measure something else. Discard the session and check the tweak.";
    public static string AbPendingWaiting(string tweak, string option, string before, DateTime applied) =>
        $"A/B of {tweak}: \"{before}\" → \"{option}\", applied {applied:g}. The runs before are saved; after a restart, measure after with the same settings.";
    public static string AbRestartToContinue(string tweak, string option) => $"{tweak} is now \"{option}\" and takes effect after a restart. Restart Windows and open the Toolbox: Latency › A/B offers the runs after.";
    public static string AbRestoredRestart(string tweak, string now) => $"{tweak}: {now}. Restart Windows for it to take effect.";
    public const string AbTweak = "Tweak", AbOption = "Apply", AbSource = "Measure", AbProgram = "Program", AbSeconds = "Each run", AbRuns = "Runs (before and after)";
    public const string AbStart = "Measure, apply, measure", AbCancel = "Cancel", AbRestore = "Restore the previous state", AbCopy = "Copy evidence for the catalog";
    public const string AbSourceWake = "Thread wake: how late threads wake on every processor";
    public const string AbMetricWakeP99 = "Thread wake, 99 % of wakes within", AbMetricWakeMean = "Thread wake, average lateness";
    public static string AbLabelWake(int wakes) => $"thread wake, {wakes} per processor";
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
