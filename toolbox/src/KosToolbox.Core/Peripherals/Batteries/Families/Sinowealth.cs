using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Sinowealth 2.4 GHz receivers (Redragon M690 Pro protocol): feature report 05 on a feature-only FF00:0001 collection of interface 1
/// (8-byte report, no input or output reports; that shape is what tells it from other receivers on the same id). Request 05 cmd, then
/// get feature 05 = 05 cmd .. . Link cmd 80: [2] = 1 when the mouse is linked. Battery cmd 90: [2] = 11, [3] percent. No charging bit.
/// Wire facts from Wireless Battery src/drivers/sinowealth_receiver.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SinowealthBattery
{
    public const byte ReportId = 0x05, Link = 0x80, Battery = 0x90;

    public static byte[] Request(byte command) => new[] { command };

    /// <summary>A reply (report id at [0]) to <paramref name="command"/>: 8 bytes, the command echoed.</summary>
    public static bool Answers(ReadOnlySpan<byte> r, byte command) => r.Length == 8 && r[0] == ReportId && r[1] == command;

    public static bool Linked(ReadOnlySpan<byte> r) => Answers(r, Link) && r[2] == 1;

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        Answers(r, Battery) && r[2] == 0x11 && r[3] <= 100 ? new PeripheralBattery(r[3], null) : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Feature(t, ReportId, Request(Link), 100) is { } link && Linked(link)
        && BatteryIo.Feature(t, ReportId, Request(Battery), 100) is { } battery
            ? Decode(battery)
            : null;

    static bool Accept(HidCollection c) => c.Interface == 1 && c.UsagePage == 0xFF00 && c.Usage == 0x0001
                                           && c.FeatureLength == 8 && c.InputLength == 0 && c.OutputLength == 0;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x258A, new ushort[] { 0x002F }, "Sinowealth wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
