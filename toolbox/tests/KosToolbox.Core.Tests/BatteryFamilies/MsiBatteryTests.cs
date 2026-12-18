using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MsiBatteryTests
{
    // The frame quoted in src/drivers/msi.cpp's notes (no test file): 0F 20 00 00 23 05 7A 91 00 00 00 00 05 80 56 = 86 %; KOS puts id 0 in front.
    const string Reply86 = "00 0F 20 00 00 23 05 7A 91 00 00 00 00 05 80 56";

    static byte[] With(int battery)
    {
        var r = Hex(Reply86, 65);
        r[15] = (byte)battery;
        return r;
    }

    static readonly HidDevice Gm31 = Device(Col(0x0DB0, 0x0D3C, "mi_01", 0xFF00, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheSourceSample()
    {
        Assert.Equal(new PeripheralBattery(86, false), MsiBattery.Decode(Hex(Reply86, 65)));
        Assert.Equal(new PeripheralBattery(86, true), MsiBattery.Decode(With(0x80 | 86))); // derived
        Assert.Equal(new PeripheralBattery(0, true), MsiBattery.Decode(With(0x80)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), MsiBattery.Decode(With(0)));
        Assert.Null(MsiBattery.Decode(With(101)));
        Assert.False(MsiBattery.Answers(Hex("00 FF AA 00 00 0F 20", 65))); // the answer to an unknown request
    }

    [Fact]
    public void Read_SendsTheQuery_AndDecodes()
    {
        var (battery, sent, _) = Read(Gm31, "MSI Clutch GM31 Lightweight Wireless", Each(r => r[1] == 0x0F ? Hex(Reply86, 65) : null));
        Assert.Equal(new PeripheralBattery(86, false), battery);
        Assert.Equal(Hex("00 0F 20", 65), Assert.Single(sent));
    }

    [Fact]
    public void EachModel_TakesItsOwnCollection()
    {
        Assert.Equal("MSI VERSA 300 ELITE WIRELESS",
            VendorBatteryDriver.ClaimFamily(Device(Col(0x0DB0, 0x9E22, "mi_01", 0xFF0D, 0x00B0, 65, 65, 0)))!.Model);
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0DB0, 0x9E22, "mi_01", 0xFF00, 0x0001, 65, 65, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x0DB0, 0x0D3C, "mi_02", 0xFF00, 0x0001, 65, 65, 0))));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Gm31, "MSI Clutch GM31 Lightweight Wireless");
}
