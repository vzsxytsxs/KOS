using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RoyalKludgeBatteryTests
{
    // No test frames in the source: derived from royal_kludge.cpp's documented reply (01 01 02, access_res bit 4, mV, percent LE,
    // temperature, USB plugged), id 0 in front.
    static byte[] Reply(byte access, byte percent, byte plugged) => Hex($"00 01 01 02 {access:X2} 6E 0F {percent:X2} 00 19 00 {plugged:X2}", 65);

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x2E3C, 0x00A6, "mi_01", 0xFF00, 0x0001, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x2E3C, 0x00A5, "mi_01", 0xFFF2, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheDerivedFrames()
    {
        Assert.Equal(new PeripheralBattery(75, false), RoyalKludgeBattery.Decode(Reply(0x11, 75, 0), cable: false));
        Assert.Equal(new PeripheralBattery(75, true), RoyalKludgeBattery.Decode(Reply(0x11, 75, 1), cable: false));
        Assert.Equal(new PeripheralBattery(75, true), RoyalKludgeBattery.Decode(Reply(0x11, 75, 0), cable: true));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), RoyalKludgeBattery.Decode(Reply(0x01, 0, 0), cable: false));
        Assert.Null(RoyalKludgeBattery.Decode(Reply(0x11, 101, 0), cable: false));
        Assert.True(RoyalKludgeBattery.IsBattery(Hex("00 21 F1 02 10", 65))); // only the low bits of [1] and [2] count
        Assert.False(RoyalKludgeBattery.IsBattery(Hex("00 01 01 03 10", 65)));
    }

    [Fact]
    public void Read_SendsTheGetBattery()
    {
        var (battery, sent, _) = Read(Dongle, "Royal Kludge MG6 Pro", _ => new[] { Hex("00 05 01", 65), Reply(0x11, 75, 0) });
        Assert.Equal(new PeripheralBattery(75, false), battery);
        Assert.Equal(Hex("00 01 01 02 01", 65), Assert.Single(sent));
    }

    [Fact]
    public void Read_AnAsleepMouse_IsAskedTwice()
    {
        var (battery, sent, _) = Read(Dongle, "Royal Kludge MG6 Pro", Each(_ => Reply(0x01, 0, 0)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "Royal Kludge MG6 Pro");
        Silent(Cable, "Royal Kludge MG6 Pro");
    }

    [Fact]
    public void EachIdReadsItsOwnPage() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x2E3C, 0x00A5, "mi_01", 0xFF00, 0x0001, 65, 65, 0))));
}
