using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Logitech G321 LIGHTSPEED headset over its receiver: feature report 24 "2B 00" (a read the receiver relays to the headset) on interface
/// 3, FF00:0212; the headset answers with input report 27 2B 00 0B, six address bytes, four version bytes, then the percent at [14].
/// No charging flag; no answer within 800 ms means the headset is off or out of range. Wire facts from Wireless Battery
/// src/drivers/logitech_centurion.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class LogitechG321Battery
{
    public const byte RequestId = 0x24, ReplyId = 0x27;

    public static byte[] Request() => new byte[] { 0x2B, 0x00 };

    /// <summary>The percent in a reply (report id at [0]), or null when it isn't one.</summary>
    public static int? Percent(ReadOnlySpan<byte> r) =>
        r.Length > 14 && r[0] == ReplyId && r[1] == 0x2B && r[2] == 0 && r[3] == 0x0B && r[14] <= 100 ? r[14] : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        // No flush: the handle is opened for this read, so nothing older is queued.
        t.SetFeature(RequestId, Request());
        return BatteryIo.Listen(t, 800, r => Percent(r) is not null) is { } r ? new PeripheralBattery(Percent(r), null) : null;
    }

    static bool Accept(HidCollection c) =>
        c.Interface == 3 && c.UsagePage == 0xFF00 && c.Usage == 0x0212 && c.FeatureLength >= 3 && c.InputLength > 14;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x046D, new ushort[] { 0x0B39 }, "Logitech G321 LIGHTSPEED", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
