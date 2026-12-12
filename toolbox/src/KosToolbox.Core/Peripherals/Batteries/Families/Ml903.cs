using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Thunderobot ML903 over its NearLink receiver (FFA0:0002, 64/64): output report A0, payload 02; reply input report A1, exactly 64 bytes,
/// [1] 02, [20] 02, [21] 25, [22] level. No charging flag. 1000 ms. Wire facts from Wireless Battery src/drivers/ml903_nearlink.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class Ml903Battery
{
    public const byte RequestId = 0xA0, ReplyId = 0xA1;

    public static int? Percent(ReadOnlySpan<byte> r) =>
        r.Length == 64 && r[0] == ReplyId && r[1] == 0x02 && r[20] == 0x02 && r[21] == 0x25 && r[22] <= 100 ? r[22] : null;

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, RequestId, new byte[] { 0x02 }, 1000, r => Percent(r) is not null) is { } r ? new PeripheralBattery(Percent(r), null) : null;

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFA0 && c.Usage == 0x0002 && c.InputLength == 64 && c.OutputLength == 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x369B, new ushort[] { 0x0024 }, "Thunderobot ML903", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
