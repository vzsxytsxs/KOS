using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;
using F = KosToolbox.Core.Peripherals.Batteries.VgnBattery.Family;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class VgnBatteryTests
{
    static byte[] At(int length, params (int At, byte Value)[] bytes)
    {
        var r = new byte[length];
        foreach (var (at, value) in bytes) r[at] = value;
        return r;
    }

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        // tests/vgn_protocol_test.cpp and tests/vgn_client_test.cpp (report id kept at [0]).
        Assert.Equal(new PeripheralBattery(87, false), VgnBattery.Decode(F.Da, Hex("08 04 00 00 00 00 57 00 0F 8C", 16)));
        Assert.Null(VgnBattery.Decode(F.Da, Hex("08 04 00 00 00 00 95 00 0F 8C", 16))); // 149 is refused
        Assert.Null(VgnBattery.Decode(F.Da, Hex("08 03 00 00 00 00 37 00 0F 8C", 16))); // a DeviceOnLine reply
        Assert.Equal(new PeripheralBattery(92, false), VgnBattery.Decode(F.Da, Hex("08 04 00 00 00 00 5C 00 0F 8C", 17)));
        Assert.Equal(new PeripheralBattery(64, true), VgnBattery.Decode(F.King, At(64, (0, 0x20), (8, 0x08), (16, 0x00), (17, 64))));
        Assert.Equal(new PeripheralBattery(64, false), VgnBattery.Decode(F.King, At(64, (0, 0x20), (8, 0x08), (16, 0x02), (17, 64))));
        Assert.Equal(new PeripheralBattery(16, null), VgnBattery.Decode(F.Kc2, At(32, (0, 0xB3), (1, 0x06), (20, 0x90))));
        Assert.Equal(new PeripheralBattery(100, null), VgnBattery.Decode(F.Kc2, At(32, (0, 0xB3), (1, 0x06), (20, 100))));
        Assert.Null(VgnBattery.Decode(F.Kc2, At(32, (0, 0xB3), (1, 0x06), (20, 0xFF))));
        Assert.Equal(new PeripheralBattery(73, null), VgnBattery.Decode(F.LdMs, At(32, (0, 0xA0), (1, 0x02), (2, 0x25), (3, 73))));
        Assert.Equal(new PeripheralBattery(41, false), VgnBattery.Decode(F.LdMs, At(32, (0, 0xA0), (1, 0x50), (2, 0x01), (3, 0x02), (8, 41))));
        Assert.Equal(new PeripheralBattery(88, false), VgnBattery.Decode(F.Yongjiaxin, At(64, (1, 0x55), (2, 0x30), (9, 88))));
        Assert.Equal(new PeripheralBattery(61, true), VgnBattery.Decode(F.Tjx, Hex("F0 30 02 00 02 00 00 00 3D 01")));
        Assert.Null(VgnBattery.Decode(F.Tjx, Hex("F0 30 02 00 00 00 00 00 00 01"))); // length 0: no answer, not 0 %
        Assert.Equal(new PeripheralBattery(55, true), VgnBattery.Decode(F.Tjx, Hex("F0 30 02 00 02 00 00 00 37 01")));
        Assert.Equal(new PeripheralBattery(52, null), VgnBattery.Decode(F.BeiyingDongle, At(19, (0, 0x13), (1, 0x4A), (5, 52))));
    }

    [Fact]
    public void Codec_BuildsTheSourceRequests()
    {
        static string Of(F f) => $"{VgnBattery.Request(f).ReportId:X2} {Convert.ToHexString(VgnBattery.Request(f).Payload)}";
        Assert.Equal("08 04000000000000000000000000000049", Of(F.Da)); // 0x55 - 0x08 - 0x04
        Assert.Equal("20 1100010100010008", Of(F.King));
        Assert.Equal("B3 06", Of(F.Kc2));
        Assert.Equal("A0 0225", Of(F.LdMs));
        Assert.Equal("00 5530", Of(F.Yongjiaxin));
        Assert.Equal("F0 30020002", Of(F.Tjx));
        Assert.Equal("13 4A01" + new string('0', 32) + "5E", Of(F.BeiyingDongle)); // (19 + 0x4A + 0x01) & 0xFF
    }

    static readonly Peripherals.Hid.HidDevice Y2Ultra = Device(Col(0x3554, 0xFB3E, "mi_01", 0xFF02, 0x0002, 17, 17, 0));
    static readonly Peripherals.Hid.HidDevice Turbo = Device(Col(0x391D, 0x1023, "mi_01", 0xFFC1, 0x0001, 33, 33, 0));
    static readonly Peripherals.Hid.HidDevice King = Device(Col(0x372E, 0x10AD, "mi_01", 0xFF10, 0x0010, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Extreme = Device(Col(0x391D, 0x1A18, "mi_01", 0xFFA0, 0x0002, 33, 33, 0));
    static readonly Peripherals.Hid.HidDevice Dragonfly3Se = Device(Col(0x391D, 0x1A01, "mi_01", 0xFF01, 0x0010, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice N87 = Device(Col(0xA8A4, 0x2355, "mi_01", 0xFF01, 0x0010, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice V108 = Device(Col(0x391D, 0x2A02, "mi_01", 0xFF02, 0x0002, 20, 20, 0));

    [Fact]
    public void Read_SendsEachFamilysRequest_AndDecodesItsReply()
    {
        var da = Read(Y2Ultra, "VGN Y2 Ultra", Each(_ => Hex("08 04 00 00 00 00 5C 00 0F 8C", 17)));
        Assert.Equal(new PeripheralBattery(92, false), da.Battery);
        Assert.Equal(Hex("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49"), Assert.Single(da.Sent));
        var kc2 = Read(Turbo, "VGN Dragonfly 3 Turbo", Each(_ => At(33, (0, 0xB5), (1, 0x06), (20, 0x90))));
        Assert.Equal(new PeripheralBattery(16, null), kc2.Battery);
        Assert.Equal(Hex("B3 06", 33), Assert.Single(kc2.Sent));
        var king = Read(King, "VGN Dragonfly King", Each(_ => At(64, (0, 0x20), (8, 0x08), (16, 0x02), (17, 64))));
        Assert.Equal(new PeripheralBattery(64, false), king.Battery);
        Assert.Equal(Hex("20 11 00 01 01 00 01 00 08", 64), Assert.Single(king.Sent));
        var ldms = Read(Extreme, "VGN Dragonfly F1 V2 Extreme", Each(_ => At(33, (0, 0xA0), (1, 0x02), (2, 0x25), (3, 73))));
        Assert.Equal(new PeripheralBattery(73, null), ldms.Battery);
        Assert.Equal(Hex("A0 02 25", 33), Assert.Single(ldms.Sent));
        var yjx = Read(Dragonfly3Se, "VGN Dragonfly 3 SE", Each(_ => At(65, (1, 0x55), (2, 0x30), (9, 88), (10, 1))));
        Assert.Equal(new PeripheralBattery(88, true), yjx.Battery);
        Assert.Equal(Hex("00 55 30", 65), Assert.Single(yjx.Sent));
        var tjx = Read(N87, "VGN N87", Each(_ => Hex("F0 30 02 00 02 00 00 00 3D 01", 64)));
        Assert.Equal(new PeripheralBattery(61, true), tjx.Battery);
        Assert.Equal(Hex("F0 30 02 00 02", 64), Assert.Single(tjx.Sent));
        var bey = Read(V108, "VGN V108", Each(_ => At(20, (0, 0x13), (1, 0x4A), (5, 52))));
        Assert.Equal(new PeripheralBattery(52, null), bey.Battery);
        Assert.Equal(Hex("13 4A 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 5E"), Assert.Single(bey.Sent));
    }

    [Fact]
    public void Read_AsksASecondTime_WhenTheFirstGoesUnanswered()
    {
        var asked = 0;
        var (battery, sent, _) = Read(Y2Ultra, "VGN Y2 Ultra", Each(_ => ++asked == 2 ? Hex("08 04 00 00 00 00 57 00 0F 8C", 17) : null));
        Assert.Equal(new PeripheralBattery(87, false), battery);
        Assert.Equal(2, sent.Count);
        Assert.All(sent, s => Assert.Equal(0x04, s[1])); // the online probe (03) is never sent
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        foreach (var (device, model) in new[]
                 {
                     (Y2Ultra, "VGN Y2 Ultra"), (Turbo, "VGN Dragonfly 3 Turbo"), (King, "VGN Dragonfly King"), (Extreme, "VGN Dragonfly F1 V2 Extreme"),
                     (Dragonfly3Se, "VGN Dragonfly 3 SE"), (N87, "VGN N87"), (V108, "VGN V108"),
                 })
            Silent(device, model);
    }

    [Fact]
    public void AFamilysId_IsNotClaimedOnAnotherCollection()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x3554, 0xFB3E, "mi_01", 0xFF02, 0x0002, 9, 9, 0))) is VendorBatteryDriver); // too short for report 08
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x391D, 0x1023, "mi_00", 0x0001, 0x0002, 8, 0, 0))) is VendorBatteryDriver); // the mouse collection
    }
}
