using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Zenith Pro receiver and cable: KOS's report-8 query (<see cref="Report8Codec"/>) on interface 1, FF02:0002, 17-byte input and output
/// reports. Request 08 04 00.. 49 (the whole report sums to 0x55); reply 08 04 .. [6] percent, [7] charging, [8..9] millivolts big-endian,
/// [16] checksum. 1 s wait. Wire facts from Wireless Battery src/drivers/zenith.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class ZenithBattery
{
    public static bool IsReply(ReadOnlySpan<byte> r) =>
        r.Length == 17 && r[0] == Report8Codec.ReportId && Report8Codec.Answers(r, Report8Codec.Battery) && r[6] <= 100;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, Report8Codec.ReportId, Report8Codec.Request(Report8Codec.Battery), 1000, r => IsReply(r)) is { } r ? Report8Codec.DecodeBattery(r) : null;

    static bool Accept(HidCollection c) => c.Interface == 1 && c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InputLength == 17 && c.OutputLength == 17;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x260D, new ushort[] { 0x1114, 0x1143 }, "Zenith Pro", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
