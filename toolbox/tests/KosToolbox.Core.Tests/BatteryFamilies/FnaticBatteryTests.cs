using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class FnaticBatteryTests
{
    // From the USBPcap capture quoted in Wireless Battery's src/drivers/fnatic_eweadn_x23.cpp (no test file): request 00 0C, reply 0C 55
    // (85 %); here with the unnumbered report's id 0 in front, 65 bytes.
    static readonly byte[] Query = Hex("00 0C", 65), Reply85 = Hex("00 0C 55", 65);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x2F0E, 0x0203, "mi_01", 0x00FF, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheCapture()
    {
        Assert.Equal(new PeripheralBattery(85, null), FnaticBattery.Decode(Reply85));
        Assert.Null(FnaticBattery.Decode(Hex("00 0C 65", 65))); // 101 %
        Assert.Null(FnaticBattery.Decode(Hex("00 0D 55", 65)));
        Assert.Null(FnaticBattery.Decode(Hex("00 0C 55", 64))); // not the 64-byte payload
    }

    [Fact]
    public void Read_SendsTheQuery_AndDecodes()
    {
        var (battery, sent, _) = Read(Receiver, "FNATIC BOLT", Each(r => r.SequenceEqual(Query) ? Reply85 : null));
        Assert.Equal(new PeripheralBattery(85, null), battery);
        Assert.Equal(Query, Assert.Single(sent));
    }

    [Fact]
    public void OtherInterface_AndTheCable_AreNotClaimed()
    {
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x2F0E, 0x0203, "mi_02", 0x00FF, 0x0001, 65, 65, 0))) is VendorBatteryDriver);
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x2F0E, 0x0204, "mi_01", 0x00FF, 0x0001, 65, 65, 0))) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "FNATIC BOLT");
}
