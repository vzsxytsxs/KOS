using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// 8BitDo Retro 87 Mechanical Keyboard X on its USB cable (2DC8:2028): the status request 8BitDo's software sends, output report 81 on
/// FFA0:0001 (64 bytes): 81 04 0A; reply input report 02: 02 04 03 0A 06 .. [10] percent (0–100). 02 04 C0 means "not available";
/// the receiver also streams 02 04 03 09 .. on its own, which is skipped. 300 ms wait. On the cable the keyboard charges until 100 %.
/// The receiver (2DC8:202E) shares its id with the Ultimate 3-mode controller and is told apart only by the device's other collections,
/// so it isn't listed. Wire facts from Wireless Battery src/drivers/eightbitdo.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class EightBitDoBattery
{
    public const byte RequestId = 0x81, ReplyId = 0x02, Info = 0x0A;

    public static byte[] Request() => new byte[] { 0x04, Info };

    /// <summary>Whether an input report (id at [0]) is the info reply or the "not available" answer.</summary>
    public static bool IsAnswer(ReadOnlySpan<byte> r) =>
        r.Length >= 11 && r[0] == ReplyId && r[1] == 0x04 && (r[2] == 0xC0 || r[2] == 0x03 && r[3] == Info);

    /// <summary>The level of an info reply on the cable (charging below 100 %), or null for "not available" or a level out of range.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) => r[2] == 0x03 && r[10] <= 100 ? new PeripheralBattery(r[10], true) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFA0 && c.Usage == 0x0001 && c.InputLength >= 64 && c.OutputLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x2DC8, new ushort[] { 0x2028 }, "8BitDo Retro 87 Keyboard", PeripheralKind.Keyboard, Accept,
            t => BatteryIo.Ask(t, RequestId, Request(), 300, r => IsAnswer(r)) is { } r ? Decode(r) : null, Tested: true),
    };
}
