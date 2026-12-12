using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class NiceboyBatteryTests
{
    // tests/niceboy_driver_test.cpp: input report 05, 33 bytes.
    static byte[] Reply(int raw, int charging) => Hex($"05 49 FA 48 {raw & 0xFF:X2} {raw >> 8:X2} {charging:X2}", 33);

    static readonly HidDevice Receiver = Device(Col(0x248A, 0xFA02, "mi_00", 0x0001, 0x0000, 33, 33, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(90, false), NiceboyBattery.Decode(Hex("05 49 FA 48 EA 03 00 00 01 FB 05", 33)));
        Assert.Equal(4133, NiceboyBattery.Millivolts(Hex("05 49 FA 48 EA 03 00", 33)));
        Assert.Equal(4129, NiceboyBattery.Millivolts(Hex("05 48 FA 48 E9 03 00", 33)));
        Assert.Equal(4141, NiceboyBattery.Millivolts(Hex("05 57 FA 48 EC 03 00", 33)));
        Assert.Equal(new PeripheralBattery(100, true), NiceboyBattery.Decode(Reply(1030, 0x01)));
        Assert.Equal(new PeripheralBattery(50, true), NiceboyBattery.Decode(Reply(900, 0x80)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), NiceboyBattery.Decode(Reply(0, 0)));
        Assert.False(NiceboyBattery.Answers(Hex("05 49 FA 47 EA 03 00", 33)));
    }

    [Theory] // the source test's boundaries: raw → millivolts → percent
    [InlineData(1019, 4203, 100)] [InlineData(1018, 4199, 90)] [InlineData(994, 4100, 90)] [InlineData(993, 4096, 80)]
    [InlineData(970, 4001, 80)] [InlineData(969, 3997, 70)] [InlineData(946, 3902, 70)] [InlineData(945, 3898, 60)]
    [InlineData(922, 3803, 60)] [InlineData(921, 3799, 50)] [InlineData(897, 3700, 50)] [InlineData(896, 3696, 40)]
    [InlineData(849, 3502, 40)] [InlineData(848, 3498, 30)] [InlineData(825, 3403, 30)] [InlineData(824, 3399, 20)]
    [InlineData(776, 3201, 20)] [InlineData(775, 3196, 10)] [InlineData(1, 4, 10)]
    public void Codec_Boundaries(int raw, int millivolts, int percent)
    {
        Assert.Equal(millivolts, NiceboyBattery.Millivolts(Reply(raw, 0)));
        Assert.Equal(new PeripheralBattery(percent, false), NiceboyBattery.Decode(Reply(raw, 0)));
    }

    [Fact]
    public void Read_SendsTheVendorQuery()
    {
        var (battery, sent, _) = Read(Receiver, "Niceboy MW400", Each(r => r[0] == 0x05 ? Reply(1002, 0) : null));
        Assert.Equal(new PeripheralBattery(90, false), battery);
        Assert.Equal(Hex("05 24 FA 48", 33), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Niceboy MW400");
}
