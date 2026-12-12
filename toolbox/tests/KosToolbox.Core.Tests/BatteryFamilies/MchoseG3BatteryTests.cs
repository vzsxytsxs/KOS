using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseG3BatteryTests
{
    // tests/ajazz_aj139_driver_test.cpp's Reply(level, charging): AA 30 00 00 00 00 00 00 level charging (64 bytes; KOS has id 0 in front).
    static byte[] Reply(int level, int charging) => Hex($"00 AA 30 00 00 00 00 00 00 {level:X2} {charging:X2}", 65);

    static readonly byte[] Push = Hex("00 AA FA 01 02 03", 65);

    static HidDevice Mouse(ushort vid, ushort pid) => Device(Col(vid, pid, "mi_01", 0xFF01, 0x0010, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(76, false), MchoseG3Battery.DecodeAjazz(Reply(76, 0), false));
        Assert.Equal(new PeripheralBattery(55, true), MchoseG3Battery.DecodeAjazz(Reply(55, 1), false));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), MchoseG3Battery.DecodeAjazz(Reply(0, 0), false));
        Assert.Equal(new PeripheralBattery(0, false), MchoseG3Battery.DecodeAjazz(Reply(0, 0), true)); // the cable: 0 % is a level
        Assert.Null(MchoseG3Battery.DecodeAjazz(Reply(101, 0), false));
        Assert.False(MchoseG3Battery.Answers(Push));
        Assert.True(MchoseG3Battery.Answers(Reply(42, 0)));
        // G3 V2 (derived): level 1–100 only, charging only when 1.
        Assert.Equal(new PeripheralBattery(80, true), MchoseG3Battery.DecodeG3(Reply(80, 1)));
        Assert.Equal(new PeripheralBattery(80, false), MchoseG3Battery.DecodeG3(Reply(80, 2)));
        Assert.Null(MchoseG3Battery.DecodeG3(Reply(0, 0)));
        Assert.Null(MchoseG3Battery.DecodeG3(Reply(101, 0)));
    }

    [Fact]
    public void Aj139_SkipsPushes_AndSendsTheFirstVariant()
    {
        var (battery, sent, _) = Read(Mouse(0xA8A5, 0x2266), "AJAZZ wireless mouse", _ => new[] { Push, Reply(42, 0) });
        Assert.Equal(new PeripheralBattery(42, false), battery);
        Assert.Equal(Hex("00 55 30 A5 2E 2E", 65), Assert.Single(sent));
    }

    [Fact]
    public void A8A5_2255_IsOut_NoBatteryFamilyClaimsIt() =>
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Mouse(0xA8A5, 0x2255)));

    [Fact]
    public void Aj139_TriesTheSecondVariant()
    {
        var (battery, sent, _) = Read(Mouse(0xA8A4, 0x2255), "AJAZZ wireless mouse", Each(r => r[4] == 0x0B ? Reply(0, 1) : null));
        Assert.Equal(new PeripheralBattery(0, true), battery);
        Assert.Equal(new[] { Hex("00 55 30 A5 2E 2E", 65), Hex("00 55 30 A5 0B 2E 01 01", 65) }, sent);
    }

    [Fact]
    public void G3V2_SendsItsFrame()
    {
        var (battery, sent, _) = Read(Mouse(0x3837, 0x4245), "MCHOSE G3 V2", Each(_ => Reply(80, 1)));
        Assert.Equal(new PeripheralBattery(80, true), battery);
        Assert.Equal(Hex("00 55 30 A5 0B 2E 01 01 01", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Mouse(0xA8A5, 0x2266), "AJAZZ wireless mouse");
        Silent(Mouse(0x3837, 0x418C), "MCHOSE G3 V2");
    }
}
