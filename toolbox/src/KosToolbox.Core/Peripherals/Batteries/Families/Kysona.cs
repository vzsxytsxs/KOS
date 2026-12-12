using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// More mice on the Compx "report 08" protocol KOS already reads (<see cref="Report8Codec"/>): output report 08, 17 bytes, command 04 =
/// battery, last byte 0x55 − Σ(bytes 0..15); reply 08 04 .. [6] percent, [7] charging, checksummed the same way, within 500 ms. Only
/// command 04 is sent, as in <see cref="OdmBatteryDriver"/>. The VXE Dragonfly R1 receivers carry several 17-byte vendor collections
/// and answer on FF02:0002, so only that one is read; the others take the first 17-byte (or vendor, ≥ 17-byte) collection. Wire facts
/// from Wireless Battery src/drivers/kysona.cpp and endorfy.cpp (ENDORFY LIV Plus) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class KysonaBattery
{
    public const int TimeoutMs = 500;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, Report8Codec.ReportId, Report8Codec.Request(Report8Codec.Battery), TimeoutMs, r => Report8Codec.Answers(r, Report8Codec.Battery))
            is { } r ? Report8Codec.DecodeBattery(r) : null;

    static bool Compx(HidCollection c) =>
        c.OutputLength == 17 && c.InputLength == 17 || c.UsagePage >= 0xFF00 && c.OutputLength >= 17 && c.InputLength >= 17;

    static bool BatteryChannel(HidCollection c) => c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.OutputLength >= 17 && c.InputLength >= 17;

    static VendorBatteryModel Mouse(ushort vid, string name, Func<HidCollection, bool> accept, params ushort[] pids) =>
        new(vid, pids, name, PeripheralKind.Mouse, accept, Read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse(0x3554, "VXE Dragonfly R1", BatteryChannel, 0xF58A, 0xF58E, 0xF505, 0xF58C, 0xF58F, 0xF506),
        Mouse(0x373B, "VXE Dragonfly R1", BatteryChannel, 0x1085, 0x1272),
        Mouse(0x3554, "Attack Shark R11 Ultra", Compx, 0xFB44, 0xFB43),
        Mouse(0x35BB, "HECATE mouse", Compx, 0xD3FB, 0xD3FA, 0xD3FC, 0xD3FD),
        Mouse(0x379A, "HATOR Quasar 3 PRO", Compx, 0x3328),
        Mouse(0x379A, "HATOR Quasar 3 Ultra", Compx, 0x0CEC),
        Mouse(0x379A, "HATOR Quasar 3 Ultima", Compx, 0x3319),
        Mouse(0x3710, "Pulsar X2N CrazyLight", Compx, 0x3510),
        // G-Wolves models outside its DriverCore list (those are GloriousBattery's).
        Mouse(0x33E4, "G-Wolves HTXU", Compx, 0x5618, 0x5619),
        Mouse(0x33E4, "G-Wolves Fenrir Pro", Compx, 0x3619),
        Mouse(0x33E4, "G-Wolves HTX Mini", Compx, 0x2719),
        Mouse(0x33E4, "G-Wolves HTS Plus", Compx, 0x5418, 0x5419),
        Mouse(0x33E4, "G-Wolves Lycan", Compx, 0x4718, 0x4719),
        Mouse(0x33E4, "G-Wolves WARG", Compx, 0x4219),
        Mouse(0x33E4, "G-Wolves HTS Plus Pro", Compx, 0x5219),
        Mouse(0x33E4, "G-Wolves Fenrir Asym", Compx, 0x3519),
        Mouse(0x33E4, "G-Wolves HTX Mini Asym", Compx, 0x2619),
        Mouse(0x33E4, "G-Wolves Fenrir Max Asym", Compx, 0x1619),
        Mouse(0x33E4, "G-Wolves VUK Mini", Compx, 0x2119),
        Mouse(0x3299, "ENDORFY LIV Plus Wireless", BatteryChannel, 0x00A7),
    };
}
