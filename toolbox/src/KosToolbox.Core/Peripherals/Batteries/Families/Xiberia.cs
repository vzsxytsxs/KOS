using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// XIBERIA T7, K06S, K03S and T10 headset receivers (VID 36F9): report 55 on FF90:0001, 64-byte input and output reports (the source also
/// tries FF82, where a K06S refused the write). Battery query 55 65 00 00: reply 55 65 00 [3] percent 1–100 (0 is the request read back).
/// If that gives nothing, status read 55 10 01: reply 55 10 01 .. [4] link (1 = on 2.4 GHz; 0 offline, 2 wired) .. [7] percent in bits
/// 0–6. 500 ms each; replies are exactly 64 bytes. No charging flag. Wire facts from Wireless Battery src/drivers/headset_chips.cpp and
/// autodetect.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class XiberiaBattery
{
    public const byte ReportId = 0x55;
    public const int TimeoutMs = 500;

    public static readonly byte[] BatteryQuery = { 0x65, 0x00, 0x00 }, StatusQuery = { 0x10, 0x01 };

    public static PeripheralBattery? DecodeBattery(ReadOnlySpan<byte> r) =>
        r.Length == 64 && r[0] == ReportId && r[1] == 0x65 && r[2] == 0 && r[3] is >= 1 and <= 100 ? new PeripheralBattery(r[3], null) : null;

    public static PeripheralBattery? DecodeStatus(ReadOnlySpan<byte> r) =>
        r.Length == 64 && r[0] == ReportId && r[1] == 0x10 && r[2] == 0x01 && r[4] == 1 && (r[7] & 0x7F) <= 100
            ? new PeripheralBattery(r[7] & 0x7F, null)
            : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        (BatteryIo.Ask(t, ReportId, BatteryQuery, TimeoutMs, r => DecodeBattery(r) is not null) is { } a ? DecodeBattery(a) : null)
        ?? (BatteryIo.Ask(t, ReportId, StatusQuery, TimeoutMs, r => DecodeStatus(r) is not null) is { } b ? DecodeStatus(b) : null);

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF90 && c.Usage == 0x0001 && c.InputLength == 64 && c.OutputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x36F9, new ushort[] { 0xF008 }, "XIBERIA T7", PeripheralKind.Headset, Accept, Read, Tested: true),
        new(0x36F9, new ushort[] { 0xF002 }, "XIBERIA K06S", PeripheralKind.Headset, Accept, Read, Tested: true),
        new(0x36F9, new ushort[] { 0xF016 }, "XIBERIA K03S", PeripheralKind.Headset, Accept, Read, Tested: true),
        new(0x36F9, new ushort[] { 0xF001 }, "XIBERIA T10", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
