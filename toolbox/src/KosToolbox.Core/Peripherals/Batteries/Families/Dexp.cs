using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// DEXP GS Flare via its 2.4 GHz dongle 32C2:0027: numbered report 0E on FF0F:0001 (32-byte input, 16-byte output). Request 0E 20
/// (the status report, read-only); reply 0E 20 .. with [8] bit 7 = charging, bits 0–6 = level, and [9] bit 7 = the mouse is linked.
/// The receiver also pushes this report on link changes. Wire facts from Wireless Battery src/drivers/dexp.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class DexpBattery
{
    public const byte ReportId = 0x0E, Status = 0x20;

    public static byte[] Request() => new[] { Status };

    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 10 && r[0] == ReportId && r[1] == Status;

    /// <summary>The battery of a status report: asleep when the mouse isn't linked, null for a level above 100.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        (r[9] & 0x80) == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : (r[8] & 0x7F) <= 100 ? new PeripheralBattery(r[8] & 0x7F, (r[8] & 0x80) != 0)
        : null;

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, ReportId, Request(), 1000, r => IsStatus(r)) is { } reply ? Decode(reply) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF0F && c.Usage == 0x0001 && c.InputLength == 32 && c.OutputLength == 16;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x32C2, new ushort[] { 0x0027 }, "DEXP GS Flare", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
