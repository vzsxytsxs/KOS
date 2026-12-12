using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// AJAZZ AJ200 / AJ200P mice via their 2.4 GHz dongle: numbered output report 0B on FFA0:0002 (128 bytes), 0B 13 00 = the query
/// (identity plus level). Reply 0A or 0B, 13, [2] length ≥ 18, [3] 00 = OK; [17] 1 = charging, [18] level 1–100, [20] 1 = on the wireless link
/// (never charging then). Wire facts from Wireless Battery src/drivers/ajazz_aula_receivers.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class AjazzAj200Battery
{
    public const byte ReportId = 0x0B, Identity = 0x13;

    public static byte[] Request() => new byte[] { Identity, 0x00 };

    /// <summary>The battery of a reply (report id at [0]), or null when it isn't one with a level.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length >= 21 && r[0] is 0x0A or 0x0B && r[1] == Identity && r[2] >= 18 && r[3] == 0 && r[18] is >= 1 and <= 100
            ? new PeripheralBattery(r[18], r[20] != 1 && r[17] == 1) : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, ReportId, Request(), 500, r => Decode(r) is not null) is { } reply ? Decode(reply) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFA0 && c.Usage == 0x0002 && c.InputLength == 128 && c.OutputLength == 128;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x363C, new ushort[] { 0xED00, 0xED05, 0xED08, 0xED0A, 0xED0C, 0xED1C, 0xED1E, 0xED26, 0xFC08, 0xFC0A, 0xFC0C, 0xFC1C, 0xFC1E, 0xFC26 },
            "AJAZZ AJ200", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
