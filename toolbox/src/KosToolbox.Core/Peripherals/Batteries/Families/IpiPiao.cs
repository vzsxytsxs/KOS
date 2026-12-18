using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// IPI PIAO mice (2.4 GHz receiver and cables): feature report 03 on FF00:0001, 64 bytes. Request 03 sum 50 00 00 cmd sub, sum = low byte
/// of bytes 1..63. Reply 03 50 status len 00 ..: status 0 = OK, 2 = mouse asleep; data at [7] when [5] echoes the command, at [6] when [5]
/// echoes the sub (or its low bits). Link 47 00 (receiver only): data[0] ≠ 0 = linked. Basics 4F 81: data[0] bit 7 charging, bits 0–6
/// percent. Wire facts from Wireless Battery src/drivers/piao.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class IpiPiaoBattery
{
    public const byte ReportId = 0x03, Link = 0x47, Basics = 0x4F, BasicsSub = 0x81;

    public static byte[] Request(byte command, byte sub)
    {
        var p = new byte[63];
        p[1] = 0x50;
        p[4] = command;
        p[5] = sub;
        p[0] = BatteryIo.Sum(p.AsSpan(1));
        return p;
    }

    /// <summary>The data of an OK reply (report id at [0]) to <paramref name="command"/>, or null.</summary>
    public static byte[]? Data(ReadOnlySpan<byte> r, byte command, byte sub)
    {
        if (r.Length < 8 || r[0] != ReportId || r[2] != 0 || r[4] != 0) return null;
        var at = r[5] == command ? 7 : r[5] == sub || r[5] == (sub & 0x0F) || r[5] == (sub & 0x7F) ? 6 : 0;
        int length = r[3];
        return at == 0 || length == 0 || at + length > r.Length ? null : r.Slice(at, length).ToArray();
    }

    /// <summary>Status 2: the receiver says the mouse is asleep.</summary>
    public static bool Asleep(ReadOnlySpan<byte> r) => r.Length >= 8 && r[0] == ReportId && r[2] == 0x02;

    public static PeripheralBattery? DecodeBasics(byte value) => (value & 0x7F) > 100 ? null : new PeripheralBattery(value & 0x7F, (value & 0x80) != 0);

    /// <summary>
    /// One query: set it once, then up to 6 reads 120 ms apart. The source also sends the link query again before the fourth read of the
    /// basics as a wake poke; KOS doesn't (phase 19 item 6: never wake a sleeping device more than today).
    /// </summary>
    static (byte[]? Data, bool Asleep) Query(IHidTransport t, byte command, byte sub)
    {
        var asleep = false;
        t.SetFeature(ReportId, Request(command, sub));
        for (var attempt = 0; attempt < 6; attempt++)
        {
            PeripheralDriver.Delay(120);
            var r = t.GetFeature(ReportId);
            asleep |= Asleep(r);
            if (Data(r, command, sub) is { } data) return (data, asleep);
        }
        return (null, asleep);
    }

    static PeripheralBattery? Read(IHidTransport t, bool receiver)
    {
        if (receiver)
        {
            var (link, _) = Query(t, Link, 0);
            if (link is null) return null;
            if (link[0] == 0) return new PeripheralBattery(null, null, Asleep: true);
        }
        var (basics, asleep) = Query(t, Basics, BasicsSub);
        return basics is not null ? DecodeBasics(basics[0]) : asleep ? new PeripheralBattery(null, null, Asleep: true) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.FeatureLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x372E, new ushort[] { 0x1014 }, "IPI PIAO wireless mouse", PeripheralKind.Mouse, Accept, t => Read(t, true), Tested: true),
        new(0x372E, new ushort[] { 0x1015, 0x1028, 0x1056 }, "IPI PIAO wireless mouse", PeripheralKind.Mouse, Accept, t => Read(t, false), Tested: true),
    };
}
