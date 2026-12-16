using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class PulsarSonixBatteryTests
{
    // Frames from Wireless Battery's tests/pulsar_feinmann_test.cpp (id first, 65 bytes).
    static readonly byte[] Pending = Hex("00 02 08 81 01", 65), Answer = Hex("00 01 08 81 01 00 00 4C", 65);

    static readonly Peripherals.Hid.HidDevice Feinmann = Device(Col(0x3710, 0x5404, "mi_03", 0xFFFF, 0x0001, 65, 65, 65));
    static readonly Peripherals.Hid.HidDevice X2V3 = Device(Col(0x3710, 0x3402, "mi_02", 0xFFFF, 0x0001, 0, 0, 65), Col(0x3710, 0x3402, "mi_03", 0xFFFF, 0x0001, 0, 0, 65));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)0x02, PulsarSonixBattery.Status(Pending));
        Assert.Equal(new PeripheralBattery(76, null), PulsarSonixBattery.Decode(Answer, cable: false));
        Assert.Equal(new PeripheralBattery(76, true), PulsarSonixBattery.Decode(Answer, cable: true));
        Assert.Null(PulsarSonixBattery.Decode(Pending, cable: false));
        Assert.Null(PulsarSonixBattery.Decode(Hex("00 01 08 81 01 00 00 FF", 65), cable: false)); // FF = no reading
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), PulsarSonixBattery.Decode(Hex("00 01 08 81 01", 65), cable: false)); // 0 % from a dongle
        Assert.Null(PulsarSonixBattery.Status(Hex("00 01 08 83 01 00 00 4C", 65))); // another read's echo
        var request = PulsarSonixBattery.BatteryRequest();
        Assert.Equal(Hex("00 08 81 01"), request[..4]);
        Assert.Equal((byte)0x8A, request[62]);
        Assert.Equal((byte)0x00, request[63]);
    }

    [Fact]
    public void Read_PollsPastPending_AndSendsTheBatteryReadOnce()
    {
        var (battery, sent, _) = Read(Feinmann, "Pulsar Feinmann FO1", _ => new[] { Pending, Answer });
        Assert.Equal(new PeripheralBattery(76, null), battery);
        var expected = Hex("00 00 08 81 01", 65);
        expected[63] = 0x8A;
        Assert.Equal(expected, Assert.Single(sent));
    }

    [Fact]
    public void Read_OnTheCable_IsCharging()
    {
        var (battery, _, _) = Read(X2V3, "Pulsar X2 V3", _ => new[] { Answer });
        Assert.Equal(new PeripheralBattery(76, true), battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Feinmann, "Pulsar Feinmann FO1");
        Silent(X2V3, "Pulsar X2 V3");
    }

    [Fact]
    public void Interface2_IsRefused() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x3710, 0x3406, "mi_02", 0xFFFF, 0x0001, 0, 0, 65))));
}
