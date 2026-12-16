using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// More mice on the DriverCore ("XVI") feature report KOS already reads (<see cref="Feature64Codec"/>): feature report 0, 65 bytes,
/// request 00 00 00 02 02 00 83, then after the vendor's delay (Glorious 50 ms, G-Wolves and WLMouse 100 ms, Hitscan 200 ms) get
/// feature 0: [1] status (A1 awake, A4 asleep, A0 waking: wait 400 ms and ask once more), [6] 83, [7] charging, [8] percent. A mouse on
/// its cable is charging whatever [7] says. Wire facts from Wireless Battery src/drivers/glorious.cpp (and its DriverCore list in
/// kysona_not_compx.h) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class GloriousBattery
{
    public const int WakeRetryMs = 400;

    /// <summary>The battery read of one vendor: <paramref name="delayMs"/> before each get; <paramref name="cable"/> = the mouse on its cable.</summary>
    public static Func<IHidTransport, PeripheralBattery?> Reader(int delayMs, bool cable) => t =>
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var reply = BatteryIo.Feature(t, 0, Feature64Codec.Request(Feature64Codec.Battery), delayMs);
            if (reply is null || Feature64Codec.Status(reply, Feature64Codec.Battery) is not { } status) return null;
            if (status == Feature64Codec.Waking && attempt == 0) { PeripheralDriver.Delay(WakeRetryMs); continue; }
            var b = Feature64Codec.DecodeBattery(reply);
            return cable && !b.Asleep ? b with { Charging = true } : b;
        }
        return null;
    };

    static bool Feature65(HidCollection c) => c.FeatureLength == Feature64Codec.PayloadLength + 1;

    static VendorBatteryModel Mouse(ushort vid, int delayMs, string name, ushort[] receivers, params ushort[] cables) => new(vid,
        receivers.Concat(cables).ToArray(), name, PeripheralKind.Mouse, Feature65, t => Reader(delayMs, cables.Contains(t.Collection.ProductId))(t), Tested: true);

    static VendorBatteryModel GWolves(string name, ushort receiver, ushort cable) => Mouse(0x33E4, 100, name, new[] { receiver }, cable);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse(0x258A, 50, "Glorious Model O 2 Wireless", new ushort[] { 0x2033 }),
        Mouse(0x258A, 50, "Glorious Model D 2 PRO", new ushort[] { 0x2034, 0x2036 }, 0x201A),
        Mouse(0x3770, 200, "Hitscan Hyperlight", new ushort[] { 0x0300, 0xF101, 0xF301 }),
        new(0x36A7, new ushort[] { 0xA874 }, "WLMouse YING", PeripheralKind.Mouse,
            c => c.UsagePage == 0xFFFF && c.Usage == 0 && Feature65(c), Reader(100, false), Tested: true),
        GWolves("G-Wolves HTM Plus", 0x3817, 0x3808),
        GWolves("G-Wolves HSK Pro 2.0", 0x6817, 0x6808),
        GWolves("G-Wolves HTXU", 0x5617, 0x5608),
        GWolves("G-Wolves Fenrir Pro", 0x3617, 0x3608),
        GWolves("G-Wolves VUK", 0x3917, 0x3908),
        GWolves("G-Wolves HT-S2", 0x7913, 0x7904),
        GWolves("G-Wolves Fenrir Max", 0x3717, 0x3708),
        GWolves("G-Wolves HTS Ultra", 0x5317, 0x5308),
        GWolves("G-Wolves HTR", 0x7713, 0x7704),
        GWolves("G-Wolves Fenrir", 0x3517, 0x3508),
        GWolves("G-Wolves HT-S2 Pro", 0x7917, 0x7908),
        GWolves("G-Wolves HSK Pro", 0x5817, 0x5808),
        GWolves("G-Wolves HTX Mini", 0x2717, 0x2708),
        GWolves("G-Wolves HTS Plus", 0x5417, 0x5408),
        GWolves("G-Wolves HTX", 0x5717, 0x5708),
        GWolves("G-Wolves HSK Plus", 0x5917, 0x5908),
        GWolves("G-Wolves HSK Lite", 0x7203, 0x7204),
        GWolves("G-Wolves HTR Pro", 0x7717, 0x7708),
        GWolves("G-Wolves HSK Pro ACE", 0x5803, 0x5804),
        GWolves("G-Wolves HTS Plus ACE", 0x5403, 0x5404),
        GWolves("G-Wolves HTX ACE", 0x5703, 0x5704),
        GWolves("G-Wolves HSK Plus ACE", 0x5903, 0x5904),
        // The DriverCore list's other ids: the shared dongle 0017, the …07 receivers and FFFF (HSK Lite).
        Mouse(0x33E4, 100, "G-Wolves wireless mouse", new ushort[] { 0x0017, 0x5407, 0x5707, 0x5807, 0x5907 }),
        Mouse(0x33E4, 100, "G-Wolves HSK Lite", new ushort[] { 0xFFFF }),
    };
}
