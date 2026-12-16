using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Zebronics wireless mouse on its 3554:FC0A receiver: a get of feature report 06 on FF02:0002 (8 bytes, nothing is sent first). Reply
/// 06 00 02 00 counter percent 14 80: [4] counts up per read, [5] percent. No charging flag. Wire facts from Wireless Battery
/// src/drivers/zebronics.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class ZebronicsBattery
{
    public const byte ReportId = 0x06;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length >= 8 && r[0] == ReportId && r[1] == 0x00 && r[2] == 0x02 && r[5] <= 100 ? new PeripheralBattery(r[5], null) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.FeatureLength >= 8;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3554, new ushort[] { 0xFC0A }, "Zebronics wireless mouse", PeripheralKind.Mouse, Accept, t => Decode(t.GetFeature(ReportId)), Tested: true),
    };
}
