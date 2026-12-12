using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class IpiPiaoBatteryTests
{
    // The source has no test or captured frame for PIAO: these replies are derived from the layout piao.cpp documents
    // ([03][50][status][len][00][cmd][sub][data] and [03][50][status][len][00][sub low][data]) and its 0xE4 = 100 % + charging example.
    static readonly byte[] Linked = Hex("03 50 00 01 00 47 05 01", 64);
    static readonly byte[] Basics = Hex("03 50 00 01 00 4F 81 E4", 64);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x372E, 0x1014, "mi_01", 0xFF00, 0x0001, 0, 0, 64));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x372E, 0x1056, "mi_01", 0xFF00, 0x0001, 0, 0, 64));

    [Fact]
    public void Codec_DecodesTheDerivedFrames()
    {
        Assert.Equal(Hex("20 50 00 00 4F 81", 63), IpiPiaoBattery.Request(0x4F, 0x81));
        Assert.Equal(Hex("97 50 00 00 47 00", 63), IpiPiaoBattery.Request(0x47, 0x00));
        Assert.Equal(new byte[] { 0x01 }, IpiPiaoBattery.Data(Linked, 0x47, 0x00));
        Assert.Equal(new byte[] { 0xE4 }, IpiPiaoBattery.Data(Basics, 0x4F, 0x81));
        Assert.Equal(new byte[] { 0xE4 }, IpiPiaoBattery.Data(Hex("03 50 00 01 00 01 E4", 64), 0x4F, 0x81)); // sub's low byte echoed
        Assert.Equal(new PeripheralBattery(100, true), IpiPiaoBattery.DecodeBasics(0xE4));
        Assert.Equal(new PeripheralBattery(57, false), IpiPiaoBattery.DecodeBasics(57));
        Assert.Null(IpiPiaoBattery.DecodeBasics(0x80 | 101));
        Assert.Null(IpiPiaoBattery.Data(Hex("03 50 02 00 00 4F 81", 64), 0x4F, 0x81)); // asleep: status 2, no data
        Assert.True(IpiPiaoBattery.Asleep(Hex("03 50 02 00 00 4F 81", 64)));
        Assert.Null(IpiPiaoBattery.Data(Hex("03 50 00 00 00 4F 81 E4", 64), 0x4F, 0x81)); // length 0
        Assert.Null(IpiPiaoBattery.Data(Hex("03 50 00 01 01 4F 81 E4", 64), 0x4F, 0x81)); // [4] not 0
    }

    [Fact]
    public void Read_OnTheReceiver_AsksTheLinkThenTheBasics()
    {
        var (battery, sent, _) = Read(Receiver, "IPI PIAO wireless mouse", Each(r => r[5] == 0x47 ? Linked : Basics));
        Assert.Equal(new PeripheralBattery(100, true), battery);
        Assert.Equal(new[] { Hex("03 97 50 00 00 47 00", 64), Hex("03 20 50 00 00 4F 81", 64) }, sent);
    }

    [Fact]
    public void Read_TheReceiverSaysAsleep()
    {
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true),
            Read(Receiver, "IPI PIAO wireless mouse", Each(r => r[5] == 0x47 ? Linked : Hex("03 50 02 00 00 4F 81", 64))).Battery);
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true),
            Read(Receiver, "IPI PIAO wireless mouse", Each(_ => Hex("03 50 00 01 00 47 05 00", 64))).Battery); // link data 0
    }

    [Fact]
    public void Read_OnTheCable_SkipsTheLink()
    {
        var (battery, sent, _) = Read(Cable, "IPI PIAO wireless mouse", Each(_ => Basics));
        Assert.Equal(new PeripheralBattery(100, true), battery);
        Assert.Equal(Hex("03 20 50 00 00 4F 81", 64), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "IPI PIAO wireless mouse");
        Silent(Cable, "IPI PIAO wireless mouse");
        // Linked, then a silent mouse: both queries' polls still fit.
        var (battery, sent, ms) = Read(Receiver, "IPI PIAO wireless mouse", Each(r => r[5] == 0x47 ? Linked : null));
        Assert.Null(battery);
        Assert.Equal(2, sent.Count); // the link and the basics once each: no wake poke while the mouse doesn't answer
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }
}
