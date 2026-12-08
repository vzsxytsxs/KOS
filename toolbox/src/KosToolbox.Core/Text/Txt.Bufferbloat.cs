using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Bufferbloat (ping idle and under the user's own download/upload).</summary>
public static partial class Txt
{
    public const string BloatNote = "Bufferbloat is the lag a full connection adds: while something downloads or uploads, your packets wait in an over-long queue in the router or modem, and games and calls stutter. This test pings your router and a public server every 250 ms for 20 seconds per step. It sends nothing else and downloads nothing: you load the connection yourself. 1. Idle: stop downloads and streams, press Idle. 2. Start a big download (a game update, a speed test's download in the browser), press Download while it runs. 3. Optionally start an upload (a speed test's upload, a large file to the cloud) and press Upload.",
        BloatHostLabel = "Public server", BloatIdle = "Idle", BloatDownload = "Download", BloatUpload = "Upload", BloatStop = "Stop",
        BloatResults = "Results", BloatAdvice = "What to do", BloatNoRouter = "No router found: only the public server is pinged.",
        BloatWaiting = "Press Idle with nothing else using the connection.",
        BloatNeedIdle = "Measure Idle first: the grade compares each loaded step with it.";
    public static string BloatPhaseName(BloatPhase p) => p switch { BloatPhase.Idle => "Idle", BloatPhase.Download => "Download", _ => "Upload" };
    public static string BloatRunning(BloatPhase p, int done, int of) => $"{BloatPhaseName(p)}: {done} of {of} pings…";
    public static string BloatPhaseDone(BloatPhase p) => p switch
    {
        BloatPhase.Idle => "Idle measured. Now start a big download and press Download while it runs.",
        BloatPhase.Download => "Download measured. Optionally start an upload and press Upload.",
        _ => "Upload measured.",
    };
    public static string BloatNoReply(string host) => $"{host} didn't answer a single ping: the server, the router or a firewall (KOS Firewall included) blocks ping (ICMP) for this program. Try another public server, or allow the KOS Toolbox in the firewall.";
    public const string BloatStopped = "Stopped: that step wasn't kept.";
    public static string BloatResolveFailed(string host, string error) => $"{host} couldn't be resolved: {error}";
    public static string BloatPhaseValue(BloatStats internet, BloatStats? router, double downMbps, double upMbps) =>
        $"Internet {Ms(internet.MedianMs)} (95 %: {Ms(internet.P95Ms)}), {internet.LossPercent:0.#} % lost"
        + (router is { } r ? $" · router {Ms(r.MedianMs)} (95 %: {Ms(r.P95Ms)})" : "")
        + $" · traffic {downMbps:0.#} Mbps down, {upMbps:0.#} Mbps up";
    static string Ms(double? v) => v is { } x ? $"{x:0.0} ms" : "no reply";
    public static string GradeName(BloatGrade g) => g == BloatGrade.APlus ? "A+" : g.ToString();
    public static string BloatGradeValue(BloatGrade g, double? added) => added is { } a ? $"{GradeName(g)} (+{a:0} ms under load)" : $"{GradeName(g)} (no reply under load)";
    public static string BloatGradeLabel(BloatPhase p) => $"Grade, {BloatPhaseName(p).ToLowerInvariant()}";
    public static string BloatNotLoaded(BloatPhase p, double mbps) =>
        $"The {BloatPhaseName(p).ToLowerInvariant()} moved only {mbps:0.#} Mbps: the connection wasn't loaded, so this step says nothing. Start the {BloatPhaseName(p).ToLowerInvariant()} first, then press the button while it runs.";
    public const string BloatGood = "Your connection keeps its latency under load: nothing to fix.",
        BloatFix = "Turn on SQM (Smart Queue Management, with cake or fq_codel) or the router's own QoS / bandwidth control, set to about 85–95 % of the speeds you really get, then test again. Routers without it can often get it from a firmware update or OpenWrt; a modem in bridge mode behind such a router works too. Prioritising your PC in QoS doesn't fix bufferbloat by itself: the queue has to be kept short.",
        BloatLocal = "The ping to your router rose too: the queue is on the link between this PC and the router. Use a cable instead of Wi-Fi, or a less crowded Wi-Fi channel, and check the network card's settings.";
}
