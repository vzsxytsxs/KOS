using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Semico tri-mode keyboards (Attack Shark X98, AJAZZ AK820 Max Plus): unnumbered 64-byte reports on FF02:0002 of interface 0. Request
/// AA 55 CC 33 0E (status), reply AA 55 CC 33 0E percent state (KOS offsets: header at [1..5], percent [6], state [7]). State 0 = the
/// keyboard is switched off, 1–3 = online; charging isn't in the reply. Wire facts from Wireless Battery src/drivers/semico.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SemicoBattery
{
    static readonly byte[] Header = { 0xAA, 0x55, 0xCC, 0x33, 0x0E };

    public static byte[] Request() => Header.ToArray();

    /// <summary>A status reply (report id at [0]), valid or not.</summary>
    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 8 && r.Slice(1, 5).SequenceEqual(Header);

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        !IsStatus(r) ? null
        : r[7] == 0 ? new PeripheralBattery(null, null, Asleep: true)
        : r[7] <= 3 && r[6] <= 100 ? new PeripheralBattery(r[6], null)
        : null;

    static PeripheralBattery? Read(IHidTransport t) => BatteryIo.Ask(t, 0, Request(), 600, r => IsStatus(r)) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) => c.Interface == 0 && c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1A2C, new ushort[] { 0x8FFF }, "Attack Shark X98 / AJAZZ AK820 Max Plus", PeripheralKind.Keyboard, Accept, Read, Tested: true),
        new(0x1A2C, new ushort[] { 0xA034 }, "Attack Shark X98", PeripheralKind.Keyboard, Accept, Read, Tested: true),
        new(0x1A2C, new ushort[] { 0xA036 }, "AJAZZ AK820 Max Plus", PeripheralKind.Keyboard, Accept, Read, Tested: true),
    };
}
