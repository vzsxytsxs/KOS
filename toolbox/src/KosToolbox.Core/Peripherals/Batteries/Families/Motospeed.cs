using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Motospeed X6 receivers (Realtek's vendor id, so exact PIDs and interface 4, output ≥ 21 bytes): output report B5, payload 06; reply
/// input report B4 (≥ 21 bytes) within 1500 ms, [20] = level, plus 128 while charging (level above 100 counts as 100). Wire facts from
/// Wireless Battery src/drivers/misc_mice.cpp (PollMotospeed) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MotospeedBattery
{
    public const byte RequestId = 0xB5, ReplyId = 0xB4;

    public static bool Answers(ReadOnlySpan<byte> r) => r.Length > 20 && r[0] == ReplyId;

    public static PeripheralBattery Decode(ReadOnlySpan<byte> r)
    {
        var charging = r[20] >= 128;
        return new PeripheralBattery(Math.Min(charging ? r[20] - 128 : r[20], 100), charging);
    }

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, RequestId, new byte[] { 0x06 }, 1500, r => Answers(r)) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) => c.Interface == 4 && c.OutputLength >= 21;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x0BDA, new ushort[] { 0xFFE0, 0xFFF2 }, "Motospeed X6", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
