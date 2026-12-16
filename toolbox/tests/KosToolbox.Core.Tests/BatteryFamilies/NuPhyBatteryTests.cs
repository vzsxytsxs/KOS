using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class NuPhyBatteryTests
{
    // Replies as Wireless Battery's tests/nuphy_driver_test.cpp builds them (payload AA 05 00 sum 01 20 00 00 value, 64 bytes), id 0 in front.
    static byte[] Reply(byte value) => Hex($"00 AA 05 00 {(1 + 0x20 + value) & 0xFF:X2} 01 20 00 00 {value:X2}", 65);

    static readonly Peripherals.Hid.HidDevice Wh80 = Device(Col(0x19F5, 0xA011, "mi_01", 0x0001, 0x0000, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice Kick75 = Device(Col(0x19F5, 0x2620, "mi_03", 0x0001, 0x0000, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(100, true), NuPhyBattery.Decode(Hex("00 AA 05 00 05 01 20 00 00 E4", 65))); // docs/nuphy.md
        foreach (byte value in new byte[] { 0, 10, 50, 100 })
            Assert.Equal(new PeripheralBattery(value, false), NuPhyBattery.Decode(Reply(value)));
        Assert.Equal(new PeripheralBattery(100, true), NuPhyBattery.Decode(Reply(0xE4)));
        Assert.Null(NuPhyBattery.Decode(Reply(101)));
        for (var i = 1; i <= 8; i++) // any of payload bytes 0..7 changed
        {
            var r = Reply(50);
            r[i] ^= 0x01;
            Assert.Null(NuPhyBattery.Decode(r));
        }
        Assert.Null(NuPhyBattery.Decode(Reply(50)[..9])); // an 8-byte reply
    }

    [Fact]
    public void Read_SendsTheGet_AndDecodes()
    {
        var (battery, sent, _) = Read(Wh80, "NuPhy WH80", _ => new[] { Hex("00 11 22", 65), Reply(0x80 | 70) });
        Assert.Equal(new PeripheralBattery(70, true), battery);
        Assert.Equal(Hex("00 55 05 00 21 01 20 00 00", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Wh80, "NuPhy WH80");
        Silent(Kick75, "NuPhy Kick75");
    }

    [Fact]
    public void OtherInterfaces_AreRefused()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x19F5, 0xA011, "mi_03", 0x0001, 0x0000, 65, 65, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x19F5, 0x2620, "mi_01", 0x0001, 0x0000, 65, 65, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x19F5, 0x2620, "mi_03", 0x0001, 0x0000, 65, 65, 65))));
    }
}
