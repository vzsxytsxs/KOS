using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// LAMZU mice on the DriverCore ("XVI") feature report 0 (65 bytes): KOS's <see cref="Feature64Codec"/> battery request (command 83),
/// one get 100 ms later. Reply [1] A1, [4] 02, [6] 83, [7] charging (1), [8] percent. 0 % from a receiver means its mouse isn't linked;
/// a cable at 0 % gives no level. Wire facts from Wireless Battery src/drivers/lamzu.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class LamzuBattery
{
    static readonly ushort[] Cable37B0 =
    {
        0x0005, 0x0007, 0x0009, 0x0011, 0x0017, 0x001C, 0x001F, 0x0021, 0x0025, 0x0028, 0x002C, 0x0030,
        0x003A, 0x003C, 0x003E, 0x0040, 0x0042, 0x0044, 0x0046, 0x0050, 0x0052, 0x0056,
    };

    /// <summary>The mouse itself on its USB cable (every other id is a 2.4 GHz receiver).</summary>
    public static bool IsCable(ushort vid, ushort pid) => vid == 0x373E ? pid == 0x001C : Cable37B0.Contains(pid);

    /// <summary>The battery in a reply (report id at [0]), or null when it isn't a battery reply or has no level.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, bool cable)
    {
        if (Feature64Codec.Status(r, Feature64Codec.Battery) != Feature64Codec.Ok || r[4] != 2 || r[8] > 100) return null;
        if (r[8] == 0) return cable ? null : new PeripheralBattery(null, null, Asleep: true);
        return new PeripheralBattery(r[8], r[7] == 1);
    }

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Feature(t, 0, Feature64Codec.Request(Feature64Codec.Battery), 100) is { } r
            ? Decode(r, IsCable(t.Collection.VendorId, t.Collection.ProductId))
            : null;

    static bool Accept(HidCollection c) => c.FeatureLength == Feature64Codec.PayloadLength + 1;

    static VendorBatteryModel Model(ushort vid, string name, params ushort[] pids) => new(vid, pids, name, PeripheralKind.Mouse, Accept, Read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Model(0x373E, "LAMZU Maya X", 0x001C, 0x001D, 0x001E),
        Model(0x373E, "LAMZU Maya X V2", 0x0016),
        Model(0x37B0, "LAMZU Maya X V2", 0x001F),
        Model(0x37B0, "LAMZU Tachi", 0x0005, 0x000B, 0x000C),
        Model(0x37B0, "LAMZU Tachi Lite", 0x001C, 0x001E),
        Model(0x37B0, "LAMZU Inca", 0x0009, 0x000F, 0x0010),
        Model(0x37B0, "LAMZU Maya", 0x0011, 0x0013, 0x0015, 0x003C, 0x0050),
        Model(0x37B0, "LAMZU Paro", 0x0007, 0x000D, 0x000E),
        Model(0x37B0, "LAMZU Thorn", 0x0017, 0x0019, 0x001B),
        Model(0x37B0, "LAMZU Thorn V2", 0x0021, 0x0003, 0x0023, 0x0030, 0x0032, 0x0040),
        Model(0x37B0, "LAMZU Atlantis OG Champion", 0x0025, 0x0027),
        Model(0x37B0, "LAMZU Atlantis Mini", 0x0028, 0x002B, 0x002A, 0x003E, 0x003F),
        Model(0x37B0, "LAMZU Maya M", 0x002C, 0x0052),
        Model(0x37B0, "LAMZU Maya X", 0x003A, 0x003B, 0x0044),
        Model(0x37B0, "LAMZU Orcus", 0x0042, 0x0056),
        Model(0x37B0, "LAMZU Mini", 0x0046, 0x0054),
    };
}
