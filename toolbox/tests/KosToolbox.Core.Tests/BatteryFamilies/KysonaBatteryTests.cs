using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Odm;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class KysonaBatteryTests
{
    // Wireless Battery has no captured frame for these ids; tests/kysona_fb40_test.cpp builds its replies from the layout (levels 73 and
    // 95), and these are built the same way: 08 04 .. [6] percent [7] charging, checksum 0x55 − Σ[0..15] (computed here).
    static byte[] Reply(byte percent, byte charging)
    {
        var r = Hex($"08 04 00 00 00 00 {percent:X2} {charging:X2}", 17);
        r[16] = Report8Codec.Checksum(r.AsSpan(1, 16));
        return r;
    }

    static readonly byte[] Query = Hex("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49");

    // A VXE receiver with another 17-byte vendor collection in front of its battery channel.
    static readonly Peripherals.Hid.HidDevice VxeReceiver = Device(
        Col(0x3554, 0xF58A, "mi_01&col01", 0xFF03, 0x0002, 17, 17, 0),
        Col(0x3554, 0xF58A, "mi_01&col02", 0xFF02, 0x0002, 17, 17, 0));

    static readonly Peripherals.Hid.HidDevice Hator = Device(Col(0x379A, 0x3328, "mi_02", 0xFF01, 0x0001, 17, 17, 0));

    [Fact]
    public void Codec_DecodesTheLayoutSamples()
    {
        var r73 = Hex("08 04 00 00 00 00 49 00 00 00 00 00 00 00 00 00 00"); // 73 %, checksum 00
        Assert.True(Report8Codec.Answers(r73, Report8Codec.Battery));
        Assert.Equal(new PeripheralBattery(73, false), Report8Codec.DecodeBattery(r73));
        Assert.Equal(new PeripheralBattery(95, true), Report8Codec.DecodeBattery(Reply(95, 1)));
        var bad = Reply(95, 1);
        bad[16] ^= 0xFF; // the test's flipped checksum
        Assert.False(Report8Codec.Answers(bad, Report8Codec.Battery));
        Assert.False(Report8Codec.Answers(Hex("08 03 00 00 00 00 01 00 00 00 00 00 00 00 00 00 49"), Report8Codec.Battery)); // the online reply
        Assert.Equal(Query[1..], Report8Codec.Request(Report8Codec.Battery));
    }

    [Fact]
    public void Read_AsksTheVxeBatteryChannel_WithTheBatteryQueryOnly()
    {
        var (battery, sent, _) = Read(VxeReceiver, "VXE Dragonfly R1", Each(r => r.SequenceEqual(Query) ? Reply(73, 0) : null));
        Assert.Equal(new PeripheralBattery(73, false), battery);
        Assert.Equal(Query, Assert.Single(sent));
    }

    [Fact]
    public void Read_OtherModels_TakeTheirCompxCollection()
    {
        var (battery, sent, _) = Read(Hator, "HATOR Quasar 3 PRO", Each(r => r.SequenceEqual(Query) ? Reply(95, 1) : null));
        Assert.Equal(new PeripheralBattery(95, true), battery);
        Assert.Equal(Query, Assert.Single(sent));
    }

    [Fact]
    public void Vxe_WithoutItsBatteryChannel_IsNotClaimed()
    {
        var other = Device(Col(0x3554, 0xF58A, "mi_01&col01", 0xFF03, 0x0002, 17, 17, 0));
        Assert.False(PeripheralRegistry.Claim(other) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(VxeReceiver, "VXE Dragonfly R1");
        Silent(Hator, "HATOR Quasar 3 PRO");
    }
}
