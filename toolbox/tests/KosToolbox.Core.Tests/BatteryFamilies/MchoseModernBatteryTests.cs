using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseModernBatteryTests
{
    static readonly PeripheralBattery Off = new(null, null, Asleep: true);

    // tests/mchose_modern_driver_test.cpp's builder: 4D 01 01 10 00 09 00 00 37 38 26 40, link at [18], charge [19], level [20], XOR at [24].
    static byte[] Mouse(int link, int charge, int level)
    {
        var r = Hex($"4D 01 01 10 00 09 00 00 37 38 26 40 00 00 00 00 00 00 {link:X2} {charge:X2} {level:X2}", 64);
        r[24] = BatteryIo.Xor(r.AsSpan(2, 22));
        return r;
    }

    // The K87 V3 keyboard: length 20, 37 38 23 20 at [8..11], XOR at [28].
    static byte[] Keyboard(int link, int charge, int level)
    {
        var r = Hex($"4D 01 01 14 00 09 00 00 37 38 23 20 00 00 00 00 00 00 {link:X2} {charge:X2} {level:X2}", 64);
        r[28] = BatteryIo.Xor(r.AsSpan(2, 26));
        return r;
    }

    const string NotLinked = "4D 01 01 01 00 09 00 00 FF"; // real capture in the source's test

    static readonly HidDevice Receiver = Device(Col(0x3837, 0x1014, "mi_01", 0xFF01, 0x0001, 64, 64, 0));
    static readonly HidDevice K87 = Device(Col(0x3837, 0x1015, "mi_02", 0xFF80, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(29, false), MchoseModernBattery.Decode(Mouse(2, 0, 29), false));
        Assert.Equal(new PeripheralBattery(100, true), MchoseModernBattery.Decode(Mouse(2, 1, 100), false));
        Assert.Equal(new PeripheralBattery(25, true), MchoseModernBattery.Decode(Mouse(1, 1, 25), false));
        Assert.Equal(Off, MchoseModernBattery.Decode(Hex(NotLinked, 64), false));
        Assert.Equal(Off, MchoseModernBattery.Decode(Mouse(0, 0, 0), false));
        Assert.Equal(new PeripheralBattery(98, true), MchoseModernBattery.Decode(Keyboard(2, 1, 98), true));
        Assert.Equal(Off, MchoseModernBattery.Decode(Hex(NotLinked, 64), true));
        Assert.Null(MchoseModernBattery.Decode(Mouse(2, 1, 100), true)); // a mouse frame is not the keyboard's
        Assert.Null(MchoseModernBattery.Decode(Mouse(2, 0, 101), false));
        var badXor = Mouse(2, 0, 29);
        badXor[24] ^= 1;
        Assert.Null(MchoseModernBattery.Decode(badXor, false));
        Assert.Null(MchoseModernBattery.Decode(Hex("4D 01 01 02 00 09 00 00 FF 00", 64), true)); // keyboard: only length 1 + FF is asleep
        Assert.Equal(Hex("01 01 00 00 09 00 00 08"), MchoseModernBattery.Request());
    }

    [Fact]
    public void Read_SendsTheDeviceInfoRead()
    {
        var (battery, sent, _) = Read(Receiver, "MCHOSE K7 V2 Ultra+", Each(r => r[0] == 0x4D ? Mouse(2, 0, 29) : null));
        Assert.Equal(new PeripheralBattery(29, false), battery);
        Assert.Equal(Hex("4D 01 01 00 00 09 00 00 08", 64), Assert.Single(sent));
    }

    [Fact]
    public void Read_TheKeyboard()
    {
        var (battery, _, _) = Read(K87, "MCHOSE K87 V3", Each(r => r[0] == 0x4D ? Keyboard(2, 1, 98) : null));
        Assert.Equal(new PeripheralBattery(98, true), battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "MCHOSE K7 V2 Ultra+");
        Silent(K87, "MCHOSE K87 V3");
    }
}
