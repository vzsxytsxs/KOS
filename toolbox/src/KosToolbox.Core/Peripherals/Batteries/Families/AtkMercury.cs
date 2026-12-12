using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ATK Mercury I / M1 headset receiver (bcdDevice 0005): requests and answers both go through feature report AA (64 bytes) on FF22:0001 (interface 0,
/// collection 2). Each request is set, then read back after 300 ms. AA 01 identifies the firmware (only the two known replies go on);
/// AA 03 00 01 04 [address, big-endian] reads four bytes of memory, reply AA 03 04 [value, little-endian]. The pointer at 0100FE94 must
/// hold 0100FE5C, then 0100FE78 holds the level 0–100. No charging flag. Wire facts from Wireless Battery src/drivers/atk_mercury.cpp
/// at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class AtkMercuryBattery
{
    public const byte ReportId = 0xAA;
    public const uint PointerAddress = 0x0100FE94, ExpectedPointer = 0x0100FE5C, LevelAddress = 0x0100FE78;

    public static byte[] Identify() => new byte[] { 0x01 };

    /// <summary>The memory read of <paramref name="address"/> past the report id.</summary>
    public static byte[] MemoryRead(uint address) =>
        new byte[] { 0x03, 0x00, 0x01, 0x04, (byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address };

    static readonly byte[] Joule = { 0xAA, 0x01, 0x00, 0x00, 0x00, 0x07 };
    static readonly byte[] MercuryM1 = { 0xAA, 0x01, 0x00, 0x00, 0x01, 0x03, 0xFF, 0x25, 0x05, 0x08, 0x11, 0x34 };

    /// <summary>One of the two firmware replies this read is known for.</summary>
    public static bool KnownFirmware(ReadOnlySpan<byte> r) => r.Length == 64 && (r.StartsWith(Joule) || r.StartsWith(MercuryM1));

    /// <summary>The value of a memory-read reply, or null.</summary>
    public static uint? MemoryValue(ReadOnlySpan<byte> r) =>
        r.Length == 64 && r[0] == ReportId && r[1] == 0x03 && r[2] == 0x04 ? (uint)(r[3] | r[4] << 8 | r[5] << 16 | r[6] << 24) : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        if (BatteryIo.Feature(t, ReportId, Identify(), 300) is not { } id || !KnownFirmware(id)) return null;
        if (BatteryIo.Feature(t, ReportId, MemoryRead(PointerAddress), 300) is not { } p || MemoryValue(p) != ExpectedPointer) return null;
        return BatteryIo.Feature(t, ReportId, MemoryRead(LevelAddress), 300) is { } l && MemoryValue(l) is { } level and <= 100
            ? new PeripheralBattery((int)level, null) : null;
    }

    static bool Accept(HidCollection c) =>
        c.Version == 0x0005 && c.UsagePage == 0xFF22 && c.Usage == 0x0001 && c.FeatureLength == 64 && c.Interface == 0 && c.Collection == 2;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x373B, new ushort[] { 0x107C }, "ATK Mercury I / M1", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
