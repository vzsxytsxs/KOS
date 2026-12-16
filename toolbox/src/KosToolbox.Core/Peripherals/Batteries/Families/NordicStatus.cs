using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The Nordic FFA0 status query (Sprime PM1; Ninjutso reads the same frame): feature report 05 on FFA0:0001 (32 bytes or more). Request
/// 05 15 00 00 01, then a get of report 05 15 ms later: [9] percent, [10] charging, [11] full, [12] mouse linked (a receiver answers with 0
/// while the mouse is off). Up to four tries 90 ms apart, stopping at the first linked reply. Wire facts from Wireless Battery
/// src/drivers/sprime.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class NordicStatusBattery
{
    public const byte ReportId = 0x05, Status = 0x15;

    public static byte[] Request() => new byte[] { Status, 0x00, 0x00, 0x01 };

    /// <summary>Whether a feature report (id at [0]) is a status reply with a level in range.</summary>
    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 13 && r[0] == ReportId && r[1] == Status && r[9] <= 100;

    /// <summary>
    /// The level of a status reply; a receiver whose mouse isn't linked says so (asleep). A cable is always linked. Ninjutso's firmware
    /// (src/drivers/ninjutso.cpp) reports level 0 for a full battery and its [11] isn't read.
    /// </summary>
    public static PeripheralBattery Decode(ReadOnlySpan<byte> r, bool cable, bool ninjutso = false)
    {
        if (!cable && r[12] == 0) return new PeripheralBattery(null, null, Asleep: true);
        if (ninjutso) return new PeripheralBattery(r[9] == 0 ? 100 : r[9], r[10] != 0);
        return r[11] != 0 ? new PeripheralBattery(100, true) : new PeripheralBattery(r[9], r[10] != 0);
    }

    /// <summary>The status query on <paramref name="t"/>, for every model of this protocol (Ninjutso's included).</summary>
    public static PeripheralBattery? Read(IHidTransport t, bool cable, bool ninjutso = false)
    {
        PeripheralBattery? last = null;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (attempt > 0) PeripheralDriver.Delay(90);
            if (BatteryIo.Feature(t, ReportId, Request(), 15, r => IsStatus(r)) is not { } r) continue;
            last = Decode(r, cable, ninjutso);
            if (!last.Asleep) break; // a linked reply ends it; an unlinked one is asked again
        }
        return last;
    }

    public static bool Accept(HidCollection c) => c.UsagePage == 0xFFA0 && c.Usage == 0x0001 && c.FeatureLength >= 32;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1915, new ushort[] { 0xAC11, 0xAC12, 0xAC13 }, "Sprime PM1", PeripheralKind.Mouse, Accept, t => Read(t, cable: true), Tested: true),
        new(0x1915, new ushort[] { 0xAC1C, 0xAD8C }, "Sprime PM1", PeripheralKind.Mouse, Accept, t => Read(t, cable: false), Tested: true),
    };
}
