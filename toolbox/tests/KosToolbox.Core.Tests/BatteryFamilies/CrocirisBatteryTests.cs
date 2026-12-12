using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class CrocirisBatteryTests
{
    // No sample frame in the source (its comment reports 97 % on hardware): replies derived from its layout, 55 12 len 00 charging level
    // full, with KOS's report id 0 in front, 65 bytes.
    static byte[] Reply(byte charging, byte level, byte full = 0, byte len = 3) => Hex($"00 55 12 {len:X2} 00 {charging:X2} {level:X2} {full:X2}", 65);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x36F9, 0xAA20, "mi_01", 0xFF0A, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_DecodesDerivedReplies()
    {
        Assert.True(CrocirisBattery.IsStatus(Reply(0, 97)));
        Assert.Equal(new PeripheralBattery(97, false), CrocirisBattery.Decode(Reply(0, 97)));
        Assert.Equal(new PeripheralBattery(60, true), CrocirisBattery.Decode(Reply(1, 60)));
        Assert.Equal(new PeripheralBattery(100, true), CrocirisBattery.Decode(Reply(0, 100, 1))); // full on the cable
        Assert.Equal(new PeripheralBattery(100, false), CrocirisBattery.Decode(Reply(0, 100, 1, len: 2))); // no full byte in a 2-byte payload
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), CrocirisBattery.Decode(Reply(0, 0)));
        Assert.Null(CrocirisBattery.Decode(Reply(0, 101)));
        Assert.False(CrocirisBattery.IsStatus(Reply(2, 50))); // charging flag not 0 / 1
        Assert.False(CrocirisBattery.IsStatus(Reply(0, 50, len: 1)));
    }

    [Fact]
    public void Read_SendsGetDeviceStatus_AndLooksPastALevelZero()
    {
        var (battery, sent, _) = Read(Receiver, "CROCIRIS X7", _ => new[] { Reply(0, 0), Reply(0, 97) });
        Assert.Equal(new PeripheralBattery(97, false), battery);
        Assert.Equal(Hex("00 AA 12 00 00", 65), Assert.Single(sent));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Read(Receiver, "CROCIRIS X7", Each(_ => Reply(0, 0))).Battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "CROCIRIS X7");
}
