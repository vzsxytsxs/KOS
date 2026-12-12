using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MCHOSE keyboards on the GLW receiver (3837:3033) and the Mix 87-III: report 0 (65/65) on 0001:0000 or FF31:0074. Request: flag 55,
/// command 05 (func-config read), 00, checksum, size 38 (56), offset 00 00, 00; the checksum is the low byte of size + offset + payload
/// (a read has none) = 38. Reply (id 0 at [0]): [1] AA, [2] 05, [4] checksum, [5] size (≥ 33), [6..7] offset 0, payload from [9]; the
/// checksum covers [5..9+size). Payload byte 32 ([41]): level bits 0–6, charging bit 7. Two asks of 500 ms, 150 ms apart. Wire facts from
/// Wireless Battery src/drivers/mchose_keyboard.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseKeyboardBattery
{
    public static byte[] Request() => new byte[] { 0x55, 0x05, 0x00, 0x38, 0x38, 0x00, 0x00, 0x00 };

    /// <summary>The battery in a func-config reply (report id 0 at [0]), or null when it isn't a valid one.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        if (r.Length < 42 || r[1] != 0xAA || r[2] != 0x05 || r[6] != 0 || r[7] != 0) return null;
        int size = r[5];
        if (size < 33 || 9 + size > r.Length || BatteryIo.Sum(r.Slice(5, 4 + size)) != r[4]) return null;
        return (r[41] & 0x7F) <= 100 ? new PeripheralBattery(r[41] & 0x7F, (r[41] & 0x80) != 0) : null;
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0) PeripheralDriver.Delay(150);
            if (BatteryIo.Ask(t, 0, Request(), 500, r => Decode(r) is not null) is { } r) return Decode(r);
        }
        return null;
    }

    static bool Accept(HidCollection c) =>
        c.InputLength == 65 && c.OutputLength == 65 && (c.UsagePage == 0x0001 && c.Usage == 0x0000 || c.UsagePage == 0xFF31 && c.Usage == 0x0074);

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3837, new ushort[] { 0x3033 }, "MCHOSE wireless keyboard", PeripheralKind.Keyboard, Accept, Read, Tested: true),
        new(0x3837, new ushort[] { 0x300D }, "MCHOSE Mix 87-III", PeripheralKind.Keyboard, Accept, Read, Tested: true),
    };
}
