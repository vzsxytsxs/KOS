namespace KosToolbox.Core.Text;

/// <summary>Texts for the Latency page (DPC/ISR per driver, timer delay, hard pagefaults).</summary>
public static partial class Txt
{
    public static string PageLatency => L("Latency", "Latency");
    public static string PageLatencySubtitle => L("How long drivers hold the processor (DPC and ISR), interrupt to thread latency and hard pagefaults.", "How long drivers hold the processor (DPC and ISR), interrupt to thread latency and hard pagefaults.");
    public static string LatencyNote => L("Start, then use the PC as you normally do for a few minutes (play, listen to music, watch a video) and come back. Measuring only reads: nothing is changed. It keeps running on other pages and stops with Stop or when the toolbox closes.", "Start, then use the PC as you normally do for a few minutes (play, listen to music, watch a video) and come back. Measuring only reads: nothing is changed. It keeps running on other pages and stops with Stop or when the toolbox closes.");
    public static string LatencyNeedsAdmin => L("Measuring uses a kernel trace, which only an administrator can start.", "Measuring uses a kernel trace, which only an administrator can start.");
    public static string LatencyStart => L("Start", "Start");
    public static string LatencyStop => L("Stop", "Stop");
    public static string LatencyTimer => L("Interrupt to thread", "Interrupt to thread");
    public static string LatencyDpc => L("Highest DPC", "Highest DPC");
    public static string LatencyIsr => L("Highest ISR", "Highest ISR");
    public static string LatencyFaults => L("Hard pagefaults", "Hard pagefaults");
    public static string LatencyTimerTip => L("How long a top-priority thread waited to run after the clock interrupt that expired its timer: the wait audio and games get on top of their own work.", "How long a top-priority thread waited to run after the clock interrupt that expired its timer: the wait audio and games get on top of their own work.");
    public static string LatencyDpcTip => L("Deferred procedure call: work a driver does at high priority after its device interrupts. While it runs, no program runs on that processor.", "Deferred procedure call: work a driver does at high priority after its device interrupts. While it runs, no program runs on that processor.");
    public static string LatencyIsrTip => L("Interrupt service routine: a driver's first response to its device's interrupt, above everything else on that processor.", "Interrupt service routine: a driver's first response to its device's interrupt, above everything else on that processor.");
    public static string LatencyFaultsTip => L("Memory a program needed that had to be read back from disk (page file or the program's own files). Many while playing mean too little free memory.", "Memory a program needed that had to be read back from disk (page file or the program's own files). Many while playing mean too little free memory.");
    public static string LatencyDrivers => L("Drivers", "Drivers");
    public static string LatencyCpus => L("Processors", "Processors");
    public static string LatencyProcesses => L("Hard pagefaults by process", "Hard pagefaults by process");
    public static string ColDriver => L("Driver", "Driver");
    public static string ColRunsOn => L("Runs on CPU", "Runs on CPU");
    public static string ColProcessor => L("Processor", "Processor");
    public static string ColIsrs => L("ISRs", "ISRs");
    public static string ColIsrMax => L("Highest ISR", "Highest ISR");
    public static string ColIsrTotal => L("ISR total", "ISR total");
    public static string ColDpcs => L("DPCs", "DPCs");
    public static string ColDpcMax => L("Highest DPC", "Highest DPC");
    public static string ColDpcTotal => L("DPC total", "DPC total");
    public static string ColProcess => L("Process", "Process");
    public static string ColHardFaults => L("Hard pagefaults", "Hard pagefaults");
    public static string LatencyGood => L("No driver ran for 1 ms or more at a time, and threads ran soon after their interrupt: nothing here points to audio dropouts or stutter.", "No driver ran for 1 ms or more at a time, and threads ran soon after their interrupt: nothing here points to audio dropouts or stutter.");
    public static string LatencyTooShort => L("Keep it running for a few minutes while you use the PC: short spikes only show up over time.", "Keep it running for a few minutes while you use the PC: short spikes only show up over time.");
    public static string LatencyNoDriverNames => L("Windows didn't give the drivers' addresses, so DPCs and ISRs can't be tied to drivers. The processor totals are still right.", "Windows didn't give the drivers' addresses, so DPCs and ISRs can't be tied to drivers. The processor totals are still right.");
    public static string LatencyNoFaults => L("None so far.", "None so far.");
    public static string LatencyElapsed(TimeSpan t, bool running) => L($"{(running ? "Measuring for" : "Measured for")} {t:hh\\:mm\\:ss}", $"{(running ? "Measuring for" : "Measured for")} {t:hh\\:mm\\:ss}");
    public static string Microseconds(double us) => L($"{us:N0} µs", $"{us:N0} µs");
    public static string Milliseconds(double ms) => L($"{ms:N1} ms", $"{ms:N1} ms");
    public static string LatencyAverage(double us) => L($"average {us:N0} µs", $"average {us:N0} µs");
    public static string LatencyFaultsTop(string process) => L($"most: {process}", $"most: {process}");
    public static string LatencySlowDriver(string driver, double us) => L($"{driver} ran for {us:N0} µs at once. From 1 ms (1,000 µs) on, a driver can cause audio dropouts, stutter and input lag: update or roll back the driver of the device that uses it, or disable that device to test.", $"{driver} ran for {us:N0} µs at once. From 1 ms (1,000 µs) on, a driver can cause audio dropouts, stutter and input lag: update or roll back the driver of the device that uses it, or disable that device to test.");
    public static string LatencySlowTimer(double us) => L($"A top-priority thread waited up to {us:N0} µs to run after its interrupt, though no single driver ran for 1 ms: many short DPCs and ISRs together, or a power-saving processor waking up, can delay audio and games.", $"A top-priority thread waited up to {us:N0} µs to run after its interrupt, though no single driver ran for 1 ms: many short DPCs and ISRs together, or a power-saving processor waking up, can delay audio and games.");
    public static string LatencyStartFailed(string message) => L($"The measurement couldn't start: {message}", $"The measurement couldn't start: {message}");

