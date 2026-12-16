using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseKeyboardBatteryTests
{
    // tests/mchose_keyboard_driver_test.cpp builds AA 05 00 <sum> 38 00 00 00 + a 56-byte payload with the battery at payload[32];
    // KOS has id 0 in front (65 bytes). With an all-zero payload but the battery byte, the sum is 38 + battery.
    static byte[] Reply(int battery, int sumError = 0)
    {
        var r = new byte[65];
        r[1] = 0xAA;
        r[2] = 0x05;
        r[5] = 0x38;
        r[9 + 32] = (byte)battery;
        r[4] = (byte)(0x38 + battery + sumError);
        return r;
    }

    static readonly HidDevice Receiver = Device(Col(0x3837, 0x3033, "mi_01", 0x0001, 0x0000, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(85, false), MchoseKeyboardBattery.Decode(Reply(85)));
        Assert.Equal(new PeripheralBattery(60, true), MchoseKeyboardBattery.Decode(Reply(0x80 | 60)));
        Assert.Null(MchoseKeyboardBattery.Decode(Reply(85, sumError: 1)));
        var shortSize = Reply(85);
        shortSize[5] = 32; // derived: the battery byte must be inside the payload
        Assert.Null(MchoseKeyboardBattery.Decode(shortSize));
        Assert.Equal(Hex("55 05 00 38 38 00 00 00"), MchoseKeyboardBattery.Request());
    }

    [Fact]
    public void Read_SendsTheFuncConfigRead_AndAsksOnceMore()
    {
        var asks = 0;
        var (battery, sent, _) = Read(Receiver, "MCHOSE wireless keyboard", Each(r => r[1] == 0x55 && ++asks == 2 ? Reply(85) : null));
        Assert.Equal(new PeripheralBattery(85, false), battery);
        Assert.Equal(new[] { Hex("00 55 05 00 38 38 00 00 00", 65), Hex("00 55 05 00 38 38 00 00 00", 65) }, sent);
    }

    [Fact]
    public void OtherCollection_IsRefused() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x3837, 0x3033, "mi_01", 0xFF00, 0x0001, 65, 65, 0))));

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "MCHOSE wireless keyboard");
}
