using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// HECATE G5 Max headset on its 2.4 GHz receiver (35BB:A00B) or USB cable (35BB:A211): FF02:0002, 64-byte reports. Request D0 35 BB 01
/// (receiver) or E0 35 BB 01 (cable); reply within 800 ms: same id, 35 BB, 0A (receiver) or 07 (cable), 00 01, [6] percent 1–100, [7]
/// charging. Wire facts from Wireless Battery src/drivers/hecate_mojhon.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class HecateBattery
{
    public const byte Receiver = 0xD0, Cable = 0xE0;
    public const int TimeoutMs = 800;

    public static readonly byte[] Request = { 0x35, 0xBB, 0x01 };

    /// <summary>The kind byte [3] of a reply to report <paramref name="reportId"/>.</summary>
    public static byte Kind(byte reportId) => reportId == Receiver ? (byte)0x0A : (byte)0x07;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, byte reportId) =>
        r.Length >= 8 && r[0] == reportId && r[1] == 0x35 && r[2] == 0xBB && r[3] == Kind(reportId) && r[4] == 0 && r[5] == 1 && r[6] is >= 1 and <= 100
            ? new PeripheralBattery(r[6], r[7] != 0)
            : null;

    static Func<IHidTransport, PeripheralBattery?> Reader(byte reportId) => t =>
        BatteryIo.Ask(t, reportId, Request, TimeoutMs, r => Decode(r, reportId) is not null) is { } r ? Decode(r, reportId) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InputLength == 64 && c.OutputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x35BB, new ushort[] { 0xA00B }, "HECATE G5 Max", PeripheralKind.Headset, Accept, Reader(Receiver), Tested: true),
        new(0x35BB, new ushort[] { 0xA211 }, "HECATE G5 Max", PeripheralKind.Headset, Accept, Reader(Cable), Tested: true),
    };
}
