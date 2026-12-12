using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// EWEADN S7 / S9, Royal Kludge M3 and MACHENIKE L9 X1 mice (BeiYing protocol, VID 372E): feature report 03 on FF00:0001 (64 bytes).
/// Request 03 sum 50 00 seq cmd sub (sum = low byte of bytes 2..63; seq 00 for EWEADN, 02 for RK and MACHENIKE), read back with get
/// feature 03 after 100 ms (RK: 200 ms first), up to 3 times: reply 03 50 ack len seq x data.. with ack 0, the seq echoed (RK: [5] = 1)
/// and data from [6]. Link check 47 00 (EWEADN receivers): data 1 = mouse linked. Battery 4F 81: data bit 7 charging, bits 0–6 percent.
/// Wire facts from Wireless Battery src/drivers/eweadn.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class EweadnBattery
{
    public const byte ReportId = 0x03, Link = 0x47, Battery = 0x4F, BatterySub = 0x81;
    public const byte EweadnSequence = 0x00, RkSequence = 0x02;

    /// <summary>The 63-byte payload after the report id.</summary>
    public static byte[] Request(byte command, byte sub, byte sequence)
    {
        var p = new byte[63];
        p[1] = 0x50;
        p[3] = sequence;
        p[4] = command;
        p[5] = sub;
        p[0] = BatteryIo.Sum(p);
        return p;
    }

    /// <summary>The first data byte of a reply (report id at [0]) to a request with <paramref name="sequence"/>, or null when it isn't one.</summary>
    public static byte? Data(ReadOnlySpan<byte> r, byte sequence, bool rk) =>
        r.Length >= 8 && r[0] == ReportId && r[2] == 0 && r[4] == sequence && (!rk || r[5] == 1) && r[3] >= 1 && 6 + r[3] <= r.Length ? r[6] : null;

    /// <summary>Battery data byte: bit 7 charging, bits 0–6 percent (above 100 is not a reading).</summary>
    public static PeripheralBattery? Decode(byte data) => (data & 0x7F) <= 100 ? new PeripheralBattery(data & 0x7F, (data & 0x80) != 0) : null;

    static byte? Ask(IHidTransport t, byte command, byte sub, bool rk)
    {
        var sequence = rk ? RkSequence : EweadnSequence;
        t.SetFeature(ReportId, Request(command, sub, sequence));
        for (var read = 0; read < 3; read++)
        {
            PeripheralDriver.Delay(rk && read == 0 ? 200 : 100);
            if (Data(t.GetFeature(ReportId), sequence, rk) is { } d) return d;
        }
        return null;
    }

    static Func<IHidTransport, PeripheralBattery?> Reader(bool linkCheck, bool rk) => t =>
    {
        if (linkCheck)
        {
            if (Ask(t, Link, 0x00, rk) is not { } linked) return null;
            if (linked != 1) return new PeripheralBattery(null, null, Asleep: true); // receiver says the mouse is off or out of range
        }
        return Ask(t, Battery, BatterySub, rk) is { } data ? Decode(data) : null;
    };

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.FeatureLength == 64;

    static VendorBatteryModel Mouse(string name, bool linkCheck, bool rk, params ushort[] pids) =>
        new(0x372E, pids, name, PeripheralKind.Mouse, Accept, Reader(linkCheck, rk), Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse("EWEADN wireless mouse", true, false, 0x1026, 0x1033, 0x103D, 0x1055),
        Mouse("EWEADN S9 Ultra", false, false, 0x1027),
        Mouse("EWEADN S9 Pro", false, false, 0x1029),
        Mouse("EWEADN S9 Max", false, false, 0x105E),
        Mouse("EWEADN S9 Ultra+", false, false, 0x108D),
        Mouse("Royal Kludge M3", false, true, 0x1019, 0x102A),
        Mouse("MACHENIKE L9 X1", false, true, 0x101F, 0x1020, 0x104F),
    };
}
