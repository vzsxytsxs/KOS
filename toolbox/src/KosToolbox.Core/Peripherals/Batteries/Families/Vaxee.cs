using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// VAXEE receivers and the ZYGEN NP-01S V2 cable: feature report 0E on FF05:0001 (64 bytes). Request 0E A5 cmd 01 01 (01 = read; 02 would
/// be a write and is never sent), reply 0E A5 cmd .. 01 value. Battery cmd 0B: value 0–20, ×5 %; charging cmd 10: value ≠ 0. Wire facts
/// from Wireless Battery src/drivers/vaxee.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class VaxeeBattery
{
    public const byte ReportId = 0x0E, Battery = 0x0B, Charging = 0x10;

    public static byte[] Request(byte command) => new byte[] { 0xA5, command, 0x01, 0x01 };

    /// <summary>The value of a reply to <paramref name="command"/> (report id at [0]), or null when it isn't one.</summary>
    public static byte? Value(ReadOnlySpan<byte> r, byte command) =>
        r.Length >= 6 && r[0] == ReportId && r[1] == 0xA5 && r[2] == command && r[4] == 1 ? r[5] : null;

    /// <summary>Battery value 0–20 in 5 % steps; anything above is not a reading.</summary>
    public static int? Percent(byte value) => value <= 20 ? value * 5 : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        byte? Ask(byte command) => BatteryIo.Feature(t, ReportId, Request(command), 100) is { } r ? Value(r, command) : null;
        int? percent = null;
        for (var attempt = 0; attempt < 2 && percent is null; attempt++) // the source asks twice before giving up
            percent = Ask(Battery) is { } v ? Percent(v) : null;
        return percent is { } p ? new PeripheralBattery(p, Ask(Charging) is { } c ? c != 0 : null) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF05 && c.Usage == 0x0001 && c.FeatureLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3057, new ushort[] { 0x1002 }, "VAXEE wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x3057, new ushort[] { 0x2002 }, "VAXEE 8K Wireless", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x3057, new ushort[] { 0x1011 }, "ZYGEN NP-01S V2 Wireless", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
