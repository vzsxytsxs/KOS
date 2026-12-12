using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// I-CHIP keyboard receiver (Yunzii B87, MageGee Light87; 056D:C077), which keeps the keyboard's last level: interface 1, FF00:0001,
/// 64-byte input and output reports, no feature report. Request output report 0A 05; reply within 500 ms: 0A 05 .. [14] percent 1–100,
/// [15] tenths of a volt. No charging flag. Wire facts from Wireless Battery src/drivers/ichip_keyboard.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class IchipBattery
{
    public const byte ReportId = 0x0A, Command = 0x05;
    public const int TimeoutMs = 500;

    public static readonly byte[] Request = { Command };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length > 15 && r[0] == ReportId && r[1] == Command && r[14] is >= 1 and <= 100 ? new PeripheralBattery(r[14], null) : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, ReportId, Request, TimeoutMs, r => Decode(r) is not null) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) => c.Interface == 1 && c.UsagePage == 0xFF00 && c.Usage == 0x0001
                                           && c.InputLength == 64 && c.OutputLength == 64 && c.FeatureLength == 0;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x056D, new ushort[] { 0xC077 }, "I-CHIP wireless keyboard", PeripheralKind.Keyboard, Accept, Read, Tested: true),
    };
}
