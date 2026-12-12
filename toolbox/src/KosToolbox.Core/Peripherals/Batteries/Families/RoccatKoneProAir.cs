using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ROCCAT Kone Pro Air on its 2.4 GHz dongle (FF00) and on its cable (FF13, interface 1): unnumbered 64-byte reports. Request 90 0A, reply
/// 90 0A 04 00 00 level (KOS offsets: [1..3], level [6], 1–100); 90 0A 03 = the mouse is asleep. On the cable it is charging. Wire facts
/// from Wireless Battery src/drivers/roccat.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RoccatKoneProAirBattery
{
    public static byte[] Request() => new byte[] { 0x90, 0x0A };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool cable) =>
        r.Length < 7 || r[1] != 0x90 || r[2] != 0x0A ? null
        : r[3] == 0x04 && r[6] is >= 1 and <= 100 ? new PeripheralBattery(r[6], cable ? true : null)
        : r[3] == 0x03 && !cable ? new PeripheralBattery(null, null, Asleep: true)
        : null;

    static PeripheralBattery? Read(IHidTransport t, bool cable) =>
        BatteryIo.Ask(t, 0, Request(), 600, r => Decode(r, cable) is not null) is { } r ? Decode(r, cable) : null;

    static bool Frames(HidCollection c) => c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1E7D, new ushort[] { 0x2C8E }, "ROCCAT Kone Pro Air", PeripheralKind.Mouse, c => c.UsagePage == 0xFF00 && Frames(c), t => Read(t, false), Tested: true),
        new(0x1E7D, new ushort[] { 0x2C92 }, "ROCCAT Kone Pro Air", PeripheralKind.Mouse, c => c.Interface == 1 && c.UsagePage == 0xFF13 && Frames(c),
            t => Read(t, true), Tested: true),
    };
}
