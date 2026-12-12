using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MOONDROP GM01 Pro over its 2.4 GHz dongle (WalkPlay, 000C:0001 with out ≥ 4 and in ≥ 10): report 4B, [1] 80 = read (01 would write
/// and is never sent), [2] command, [3] payload length. Link 31: reply 4B 80 31 01 &lt;link&gt;, 0 = the headset left the dongle (cable or
/// off). Battery 27: reply 4B 80 27 06 00 00 00 00 &lt;link&gt; &lt;level&gt;, link ≠ 0. No charging flag. 400 ms each. Wire facts from Wireless
/// Battery src/drivers/moondrop.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MoondropBattery
{
    public const byte ReportId = 0x4B, Link = 0x31, Battery = 0x27;

    public static byte[] Request(byte command) => new byte[] { 0x80, command, 0x00 };

    /// <summary>A reply to <paramref name="command"/> (report id at [0]) with at least <paramref name="length"/> payload bytes.</summary>
    public static bool Answers(ReadOnlySpan<byte> r, byte command, int length) =>
        r.Length >= 4 && r[0] == ReportId && r[1] == 0x80 && r[2] == command && r[3] >= length && r.Length >= 4 + r[3];

    /// <summary>The battery reply's level, when the headset is linked.</summary>
    public static int? Percent(ReadOnlySpan<byte> r) => r[8] != 0 && r[9] <= 100 ? r[9] : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        if (BatteryIo.Ask(t, ReportId, Request(Link), 400, r => Answers(r, Link, 1)) is { } link && link[4] == 0)
            return new PeripheralBattery(null, null, Asleep: true);
        return BatteryIo.Ask(t, ReportId, Request(Battery), 400, r => Answers(r, Battery, 6)) is { } b && Percent(b) is { } p
            ? new PeripheralBattery(p, null)
            : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0x000C && c.Usage == 0x0001 && c.OutputLength >= 4 && c.InputLength >= 10;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x35D8, new ushort[] { 0x0133 }, "MOONDROP GM01 Pro", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
