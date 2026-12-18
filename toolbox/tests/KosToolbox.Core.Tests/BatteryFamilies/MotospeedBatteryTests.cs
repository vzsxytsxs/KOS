using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MotospeedBatteryTests
{
    // No sample in the source's tests or docs: replies derived from the documented layout (input report B4, level at [20]).
    static byte[] Reply(int raw)
    {
        var r = new byte[32];
        r[0] = 0xB4;
        r[20] = (byte)raw;
        return r;
    }

    static readonly HidDevice Receiver = Device(Col(0x0BDA, 0xFFE0, "mi_04", 0xFF00, 0x0001, 32, 32, 0));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.Equal(new PeripheralBattery(80, false), MotospeedBattery.Decode(Reply(80)));
        Assert.Equal(new PeripheralBattery(64, true), MotospeedBattery.Decode(Reply(128 + 64)));
        Assert.Equal(new PeripheralBattery(100, true), MotospeedBattery.Decode(Reply(128 + 102))); // above 100 counts as 100
        Assert.False(MotospeedBattery.Answers(Hex("B5 06", 32)));
        Assert.False(MotospeedBattery.Answers(Reply(80)[..20]));
    }

    [Fact]
    public void Read_SendsB506()
    {
        var (battery, sent, _) = Read(Receiver, "Motospeed X6", Each(r => r[0] == 0xB5 ? Reply(70) : null));
        Assert.Equal(new PeripheralBattery(70, false), battery);
        Assert.Equal(Hex("B5 06", 32), Assert.Single(sent));
    }

    [Fact]
    public void OtherInterfaceOrTheCable_IsRefused()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0BDA, 0xFFE0, "mi_03", 0xFF00, 0x0001, 32, 32, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0BDA, 0xFFF1, "mi_04", 0xFF00, 0x0001, 32, 32, 0))));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Motospeed X6");
}
