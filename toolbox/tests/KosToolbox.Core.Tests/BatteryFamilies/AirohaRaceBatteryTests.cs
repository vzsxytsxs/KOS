using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class AirohaRaceBatteryTests
{
    // tests/akg_driver_test.cpp: report 07 with `race` as its new bytes, then a stale tail, 62 bytes.
    static byte[] Report(string race, string tail = "")
    {
        var r = Hex(race);
        return Hex($"07 {r.Length:X2} 80 {race} {tail}", 62);
    }

    const string AckFrame = "05 5B 03 00 D6 0C 00", Notify = "05 5D 04 00 80 2C 01 02";
    static string Battery(byte level) => $"05 5D 05 00 D6 0C 00 00 {level:X2}";

    // tests/audeze_driver_test.cpp captures (62 bytes).
    static readonly byte[] CapturedXbox = Hex("07 10 80 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 44 01 4A AE 2B D3 44 C7 80 01 05 5C 03 00 80 2C"
                                              + "03 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 45", 62);
    static readonly byte[] CapturedCable = Hex("07 10 00 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 45 0C 00 00 45 1C 05 5C 03 00 80 2C 03 05 5C 03"
                                               + "00 80 2C 01 05 5C 03 00 80 2C 03 05 5C 03 00 80 2C 1C 05 5C 03 00 80 2C 03 05 5C 03", 62);
    static readonly byte[] CapturedCableOff = Hex("07 25 00 05 5C 03 00 80 2C 03 05 5C 03 00 80 2C 01 05 5C 03 00 80 2C 00 05 5B 03 00 D6 0C 00 05 5D 05"
                                                  + "00 D6 0C 00 00 4D 2C 1C 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 4B 00 D6 0C", 62);
    static readonly byte[] Answer51 = Hex("07 10 80 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 33", 62);
    static readonly byte[] AckOnly = Hex("07 07 80 05 5B 03 00 D6 0C 00", 62);
    static readonly byte[] Other = Hex("07 0C 80 05 5B 08 00 01 09 00 76 31 2E 30", 62);
    static byte[] ResultOnly(byte level) => Hex($"07 09 80 05 5D 05 00 D6 0C 00 00 {level:X2}", 62);

    static readonly byte[] RequestFrame = Hex("06 07 80 05 5A 03 00 D6 0C 00", 62);

    static readonly Peripherals.Hid.HidDevice Akg = Device(Col(0x0ECB, 0x20D9, "mi_03", 0xFF13, 0x0001, 62, 62, 0));
    static readonly Peripherals.Hid.HidDevice MaxwellDongle = Device(Col(0x3329, 0x4B18, "mi_03", 0xFF13, 0x0001, 62, 62, 0, "Audeze Maxwell"));
    static readonly Peripherals.Hid.HidDevice MaxwellCable = Device(Col(0x3329, 0x4B1E, "mi_00", 0xFF13, 0x0001, 62, 62, 0, "Audeze Maxwell"));

    [Fact]
    public void Request_IsTheWellFormedFrame()
    {
        var p = AirohaRaceBattery.Request();
        Assert.Equal(RequestFrame[1..10], p);
        Assert.Equal(p[0], (p[4] | p[5] << 8) + 4); // wrapper count = RACE length + 4, or the dongle locks up
    }

    [Fact]
    public void Stream_FollowsTheAkgSamples()
    {
        // After the 5B, the 5D arrives in two pieces.
        var b = Hex(Battery(50));
        var s = new AirohaRaceBattery.Stream();
        s.Add(Report(AckFrame));
        s.Add(Report(Convert.ToHexString(b[..5])));
        Assert.Null(s.Level);
        s.Add(Report(Convert.ToHexString(b[5..])));
        Assert.Equal(50, s.Level);

        // One report: 5B, an unrelated 5D notification, then the battery 5D.
        s = new AirohaRaceBattery.Stream();
        s.Add(Report($"{AckFrame} {Notify} {Battery(50)}"));
        Assert.Equal(50, s.Level);

        // No 5B before it: the 5D is ignored; bytes past the new-byte count (the 33 left over) are not parsed.
        s = new AirohaRaceBattery.Stream();
        s.Add(Report(Battery(77)));
        s.Add(Report(Notify, Battery(33)));
        Assert.Null(s.Level);
        s.Add(Report(AckFrame));
        s.Add(Report(Battery(64)));
        Assert.Equal(64, s.Level);
    }

    [Fact]
    public void FindLevel_FollowsTheAudezeSamples()
    {
        Assert.Equal(68, AirohaRaceBattery.FindLevel(CapturedXbox)); // the first marker; the older 0x45 is ignored
        Assert.Equal(69, AirohaRaceBattery.FindLevel(CapturedCable));
        Assert.Equal(77, AirohaRaceBattery.FindLevel(CapturedCableOff));
        Assert.Equal(51, AirohaRaceBattery.FindLevel(Answer51));
        Assert.Equal(51, AirohaRaceBattery.FindLevel(ResultOnly(51)));
        Assert.Null(AirohaRaceBattery.FindLevel(AckOnly)); // an acknowledgement is not a 0 % level
        Assert.Null(AirohaRaceBattery.FindLevel(Other));
        Assert.Null(AirohaRaceBattery.FindLevel(Hex("07 00 80", 62))); // the stuck dongle's empty frame
    }

    [Fact]
    public void Akg_DrainsQueuedReports_SendsTheExactFrame_AndReassembles()
    {
        var b = Hex(Battery(50));
        var (battery, sent, _) = Read(Akg, "AKG N9 Hybrid",
            r => r.SequenceEqual(RequestFrame) ? new[] { Report(AckFrame), Report(Convert.ToHexString(b[..5])), Report(Convert.ToHexString(b[5..])) } : Array.Empty<byte[]>(),
            Report(Notify), Report(Battery(10)));
        Assert.Equal(new PeripheralBattery(50, null), battery); // not the queued 10 %
        Assert.Equal(RequestFrame, Assert.Single(sent));
    }

    [Fact]
    public void Akg_AsksAgainOnce()
    {
        var n = 0;
        var (battery, sent, _) = Read(Akg, "AKG N9 Hybrid",
            _ => ++n == 1 ? new[] { Report(Battery(77)), Report(Notify, Battery(33)) } : new[] { Report(AckFrame), Report(Battery(64)) });
        Assert.Equal(new PeripheralBattery(64, null), battery);
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void Maxwell_ReadsTheNewestMarker_AndTheCableCharges()
    {
        var (battery, sent, _) = Read(MaxwellDongle, "Audeze Maxwell", r => r.SequenceEqual(RequestFrame) ? new[] { CapturedXbox } : Array.Empty<byte[]>());
        Assert.Equal(new PeripheralBattery(68, null), battery);
        Assert.Equal(RequestFrame, Assert.Single(sent));
        Assert.Equal(new PeripheralBattery(77, true), Read(MaxwellCable, "Audeze Maxwell", Each(_ => CapturedCableOff)).Battery);
        Assert.Equal(new PeripheralBattery(51, null), Read(MaxwellDongle, "Audeze Maxwell", _ => new[] { AckOnly, ResultOnly(51) }).Battery);
    }

    [Fact]
    public void Maxwell_DongleWithoutHeadset_IsNotAsked()
    {
        var lone = Device(Col(0x3329, 0x4B18, "mi_03", 0xFF13, 0x0001, 62, 62, 0, "Audeze Maxwell XBOX Dongle"));
        var (battery, sent, _) = Read(lone, "Audeze Maxwell", Each(_ => Answer51));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Empty(sent);
    }

    [Fact]
    public void FindResult_WalksTheFrames_WithoutNeedingTheAck()
    {
        // The captures above, plus derived frames (endorfy.cpp has no test): level 101 and a non-zero status.
        Assert.Equal(68, AirohaRaceBattery.FindResult(CapturedXbox));
        Assert.Equal(51, AirohaRaceBattery.FindResult(ResultOnly(51)));
        Assert.Null(AirohaRaceBattery.FindResult(AckOnly));
        Assert.Null(AirohaRaceBattery.FindResult(Other));
        Assert.Null(AirohaRaceBattery.FindResult(Report(Notify))); // a 5D of another id
        Assert.Null(AirohaRaceBattery.FindResult(ResultOnly(101)));
        Assert.Null(AirohaRaceBattery.FindResult(Hex("07 09 80 05 5D 05 00 D6 0C 01 00 32", 62))); // status not 0
    }

    // ReadPolled (endorfy.cpp's reader, no test there) over a scripted collection: `queued` is what report 07 holds before the request.
    static (int? Level, int Sent, long Ms) Polled(byte[][] queued, Func<byte[], IEnumerable<byte[]>> script)
    {
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        try
        {
            var hid = new ScriptedHid(Col(0x3329, 0x4B18, "mi_03", 0xFF13, 0x0001, 62, 62, 0), script);
            hid.Push(queued);
            var start = ScriptedHid.Clock;
            return (AirohaRaceBattery.ReadPolled(hid), hid.Sent.Count, ScriptedHid.Clock - start);
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    [Fact]
    public void ReadPolled_SkipsTheReportSeenBeforeTheRequest()
    {
        // Derived: the old 33 % is still in report 07 right after the request, then the new 60 % comes.
        var (level, sent, _) = Polled(new[] { ResultOnly(33) },
            r => r.SequenceEqual(RequestFrame) ? new[] { ResultOnly(33), ResultOnly(60) } : Array.Empty<byte[]>());
        Assert.Equal(60, level);
        Assert.Equal(1, sent);
        Assert.Equal(51, Polled(Array.Empty<byte[]>(), _ => new[] { AckOnly, Answer51 }).Level);
        // Only the old report, every time: taken on the last read.
        Assert.Equal(33, Polled(new[] { ResultOnly(33) }, _ => Enumerable.Repeat(ResultOnly(33), 12).ToArray()).Level);
        var (silent, _, ms) = Polled(Array.Empty<byte[]>(), _ => Array.Empty<byte[]>());
        Assert.Null(silent);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void OnlyThe62ByteDongleCollection_IsClaimed()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x0ECB, 0x20D9, "mi_03", 0xFF13, 0x0001, 64, 64, 0))));
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x3329, 0x4B19, "mi_03", 0x000C, 0x0001, 62, 62, 0))));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Akg, "AKG N9 Hybrid");
        Silent(MaxwellDongle, "Audeze Maxwell");
    }
}
