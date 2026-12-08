namespace KosToolbox.Core.Latency;

/// <summary>The three parts of a bufferbloat test: the link left alone, then while the user's own download runs, then their upload.</summary>
public enum BloatPhase { Idle, Download, Upload }

/// <summary>A grade for the latency a loaded link adds, from A+ (nothing anyone notices) to F (calls and games break up).</summary>
public enum BloatGrade { APlus, A, B, C, D, F }

/// <summary>The pings of one phase to one host: the typical round trip (median), the slow end (95th percentile) and the losses.</summary>
public sealed record BloatStats(int Sent, int Received, double? MedianMs, double? P95Ms)
{
    public double LossPercent => Sent == 0 ? 0 : 100.0 * (Sent - Received) / Sent;
}

/// <summary>
/// Bufferbloat: how much latency a full link adds. The same pings run while the link is idle and while it is loaded; the loaded median
/// minus the idle median is the added latency, graded on a common scale. Pings to the router tell where it piles up: when they rise too,
/// the queue is on the local link (Wi-Fi, the PC's own network card), otherwise in the modem/router's internet side, which SQM/QoS fixes.
/// </summary>
public static class Bufferbloat
{
    /// <summary>A phase whose link moved less than this on average wasn't loaded: its numbers say nothing about bufferbloat.</summary>
    public const double LoadedMbps = 5;
    /// <summary>The router's own rise from which the local link is the one queueing.</summary>
    public const double LocalRiseMs = 15;

    public static BloatStats Stats(IReadOnlyList<double?> rtts)
    {
        var got = rtts.Where(r => r is not null).Select(r => r!.Value).Order().ToArray();
        return got.Length == 0 ? new BloatStats(rtts.Count, 0, null, null) : new BloatStats(rtts.Count, got.Length, Percentile(got, 0.5), Percentile(got, 0.95));
    }

    /// <summary>Linear interpolation between the closest ranks of a sorted array.</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double q)
    {
        if (sorted.Count == 0) return double.NaN;
        var at = q * (sorted.Count - 1);
        var lo = (int)Math.Floor(at);
        var hi = Math.Min(lo + 1, sorted.Count - 1);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (at - lo);
    }

    /// <summary>The latency the load added (loaded median − idle median), never below 0; null when either phase got no reply.</summary>
    public static double? Added(BloatStats idle, BloatStats loaded) =>
        idle.MedianMs is { } i && loaded.MedianMs is { } l ? Math.Max(0, l - i) : null;

    /// <summary>Under 5 ms A+, under 30 A, under 60 B, under 200 C, under 400 D, else F.</summary>
    public static BloatGrade Grade(double addedMs) => addedMs switch
    {
        < 5 => BloatGrade.APlus,
        < 30 => BloatGrade.A,
        < 60 => BloatGrade.B,
        < 200 => BloatGrade.C,
        < 400 => BloatGrade.D,
        _ => BloatGrade.F,
    };

    /// <summary>A loaded phase that lost a tenth of its pings is graded F whatever the latency: the queue is dropping instead of waiting.</summary>
    public static BloatGrade GradeOf(BloatStats idle, BloatStats loaded) =>
        loaded.LossPercent >= 10 && loaded.LossPercent > idle.LossPercent + 5 ? BloatGrade.F
        : Added(idle, loaded) is { } added ? Grade(added) : BloatGrade.F;

    /// <summary>Average megabits per second from two readings of a byte counter.</summary>
    public static double Mbps(long bytesBefore, long bytesAfter, double seconds) =>
        seconds <= 0 || bytesAfter < bytesBefore ? 0 : (bytesAfter - bytesBefore) * 8 / seconds / 1e6;

    /// <summary>Bytes received and sent so far by the connected network adapters (loopback and tunnels left out): read before and after a phase.</summary>
    public static (long Received, long Sent) Traffic()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up
                    || n.NetworkInterfaceType is System.Net.NetworkInformation.NetworkInterfaceType.Loopback or System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                var s = n.GetIPStatistics();
                rx += s.BytesReceived;
                tx += s.BytesSent;
            }
        }
        catch (System.Net.NetworkInformation.NetworkInformationException) { } // the adapters can't be read: the throughput reads 0 and the step is flagged as not loaded
        return (rx, tx);
    }

    /// <summary>The router rose too: the queue is on the local link (Wi-Fi or the PC's network card), not at the internet side of the router.</summary>
    public static bool LocalLinkQueues(BloatStats routerIdle, BloatStats routerLoaded) =>
        Added(routerIdle, routerLoaded) is { } rise && rise >= LocalRiseMs;
}
