using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The quick panel's logic (Panel\QuickPanelModel.cs): rows, keys, clicks, selection, scrolling, the exclusive full-screen
/// refusal, its settings, and the frame limit changed while gamemode is on.</summary>
public sealed class QuickPanelTests
{
    static readonly PanelData Data = new()
    {
        Gamemode = true, Profiles = ["Basic", "Competitive"], Profile = 0, FpsLimit = 144, Rtss = true, Volume = 40, Muted = false,
        Apps = [.. Enumerable.Range(1, 7).Select(i => new PanelApp($"a{i}", $"App {i}", 50, false))],
        Outputs = [new("o1", "Speakers", false), new("o2", "Headset", true)],
        Fps = 141, Cpu = 23, CpuTemp = 61, Gpu = -1, GpuTemp = 70, Recording = true, ReplayState = "Recording",
        Deck = [.. Enumerable.Range(1, 8).Select(i => new PanelButton($"d{i}", $"Button {i}"))], GpuOn = "Silent", GpuOff = null, GpuApplied = true,
    };

    static List<PanelRow> All(PanelData d) => QuickPanelModel.Rows(d, QuickPanelSettings.AllItems);

    [Fact]
    public void TheRowsFollowTheChosenPartsInTheirOrderWithAtMost5ProgramsAnd6Buttons()
    {
        var rows = All(Data);
        Assert.Equal(["gamemode", "profile", "fps-limit", "volume", "apps", "output", "readings", "clip", "screenshot", "deck", "gpu"], rows.Select(r => r.Item).Distinct());
        Assert.Equal(QuickPanelModel.MaxApps, rows.Count(r => r.Item == "apps"));
        Assert.Equal(QuickPanelModel.MaxDeck, rows.Count(r => r.Item == "deck"));
        Assert.Equal(["readings", "volume"], QuickPanelModel.Rows(Data, ["readings", "volume"]).Select(r => r.Item));
        Assert.Equal("Headset", rows.Single(r => r.Item == "output").Value);
        Assert.Equal("FPS 141 · CPU 23 % 61 °C · GPU 70 °C", rows.Single(r => r.Item == "readings").Value);
        Assert.Equal("No readings", QuickPanelModel.Readings(new PanelData()));
    }

    [Fact]
    public void WhatCantBeUsedNowIsShownButSkipped()
    {
        var rows = All(Data with { Rtss = false, Recording = false, ReplayState = "On: waits for gamemode", GpuOn = null, Profiles = ["Basic"], Volume = -1 });
        foreach (var item in new[] { "fps-limit", "clip", "gpu", "profile", "volume" }) Assert.False(rows.First(r => r.Item == item).Interactive, item);
        Assert.Equal("RTSS isn't installed", rows.Single(r => r.Item == "fps-limit").Value);
        Assert.Equal("On: waits for gamemode", rows.Single(r => r.Item == "clip").Value);
        Assert.False(All(Data with { FpsHeld = "Held off (anti-cheat mode)" }).Single(r => r.Item == "fps-limit").Interactive);
        Assert.False(rows.Single(r => r.Item == "readings").Interactive); // a reading is never selected
        // Up and Down skip all of them
        Assert.Equal(rows.FindIndex(r => r.Item == "apps"), QuickPanelModel.Move(rows, 0, PanelKey.Down));
        Assert.Equal(0, QuickPanelModel.Move(rows, -1, PanelKey.Home));
        Assert.Equal(rows.FindLastIndex(r => r.Item == "deck"), QuickPanelModel.Move(rows, 0, PanelKey.End));
        Assert.Equal(0, QuickPanelModel.Move(rows, 0, PanelKey.Up)); // nothing above: it stays
    }

    static PanelCommand? On(string item, PanelKey key, PanelData? d = null, string? id = null)
    {
        d ??= Data;
        var row = All(d).First(r => r.Item == item && (id is null || r.Id == id));
        return QuickPanelModel.Key(row, key, d);
    }

