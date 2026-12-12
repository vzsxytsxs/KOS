using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseHeadsetBatteryTests
{
    // No sample in the source's tests: replies derived from the documented MC frame (report 55, 64 bytes).
    const string Reply85 = "55 AA 01 00 03 00 01 0B 01 55 00";

    static readonly HidDevice Dongle = Device(Col(0x3837, 0x6011, "mi_03", 0xFF07, 0x0222, 64, 64, 0));

    static PeripheralBattery? Decode(string hex) => MchoseHeadsetBattery.Decode(Hex(hex, 64));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.Equal(new PeripheralBattery(85, false), Decode(Reply85));
        Assert.Equal(new PeripheralBattery(85, true), Decode("55 AA 01 00 03 00 01 0B 01 D5 00"));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Decode("55 AA 01 00 03 00 01 0B 00 00 00"));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Decode("55 AA 01 00 03 00 01 0B 00 55 00")); // off wins over a stale level
        Assert.Equal(new PeripheralBattery(64, false), Decode("55 AA 01 00 03 00 04 22 01 40 00")); // battery notice
        Assert.Equal(new PeripheralBattery(85, false), Decode("55 AA 01 01 03 00 01 0B 01 55 5C")); // XOR checksum on
        Assert.Null(Decode("55 AA 01 01 03 00 01 0B 01 55 5D"));
        Assert.Null(Decode("55 AA 01 00 03 00 01 0B 01 55 01")); // no checksum flag: the byte must be 0
        Assert.Null(Decode("55 AA 01 00 03 00 01 0B 01 65 00")); // 101
        Assert.Null(Decode("55 AA 01 00 03 00 01 0C 01 55 00"));
        Assert.Equal(Hex("AA 01 00 01 00 01 0B 00"), MchoseHeadsetBattery.Request());
    }

    [Fact]
    public void Read_SendsTheBatteryRead_AndDecodes()
    {
        var (battery, sent, _) = Read(Dongle, "MCHOSE V9 Pro 2", Each(r => r[7] == 0x0B ? Hex(Reply85, 64) : null));
        Assert.Equal(new PeripheralBattery(85, false), battery);
        Assert.Equal(Hex("55 AA 01 00 01 00 01 0B 00", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "MCHOSE V9 Pro 2");
}