    // ---------- "Why does it stutter" report (DPC/ISR tab) ----------
    public static string StutterSave => L("Save stutter report…", "Save stutter report…");
    public static string StutterSaveTip => L("Writes a file to share for help: the drivers and processes that stand out, this measurement and a fresh What's slow sample. User and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses are taken out.", "Writes a file to share for help: the drivers and processes that stand out, this measurement and a fresh What's slow sample. User and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses are taken out.");
    public static string StutterTitle => L("Why does it stutter: KOS report", "Why does it stutter: KOS report");
    public static string StutterPrivacy => L("Personal data was taken out before saving: user and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses read as <user>, <pc>, <serial>, <ip>, <mac> and <email>.", "Personal data was taken out before saving: user and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses read as <user>, <pc>, <serial>, <ip>, <mac> and <email>.");
    public static string StutterVerdict => L("Verdict", "Verdict");
    public static string StutterDrivers => L("Suspicious drivers", "Suspicious drivers");
    public static string StutterProcesses => L("Suspicious processes", "Suspicious processes");
    public static string StutterMeasurement => L("DPC / ISR measurement", "DPC / ISR measurement");
    public static string StutterDisksMemory => L("Disks and memory (3 s sample)", "Disks and memory (3 s sample)");
    public static string StutterNoSlowDriver => L("No driver ran for 1 ms or more at a time.", "No driver ran for 1 ms or more at a time.");
    public static string StutterNoProcess => L("No process stands out: none is frozen, none hung often and no hard pagefaults were counted.", "No process stands out: none is frozen, none hung often and no hard pagefaults were counted.");
    public static string StutterNotResponding => L("not responding now (Windows marks its window as hung).", "not responding now (Windows marks its window as hung).");
    public static string StutterHeader(DateTime at, string windows, TimeSpan measured) => L($"Made {at:yyyy-MM-dd HH:mm} · Windows {windows} · measured for {measured:hh\\:mm\\:ss}", $"Made {at:yyyy-MM-dd HH:mm} · Windows {windows} · measured for {measured:hh\\:mm\\:ss}");
    public static string StutterDriverDpc(double us, long count) => L($"a DPC ran for {us:N0} µs at once ({count:N0} DPCs). From 1 ms a driver can cause audio dropouts, stutter and input lag.", $"a DPC ran for {us:N0} µs at once ({count:N0} DPCs). From 1 ms a driver can cause audio dropouts, stutter and input lag.");
    public static string StutterDriverIsr(double us, long count) => L($"an ISR ran for {us:N0} µs at once ({count:N0} ISRs). From 1 ms a driver can cause audio dropouts, stutter and input lag.", $"an ISR ran for {us:N0} µs at once ({count:N0} ISRs). From 1 ms a driver can cause audio dropouts, stutter and input lag.");
    public static string StutterHangsOften(int count) => L($"stopped responding {count} times in the last 30 days.", $"stopped responding {count} times in the last 30 days.");
    public static string StutterHardFaults(long count) => L($"{count:N0} hard pagefaults while measuring (memory read back from disk; many while playing mean too little free memory).", $"{count:N0} hard pagefaults while measuring (memory read back from disk; many while playing mean too little free memory).");
    public static string StutterNoSample(string? error) => L($"The sample couldn't be taken{(error is null ? "." : $": {error}")}", $"The sample couldn't be taken{(error is null ? "." : $": {error}")}");
    public static string StutterSaved(string file) => L($"Stutter report saved to {file}. Personal data was taken out; read it before sharing.", $"Stutter report saved to {file}. Personal data was taken out; read it before sharing.");

