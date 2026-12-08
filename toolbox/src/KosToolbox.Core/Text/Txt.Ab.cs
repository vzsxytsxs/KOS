namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Latency › A/B (measure → apply → measure) ----------
    public static string AbNote => L("Measures a tweak's effect: the chosen measurement runs several times, the option is applied once, the measurement runs the same number of times again, and the medians are compared. \"Better\" or \"worse\" only when the difference is beyond the run-to-run noise (95 %) and at least 2 %; otherwise \"no measurable difference\". Keep the PC as it is during the runs (same game, scene and settings). Only the tweaks that can change performance or latency are listed. One that needs a restart is measured across it: the runs before, the apply, a restart, then the Toolbox offers the runs after.", "Measures a tweak's effect: the chosen measurement runs several times, the option is applied once, the measurement runs the same number of times again, and the medians are compared. \"Better\" or \"worse\" only when the difference is beyond the run-to-run noise (95 %) and at least 2 %; otherwise \"no measurable difference\". Keep the PC as it is during the runs (same game, scene and settings). Only the tweaks that can change performance or latency are listed. One that needs a restart is measured across it: the runs before, the apply, a restart, then the Toolbox offers the runs after.");
    public static string AbContinue => L("Measure after the restart", "Measure after the restart");
    public static string AbDiscard => L("Discard the saved session", "Discard the saved session");
    public static string AbRestartNow => L("Restart now", "Restart now");
    public static string AbPendingNotRestarted => L("Windows hasn't restarted since the option was applied: restart first, then measure after.", "Windows hasn't restarted since the option was applied: restart first, then measure after.");
    public static string AbPendingOtherVersion => L("A saved A/B session is from another Toolbox version and can't be used: discard it.", "A saved A/B session is from another Toolbox version and can't be used: discard it.");
    public static string AbPendingCancelled => L("Cancelled: the saved session stays, measure after the restart again when ready.", "Cancelled: the saved session stays, measure after the restart again when ready.");
    public static string AbDiscarded => L("The saved A/B session was discarded. The tweak keeps its current state: restore the previous one from here or from its card.", "The saved A/B session was discarded. The tweak keeps its current state: restore the previous one from here or from its card.");
    public static string AbPendingUnreadable(string why) => L($"A saved A/B session can't be used ({why}): discard it.", $"A saved A/B session can't be used ({why}): discard it.");
    public static string AbPendingUnknownTweak(string id) => L($"The saved A/B session names a tweak this Toolbox doesn't have ({id}): discard it.", $"The saved A/B session names a tweak this Toolbox doesn't have ({id}): discard it.");
    public static string AbPendingNotApplied(string now) => L($"After the restart the tweak reads \"{now}\", not the option the A/B applied: the runs after would measure something else. Discard the session and check the tweak.", $"After the restart the tweak reads \"{now}\", not the option the A/B applied: the runs after would measure something else. Discard the session and check the tweak.");
    public static string AbPendingWaiting(string tweak, string option, string before, DateTime applied) => L($"A/B of {tweak}: \"{before}\" → \"{option}\", applied {applied:g}. The runs before are saved; after a restart, measure after with the same settings.", $"A/B of {tweak}: \"{before}\" → \"{option}\", applied {applied:g}. The runs before are saved; after a restart, measure after with the same settings.");
    public static string AbRestartToContinue(string tweak, string option) => L($"{tweak} is now \"{option}\" and takes effect after a restart. Restart Windows and open the Toolbox: Latency › A/B offers the runs after.", $"{tweak} is now \"{option}\" and takes effect after a restart. Restart Windows and open the Toolbox: Latency › A/B offers the runs after.");
    public static string AbRestoredRestart(string tweak, string now) => L($"{tweak}: {now}. Restart Windows for it to take effect.", $"{tweak}: {now}. Restart Windows for it to take effect.");
    public static string AbTweak => L("Tweak", "Tweak");
    public static string AbOption => L("Apply", "Apply");
    public static string AbSource => L("Measure", "Measure");
    public static string AbProgram => L("Program", "Program");
    public static string AbSeconds => L("Each run", "Each run");
    public static string AbRuns => L("Runs (before and after)", "Runs (before and after)");
    public static string AbStart => L("Measure, apply, measure", "Measure, apply, measure");
    public static string AbCancel => L("Cancel", "Cancel");
    public static string AbRestore => L("Restore the previous state", "Restore the previous state");
    public static string AbCopy => L("Copy evidence for the catalog", "Copy evidence for the catalog");
    public static string AbSourceWake => L("Thread wake: how late threads wake on every processor", "Thread wake: how late threads wake on every processor");
    public static string AbMetricWakeP99 => L("Thread wake, 99 % of wakes within", "Thread wake, 99 % of wakes within");
    public static string AbMetricWakeMean => L("Thread wake, average lateness", "Thread wake, average lateness");
    public static string AbLabelWake(int wakes) => L($"thread wake, {wakes} per processor", $"thread wake, {wakes} per processor");
    public static string AbSourceTimer => L("Timer: Sleep(1) precision", "Timer: Sleep(1) precision");
    public static string AbSourceFrames => L("Frames: a game's FPS (PresentMon)", "Frames: a game's FPS (PresentMon)");
    public static string AbSourceDpc => L("DPC / ISR: the longest routine (administrator)", "DPC / ISR: the longest routine (administrator)");
    public static string AbResults => L("Result", "Result");
    public static string AbMetric => L("Metric", "Metric");
    public static string AbBefore => L("Before (median ± spread)", "Before (median ± spread)");
    public static string AbAfter => L("After", "After");
    public static string AbChange => L("Change (95 % interval)", "Change (95 % interval)");
    public static string AbVerdictHeader => L("Verdict", "Verdict");
    public static string AbNoProgram => L("Start the game first and choose it.", "Start the game first and choose it.");
    public static string AbNeedsAdmin => L("Measuring DPC/ISR needs the toolbox as administrator.", "Measuring DPC/ISR needs the toolbox as administrator.");
    public static string AbNoPresentMon => L("PresentMon isn't in the KOS tools folder.", "PresentMon isn't in the KOS tools folder.");
    public static string AbNotApplied => L("Nothing was applied: the A/B stopped after the first runs.", "Nothing was applied: the A/B stopped after the first runs.");
    public static string AbCancelled => L("A/B cancelled.", "A/B cancelled.");
    public static string AbCancelledApplied => L("A/B cancelled after applying: the option stays applied. Restore the previous state if you don't keep it.", "A/B cancelled after applying: the option stays applied. Restore the previous state if you don't keep it.");
    public static string LatencyTraceBusy => L("A latency trace is already running in the toolbox (Latency › DPC / ISR or an A/B run): stop it first.", "A latency trace is already running in the toolbox (Latency › DPC / ISR or an A/B run): stop it first.");
    public static string AbDeclined => L("Not started: the confirmation was declined.", "Not started: the confirmation was declined.");
    public static string AbMetricAvgFps => L("Average FPS", "Average FPS");
    public static string AbMetricLow1 => L("1 % low FPS", "1 % low FPS");
    public static string AbMetricLow01 => L("0.1 % low FPS", "0.1 % low FPS");
    public static string AbMetricFrameTime => L("Median frame time", "Median frame time");
    public static string AbMetricDpc => L("Highest DPC/ISR time", "Highest DPC/ISR time");
    public static string AbMetricSleep1 => L("Sleep(1) mean", "Sleep(1) mean");
    public static string AbLabelTimer => L("Sleep(1) × 1000", "Sleep(1) × 1000");
    public static string AbLabelFrames(string program, int seconds) => L($"{program}, {seconds} s each", $"{program}, {seconds} s each");
    public static string AbLabelDpc(int seconds) => L($"DPC/ISR, {seconds} s each", $"DPC/ISR, {seconds} s each");
    public static string AbSecondsChoice(int seconds) => L($"{seconds} s", $"{seconds} s");
    public static string AbAlreadySet(string option) => L($"Not started: the tweak is already \"{option}\". Choose the option it isn't set to.", $"Not started: the tweak is already \"{option}\". Choose the option it isn't set to.");
    public static string AbCantChange(string why) => L($"Not started: the tweak can't be changed now ({why}).", $"Not started: the tweak can't be changed now ({why}).");
    public static string AbNotConfirmed(string now) => L($"The tweak was changed but doesn't read back as the chosen option (it reads \"{now}\" now): the A/B stopped. Restore the previous state.", $"The tweak was changed but doesn't read back as the chosen option (it reads \"{now}\" now): the A/B stopped. Restore the previous state.");
    public static string AbFailedApplied(string error) => L($"{error} The option stays applied: restore the previous state if you don't keep it.", $"{error} The option stays applied: restore the previous state if you don't keep it.");
    public static string AbRestored(string tweak, string now) => L($"{tweak}: {now}", $"{tweak}: {now}");
    public static string AbCopied => L("The evidence line was copied: paste it into the entry in data\\tweaks and run data\\Generate-Catalog.ps1.", "The evidence line was copied: paste it into the entry in data\\tweaks and run data\\Generate-Catalog.ps1.");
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
    public static string AbDone(string tweak, string option) => L($"A/B finished: {tweak} is now \"{option}\". Keep it, or restore the previous state.", $"A/B finished: {tweak} is now \"{option}\". Keep it, or restore the previous state.");
}
