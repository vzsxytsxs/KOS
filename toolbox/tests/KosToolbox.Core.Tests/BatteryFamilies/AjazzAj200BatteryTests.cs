using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class AjazzAj200BatteryTests
{
    // No sample frame in the source's tests or docs: replies derived from the layout its comment gives (0B 13 len 00, [17] charging,
    // [18] level, [20] 1 = wireless link), 128 bytes.
    static byte[] Reply(byte level, byte charging, byte link, byte id = 0x0B) =>
        Hex($"{id:X2} 13 12 00 00 00 00 00 00 00 00 00 00 00 00 00 00 {charging:X2} {level:X2} 00 {link:X2}", 128);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x363C, 0xED1C, "mi_02", 0xFFA0, 0x0002, 128, 128, 0));

    [Fact]
    public void Codec_DecodesDerivedReplies()
    {
        Assert.Equal(new PeripheralBattery(57, false), AjazzAj200Battery.Decode(Reply(57, 0, 1)));
        Assert.Equal(new PeripheralBattery(57, false), AjazzAj200Battery.Decode(Reply(57, 1, 1))); // on the wireless link: never charging
        Assert.Equal(new PeripheralBattery(80, true), AjazzAj200Battery.Decode(Reply(80, 1, 0, 0x0A)));
        Assert.Null(AjazzAj200Battery.Decode(Reply(0, 0, 1)));
        Assert.Null(AjazzAj200Battery.Decode(Reply(101, 0, 1)));
        var bad = Reply(57, 0, 1);
        bad[3] = 1; // status not OK
        Assert.Null(AjazzAj200Battery.Decode(bad));
        bad = Reply(57, 0, 1);
        bad[2] = 17; // too short a payload
        Assert.Null(AjazzAj200Battery.Decode(bad));
    }

    [Fact]
    public void Read_SendsTheIdentityQuery()
    {
        var (battery, sent, _) = Read(Receiver, "AJAZZ AJ200", Each(_ => Reply(66, 0, 1)));
        Assert.Equal(new PeripheralBattery(66, false), battery);
        Assert.Equal(Hex("0B 13 00", 128), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "AJAZZ AJ200");
}
