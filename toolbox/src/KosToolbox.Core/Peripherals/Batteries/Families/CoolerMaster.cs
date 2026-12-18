using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Cooler Master MM712 / MM731 and their shared dongle: interface 3, usage page FF0A, unnumbered reports (32 bytes via the dongle,
/// 64 via the cable). Request 46 81 00; status reply 47 81 [model: 50 MM712, 70 MM731] .. [10] level 1–100, [11] charging, [12] link
/// (0 cable). KOS's buffer puts the report id 0 in front, so every offset is one more. A mouse that sleeps doesn't answer. Wire facts
/// from Wireless Battery src/drivers/coolermaster.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class CoolerMasterBattery
{
    public static byte[] Request() => new byte[] { 0x46, 0x81, 0x00 };

    /// <summary>A status reply (report id 0 at [0]).</summary>
    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 14 && r[1] == 0x47 && r[2] == 0x81;

    public static PeripheralBattery Decode(ReadOnlySpan<byte> r) => new(r[11] is >= 1 and <= 100 ? r[11] : null, r[12] != 0);

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, 0, Request(), 500, r => IsStatus(r)) is { } reply ? Decode(reply) : null;

    static bool Accept(HidCollection c) => c.Interface == 3 && c.UsagePage == 0xFF0A && c.OutputLength >= 4 && c.InputLength >= 14;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x2516, new ushort[] { 0x0169 }, "Cooler Master MM712", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x2516, new ushort[] { 0x0167 }, "Cooler Master MM731", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x2516, new ushort[] { 0x01B7 }, "Cooler Master MM712 / MM731", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
