using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Arbiter Studio Akitsu mice (cables and 8K receivers on VID 373E) over the DriverCore feature-report-0 query, which is KOS's
/// <see cref="Feature64Codec"/>: feature 0 is set to 00 00 00 02 02 00 83 and read back 100 ms later (then twice more 60 ms apart; the whole
/// query twice). Reply [1] status A1 / A2 = a reading, A0 = mouse asleep; [7] 1 = charging; [8] level; a receiver giving 0 has no
/// linked, powered mouse. Wire facts from Wireless Battery src/drivers/arbiter.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class ArbiterBattery
{
    /// <summary>The battery of a reply (report id at [0]); null when it isn't an answer.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool receiver) => Feature64Codec.Status(r, Feature64Codec.Battery) switch
    {
        Feature64Codec.Waking => new PeripheralBattery(null, null, Asleep: true), // A0: the mouse sleeps
        Feature64Codec.Ok or 0xA2 when r[8] <= 100 => receiver && r[8] == 0
            ? new PeripheralBattery(null, null, Asleep: true)
            : new PeripheralBattery(r[8], r[7] == 1),
        _ => null,
    };

    static PeripheralBattery? Read(IHidTransport t, bool receiver)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            t.SetFeature(0, Feature64Codec.Request(Feature64Codec.Battery));
            for (var read = 0; read < 3; read++)
            {
                PeripheralDriver.Delay(read == 0 ? 100 : 60);
                if (Decode(t.GetFeature(0), receiver) is { } battery) return battery;
            }
        }
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFFF && c.FeatureLength == Feature64Codec.PayloadLength + 1;

    static VendorBatteryModel Mouse(ushort pid, string name, bool receiver) =>
        new(0x373E, new[] { pid }, name, PeripheralKind.Mouse, Accept, t => Read(t, receiver), Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse(0x0009, "Arbiter Studio Akitsu", false), Mouse(0x000A, "Arbiter Studio Akitsu", true),
        Mouse(0x0038, "Arbiter Studio Akitsu 3950", false), Mouse(0x0039, "Arbiter Studio Akitsu 3950", true),
        Mouse(0x0066, "Arbiter Studio Akitsu Medium", false), Mouse(0x0067, "Arbiter Studio Akitsu Medium", true),
    };
}
