using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.SystemInfo;

public enum CompositorState { Unknown, Good, Degraded, Stalled }

/// <summary>What made a reading degraded or stalled (the Stability page words it).</summary>
public enum CompositorWhy { None, LateFrames, SlowCompose, BusyThread, BusyProcess, Stuck, BusyWithoutFrames }

/// <summary>
/// One frame the desktop compositor completed, on the clock of the monitor it went to (its own refresh counter and period, so monitors
/// with different rates, and VRR, each compare with their own).
/// </summary>
/// <param name="Target">The monitor (composition target) it went to.</param>
/// <param name="Refresh">The refresh it was meant for.</param>
/// <param name="CompletedRefresh">The refresh it reached the screen on.</param>
/// <param name="ComposeMs">From the start of composition to the present.</param>
/// <param name="LateMs">How long after the meant refresh it reached the screen (0 or less = on time).</param>
public readonly record struct CompositorFrame(int Target, long Refresh, long CompletedRefresh, double ComposeMs, double PeriodMs, double LateMs);

/// <summary>
/// The compositor's health at one reading (KOS Engine, every few seconds while gamemode is on or the Stability page is open): the frames it
/// completed since the last reading, dwm.exe's CPU and private memory, and whether the main monitor has hardware overlay planes (MPO).
/// </summary>
public sealed class CompositorReading
{
    public DateTime At { get; set; }
    public CompositorState State { get; set; }
    public CompositorWhy Why { get; set; }
    /// <summary>Frames read; of them, the ones composed back to back (each within <see cref="CompositorHealth.BackToBack"/> refreshes of the previous).</summary>
    public int Frames { get; set; }
    public int Continuous { get; set; }
    /// <summary>Back-to-back frames that reached the screen a refresh or more late (a repeated frame on screen).</summary>
    public int Late { get; set; }
    public double ComposeAvgMs { get; set; }
    public double ComposeWorstMs { get; set; }
    /// <summary>The refresh period of the first monitor read (ms).</summary>
    public double PeriodMs { get; set; }
    public long WorstLateRefreshes { get; set; }
    public int Monitors { get; set; }
    /// <summary>False where Windows doesn't give frame statistics (then only the CPU parts count).</summary>
    public bool FramesAvailable { get; set; }
    public int Pid { get; set; }
    /// <summary>dwm.exe's CPU use and its busiest thread's, as a share of one core.</summary>
    public double Cpu { get; set; }
    public double BusiestThread { get; set; }
    public long PrivateBytes { get; set; }
    /// <summary>Hardware overlay planes on the main monitor; null = unknown.</summary>
    public bool? Mpo { get; set; }
    /// <summary>dwm.exe's memory or CPU stayed far above normal (<see cref="CompositorHealth.Leaking"/>): the restart button stands out.</summary>
    public bool Leak { get; set; }
    /// <summary>Gamemode was on when the engine read it: the restart button is off then (<see cref="CompositorRestart.Problem"/>).</summary>
    public bool Gamemode { get; set; }
}

/// <summary>
/// The limits that turn a reading into good, degraded or stalled, and the engine → toolbox channel (compositor.json in the admin-only
/// governor folder, written by the engine; the toolbox only reads it and touches compositor.watch while the Stability page is open).
/// The limits are the KOS's own numbers, written in the Phase 19 report so they can be tuned:
/// an idle desktop composes a few frames now and then, and about one in five of those lands one refresh late (Phase 19 item 0 probe), so
/// lateness only counts among frames composed back to back (animation, video at the refresh rate, a windowed game).
/// </summary>
public static class CompositorHealth
{
    /// <summary>A frame meant for a refresh at most this many after the previous one's is "back to back".</summary>
    public const int BackToBack = 2;
    /// <summary>Back-to-back frames needed before lateness is judged.</summary>
    public const int MinFrames = 60;
    /// <summary>Share of back-to-back frames late that makes a reading degraded.</summary>
    public const double LateShare = 0.10;
    /// <summary>Average composition time against the refresh period that makes a reading degraded.</summary>
    public const double ComposeShare = 0.5;
    /// <summary>dwm.exe's busiest thread / the whole process, as a share of one core, that makes a reading degraded.</summary>
    public const double ThreadBusy = 0.6, ProcessBusy = 1.0;
    /// <summary>A thread this busy while no frame completed: the compositor spins without drawing (stalled).</summary>
    public const double ThreadSpinning = 0.95;
    /// <summary>Frames were started but none completed for this long: stalled.</summary>
    public const double StuckSeconds = 2;
    /// <summary>Leak: private memory at or over <see cref="LeakBytes"/>, or CPU at or over <see cref="LeakCpu"/> of a core for <see cref="LeakSeconds"/> of readings.</summary>
    public const long LeakBytes = 1L << 30;
    public const double LeakCpu = 0.3, LeakSeconds = 120;

