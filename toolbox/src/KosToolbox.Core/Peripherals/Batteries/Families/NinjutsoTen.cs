using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Ninjutso Ten / Ten Air on FF01:0001 (16-byte feature report 06): three reads, each 06 &lt;command&gt; 00 00 01 then up to 3 gets 30 ms
/// apart until [0] 06, [1] the command echoed; the value is [8]. 13 = online (must be 1), 12 = level, 11 = charging (≠ 0). Any read
/// failing or the mouse offline gives nothing. Wire facts from Wireless Battery src/drivers/ninjutso.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class NinjutsoTenBattery
{
    public const byte ReportId = 0x06, Online = 0x13, Level = 0x12, Charging = 0x11;

    public static byte[] Request(byte command) => new byte[] { command, 0x00, 0x00, 0x01 };

    /// <summary>The value of a reply to <paramref name="command"/> (report id at [0]), or null when it isn't one.</summary>
    public static byte? Value(ReadOnlySpan<byte> r, byte command) => r.Length == 16 && r[0] == ReportId && r[1] == command ? r[8] : null;

    static byte? Ask(IHidTransport t, byte command)
    {
        t.SetFeature(ReportId, Request(command));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            PeripheralDriver.Delay(30);
            if (Value(t.GetFeature(ReportId), command) is { } v) return v;
        }
        return null;
    }

    static PeripheralBattery? Read(IHidTransport t) =>
        Ask(t, Online) == 1 && Ask(t, Level) is byte level and <= 100 && Ask(t, Charging) is { } charging
            ? new PeripheralBattery(level, charging != 0)
            : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF01 && c.Usage == 0x0001 && c.FeatureLength == 16;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x093A, new ushort[] { 0xEB01, 0xE020 }, "Ninjutso Ten", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
