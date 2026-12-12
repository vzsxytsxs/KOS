using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RogBatteryTests
{
    static readonly Peripherals.Hid.HidDevice AzothWired = Device(Col(0x0B05, 0x1A85, "mi_01", 0xFF00, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice AimpointChannel = Device(Col(0x0B05, 0x1A72, "mi_02&col03", 0xFF00, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice AimpointDirect = Device(Col(0x0B05, 0x1A72, "mi_00", 0xFF00, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        // tests/rog_omni_driver_test.cpp (id first, 64 bytes): keyboard [6] = 0x51 -> 81 %, mouse [5] = 0x0C -> 12 %, FF AA = no answer.
        var keyboard = Hex("02 12 01 00 00 00 51", 64);
        Assert.True(RogBattery.Answers(keyboard, keyboard: true));
        Assert.Equal(new PeripheralBattery(81, false), RogBattery.DecodeKeyboard(keyboard, 6));
        var mouse = Hex("03 12 07 00 00 0C", 64);
        Assert.True(RogBattery.Answers(mouse, keyboard: false));
        Assert.Equal(new PeripheralBattery(12, false), RogBattery.DecodeMouse(mouse, 5, 1));
        Assert.True(RogBattery.NoAnswer(Hex("02 FF AA", 64)));
        Assert.Equal(new byte[] { 0x12, 0x01 }, RogBattery.Request(keyboard: true));
        Assert.Equal(new byte[] { 0x12, 0x07 }, RogBattery.Request(keyboard: false));
        // Derived from rog.cpp's layout: charging bytes, the Falchion's offset 11, the older 0-4 gauge (x 25), 0 = not available.
        Assert.Equal(new PeripheralBattery(81, true), RogBattery.DecodeKeyboard(Hex("00 12 01 00 00 00 51 00 00 01", 64), 6));
        Assert.Equal(new PeripheralBattery(64, false), RogBattery.DecodeKeyboard(Hex("00 12 01 00 00 00 00 00 00 00 00 40", 64), 11));
        Assert.Equal(new PeripheralBattery(100, true), RogBattery.DecodeMouse(Hex("00 12 07 00 00 04 00 00 00 00 01", 64), 5, 25));
        Assert.Null(RogBattery.DecodeMouse(Hex("00 12 07 00 00 00", 64), 5, 1));
        Assert.Null(RogBattery.DecodeMouse(Hex("00 12 07 00 00 05", 64), 5, 25)); // 125
        Assert.False(RogBattery.Answers(Hex("00 12 07", 11), keyboard: false)); // too short
    }

    [Fact]
    public void Read_AWiredKeyboard_SendsUnnumbered12_01()
    {
        var (battery, sent, _) = Read(AzothWired, "ROG Azoth", _ => new[] { Hex("00 33", 64), Hex("00 12 01 00 00 00 51 00 00 01", 64) });
        Assert.Equal(new PeripheralBattery(81, true), battery);
        Assert.Equal(Hex("00 12 01", 64), Assert.Single(sent));
    }

    [Fact]
    public void Read_AReceiverChannel_SendsItsReportId()
    {
        var (battery, sent, _) = Read(AimpointChannel, "ROG Gladius III Aimpoint", _ => new[] { Hex("03 12 07 00 00 0C", 64) });
        Assert.Equal(new PeripheralBattery(12, false), battery);
        Assert.Equal(Hex("03 12 07", 64), Assert.Single(sent));
    }

    [Fact]
    public void NoAnswer_IsAsleepOnlyOnADirectCollection()
    {
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Read(AimpointDirect, "ROG Gladius III Aimpoint", _ => new[] { Hex("00 FF AA", 64) }).Battery);
        Assert.Null(Read(AimpointChannel, "ROG Gladius III Aimpoint", _ => new[] { Hex("03 FF AA", 64) }).Battery); // also "nothing paired"
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(AzothWired, "ROG Azoth");
        Silent(AimpointChannel, "ROG Gladius III Aimpoint");
    }

    [Fact]
    public void ASharedPid_TakesTheChannelRowFirst_ThenThePlainOne()
    {
        // 1A72 (and 1A85, 1A94, 1A68) have a receiver-channel row and a plain row: the channel's report id shows which one was read.
        var both = Device(Col(0x0B05, 0x1A72, "mi_00", 0xFF00, 0x0001, 64, 64, 0), Col(0x0B05, 0x1A72, "mi_02&col03", 0xFF00, 0x0001, 64, 64, 0));
        Assert.Equal((byte)0x03, Assert.Single(Read(both, "ROG Gladius III Aimpoint", _ => Array.Empty<byte[]>()).Sent)[0]);
        Assert.Equal((byte)0x00, Assert.Single(Read(AimpointDirect, "ROG Gladius III Aimpoint", _ => Array.Empty<byte[]>()).Sent)[0]);
        Assert.Equal((byte)0x02, Assert.Single(Read(Device(Col(0x0B05, 0x1A85, "mi_02&col02", 0xFF00, 0x0001, 64, 64, 0)), "ROG Azoth",
            _ => Array.Empty<byte[]>()).Sent)[0]);
        // A collection matching neither row (interface 2 without col02, below the vendor pages, short reports) is refused.
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0B05, 0x1A85, "mi_02&col01", 0xFF00, 0x0001, 64, 64, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0B05, 0x1A94, "mi_00", 0x000C, 0x0001, 64, 64, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0B05, 0x1A68, "mi_00", 0xFF00, 0x0001, 8, 8, 0))));
    }
}
