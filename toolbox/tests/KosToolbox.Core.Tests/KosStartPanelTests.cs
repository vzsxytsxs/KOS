using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Start's quick panel: its logic (shell\start\PanelCore.h) through KosStartCore.dll, as KosStartCoreTests.</summary>
public class KosStartPanelTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartPanelTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string Core = "KosStartCore.dll";
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelTrayButton(string? type, string? name);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelClockButton(string? type, string? name, int parts, int clocks);
    [DllImport(Core)] static extern int KosPanelTiles(int has, int[] output);
    [DllImport(Core)] static extern int KosPanelLook(int available, int locked, int on);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelBluetooth(string[] keys, string[] names, int[] flags, int[] batteries, int count, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelDefaultOut(string[] ids, int count, string id);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelApps(string[] paths, int[] flags, int[] volumes, int count, char[] output, int length);
    [DllImport(Core)] static extern int KosPanelBarValue(float x, float left, float width);
    [DllImport(Core)] static extern int KosPanelWheel(int value, int delta, ref int rest);
    [DllImport(Core)] static extern int KosPanelBarHandle(int value);
    [DllImport(Core, CharSet = CharSet.Ansi)] static extern int KosPanelListsVcp(string caps, uint code);
    [DllImport(Core)] static extern int KosPanelBrightnessShown(int own, int listed, int answered, uint max);
    [DllImport(Core)] static extern int KosPanelSilent(int asked, int read, int before);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelAppOut(string text, int back, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelOutTitle(string name, string detail, int form, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPanelScreenTitles(string[] names, int count, char[] output, int length);
    [DllImport(Core)] static extern int KosPanelPicture(byte[] head);
    [DllImport(Core)] static extern uint KosPanelToMonitor(int percent, uint max);
    [DllImport(Core)] static extern int KosPanelFromMonitor(uint value, uint max);
    [DllImport(Core)] static extern int KosPanelWrites(int[] events, int count, int[] output);
    [DllImport(Core)] static extern float KosPanelSlowGlide(float ms, double cost, bool held, out int drawings);
    [DllImport(Core)] static extern int KosPanelFrameNow(bool changed, bool midway, bool opening, bool held);
    [DllImport(Core)] static extern void KosPanelGlide(float from, float to, float ms, double midAt, float then, double[] times, int count, float[] values, out int busy);
    [DllImport(Core)] static extern int KosPanelReadNight(byte[] data, int size, out ulong stamp);
    [DllImport(Core)] static extern int KosPanelWriteNight(int on, ulong now, ulong there, ulong fileTime, byte[] output);
    [DllImport(Core)] static extern void KosPanelSpot(uint edge, int left, int top, int right, int bottom, int width, int height, int gap, out int x, out int y);

    // ---------- the tray's button ----------

    [Theory]
    [InlineData("SystemTray.OmniButton", "ControlCenterButton", true)]
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", false)] // the clock and the bell: the same type
    [InlineData("SystemTray.OmniButton", "", false)]
    [InlineData("SystemTray.NotifyIconView", "ControlCenterButton", false)]
    [InlineData("SystemTray.OmniButton2", "ControlCenterButton", false)]
    [InlineData("SystemTray.OmniButton", "controlcenterbutton", false)]
    [InlineData(null, "ControlCenterButton", false)]
    [InlineData("SystemTray.OmniButton", null, false)]
    public void Tray_OnlyTheNetworkVolumeBatteryButton(string? type, string? name, bool taken) => Assert.Equal(taken, KosPanelTrayButton(type, name) == 1);

    [Theory]
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", 1, 1, true)]
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", 2, 1, false)] // the bell beside the time: the same button
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", 1, 0, false)] // a part without the time: the bell alone, or another Windows
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", 0, 0, false)]
    [InlineData("SystemTray.OmniButton", "NotificationCenterButton", 2, 2, false)]
    [InlineData("SystemTray.OmniButton", "ControlCenterButton", 1, 1, false)]
    [InlineData("SystemTray.OmniButton2", "NotificationCenterButton", 1, 1, false)]
    [InlineData(null, null, 1, 1, false)]
    public void Clock_OnlyWhenNothingElseIsInItsButton(string? type, string? name, int parts, int clocks, bool taken) => Assert.Equal(taken, KosPanelClockButton(type, name, parts, clocks) == 1);

    // ---------- open and close ----------

    [DllImport(Core)] static extern int KosPanelPress(int shown, int hidden, ulong since, int want, int key);
    const int None = -1, Quick = 0, Calendar = 1, Opens = 0, Closes = 1, Switches = 2, Nothing = 3;

    [Theory]
    [InlineData(None, None, 99999, Calendar, 0, Opens)]
    [InlineData(Calendar, None, 99999, Calendar, 0, Closes)]
    [InlineData(Quick, None, 99999, Calendar, 0, Switches)] // one KOS panel open gives its place to the other
    [InlineData(Calendar, None, 99999, Quick, 0, Switches)]
    [InlineData(Calendar, None, 99999, Quick, 1, Switches)]
    [InlineData(None, Calendar, 100, Calendar, 0, Nothing)] // the click took the focus away, which closed it: not a reopen
    [InlineData(None, Quick, 100, Calendar, 0, Opens)] // it closed the other one: this one still opens
    [InlineData(None, Calendar, 100, Quick, 0, Opens)]
    [InlineData(None, Calendar, 301, Calendar, 0, Opens)]
    [InlineData(None, Quick, 100, Quick, 1, Opens)] // a shortcut takes no focus away
    public void Press_OpensClosesOrSwitches(int shown, int hidden, int since, int want, int key, int step) => Assert.Equal(step, KosPanelPress(shown, hidden, (ulong)since, want, key));

    // ---------- the blocks ----------

    const int Wifi = 0, Bluetooth = 1, Game = 2, Mic = 3, Hdr = 4, Vpn = 5, Night = 6;

    [Theory]
    [InlineData(0, new[] { Wifi, Bluetooth, Game })]
    [InlineData(1, new[] { Wifi, Bluetooth, Game, Mic })]
    [InlineData(2, new[] { Wifi, Bluetooth, Game, Hdr })]
    [InlineData(4, new[] { Wifi, Bluetooth, Game, Vpn })]
    [InlineData(8, new[] { Wifi, Bluetooth, Game, Night })]
    [InlineData(15, new[] { Wifi, Bluetooth, Game, Mic, Hdr, Vpn, Night })]
    public void Tiles_OnlyWhatThePcHas(int has, int[] expected)
    {
        var output = new int[8];
        Assert.Equal(expected, output[..KosPanelTiles(has, output)]);
    }

    [Theory]
    [InlineData(1, 0, 0, 0)] // off
    [InlineData(1, 0, 1, 1)] // on
    [InlineData(1, 1, 1, 2)] // bthserv disabled by KOS: locked, whatever the radio says
    [InlineData(0, 1, 0, 2)]
    [InlineData(0, 0, 0, 3)] // no such radio: grey
    public void Tiles_TheLook(int available, int locked, int on, int look) => Assert.Equal(look, KosPanelLook(available, locked, on));

    // ---------- Bluetooth ----------

    static string[] Devices(params (string Key, string Name, int Flags, int Battery)[] d)
    {
        var output = new char[4096];
        var n = KosPanelBluetooth([.. d.Select(x => x.Key)], [.. d.Select(x => x.Name)], [.. d.Select(x => x.Flags)], [.. d.Select(x => x.Battery)], d.Length, output, output.Length);
        var lines = new string(output, 0, Array.IndexOf(output, '\0')).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(n, lines.Length);
        return lines;
    }

    [Fact]
    public void Bluetooth_TheConnectedOnesFirst_ThenByName_AndNoNamelessOne() =>
        Assert.Equal(["p|1|0|64", "z|1|1|-1", "a|0|0|-1", "c|0|1|-1"],
            Devices(("c", "caixa", 2, -1), ("z", "Zumbido", 3, -1), ("a", "Aparelho", 0, -1), ("n", "", 1, 50), ("p", "Controle", 1, 64)));

    [Fact]
    public void Bluetooth_ADevicePairedBothWaysIsOne_WithWhatEitherWayKnows() =>
        Assert.Equal(["x|1|1|80"], Devices(("x", "Fone", 2, -1), ("x", "Fone LE", 1, 80)));

    // ---------- sound ----------

    [Fact]
    public void Sound_TheOutputInUse()
    {
        string[] ids = ["{a}", "{b}"];
        Assert.Equal(1, KosPanelDefaultOut(ids, 2, "{b}"));
        Assert.Equal(-1, KosPanelDefaultOut(ids, 2, "{gone}"));
        Assert.Equal(-1, KosPanelDefaultOut(["", "{b}"], 2, "")); // no default at all: never an endpoint without an id
        Assert.Equal(-1, KosPanelDefaultOut([], 0, "{a}"));
    }

    static string[] Apps(params (string Path, int Flags, int Volume)[] s)
    {
        var output = new char[8192];
        KosPanelApps([.. s.Select(x => x.Path)], [.. s.Select(x => x.Flags)], [.. s.Select(x => x.Volume)], s.Length, output, output.Length);
        return new string(output, 0, Array.IndexOf(output, '\0')).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void Sound_OneBarPerProgramThatPlays()
    {
        Assert.Equal(["Browser.exe|80|0", "Music.exe|40|1"], Apps(
            (@"C:\m\Music.exe", 1 | 4, 40),
            (@"C:\b\Browser.exe", 1 | 4, 30), (@"c:\B\browser.EXE", 1, 80), // two sessions of one program: the loudest, mute only when both are
            (@"C:\q\Quiet.exe", 0, 50),                                     // open, not playing
            ("", 1, 50),                                                    // a program that can't be read
            (@"C:\w\System.exe", 1 | 2, 50),                                // Windows' own sounds
            (@"C:\k\KosReplay.exe", 1, 100)).Select(l => l.Replace("browser.EXE", "Browser.exe")));
        Assert.Equal(24, Apps([.. Enumerable.Range(0, 40).Select(i => ($@"C:\{i}\a{i}.exe", 1, 10))]).Length);
    }

    [Theory]
    [InlineData("Speakers", "2- Pantera Pro V2", 1, "Pantera Pro V2")]
    [InlineData("Headphones", "Soundcore Life Q30", 3, "Soundcore Life Q30")]
    [InlineData("Odyssey G40B", "High Definition Audio Device", 9, "Odyssey G40B")] // a screen's own
    [InlineData("Speakers", "7.1 Surround", 1, "7.1 Surround")]
    [InlineData("Speakers", "2- ", 1, "2- ")]
    [InlineData("Speakers", "", 1, "Speakers")]
    public void Sound_TheNameOnTheVolumeBar(string name, string detail, int form, string shown)
    {
        var o = new char[256];
        Assert.Equal(shown, new string(o, 0, KosPanelOutTitle(name, detail, form, o, o.Length)));
    }

    [Fact]
    public void Sound_AnAppsOwnOutput_AsWindowsNamesIt_AndBack()
    {
        static string Name(string text, bool back) { var o = new char[512]; return new string(o, 0, KosPanelAppOut(text, back ? 1 : 0, o, o.Length)); }
        const string id = "{0.0.0.00000000}.{d59ef449-0000-4000-8000-000000000001}";
        const string name = @"\\?\SWD#MMDEVAPI#" + id + "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        Assert.Equal(name, Name(id, false));
        Assert.Equal(id, Name(name, true));
        Assert.Equal("", Name("", false)); // Windows' default
        Assert.Equal("", Name("", true));
        Assert.Equal("", Name(id, true));  // not a name of that kind
        Assert.Equal("", Name(name.Replace("e6327cad", "2eef81be"), true)); // a microphone's
    }

    [Theory]
    [InlineData("FF D8 FF E0 00 10 4A 46", 1)]
    [InlineData("89 50 4E 47 0D 0A 1A 0A", 2)]
    [InlineData("42 4D 36 00 0C 00 00 00", 3)]
    [InlineData("89 50 4E 47 0D 0A 1A 0B", 0)] // nearly a PNG
    [InlineData("47 49 46 38 39 61 01 00", 0)] // GIF, WebP, TIFF and the rest: no cover
    [InlineData("52 49 46 46 24 00 00 00", 0)]
    [InlineData("49 49 2A 00 08 00 00 00", 0)]
    public void Media_OnlyPicturesWindowsOwnDecodersRead(string head, int kind) => Assert.Equal(kind, KosPanelPicture(Hex(head)));

    // ---------- the bars ----------

    [Theory]
    [InlineData(16, 0)]
    [InlineData(-500, 0)]
    [InlineData(184, 50)]
    [InlineData(352, 100)]
    [InlineData(900, 100)]
    public void Bar_TheValueUnderThePointer(float x, int value) => Assert.Equal(value, KosPanelBarValue(x, 16, 336));

    [Fact]
    public void Bar_TheWheel_TwoANotch_KeepsSmallPieces_AndStopsAtTheEnds()
    {
        var rest = 0;
        Assert.Equal(52, KosPanelWheel(50, 120, ref rest));
        Assert.Equal(48, KosPanelWheel(50, -120, ref rest));
        Assert.Equal(100, KosPanelWheel(99, 120, ref rest));
        Assert.Equal(0, KosPanelWheel(1, -120, ref rest));
        Assert.Equal(0, rest);
        int value = 50;
        for (var i = 0; i < 8; i++) value = KosPanelWheel(value, 15, ref rest); // a touchpad: 8 x 15 is one notch
        Assert.Equal(52, value);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    [InlineData(86, true)]
    [InlineData(87, false)]
    public void Bar_TheHandleNeverCoversTheIconOrTheNumber(int value, bool shown) => Assert.Equal(shown, KosPanelBarHandle(value) == 1);

    // ---------- brightness ----------

    [Theory]
    [InlineData("(prot(monitor)type(LCD)cmds(01 02 03)vcp(02 04 10 12 60(11 12 0F))mccs_ver(2.1))", true)]
    [InlineData("(vcp(02 04 12 60(0F 10 11)))", false)] // 10 is an input of code 60 there, not a code
    [InlineData("(VCP(0210 10))", true)]
    [InlineData("(cmds(10 12))", false)]                // not in the vcp part
    [InlineData("(vcp(02 04)window(10))", false)]
    [InlineData("vcp(02 04", false)]                    // cut
    [InlineData("", false)]
    public void Brightness_OnlyAMonitorThatListsTheCode(string caps, bool listed) => Assert.Equal(listed, KosPanelListsVcp(caps, 0x10) == 1);

    [Theory]
    [InlineData(1, 0, 1, 100u, true)]   // a laptop's own panel
    [InlineData(1, 0, 0, 100u, false)]  // it didn't say its brightness
    [InlineData(0, 1, 1, 80u, true)]    // a monitor that lists it and answers
    [InlineData(0, 0, 1, 100u, false)]  // not listed: never shown (nor written)
    [InlineData(0, 1, 0, 100u, false)]  // no answer
    [InlineData(0, 1, 1, 0u, false)]    // a range of nothing
    public void Brightness_WhenTheBarShows(int own, int listed, int answered, uint max, bool shown) => Assert.Equal(shown, KosPanelBrightnessShown(own, listed, answered, max) == 1);

    [Theory]
    [InlineData(50, 0, 0, true)]    // asked 50, still says 0: its answer means nothing, 50 is shown
    [InlineData(50, 50, 0, false)]  // it says what was asked
    [InlineData(50, 48, 0, false)]  // or nearly (its own steps)
    [InlineData(1, 0, 0, false)]    // too close to tell
    [InlineData(-1, 0, 0, false)]   // nothing was written
    [InlineData(80, 60, 40, false)] // it moved, and stopped at its own limit: what it says counts
    public void Brightness_AMonitorThatAlwaysAnswersTheSame(int asked, int read, int before, bool silent) => Assert.Equal(silent, KosPanelSilent(asked, read, before) == 1);

    [Theory]
    [InlineData(new[] { "G40B" }, "|")]                                     // one screen: as before, without a name
    [InlineData(new[] { "G40B", "24G2" }, "G40B|24G2|")]
    [InlineData(new[] { "G40B", "24G2", "G40B" }, "G40B 1|24G2|G40B 2|")]   // two of a kind are told apart
    [InlineData(new string[0], "")]
    public void Brightness_OneBarPerScreen_NamedWhenThereAreMore(string[] names, string titles)
    {
        var o = new char[512];
        Assert.Equal(names.Length, KosPanelScreenTitles(names, names.Length, o, o.Length));
        Assert.Equal(titles, new string(o, 0, Array.IndexOf(o, '\0')));
    }

    [Fact]
    public void Brightness_InTheMonitorsOwnRange()
    {
        Assert.Equal(40u, KosPanelToMonitor(50, 80));
        Assert.Equal(255u, KosPanelToMonitor(100, 255));
        Assert.Equal(0u, KosPanelToMonitor(-5, 255));
        Assert.Equal(50, KosPanelFromMonitor(40, 80));
        Assert.Equal(100, KosPanelFromMonitor(300, 255)); // above its own maximum
        Assert.Equal(0, KosPanelFromMonitor(5, 0));
        for (var p = 0; p <= 100; p++) Assert.Equal(p, KosPanelFromMonitor(KosPanelToMonitor(p, 255), 255));
    }

    [Fact]
    public void Brightness_WritesSkipTheOnesInBetween_NeverTheLast()
    {
        const int ends = -1, readBack = 1000;
        static int[] Writes(params int[] events) { var output = new int[64]; return output[..KosPanelWrites(events, events.Length, output)]; }
        Assert.Equal([10, 40, readBack], Writes(10, 20, 30, 40, ends, ends));   // a drag while 10 is written: 20 and 30 skipped
        Assert.Equal([10, readBack], Writes(10, ends));
        Assert.Equal([10, 20, 30, readBack], Writes(10, 20, ends, 30, ends, ends)); // read back only after the last one
        Assert.Equal([10, 10, readBack], Writes(10, 90, 10, ends, ends));       // back where it started: written, 90 never was
    }

    // ---------- motion ----------

    static (float[] Values, bool Busy) Glide(float from, float to, float ms, double[] times, double midAt = -1, float then = 0)
    {
        var values = new float[times.Length];
        KosPanelGlide(from, to, ms, midAt, then, times, times.Length, values, out var busy);
        return (values, busy == 1);
    }

    [Theory] // opening 120, closing copy 90 (the menu's), a page, a block, a bar and the media card 100, the hover 80
    [InlineData(120)]
    [InlineData(100)]
    [InlineData(80)]
    public void Motion_StartMiddleAndEnd(float ms)
    {
        var (v, busy) = Glide(0, 1, ms, [0, ms / 2, ms]);
        Assert.Equal(0, v[0]);
        Assert.Equal(0.875f, v[1], 3); // ease out: most of the way at half the time
        Assert.Equal(1, v[2]);
        Assert.False(busy);            // and nothing is drawn any more
        Assert.True(Glide(0, 1, ms, [ms - 1]).Busy);
    }

    [Fact]
    public void Motion_ANewOneMidwayLeavesFromWhatIsOnScreen()
    {
        var before = Glide(0, 100, 100, [50]).Values[0];
        var (v, _) = Glide(0, 100, 100, [50, 60, 150], 50, 20);
        Assert.Equal(before, v[0], 3);     // no jump
        Assert.InRange(v[1], 20, before);  // on its way back already
        Assert.Equal(20, v[2]);            // 100 ms after the new one, not after the first
    }

    [Fact]
    public void Motion_NoneWhenAnimationsAreOff()
    {
        var (v, busy) = Glide(0, 100, 0, [0]);
        Assert.Equal(100, v[0]);
        Assert.False(busy);
    }

    [Theory] // drawn by the processor on a busy PC, one drawing can outlast the whole movement: its end is still drawn
    [InlineData(80, 2, false, 41)]
    [InlineData(80, 30, false, 4)]
    [InlineData(80, 200, false, 2)]
    [InlineData(0, 5, true, 1)] // a dragged bar: a drawing doesn't ask for the next, whose frame messages would keep the mouse's waiting
    public void Motion_EndsDrawnHoweverSlowTheDrawing(float ms, double cost, bool held, int expected)
    {
        Assert.Equal(1, KosPanelSlowGlide(ms, cost, held, out var drawings));
        Assert.Equal(expected, drawings);
    }

    [Theory] // 0 nothing, 1 the picture only moves, 2 drawn again
    [InlineData(false, false, false, true, 0)] // a bar held still
    [InlineData(true, false, false, true, 2)]  // it moved
    [InlineData(false, true, false, true, 2)]  // a part still on its way
    [InlineData(false, false, true, true, 1)]  // the opening
    [InlineData(false, false, false, false, 1)] // the opening's last place
    public void Motion_WhatAFrameDoes(bool changed, bool midway, bool opening, bool held, int expected) => Assert.Equal(expected, KosPanelFrameNow(changed, midway, opening, held));

    // ---------- night light ----------

    static byte[] Hex(string text) => Convert.FromHexString(text.Replace(" ", ""));
    // Written by Windows 11 26H2's own Settings (this PC, 2026-12-24): on, off, and a night light never used.
    const string NightOn = "43 42 01 00 0A 02 01 00 2A 06 94 9A B5 D9 06 2A 2B 0E 15 43 42 01 00 10 00 D0 0A 02 C6 14 C9 8F E4 D7 EB F8 E4 EE 01 00 00 00 00";
    const string NightOff = "43 42 01 00 0A 02 01 00 2A 06 96 9A B5 D9 06 2A 2B 0E 13 43 42 01 00 D0 0A 02 C6 14 8D F6 CE E1 EB F8 E4 EE 01 00 00 00 00";
    const string NightNever = "43 42 01 00 0A 02 01 00 2A 06 C3 C9 80 D8 06 2A 2B 0E 05 43 42 01 00 00 00 00 00";

    [Fact]
    public void Night_ReadsWindowsOwnRecords()
    {
        Assert.Equal(1, KosPanelReadNight(Hex(NightOn), Hex(NightOn).Length, out var on));
        Assert.Equal(0, KosPanelReadNight(Hex(NightOff), Hex(NightOff).Length, out var off));
        Assert.Equal(0, KosPanelReadNight(Hex(NightNever), Hex(NightNever).Length, out _));
        Assert.Equal(2ul, off - on); // two seconds between them
    }

    [Theory]
    [InlineData("43 42 01 00 0A 02 01 00 2A 06 8B E2 F6 94 11 2A 2B 0E 06 43 42 01 00 01 00 00 00 00")]        // the per-device record: another one
    [InlineData("43 42 01 00 0A 02 01 00 2A 06 94 9A B5 D9 06 2A 2B 0E 14 43 42 01 00 10 00 D0 0A 02 C6 14 C9 8F E4 D7 EB F8 E4 EE 01 00 00 00 00")] // a wrong length
    [InlineData("44 42 01 00 0A 02 01 00 2A 06 C3 C9 80 D8 06 2A 2B 0E 05 43 42 01 00 00 00 00 00")]
    [InlineData("43 42 01 00 0A 02 01 00 2A 06 C3")]
    [InlineData("")]
    public void Night_AnUnknownFormatHidesTheBlock(string record) => Assert.Equal(-1, KosPanelReadNight(Hex(record), Hex(record).Length, out _));

    [Fact]
    public void Night_WritesTheRecordWindowsWould()
    {
        var output = new byte[256];
        // The same moments give Windows' own bytes.
        Assert.Equal(1, KosPanelReadNight(Hex(NightOn), Hex(NightOn).Length, out var on));
        var n = KosPanelWriteNight(1, on, 0, FileTime(NightOn, 30), output);
        Assert.Equal(Hex(NightOn), output[..n]);
        Assert.Equal(0, KosPanelReadNight(Hex(NightOff), Hex(NightOff).Length, out var off));
        n = KosPanelWriteNight(0, off, 0, FileTime(NightOff, 28), output);
        Assert.Equal(Hex(NightOff), output[..n]);
        // Newer than the record there, even with a clock set back: Windows drops an older one.
        n = KosPanelWriteNight(1, 1000, 5000, 1, output);
        Assert.Equal(1, KosPanelReadNight(output, n, out var stamp));
        Assert.Equal(5001ul, stamp);
    }

    static ulong FileTime(string record, int at)
    {
        ulong value = 0;
        var b = Hex(record);
        for (var shift = 0; ; shift += 7, at++) { value |= (ulong)(b[at] & 0x7F) << shift; if ((b[at] & 0x80) == 0) return value; }
    }

    // ---------- where it goes ----------

    [Theory] // edge: 0 left, 1 top, 2 right, 3 bottom; a 400 x 500 panel, 12 away
    [InlineData(3, 0, 0, 1920, 1032, 1508, 520)]
    [InlineData(1, 0, 48, 1920, 1080, 1508, 60)]
    [InlineData(0, 60, 0, 1920, 1080, 72, 568)]
    [InlineData(2, 0, 0, 1860, 1080, 1448, 568)]
    [InlineData(3, -1280, 0, 0, 480, -412, 0)] // a low screen: from its top, on that monitor
    public void Spot_ByTheTraysEndOfTheTaskbar(uint edge, int left, int top, int right, int bottom, int x, int y)
    {
        KosPanelSpot(edge, left, top, right, bottom, 400, 500, 12, out var px, out var py);
        Assert.Equal((x, y), (px, py));
    }
}
