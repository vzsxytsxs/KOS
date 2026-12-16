using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class GloriousBatteryTests
{
    // Wireless Battery has no test for glorious.cpp: these replies are built from its layout comment (DERIVED): [1] status, [4] 02,
    // [6] 83, [7] charging, [8] percent; feature report 0, 65 bytes.
    static byte[] Reply(string status, byte charging, byte percent) => Hex($"00 {status} 00 00 02 00 83 {charging:X2} {percent:X2}", 65);

    static readonly byte[] Query = Hex("00 00 00 02 02 00 83", 65);

    static readonly Peripherals.Hid.HidDevice ModelO2 = Device(Col(0x258A, 0x2033, "mi_01", 0xFF00, 0x0001, 0, 0, 65));

    static (PeripheralBattery? Battery, List<byte[]> Sent, long Ms) ReadWith(Peripherals.Hid.HidDevice d, string model, params byte[][] replies)
    {
        var queue = new Queue<byte[]>(replies);
        return Read(d, model, Each(r => r.SequenceEqual(Query) && queue.Count > 0 ? queue.Dequeue() : null));
    }

    [Fact]
    public void Read_SendsTheStatusQuery_AndDecodesTheLayoutSamples()
    {
        var (battery, sent, ms) = ReadWith(ModelO2, "Glorious Model O 2 Wireless", Reply("A1", 0, 0x5A));
        Assert.Equal(new PeripheralBattery(90, false), battery);
        Assert.Equal(Query, Assert.Single(sent));
        Assert.Equal(50, ms); // Glorious' reply delay
        Assert.Equal(new PeripheralBattery(55, true), ReadWith(ModelO2, "Glorious Model O 2 Wireless", Reply("A1", 1, 0x37)).Battery);
        Assert.Equal(new PeripheralBattery(1, false), ReadWith(ModelO2, "Glorious Model O 2 Wireless", Reply("A1", 0, 0)).Battery); // raw 0 shows 1
        Assert.True(ReadWith(ModelO2, "Glorious Model O 2 Wireless", Reply("A4", 0, 0x5A)).Battery!.Asleep);
    }

    [Fact]
    public void Read_Waking_AsksOnceMore()
    {
        var (battery, sent, ms) = ReadWith(ModelO2, "Glorious Model O 2 Wireless", Reply("A0", 0, 0), Reply("A1", 0, 0x40));
        Assert.Equal(new PeripheralBattery(64, false), battery);
        Assert.Equal(2, sent.Count);
        Assert.Equal(50 + GloriousBattery.WakeRetryMs + 50, ms);
    }

    [Fact]
    public void Read_OnTheCable_IsCharging()
    {
        var cable = Device(Col(0x258A, 0x201A, "mi_01", 0xFF00, 0x0001, 0, 0, 65));
        Assert.Equal(new PeripheralBattery(80, true), ReadWith(cable, "Glorious Model D 2 PRO", Reply("A1", 0, 80)).Battery);
    }

    [Fact]
    public void Read_GWolvesXvi_TakesItsName()
    {
        var htx = Device(Col(0x33E4, 0x5717, "mi_01", 0xFF00, 0x0001, 0, 0, 65));
        Assert.Equal(new PeripheralBattery(42, false), ReadWith(htx, "G-Wolves HTX", Reply("A1", 0, 42)).Battery);
    }

    [Fact]
    public void WlMouse_OnlyItsYingCollection()
    {
        var ying = Device(Col(0x36A7, 0xA874, "mi_02", 0xFFFF, 0x0000, 0, 0, 65));
        Assert.Equal(new PeripheralBattery(70, false), ReadWith(ying, "WLMouse YING", Reply("A1", 0, 70)).Battery);
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x36A7, 0xA874, "mi_02", 0xFF00, 0x0001, 0, 0, 65))) is VendorBatteryDriver);
    }

    [Fact]
    public void NotThisProtocol_GivesNothing() =>
        Assert.Null(ReadWith(ModelO2, "Glorious Model O 2 Wireless", Hex("00 A1 00 00 02 00 84 00 5A", 65)).Battery);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(ModelO2, "Glorious Model O 2 Wireless");
}
