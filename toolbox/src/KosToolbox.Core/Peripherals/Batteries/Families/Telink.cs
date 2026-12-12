using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Telink receivers' status: feature report 51, command 06, a 21-byte report inside a collection whose longest feature report is bigger
/// (1001 on the Machenike L7), so it is set and got at 21 bytes; gets every 10 ms for up to 200 ms. Reply [0] 51, [1] 06, [2] 01,
/// [4..5] vendor id little-endian (the Machenike also puts its product id FF4E at [6..7]), [10] bits 0–2 link mode (0 cable, 1 receiver)
/// and bit 3 = mouse linked, [11] percent (0 is valid), [12] charging (1). Machenike L7 Arctic / L7 Mix (product string "L7 Mix") on
/// 008C:0001, 33/33/1001; Keychron 1K receivers and Darmoshark use the same read with their own vendor id (<see cref="ReadStatus"/>).
/// Wire facts from Wireless Battery src/drivers/machenike.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class TelinkBattery
{
    public const byte ReportId = 0x51, Status = 0x06;
    public const int ReportLength = 21;

    /// <summary>A status reply (report id at [0]) carrying <paramref name="vendorId"/> with a known link mode (the shared read's check).</summary>
    public static bool Answers(ReadOnlySpan<byte> r, ushort vendorId) =>
        r.Length >= 13 && r[0] == ReportId && r[1] == Status && r[2] == 0x01 && (r[4] | r[5] << 8) == vendorId && (r[10] & 7) <= 1;

    /// <summary>The Machenike L7's reply: exactly 21 bytes, 248A:FF4E at [4..7], the link mode of this collection and sane values when linked.</summary>
    public static bool MachenikeAnswers(ReadOnlySpan<byte> r, bool cable) =>
        r.Length == ReportLength && r[0] == ReportId && r[1] == Status && r[4] == 0x8A && r[5] == 0x24 && r[6] == 0x4E && r[7] == 0xFF
        && (r[10] & 7) == (cable ? 0 : 1) && (!Linked(r) || r[11] <= 100 && r[12] <= 1);

    static bool Linked(ReadOnlySpan<byte> r) => (r[10] & 7) == 0 || (r[10] & 8) != 0;

    /// <summary>The battery of an accepted reply; a receiver whose mouse isn't linked says so (asleep).</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        !Linked(r) ? new PeripheralBattery(null, null, Asleep: true) : r[11] <= 100 ? new PeripheralBattery(r[11], r[12] == 1) : null;

    /// <summary>Asks for the status and gets it every 10 ms, for up to 200 ms, until <paramref name="answers"/> takes a reply.</summary>
    public static PeripheralBattery? ReadStatus(IHidTransport t, Func<byte[], bool> answers)
    {
        t.SetFeature(ReportId, new[] { Status }, ReportLength);
        for (var waited = 0; waited < 200; waited += 10)
        {
            PeripheralDriver.Delay(10);
            if (t.GetFeature(ReportId, ReportLength) is var r && answers(r)) return Decode(r);
        }
        return null;
    }

    static bool L7(HidCollection c, int iface) =>
        c.Interface == iface && c.UsagePage == 0x008C && c.Usage == 0x0001 && c.InputLength == 33 && c.OutputLength == 33
        && c.FeatureLength == 1001 && c.Product == "L7 Mix";

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x248A, new ushort[] { 0xFF4C }, "Machenike L7", PeripheralKind.Mouse, c => L7(c, 1), t => ReadStatus(t, r => MachenikeAnswers(r, false)), Tested: true),
        new(0x248A, new ushort[] { 0xFF4E }, "Machenike L7", PeripheralKind.Mouse, c => L7(c, 2), t => ReadStatus(t, r => MachenikeAnswers(r, true)), Tested: true),
    };
}
