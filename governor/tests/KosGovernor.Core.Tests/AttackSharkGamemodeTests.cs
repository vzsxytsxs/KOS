using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Gamemode's mouse settings on the Attack Shark X11 against a simulated receiver (the friend's reports, read on 2026-11-22): gamemode on
/// writes its values, gamemode off puts the saved reports back. A friend's engine failed every gamemode off here with an
/// IndexOutOfRangeException and left the mouse with gamemode's values.
/// </summary>
[Collection("PeripheralDriver statics")]
public sealed class AttackSharkGamemodeTests
{
    static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

    const string Version = "0B 08 01 07 00 00 00 00";
    const string Polling = "06 09 01 01 FE 00 00 00 00";
    const string Light = "05 0F 01 10 03 A8 CE 00 B9 01 03 02 46 00 00";
    const string Dpi = "04 38 01 00 00 3F 20 20 12 1C 38 4B 75 81 00 00 00 00 00 00 00 01 00 00 01 FF 00 00 00 FF 00 00 00 FF FF FF 00 00 FF FF FF 00 FF FF 40 00 FF FF FF 02 0F 5D 00 00 00 00";
    const string Buttons = "08 3B 01 02 00 00 03 00 00 04 00 00 01 00 00 01 00 00 0D 00 00 06 00 00 05 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 09 00 00 0A 00 00 00 3E";

    /// <summary>The receiver: reports by id, A0 grants, a write stored and acknowledged, heartbeats otherwise.</summary>
    sealed class Mouse
    {
        public readonly Dictionary<byte, byte[]> Reports = new()
        {
            [0x0B] = Hex(Version), [0x06] = Hex(Polling), [0x05] = Hex(Light), [0x04] = Hex(Dpi), [0x08] = Hex(Buttons),
        };
        public readonly Queue<byte[]> Events = new();
        public byte? Requested;
    }

