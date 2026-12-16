using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class AstroBatteryTests
{
    // Replies as Wireless Battery's tests/astro_driver_test.cpp builds them: 02 0C 06 00 06 0C level 64 dock, padded to 64.
    static byte[] Reply(byte level, byte dock = 0) => Hex($"02 0C 06 00 06 0C {level:X2} 64 {dock:X2}", 64);

    static readonly Peripherals.Hid.HidDevice A50X = Device(Col(0x046D, 0x0B0B, "mi_08", 0xFF32, 0x0074, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(99, false), AstroBattery.Decode(Reply(99)));
        Assert.Equal(new PeripheralBattery(0, true), AstroBattery.Decode(Reply(0, 1)));
        var push = Reply(100);
        push[5] = 0;
        Assert.True(AstroBattery.IsBattery(push));
        Assert.Equal(new PeripheralBattery(100, false), AstroBattery.Decode(push));
        var unrelated = Reply(50);
        unrelated[4] = 8;
        Assert.False(AstroBattery.IsBattery(unrelated));
        for (var field = 0; field <= 6; field++)
        {
            var bad = Reply(50);
            bad[field] = 0xFF;
            Assert.False(AstroBattery.IsBattery(bad));
        }
        Assert.False(AstroBattery.IsBattery(Hex("02 0C 06 00 06 0C 32"))); // truncated
    }

    [Fact]
    public void Read_SendsTheBatteryRequest_AndSkipsEvents()
    {
        var unrelated = Reply(50);
        unrelated[4] = 8;
        var (battery, sent, _) = Read(A50X, "ASTRO A50 X", _ => new[] { unrelated, Reply(60) });
        Assert.Equal(new PeripheralBattery(60, false), battery);
        Assert.Equal(Hex("02 0C 03 00 06 0C", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(A50X, "ASTRO A50 X");
}
