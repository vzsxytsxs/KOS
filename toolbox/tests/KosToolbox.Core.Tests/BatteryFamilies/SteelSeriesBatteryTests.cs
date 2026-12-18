using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;
using Layout = KosToolbox.Core.Peripherals.Batteries.SteelSeriesBattery.NovaLayout;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SteelSeriesBatteryTests
{
    /// <summary>An unnumbered reply as KOS reads it: id 0, then the bytes the source's Read returns.</summary>
    static byte[] U(string bytes, int length = 65) => Hex("00 " + bytes, length);

    static Peripherals.Hid.HidDevice Dev(ushort pid, string mi, ushort page = 0xFFC0, ushort usage = 0x0001) =>
        Device(Col(0x1038, pid, mi, page, usage, 65, 65, 0));

    [Fact]
    public void Aerox_DecodesTheSourceSamples()
    {
        // tests/steelseries_mouse_test.cpp: reply = command + payload.
        foreach (var (payload, expected) in new (string, PeripheralBattery?)[]
                 {
                     ("01", new(0, false)), ("13", new(90, false)), ("15", new(100, false)),
                     ("81", new(0, true)), ("93", new(90, true)), ("95", new(100, true)),
                     ("0A 00 34 2E 31", new(45, false)), ("8B 00 34 2E 31", new(50, true)), ("8C 00", new(55, true)),
                     ("FF", null), ("7F", null), ("16", null), ("96", null),
                 })
            Assert.Equal(expected, SteelSeriesBattery.AeroxSteps(U("D2 " + payload)));
        Assert.True(SteelSeriesBattery.AeroxSteps(U("D2 00"))!.Asleep);
        Assert.True(SteelSeriesBattery.AeroxSteps(U("D2 80"))!.Asleep);
        // Gen 2 (rivalcfg #276 capture, in the same test file).
        Assert.Equal(new PeripheralBattery(97, false), SteelSeriesBattery.AeroxGen2(U("D2 00 61 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(86, true), SteelSeriesBattery.AeroxGen2(U("D2 01 56 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(100, true), SteelSeriesBattery.AeroxGen2(U("D2 02 64 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(null, false), SteelSeriesBattery.AeroxGen2(U("D2 00 FF 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(null, true), SteelSeriesBattery.AeroxGen2(U("D2 01 FF 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(0, true), SteelSeriesBattery.AeroxGen2(U("D2 01 00 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(null, false), SteelSeriesBattery.AeroxGen2(U("D2 00 65 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(0, false), SteelSeriesBattery.AeroxGen2(U("92 00 00 00"), receiver: false));
        Assert.True(SteelSeriesBattery.AeroxGen2(U("D2 00 00 00"), receiver: true)!.Asleep);
        Assert.Null(SteelSeriesBattery.AeroxGen2(U("D2 12 00 00"), receiver: true));
        Assert.Equal(new PeripheralBattery(95, true), SteelSeriesBattery.AeroxGen2(U("92 01 5F"), receiver: false));
        Assert.Equal(new PeripheralBattery(45, false), SteelSeriesBattery.AeroxGen2(U("D2 00 2D"), receiver: true));
    }

    [Fact]
    public void Aerox_ResendsUntilEchoed_SkippingGgTraffic()
    {
        var writes = 0;
        var (battery, sent, _) = Read(Dev(0x1878, "mi_03"), "SteelSeries Aerox 3 Wireless CS2 Dragon Lore Edition", _ =>
            ++writes < 3 ? new[] { U("61 00 31 31 2E 34 00 00") } : new[] { U("61 00 31 31 2E 34 00 00"), U("D2 0A 00 34 2E 31") });
        Assert.Equal(new PeripheralBattery(45, false), battery);
        Assert.Equal(3, sent.Count);
        Assert.All(sent, s => Assert.Equal(U("D2"), s));
        // The cable is asked with 92.
        var cable = Read(Dev(0x187A, "mi_03"), "SteelSeries Aerox 3 Wireless CS2 Dragon Lore Edition", Each(r => U($"{r[1]:X2} 8B 00 34 2E 31")));
        Assert.Equal(new PeripheralBattery(50, true), cable.Battery);
        Assert.Equal(U("92"), cable.Sent[0]);
    }

    [Fact]
    public void Aerox_AReceiverThatCannotReachTheMouse_IsAsleep_AfterOneWrite()
    {
        var (battery, sent, _) = Read(Dev(0x1890, "mi_03"), "SteelSeries Aerox 3 Wireless Gen 2", Each(_ => U("40 FF 31 34 2E 31")));
        Assert.True(battery!.Asleep);
        Assert.Single(sent);
    }

    [Fact]
    public void NovaProWireless_DecodesTheSourceSamples_OnTheFfc0Collection()
    {
        // tests/steelseries_driver_test.cpp, 64-byte reply 06 B0 .. [6] level, [15] status.
        static byte[] R(byte level, byte status) { var r = Hex("06 B0", 64); r[6] = level; r[15] = status; return r; }
        var d = Device(Col(0x1038, 0x225D, "mi_04&col01", 0xFF00, 0x0001, 64, 64, 0), Col(0x1038, 0x225D, "mi_04&col02", 0xFFC0, 0x0001, 64, 64, 0));
        var (battery, sent, _) = Read(d, "SteelSeries Arctis Nova Pro Wireless", Each(_ => R(4, 0x08)));
        Assert.Equal(new PeripheralBattery(50, false), battery);
        Assert.Equal(Hex("06 B0", 64), Assert.Single(sent));
        Assert.Equal(new PeripheralBattery(0, true), Read(d, "SteelSeries Arctis Nova Pro Wireless", Each(_ => R(0, 0x02))).Battery);
        Assert.Equal(new PeripheralBattery(100, true), Read(d, "SteelSeries Arctis Nova Pro Wireless", Each(_ => R(8, 0x02))).Battery);
        Assert.True(Read(d, "SteelSeries Arctis Nova Pro Wireless", Each(_ => R(4, 0x01))).Battery!.Asleep);
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x1038, 0x225D, "mi_04", 0xFF00, 0x0001, 64, 64, 0))) is VendorBatteryDriver);
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x1038, 0x225D, "mi_03", 0xFFC0, 0x0001, 64, 64, 0))) is VendorBatteryDriver);
    }

    [Fact]
    public void Headsets_DecodeTheirLayouts()
    {
        // Derived frames (no source samples) for the documented offsets.
        Assert.Equal(new PeripheralBattery(80, null), SteelSeriesBattery.Arctis1(Hex("06 12 00 50")));
        Assert.True(SteelSeriesBattery.Arctis1(Hex("06 12 01 50")).Asleep);
        Assert.Equal(new PeripheralBattery(50, true), SteelSeriesBattery.Arctis9(U("20 00 00 7F 01")));
        Assert.True(SteelSeriesBattery.ProWirelessOnline(U("04")));
        Assert.False(SteelSeriesBattery.ProWirelessOnline(U("02")));
        Assert.Equal(75, SteelSeriesBattery.ProWirelessPercent(U("03")));
        Assert.Null(SteelSeriesBattery.ProWirelessPercent(U("05")));
        Assert.Equal(new PeripheralBattery(75, true), SteelSeriesBattery.Nova(U("B0 03 03 01"), Layout.Arctis7Plus));
        Assert.True(SteelSeriesBattery.Nova(U("B0 01 03 01"), Layout.Arctis7Plus).Asleep);
        Assert.Equal(new PeripheralBattery(64, true), SteelSeriesBattery.Nova(U("B0 03 00 40 01"), Layout.Nova5));
        Assert.True(SteelSeriesBattery.Nova(U("B0 02 00 40 01"), Layout.Nova5).Asleep);
        Assert.Equal(new PeripheralBattery(40, null), SteelSeriesBattery.Nova(U("B0 00 00 03 03 46 28"), Layout.GameBuds));
        Assert.Equal(new PeripheralBattery(70, null), SteelSeriesBattery.Nova(U("B0 00 00 03 00 46 28"), Layout.GameBuds));
        Assert.True(SteelSeriesBattery.Nova(U("B0 00 00 00 00 46 28"), Layout.GameBuds).Asleep);
        Assert.Equal(new PeripheralBattery(64, true), SteelSeriesBattery.Nova(U("B0 00 40 01"), Layout.Nova7));
        Assert.Equal(new PeripheralBattery(50, false), SteelSeriesBattery.Nova(U("B0 00 02 03"), Layout.Nova7Steps));
        Assert.True(SteelSeriesBattery.Nova(U("B0 00 40 00"), Layout.Nova7).Asleep);
        static byte[] Omni(byte level, byte link, byte status) { var r = Hex("01 B0", 64); r[6] = level; r[14] = link; r[15] = status; return r; }
        Assert.Equal(new PeripheralBattery(100, true), SteelSeriesBattery.Omni(Omni(99, 0x08, 0x02)));
        Assert.Equal(new PeripheralBattery(42, false), SteelSeriesBattery.Omni(Omni(42, 0x08, 0x00)));
        Assert.True(SteelSeriesBattery.Omni(Omni(42, 0x00, 0x00)).Asleep);
        Assert.True(SteelSeriesBattery.Omni(Omni(42, 0x08, 0x01)).Asleep);
        Assert.Equal(new PeripheralBattery(66, null), SteelSeriesBattery.RivalPro(U("92 00 42 01 50")));
        Assert.Null(SteelSeriesBattery.RivalPro(U("92 00 65")));
    }

    [Fact]
    public void Read_SendsEachModelsStatusRequest()
    {
        var nova = Read(Dev(0x2202, "mi_03"), "SteelSeries Arctis Nova 7", Each(_ => U("B0 00 03 01")));
        Assert.Equal(new PeripheralBattery(75, true), nova.Battery);
        Assert.Equal(U("B0"), Assert.Single(nova.Sent));
        var a1 = Read(Dev(0x12B3, "mi_03", 0xFF43, 0x0202), "SteelSeries Arctis 1 Wireless", Each(_ => Hex("06 12 00 50", 65)));
        Assert.Equal(new PeripheralBattery(80, null), a1.Battery);
        Assert.Equal(Hex("06 12", 65), Assert.Single(a1.Sent));
        var a9 = Read(Dev(0x12C2, "mi_00", 0xFF00), "SteelSeries Arctis 9", Each(_ => U("20 00 00 9A 00")));
        Assert.Equal(new PeripheralBattery(100, false), a9.Battery);
        Assert.Equal(U("20"), Assert.Single(a9.Sent));
        var pro = Read(Dev(0x1290, "mi_00", 0xFF00), "SteelSeries Arctis Pro Wireless", Each(r => U(r[1] == 0x41 ? "04" : "02")));
        Assert.Equal(new PeripheralBattery(50, null), pro.Battery);
        Assert.Equal(new[] { U("41 AA"), U("40 AA") }, pro.Sent);
        var omni = Read(Dev(0x2290, "mi_03"), "SteelSeries Arctis Nova Pro Omni", Each(_ => { var r = Hex("01 B0", 65); r[6] = 60; r[14] = 8; return r; }));
        Assert.Equal(new PeripheralBattery(60, false), omni.Battery);
        Assert.Equal(Hex("01 B0", 65), Assert.Single(omni.Sent));
        var r650 = Read(Dev(0x1726, "mi_00", 0xFF00), "SteelSeries Rival 650 Wireless", Each(_ => U("37 00 01")));
        Assert.Equal(new PeripheralBattery(55, true), r650.Battery);
        Assert.Equal(U("AA 01"), Assert.Single(r650.Sent));
        var rp = Read(Dev(0x1880, "mi_02", 0xFF00), "SteelSeries Rival Pro", Each(_ => U("92 00 42 01 50")));
        Assert.Equal(new PeripheralBattery(66, null), rp.Battery);
        Assert.Equal(U("92"), Assert.Single(rp.Sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dev(0x1878, "mi_03"), "SteelSeries Aerox 3 Wireless CS2 Dragon Lore Edition");
        Silent(Dev(0x2202, "mi_03"), "SteelSeries Arctis Nova 7");
        Silent(Dev(0x12B3, "mi_03", 0xFF43, 0x0202), "SteelSeries Arctis 1 Wireless");
        Silent(Dev(0x12C2, "mi_00", 0xFF00), "SteelSeries Arctis 9");
        Silent(Dev(0x1290, "mi_00", 0xFF00), "SteelSeries Arctis Pro Wireless");
        Silent(Dev(0x12E5, "mi_04"), "SteelSeries Arctis Nova Pro Wireless");
        Silent(Dev(0x2290, "mi_03"), "SteelSeries Arctis Nova Pro Omni");
        Silent(Dev(0x1726, "mi_00", 0xFF00), "SteelSeries Rival 650 Wireless");
        Silent(Dev(0x1880, "mi_02", 0xFF00), "SteelSeries Rival Pro");
    }
}
