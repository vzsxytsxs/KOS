using KosToolbox.Core.Latency;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using Sample = KosToolbox.Core.Latency.PadButtons;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's controllers (phase 26d): the light bar option of a DualSense and a DualShock 4 (which colour, when a report is sent,
/// the reports themselves on a cable and over Bluetooth, from their bytes), and the controller test (the toolbox's own measures, the
/// lines the app is sent, the way out). No controller is opened: the reports go to a transport of the test's.
/// </summary>
public sealed class CouchControllersTests
{
    // ---- the light bar: which colour

    [Theory]
    [InlineData(LightMode.Own, 3, 80, 0x112233, null)]
    [InlineData(LightMode.Off, 3, 80, 0x112233, 0)]            // off is black, sent: not the controller's own
    [InlineData(LightMode.Fixed, 1, -1, null, 0xFF0000)]
    [InlineData(LightMode.Fixed, 7, 5, 0x112233, 0xFFFFFF)]   // neither the battery nor the game changes the one colour
    [InlineData(LightMode.Battery, 0, -1, null, null)]        // not known yet: nothing is sent
    [InlineData(LightMode.Battery, 0, 0, null, 0xFF0000)]
    [InlineData(LightMode.Battery, 0, 15, null, 0xFF0000)]    // red where the low battery notice is given
    [InlineData(LightMode.Battery, 0, 16, null, 0xFFC000)]
    [InlineData(LightMode.Battery, 0, 50, null, 0xFFC000)]
    [InlineData(LightMode.Battery, 0, 51, null, 0x00FF00)]
    [InlineData(LightMode.Battery, 0, 100, 0x112233, 0x00FF00)]
    [InlineData(LightMode.Game, 2, 90, null, null)]           // no game runs, or it has no colour: the controller's own light
    [InlineData(LightMode.Game, 2, 90, 0x0040FF, 0x0040FF)]
    [InlineData(LightMode.Game, 2, 90, 0x7F0040FF, 0x0040FF)] // only a colour's 24 bits are ever sent
    public void TheLightBarsColour_IsWhatTheOptionSays(LightMode mode, int color, int percent, int? game, int? wanted) =>
        Assert.Equal(wanted, new CouchLight(mode, color).Wanted(percent, game));

    [Fact]
    public void AReportIsSentOnlyWhenTheColourChanges_AndNeverToGiveBackALightTheControllerStillHas()
    {
        Assert.False(CouchLight.Changes(CouchLight.Untouched, null)); // just connected, the controller's own: nothing is written to it
        Assert.True(CouchLight.Changes(CouchLight.Untouched, 0xFF0000));
        Assert.False(CouchLight.Changes(0xFF0000, 0xFF0000));         // the same colour again: a DualSense would blink at each
        Assert.True(CouchLight.Changes(0xFF0000, 0x00FF00));
        Assert.True(CouchLight.Changes(0xFF0000, null));              // back to the controller's own: its light is given back
        Assert.False(CouchLight.Changes(CouchLight.Own, null));
        Assert.True(CouchLight.Changes(CouchLight.Own, 0));           // black is a colour (the light off), not "its own"
    }

    [Theory]
    [InlineData(null, null, LightMode.Own, 0)]
    [InlineData(1, 0, LightMode.Fixed, 0)]                     // the numbers already kept mean what they did
    [InlineData(2, 0, LightMode.Battery, 0)]
    [InlineData(3, 7, LightMode.Game, 7)]
    [InlineData(4, 0, LightMode.Off, 0)]
    [InlineData(5, 8, LightMode.Own, 0)]
    [InlineData(-1, -1, LightMode.Own, 0)]
    public void TheOption_IsOnlyOneOfItsValues_WhateverTheRegistryHas(int? mode, int? color, LightMode isMode, int isColor) =>
        Assert.Equal(new CouchLight(isMode, isColor), CouchLight.From(mode, color));

