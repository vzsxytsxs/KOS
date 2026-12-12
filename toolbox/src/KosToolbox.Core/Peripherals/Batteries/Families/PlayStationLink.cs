using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// PULSE Explore earbuds on the PlayStation Link USB adapter: three feature reads on FF01:0020 (64-byte reports), nothing set. 82: [1] = 01
/// while a device is connected. A0: the device's name in ASCII from [1]; only "PULSE Explore" is read (the PULSE Elite's layout is unknown).
/// B0: [55] holds both earbud levels on 0–15, low nibble left, high nibble right; percent = (n × 100 + 7) / 15, the lower bud shown.
/// Wire facts from Wireless Battery src/drivers/playstation_link.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class PlayStationLinkBattery
{
    public const byte LinkReport = 0x82, NameReport = 0xA0, StatusReport = 0xB0;
    public const string Explore = "PULSE Explore";

    public static bool Connected(ReadOnlySpan<byte> link) => link.Length >= 2 && link[1] != 0;

    public static string Name(ReadOnlySpan<byte> r)
    {
        var n = 1;
        while (n < r.Length && r[n] is >= 0x20 and < 0x7F) n++;
        return n > 1 ? System.Text.Encoding.ASCII.GetString(r[1..n]) : "";
    }

    public static int NibblePercent(int n) => (n * 100 + 7) / 15;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> status) =>
        status.Length > 55 && status[0] == StatusReport
            ? new PeripheralBattery(Math.Min(NibblePercent(status[55] & 0x0F), NibblePercent(status[55] >> 4)), null)
            : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        Connected(t.GetFeature(LinkReport)) && Name(t.GetFeature(NameReport)) == Explore ? Decode(t.GetFeature(StatusReport)) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF01 && c.Usage == 0x0020 && c.FeatureLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x054C, new ushort[] { 0x0ECC }, "PlayStation PULSE Explore", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
