using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class ArbiterBatteryTests
{
    // Replies as Wireless Battery's tests/arbiter_driver_test.cpp builds them: 00 status 00 02 02 00 83 charging level, 65 bytes.
    static byte[] Reply(byte status, byte charging, byte level) => Hex($"00 {status:X2} 00 02 02 00 83 {charging:X2} {level:X2}", 65);

    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x373E, 0x0066, "mi_01", 0xFFFF, 0x0000, 0, 0, 65));
    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x373E, 0x0067, "mi_01", 0xFFFF, 0x0000, 0, 0, 65));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(84, false), ArbiterBattery.Decode(Reply(0xA1, 0, 84), false));
        Assert.Equal(new PeripheralBattery(95, true), ArbiterBattery.Decode(Reply(0xA1, 1, 95), false));
        Assert.Equal(new PeripheralBattery(62, true), ArbiterBattery.Decode(Reply(0xA1, 1, 62), true));
        Assert.Equal(new PeripheralBattery(70, false), ArbiterBattery.Decode(Reply(0xA2, 0, 70), true));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), ArbiterBattery.Decode(Reply(0xA0, 0, 0), true));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), ArbiterBattery.Decode(Reply(0xA1, 0, 0), true)); // receiver without its mouse
        Assert.Equal(new PeripheralBattery(0, false), ArbiterBattery.Decode(Reply(0xA1, 0, 0), false)); // a cable shows 0 %
        Assert.Null(ArbiterBattery.Decode(Hex("00 00 00 02 02 00 83", 65), true)); // the request's echo, no status
        Assert.Null(ArbiterBattery.Decode(Reply(0xA1, 0, 101), false));
        // The source also takes the frame without its report id (status first); Windows always puts the id at [0], so KOS doesn't.
        Assert.Null(ArbiterBattery.Decode(Hex("A1 00 02 02 00 83 00 54", 65), false));
    }

    [Fact]
    public void Read_SendsTheDriverCoreQuery()
    {
        var (battery, sent, _) = Read(Receiver, "Arbiter Studio Akitsu Medium", Each(_ => Reply(0xA1, 1, 95)));
        Assert.Equal(new PeripheralBattery(95, true), battery);
        Assert.Equal(Hex("00 00 00 02 02 00 83", 65), Assert.Single(sent));
    }

    [Fact]
    public void Read_AsksTwice_ThreeReadsEach()
    {
        var (battery, sent, ms) = Read(Cable, "Arbiter Studio Akitsu Medium", _ => Array.Empty<byte[]>());
        Assert.Null(battery);
        Assert.Equal(2, sent.Count);
        Assert.Equal(2 * (100 + 60 + 60), ms);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Cable, "Arbiter Studio Akitsu Medium");
        Silent(Receiver, "Arbiter Studio Akitsu Medium");
    }
}
