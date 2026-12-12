using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ZOWIE EC1/EC2/EC3-CW receiver and cable: unnumbered 64-byte output report on a vendor page (≥ FF00, or 00FF on the Enhanced
/// Receiver). Request 00 A5 03 (the only command sent: others reboot the receiver); reply 00 mV_lo mV_hi percent: millivolts 0 = mouse
/// not linked, 3000–4500 = a battery reply, [3] percent 1–100. When that byte is out of range the source turns the voltage into a percent
/// with a curve; that estimate is not used here. On the cable the mouse charges. Wire facts from Wireless Battery src/drivers/zowie.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class ZowieBattery
{
    public const ushort Cable = 0x8005;

    public static int Millivolts(ReadOnlySpan<byte> r) => r[1] | r[2] << 8;

    public static bool IsReply(ReadOnlySpan<byte> r) => r.Length >= 4 && Millivolts(r) is 0 or (>= 3000 and <= 4500);

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool cable) =>
        Millivolts(r) == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : r[3] is >= 1 and <= 100 ? new PeripheralBattery(r[3], cable) : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, 0, new byte[] { 0xA5, 0x03 }, 1000, r => IsReply(r)) is { } r ? Decode(r, t.Collection.ProductId == Cable) : null;

    static bool Accept(HidCollection c) => (c.UsagePage >= 0xFF00 || c.UsagePage == 0x00FF) && c.OutputLength == 65 && c.InputLength >= 4;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x04A5, new ushort[] { 0x8006, Cable }, "ZOWIE EC-CW", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
