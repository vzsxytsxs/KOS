using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Razer BlackShark V2 Pro (2020), Barracuda X (2021) and Nari receivers (Avnera): feature report FF on FF00:0001, 64 bytes. Status request
/// FF 0A 00 FD 04 12 F1 02 05; the reply is fresh when it starts FF 0F 05 FE 12 04 1F 08 05 ([11] power state: 09 charging, 06 charged;
/// [12..13] millivolts, big-endian, 0 = headset off; [14] percent, not trusted while charging). FF 01 00 FE 12 04 1F 08 05 is the stale
/// "offline" answer, taken only on the last of 5 reads. Wire facts from Wireless Battery src/drivers/razer_headset.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RazerAvneraBattery
{
    public const byte ReportId = 0xFF;
    static readonly byte[] Fresh = { 0xFF, 0x0F, 0x05, 0xFE, 0x12, 0x04, 0x1F, 0x08, 0x05 };
    static readonly byte[] Stale = { 0xFF, 0x01, 0x00, 0xFE, 0x12, 0x04, 0x1F, 0x08, 0x05 };

    public static byte[] Request() => new byte[] { 0x0A, 0x00, 0xFD, 0x04, 0x12, 0xF1, 0x02, 0x05 };

    public static bool IsFresh(ReadOnlySpan<byte> r) => r.Length == 64 && r[..9].SequenceEqual(Fresh);

    public static bool IsStale(ReadOnlySpan<byte> r) => r.Length == 64 && r[..9].SequenceEqual(Stale);

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        !IsFresh(r) ? null
        : (r[12] << 8 | r[13]) == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : r[11] == 0x09 ? new PeripheralBattery(null, true) // while charging the receiver's level is not trusted (it may read 80 % at once)
        : r[11] == 0x06 ? new PeripheralBattery(100, true)
        : r[14] <= 100 ? new PeripheralBattery(r[14], false)
        : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        t.SetFeature(ReportId, Request());
        for (var read = 0; read < 5; read++)
        {
            PeripheralDriver.Delay(100);
            var r = t.GetFeature(ReportId);
            if (IsFresh(r)) return Decode(r);
            if (read == 4 && IsStale(r)) return new PeripheralBattery(null, null, Asleep: true);
        }
        return null;
    }

    static Func<HidCollection, bool> On(int iface) => c => c.Interface == iface && c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.FeatureLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1532, new ushort[] { 0x0528 }, "Razer BlackShark V2 Pro (2020)", PeripheralKind.Headset, On(3), Read, Tested: true),
        new(0x1532, new ushort[] { 0x0536 }, "Razer Barracuda X (2021)", PeripheralKind.Headset, On(3), Read, Tested: true),
        new(0x1532, new ushort[] { 0x051C }, "Razer Nari", PeripheralKind.Headset, On(5), Read, Tested: true),
    };
}
