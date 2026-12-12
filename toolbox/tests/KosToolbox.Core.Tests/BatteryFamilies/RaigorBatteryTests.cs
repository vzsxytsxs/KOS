using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RaigorBatteryTests
{
    // Frames from Wireless Battery's tests/raigor_driver_test.cpp (report id first, 8 bytes).
    static byte[] Page(byte level) => new byte[] { 0xB5, 0x05, 0x94, 0x04, 0x35, 0x09, level, 0x38 };

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x1EA7, 0x0066, "mi_01", 0xFFB5, 0x0001, 8, 8, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(64, RaigorBattery.Percent(Hex("B5 05 94 04 35 09 40 38")));
        foreach (byte level in new byte[] { 0, 57, 64, 100 }) Assert.Equal(level, RaigorBattery.Percent(Page(level)));
        Assert.Equal(42, RaigorBattery.Percent(Hex("B5 67 01 02 03 04 09 2A")));
        Assert.Null(RaigorBattery.Percent(Hex("B5 67 01 02 03 04 09 FF")));
        for (var i = 0; i <= 3; i++) // [0], [1], [2] or [3] zeroed
        {
            var r = Page(64);
            r[i] = 0;
            Assert.Null(RaigorBattery.Percent(r));
        }
        Assert.Null(RaigorBattery.Percent(Page(101)));
        Assert.Null(RaigorBattery.Percent(new byte[] { 0xB5 }));
    }

    [Fact]
    public void Read_SkipsAShortReport_AndSendsTheStatusRequest()
    {
        var (battery, sent, _) = Read(Dongle, "Fantech Raigor wireless mouse", _ => new[] { new byte[] { 0xB5 }, Page(64) });
        Assert.Equal(new PeripheralBattery(64, null), battery);
        Assert.Equal(Hex("B5 05 00 00 00 00 00 00"), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "Fantech Raigor wireless mouse");
        Silent(Device(Col(0x32C2, 0x0064, "mi_01", 0xFFB5, 0x0001, 8, 8, 0)), "2.4G wireless mouse");
    }

    [Fact]
    public void TheReusedIds_NeedTheExactCollection()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1EA7, 0x0066, "mi_01", 0xFF00, 0x0001, 8, 8, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1EA7, 0x0064, "mi_01", 0xFFB5, 0x0001, 65, 65, 0))));
    }
}
