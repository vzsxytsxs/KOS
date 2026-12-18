using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MaonoBatteryTests
{
    // Frames as tests/maono_driver_test.cpp's builder makes them: C4 0B 00 00 04 42 00 <lo> <hi> <checksum lo> <checksum hi>, 64 bytes.
    const string Reply64 = "C4 0B 00 00 04 42 00 40 00 AB FE";

    static readonly HidDevice Receiver = Device(Col(0x352F, 0x040E, "mi_03", 0x000C, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(64, MaonoBattery.Percent(Hex(Reply64, 64)));
        Assert.Equal(100, MaonoBattery.Percent(Hex("C4 0B 00 00 04 42 00 64 00 87 FE", 64)));
        Assert.Equal(0, MaonoBattery.Percent(Hex("C4 0B 00 00 04 42 00 00 00 EB FE", 64)));
        Assert.Equal(15, MaonoBattery.Percent(Hex("C4 0B 00 00 04 42 00 0F 00 DC FE", 64)));
        Assert.Null(MaonoBattery.Percent(Hex("C4 0B 00 00 04 43 00 40 00 AA FE", 64))); // another register (derived)
        Assert.Null(MaonoBattery.Percent(Hex("C4 0B 00 00 04 42 00 65 00 A6 FE", 64))); // 101 (derived)
        Assert.Null(MaonoBattery.Percent(Hex("C4 0B 00 00 04 42 00 40 00 AC FE", 64))); // checksum off by one (derived)
        Assert.Equal(Hex("09 00 00 04 42 00 ED FE"), MaonoBattery.Request());
    }

    [Fact]
    public void Read_SendsTheGetOnly_AndDecodes()
    {
        var (battery, sent, _) = Read(Receiver, "MAONO PD200W", Each(r => r[0] == 0xC4 && r[4] == MaonoBattery.Get ? Hex(Reply64, 64) : null));
        Assert.Equal(new PeripheralBattery(64, null), battery);
        Assert.Equal(Hex("C4 09 00 00 04 42 00 ED FE", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "MAONO PD200W");
}
