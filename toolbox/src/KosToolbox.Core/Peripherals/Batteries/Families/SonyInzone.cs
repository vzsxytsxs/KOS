using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Sony INZONE H9 II, H5 and INZONE Buds dongles: Sony's HCI packets in output/input report 02 on usage page FF04 (64 bytes), as
/// [02][packet length][packet]. Battery GET to the headset: 01 00 FC 08 96 C3 41 04 01 tid_lo tid_hi sum (sum = byte sum from the 96).
/// Reply event: 04 FF len 00 96 C3 addr 04 type tid_lo tid_hi payload.. sum, addressed to the PC (addr high nibble 1), sum = byte sum
/// from the 00, type 10 (reply) or A0 (notification), same tid. Headsets: payload [charging][percent], percent FF = headset off. Buds:
/// [status][percent] for left, right and case, FF = bud in the case; the lower bud out of the case wins. 1.5 s deadline. Wire facts from
/// Wireless Battery src/drivers/sony_inzone.cpp and sony_inzone_protocol.h at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SonyInzoneBattery
{
    public const byte ReportId = 0x02, BatteryEvent = 0x04;

    static int _tid = 1;

    /// <summary>The next transaction id; 0 and 1 are skipped (the dongle's own notifications use 1).</summary>
    static ushort NextTid()
    {
        var tid = (ushort)Interlocked.Increment(ref _tid);
        if (tid > 1) return tid;
        _tid = 2; // wrapped past 0xFFFF
        return 2;
    }

    /// <summary>The report 02 payload (after the id): packet length, then the battery GET with <paramref name="tid"/>.</summary>
    public static byte[] Request(ushort tid)
    {
        var p = new byte[] { 12, 0x01, 0x00, 0xFC, 0x08, 0x96, 0xC3, 0x41, BatteryEvent, 0x01, (byte)tid, (byte)(tid >> 8), 0 };
        p[12] = BatteryIo.Sum(p.AsSpan(5, 7));
        return p;
    }

    /// <summary>The payload of a battery event for <paramref name="tid"/> in an input report (id at [0]), or null when it isn't one.</summary>
    public static byte[]? Payload(ReadOnlySpan<byte> r, ushort tid, int minPayload)
    {
        if (r.Length < 15 || r[0] != ReportId) return null;
        int n = r[1];
        if (n is < 12 or > 62 || r.Length < n + 2) return null;
        var p = r.Slice(2, n);
        if (p[0] != 0x04 || p[1] != 0xFF || p[3] != 0x00 || p[4] != 0x96 || p[5] != 0xC3 || p[6] >> 4 != 1) return null;
        if (BatteryIo.Sum(p[3..^1]) != p[^1]) return null;
        if (p[7] != BatteryEvent || (p[9] | p[10] << 8) != tid || p[8] is not (0x10 or 0xA0)) return null;
        var payload = p[11..^1];
        return payload.Length >= minPayload ? payload.ToArray() : null;
    }

    /// <summary>Headset payload [charging][percent]; FF = headset off.</summary>
    public static PeripheralBattery Headset(ReadOnlySpan<byte> p) => p[1] == 0xFF
        ? new PeripheralBattery(null, null, Asleep: true)
        : new PeripheralBattery(p[1] <= 100 ? p[1] : null, p[0] != 0);

    /// <summary>Buds payload: left [1], right [3], case [5]; FF = in the case. The lower of the buds out of the case.</summary>
    public static PeripheralBattery Buds(ReadOnlySpan<byte> p)
    {
        int? Level(byte b) => b <= 100 ? b : null;
        var (left, right) = (Level(p[1]), Level(p[3]));
        var percent = left is { } l && right is { } r ? Math.Min(l, r) : left ?? right;
        return percent is { } v ? new PeripheralBattery(v, null) : new PeripheralBattery(null, null, Asleep: true);
    }

    static PeripheralBattery? Read(IHidTransport t, bool buds)
    {
        var tid = NextTid();
        var min = buds ? 6 : 2;
        return BatteryIo.Ask(t, ReportId, Request(tid), 1500, r => Payload(r, tid, min) is not null) is { } reply
            && Payload(reply, tid, min) is { } p ? buds ? Buds(p) : Headset(p) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF04 && c.OutputLength >= 64 && c.InputLength >= 15;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x054C, new ushort[] { 0x0FA8 }, "Sony INZONE H9 II", PeripheralKind.Headset, Accept, t => Read(t, buds: false), Tested: true),
        new(0x054C, new ushort[] { 0x0EBF }, "Sony INZONE H5", PeripheralKind.Headset, Accept, t => Read(t, buds: false), Tested: true),
        new(0x054C, new ushort[] { 0x0EC2 }, "Sony INZONE Buds", PeripheralKind.Headset, Accept, t => Read(t, buds: true), Tested: true),
    };
}
