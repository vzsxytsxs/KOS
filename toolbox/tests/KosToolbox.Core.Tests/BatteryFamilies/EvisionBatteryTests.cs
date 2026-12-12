using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class EvisionBatteryTests
{
    // Replies as Wireless Battery's tests/cherry_driver_test.cpp builds them: 04 .. .. type, [8] level, [9] USB power, 64 bytes.
    static byte[] Reply(byte level, byte usb = 0, byte type = 0x1A) => Hex($"04 00 00 {type:X2} 00 00 00 00 {level:X2} {usb:X2}", 64);

    // A sequenced reply echoing the request's id (tests/atk_keyboard_driver_test.cpp: the Write echoed back with [8], [9] set).
    static byte[] Echo(byte[] request, byte level, byte state)
    {
        var r = (byte[])request.Clone();
        r[8] = level;
        r[9] = state;
        return r;
    }

    static readonly Peripherals.Hid.HidDevice Cherry = Device(Col(0x046A, 0x00EA, "mi_01", 0xFF1C, 0x0092, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Akko = Device(Col(0x38EE, 0x000F, "mi_01", 0xFF1C, 0x0092, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Ak992 = Device(Col(0x320F, 0x50C3, "mi_01", 0xFF1C, 0x0092, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Z87 = Device(Col(0x373B, 0x1012, "mi_01", 0xFF1C, 0x0092, 64, 64, 0, "ATK Z87 Dongle "));

    [Fact]
    public void Checksummed_Codec_DecodesTheSourceSamples()
    {
        // tests/cherry_driver_test.cpp: the only frame sent, checksum 0x0072 = 1A + 03 + 55.
        Assert.Equal(Hex("72 00 1A 03 00 00 55"), EvisionBattery.ChecksummedRequest());
        Assert.Equal(new PeripheralBattery(73, false), EvisionBattery.DecodeChecksummed(Reply(73)));
        Assert.Equal(new PeripheralBattery(100, true), EvisionBattery.DecodeChecksummed(Reply(100, 1)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), EvisionBattery.DecodeChecksummed(Reply(0xFF)));
        Assert.False(EvisionBattery.IsStatus(Reply(50, 0, 0x2B))); // another type is skipped
        Assert.False(EvisionBattery.IsStatus(Hex("04 00 00 1A"))); // short
        // The MX-LP 2.1 capture: an AA acknowledgement, then the status with 0x21 (33 %), then the same on USB power.
        Assert.False(EvisionBattery.IsStatus(Hex("04 AA 00 AA 03 00 00 55")));
        var status = Hex("04 72 00 1A 03 00 00 55 21 00");
        Assert.True(EvisionBattery.IsStatus(status));
        Assert.Equal(new PeripheralBattery(33, false), EvisionBattery.DecodeChecksummed(status));
        Assert.Equal(new PeripheralBattery(33, true), EvisionBattery.DecodeChecksummed(Hex("04 72 00 1A 03 00 00 55 21 01")));
    }

    [Fact]
    public void Sequenced_Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(Hex("34 12 1A 00"), EvisionBattery.SequencedRequest(0x1234));
        Assert.Equal(Hex("34 12 1A 06"), EvisionBattery.SequencedRequest(0x1234, 6)); // VGN / VXE variant
        // tests/atk_keyboard_driver_test.cpp (Z87): 92 % on battery, 0 % with state 2 is a real 0 % charging; 101 and state 3 are not readings.
        var req = Hex("04 34 12 1A", 64);
        Assert.Equal(new PeripheralBattery(92, false), EvisionBattery.DecodeSequenced(Echo(req, 0x5C, 0)));
        Assert.Equal(new PeripheralBattery(0, true), EvisionBattery.DecodeSequenced(Echo(req, 0, 2)));
        Assert.Equal(new PeripheralBattery(37, true), EvisionBattery.DecodeSequenced(Echo(req, 37, 1))); // the 320F cable sample
        Assert.Null(EvisionBattery.DecodeSequenced(Echo(req, 101, 0)));
        Assert.Null(EvisionBattery.DecodeSequenced(Echo(req, 92, 3)));
        Assert.True(EvisionBattery.Echoes(req, 0x1234));
        Assert.False(EvisionBattery.Echoes(Hex("04 33 12 1A", 64), 0x1234)); // a stale reply to the previous id
    }

    [Fact]
    public void Cherry_Read_SendsTheOneFrame_AndSkipsOtherTypes()
    {
        var (battery, sent, _) = Read(Cherry, "CHERRY MX 3.0S Wireless",
            r => new[] { Hex("04 AA 00 AA 03 00 00 55", 64), Reply(50, 0, 0x2B), Reply(42) });
        Assert.Equal(new PeripheralBattery(42, false), battery);
        Assert.Equal(Hex("04 72 00 1A 03 00 00 55", 64), Assert.Single(sent));
    }

    [Fact]
    public void Cherry_AsksTwice_AndTakesTheSecondAnswer()
    {
        var n = 0;
        var (battery, sent, _) = Read(Cherry, "CHERRY MX 3.0S Wireless", Each(_ => ++n == 2 ? Reply(64) : null));
        Assert.Equal(new PeripheralBattery(64, false), battery);
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void Akko_SkipsAReplyWithoutALevel()
    {
        var (battery, _, _) = Read(Akko, "Akko Dash V9 Ultra", r => new[] { Reply(0xFF), Reply(81, 1) });
        Assert.Equal(new PeripheralBattery(81, true), battery);
    }

    [Fact]
    public void Ak992_EchoesTheId_AndSkipsStaleReplies()
    {
        var (battery, sent, _) = Read(Ak992, "AJAZZ AK992", r =>
        {
            var stale = Echo(r, 13, 0);
            stale[1]--;
            return new[] { r[..4], stale, Echo(r, 0x5C, 0) };
        });
        Assert.Equal(new PeripheralBattery(92, false), battery);
        var s = Assert.Single(sent);
        Assert.Equal(new byte[] { 0x04, 0x1A, 0x00 }, new[] { s[0], s[3], s[4] });
        Assert.All(s[5..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Z87_SleepType_IsAsleep_ButNotOnTheAk992()
    {
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true),
            Read(Z87, "ATK Z87", Each(r => { var x = (byte[])r.Clone(); x[3] = 0xFF; return x; })).Battery);
        Assert.Null(Read(Ak992, "AJAZZ AK992", Each(r => { var x = (byte[])r.Clone(); x[3] = 0xFF; return x; })).Battery);
    }

    [Fact]
    public void Z87_NeedsItsProductString()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x373B, 0x1012, "mi_01", 0xFF1C, 0x0092, 64, 64, 0, "ATK V100 2.4G Dongle"))));
    }

    // ReadSequenced as the shared reader for other families (ENDORFY Celeris: 2 x 500 ms, strict) over a scripted collection.
    static (PeripheralBattery? Battery, int Sent, long Ms) Sequenced(Func<byte[], IEnumerable<byte[]>> script, int attempts, bool strict)
    {
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        try
        {
            var hid = new ScriptedHid(Col(0x3738, 0x00BB, "mi_01", 0xFF1C, 0x0092, 64, 64, 0), script);
            var start = ScriptedHid.Clock;
            return (EvisionBattery.ReadSequenced(hid, 500, attempts: attempts, strict: strict), hid.Sent.Count, ScriptedHid.Clock - start);
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    [Fact]
    public void Sequenced_Strict_SkipsNonZeroReservedBytes_AndAsksAgainWithANewId()
    {
        // Derived (endorfy.cpp has no test): an echo with [4] or [7] set is not a reply in strict mode.
        Assert.Equal(80, Sequenced(Each(r => Echo(r, 80, 1)), 2, strict: true).Battery?.Percent);
        var ids = new List<int>();
        var n = 0;
        var (battery, sent, _) = Sequenced(r =>
        {
            ids.Add(r[1] | r[2] << 8);
            var x = Echo(r, 0x64, 0);
            if (++n == 1) x[7] = 1;
            return new[] { x };
        }, 2, strict: true);
        Assert.Equal(new PeripheralBattery(100, false), battery);
        Assert.Equal(2, sent);
        Assert.NotEqual(ids[0], ids[1]);
        var (loose, _, _) = Sequenced(Each(r => { var x = Echo(r, 50, 0); x[4] = 1; return x; }), 1, strict: false);
        Assert.Equal(new PeripheralBattery(50, false), loose); // AK992 rule: [4] and [7] not checked
        var (silent, asked, ms) = Sequenced(_ => Array.Empty<byte[]>(), 2, strict: true);
        Assert.Null(silent);
        Assert.Equal(2, asked);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Cherry, "CHERRY MX 3.0S Wireless");
        Silent(Akko, "Akko Dash V9 Ultra");
        Silent(Ak992, "AJAZZ AK992");
        Silent(Z87, "ATK Z87");
    }
}
