using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The Pulsar PRO Dongle and the wired ZYWOO The Chosen X: unnumbered 64-byte reports on the 0001:0000 collection. Request B4 (status),
/// reply B4 percent .. .. x 40 charging (KOS offsets: [1] B4, [2] percent, [6] 40, [7] 0/1). [5] varies and isn't checked. Wire facts from
/// Wireless Battery src/drivers/pulsar.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class PulsarB4Battery
{
    public static byte[] Request() => new byte[] { 0xB4 };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length >= 8 && r[1] == 0xB4 && r[2] <= 100 && r[6] == 0x40 && r[7] <= 1 ? new PeripheralBattery(r[2], r[7] == 1) : null;

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, 0, Request(), 1000, r => Decode(r) is not null) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0x0001 && c.Usage == 0x0000 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3710, new ushort[] { 0x5405 }, "Pulsar wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x3710, new ushort[] { 0x7401 }, "Pulsar ZYWOO The Chosen X", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
