using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SinowealthBatteryTests
{
    // Replies as Wireless Battery's tests/sinowealth_receiver_test.cpp builds them: 05 cmd (link or marker) level 00 00 00 00.
    static byte[] Reply(byte command, byte third, byte level) => new byte[] { 0x05, command, third, level, 0, 0, 0, 0 };

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x258A, 0x002F, "mi_01", 0xFF00, 0x0001, 0, 0, 8));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.True(SinowealthBattery.Linked(Hex("05 80 01 5E 00 00 00 00")));
        Assert.Equal(new PeripheralBattery(94, null), SinowealthBattery.Decode(Hex("05 90 11 5E 00 00 00 00")));
        foreach (byte level in new byte[] { 0, 94, 100 })
            Assert.Equal(new PeripheralBattery(level, null), SinowealthBattery.Decode(Reply(0x90, 0x11, level)));
        Assert.Null(SinowealthBattery.Decode(Reply(0x90, 0x11, 101)));
        Assert.False(SinowealthBattery.Linked(Reply(0x80, 0x00, 0x5E))); // link byte 00
        Assert.Null(SinowealthBattery.Decode(Reply(0x90, 0x10, 0x5E))); // marker byte not 11
        Assert.Null(SinowealthBattery.Decode(Reply(0x90 ^ 1, 0x11, 0x5E))); // corrupted echo
        Assert.False(SinowealthBattery.Linked(Reply(0x80 ^ 1, 0x01, 0x5E)));
    }

    [Fact]
    public void Read_SendsTheLinkThenTheBatteryQuery()
    {
        var (battery, sent, _) = Read(Receiver, "Sinowealth wireless mouse",
            Each(r => r[1] == 0x80 ? Reply(0x80, 0x01, 0x5E) : Reply(0x90, 0x11, 0x5E)));
        Assert.Equal(new PeripheralBattery(94, null), battery);
        Assert.Equal(new[] { Hex("05 80 00 00 00 00 00 00"), Hex("05 90 00 00 00 00 00 00") }, sent);
    }

    [Fact]
    public void Read_AnUnlinkedReceiver_IsNotAskedForTheBattery()
    {
        var (battery, sent, _) = Read(Receiver, "Sinowealth wireless mouse", Each(r => Reply(r[1], 0x00, 0x5E)));
        Assert.Null(battery);
        Assert.Single(sent);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Sinowealth wireless mouse");

    [Fact]
    public void AnotherCollectionOnTheSameId_IsRefused()
    {
        // The id is shared by other receivers: a feature collection with input reports, or on another interface, isn't this one.
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x258A, 0x002F, "mi_01", 0xFF00, 0x0001, 8, 0, 8))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x258A, 0x002F, "mi_02", 0xFF00, 0x0001, 0, 0, 8))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x258A, 0x002F, "mi_01", 0xFF00, 0x0001, 0, 0, 65))));
    }
}
