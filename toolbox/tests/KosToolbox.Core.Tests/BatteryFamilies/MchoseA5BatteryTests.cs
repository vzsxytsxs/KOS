using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseA5BatteryTests
{
    // No sample in the source's tests: replies derived from the documented DriverCore layout (feature report 0, 65 bytes).
    static readonly HidDevice Receiver = Device(Col(0x2023, 0xF013, "mi_02", 0xFFFF, 0x0001, 0, 0, 65));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.Equal(new PeripheralBattery(95, false), MchoseA5Battery.Decode(Hex("00 A1 00 02 02 00 83 00 5F", 65)));
        Assert.Equal(new PeripheralBattery(100, true), MchoseA5Battery.Decode(Hex("00 A1 00 02 02 00 83 02 C8", 65))); // > 100 clamped, charging ≠ 0
        Assert.Null(MchoseA5Battery.Decode(Hex("00 A1 00 02 02 00 83 00 FF", 65))); // FF: no level
        Assert.Null(MchoseA5Battery.Decode(Hex("00 A1 00 02 02 01 83 00 5F", 65))); // page ≠ 0
        Assert.Null(MchoseA5Battery.Decode(Hex("00 A1 00 02 02 00 82 00 5F", 65)));
        Assert.Null(MchoseA5Battery.Decode(Hex("00 A0 00 02 02 00 83 00 5F", 65)));
    }

    [Fact]
    public void Read_SendsTheStatusQuery_AndDecodes()
    {
        var (battery, sent, _) = Read(Receiver, "MCHOSE A5 Pro / Pro Max", Each(_ => Hex("00 A1 00 02 02 00 83 01 40", 65)));
        Assert.Equal(new PeripheralBattery(64, true), battery);
        Assert.Equal(Hex("00 00 00 02 02 00 83", 65), Assert.Single(sent));
    }

    [Fact]
    public void Read_AsksAgainBeforeTheFourthGet()
    {
        var asks = 0;
        var (battery, sent, _) = Read(Receiver, "MCHOSE A5 Pro / Pro Max", Each(_ => ++asks == 2 ? Hex("00 A1 00 02 02 00 83 00 21", 65) : null));
        Assert.Equal(new PeripheralBattery(33, false), battery);
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "MCHOSE A5 Pro / Pro Max");
}