    /// <summary>One frame late: it reached the screen on a later refresh than meant, at least half a period after it (VRR moves the refresh, not the time).</summary>
    public static bool IsLate(CompositorFrame f) => f.CompletedRefresh > f.Refresh && f.LateMs >= f.PeriodMs / 2;

    /// <summary>
    /// The reading's numbers from the frames (in any order; each monitor's are compared with its own) and dwm.exe's load, and its state
    /// before hysteresis (<see cref="Settle"/>).
    /// </summary>
    /// <param name="stuckSeconds">How long frames have been started without one completing (0 = not stuck).</param>
    public static CompositorReading Judge(IReadOnlyList<CompositorFrame> frames, bool framesAvailable, double cpu, double busiestThread, double stuckSeconds)
    {
        var r = new CompositorReading { FramesAvailable = framesAvailable, Frames = frames.Count, Cpu = cpu, BusiestThread = busiestThread };
        foreach (var target in frames.GroupBy(f => f.Target))
        {
            r.Monitors++;
            long? previous = null;
            foreach (var f in target.OrderBy(f => f.Refresh))
            {
                if (previous is { } p && f.Refresh - p <= BackToBack)
                {
                    r.Continuous++;
                    if (IsLate(f)) r.Late++;
                }
                previous = f.Refresh;
                r.WorstLateRefreshes = Math.Max(r.WorstLateRefreshes, f.CompletedRefresh - f.Refresh);
            }
        }
        if (frames.Count > 0)
        {
            r.ComposeAvgMs = Math.Round(frames.Average(f => f.ComposeMs), 3);
            r.ComposeWorstMs = Math.Round(frames.Max(f => f.ComposeMs), 3);
            r.PeriodMs = Math.Round(frames[0].PeriodMs, 3);
        }
        var (compose, period) = frames.Count > 0 ? (frames.Average(f => f.ComposeMs), frames.Average(f => f.PeriodMs)) : (0, 0);
        (r.State, r.Why) =
            stuckSeconds >= StuckSeconds ? (CompositorState.Stalled, CompositorWhy.Stuck)
            : busiestThread >= ThreadSpinning && framesAvailable && frames.Count == 0 ? (CompositorState.Stalled, CompositorWhy.BusyWithoutFrames)
            : r.Continuous >= MinFrames && r.Late >= r.Continuous * LateShare ? (CompositorState.Degraded, CompositorWhy.LateFrames)
            : period > 0 && compose >= period * ComposeShare ? (CompositorState.Degraded, CompositorWhy.SlowCompose)
            : busiestThread >= ThreadBusy ? (CompositorState.Degraded, CompositorWhy.BusyThread)
            : cpu >= ProcessBusy ? (CompositorState.Degraded, CompositorWhy.BusyProcess)
            : (CompositorState.Good, CompositorWhy.None);
        return r;
    }

    /// <summary>Degraded only when the reading before was judged degraded or stalled too (one busy moment is not a problem); stalled at once.</summary>
    public static void Settle(CompositorReading now, CompositorState previousJudged)
    {
        if (now.State == CompositorState.Degraded && previousJudged is not (CompositorState.Degraded or CompositorState.Stalled))
            (now.State, now.Why) = (CompositorState.Good, CompositorWhy.None);
    }

    /// <summary>Whether dwm.exe looks like it leaks: <see cref="LeakBytes"/> of private memory, or <see cref="LeakCpu"/> for <see cref="LeakSeconds"/> of readings in a row.</summary>
    public static bool Leaking(long privateBytes, double busySeconds) => privateBytes >= LeakBytes || busySeconds >= LeakSeconds;

    // ---- channel ----
    public static string FilePath => Path.Combine(GovernorFanCurve.Directory, "compositor.json");
    /// <summary>Touched by the toolbox while the Stability page is open; the engine reads only its time.</summary>
    public static string WatchPath => Path.Combine(GovernorFanCurve.Directory, "compositor.watch");
    /// <summary>A watch file older than this means nobody is looking.</summary>
    public static readonly TimeSpan WatchFor = TimeSpan.FromSeconds(15);

    /// <summary>Whether the Stability page was open in the last <see cref="WatchFor"/> (a missing or unreadable file: no).</summary>
    public static bool Watched(DateTime utcNow)
    {
        try { return File.Exists(WatchPath) && utcNow - File.GetLastWriteTimeUtc(WatchPath) < WatchFor; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Engine only (already elevated): the last reading.</summary>
    public static void Publish(CompositorReading r)
    {
        GpuTuner.PrepareDirectory(GovernorFanCurve.Directory);
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        JsonFile.Save(FilePath, r, KosJson.Default.CompositorReading);
    }

    /// <summary>The last reading, or null (none, refused, unreadable).</summary>
    public static CompositorReading? Load()
    {
        try { return File.Exists(FilePath) && GovernorFanCurve.Problem(FilePath) is null ? JsonFile.Load(FilePath, KosJson.Default.CompositorReading) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }
}
