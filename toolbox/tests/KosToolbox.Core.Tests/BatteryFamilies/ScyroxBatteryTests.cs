using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class ScyroxBatteryTests
{
    // No test frames in the source: derived from scyrox.cpp's documented profile frame (08 01, [3] ≠ 0, [4] = [5] active profile,
    // [7] DPI stages, [20] percent, [62] error flag) and stream end ([3] = 0).
    static byte[] Profile(byte index, byte active, byte percent, byte error = 0)
    {
        var r = Hex($"08 01 00 01 {index:X2} {active:X2} 00 03", 64);
        r[20] = percent;
        r[62] = error;
        return r;
    }

    static readonly byte[] End = Hex("08 01", 64), Axis = Hex("08 23 00 01", 64);
    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x395A, 0x0006, "mi_02", 0xFF00, 0x0002, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheDerivedFrames()
    {
        Assert.Equal(new PeripheralBattery(85, null), ScyroxBattery.Decode(Profile(1, 1, 85)));
        Assert.Null(ScyroxBattery.Decode(Profile(0, 1, 85))); // another profile's frame
        Assert.Null(ScyroxBattery.Decode(Profile(1, 1, 85, error: 1)));
        Assert.Null(ScyroxBattery.Decode(Profile(1, 1, 101)));
        Assert.Null(ScyroxBattery.Decode(Axis));
        Assert.True(ScyroxBattery.Ends(End));
        var request = ScyroxBattery.Request();
        Assert.Equal((byte)0x01, request[0]);
        Assert.Equal((byte)0x09, request[62]);
    }

    [Fact]
    public void Read_FindsTheActiveProfileInTheStream()
    {
        var (battery, sent, _) = Read(Receiver, "Scyrox V12M", _ => new[] { Profile(0, 1, 85), Axis, Profile(1, 1, 85), End });
        Assert.Equal(new PeripheralBattery(85, null), battery);
        var expected = Hex("08 01", 64);
        expected[63] = 0x09;
        Assert.Equal(expected, Assert.Single(sent));
    }

    [Fact]
    public void Read_TheStreamEndsWithoutAnActiveProfile() =>
        Assert.Null(Read(Receiver, "Scyrox V12M", _ => new[] { Profile(0, 1, 85), End, Profile(1, 1, 85) }).Battery);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Scyrox V12M");
}
