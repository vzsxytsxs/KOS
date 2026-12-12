using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The ATK Holtek 8K receiver's GetConfigData on FF10:0001 (65-byte input, 9-byte feature, no report ids): set feature 0 with 82, and the
/// answer arrives as input report 82 holding the receiver's settings, battery and link among them (KOS's buffer
/// puts the report id 0 in front, so 82 is at [1], battery at [9], link at [10]). Battery bits 0–6 = level 1–100, bit 7 = charging;
/// link 0 = no mouse linked or awake. Other input reports (12 = DPI / rate) are skipped. Wire facts from Wireless Battery
/// src/drivers/atk_bitmouse.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class HoltekBattery
{
    public const byte GetConfigData = 0x82;

    public static byte[] Request() => new[] { GetConfigData };

    /// <summary>A GetConfigData reply (report id 0 at [0]).</summary>
    public static bool IsReply(ReadOnlySpan<byte> r) => r.Length >= 11 && r[1] == GetConfigData;

    /// <summary>The battery of a reply; null when the level is out of range.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r[10] == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : (r[9] & 0x7F) is var level and >= 1 and <= 100 ? new PeripheralBattery(level, (r[9] & 0x80) != 0)
        : null;

    /// <summary>Sets the GetConfigData feature and listens 700 ms for its reply.</summary>
    public static PeripheralBattery? Read(IHidTransport t)
    {
        t.FlushQueue();
        t.SetFeature(0, Request());
        return BatteryIo.Listen(t, 700, r => IsReply(r)) is { } reply ? Decode(reply) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF10 && c.Usage == 0x0001 && c.FeatureLength >= 9 && c.InputLength >= 11;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x373B, new ushort[] { 0x1178 }, "ATK 8K Nano mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
