using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Odm;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class CompxBatteryTests
{
    // A Cherry XTRFY 1K receiver capture quoted in Wireless Battery src/drivers/cherry.cpp: 95 %, 4084 mV.
    static readonly byte[] Xtrfy95 = Hex("08 04 00 00 00 02 5F 00 0F F4 00 00 00 00 00 00 E5");

    // Derived (no A950 sample in the source): 08 04 .. level, charging, with the checksum rule.
    static byte[] Reply(byte level, byte charging)
    {
        var r = Hex($"08 04 00 00 00 02 {level:X2} {charging:X2}", 17);
        r[16] = Report8Codec.Checksum(r.AsSpan(1, 16));
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Xtrfy = Device(Col(0x046A, 0x0330, "mi_01", 0xFF02, 0x0002, 17, 17, 0));
    static readonly Peripherals.Hid.HidDevice A950 = Device(Col(0x260D, 0x1154, "mi_01", 0xFF02, 0x0002, 17, 17, 0));

    [Fact]
    public void Codec_DecodesTheCapture()
    {
        Assert.True(Report8Codec.Answers(Xtrfy95, Report8Codec.Battery));
        Assert.Equal(new PeripheralBattery(95, false), Report8Codec.DecodeBattery(Xtrfy95));
        var bad = (byte[])Xtrfy95.Clone();
        bad[16] ^= 1;
        Assert.False(Report8Codec.Answers(bad, Report8Codec.Battery));
    }

    [Fact]
    public void Xtrfy_SendsGetPowerOnly()
    {
        var (battery, sent, _) = Read(Xtrfy, "Cherry XTRFY wireless mouse", Each(_ => Xtrfy95));
        Assert.Equal(new PeripheralBattery(95, false), battery);
        Assert.Equal(Hex("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49"), Assert.Single(sent));
    }

    [Fact]
    public void Xtrfy_SkipsBadChecksumsAndOtherCommands_AndReadsCharging()
    {
        // Derived from the capture's layout: 100 %, charging, 4244 mV; a damaged copy and a cmd 09 reply come first.
        var full = Hex("08 04 00 00 00 02 64 01 10 94", 17);
        full[16] = Report8Codec.Checksum(full.AsSpan(1, 16));
        var damaged = (byte[])full.Clone();
        damaged[16] ^= 1;
        var other = Hex("08 09 00 00 00 02 32", 17);
        other[16] = Report8Codec.Checksum(other.AsSpan(1, 16));
        var (battery, sent, _) = Read(Xtrfy, "Cherry XTRFY wireless mouse", _ => new[] { damaged, other, full });
        Assert.Equal(new PeripheralBattery(100, true), battery);
        Assert.Single(sent);
    }

    [Fact]
    public void Xtrfy_NeedsTheFF02Collection()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x046A, 0x0330, "mi_01", 0xFF01, 0x0000, 17, 17, 0))));
    }

    [Fact]
    public void A950_SkipsAnOutOfRangeLevel()
    {
        var (battery, sent, _) = Read(A950, "DAREU A950 Wing", _ => new[] { Reply(101, 0), Reply(85, 1) });
        Assert.Equal(new PeripheralBattery(85, true), battery);
        Assert.Equal(Hex("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49"), Assert.Single(sent));
    }

    [Fact]
    public void A950_NeedsInterface1()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x260D, 0x1154, "mi_02", 0xFF02, 0x0002, 17, 17, 0))));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Xtrfy, "Cherry XTRFY wireless mouse");
        Silent(A950, "DAREU A950 Wing");
    }
}
