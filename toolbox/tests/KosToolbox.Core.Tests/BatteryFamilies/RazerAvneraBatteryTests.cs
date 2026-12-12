using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RazerAvneraBatteryTests
{
    // The source has no test frames for this family: these are derived from razer_headset.cpp's documented layout (fresh header,
    // [11] power state, [12..13] millivolts big-endian, [14] percent) and its stale header.
    static byte[] Fresh(byte power, int millivolts, byte percent) =>
        Hex($"FF 0F 05 FE 12 04 1F 08 05 00 00 {power:X2} {millivolts >> 8:X2} {millivolts & 0xFF:X2} {percent:X2}", 64);

    static readonly byte[] Stale = Hex("FF 01 00 FE 12 04 1F 08 05", 64);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x1532, 0x0536, "mi_03", 0xFF00, 0x0001, 0, 0, 64));

    [Fact]
    public void Codec_DecodesTheDerivedFrames()
    {
        Assert.Equal(new PeripheralBattery(87, false), RazerAvneraBattery.Decode(Fresh(0x01, 3950, 87)));
        Assert.Equal(new PeripheralBattery(null, true), RazerAvneraBattery.Decode(Fresh(0x09, 3950, 80))); // charging: level not trusted
        Assert.Equal(new PeripheralBattery(100, true), RazerAvneraBattery.Decode(Fresh(0x06, 4180, 100))); // charged
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), RazerAvneraBattery.Decode(Fresh(0x01, 0, 0))); // 0 mV: headset off
        Assert.Null(RazerAvneraBattery.Decode(Fresh(0x01, 3950, 101)));
        Assert.Null(RazerAvneraBattery.Decode(Stale));
        Assert.True(RazerAvneraBattery.IsStale(Stale));
    }

    [Fact]
    public void Read_SendsTheStatusRequest_AndWaitsPastAStaleAnswer()
    {
        var (battery, sent, _) = Read(Receiver, "Razer Barracuda X (2021)", _ => new[] { Stale, Stale, Fresh(0x01, 3950, 87) });
        Assert.Equal(new PeripheralBattery(87, false), battery);
        Assert.Equal(Hex("FF 0A 00 FD 04 12 F1 02 05", 64), Assert.Single(sent));
    }

    [Fact]
    public void Read_StaleOnTheLastRead_IsOffline()
    {
        var (battery, _, _) = Read(Receiver, "Razer Barracuda X (2021)", _ => Enumerable.Repeat(Stale, 5));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "Razer Barracuda X (2021)");
        Silent(Device(Col(0x1532, 0x051C, "mi_05", 0xFF00, 0x0001, 0, 0, 64)), "Razer Nari");
    }

    [Fact]
    public void TheNari_IsReadOnInterface5Only() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1532, 0x051C, "mi_03", 0xFF00, 0x0001, 0, 0, 64))));
}