    // ---------- Mouse tab (report rate test) ----------
    public static string MouseNote => L("Measures the rate your mouse really sends reports at and how steady it is, from the raw input Windows receives. Move the mouse quickly in circles: a slow mouse sends fewer reports. Keep this window in front, because Windows lowers the raw input rate of background windows. Polling rate, sensor and USB port problems show as a lower rate or scattered intervals.", "Measures the rate your mouse really sends reports at and how steady it is, from the raw input Windows receives. Move the mouse quickly in circles: a slow mouse sends fewer reports. Keep this window in front, because Windows lowers the raw input rate of background windows. Polling rate, sensor and USB port problems show as a lower rate or scattered intervals.");
    public static string MouseCancel => L("Cancel", "Cancel");
    public static string MouseMeasure => L("Measure", "Measure");
    public static string MouseCollect => L("Collect", "Collect");
    public static string MouseLog => L("Log", "Log");
    public static string MouseLogStop => L("Stop (F2)", "Stop (F2)");
    public static string MouseSave => L("Save CSV…", "Save CSV…");
    public static string MouseLoad => L("Load CSV…", "Load CSV…");
    public static string MouseDistance => L("Distance (cm)", "Distance (cm)");
    public static string MouseCpi => L("CPI", "CPI");
    public static string MouseGraphLabel => L("Graph", "Graph");
    public static string MouseStyleLabel => L("Style", "Style");
    public static string MouseStats => L("Statistics", "Statistics");
    public static string MouseRangeStart => L("From point", "From point");
    public static string MouseRangeEnd => L("to point", "to point");
    public static string MouseHideOutliers => L("Hide stray points", "Hide stray points");
    public static string MouseHideOutliersTip => L("Keeps the few extreme points out of the view so the line isn't flattened (the statistics still count them).", "Keeps the few extreme points out of the view so the line isn't flattened (the statistics still count them).");
    public static string MouseRecordingNoLive => L("Recording: nothing is drawn until it stops, so the screen doesn't delay the mouse reports. Press F2 or the button to stop.", "Recording: nothing is drawn until it stops, so the screen doesn't delay the mouse reports. Press F2 or the button to stop.");
    public static string MouseOutside(int count) => L($"{count:N0} point{(count == 1 ? "" : "s")} outside the view.", $"{count:N0} point{(count == 1 ? "" : "s")} outside the view.");
    public static string MouseRangeNote(int from, int to, int of) => L($"Points {from:N0} to {to:N0} of {of:N0}.", $"Points {from:N0} to {to:N0} of {of:N0}.");
    public static string MouseMeasureTip => L("Measures the CPI: enter a distance, press Measure, then hold the left button, move the mouse exactly that far to the right along a ruler and release.", "Measures the CPI: enter a distance, press Measure, then hold the left button, move the mouse exactly that far to the right along a ruler and release.");
    public static string MouseCollectTip => L("Press Collect, then hold the left button and move the mouse; releasing the button stops.", "Press Collect, then hold the left button and move the mouse; releasing the button stops.");
    public static string MouseLogTip => L("Records every report until you press F2 or Stop, without holding a button.", "Records every report until you press F2 or Stop, without holding a button.");
    public static string MouseIdle => L("Choose Collect, Log or Measure.", "Choose Collect, Log or Measure.");
    public static string MouseArmedCollect => L("Hold the left button and move the mouse quickly in circles; release to stop.", "Hold the left button and move the mouse quickly in circles; release to stop.");
    public static string MouseCollecting => L("Collecting… release the left button to stop.", "Collecting… release the left button to stop.");
    public static string MouseMeasuring => L("Measuring… move the mouse to the end of the distance, then release.", "Measuring… move the mouse to the end of the distance, then release.");
    public static string MouseLogging => L("Logging every report… press F2 or Stop to finish.", "Logging every report… press F2 or Stop to finish.");
    public static string MouseNothing => L("Nothing was recorded: move the mouse while recording.", "Nothing was recorded: move the mouse while recording.");
    public static string MouseDistanceInvalid => L("Enter the distance in centimeters (up to 200).", "Enter the distance in centimeters (up to 200).");
    public static string MouseArmedMeasure(string cm) => L($"Hold the left button and move the mouse {cm} cm to the right in a straight line, then release.", $"Hold the left button and move the mouse {cm} cm to the right in a straight line, then release.");
    public static string MouseMeasured(double cpi) => L($"About {cpi:N0} CPI (counts per inch). Measure again a few times and average if the result moves.", $"About {cpi:N0} CPI (counts per inch). Measure again a few times and average if the result moves.");
    public static string MouseDone(int count) => L($"{count:N0} reports recorded.", $"{count:N0} reports recorded.");
    public static string MouseLoaded(int count, string file) => L($"{count:N0} reports loaded from {file}.", $"{count:N0} reports loaded from {file}.");
    public static string MouseSaved(string file) => L($"Saved to {file}.", $"Saved to {file}.");

