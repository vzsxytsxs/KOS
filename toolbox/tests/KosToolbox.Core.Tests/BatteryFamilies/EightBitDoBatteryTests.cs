using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class EightBitDoBatteryTests
{
    // Frames of Wireless Battery's tests/eightbitdo_keyboard_driver_test.cpp (numbered report 02, same offsets), padded to 64 bytes.
    static byte[] Info(byte percent) => Hex($"02 04 03 0A 06 00 00 00 00 00 {percent:X2} 6B 00 00 00 02", 64);
    static readonly byte[] Stream = Hex("02 04 03 09 10", 64);
    static readonly byte[] NotAvailable = Hex("02 04 C0", 64);

    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x2DC8, 0x2028, "mi_02", 0xFFA0, 0x0001, 64, 64, 0), Col(0x2DC8, 0x2028, "mi_00", 0x0001, 0x0006, 8, 1, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.True(EightBitDoBattery.IsAnswer(Info(96)));
        Assert.Equal(new PeripheralBattery(96, true), EightBitDoBattery.Decode(Info(96)));
        Assert.Equal(new PeripheralBattery(100, true), EightBitDoBattery.Decode(Info(100))); // full on the cable
        Assert.False(EightBitDoBattery.IsAnswer(Stream));
        Assert.True(EightBitDoBattery.IsAnswer(NotAvailable));
        Assert.Null(EightBitDoBattery.Decode(NotAvailable));
        Assert.Null(EightBitDoBattery.Decode(Info(101)));
    }

    [Fact]
    public void Read_SendsOnly810A_AndSkipsTheStream()
    {
        var (battery, sent, _) = Read(Cable, "8BitDo Retro 87 Keyboard", _ => new[] { Stream, Info(64) });
        Assert.Equal(new PeripheralBattery(64, true), battery);
        Assert.Equal(Hex("81 04 0A", 64), Assert.Single(sent));
    }

    [Fact]
    public void TheSharedReceiverId_IsNotClaimed()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x2DC8, 0x202E, "mi_02", 0xFFA0, 0x0001, 64, 64, 0))) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Cable, "8BitDo Retro 87 Keyboard");
}
