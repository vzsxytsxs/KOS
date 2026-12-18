using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// NuPhy keyboards speaking NuPhyIO: unnumbered 64-byte reports on 0001:0000. Request 55 05 00 21 01 20 00 00 (GET, function 05, offset
/// 0020, one byte), reply AA 05 00 sum 01 20 00 00 value, exactly 64 bytes, sum = low byte of payload bytes 4..63. Value bit 7 = charging,
/// bits 0–6 = percent. KOS offsets are one higher (the id 0 at [0]). Wire facts from Wireless Battery src/drivers/nuphy.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class NuPhyBattery
{
    public static byte[] Request() => new byte[] { 0x55, 0x05, 0x00, 0x21, 0x01, 0x20, 0x00, 0x00 };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        if (r.Length != 65 || r[1] != 0xAA || r[2] != 0x05 || r[3] != 0 || r[5] != 1 || r[6] != 0x20 || r[7] != 0 || r[8] != 0) return null;
        if (BatteryIo.Sum(r[5..]) != r[4] || (r[9] & 0x7F) > 100) return null;
        return new PeripheralBattery(r[9] & 0x7F, (r[9] & 0x80) != 0);
    }

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, 0, Request(), 400, r => Decode(r) is not null) is { } r ? Decode(r) : null;

    static bool Layout(HidCollection c) => c.UsagePage == 0x0001 && c.Usage == 0x0000 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x19F5, new ushort[] { 0xA011 }, "NuPhy WH80", PeripheralKind.Keyboard, c => c.Interface == 1 && Layout(c), Read, Tested: true),
        // Named with interface 3 in nuphy.cpp; the source reaches it with its NuPhy autodetect layout (no feature report).
        new(0x19F5, new ushort[] { 0x2620 }, "NuPhy Kick75", PeripheralKind.Keyboard, c => c.Interface == 3 && Layout(c) && c.FeatureLength == 0, Read,
            Tested: true),
    };
}
