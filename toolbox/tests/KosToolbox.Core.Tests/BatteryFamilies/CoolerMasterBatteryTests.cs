using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class CoolerMasterBatteryTests
{
    // No sample frame in the source: replies derived from its comment (47 81 model .. [10] level [11] charging [12] link), with KOS's
    // report id 0 in front.
    static byte[] Reply(byte level, byte charging, byte link = 1, int length = 32)
    {
        var r = Hex("00 47 81 50", length);
        r[11] = level;
        r[12] = charging;
        r[13] = link;
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x2516, 0x01B7, "mi_03", 0xFF0A, 0x0001, 32, 32, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x2516, 0x0169, "mi_03", 0xFF0A, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesDerivedReplies()
    {
        Assert.True(CoolerMasterBattery.IsStatus(Reply(88, 0)));
        Assert.Equal(new PeripheralBattery(88, false), CoolerMasterBattery.Decode(Reply(88, 0)));
        Assert.Equal(new PeripheralBattery(100, true), CoolerMasterBattery.Decode(Reply(100, 1, 0, 64)));
        Assert.Equal(new PeripheralBattery(null, false), CoolerMasterBattery.Decode(Reply(0, 0)));
        Assert.False(CoolerMasterBattery.IsStatus(Hex("00 47 82", 32)));
    }

    [Fact]
    public void Read_SendsTheStatusRequest()
    {
        var (battery, sent, _) = Read(Dongle, "Cooler Master MM712 / MM731", Each(_ => Reply(73, 0)));
        Assert.Equal(new PeripheralBattery(73, false), battery);
        Assert.Equal(Hex("00 46 81 00", 32), Assert.Single(sent));
        Assert.Equal(Hex("00 46 81 00", 64), Assert.Single(Read(Cable, "Cooler Master MM712", Each(_ => Reply(99, 1, 0, 64))).Sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "Cooler Master MM712 / MM731");
        Silent(Cable, "Cooler Master MM712");
    }
}
