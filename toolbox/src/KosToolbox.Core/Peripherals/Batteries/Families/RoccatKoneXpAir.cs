using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ROCCAT Kone XP Air on its cable: feature report 06 on FF03:FF00 of interface 2, 30 bytes. Request 06 target command op length = 06 00 44
/// 07 00 (battery read, target 0 = the mouse on its cable), get feature 06 after 90 ms. Reply 06 target 44 status: status 08 = OK, [6] = 0 on
/// the cable or charging, 1 over 2.4 GHz, [7] = percent (rounded to 10 by the firmware). Wire facts from Wireless Battery src/drivers/roccat.cpp
/// and roccat_xp_air_protocol.h at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RoccatKoneXpAirBattery
{
    public const byte ReportId = 0x06, Battery = 0x44, ReadOp = 0x07, Ok = 0x08;

    public static byte[] Request(byte target) => new byte[] { target, Battery, ReadOp, 0x00 };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length >= 8 && r[0] == ReportId && r[2] == Battery && r[3] == Ok && r[6] <= 1 && r[7] <= 100 ? new PeripheralBattery(r[7], r[6] == 0) : null;

    // The cable powers the mouse, so it is charging whatever [6] says.
    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Feature(t, ReportId, Request(0), 90) is { } r && Decode(r) is { } b ? b with { Charging = true } : null;

    static bool Accept(HidCollection c) => c.Interface == 2 && c.UsagePage == 0xFF03 && c.Usage == 0xFF00 && c.FeatureLength == 30;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1E7D, new ushort[] { 0x2CB2 }, "ROCCAT Kone XP Air", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
