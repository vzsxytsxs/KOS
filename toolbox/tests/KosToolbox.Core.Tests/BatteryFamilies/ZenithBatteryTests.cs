using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Odm;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class ZenithBatteryTests
{
    // The source has no sample frame: these are derived from the layout in the header of src/drivers/zenith.cpp
    // (08 04 .. [6] percent [7] charging [8..9] mV, the whole report summing to 0x55).
    static byte[] Reply(byte percent, byte charging)
    {
        var r = Hex($"08 04 00 00 00 00 {percent:X2} {charging:X2} 0F 8C", 17);
        r[16] = Report8Codec.Checksum(r.AsSpan(1, 16));
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x260D, 0x1114, "mi_01", 0xFF02, 0x0002, 17, 17, 0));

    [Fact]
    public void Codec_ChecksTheSum_AndDecodes()
    {
        Assert.True(ZenithBattery.IsReply(Reply(80, 1)));
        Assert.Equal(new PeripheralBattery(80, true), Report8Codec.DecodeBattery(Reply(80, 1)));
        var bad = Reply(80, 1);
        bad[16]++;
        Assert.False(ZenithBattery.IsReply(bad));
        Assert.False(ZenithBattery.IsReply(Reply(101, 0)));
        Assert.Equal(0x55, BatteryIo.Sum(Reply(55, 0)));
    }

    [Fact]
    public void Read_SendsTheReport8Query()
    {
        var (battery, sent, _) = Read(Receiver, "Zenith Pro", Each(_ => Reply(64, 0)));
        Assert.Equal(new PeripheralBattery(64, false), battery);
        Assert.Equal(Hex("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49"), Assert.Single(sent));
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x260D, 0x1114, "mi_00", 0xFF02, 0x0002, 17, 17, 0))) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Zenith Pro");
}
