using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MCHOSE V9 Pro 2 headset dongle, the "MC" frame in report 55 on FF07:0222 (≥ 64 bytes). Frame after the id: [0] AA, [1] version 01,
/// [2] flags (1 = XOR checksum), [3] length n (sub-command + body), [4..5] type (00 01 = request), [6] sub-command, body, then the checksum
/// (XOR of [2..6+n), or 0 without the flag). Request: read battery 0B = 55 AA 01 00 01 00 01 0B 00. Reply type 00 01 sub 0B, or the
/// battery notice 00 04 sub 22; body [0] 0 = headset off, [1] level (bits 0–6) and charging (bit 7). Listens 1000 ms. Wire facts from
/// Wireless Battery src/drivers/mchose_headset.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseHeadsetBattery
{
    public const byte ReportId = 0x55;

    public static byte[] Request() => new byte[] { 0xAA, 0x01, 0x00, 0x01, 0x00, 0x01, 0x0B, 0x00 };

    /// <summary>The battery in a reply (report id at [0]), or null when it isn't a valid battery frame.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        if (r.Length < 2 || r[0] != ReportId) return null;
        var f = r[1..];
        if (f.Length < 10 || f[0] != 0xAA || f[1] != 0x01 || f[4] != 0x00 || !(f[5] == 0x01 && f[6] == 0x0B || f[5] == 0x04 && f[6] == 0x22)) return null;
        int n = f[3];
        if (n < 3 || 6 + n >= f.Length || f[6 + n] != (f[2] == 1 ? BatteryIo.Xor(f[2..(6 + n)]) : 0)) return null;
        if (f[7] == 0) return new PeripheralBattery(null, null, Asleep: true);
        return (f[8] & 0x7F) <= 100 ? new PeripheralBattery(f[8] & 0x7F, (f[8] & 0x80) != 0) : null;
    }

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, ReportId, Request(), 1000, r => Decode(r) is not null) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF07 && c.Usage == 0x0222 && c.OutputLength >= 64 && c.InputLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3837, new ushort[] { 0x6011 }, "MCHOSE V9 Pro 2", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
