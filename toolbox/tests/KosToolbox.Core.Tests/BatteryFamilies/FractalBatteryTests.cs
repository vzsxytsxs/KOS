using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class FractalBatteryTests
{
    // Wireless Battery has no test for fractal.cpp: replies built from its layout comment (DERIVED). Dongle 02 11 21 .. [4] = 1 linked;
    // headset 02 F1 21 .. [15] percent, [23] = 1 on the cable. 64-byte input report 02.
    static readonly byte[] DongleQuery = Hex("02 11 21", 64), HeadsetQuery = Hex("02 F1 21", 64);
    static readonly byte[] Linked = Hex("02 11 21 00 01", 64), NotLinked = Hex("02 11 21 00 00", 64);

    static byte[] Headset(byte percent, byte cable)
    {
        var r = Hex("02 F1 21", 64);
        r[15] = percent;
        r[23] = cable;
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x36BC, 0x0001, "mi_03", 0xFF00, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x36BC, 0x2001, "mi_03", 0xFF00, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.True(FractalBattery.Answers(Linked, FractalBattery.Dongle));
        Assert.True(FractalBattery.Linked(Linked));
        Assert.False(FractalBattery.Linked(NotLinked));
        Assert.False(FractalBattery.Answers(Linked, FractalBattery.Headset));
        Assert.False(FractalBattery.Answers(Hex("02 11 21 00 01", 23), FractalBattery.Dongle)); // shorter than 24 bytes
        Assert.Equal(new PeripheralBattery(80, true), FractalBattery.DecodeHeadset(Headset(80, 1)));
        Assert.Equal(new PeripheralBattery(55, false), FractalBattery.DecodeHeadset(Headset(55, 0)));
        Assert.Null(FractalBattery.DecodeHeadset(Headset(101, 0)));
    }

    [Fact]
    public void Read_Dongle_AsksTheDongleThenTheHeadset()
    {
        var (battery, sent, _) = Read(Dongle, "Fractal Design Scape",
            Each(r => r.SequenceEqual(DongleQuery) ? Linked : r.SequenceEqual(HeadsetQuery) ? Headset(62, 0) : null));
        Assert.Equal(new PeripheralBattery(62, false), battery);
        Assert.Equal(new[] { DongleQuery, HeadsetQuery }, sent);
    }

    [Fact]
    public void Read_HeadsetNotLinked_IsAsleep()
    {
        var (battery, sent, _) = Read(Dongle, "Fractal Design Scape", Each(r => r.SequenceEqual(DongleQuery) ? NotLinked : null));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent);
    }

    [Fact]
    public void Read_Cable_AsksTheHeadsetOnly()
    {
        var (battery, sent, _) = Read(Cable, "Fractal Design Scape", Each(r => r.SequenceEqual(HeadsetQuery) ? Headset(80, 1) : null));
        Assert.Equal(new PeripheralBattery(80, true), battery);
        Assert.Equal(HeadsetQuery, Assert.Single(sent));
    }

    [Fact]
    public void Read_SilentHeadsetBehindTheDongle_StaysInTheBudget()
    {
        var (battery, _, ms) = Read(Dongle, "Fractal Design Scape", Each(r => r.SequenceEqual(DongleQuery) ? Linked : null));
        Assert.Null(battery);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "Fractal Design Scape");
        Silent(Cable, "Fractal Design Scape");
    }
}
