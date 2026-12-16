using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Bounded request and reply helpers of the read-only battery queries (<see cref="BatteryFamilies"/>). The engine reads every device in
/// turn on one thread, so a device that doesn't answer costs at most the timeout its family gives, and nothing is retried unless the
/// family says so. Report buffers are KOS's: the report id is always at [0], also 0 for a collection without numbered reports.
/// </summary>
public static class BatteryIo
{
    /// <summary>
    /// The longest a silent device may hold the read of the others through its input and output reports, in ms (today's longest battery
    /// read). Feature reports (HidD_Set/GetFeature) are synchronous and have no timeout of KOS's: a device that stalls them holds the
    /// battery thread, never the engine (as before phase 19).
    /// </summary>
    public const int MaxSilentMs = 1500;

    /// <summary>The clock the waits run on, in ms; tests swap it for a virtual one.</summary>
    public static Func<long> Now { get; set; } = () => Environment.TickCount64;

    /// <summary>Drops queued input, writes one output report and reads until <paramref name="accept"/> takes a reply or the time runs out.</summary>
    public static byte[]? Ask(IHidTransport t, byte reportId, ReadOnlySpan<byte> payload, int timeoutMs, Func<byte[], bool>? accept = null)
    {
        t.FlushQueue();
        t.Write(reportId, payload, Math.Min(timeoutMs, HidHandle.DefaultTimeout));
        return Listen(t, timeoutMs, accept);
    }

    /// <summary>Reads input reports, sending nothing, until <paramref name="accept"/> takes one or the time runs out.</summary>
    public static byte[]? Listen(IHidTransport t, int timeoutMs, Func<byte[], bool>? accept = null)
    {
        var end = Now() + timeoutMs;
        for (long left; (left = end - Now()) > 0;)
            if (t.Read((int)Math.Min(left, 100)) is { } r && (accept?.Invoke(r) ?? true)) return r;
        return null;
    }

    /// <summary>Sets a feature report, waits <paramref name="delayMs"/>, then reads feature report <paramref name="getId"/> (the same id by default).</summary>
    public static byte[]? Feature(IHidTransport t, byte reportId, ReadOnlySpan<byte> payload, int delayMs, Func<byte[], bool>? accept = null, byte? getId = null)
    {
        t.SetFeature(reportId, payload);
        PeripheralDriver.Delay(delayMs);
        var r = t.GetFeature(getId ?? reportId);
        return accept?.Invoke(r) ?? true ? r : null;
    }

    /// <summary>The low byte of the sum of <paramref name="bytes"/>.</summary>
    public static byte Sum(ReadOnlySpan<byte> bytes)
    {
        var s = 0;
        foreach (var b in bytes) s += b;
        return (byte)s;
    }

    /// <summary>The XOR of <paramref name="bytes"/>.</summary>
    public static byte Xor(ReadOnlySpan<byte> bytes)
    {
        byte x = 0;
        foreach (var b in bytes) x ^= b;
        return x;
    }
}
