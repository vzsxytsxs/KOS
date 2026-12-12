using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class VaxeeBatteryTests
{
    // Replies as Wireless Battery's tests/vaxee_driver_test.cpp builds them: 0E A5 cmd 01 01 value, 64 bytes.
    static byte[] Reply(byte command, byte value) => Hex($"0E A5 {command:X2} 01 01 {value:X2}", 64);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x3057, 0x1002, "mi_01", 0xFF05, 0x0001, 0, 0, 64));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)13, VaxeeBattery.Value(Reply(0x0B, 13), VaxeeBattery.Battery));
        Assert.Equal(65, VaxeeBattery.Percent(13));
        Assert.Equal(100, VaxeeBattery.Percent(20));
        Assert.Null(VaxeeBattery.Percent(21));
        Assert.Null(VaxeeBattery.Value(Reply(0x0B, 13), VaxeeBattery.Charging)); // a battery reply is not a charging one
        Assert.Null(VaxeeBattery.Value(Hex("0E A5 0B 01 00 0D", 64), VaxeeBattery.Battery));
        Assert.Equal(Hex("A5 0B 01 01"), VaxeeBattery.Request(VaxeeBattery.Battery));
    }

    [Fact]
    public void Read_SendsReadRequestsOnly_AndDecodes()
    {
        var (battery, sent, _) = Read(Receiver, "VAXEE wireless mouse", Each(r => Reply(r[2], r[2] == 0x0B ? (byte)14 : (byte)1)));
        Assert.Equal(new PeripheralBattery(70, true), battery);
        Assert.All(sent, s => Assert.Equal((byte)0x01, s[3])); // 01 = read, never 02
        Assert.Equal(new byte[] { 0x0B, 0x10 }, sent.Select(s => s[2]));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "VAXEE wireless mouse");
}
