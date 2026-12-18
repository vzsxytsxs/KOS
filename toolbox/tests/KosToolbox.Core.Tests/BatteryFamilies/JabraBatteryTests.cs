using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class JabraBatteryTests
{
    // Frames from Wireless Battery's tests/jabra_driver_test.cpp: 05 00 <src> <seq> <C0|len> <class> <op> payload; 64 bytes.
    static byte[] Frame(byte src, byte seq, string rest) => Hex($"05 00 {src:X2} {seq:X2} {rest}", 64);

    static readonly Peripherals.Hid.HidDevice Evolve = Device(Col(0x0B0E, 0x2548, "mi_03", 0xFF00, 0x0005, 64, 64, 0, "Jabra Evolve3 75"));
    static readonly Peripherals.Hid.HidDevice Link390 = Device(Col(0x0B0E, 0x2E51, "mi_03", 0xFF00, 0x0005, 64, 64, 0, "Jabra Link 390"));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        var cable = JabraBattery.Reply(Frame(0x08, 0x21, "C8 12 02 01 5F"), 0x08, 0x21, 0x12, 0x02)!.Value;
        Assert.False(cable.Nak);
        Assert.Equal(new PeripheralBattery(95, true), JabraBattery.Decode(cable.Payload));
        var dongle = JabraBattery.Reply(Frame(0x04, 0x22, "C8 12 02 00 3C"), 0x04, 0x22, 0x12, 0x02)!.Value;
        Assert.Equal(new PeripheralBattery(60, false), JabraBattery.Decode(dongle.Payload));
        var offline = JabraBattery.Reply(Frame(0x04, 0x23, "C6 FE F3"), 0x04, 0x23, 0x12, 0x02)!.Value;
        Assert.True(offline.Nak);
        Assert.Equal(new byte[] { 0xF3 }, offline.Payload);
        Assert.Equal(new PeripheralBattery(null, false), JabraBattery.Decode(JabraBattery.Reply(Frame(0x04, 0x24, "C8 12 02 00 C8"), 0x04, 0x24, 0x12, 0x02)!.Value.Payload));
        Assert.Null(JabraBattery.Reply(Frame(0x08, 0x21, "C8 12 02 01 5F"), 0x08, 0x22, 0x12, 0x02)); // another request's sequence
        Assert.Null(JabraBattery.Reply(Frame(0x08, 0x21, "C8 02 00 01 5F"), 0x08, 0x21, 0x12, 0x02)); // the name reply
        Assert.Equal(new byte[] { 0x08, 0x00, 0x21, 0x46, 0x12, 0x02 }, JabraBattery.Request(0x08, 0x21, 0x12, 0x02));
    }

    [Fact]
    public void Read_Cable_AsksTheHeadsetAt08()
    {
        var (battery, sent, _) = Read(Evolve, "Jabra Evolve3 75", Each(r => r[1] == 0x08 ? Frame(0x08, r[3], "C8 12 02 01 5F") : null));
        Assert.Equal(new PeripheralBattery(95, true), battery);
        var s = Assert.Single(sent);
        Assert.Equal(Hex($"05 08 00 {s[3]:X2} 46 12 02", 64), s);
    }

    [Fact]
    public void Read_Dongle_AsksAt04First_AndANakMeansTheHeadsetIsOff()
    {
        var (battery, sent, _) = Read(Link390, "Jabra Link 390 headset", Each(r => r[1] == 0x04 ? Frame(0x04, r[3], "C8 12 02 00 3C") : null));
        Assert.Equal(new PeripheralBattery(60, false), battery);
        Assert.Equal((byte)0x04, Assert.Single(sent)[1]);
        (battery, sent, _) = Read(Link390, "Jabra Link 390 headset", Each(r => r[1] == 0x04 ? Frame(0x04, r[3], "C6 FE F3") : null));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent);
    }

    [Fact]
    public void Read_OtherNaks_MeanNoHeadsetThere()
    {
        var (battery, sent, _) = Read(Evolve, "Jabra Evolve3 75", Each(r => Frame(r[1], r[3], "C6 FE F5")));
        Assert.Null(battery);
        Assert.Equal(new byte[] { 0x08, 0x04 }, sent.Select(s => s[1]));
    }

    [Fact]
    public void TheOlderGnpCollection_IsNotClaimed() =>
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x0B0E, 0x2548, "mi_03", 0xFF00, 0x0001, 64, 64, 0))) is VendorBatteryDriver);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Evolve, "Jabra Evolve3 75");
        Silent(Link390, "Jabra Link 390 headset");
    }
}
