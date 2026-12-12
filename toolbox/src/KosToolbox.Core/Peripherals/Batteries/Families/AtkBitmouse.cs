using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ATK BITMOUSE frames on FF05:0001 (numbered report 08, 64 bytes): 08 [checksum] 72 02 00 [target] [command] 01. Target 01 = a mouse
/// reached through a dongle (NearLink dongle, ATK Zero 8K receivers), 00 = the ATK Zero on its cable. Checksum: NearLink = bytes 2..63 added up,
/// mod 256; Zero = fixed 7D. Commands (all reads): 07 level, 0F NearLink charging (1), 08 Zero charging on the cable (02).
/// Reply 08 72 [status] .. 00 [command] 01 [value]; NearLink status FF = error, Zero status must be 00 and [6] 01. Wire facts from
/// Wireless Battery src/drivers/atk_bitmouse.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class AtkBitmouseBattery
{
    public const byte ReportId = 0x08, Level = 0x07, NearLinkCharging = 0x0F, ZeroCharging = 0x08;

    /// <summary>The request past the report id.</summary>
    public static byte[] Request(byte command, byte target, bool zero)
    {
        var p = new byte[] { 0, 0x72, 0x02, 0x00, target, command, 0x01 };
        p[0] = zero ? (byte)0x7D : BatteryIo.Sum(p.AsSpan(1));
        return p;
    }

    /// <summary>The value of a reply to <paramref name="command"/> (report id at [0]), or null.</summary>
    public static byte? Value(ReadOnlySpan<byte> r, byte command, bool zero) =>
        r.Length >= 8 && r[0] == ReportId && r[1] == 0x72 && r[5] == command && (zero ? r[6] == 0x01 && r[2] == 0x00 : r[2] != 0xFF) ? r[7] : null;

    static byte? Ask(IHidTransport t, byte command, byte target, bool zero)
    {
        // Replies to another command are skipped; an error status ends the wait.
        var reply = BatteryIo.Ask(t, ReportId, Request(command, target, zero), zero ? 500 : 700,
            r => r.Length >= 8 && r[0] == ReportId && r[1] == 0x72 && r[5] == command && (!zero || r[6] == 0x01));
        return reply is null ? null : Value(reply, command, zero);
    }

    static PeripheralBattery? NearLink(IHidTransport t, bool cable) =>
        Ask(t, Level, 0x01, false) is { } level and >= 1 and <= 100
            ? new PeripheralBattery(level, cable || Ask(t, NearLinkCharging, 0x01, false) == 1)
            : null;

    static PeripheralBattery? Zero(IHidTransport t, bool cable) =>
        Ask(t, Level, cable ? (byte)0x00 : (byte)0x01, true) is { } level and <= 100
            ? new PeripheralBattery(level, cable && Ask(t, ZeroCharging, 0x00, true) == 0x02)
            : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF05 && c.Usage == 0x0001 && c.OutputLength >= 64 && c.InputLength >= 8;
    static bool AcceptZero(HidCollection c) => c.UsagePage == 0xFF05 && c.Usage == 0x0001 && c.OutputLength == 64 && c.InputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x373B, new ushort[] { 0x1216 }, "ATK / VXE NK mouse", PeripheralKind.Mouse, Accept, t => NearLink(t, false), Tested: true),
        new(0x373B, new ushort[] { 0x124C }, "ATK / VXE NK mouse", PeripheralKind.Mouse, Accept, t => NearLink(t, true), Tested: true),
        new(0x373B, new ushort[] { 0x1154 }, "ATK Zero", PeripheralKind.Mouse, AcceptZero, t => Zero(t, true), Tested: true),
        new(0x373B, new ushort[] { 0x124F, 0x1155 }, "ATK Zero", PeripheralKind.Mouse, AcceptZero, t => Zero(t, false), Tested: true),
    };
}
