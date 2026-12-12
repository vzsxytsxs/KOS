using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class VgnTurboBatteryTests
{
    // No sample frame in the source: replies derived from its comment (B4 06, level in bits 0..6 of byte 20), 64 bytes.
    static byte[] Reply(byte b20)
    {
        var r = Hex("B4 06", 64);
        r[20] = b20;
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x391D, 0x1A21, "mi_02", 0xFFC1, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesDerivedReplies()
    {
        Assert.True(VgnTurboBattery.IsReply(Reply(0x53)));
        Assert.Equal(new PeripheralBattery(83, null), VgnTurboBattery.Decode(Reply(0x53)));
        Assert.Equal(new PeripheralBattery(83, null), VgnTurboBattery.Decode(Reply(0xD3))); // bit 7 is not part of the level
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), VgnTurboBattery.Decode(Reply(0)));
        Assert.False(VgnTurboBattery.IsReply(Reply(101)));
        Assert.False(VgnTurboBattery.IsReply(Hex("B4 07", 64)));
    }

    [Fact]
    public void Read_SendsTheDeviceInfoQuery()
    {
        var (battery, sent, _) = Read(Receiver, "VGN Dragonfly 3 Turbo+", Each(_ => Reply(40)));
        Assert.Equal(new PeripheralBattery(40, null), battery);
        Assert.Equal(Hex("B3 06", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "VGN Dragonfly 3 Turbo+");
}
