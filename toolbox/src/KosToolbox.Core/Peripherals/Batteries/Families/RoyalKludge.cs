using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Royal Kludge MG6 Pro (QiWang protocol): unnumbered 64-byte reports, FF00:0001 on the dongle, FFF2:0001 on the cable. Request 01 01 02 01
/// (forwarded to the mouse, system control, get battery, property = read). Reply (KOS offsets) [1] &amp; 1F = 01, [2] &amp; 0F = 01, [3] = 02;
/// [4] bit 4 = the mouse answered (0: the receiver answered for an asleep mouse); [7..8] percent little-endian; [11] ≠ 0 = USB plugged in.
/// Wire facts from Wireless Battery src/drivers/royal_kludge.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RoyalKludgeBattery
{
    public static byte[] Request() => new byte[] { 0x01, 0x01, 0x02, 0x01 };

    public static bool IsBattery(ReadOnlySpan<byte> r) => r.Length >= 12 && (r[1] & 0x1F) == 0x01 && (r[2] & 0x0F) == 0x01 && r[3] == 0x02;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool cable) =>
        !IsBattery(r) ? null
        : (r[4] & 0x10) == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : (r[7] | r[8] << 8) is var percent and <= 100 ? new PeripheralBattery(percent, r[11] != 0 || cable)
        : null;

    static PeripheralBattery? Read(IHidTransport t, bool cable)
    {
        PeripheralBattery? last = null;
        for (var attempt = 0; attempt < 2; attempt++) // the source's third attempt doesn't fit 1.5 s of silence
        {
            if (attempt > 0) PeripheralDriver.Delay(100);
            if (BatteryIo.Ask(t, 0, Request(), 600, r => IsBattery(r)) is not { } r) continue;
            last = Decode(r, cable) ?? last;
            if (last?.Percent is not null) return last;
        }
        return last;
    }

    static Func<HidCollection, bool> Page(ushort page) => c => c.UsagePage == page && c.Usage == 0x0001 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x2E3C, new ushort[] { 0x00A6, 0x00E6 }, "Royal Kludge MG6 Pro", PeripheralKind.Mouse, Page(0xFF00), t => Read(t, false), Tested: true),
        new(0x2E3C, new ushort[] { 0x00A5, 0x00E5 }, "Royal Kludge MG6 Pro", PeripheralKind.Mouse, Page(0xFFF2), t => Read(t, true), Tested: true),
    };
}
