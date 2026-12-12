using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Fantech Raigor, and other mice that reuse these dongle ids: report B5 on FFB5:0001, 8 bytes each way. Request B5 05 00 00 00 00
/// 00 00; the dongle then streams its status page as B5 05 addr 04 d0 d1 d2 d3, the chunk at addr 94 holding the level at [6]. It also
/// sends B5 67 id[4] state level unasked when it wakes and as a heartbeat (level at [7]). No charging bit. Only frames of exactly this shape count, since the
/// ids are shared. Wire facts from Wireless Battery src/drivers/raigor.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RaigorBattery
{
    public const byte ReportId = 0xB5;

    public static byte[] Request() => new byte[] { 0x05, 0, 0, 0, 0, 0, 0 };

    public static int? Percent(ReadOnlySpan<byte> r) =>
        r.Length != 8 || r[0] != ReportId ? null
        : r[1] == 0x05 && r[2] == 0x94 && r[3] == 0x04 && r[6] <= 100 ? r[6]
        : r[1] == 0x67 && r[7] <= 100 ? r[7]
        : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, ReportId, Request(), 1200, r => Percent(r) is not null) is { } r ? new PeripheralBattery(Percent(r), null) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFB5 && c.Usage == 0x0001 && c.InputLength == 8 && c.OutputLength == 8;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1EA7, new ushort[] { 0x0066, 0x0064 }, "Fantech Raigor wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
        new(0x32C2, new ushort[] { 0x0064 }, "2.4G wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
