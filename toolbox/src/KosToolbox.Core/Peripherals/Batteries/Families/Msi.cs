using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MSI mice with the "0F 20" query on interface 1 (65/65; VERSA 300 ELITE on FF0D:00B0, Clutch GM31 on FF00:0001): report 0, payload 0F 20
/// (the 41 80 frame MSI Center sends switches the mouse to software control and is never sent). Reply (id 0 at [0]) [1] 0F, [2] 20,
/// [15] level bits 0–6, charging bit 7; 0 % not charging is the mouse off. 1000 ms. Wire facts from Wireless Battery src/drivers/msi.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MsiBattery
{
    public static byte[] Request() => new byte[] { 0x0F, 0x20 };

    public static bool Answers(ReadOnlySpan<byte> r) => r.Length >= 16 && r[1] == 0x0F && r[2] == 0x20;

    /// <summary>The battery in an accepted reply, or null when the level is above 100.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        int level = r[15] & 0x7F;
        var charging = (r[15] & 0x80) != 0;
        if (level > 100) return null;
        return level == 0 && !charging ? new PeripheralBattery(null, null, Asleep: true) : new PeripheralBattery(level, charging);
    }

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, 0, Request(), 1000, r => Answers(r)) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c, ushort page, ushort usage) =>
        c.Interface == 1 && c.UsagePage == page && c.Usage == usage && c.OutputLength >= 65 && c.InputLength >= 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x0DB0, new ushort[] { 0x9E22 }, "MSI VERSA 300 ELITE WIRELESS", PeripheralKind.Mouse, c => Accept(c, 0xFF0D, 0x00B0), Read, Tested: true),
        new(0x0DB0, new ushort[] { 0x0D3C, 0x0D3B }, "MSI Clutch GM31 Lightweight Wireless", PeripheralKind.Mouse, c => Accept(c, 0xFF00, 0x0001), Read, Tested: true),
    };
}
