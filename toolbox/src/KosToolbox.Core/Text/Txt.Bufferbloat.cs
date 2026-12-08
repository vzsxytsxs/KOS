using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Bufferbloat (ping idle and under the user's own download/upload).</summary>
public static partial class Txt
{
    public static string BloatNote => L("Bufferbloat is the lag a full connection adds: while something downloads or uploads, your packets wait in an over-long queue in the router or modem, and games and calls stutter. This test pings your router and a public server every 250 ms for 20 seconds per step. It sends nothing else and downloads nothing: you load the connection yourself. 1. Idle: stop downloads and streams, press Idle. 2. Start a big download (a game update, a speed test's download in the browser), press Download while it runs. 3. Optionally start an upload (a speed test's upload, a large file to the cloud) and press Upload.", "Bufferbloat is the lag a full connection adds: while something downloads or uploads, your packets wait in an over-long queue in the router or modem, and games and calls stutter. This test pings your router and a public server every 250 ms for 20 seconds per step. It sends nothing else and downloads nothing: you load the connection yourself. 1. Idle: stop downloads and streams, press Idle. 2. Start a big download (a game update, a speed test's download in the browser), press Download while it runs. 3. Optionally start an upload (a speed test's upload, a large file to the cloud) and press Upload.");
    public static string BloatHostLabel => L("Public server", "Public server");
    public static string BloatIdle => L("Idle", "Idle");
    public static string BloatDownload => L("Download", "Download");
    public static string BloatUpload => L("Upload", "Upload");
    public static string BloatStop => L("Stop", "Stop");
    public static string BloatResults => L("Results", "Results");
    public static string BloatAdvice => L("What to do", "What to do");
    public static string BloatNoRouter => L("No router found: only the public server is pinged.", "No router found: only the public server is pinged.");
    public static string BloatWaiting => L("Press Idle with nothing else using the connection.", "Press Idle with nothing else using the connection.");
    public static string BloatNeedIdle => L("Measure Idle first: the grade compares each loaded step with it.", "Measure Idle first: the grade compares each loaded step with it.");
    public static string BloatPhaseName(BloatPhase p) => p switch { BloatPhase.Idle => "Idle", BloatPhase.Download => "Download", _ => "Upload" };
    public static string BloatRunning(BloatPhase p, int done, int of) => L($"{BloatPhaseName(p)}: {done} of {of} pings…", $"{BloatPhaseName(p)}: {done} of {of} pings…");
    public static string BloatPhaseDone(BloatPhase p) => p switch
    {
        BloatPhase.Idle => "Idle measured. Now start a big download and press Download while it runs.",
        BloatPhase.Download => "Download measured. Optionally start an upload and press Upload.",
        _ => "Upload measured.",
    };
    public static string BloatNoReply(string host) => L($"{host} didn't answer a single ping: the server, the router or a firewall (KOS Firewall included) blocks ping (ICMP) for this program. Try another public server, or allow the KOS Toolbox in the firewall.", $"{host} didn't answer a single ping: the server, the router or a firewall (KOS Firewall included) blocks ping (ICMP) for this program. Try another public server, or allow the KOS Toolbox in the firewall.");
    public static string BloatStopped => L("Stopped: that step wasn't kept.", "Stopped: that step wasn't kept.");
    public static string BloatResolveFailed(string host, string error) => L($"{host} couldn't be resolved: {error}", $"{host} couldn't be resolved: {error}");
    public static string BloatPhaseValue(BloatStats internet, BloatStats? router, double downMbps, double upMbps) =>
        $"Internet {Ms(internet.MedianMs)} (95 %: {Ms(internet.P95Ms)}), {internet.LossPercent:0.#} % lost"
        + (router is { } r ? $" · router {Ms(r.MedianMs)} (95 %: {Ms(r.P95Ms)})" : "")
        + $" · traffic {downMbps:0.#} Mbps down, {upMbps:0.#} Mbps up";
    static string Ms(double? v) => v is { } x ? $"{x:0.0} ms" : "no reply";
    public static string GradeName(BloatGrade g) => g == BloatGrade.APlus ? "A+" : g.ToString();
    public static string BloatGradeValue(BloatGrade g, double? added) => added is { } a ? $"{GradeName(g)} (+{a:0} ms under load)" : $"{GradeName(g)} (no reply under load)";
    public static string BloatGradeLabel(BloatPhase p) => L($"Grade, {BloatPhaseName(p).ToLowerInvariant()}", $"Grade, {BloatPhaseName(p).ToLowerInvariant()}");
    public static string BloatNotLoaded(BloatPhase p, double mbps) => L($"The {BloatPhaseName(p).ToLowerInvariant()} moved only {mbps:0.#} Mbps: the connection wasn't loaded, so this step says nothing. Start the {BloatPhaseName(p).ToLowerInvariant()} first, then press the button while it runs.", $"The {BloatPhaseName(p).ToLowerInvariant()} moved only {mbps:0.#} Mbps: the connection wasn't loaded, so this step says nothing. Start the {BloatPhaseName(p).ToLowerInvariant()} first, then press the button while it runs.");
    public static string BloatGood => L("Your connection keeps its latency under load: nothing to fix.", "Your connection keeps its latency under load: nothing to fix.");
    public static string BloatFix => L("Turn on SQM (Smart Queue Management, with cake or fq_codel) or the router's own QoS / bandwidth control, set to about 85–95 % of the speeds you really get, then test again. Routers without it can often get it from a firmware update or OpenWrt; a modem in bridge mode behind such a router works too. Prioritising your PC in QoS doesn't fix bufferbloat by itself: the queue has to be kept short.", "Turn on SQM (Smart Queue Management, with cake or fq_codel) or the router's own QoS / bandwidth control, set to about 85–95 % of the speeds you really get, then test again. Routers without it can often get it from a firmware update or OpenWrt; a modem in bridge mode behind such a router works too. Prioritising your PC in QoS doesn't fix bufferbloat by itself: the queue has to be kept short.");
    public static string BloatLocal => L("The ping to your router rose too: the queue is on the link between this PC and the router. Use a cable instead of Wi-Fi, or a less crowded Wi-Fi channel, and check the network card's settings.", "The ping to your router rose too: the queue is on the link between this PC and the router. Use a cable instead of Wi-Fi, or a less crowded Wi-Fi channel, and check the network card's settings.");
}
