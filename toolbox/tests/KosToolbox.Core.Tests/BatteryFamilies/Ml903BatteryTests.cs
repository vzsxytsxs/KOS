using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class Ml903BatteryTests
{
    // No sample in the source's tests: derived from the documented layout (A1 02, [20] 02, [21] 25, [22] level; exactly 64 bytes).
    static byte[] Reply(int level, int length = 64, int marker = 0x25)
    {
        var r = new byte[length];
        r[0] = 0xA1;
        r[1] = 0x02;
        r[20] = 0x02;
        r[21] = (byte)marker;
        r[22] = (byte)level;
        return r;
    }

    static readonly HidDevice Receiver = Device(Col(0x369B, 0x0024, "mi_02", 0xFFA0, 0x0002, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.Equal(73, Ml903Battery.Percent(Reply(0x49)));
        Assert.Null(Ml903Battery.Percent(Reply(0x49, length: 65)));
        Assert.Null(Ml903Battery.Percent(Reply(0x49, marker: 0x24)));
        Assert.Null(Ml903Battery.Percent(Reply(101)));
    }

    [Fact]
    public void Read_SendsA002()
    {
        var (battery, sent, _) = Read(Receiver, "Thunderobot ML903", Each(r => r[0] == 0xA0 ? Reply(0x49) : null));
        Assert.Equal(new PeripheralBattery(73, null), battery);
        Assert.Equal(Hex("A0 02", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Thunderobot ML903");
}