    sealed class View(HidCollection c, Mouse m) : IHidTransport
    {
        public HidCollection Collection => c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) => throw new InvalidOperationException();
        public byte[] GetFeature(byte id) => throw new InvalidOperationException();
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length)
        {
            var report = HidBuffer.Build(id, p, length);
            if (id == AttackSharkCodec.ReadRequest) { m.Requested = p[0]; return; }
            m.Reports[id] = report;
            m.Events.Enqueue(new byte[] { 0x03, 0x55, 0x50, 0, id });
        }
        public byte[] GetFeature(byte id, int length)
        {
            if (id == AttackSharkCodec.ReadRequest) return new byte[] { 0xA0, (byte)(m.Requested is null ? 0 : 1), 0, 0, 0, 0, 0, 0 };
            m.Requested = null;
            return m.Reports[id][..length];
        }
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) => throw new NotSupportedException();
        public byte[]? Read(int t = 500) => m.Events.TryDequeue(out var e) ? e : new byte[] { 0x03, 0x55, 0x40, 0x01, 0x4B };
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() => m.Events.Clear();
    }

    static HidCollection Col(string hw, ushort page, ushort usage, int input, int feature) =>
        new($@"\\?\hid#vid_1d57&pid_fa60&{hw}#8&1&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", 0x1D57, 0xFA60, 0x1111, page, usage,
            input, 0, feature, "2.4G Wireless Device", Guid.NewGuid(), false);

    static AttackSharkDriver Driver(Mouse m)
    {
        PeripheralDriver.Delay = _ => { };
        PeripheralDriver.Opener = (c, _) => new View(c, m);
        return AttackSharkDriver.Claim(new HidDevice("x11", [Col("mi_01", 1, 2, 8, 0), Col("mi_02&col03", 0x0A, 0, 5, 0), Col("mi_02&col04", 0x0B, 0, 0, 134)]))!;
    }

    readonly List<string> _log = [];
    GamemodePeripheralState? _state;

    GamemodePeripheralHost Host(AttackSharkDriver d, GamemodePeripheralEntry gamemode) => new(
        drivers: () => [d],
        load: () => new GamemodePeripheral { Devices = [gamemode] },
        loadState: () => _state,
        saveState: s => _state = s,
        saveConfig: _ => { });

    static GamemodePeripheralEntry Everything() => new()
    {
        VendorId = 0x1D57, ProductId = 0xFA60, Name = "Attack Shark X11", Dpi = 1600, PollingHz = 1000, Effect = LightingEffect.Off, Brightness = 0,
        AngleSnap = true, Ripple = true, DebounceMs = 4,
    };

    [Fact]
    public void Gamemode_off_puts_the_X11_back_as_it_was()
    {
        var m = new Mouse();
        var d = Driver(m);
        var host = Host(d, Everything());
        host.Switch(true);
        Assert.NotEqual(Hex(Dpi), m.Reports[0x04][..0x38]);
        host.Switch(false);
        Assert.Equal(Hex(Dpi), m.Reports[0x04][..0x38]);
        Assert.Equal(Hex(Light), m.Reports[0x05][..0x0F]);
        Assert.Null(_state);
    }

    /// <summary>An empty or cut report is refused with a clear message, never indexed (an empty one threw IndexOutOfRangeException).</summary>
    [Fact]
    public void Restore_refuses_an_empty_or_cut_report()
    {
        var d = Driver(new Mouse());
        d.Read();
        Assert.Throws<ArgumentOutOfRangeException>(() => d.Restore([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.Restore([0x04, 0x38]));
        Assert.False(AttackSharkDriver.Restorable(Hex(Dpi)[..20]));
        Assert.True(AttackSharkDriver.Restorable(Hex(Dpi)));
    }

    /// <summary>
    /// A journal whose saved report can't be written back. Gamemode off no longer throws: the values read before gamemode go back instead
    /// (or a warning says it can't), the user is warned once, and the journal is cleared instead of failing every session.
    /// </summary>
    [Theory]
    [InlineData(0, true)] [InlineData(2, true)] [InlineData(20, true)] [InlineData(0, false)]
    public void An_unusable_saved_report_never_fails_gamemode_off_again(int bytes, bool decoded)
    {
        var m = new Mouse();
        var d = Driver(m);
        GamemodePeripheralHost.ResetWarnings();
        var warnings = Warnings();
        try
        {
            var host = Host(d, Everything());
            host.Switch(true);
            Assert.Equal(4, AttackSharkCodec.DecodeDebounceMs(m.Reports[0x05])); // gamemode's values really written
            var gamemodeDpi = m.Reports[0x04][..0x38];
            var before = _state!.Before[0];
            before.MouseDpiReport = before.MouseDpiReport![..bytes];
            if (!decoded) (before.Dpi, before.AngleSnap, before.Ripple) = (null, null, null);
            host.Switch(false);
            Assert.Null(_state); // nothing left asking for a restore
            Assert.Contains(warnings, w => w.Contains("DPI settings") && w.Contains(decoded ? "went back instead" : "can't be put back"));
            Assert.Equal(Hex(Light), m.Reports[0x05][..0x0F]); // the light's report still went back
            var stages = AttackSharkCodec.DecodeStages(m.Reports[0x04])!.Value;
            if (decoded) Assert.Equal(800, stages.Stages[stages.Active - 1]); // the active stage's DPI from before gamemode
            else Assert.Equal(gamemodeDpi, m.Reports[0x04][..0x38]); // nothing known to put back: left as gamemode wrote it, and said so
        }
        finally { GamemodePeripheralHost.ResetWarnings(); }
    }

    /// <summary>
    /// The friend's own journal, as the 2026-11-22 engine wrote it: no record of what gamemode left (Applied, After), no decoded values, an
    /// empty saved DPI report. The updated engine meets it at its start (recovery, before the tray exists) or at the next gamemode off:
    /// either way it is cleared, the light goes back, and the warning waits for the tray instead of being lost.
    /// </summary>
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void The_friends_old_journal_is_cleared_with_a_warning_that_reaches_the_tray(bool atEngineStart)
    {
        var m = new Mouse();
        var d = Driver(m);
        GamemodePeripheralHost.ResetWarnings();
        try
        {
            var host = Host(d, Everything());
            host.Switch(true);
            var before = _state!.Before[0];
            before.MouseDpiReport = [];
            (before.Dpi, before.AngleSnap, before.Ripple, before.DebounceMs, before.Brightness, before.Effect, before.Color) = (null, null, null, null, null, null, null);
            _state.Applied.Clear();
            _state.After.Clear();
            if (atEngineStart) host.RecoverAtStart(); else host.Switch(false); // the tray isn't up yet in either
            Assert.Null(_state);
            Assert.Equal(Hex(Light), m.Reports[0x05][..0x0F]);
            var shown = Warnings(); // the tray comes up: what was held is shown now
            Assert.Contains(shown, w => w.Contains("DPI settings") && w.Contains("maker's app"));
        }
        finally { GamemodePeripheralHost.ResetWarnings(); }
    }

    /// <summary>
    /// A setting the user changed during gamemode stays, value by value: a stage colour changed in the DPI report keeps that report as the
    /// user left it, while the active stage's DPI, angle snap and ripple, still as gamemode left them, go back one by one.
    /// </summary>
    [Fact]
    public void A_stage_colour_changed_during_gamemode_stays_while_the_DPI_angle_snap_and_ripple_go_back()
    {
        var m = new Mouse();
        var d = Driver(m);
        var host = Host(d, Everything());
        host.Switch(true);
        d.SetStageColor(3, 0x123456); // the user, in the game
        host.Switch(false);
        Assert.Null(_state);
        var stages = AttackSharkCodec.DecodeStages(m.Reports[0x04])!.Value;
        Assert.Equal(800, stages.Stages[stages.Active - 1]);
        d.Read();
        Assert.Equal((false, false), (d.Extras!.AngleSnap, d.Extras.Ripple));
        Assert.Equal(0x123456, d.Extras.StageColors[2]); // the user's colour stays
        Assert.NotEqual(Hex(Dpi), m.Reports[0x04][..0x38]);
    }

    /// <summary>A key response the mouse reports but doesn't take back (2 ms) is never a fallback: it would fail every gamemode off.</summary>
    [Fact]
    public void A_key_response_the_mouse_wont_take_back_is_not_used_as_a_fallback()
    {
        var m = new Mouse();
        var light = Hex(Light);
        light[10] = 1; // 2 ms
        m.Reports[0x05] = AttackSharkCodec.Seal(light);
        var d = Driver(m);
        GamemodePeripheralHost.ResetWarnings();
        try
        {
            var host = Host(d, Everything());
            host.Switch(true);
            Assert.Null(_state!.Before[0].DebounceMs);
            _state.Before[0].MouseLightReport = [];
            host.Switch(false);
            Assert.Null(_state); // cleared, not failing again at every gamemode off
        }
        finally { GamemodePeripheralHost.ResetWarnings(); }
    }

    /// <summary>
    /// A light whose saved report is unusable and whose only decoded value is a brightness above 0 (an effect the codec calls Other): nothing
    /// of it can be written, so the warning says it can't be put back, never that the values went back.
    /// </summary>
    [Fact]
    public void A_light_with_nothing_writable_to_fall_back_on_is_reported_as_not_put_back()
    {
        var m = new Mouse();
        var d = Driver(m);
        GamemodePeripheralHost.ResetWarnings();
        var warnings = Warnings();
        try
        {
            var host = Host(d, Everything());
            host.Switch(true);
            var before = _state!.Before[0];
            (before.MouseLightReport, before.Brightness, before.Effect, before.Color, before.DebounceMs) = ([], 50, null, null, null);
            host.Switch(false);
            Assert.Null(_state);
            Assert.Contains(warnings, w => w.Contains("light settings") && w.Contains("can't be put back"));
            Assert.DoesNotContain(warnings, w => w.Contains("light settings") && w.Contains("went back instead"));
        }
        finally { GamemodePeripheralHost.ResetWarnings(); }
    }

    List<string> Warnings()
    {
        var list = new List<string>();
        GamemodePeripheralHost.ShowWarnings((_, text) => list.Add(text));
        return list;
    }

    [Theory]
    [InlineData("AttackShark.exe", true)] [InlineData("lghub.exe", true)] [InlineData("iCUE.exe", true)] [InlineData("Spotify.exe", false)]
    public void Peripheral_makers_apps_stay_out_of_efficiency_mode(string name, bool kept) => Assert.Equal(kept, GamemodeSystem.NeverThrottled(name));
}
