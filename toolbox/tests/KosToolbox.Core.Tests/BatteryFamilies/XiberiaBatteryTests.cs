using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class XiberiaBatteryTests
{
    // Replies from Wireless Battery's tests/headset_chips_test.cpp (64-byte report 55).
    static readonly byte[] BatteryQuery = Hex("55 65 00 00", 64), StatusQuery = Hex("55 10 01", 64);

    static readonly Peripherals.Hid.HidDevice T7 = Device(Col(0x36F9, 0xF008, "mi_03", 0xFF90, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(75, null), XiberiaBattery.DecodeBattery(Hex("55 65 00 4B", 64)));
        Assert.Null(XiberiaBattery.DecodeBattery(Hex("55 65 00 00", 64))); // the request read back
        Assert.Null(XiberiaBattery.DecodeBattery(Hex("55 65 00 65", 64)));
        Assert.Null(XiberiaBattery.DecodeBattery(Hex("55 65 00 FF", 64)));
        Assert.Null(XiberiaBattery.DecodeBattery(Hex("55 65 00 4B", 63))); // not 64 bytes
        Assert.Equal(new PeripheralBattery(55, null), XiberiaBattery.DecodeStatus(Hex("55 10 01 00 01 00 00 37", 64)));
        Assert.Equal(new PeripheralBattery(80, null), XiberiaBattery.DecodeStatus(Hex("55 10 01 00 01 00 00 D0", 64))); // bit 7 masked
        Assert.Null(XiberiaBattery.DecodeStatus(Hex("55 10 01 00 00 00 00 37", 64))); // offline
        Assert.Null(XiberiaBattery.DecodeStatus(Hex("55 10 01 00 02 00 00 37", 64))); // wired
        Assert.Null(XiberiaBattery.DecodeStatus(Hex("55 10 01 00 01 00 00 7F", 64))); // 127
    }

    [Fact]
    public void Read_TriesTheBatteryQueryFirst()
    {
        var (battery, sent, _) = Read(T7, "XIBERIA T7", Each(r => r.SequenceEqual(BatteryQuery) ? Hex("55 65 00 4B", 64) : null));
        Assert.Equal(new PeripheralBattery(75, null), battery);
        Assert.Equal(BatteryQuery, Assert.Single(sent));
    }

    [Fact]
    public void Read_FallsBackToTheStatusRead()
    {
        var t10 = Device(Col(0x36F9, 0xF001, "mi_03", 0xFF90, 0x0001, 64, 64, 0));
        var (battery, sent, _) = Read(t10, "XIBERIA T10",
            Each(r => r.SequenceEqual(BatteryQuery) ? Hex("55 65 00 00", 64) : r.SequenceEqual(StatusQuery) ? Hex("55 10 01 00 01 00 00 37", 64) : null));
        Assert.Equal(new PeripheralBattery(55, null), battery);
        Assert.Equal(new[] { BatteryQuery, StatusQuery }, sent);
    }

    [Fact]
    public void TheUpdateChannel_IsNotClaimed() =>
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x36F9, 0xF002, "mi_03", 0xFF82, 0x0001, 64, 64, 0))) is VendorBatteryDriver);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(T7, "XIBERIA T7");
}
