using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ASTRO A50 X and A50 Gen 5 base stations: numbered report 02 on FF32:0074 (64 bytes). Request 02 0C 03 00 06 0C (the battery read,
/// no payload). Reply 02 0C [len ≥ 6] 00 06 [00 or 0C] [level 0–100] .. [8] charging; volume and mix events in between are skipped.
/// Wire facts from Wireless Battery src/drivers/astro.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class AstroBattery
{
    public const byte ReportId = 0x02;

    public static byte[] Request() => new byte[] { 0x0C, 0x03, 0x00, 0x06, 0x0C };

    /// <summary>A battery reply (report id at [0]).</summary>
    public static bool IsBattery(ReadOnlySpan<byte> r) =>
        r.Length >= 9 && r[0] == ReportId && r[1] == 0x0C && r[2] >= 6 && r[2] + 3 <= r.Length && r[3] == 0 && r[4] == 0x06
        && r[5] is 0x00 or 0x0C && r[6] <= 100;

    public static PeripheralBattery Decode(ReadOnlySpan<byte> r) => new(r[6], r[8] != 0);

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, ReportId, Request(), 1000, r => IsBattery(r)) is { } reply ? Decode(reply) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF32 && c.Usage == 0x0074 && c.InputLength == 64 && c.OutputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x046D, new ushort[] { 0x0B0B }, "ASTRO A50 X", PeripheralKind.Headset, Accept, Read, Tested: true),
        new(0x046D, new ushort[] { 0x0B1C }, "ASTRO A50 Gen 5", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
