using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SemicoBatteryTests
{
    // Payloads from Wireless Battery's tests/semico_driver_test.cpp, with KOS's id 0 in front, 65 bytes.
    static byte[] Reply(string payload) => Hex("00 " + payload, 65);

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x1A2C, 0x8FFF, "mi_00", 0xFF02, 0x0002, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(96, null), SemicoBattery.Decode(Reply("AA 55 CC 33 0E 60 01")));
        Assert.Equal(new PeripheralBattery(88, null), SemicoBattery.Decode(Reply("AA 55 CC 33 0E 58 01")));
        Assert.Equal(new PeripheralBattery(100, null), SemicoBattery.Decode(Reply("AA 55 CC 33 0E 64 03"))); // cable
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), SemicoBattery.Decode(Reply("AA 55 CC 33 0E 00 00"))); // switched off
        Assert.Null(SemicoBattery.Decode(Reply("AA 55 CC 33 0E 65 01"))); // 101 %
        Assert.Null(SemicoBattery.Decode(Reply("AA 55 CC 33 0E 60 04"))); // state 4
        Assert.False(SemicoBattery.IsStatus(Reply("01 02 03"))); // a stray report
        Assert.Equal(Hex("AA 55 CC 33 0E"), SemicoBattery.Request());
    }

    [Fact]
    public void Read_SkipsAStrayReport_AndSendsTheStatusQuery()
    {
        var (battery, sent, _) = Read(Dongle, "Attack Shark X98 / AJAZZ AK820 Max Plus",
            _ => new[] { Reply("01 02 03"), Reply("AA 55 CC 33 0E 60 01") });
        Assert.Equal(new PeripheralBattery(96, null), battery);
        Assert.Equal(Hex("00 AA 55 CC 33 0E", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "Attack Shark X98 / AJAZZ AK820 Max Plus");

    [Fact]
    public void TheCablesAreNamed_AndOtherInterfacesRefused()
    {
        Assert.Equal("AJAZZ AK820 Max Plus", VendorBatteryDriver.ClaimFamily(Device(Col(0x1A2C, 0xA036, "mi_00", 0xFF02, 0x0002, 65, 65, 0)))?.Model);
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1A2C, 0x8FFF, "mi_01", 0xFF02, 0x0002, 65, 65, 0))));
    }
}
