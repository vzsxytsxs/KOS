using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// VGN Dragonfly Turbo mice via their 2.4 GHz dongle ("kc2"): numbered 64-byte reports on FFC1:0001. Request B3 06 (asks for the
/// device's info, changes nothing); answer B4 06 with [20] bits 0–6 = level, 0 = the mouse is asleep. No charging flag. Wire facts from Wireless Battery
/// src/drivers/ajazz_aula_receivers.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class VgnTurboBattery
{
    public const byte ReportId = 0xB3, ReplyId = 0xB4, Info = 0x06;

    public static byte[] Request() => new[] { Info };

    /// <summary>A device-info reply (report id at [0]) with a level 0–100.</summary>
    public static bool IsReply(ReadOnlySpan<byte> r) => r.Length >= 21 && r[0] == ReplyId && r[1] == Info && (r[20] & 0x7F) <= 100;

    public static PeripheralBattery Decode(ReadOnlySpan<byte> r) =>
        (r[20] & 0x7F) is var level and > 0 ? new PeripheralBattery(level, null) : new PeripheralBattery(null, null, Asleep: true);

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, ReportId, Request(), 600, r => IsReply(r)) is { } reply ? Decode(reply) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFC1 && c.Usage == 0x0001 && c.InputLength == 64 && c.OutputLength == 64;

    static VendorBatteryModel Mouse(ushort pid, string name) => new(0x391D, new[] { pid }, name, PeripheralKind.Mouse, Accept, Read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse(0x1A20, "VGN Dragonfly 3 Turbo"), Mouse(0x1A21, "VGN Dragonfly 3 Turbo+"),
        Mouse(0x1A22, "VGN Dragonfly F1 V5 Turbo"), Mouse(0x1A23, "VGN Dragonfly F1 V5 Turbo+"),
        Mouse(0x1A35, "VGN Dragonfly 3 MINI Turbo"), Mouse(0x1A36, "VGN Dragonfly 3 MINI Turbo+"),
        Mouse(0x1A3B, "VGN Dragonfly F1 V5 Air Turbo"), Mouse(0x1A3C, "VGN Dragonfly F1 V5 Air Turbo+"),
        Mouse(0x1A3E, "VGN Dragonfly 3 RT+"),
    };
}
