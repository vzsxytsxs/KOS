using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class HyperXBatteryTests
{
    static Peripherals.Hid.HidDevice One(ushort vid, ushort pid, ushort page, ushort usage, int input, int output, string hw = "mi_02") =>
        Device(Col(vid, pid, hw, page, usage, input, output, 0));

    /// <summary>A script that answers each request (padded, id at [0]) whose first bytes are a key with that key's replies, in turn.</summary>
    static Func<byte[], IEnumerable<byte[]>> Script(params (string Request, byte[][] Replies)[] steps)
    {
        var queue = new Queue<(byte[] Request, byte[][] Replies)>(steps.Select(s => (Hex(s.Request), s.Replies)));
        return r => queue.Count > 0 && r.AsSpan().StartsWith(queue.Peek().Request) ? queue.Dequeue().Replies : Array.Empty<byte[]>();
    }

    // Pulsefire Haste 2 frames from Wireless Battery's tests/hyperx_haste_driver_test.cpp, written out (64-byte input reports).
    static byte[] F(string hex) => Hex(hex, 64);
    static readonly byte[] Linked = F("53 01 01"), Unlinked = F("53 01 00");
    static readonly byte[] Noise1 = F("44 01"), Noise2 = F("45 02"), Noise3 = F("FB 01 01"), Waking0 = F("FF 00"), Waking1 = F("FF 01");

    static readonly Peripherals.Hid.HidDevice Haste2Core = One(0x03F0, 0x0AB5, 0xFF00, 0x0001, 64, 64);

    [Fact]
    public void Haste2_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(70, false), HyperXBattery.NgenuityBattery(F("51 02 46"), mouse: true));
        Assert.Equal(new PeripheralBattery(55, true), HyperXBattery.NgenuityBattery(F("51 02 37 01"), mouse: true));
        Assert.Equal(new PeripheralBattery(100, true), HyperXBattery.NgenuityBattery(F("51 02 64 02"), mouse: true)); // full on the charger
        Assert.Equal(new PeripheralBattery(40, false), HyperXBattery.NgenuityBattery(F("51 02 28 03"), mouse: true));
        Assert.Equal(new PeripheralBattery(80, false), HyperXBattery.NgenuityBattery(F("51 02 50 00 00 00 A4 0F"), mouse: true));
        Assert.Null(HyperXBattery.NgenuityBattery(F("51 02 65"), mouse: true));
        Assert.True(HyperXBattery.NgenuityReply(Linked, 0x52, 0x01));
        Assert.False(HyperXBattery.NgenuityReply(Noise1, 0x52, 0x01));
    }

    [Fact]
    public void Haste2_AsksLinkThenBattery_SkippingNoise()
    {
        var (battery, sent, _) = Read(Haste2Core, "HyperX Pulsefire Haste 2 Core Wireless",
            Script(("52 01", new[] { Noise1, Noise2, Linked }), ("50 02", new[] { Noise3, F("51 02 46") })));
        Assert.Equal(new PeripheralBattery(70, false), battery);
        Assert.Equal(new[] { Hex("52 01", 64), Hex("50 02", 64) }, sent);
    }

    [Fact]
    public void Haste2_MissingLinkReply_LetsTheBatteryDecide() =>
        Assert.Equal(new PeripheralBattery(70, false), Read(Haste2Core, "HyperX Pulsefire Haste 2 Core Wireless",
            Script(("52 01", Array.Empty<byte[]>()), ("50 02", new[] { Noise1, Noise3, F("51 02 46") }))).Battery);

    [Fact]
    public void Haste2_LinkDown_IsAsleep_ButNotOnTheCable()
    {
        var (battery, sent, _) = Read(Haste2Core, "HyperX Pulsefire Haste 2 Core Wireless", Script(("52 01", new[] { Unlinked })));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent);
        var cable = One(0x03F0, 0x0D97, 0xFF00, 0x0001, 64, 64);
        Assert.Equal(new PeripheralBattery(41, false), Read(cable, "HyperX Pulsefire Haste 2 Wireless",
            Script(("52 01", new[] { Unlinked }), ("50 02", new[] { F("51 02 29") }))).Battery);
    }

    [Fact]
    public void Haste2_Waking_RepeatsTheQuery()
    {
        var dongle = One(0x03F0, 0x0F98, 0xFF00, 0x0001, 64, 64);
        var (battery, sent, _) = Read(dongle, "HyperX Pulsefire Haste 2 Wireless", Script(("52 01", new[] { Linked }),
            ("50 02", new[] { Waking0 }), ("50 02", new[] { Noise1, Waking1 }), ("50 02", new[] { F("51 02 42") })));
        Assert.Equal(new PeripheralBattery(66, false), battery);
        Assert.Equal(4, sent.Count);
        var always = Enumerable.Repeat(("50 02", new[] { Waking0 }), 5).Prepend(("52 01", new[] { Linked })).ToArray();
        Assert.Null(Read(dongle, "HyperX Pulsefire Haste 2 Wireless", Script(always)).Battery);
    }

    [Fact]
    public void Dart_DecodesTheSourceSamples()
    {
        // tests/hyperx_dart_driver_test.cpp, with the unnumbered report's id 0 in front.
        Assert.Equal(new PeripheralBattery(73, false), HyperXBattery.DartBattery(Hex("00 51 00 00 03 49 00 0F", 65)));
        Assert.Equal(new PeripheralBattery(100, true), HyperXBattery.DartBattery(Hex("00 51 00 00 03 64 01", 65)));
        Assert.Null(HyperXBattery.DartBattery(Hex("00 51 00 02 EC 05", 65))); // 05 is not a level
        Assert.Null(HyperXBattery.DartBattery(Hex("00 51 00 00 03 65", 65)));
        var dart = One(0x0951, 0x16E1, 0xFF00, 0x0001, 65, 65);
        var (battery, sent, _) = Read(dart, "HyperX Pulsefire Dart", Script(("00 51", new[] { Hex("00 51 00 00 03 49 00 0F", 65) })));
        Assert.Equal(new PeripheralBattery(73, false), battery);
        Assert.Equal(Hex("00 51", 65), Assert.Single(sent));
    }

    [Fact]
    public void Haste_DecodesTheSourceSamples()
    {
        // tests/hyperx_haste_driver_test.cpp, original Haste: id-less [4] level, [5] state (+1 here for the report id 0).
        Assert.Equal(new PeripheralBattery(73, false), HyperXBattery.HasteBattery(Hex("00 51 00 00 00 49 00", 65)));
        Assert.Equal(new PeripheralBattery(64, true), HyperXBattery.HasteBattery(Hex("00 51 00 00 00 40 01", 65)));
        Assert.Equal(new PeripheralBattery(100, true), HyperXBattery.HasteBattery(Hex("00 51 00 00 00 64 02", 65)));
        Assert.Null(HyperXBattery.HasteBattery(Hex("00 51 00 00 00 00 01", 65)));
        Assert.Null(HyperXBattery.HasteBattery(Hex("00 51 00 00 00 FF 00", 65)));
        var receiver = One(0x03F0, 0x028E, 0xFF00, 0x0001, 65, 65);
        Assert.Equal(new PeripheralBattery(73, false), Read(receiver, "HyperX Pulsefire Haste Wireless",
            Script(("00 51", new[] { Hex("00 51 00 00 00 49 00", 65) }))).Battery);
    }

    [Fact]
    public void CloudFlightS_SendsTheKingstonFrame_AndSkipsAStaleReply()
    {
        // Frames from tests/hyperx_cloud_flight_s_driver_test.cpp, written out (62 bytes): 0B .. BB cmd, level at [7], charging at [4].
        byte[] charging = Hex("0B 00 BB 03 01", 62), wrongHeader60 = Hex("09 00 BB 02 00 00 00 3C", 62), level74 = Hex("0B 00 BB 02 00 00 00 4A", 62);
        var flightS = One(0x0951, 0x16EA, 0xFF13, 0x0001, 62, 62, "mi_05");
        const string level = "06 00 02 00 9A 00 00 68 4A 8E 0A 00 00 00 BB 02 00", charge = "06 00 02 00 9A 00 00 68 4A 8E 0A 00 00 00 BB 03 00";
        var (battery, sent, _) = Read(flightS, "HyperX Cloud Flight S",
            Script((level, new[] { charging, wrongHeader60, level74 }), (charge, new[] { charging })));
        Assert.Equal(new PeripheralBattery(74, true), battery);
        Assert.Equal(new[] { Hex(level, 62), Hex(charge, 62) }, sent);
        Assert.Null(Read(flightS, "HyperX Cloud Flight S", Script((level, new[] { Hex("0B 00 BB 02 00 00 00 65", 62) }))).Battery);
    }

    [Fact]
    public void CloudIIKingston_AsksTheLevelOnly_OnItsFF13Collection()
    {
        var dongle = One(0x0951, 0x1718, 0xFF13, 0x0001, 62, 62, "mi_03");
        var reply = Hex("0B 00 BB 02 00 00 00 34", 62); // 52 %
        var (battery, sent, ms) = Read(dongle, "HyperX Cloud II Wireless", _ => new[] { reply });
        Assert.Equal(new PeripheralBattery(52, null), battery);
        Assert.Single(sent);
        Assert.Equal(2, ms); // ScriptedHid's 1 ms for the input report 06 fetched first, 1 ms for the reply        Assert.False(PeripheralRegistry.Claim(One(0x0951, 0x1718, 0xFF00, 0x0001, 62, 62)) is VendorBatteryDriver);
    }

    [Fact]
    public void CloudII_DecodesTheLoggedReply()
    {
        // The nogenuity log quoted in tests/hyperx_stinger2_driver_test.cpp: 06 FF BB 02 00 0F 12 3E = 62 % (3858 mV).
        var headset = One(0x03F0, 0x0696, 0xFF90, 0x0303, 64, 64, "mi_03");
        var (battery, sent, _) = Read(headset, "HyperX Cloud II Wireless",
            Script(("06 FF BB 02", new[] { Hex("06 FF BB 02 00 0F 12 3E", 64) }), ("06 FF BB 03", new[] { Hex("06 FF BB 03 01", 64) })));
        Assert.Equal(new PeripheralBattery(62, true), battery);
        Assert.Equal(new[] { Hex("06 FF BB 02", 64), Hex("06 FF BB 03", 64) }, sent);
    }

    [Fact]
    public void Cloud3_ReadsLinkChargingAndLevel()
    {
        // DERIVED from hyperx.cpp's layout (66 82 [2] link, 66 8A [2] charging, 66 89 [2..3] mV [4] percent).
        var headset = One(0x03F0, 0x0FCC, 0xFF90, 0x0001, 62, 62);
        var (battery, sent, _) = Read(headset, "HyperX Cloud III Wireless", Script(("66 82", new[] { Hex("66 82 01", 62) }),
            ("66 8A", new[] { Hex("66 8A 01", 62) }), ("66 89", new[] { Hex("66 89 0F A0 5A", 62) })));
        Assert.Equal(new PeripheralBattery(90, true), battery);
        Assert.Equal(new[] { Hex("66 82", 62), Hex("66 8A", 62), Hex("66 89", 62) }, sent);
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true),
            Read(headset, "HyperX Cloud III Wireless", Script(("66 82", new[] { Hex("66 82 00", 62) }))).Battery);
    }

    [Fact]
    public void CloudAlpha_AndAlpha2_AndCloud3S_ReadTheirLayouts()
    {
        // DERIVED from hyperx.cpp's layouts.
        var alpha = One(0x03F0, 0x098D, 0xFF00, 0x0001, 64, 64);
        Assert.Equal(new PeripheralBattery(45, false), Read(alpha, "HyperX Cloud Alpha Wireless", Script(("21 BB 03", new[] { Hex("21 00 03 00", 64) }),
            ("21 BB 0C", new[] { Hex("21 00 0C 00", 64) }), ("21 BB 0B", new[] { Hex("21 00 0B 2D", 64) }))).Battery);
        Assert.True(Read(alpha, "HyperX Cloud Alpha Wireless", Script(("21 BB 03", new[] { Hex("21 00 03 01", 64) }))).Battery!.Asleep);

        var alpha2 = One(0x03F0, 0x08BE, 0xFF13, 0xFF00, 64, 64);
        Assert.Equal(new PeripheralBattery(88, true), Read(alpha2, "HyperX Cloud Alpha 2 Wireless",
            Script(("52 01", new[] { Linked }), ("50 02", new[] { F("51 02 58 01") }))).Battery);

        var cloud3S = One(0x03F0, 0x06BE, 0x01C0, 0x0001, 64, 64);
        var (battery, sent, _) = Read(cloud3S, "HyperX Cloud III S Wireless", Script(("0C 02 03 01 00 02", new[] { Hex("0C 02 03 01 00 02 02", 64) }),
            ("0C 02 03 01 00 06", new[] { Hex("0C 02 03 01 00 06 37", 64) }), ("0C 02 03 01 00 48", new[] { Hex("0C 02 03 01 00 48 02", 64) })));
        Assert.Equal(new PeripheralBattery(55, true), battery);
        Assert.Equal(3, sent.Count);
        Assert.True(Read(cloud3S, "HyperX Cloud III S Wireless", Script(("0C 02 03 01 00 02", new[] { Hex("0C 02 03 01 00 02 01", 64) }))).Battery!.Asleep);
    }

    [Fact]
    public void ASlowHeadset_StaysInTheBudget()
    {
        // Link answered, then silence: the remaining queries share the 1.5 s.
        var headset = One(0x03F0, 0x0FCC, 0xFF90, 0x0001, 62, 62);
        var (battery, _, ms) = Read(headset, "HyperX Cloud III Wireless", Script(("66 82", new[] { Hex("66 82 01", 62) })));
        Assert.Null(battery);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Haste2Core, "HyperX Pulsefire Haste 2 Core Wireless");
        Silent(One(0x03F0, 0x0FCC, 0xFF90, 0x0001, 62, 62), "HyperX Cloud III Wireless");
        Silent(One(0x03F0, 0x0696, 0xFF90, 0x0303, 64, 64), "HyperX Cloud II Wireless");
        Silent(One(0x0951, 0x16EA, 0xFF13, 0x0001, 62, 62, "mi_05"), "HyperX Cloud Flight S");
        Silent(One(0x0951, 0x1718, 0xFF13, 0x0001, 62, 62), "HyperX Cloud II Wireless");
        Silent(One(0x03F0, 0x098D, 0xFF00, 0x0001, 64, 64), "HyperX Cloud Alpha Wireless");
        Silent(One(0x03F0, 0x08BE, 0xFF13, 0xFF00, 64, 64), "HyperX Cloud Alpha 2 Wireless");
        Silent(One(0x03F0, 0x028E, 0xFF00, 0x0001, 65, 65), "HyperX Pulsefire Haste Wireless");
        Silent(One(0x0951, 0x16E1, 0xFF00, 0x0001, 65, 65), "HyperX Pulsefire Dart");
        Silent(One(0x03F0, 0x06BE, 0x01C0, 0x0001, 64, 64), "HyperX Cloud III S Wireless");
    }
}
