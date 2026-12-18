using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// CompX 17-byte receivers that answer the GetPower command alone, read with KOS's <see cref="Report8Codec"/>: output report 08,
/// 08 04 00 .. 49 ([16] = 0x55 minus bytes 0..15 added up, mod 256); reply 08 04 .. [6] level, [7] charging, [8..9] millivolts. The command-03
/// link query some of them also answer is not sent (KOS's codec treats the 03 bracket as a write). Wire facts from Wireless Battery
/// src/drivers/cherry.cpp (Cherry XTRFY, which asks 04 even when 03 goes unanswered) and dareu.cpp (A950 Wing, 04 only) at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class CompxBattery
{
    static PeripheralBattery? Read(IHidTransport t, int timeoutMs, bool levelOnly) =>
        BatteryIo.Ask(t, Report8Codec.ReportId, Report8Codec.Request(Report8Codec.Battery), timeoutMs,
                r => r[0] == Report8Codec.ReportId && Report8Codec.Answers(r, Report8Codec.Battery) && (!levelOnly || r[6] <= 100)) is { } reply
            ? Report8Codec.DecodeBattery(reply)
            : null;

    static bool Channel(HidCollection c) => c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InputLength == 17 && c.OutputLength == 17;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x046A, new ushort[] { 0x0330 }, "Cherry XTRFY wireless mouse", PeripheralKind.Mouse, Channel, t => Read(t, 500, false), Tested: true),
        new(0x260D, new ushort[] { 0x1196, 0x1154 }, "DAREU A950 Wing", PeripheralKind.Mouse, c => Channel(c) && c.Interface == 1,
            t => Read(t, 1000, true), Tested: true),
    };
}
