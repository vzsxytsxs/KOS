using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The "55 30 A5" battery frame on FF01:0010 (65/65, report id 0): MCHOSE G3 V2 sends 55 30 A5 0B 2E 01 01 01 and listens 1000 ms;
/// AJAZZ AJ139 tries 55 30 A5 2E 2E (700 ms), then 55 30 A5 0B 2E 01 01 (800 ms). Reply (id 0 at [0]): [1] AA, [2] 30, [9] level,
/// [10] charging; other AA pushes (AA FA, AA ED) are skipped. G3 V2: level 1–100, charging = 1. AJ139: level ≤ 100, charging ≠ 0, and a
/// level of 0 from a receiver = no mouse linked. Shared with the VGN Yongjiaxin rows. Wire facts from Wireless Battery
/// src/drivers/mchose_g3.cpp and misc_mice.cpp (PollAjazzAj139) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseG3Battery
{
    public static readonly byte[] G3Request = { 0x55, 0x30, 0xA5, 0x0B, 0x2E, 0x01, 0x01, 0x01 };
    public static readonly byte[] AjazzRequest = { 0x55, 0x30, 0xA5, 0x2E, 0x2E }, AjazzRetry = { 0x55, 0x30, 0xA5, 0x0B, 0x2E, 0x01, 0x01 };

    /// <summary>A battery reply (report id 0 at [0]).</summary>
    public static bool Answers(ReadOnlySpan<byte> r) => r.Length >= 11 && r[1] == 0xAA && r[2] == 0x30;

    /// <summary>The G3 V2's reading: level 1–100 only.</summary>
    public static PeripheralBattery? DecodeG3(ReadOnlySpan<byte> r) => r[9] is >= 1 and <= 100 ? new PeripheralBattery(r[9], r[10] == 1) : null;

    /// <summary>The AJ139's reading: 0 from the dongle (not the cable) is the mouse off.</summary>
    public static PeripheralBattery? DecodeAjazz(ReadOnlySpan<byte> r, bool cable) =>
        r[9] > 100 ? null : r[9] == 0 && !cable ? new PeripheralBattery(null, null, Asleep: true) : new PeripheralBattery(r[9], r[10] != 0);

    /// <summary>The G3 V2 read (also the VGN Yongjiaxin rows): one frame, 1000 ms.</summary>
    public static PeripheralBattery? ReadG3(IHidTransport t) =>
        BatteryIo.Ask(t, 0, G3Request, 1000, r => Answers(r)) is { } r ? DecodeG3(r) : null;

    static PeripheralBattery? ReadAjazz(IHidTransport t) =>
        (BatteryIo.Ask(t, 0, AjazzRequest, 700, r => Answers(r)) ?? BatteryIo.Ask(t, 0, AjazzRetry, 800, r => Answers(r))) is { } r
            ? DecodeAjazz(r, t.Collection.VendorId == 0xA8A4)
            : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF01 && c.Usage == 0x0010 && c.OutputLength >= 65 && c.InputLength >= 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3837, new ushort[] { 0x4245, 0x418C }, "MCHOSE G3 V2", PeripheralKind.Mouse, Accept, ReadG3, Tested: true),
        // A8A5:2255 is not claimed: the VGN client claims the same receiver id too, and the source's order between them is ambiguous.
        new(0xA8A5, new ushort[] { 0x2266 }, "AJAZZ wireless mouse", PeripheralKind.Mouse, Accept, ReadAjazz, Tested: true),
        new(0xA8A4, new ushort[] { 0x2255 }, "AJAZZ wireless mouse", PeripheralKind.Mouse, Accept, ReadAjazz, Tested: true),
    };
}
