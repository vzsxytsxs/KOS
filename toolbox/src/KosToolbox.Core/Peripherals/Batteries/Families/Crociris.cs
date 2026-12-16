using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// CROCIRIS X7 / X7 Ultra Max on the 8K receiver 36F9:AA20: FF0A:0001, report id 0 + 64 bytes. Request AA 12 00 00 (GetDeviceStatus,
/// read-only); reply 55 12 [len ≥ 2] 00 [charging 0/1] [level] [full]. A sleeping mouse shows up as level 0 from the receiver. KOS's
/// buffer puts the report id 0 in front, so 55 is at [1]. Wire facts from Wireless Battery src/drivers/crociris.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class CrocirisBattery
{
    public static byte[] Request() => new byte[] { 0xAA, 0x12, 0x00, 0x00 };

    /// <summary>A well-formed GetDeviceStatus reply (report id 0 at [0]).</summary>
    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 7 && r[1] == 0x55 && r[2] == 0x12 && r[3] >= 2 && r.Length >= 5 + r[3] && r[5] <= 1;

    /// <summary>The battery of a status reply; level 0 = the mouse sleeps behind the receiver; null for an implausible level.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) => r[6] switch
    {
        0 => new PeripheralBattery(null, null, Asleep: true),
        <= 100 => new PeripheralBattery(r[6], r[5] == 1 || r[3] > 2 && r[7] == 1),
        _ => null,
    };

    static PeripheralBattery? Read(IHidTransport t)
    {
        PeripheralBattery? asleep = null;
        // A level-0 answer is kept looking past: a later report may carry a level; if none does, the mouse sleeps.
        var reply = BatteryIo.Ask(t, 0, Request(), 1000, r =>
        {
            if (!IsStatus(r) || Decode(r) is not { } b) return false;
            if (b.Asleep) { asleep = b; return false; }
            return true;
        });
        return reply is null ? asleep : Decode(reply);
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF0A && c.Usage == 0x0001 && c.InputLength >= 7 && c.OutputLength >= 5;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x36F9, new ushort[] { 0xAA20 }, "CROCIRIS X7", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