    [Fact]
    public void EachKeyAsksForWhatItsRowShows()
    {
        Assert.Equal(new PanelCommand(PanelAction.Gamemode, 0), On("gamemode", PanelKey.Enter));
        Assert.Equal(new PanelCommand(PanelAction.Gamemode, 1), On("gamemode", PanelKey.Enter, Data with { Gamemode = false }));
        Assert.Equal(new PanelCommand(PanelAction.Profile, 1), On("profile", PanelKey.Left)); // wraps around
        Assert.Equal(new PanelCommand(PanelAction.Profile, 1), On("profile", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.FpsLimit, 165), On("fps-limit", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.FpsLimit, 120), On("fps-limit", PanelKey.Left));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 45), On("volume", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 0), On("volume", PanelKey.Left, Data with { Volume = 3 }));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 100), On("volume", PanelKey.Right, Data with { Volume = 98 }));
        Assert.Equal(new PanelCommand(PanelAction.Mute, 1), On("volume", PanelKey.Enter));
        Assert.Equal(new PanelCommand(PanelAction.AppVolume, 45, "a2"), On("apps", PanelKey.Left, id: "a2"));
        Assert.Equal(new PanelCommand(PanelAction.AppMute, 1, "a2"), On("apps", PanelKey.Enter, id: "a2"));
        Assert.Equal(new PanelCommand(PanelAction.Output, 0, "o1"), On("output", PanelKey.Right)); // the one after the default, wrapping
        Assert.Equal(new PanelCommand(PanelAction.Clip), On("clip", PanelKey.Enter));
        Assert.Null(On("clip", PanelKey.Left));
        Assert.Equal(new PanelCommand(PanelAction.Deck, 0, "d3"), On("deck", PanelKey.Enter, id: "d3"));
        Assert.Equal(new PanelCommand(PanelAction.Gpu, 0), On("gpu", PanelKey.Enter)); // applied: back
        Assert.Null(On("clip", PanelKey.Enter, Data with { Recording = false })); // a row that can't be used does nothing
    }

    [Theory]
    [InlineData(0, 1, 30)]
    [InlineData(144, 1, 165)]
    [InlineData(100, 1, 120)]  // a limit set elsewhere steps to its neighbour
    [InlineData(100, -1, 90)]
    [InlineData(30, -1, 0)]    // down from the lowest: no limit
    [InlineData(0, -1, 0)]
    [InlineData(360, 1, 360)]
    [InlineData(500, -1, 360)]
    public void TheFrameLimitStepsThroughItsList(int now, int step, int next) => Assert.Equal(next, QuickPanelModel.NextFps(now, step));

    [Fact]
    public void ClicksHitTheArrowsTheBarAndTheRow()
    {
        var rows = All(Data);
        var (top, count) = (QuickPanelModel.HeaderHeight + QuickPanelModel.Pad, rows.Count);
        int Y(int row) { var y = top; for (var i = 0; i < row; i++) y += rows[i].Kind == PanelRowKind.Info ? QuickPanelModel.InfoHeight : QuickPanelModel.RowHeight; return y + 10; }
        var profile = rows.FindIndex(r => r.Item == "profile");
        var volume = rows.FindIndex(r => r.Item == "volume");
        Assert.Equal((profile, PanelPart.Previous, -1), QuickPanelModel.Hit(rows, 0, count, QuickPanelModel.ValueLeft + 5, Y(profile)));
        Assert.Equal((profile, PanelPart.Next, -1), QuickPanelModel.Hit(rows, 0, count, QuickPanelModel.Width - QuickPanelModel.Pad - 5, Y(profile)));
        Assert.Equal((profile, PanelPart.Row, -1), QuickPanelModel.Hit(rows, 0, count, 40, Y(profile)));
        var (left, right) = QuickPanelModel.Bar();
        Assert.Equal((volume, PanelPart.Bar, 50), QuickPanelModel.Hit(rows, 0, count, (left + right) / 2, Y(volume)));
        Assert.Equal((volume, PanelPart.Bar, 0), QuickPanelModel.Hit(rows, 0, count, left - 3, Y(volume)));  // just left of the bar: 0
        Assert.Equal((-1, PanelPart.None, -1), QuickPanelModel.Hit(rows, 0, count, 40, 5));                    // the header
        Assert.Equal((-1, PanelPart.None, -1), QuickPanelModel.Hit(rows, 0, count, 2, Y(volume)));             // the margin
        var readings = rows.FindIndex(r => r.Item == "readings");
        Assert.Equal((readings, PanelPart.None, -1), QuickPanelModel.Hit(rows, 0, count, 40, Y(readings)));
        // scrolled: the first row shown is at the top
        Assert.Equal(volume, QuickPanelModel.Hit(rows, volume, 3, 40, top + 10).Row);
    }

    [Fact]
    public void ALongPanelScrollsSoTheSelectionStaysInView()
    {
        var rows = All(Data);
        const int max = 300; // logical pixels: header, pads and 5 rows of 40
        var (height, n) = QuickPanelModel.Fit(rows, 0, max);
        Assert.True(height <= max);
        Assert.True(n is > 0 and < 20);
        var last = rows.Count - 1;
        var first = QuickPanelModel.Scroll(rows, 0, last, max);
        Assert.InRange(last, first, first + QuickPanelModel.Fit(rows, first, max).Count - 1);
        Assert.Equal(2, QuickPanelModel.Scroll(rows, first, 2, max)); // back up: as far as needed
        Assert.Equal(0, QuickPanelModel.Scroll(rows, 0, 1, max));     // already in view: no move
    }

    [Theory]
    [InlineData(3, true, "fullscreen optimizations are off for it")]
    [InlineData(3, false, "Play it borderless or windowed")]
    public void InExclusiveFullScreenItDoesntOpenAndSaysWhyAndHowBack(int state, bool fsoOff, string says)
    {
        var text = QuickPanelModel.Blocked(state, "Old Game", fsoOff);
        Assert.NotNull(text);
        Assert.Contains("Old Game", text);
        Assert.Contains(says, text);
        if (fsoOff) Assert.Contains("untick \"Fullscreen opt. off\"", text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)] // not present
    [InlineData(2)] // busy (a full-screen window that isn't exclusive)
    [InlineData(4)] // presentation mode
    [InlineData(5)] // accepts notifications
    public void AnyOtherStateOpensIt(int state) => Assert.Null(QuickPanelModel.Blocked(state, "Game", true));

    [Theory]
    [InlineData(@"C:\Program Files\KOS\engine\KosReplay.exe", true)]
    [InlineData(@"C:\Program Files\KOS\engine\kosreplay.EXE", true)]
    [InlineData(@"C:\Games\KosReplayer.exe", false)]
    [InlineData(@"C:\Games\MyKosReplay.exe", false)]
    [InlineData(@"C:\Games\Replay\Game.exe", false)]
    public void TheReplaysOwnCaptureIsNotAProgramPlayingSound(string path, bool own) => Assert.Equal(own, EngineAudio.IsOwnCapture(path));

    [Fact]
    public void ItsSettingsAreCheckedAndAnOlderConfigGetsThemWithAFreeKey()
    {
        var c = new GovernorConfig();
        Assert.Empty(QuickPanelSettings.Problems(c));
        Assert.True(c.Panel.Enabled);
        Assert.Equal(QuickPanelSettings.AllItems, c.Panel.Items);
        c.Panel.Items = ["volume", "volume"];
        Assert.Contains(QuickPanelSettings.Problems(c), p => p.Contains("each once"));
        c.Panel.Items = ["volume", "weather"];
        Assert.Contains(QuickPanelSettings.Problems(c), p => p.Contains("from its list"));
        c.Panel = null!;
        c.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7B }; // the user's gamemode key is Ctrl+Shift+F12
        QuickPanelSettings.Migrate(c);
        Assert.NotNull(c.Panel);
        Assert.False(Hotkeys.TakenElsewhere(c, c.Panel.Hotkey, "panel"));
        Assert.Equal((Hotkey.Ctrl | Hotkey.Shift, 0x7Au), (c.Panel.Hotkey.Modifiers, c.Panel.Hotkey.Key)); // the next candidate, Ctrl+Shift+F11
        c.Panel.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 }; // the save-clip key
        Assert.Contains(Hotkeys.Problems(c), p => p == "The quick panel hotkey is the same as the save clip hotkey.");
    }

    [Fact]
    public void NoNewDefaultKeyIsCtrlAltOrWinAndASavedKeyStaysTheUsers()
    {
        // Ctrl+Alt is AltGr on many layouts (US-International: AltGr+P is ö), so a Ctrl+Alt+letter hotkey eats a character in every
        // program; gaming keyboards often turn the Win key off. The gamemode, killswitch, replay and panel keys, and the keys the
        // replay's and the panel's move to, avoid both.
        var c = new GovernorConfig();
        var fresh = Hotkeys.All(c).Where(h => h.Id.StartsWith("replay", StringComparison.Ordinal) || h.Id is "panel" or "gamemode" or "killswitch").ToList();
        Assert.Equal(5, fresh.Count);
        var moved = new GovernorConfig { Replay = null!, Panel = null! };
        moved.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7B };        // taken: the panel moves
        moved.KillswitchHotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 }; // taken: save clip moves
        ReplaySettings.Migrate(moved);
        QuickPanelSettings.Migrate(moved);
        foreach (var (id, _, key) in fresh.Concat(Hotkeys.All(moved).Where(h => h.Id.StartsWith("replay", StringComparison.Ordinal) || h.Id == "panel")))
        {
            Assert.NotNull(key);
            Assert.False((key!.Modifiers & (Hotkey.Ctrl | Hotkey.Alt)) == (Hotkey.Ctrl | Hotkey.Alt), $"{id}: Ctrl+Alt");
            Assert.False((key.Modifiers & Hotkey.Win) != 0, $"{id}: Win");
            Assert.Null(ScreenshotSettings.HotkeyProblem(key));
        }
        Assert.Empty(Hotkeys.Problems(moved));
        // A configuration saved with Ctrl+Alt+P and Ctrl+Alt+R keeps them: only missing keys get the defaults.
        var json = System.Text.Json.JsonSerializer.Serialize(new GovernorConfig
        {
            Panel = new QuickPanelSettings { Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x50 } },
            Replay = new ReplaySettings { SaveHotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x52 } },
        }, GovernorJson.Default.GovernorConfig);
        var saved = System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GovernorConfig)!;
        ReplaySettings.Migrate(saved);
        QuickPanelSettings.Migrate(saved);
        Assert.Equal((Hotkey.Ctrl | Hotkey.Alt, 0x50u), (saved.Panel.Hotkey.Modifiers, saved.Panel.Hotkey.Key));
        Assert.Equal((Hotkey.Ctrl | Hotkey.Alt, 0x52u), (saved.Replay.SaveHotkey.Modifiers, saved.Replay.SaveHotkey.Key));
    }

    sealed class Rtss
    {
        public KosGovernor.Core.Rtss.FrameLimit Now = new(0, 1);
        public readonly List<string> Order = [];
        public KosGovernor.Core.Rtss.FrameLimit Read() => Now;
        public void Write(KosGovernor.Core.Rtss.FrameLimit l) { Order.Add($"write {l.Limit}/{l.Denominator}"); Now = l; }
        public void Save(GamemodeSystemState s) => Order.Add($"save {s.RtssLimitSet?.ToString() ?? "-"} before {s.RtssLimitBefore?.ToString() ?? "-"}");
    }

    [Fact]
    public void AFrameLimitChangedDuringGamemodeIsJournaledFirstAndPutBackAtTheEnd()
    {
        var rtss = new Rtss { Now = new(75, 1) };   // RTSS's own limit before gamemode
        var state = new GamemodeSystemState();      // gamemode set no limit
        GamemodeSystem.ChangeFrameLimit(state, 120, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal(["save 120 before 75", "write 120/1"], rtss.Order); // journaled before RTSS changes
        GamemodeSystem.ChangeFrameLimit(state, 144, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal((144u, 75u), (state.RtssLimitSet, state.RtssLimitBefore)); // what came before gamemode is kept
        GamemodeSystem.ChangeFrameLimit(state, 0, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal(new KosGovernor.Core.Rtss.FrameLimit(75, 1), rtss.Now); // no limit: RTSS's own again
        Assert.Null(state.RtssLimitSet);              // gamemode off has nothing left to put back
        rtss.Order.Clear();
        GamemodeSystem.ChangeFrameLimit(state, 0, rtss.Read, rtss.Write, rtss.Save);
        Assert.Empty(rtss.Order);                     // nothing to do
        GamemodeSystem.ChangeFrameLimit(state, 60, rtss.Read, rtss.Write, rtss.Save);
        rtss.Now = new(90, 1);                        // the user changed it in RTSS meanwhile
        rtss.Order.Clear();
        GamemodeSystem.ChangeFrameLimit(state, 30, rtss.Read, rtss.Write, rtss.Save);
        Assert.Empty(rtss.Order);                     // left alone
        Assert.Equal(60u, state.RtssLimitSet);
    }
}
