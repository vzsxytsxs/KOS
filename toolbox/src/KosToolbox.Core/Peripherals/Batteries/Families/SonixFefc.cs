using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Keyboards via SONiX's 2.4 GHz dongle 0C45:FEFC (AJAZZ AK820 MAX, AULA F87 Pro V2C): unnumbered 33-byte reports on FF80:0001.
/// Request AA 10; reply 55 10 level 1–100 at payload offset 25 ([26] in KOS's buffer). No charging flag; a switched-off keyboard
/// gives no answer. Wire facts from Wireless Battery src/drivers/ajazz_aula_receivers.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SonixFefcBattery
{
    public static byte[] Request() => new byte[] { 0xAA, 0x10 };

    /// <summary>The level of a reply (report id 0 at [0]), or null.</summary>
    public static int? Level(ReadOnlySpan<byte> r) => r.Length > 26 && r[1] == 0x55 && r[2] == 0x10 && r[26] is >= 1 and <= 100 ? r[26] : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        for (var attempt = 0; attempt < 2; attempt++) // the source asks twice, 750 ms each
            if (BatteryIo.Ask(t, 0, Request(), 750, r => Level(r) is not null) is { } reply)
                return new PeripheralBattery(Level(reply), null);
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF80 && c.Usage == 0x0001 && c.InputLength == 33 && c.OutputLength == 33;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x0C45, new ushort[] { 0xFEFC }, "AJAZZ / AULA wireless keyboard", PeripheralKind.Keyboard, Accept, Read, Tested: true),
    };
}
