using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class PulsarB4BatteryTests
{
    // Payloads from Wireless Battery's tests/pulsar_driver_test.cpp, with KOS's id 0 in front, 65 bytes.
    static byte[] Reply(string payload) => Hex("00 " + payload, 65);

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x3710, 0x5405, "mi_01", 0x0001, 0x0000, 65, 65, 0));

    [Theory]
    [InlineData("B4 64 12 34 84 40 00", 100, false)]
    [InlineData("B4 64 12 34 84 40 01", 100, true)]
    [InlineData("B4 5C 12 34 82 40 01", 92, true)]
    [InlineData("B4 64 12 34 85 40 00", 100, false)]
    [InlineData("B4 5B 12 34 81 40 01", 91, true)]
    [InlineData("B4 2C 12 34 73 40 00", 44, false)]
    [InlineData("B4 00 12 34 84 40 00", 0, false)]
    public void Codec_DecodesTheSourceSamples(string payload, int percent, bool charging) =>
        Assert.Equal(new PeripheralBattery(percent, charging), PulsarB4Battery.Decode(Reply(payload)));

    [Fact]
    public void Codec_RejectsTheSourceRejects()
    {
        Assert.Null(PulsarB4Battery.Decode(Reply("B4 65 00 00 84 40 00"))); // 101 %
        Assert.Null(PulsarB4Battery.Decode(Reply("B4 28 00 00 00 00 00"))); // [5] isn't 40
        Assert.Null(PulsarB4Battery.Decode(Reply("BB 00")));
    }

    [Fact]
    public void Read_SkipsOtherReports_AndSendsTheStatusRequest()
    {
        var (battery, sent, _) = Read(Dongle, "Pulsar wireless mouse", _ => new[] { Reply("BB 00"), Reply("B4 5C 12 34 82 40 01") });
        Assert.Equal(new PeripheralBattery(92, true), battery);
        Assert.Equal(Hex("00 B4", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "Pulsar wireless mouse");
        Silent(Device(Col(0x3710, 0x7401, "mi_01", 0x0001, 0x0000, 65, 65, 0)), "Pulsar ZYWOO The Chosen X");
    }
}