    // ---------- Timer tab (Sleep(1) precision) ----------
    public static string TimerNote => L("Times many Sleep(1) calls, the wait games use between frames and inputs. With the resolution left as is, it shows what a program that asks for nothing gets now; KOS Governor's timer resolution only reaches every program with \"Global timer resolution requests\" on. Choosing a resolution asks for it during the run only, to compare values: the best one gives an average closest to 1 ms with the smallest spread.", "Times many Sleep(1) calls, the wait games use between frames and inputs. With the resolution left as is, it shows what a program that asks for nothing gets now; KOS Governor's timer resolution only reaches every program with \"Global timer resolution requests\" on. Choosing a resolution asks for it during the run only, to compare values: the best one gives an average closest to 1 ms with the smallest spread.");
    public static string TimerAsIs => L("As it is now (no request)", "As it is now (no request)");
    public static string TimerRun => L("Run", "Run");
    public static string TimerRequestLabel => L("Resolution", "Resolution");
    public static string TimerCountLabel => L("Calls", "Calls");
    public static string TimerRuns => L("Runs", "Runs");
    public static string TimerNow(double current, double finest, double coarsest) => L($"Timer resolution now {current:0.####} ms (finest {finest:0.####} ms, coarsest {coarsest:0.####} ms).", $"Timer resolution now {current:0.####} ms (finest {finest:0.####} ms, coarsest {coarsest:0.####} ms).");
    public static string TimerRunLabel(string request, double resolution) => L($"{request} · {resolution:0.####} ms in effect", $"{request} · {resolution:0.####} ms in effect");
    public static string TimerRunValue(double mean, double min, double max, double std) => L($"average {mean:0.0000} ms ({mean - 1:+0.0000;-0.0000} ms), {min:0.0000}–{max:0.0000} ms, spread {std:0.0000} ms", $"average {mean:0.0000} ms ({mean - 1:+0.0000;-0.0000} ms), {min:0.0000}–{max:0.0000} ms, spread {std:0.0000} ms");

