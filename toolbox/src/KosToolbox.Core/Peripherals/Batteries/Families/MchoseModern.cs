using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MCHOSE "device info" read 0900 on report 4D: mice on FF01 or FF0B (out ≥ 64, in ≥ 21), the K87 V3 keyboard receiver on FF80:0001
/// (64/64). Request 4D 01 01 00 00 09 00 00 08: [2] flags 01 = read, [3] length 0, [4..5] command 0900, [8] XOR of [2..8). Reply [0] 4D,
/// [3] length n, [4..5] 0900, data from [8], [8+n] XOR of [2..8+n). n ≥ 14: [8..9] vendor 3837 (the keyboard also [10..11] 23 20 and
/// n ≥ 20), [18] link (0 not linked, 1 cable, 2 receiver), [19] charging (1), [20] level. A shorter answer is the receiver saying its mouse
/// isn't linked (the keyboard's: exactly n = 1 with FF). Up to 3 asks of 250 ms, 150 ms apart, inside one 1000 ms deadline. Wire facts
/// from Wireless Battery src/drivers/mchose_modern.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseModernBattery
{
    public const byte ReportId = 0x4D;

    public static byte[] Request() => new byte[] { 0x01, 0x01, 0x00, 0x00, 0x09, 0x00, 0x00, 0x08 };

    /// <summary>The battery in a reply (report id at [0]), or null when it isn't a valid one.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool keyboard)
    {
        if (r.Length < 9 || r[0] != ReportId || r[4] != 0x00 || r[5] != 0x09) return null;
        int n = r[3];
        if (8 + n >= r.Length) return null;
        var asleep = new PeripheralBattery(null, null, Asleep: true);
        if (n < 14) return !keyboard || n == 1 && r[8] == 0xFF ? asleep : null;
        if (r[8 + n] != BatteryIo.Xor(r[2..(8 + n)]) || r[8] != 0x37 || r[9] != 0x38) return null;
        if (keyboard && (n < 20 || r[10] != 0x23 || r[11] != 0x20)) return null;
        if (r[18] == 0) return asleep;
        return r[20] <= 100 ? new PeripheralBattery(r[20], r[19] == 1) : null;
    }

    static PeripheralBattery? Read(IHidTransport t, bool keyboard)
    {
        var end = BatteryIo.Now() + 1000;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0) PeripheralDriver.Delay(150);
            var left = end - BatteryIo.Now();
            if (left <= 0) break;
            if (BatteryIo.Ask(t, ReportId, Request(), (int)Math.Min(250, left), r => Decode(r, keyboard) is not null) is { } r) return Decode(r, keyboard);
        }
        return null;
    }

    static bool Mouse(HidCollection c) => c.UsagePage is 0xFF01 or 0xFF0B && c.OutputLength >= 64 && c.InputLength >= 21;

    static bool Keyboard(HidCollection c) => c.UsagePage == 0xFF80 && c.Usage == 0x0001 && c.OutputLength == 64 && c.InputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3837, new ushort[] { 0x1014, 0x4028 }, "MCHOSE K7 V2 Ultra+", PeripheralKind.Mouse, Mouse, t => Read(t, false), Tested: true),
        new(0x3837, new ushort[] { 0x1018, 0x1016, 0x102C, 0x102D }, "MCHOSE wireless mouse", PeripheralKind.Mouse, Mouse, t => Read(t, false), Tested: true),
        new(0x3837, new ushort[] { 0x1015 }, "MCHOSE K87 V3", PeripheralKind.Keyboard, Keyboard, t => Read(t, true), Tested: true),
    };
}
