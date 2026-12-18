using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Scyrox V12M on its receiver: report 08 on FF00:0002, 64 bytes each way. Request 08 01 00 .. 09 (read profiles; [63] = low byte of 08 + 01).
/// The receiver streams 08 01 frames, one per profile, ended by one with [3] = 0. The active profile's frame has [62] ≠ 1, [4] ≤ 3,
/// [4] = [5] and a DPI stage count [7] of 1–5; its battery percent is at [20]. No charging field. Wire facts from Wireless Battery
/// src/drivers/scyrox.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class ScyroxBattery
{
    public const byte ReportId = 0x08;

    public static byte[] Request()
    {
        var p = new byte[63];
        p[0] = 0x01;
        p[62] = 0x09;
        return p;
    }

    static bool Profile(ReadOnlySpan<byte> r) => r.Length == 64 && r[0] == ReportId && r[1] == 0x01;

    public static bool Ends(ReadOnlySpan<byte> r) => Profile(r) && r[3] == 0;

    public static bool IsActive(ReadOnlySpan<byte> r) => Profile(r) && r[3] != 0 && r[62] != 1 && r[4] <= 3 && r[4] == r[5] && r[7] is >= 1 and <= 5;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) => IsActive(r) && r[20] <= 100 ? new PeripheralBattery(r[20], null) : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        var r = BatteryIo.Ask(t, ReportId, Request(), 1500, x => Ends(x) || IsActive(x));
        t.FlushQueue(); // drop the remaining profile reports
        return r is null ? null : Decode(r);
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0002 && c.InputLength == 64 && c.OutputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x395A, new ushort[] { 0x0006 }, "Scyrox V12M", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
