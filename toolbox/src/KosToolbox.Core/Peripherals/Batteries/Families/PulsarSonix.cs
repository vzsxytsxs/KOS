using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Sonix-based Pulsar mice (X2 V3 and X2 V3 eS on their cables, the Feinmann FO1 8K dongle): feature report 0 on FFFF:0001 of interface 3,
/// a 64-byte packet 00 category register sub .. sum lo, sum hi (16-bit sum of packet bytes 0..61). Battery read = 08 81 01; set it, then get
/// feature 0 until the reply echoes it at [2..4] with status [1] = 01 (02 = pending). Level at [7] (FF = none); 0 from a dongle = mouse off or
/// out of range. The cables are on power. Wire facts from Wireless Battery src/drivers/pulsar.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class PulsarSonixBattery
{
    public const byte Answered = 0x01;

    public static byte[] Request(byte category, byte register, byte sub)
    {
        var p = new byte[64];
        p[1] = category;
        p[2] = register;
        p[3] = sub;
        var sum = 0;
        for (var i = 0; i < 62; i++) sum += p[i];
        p[62] = (byte)sum;
        p[63] = (byte)(sum >> 8);
        return p;
    }

    public static byte[] BatteryRequest() => Request(0x08, 0x81, 0x01);

    /// <summary>The status byte of a reply (report id at [0]) that echoes the battery read, or null.</summary>
    public static byte? Status(ReadOnlySpan<byte> r) => r.Length >= 65 && r[2] == 0x08 && r[3] == 0x81 && r[4] == 0x01 ? r[1] : null;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool cable) =>
        Status(r) != Answered || r[7] > 100 ? null
        : cable ? new PeripheralBattery(r[7], true)
        : r[7] == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : new PeripheralBattery(r[7], null);

    static PeripheralBattery? Read(IHidTransport t, bool cable)
    {
        for (var attempt = 0; attempt < 3; attempt++) // 3 x 6 polls x 50 ms, as the source
        {
            t.SetFeature(0, BatteryRequest());
            for (var poll = 0; poll < 6; poll++)
            {
                PeripheralDriver.Delay(50);
                var r = t.GetFeature(0);
                if (Status(r) == Answered) return Decode(r, cable);
            }
        }
        return null;
    }

    // The source tries the vendor collection highest interface first (interface 2 refuses SET_FEATURE); interface 3 is the one that answers.
    static bool Cable(HidCollection c) => c.Interface == 3 && c.UsagePage == 0xFFFF && c.Usage == 0x0001 && c.FeatureLength >= 65;

    static bool Feinmann(HidCollection c) => Cable(c) && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3710, new ushort[] { 0x3402 }, "Pulsar X2 V3", PeripheralKind.Mouse, Cable, t => Read(t, true), Tested: true),
        new(0x3710, new ushort[] { 0x3406 }, "Pulsar X2 V3 eS", PeripheralKind.Mouse, Cable, t => Read(t, true), Tested: true),
        new(0x3710, new ushort[] { 0x5404 }, "Pulsar Feinmann FO1", PeripheralKind.Mouse, Feinmann, t => Read(t, false), Tested: true),
    };
}
