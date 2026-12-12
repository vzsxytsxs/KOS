using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SonixFefcBatteryTests
{
    // No sample frame in the source: replies derived from its comment (55 10, level at payload byte 25), report id 0 in front, 33 bytes.
    static byte[] Reply(byte level)
    {
        var r = Hex("00 55 10", 33);
        r[26] = level;
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x0C45, 0xFEFC, "mi_01", 0xFF80, 0x0001, 33, 33, 0));

    [Fact]
    public void Codec_ReadsTheLevelByte()
    {
        Assert.Equal(77, SonixFefcBattery.Level(Reply(77)));
        Assert.Equal(1, SonixFefcBattery.Level(Reply(1)));
        Assert.Null(SonixFefcBattery.Level(Reply(0)));
        Assert.Null(SonixFefcBattery.Level(Reply(101)));
        var other = Reply(77);
        other[1] = 0x20; // a SONiX 20 01 reply, not this one
        Assert.Null(SonixFefcBattery.Level(other));
    }

    [Fact]
    public void Read_SendsAA10_AndAsksAgainOnce()
    {
        var n = 0;
        var (battery, sent, _) = Read(Receiver, "AJAZZ / AULA wireless keyboard", Each(_ => ++n == 2 ? Reply(45) : null));
        Assert.Equal(new PeripheralBattery(45, null), battery);
        Assert.Equal(2, sent.Count);
        Assert.All(sent, s => Assert.Equal(Hex("00 AA 10", 33), s));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "AJAZZ / AULA wireless keyboard");
}
