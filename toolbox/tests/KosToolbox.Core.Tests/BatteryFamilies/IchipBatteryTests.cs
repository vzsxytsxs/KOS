using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class IchipBatteryTests
{
    // Replies from Wireless Battery's tests/ichip_keyboard_driver_test.cpp: 0A 05 .. [14] percent, [15] tenths of a volt; 64 bytes.
    static byte[] Reply(byte id, byte command, byte percent, byte volts, int length = 64)
    {
        var r = Hex($"{id:X2} {command:X2}", 64);
        r[14] = percent;
        r[15] = volts;
        return r[..length];
    }

    static readonly byte[] Query = Hex("0A 05", 64);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x056D, 0xC077, "mi_01", 0xFF00, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(80, null), IchipBattery.Decode(Reply(0x0A, 0x05, 0x50, 0x2A)));
        Assert.Equal(new PeripheralBattery(35, null), IchipBattery.Decode(Reply(0x0A, 0x05, 35, 0x24)));
        Assert.Null(IchipBattery.Decode(Reply(0x0A, 0x06, 0x50, 0x2A)));
        Assert.Null(IchipBattery.Decode(Reply(0x00, 0x05, 0x50, 0x2A)));
        Assert.Null(IchipBattery.Decode(Reply(0x0A, 0x05, 0x50, 0x2A, length: 15)));
        Assert.Null(IchipBattery.Decode(Reply(0x0A, 0x05, 0, 0x2A)));
    }

    [Fact]
    public void Read_SendsTheQuery_AndSkipsOtherReports()
    {
        var (battery, sent, _) = Read(Receiver, "I-CHIP wireless keyboard",
            r => r.SequenceEqual(Query) ? new[] { Reply(0x0A, 0x06, 0x50, 0x2A), Reply(0x0A, 0x05, 0x50, 0x2A) } : Array.Empty<byte[]>());
        Assert.Equal(new PeripheralBattery(80, null), battery);
        Assert.Equal(Query, Assert.Single(sent));
    }

    [Fact]
    public void AFeatureCollection_IsNotClaimed() =>
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x056D, 0xC077, "mi_01", 0xFF00, 0x0001, 64, 64, 64))) is VendorBatteryDriver);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "I-CHIP wireless keyboard");
}
