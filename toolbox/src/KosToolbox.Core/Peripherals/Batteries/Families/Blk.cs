using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// BLK headset dongles: output report 55, payload 65 01, on FF90:0001 (the V9 Turbo family also FF82:0001), 64-byte reports. Reply (also
/// pushed unsolicited) 55 65 level state: state 02 on battery, 03 charging, 04 full, 1A headset off. The strict variant (MCHOSE V9 PRO
/// dongle 291D:385D) takes only states 02/03/04 and also 55 0A as headset off; the lenient one (V9 Turbo) gives the level for any other
/// state. Level above 100 is no reading. Shared with the AULA A7Pro and hub 55 65 rows. Wire facts from Wireless Battery
/// src/drivers/mchose_v9pro.cpp and mchose_v9turbo.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class BlkBattery
{
    public const byte ReportId = 0x55, Command = 0x65;

    public static byte[] Request() => new byte[] { Command, 0x01 };

    /// <summary>The battery in a reply (report id at [0]), or null when it isn't a reading.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool strict)
    {
        if (strict && r.Length >= 2 && r[0] == ReportId && r[1] == 0x0A) return new PeripheralBattery(null, null, Asleep: true);
        if (r.Length < 4 || r[0] != ReportId || r[1] != Command) return null;
        if (r[3] == 0x1A) return new PeripheralBattery(null, null, Asleep: true);
        if (r[2] > 100 || strict && r[3] is not (2 or 3 or 4)) return null;
        return r[3] == 4 ? new PeripheralBattery(100, true) : new PeripheralBattery(r[2], r[3] == 3); // full: on power at 100 %
    }

    static byte[]? Ask(IHidTransport t, int ms, bool strict) => BatteryIo.Ask(t, ReportId, Request(), ms, r => Decode(r, strict) is not null);

    /// <summary>The strict read: the source asks the V9 PRO twice for 1000 ms each; the second ask gets what's left of the 1.5 s budget.</summary>
    public static PeripheralBattery? ReadStrict(IHidTransport t) => (Ask(t, 1000, true) ?? Ask(t, 500, true)) is { } r ? Decode(r, true) : null;

    /// <summary>The lenient read: one ask of 1000 ms.</summary>
    public static PeripheralBattery? ReadLenient(IHidTransport t) => Ask(t, 1000, false) is { } r ? Decode(r, false) : null;

    static bool Lengths(HidCollection c) => c.Usage == 0x0001 && c.OutputLength >= 64 && c.InputLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x291D, new ushort[] { 0x385D }, "MCHOSE V9 PRO", PeripheralKind.Headset, c => c.UsagePage == 0xFF90 && Lengths(c), ReadStrict, Tested: true),
        new(0x3837, new ushort[] { 0x600A }, "MCHOSE V9 Turbo+", PeripheralKind.Headset, c => c.UsagePage is 0xFF90 or 0xFF82 && Lengths(c), ReadLenient, Tested: true),
        new(0x3837, new ushort[] { 0x6009 }, "MCHOSE V9 Turbo Headset", PeripheralKind.Headset, c => c.UsagePage is 0xFF90 or 0xFF82 && Lengths(c), ReadLenient, Tested: true),
        new(0x3837, new ushort[] { 0x600D }, "MCHOSE V9 Turbo", PeripheralKind.Headset, c => c.UsagePage is 0xFF90 or 0xFF82 && Lengths(c), ReadLenient, Tested: true),
    };
}