    [Fact]
    public void TheOption_IsKeptInTheCouchsKey_AndReadBack()
    {
        var path = @"Software\TheKOS\Tests\CouchLight-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.Equal(new CouchLight(LightMode.Own, 0), CouchLight.Read(path)); // nothing chosen yet
            Assert.True(new CouchLight(LightMode.Battery, 5).Save(path));
            Assert.Equal(new CouchLight(LightMode.Battery, 5), CouchLight.Read(path));
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)!;
            Assert.Equal((2, 5), ((int)key.GetValue("LightBar")!, (int)key.GetValue("LightBarColor")!)); // what the toolbox's card writes too
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }

    [Theory]
    [InlineData("light\t0", 0)]
    [InlineData("light\t15", 15)]
    [InlineData("light\t39", 39)]
    public void TheLightBarsLine_IsTaken_InItsRange(string line, int value) => Assert.Equal(new CouchVerb(CouchVerbKind.Light, "", value), CouchVerb.Parse(line));

    [Theory]
    [InlineData("light")]
    [InlineData("light\t40")]
    [InlineData("light\t-1")]
    [InlineData("light\t1\t2")]
    [InlineData("light\tff0000")] // never a colour of the app's: a place in the engine's own list
    [InlineData("padtest")]
    [InlineData("padtest\t2")]
    [InlineData("game-set\t10")]
    public void ALineOutOfItsRange_IsRefused(string line) => Assert.Null(CouchVerb.Parse(line));

    [Fact]
    public void TheLightBarsLineToTheApp_SaysTheModeAndTheColoursPlace() => Assert.Equal("light\t2\t5", CouchLines.Light(new CouchLight(LightMode.Battery, 5)));

    // ---- the light bar: the reports, from their bytes

    sealed class Wire(HidCollection c) : IHidTransport
    {
        public readonly List<(byte Id, byte[] Report)> Sent = [];
        public int FeatureReads;
        public HidCollection Collection => c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) => Assert.Fail("a feature report was written");
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length) => Assert.Fail("a feature report was written");
        public byte[] GetFeature(byte id) { FeatureReads++; return new byte[41]; }
        public byte[] GetFeature(byte id, int length) { FeatureReads++; return new byte[length]; }
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) => Sent.Add((id, p.ToArray()));
        public byte[]? Read(int t = 500) => null;
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() { }
    }

    static Wire Pad(ushort pid, bool bluetooth) =>
        new(new HidCollection($"pad-couch-{pid:x4}", 0x054C, pid, 0x0100, 0x01, 0x05, bluetooth ? 78 : 64, bluetooth ? 78 : 48, 41, "Wireless Controller", null, bluetooth));

    /// <summary>The CRC a PlayStation controller checks on a Bluetooth output report: CRC-32 of 0xA2, the report's id and its
    /// first 73 bytes, in the report's last four (little endian). Computed here by itself, not by the code under test.</summary>
    static bool CrcHolds(byte id, byte[] report)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in (byte[])[0xA2, id, .. report[..73]])
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1;
        }
        return report.Length == 77 && BitConverter.ToUInt32(report, 73) == ~crc;
    }

    [Fact]
    public void ADualShock4OnItsCable_IsSentReport05_WithTheColour_AndNothingElseFlagged()
    {
        var wire = Pad(0x09CC, false);
        PlayStationDriver.WriteLightBar(wire, 0x09CC, false, 0x12AB34);
        var (id, r) = Assert.Single(wire.Sent);
        Assert.Equal((0x05, 31), (id, r.Length));
        Assert.Equal(0x06, r[0]);                                   // light bar and its blink (none): the rumble's flag is not set
        Assert.Equal((0x12, 0xAB, 0x34), (r[5], r[6], r[7]));
        Assert.All(r.Where((_, i) => i is not (0 or 5 or 6 or 7)), b => Assert.Equal(0, b));
        Assert.Equal(0, wire.FeatureReads);                         // only over Bluetooth is the controller asked for its full reports
    }

    [Fact]
    public void ADualShock4OverBluetooth_IsSentReport11_WithTheColour_AndItsCrc()
    {
        var wire = Pad(0x09CC, true);
        PlayStationDriver.WriteLightBar(wire, 0x09CC, true, 0x12AB34);
        var (id, r) = Assert.Single(wire.Sent);
        Assert.Equal((0x11, 77), (id, r.Length));
        Assert.Equal((0x06, 0x12, 0xAB, 0x34), (r[2], r[7], r[8], r[9]));
        Assert.True(CrcHolds(0x11, r));
        r[8] ^= 1;
        Assert.False(CrcHolds(0x11, r)); // the check here is one a changed byte fails
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADualSense_IsSentTheSetupThenTheColour_OnItsCableReport02_OverBluetoothReport31WithItsCrc(bool bluetooth)
    {
        var wire = Pad(0x0CE6, bluetooth);
        PlayStationDriver.WriteLightBar(wire, 0x0CE6, bluetooth, 0x12AB34);
        Assert.Equal(2, wire.Sent.Count);
        var at = bluetooth ? 2 : 0; // over Bluetooth the same fields come after the sequence byte and the tag
        Assert.All(wire.Sent, s => Assert.Equal((bluetooth ? 0x31 : 0x02, bluetooth ? 77 : 47), (s.Id, s.Report.Length)));
        var (setup, colour) = (wire.Sent[0].Report, wire.Sent[1].Report);
        Assert.Equal((0x02, 0x02, 0x00), (setup[at + 38], setup[at + 41], setup[at + 1]));  // light bar setup: its own light out; no colour flagged
        Assert.Equal((0x04, 0x12, 0xAB, 0x34), (colour[at + 1], colour[at + 44], colour[at + 45], colour[at + 46]));
        Assert.Equal(0, colour[at + 38]);
        if (!bluetooth) return;
        Assert.All(wire.Sent, s => Assert.Equal(0x10, s.Report[1]));                       // the tag
        Assert.NotEqual(setup[0] >> 4, colour[0] >> 4);                                    // the sequence counts up
        Assert.All(wire.Sent, s => Assert.True(CrcHolds(0x31, s.Report)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TurnedOff_ADualSenseIsToldToShowItsOwnLightAgain_InOneReport(bool bluetooth)
    {
        var wire = Pad(0x0CE6, bluetooth);
        PlayStationDriver.WriteLightBar(wire, 0x0CE6, bluetooth, null);
        var (id, r) = Assert.Single(wire.Sent);
        var at = bluetooth ? 2 : 0;
        Assert.Equal(bluetooth ? 0x31 : 0x02, id);
        Assert.Equal((0x02, 0x01, 0x00), (r[at + 38], r[at + 41], r[at + 1])); // light bar setup: light on; no colour flagged
        if (bluetooth) Assert.True(CrcHolds(0x31, r));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TurnedOff_ADualShock4IsSentTheBlueItShowsByItself(bool bluetooth)
    {
        var wire = Pad(0x09CC, bluetooth);
        PlayStationDriver.WriteLightBar(wire, 0x09CC, bluetooth, null);
        var r = Assert.Single(wire.Sent).Report;
        var at = bluetooth ? 7 : 5;
        Assert.Equal((0x00, 0x00, 0x40), (r[at], r[at + 1], r[at + 2]));
        if (bluetooth) Assert.True(CrcHolds(0x11, r));
    }

    // ---- the controller test

    static PadSample At(double lx, double ly, Sample buttons = Sample.None, double rx = 0, double ry = 0, double l2 = 0, double r2 = 0) => new(0, lx, ly, rx, ry, l2, r2, buttons);

    [Fact]
    public void TheLiveLine_SaysTheSticksTheTriggersAndTheButtons_InThousandths()
    {
        Assert.Equal("padtest\t500\t-1000\t0\t250\t1000\t2\t" + (uint)(Sample.A | Sample.Up),
            CouchPadTest.Live(At(0.5, -1, Sample.A | Sample.Up, 0, 0.25, 1, 0.0021)));
        Assert.Equal("padtest\t1000\t-1000\t0\t0\t0\t0\t0", CouchPadTest.Live(At(7, double.NegativeInfinity))); // never past the ends
        Assert.Equal("padtest\t0\t0\t0\t0\t0\t0\t0", CouchPadTest.Live(At(double.NaN, 0)));
    }

    [Fact]
    public void AfterTheRestTime_TheSticksRestIsTheToolboxsMeasure_SentOnce()
    {
        var test = new CouchPadTest();
        var all = new List<string>();
        var left = new List<(double, double)>();
        for (long ms = 1000; ms <= 1000 + ControllerTest.RestMs + 200; ms += 10)
        {
            var x = ms % 20 == 0 ? 0.04 : 0.02; // a left stick that sits a little to the right and wanders
            if (ms <= 1000 + ControllerTest.RestMs) left.Add((x, -0.01));
            all.AddRange(test.Step(At(x, -0.01), ms, out var done));
            Assert.False(done);
        }
        var rest = Assert.Single(all, l => l.StartsWith("padrest\t"));
        Assert.Equal(CouchPadTest.Rest(ControllerTest.Rest(left), ControllerTest.Rest([(0, 0)])), rest);
        var fields = rest.Split('\t');
        Assert.Equal(9, fields.Length);
        Assert.Equal(("30", "-10"), (fields[1], fields[2]));                    // where it sits, in thousandths
        Assert.True(int.Parse(fields[4]) >= int.Parse(fields[3]));              // the dead zone suggested covers how far it went
        Assert.Equal(("0", "0", "0"), (fields[5], fields[6], fields[7]));       // the right stick never moved
        // nothing of the rest before its time: the first lines are live ones alone
        Assert.DoesNotContain(all.Take(all.IndexOf(rest)), l => !l.StartsWith("padtest\t"));
        Assert.True(all.IndexOf(rest) > 30);
    }

    [Fact]
    public void TheLiveLines_AreAtMostTwentyASecond_WhateverTheReadingsRate()
    {
        var test = new CouchPadTest();
        var live = 0;
        for (long ms = 0; ms < 1000; ms += 4) live += test.Step(At(0, 0), ms, out _).Count(l => l.StartsWith("padtest\t"));
        Assert.Equal(1000 / CouchPadTest.LiveMs, live);
    }

    [Fact]
    public void TheLogoButton_ShowsAsTestedOnItsFirstPress_AndLeavesTheTestOnTheSecond()
    {
        var test = new CouchPadTest();
        test.Step(At(0, 0), 0, out var done);
        // a press shorter than the lines' spacing still reaches the app
        test.Step(At(0, 0, Sample.Home), 10, out done);
        test.Step(At(0, 0), 20, out done);
        Assert.False(done);                                                        // the first press
        var line = Assert.Single(test.Step(At(0, 0), CouchPadTest.LiveMs, out done));
        Assert.EndsWith("\t" + (uint)Sample.Home, line);
        Assert.EndsWith("\t0", Assert.Single(test.Step(At(0, 0), 2 * CouchPadTest.LiveMs, out done))); // and it goes out again
        test.Step(At(0, 0, Sample.Home), 3000, out done);
        test.Step(At(0, 0, Sample.Home), 9000, out done);                          // held, however long: still one press
        Assert.False(done);                                                        // the second one ends on its release
        test.Step(At(0, 0), 9010, out done);
        Assert.True(done);
    }

    [Fact]
    public void OnlyBHeldForItsTime_LeavesTheTest_AndLettingGoStartsTheCountAgain()
    {
        var test = new CouchPadTest();
        bool done;
        test.Step(At(0, 0, Sample.A | Sample.Menu | Sample.Home), 0, out done);
        Assert.False(done);
        test.Step(At(0, 0, Sample.A), 5000, out done); // any other button, however long
        Assert.False(done);
        test.Step(At(0, 0, Sample.B), 6000, out done);
        test.Step(At(0, 0, Sample.B), 6000 + CouchPadTest.LeaveMs - 1, out done);
        Assert.False(done);                             // not yet
        test.Step(At(0, 0), 6000 + CouchPadTest.LeaveMs, out done);
        Assert.False(done);                             // let go just before
        test.Step(At(0, 0, Sample.B), 8000, out done);
        test.Step(At(0, 0, Sample.B | Sample.X), 8000 + CouchPadTest.LeaveMs, out done);
        Assert.True(done);
    }

    [Fact]
    public void APlayStationControllersWholeReading_IsTheOneTheToolboxsTestTakes()
    {
        // a DualShock 4 on its cable, report 1: the left stick right and up, cross and L1 down, R2 half way
        var report = new byte[64];
        (report[0], report[1], report[2], report[3], report[4]) = (0x01, 0xFF, 0x00, 0x80, 0x80);
        (report[5], report[6], report[9]) = (0x28, 0x01, 0x80); // hat released (8) with cross (0x20); L1; R2
        var full = PlayStationPad.Full(0x09CC, false, report)!.Value;
        Assert.Equal(ControllerTest.ParsePlayStation(PadKind.DualShock4, report, 0), full);
        Assert.True(full.Lx > 0.99 && full.Ly > 0.99);
        Assert.Equal(Sample.A | Sample.LeftShoulder, full.Buttons);
        Assert.InRange(full.R2, 0.49, 0.51);
        Assert.Null(PlayStationPad.Full(0x09CC, false, [0x05, 0, 0])); // not an input report of it
        Assert.Null(PlayStationPad.Full(0x1234, false, report));       // nor a controller of the two
    }

    // ---- the light bar's colour of a game, on its page

    [Fact]
    public void AGamesLightBarColour_IsKeptInItsEntry_AsOneOfTheColours_AndGreyWhileTheOptionIsNotByGame()
    {
        var config = new GovernorConfig();
        var none = CouchSheet.Read(null, [], SheetGrey.None);
        Assert.Equal(-1, none.Light);
        Assert.True(CouchSheet.Press(config, "Other.exe", none, SheetSetting.Light, up: true));
        var own = config.AutoGamemode.SettingsFor("Other.exe")!;
        Assert.Equal(CouchLight.Colors[0], own.LightBar);
        var first = CouchSheet.Read(own, [], SheetGrey.None);
        Assert.Equal(0, first.Light);
        Assert.EndsWith("\t-1\t-1\t0", CouchSheet.Line(first));                                   // HDR, vibrance, then the colour's place
        Assert.Equal(CouchLight.Colors.Length - 1, CouchSheet.Step(SheetSetting.Light, CouchLight.Colors.Length - 1, true, 0)); // stays at the last
        Assert.True(CouchSheet.Press(config, "Other.exe", first, SheetSetting.Light, up: false)); // back to none of its own
        Assert.Null(config.AutoGamemode.SettingsFor("Other.exe"));                                // and with nothing left the entry goes
        var grey = CouchSheet.Read(null, [], SheetGrey.NoLight);
        Assert.True(grey.IsGrey(SheetSetting.Light));
        Assert.False(grey.IsGrey(SheetSetting.Hdr));
        Assert.False(CouchSheet.Press(config, "Other.exe", grey, SheetSetting.Light, up: true));
        Assert.Null(config.AutoGamemode.PerGame);
    }
}
