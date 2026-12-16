using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class ZowieBatteryTests
{
    // The source has no sample frame: derived from the layout in the header of src/drivers/zowie.cpp,
    // unnumbered reply [mV lo][mV hi][percent] after KOS's id 0.
    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x04A5, 0x8006, "mi_01", 0xFF00, 0x0001, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice Enhanced = Device(Col(0x04A5, 0x8005, "mi_01", 0x00FF, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_ReadsTheReportedPercent_Only()
    {
        Assert.True(ZowieBattery.IsReply(Hex("00 E8 0F 50")));
        Assert.Equal(4072, ZowieBattery.Millivolts(Hex("00 E8 0F 50")));
        Assert.Equal(new PeripheralBattery(80, false), ZowieBattery.Decode(Hex("00 E8 0F 50"), cable: false));
        Assert.Equal(new PeripheralBattery(80, true), ZowieBattery.Decode(Hex("00 E8 0F 50"), cable: true));
        Assert.True(ZowieBattery.Decode(Hex("00 00 00 00"), cable: false)!.Asleep);
        Assert.Null(ZowieBattery.Decode(Hex("00 3C 0F 00"), cable: false)); // only the millivolts: the source's curve estimate is not used
        Assert.False(ZowieBattery.IsReply(Hex("00 D0 07 50"))); // 2000 mV is not a battery reply
    }

    [Fact]
    public void Read_SendsA503Only()
    {
        var (battery, sent, _) = Read(Enhanced, "ZOWIE EC-CW", Each(_ => Hex("00 E8 0F 50", 65)));
        Assert.Equal(new PeripheralBattery(80, true), battery);
        Assert.Equal(Hex("00 A5 03", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "ZOWIE EC-CW");
}
