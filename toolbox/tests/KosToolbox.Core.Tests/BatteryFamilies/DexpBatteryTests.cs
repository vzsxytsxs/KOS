using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class DexpBatteryTests
{
    // The capture in Wireless Battery's src/drivers/dexp.cpp header: 0E 20 03 15 45 00 1C 48 [b8 level] [b9 link], 32 bytes.
    static byte[] Reply(byte b8, byte b9) => Hex($"0E 20 03 15 45 00 1C 48 {b8:X2} {b9:X2}", 32);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x32C2, 0x0027, "mi_01", 0xFF0F, 0x0001, 32, 16, 0));

    [Fact]
    public void Codec_DecodesTheCaptureLayout()
    {
        Assert.True(DexpBattery.IsStatus(Reply(0x50, 0x80)));
        Assert.Equal(new PeripheralBattery(80, false), DexpBattery.Decode(Reply(0x50, 0x80)));
        Assert.Equal(new PeripheralBattery(80, true), DexpBattery.Decode(Reply(0xD0, 0x80)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), DexpBattery.Decode(Reply(0x50, 0x00))); // mouse not linked
        Assert.Null(DexpBattery.Decode(Reply(0x65, 0x80)));
        Assert.False(DexpBattery.IsStatus(Hex("0E 21", 32)));
    }

    [Fact]
    public void Read_SendsTheStatusRequest()
    {
        var (battery, sent, _) = Read(Receiver, "DEXP GS Flare", Each(_ => Reply(0x3C, 0x80)));
        Assert.Equal(new PeripheralBattery(60, false), battery);
        Assert.Equal(Hex("0E 20", 16), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "DEXP GS Flare");
}
