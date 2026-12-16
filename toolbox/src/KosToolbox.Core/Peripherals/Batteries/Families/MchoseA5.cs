using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// First-generation MCHOSE A5 Pro / Pro Max on the DriverCore feature report 0 (FFFF, ≥ 65 bytes): KOS's <see cref="Feature64Codec"/>
/// battery request, 34 ms, then up to 8 gets 30 ms apart with the request sent again before the 4th. Reply [1] A1, [5] 00 (page), [6] 83,
/// [7] charging (≠ 0), [8] level (FF = none, above 100 counts as 100). Wire facts from Wireless Battery src/drivers/mchose_a5.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseA5Battery
{
    /// <summary>The battery in a reply (report id at [0]), or null when it isn't one.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        Feature64Codec.Status(r, Feature64Codec.Battery) == Feature64Codec.Ok && r[5] == 0 && r[8] != 0xFF
            ? new PeripheralBattery(Math.Min((int)r[8], 100), r[7] != 0)
            : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        var request = Feature64Codec.Request(Feature64Codec.Battery);
        t.SetFeature(0, request);
        PeripheralDriver.Delay(34);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (attempt == 3)
            {
                t.SetFeature(0, request);
                PeripheralDriver.Delay(34);
            }
            if (Decode(t.GetFeature(0)) is { } b) return b;
            PeripheralDriver.Delay(30);
        }
        return null;
    }

    // shortcut: the source prefers interface 2 when several FFFF collections qualify; KOS takes the first by interface. Upgrade if a
    // capture shows a second one.
    static bool Accept(HidCollection c) => c.UsagePage == 0xFFFF && c.FeatureLength >= Feature64Codec.PayloadLength + 1;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x2023, new ushort[] { 0xF013, 0xF015 }, "MCHOSE A5 Pro / Pro Max", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x2023, new ushort[] { 0xF017 }, "MCHOSE A5 Pro", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x2023, new ushort[] { 0xF018, 0xF019 }, "MCHOSE A5 Pro Max", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
