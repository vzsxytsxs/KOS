using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// FNATIC BOLT on its 2.4 GHz receiver (2F0E:0203): interface 1, 00FF:0001, unnumbered 65-byte reports. Request 0C (report id 0); reply
/// within 1200 ms, 65 bytes with the id: [1] 0C, [2] percent. No charging flag. The cable (2F0E:0204) is never asked: its reply can say
/// 100 % all along. Wire facts from Wireless Battery src/drivers/fnatic_eweadn_x23.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class FnaticBattery
{
    public const byte Command = 0x0C;
    public const int TimeoutMs = 1200;

    public static readonly byte[] Request = { Command };

    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) =>
        r.Length == 65 && r[1] == Command && r[2] <= 100 ? new PeripheralBattery(r[2], null) : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, 0, Request, TimeoutMs, r => Decode(r) is not null) is { } r ? Decode(r) : null;

    static bool Accept(HidCollection c) =>
        c.Interface == 1 && c.UsagePage == 0x00FF && c.Usage == 0x0001 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x2F0E, new ushort[] { 0x0203 }, "FNATIC BOLT", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