    // ---------- Ping tab (round trip, jitter and loss) ----------
    public static string PingNote => L("Pings a host at a steady pace (a lost reply is waited for up to 1 s) and graphs every round trip (white), the jitter, how much each reply changed from the previous one (grey), and each lost reply (a mark across the graph). Ping your router first: losses or spikes there come from the cable, Wi-Fi or the PC itself. Then a public server shows the route to the internet. Many game servers don't answer pings, so one that never replies isn't necessarily down.", "Pings a host at a steady pace (a lost reply is waited for up to 1 s) and graphs every round trip (white), the jitter, how much each reply changed from the previous one (grey), and each lost reply (a mark across the graph). Ping your router first: losses or spikes there come from the cable, Wi-Fi or the PC itself. Then a public server shows the route to the internet. Many game servers don't answer pings, so one that never replies isn't necessarily down.");
    public static string PingHostLabel => L("Host", "Host");
    public static string PingIntervalLabel => L("Every", "Every");
    public static string PingDurationLabel => L("For", "For");
    public static string PingStart => L("Start", "Start");
    public static string PingStop => L("Stop", "Stop");
    public static string PingStats => L("Statistics", "Statistics");
    public static string PingGraphX => L("Seconds", "Seconds");
    public static string PingGraphY => L("Round trip (ms)", "Round trip (ms)");
    public static string PingRouter => L("Router", "Router");
    public static string PingInvalidHost => L("Enter a host name or an IP address, without a port.", "Enter a host name or an IP address, without a port.");
    public static string PingRepliesLabel => L("Replies", "Replies");
    public static string PingRoundTripLabel => L("Round trip", "Round trip");
    public static string PingJitterLabel => L("Jitter", "Jitter");
    public static string PingRunning(string host, string address, int sent, int total) => L($"Pinging {host}{(host == address ? "" : $" ({address})")}: {sent} of {total}.", $"Pinging {host}{(host == address ? "" : $" ({address})")}: {sent} of {total}.");
    public static string PingDone(string host, int sent) => L($"Done: {sent} pings to {host}.", $"Done: {sent} pings to {host}.");
    public static string PingStopped(int sent) => L($"Stopped after {sent} pings.", $"Stopped after {sent} pings.");
    public static string PingResolveFailed(string host, string message) => L($"{host} couldn't be resolved: {message}", $"{host} couldn't be resolved: {message}");
    public static string PingReplies(int received, int sent, double lossPercent) => L($"{received} of {sent} · {lossPercent:0.#}% lost", $"{received} of {sent} · {lossPercent:0.#}% lost");
    public static string PingRoundTrip(double min, double avg, double max) => L($"min {min:0.0} ms · average {avg:0.0} ms · max {max:0.0} ms", $"min {min:0.0} ms · average {avg:0.0} ms · max {max:0.0} ms");
    public static string PingJitter(double avg, double max) => L($"average {avg:0.00} ms · max {max:0.0} ms", $"average {avg:0.00} ms · max {max:0.0} ms");
}
