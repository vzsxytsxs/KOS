using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Niceboy MW400 receiver (interface 0, 0001:0000, 33/33): output report 05, payload 24 FA 48; reply input report 05 .. FA 48 lo hi
/// charging ([1] varies). millivolts = (lo | hi &lt;&lt; 8) × 990 / 240; lo, hi and charging all 0 = the mouse isn't linked. Percent is the
/// vendor app's own table in 10 % steps (≥ 4200 mV 100, 4100 90, 4000 80, 3900 70, 3800 60, 3700 50, 3500 40, 3400 30, 3200 20, else 10).
/// 500 ms. Wire facts from Wireless Battery src/drivers/niceboy.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class NiceboyBattery
{
    public const byte ReportId = 0x05;

    static readonly (int Millivolts, int Percent)[] Table =
        { (4200, 100), (4100, 90), (4000, 80), (3900, 70), (3800, 60), (3700, 50), (3500, 40), (3400, 30), (3200, 20) };

    public static byte[] Request() => new byte[] { 0x24, 0xFA, 0x48 };

    public static bool Answers(ReadOnlySpan<byte> r) => r.Length >= 7 && r[0] == ReportId && r[2] == 0xFA && r[3] == 0x48;

    public static int Millivolts(ReadOnlySpan<byte> r) => (r[4] | r[5] << 8) * 990 / 240;

    public static int Percent(int millivolts) => Table.FirstOrDefault(s => millivolts >= s.Millivolts) is { Percent: > 0 } s ? s.Percent : 10;

    public static PeripheralBattery Decode(ReadOnlySpan<byte> r) =>
        r[4] == 0 && r[5] == 0 && r[6] == 0 ? new PeripheralBattery(null, null, Asleep: true) : new PeripheralBattery(Percent(Millivolts(r)), r[6] != 0);

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, ReportId, Request(), 500, r => Answers(r)) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) =>
        c.Interface == 0 && c.UsagePage == 0x0001 && c.Usage == 0x0000 && c.InputLength == 33 && c.OutputLength == 33;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x248A, new ushort[] { 0xFA02 }, "Niceboy MW400", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
