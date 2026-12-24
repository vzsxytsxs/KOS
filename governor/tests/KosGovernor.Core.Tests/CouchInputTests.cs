using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Couch mode's input: its settings, the XInput mapping, the logo button's tap and hold with the fallback combination, and the
/// navigation keys with their repeat.</summary>
public sealed class CouchInputTests
{
    // ---- CouchSettings ----

    [Theory]
    [InlineData(null, null, null, false, 500, CouchCombo.ViewMenu)]
    [InlineData(1, 300, 0, true, 300, CouchCombo.ViewMenu)]
    [InlineData(1, 750, 1, true, 750, CouchCombo.Sticks)]
    [InlineData(1, 1000, 2, true, 1000, CouchCombo.Off)]
    [InlineData(0, 500, 1, false, 500, CouchCombo.Sticks)]
    [InlineData(3, 0, 3, false, 500, CouchCombo.ViewMenu)]
    [InlineData(-1, 499, -1, false, 500, CouchCombo.ViewMenu)]
    [InlineData(1, -300, 99, true, 500, CouchCombo.ViewMenu)]
    [InlineData(1, int.MaxValue, int.MinValue, true, 500, CouchCombo.ViewMenu)]
    [InlineData(1, 301, null, true, 500, CouchCombo.ViewMenu)]
    public void SettingsTakeOnlyWhatTheToolboxWrites(int? enabled, int? hold, int? combo, bool isOn, int holdMs, CouchCombo c) =>
        Assert.Equal(new CouchSettings(isOn, holdMs, c), CouchSettings.From(enabled, hold, combo));

    /// <summary>The switch's third choice (<c>Enabled</c> 2): on, with the app only while a controller is connected. The engine sees
    /// a move between the second and the third choice as a change, though both are on.</summary>
    [Fact]
    public void TheSwitchsThirdChoice_IsOn_OnlyWithAControllerConnected()
    {
        static (bool, bool) Of(int? enabled) => (CouchSettings.From(enabled, null, null).Enabled, CouchSettings.From(enabled, null, null).PadOnly);
        Assert.Equal((true, true), Of(2));
        Assert.Equal((true, false), Of(1));
        foreach (var off in new int?[] { null, 0, 3, -2 }) Assert.Equal((false, false), Of(off));
        Assert.NotEqual(CouchSettings.From(1, 500, 0), CouchSettings.From(2, 500, 0));
        Assert.Equal(CouchSettings.From(2, 500, 0), CouchSettings.From(2, 500, 0));
    }

    [Fact]
    public void ReadingTheSettingsNeverThrows() => Assert.Contains(CouchSettings.Read().HoldMs, CouchSettings.HoldChoices);

    /// <summary>
    /// The toolbox's entries (the catalog's kos-couch*) write what the engine reads: the same key, each option a value the engine
    /// takes as that option, and the option the toolbox shows for a value never written is what the engine does then. The last one
    /// writes a value of the couch app's own.
    /// </summary>
    [Fact]
    public void TheToolboxsEntriesWriteWhatTheEngineReads()
    {
        static (KosToolbox.Core.Tweaks.Tweak Entry, IReadOnlyDictionary<string, KosToolbox.Core.Tweaks.Target> Targets) Of(string id, string value)
        {
            var entry = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Single(t => t.Id == id);
            var spec = Assert.Single(entry.Specs);
            Assert.Equal(@"reg:HKCU\" + CouchSettings.Path + @"\" + value, spec.Setting.Key);
            Assert.Null(entry.KosDefault);  // "Apply KOS defaults" leaves couch mode as the user has it
            Assert.False(entry.NeedsAdmin); // the user's own key: no elevated job
            Assert.Equal(("windows", "Gaming", "Couch mode"), (entry.Page, entry.Tab, entry.Group));
            Assert.Equal(entry.Options.Select(o => o.Key).Order(), spec.Targets.Keys.Order());
            return (entry, spec.Targets);
        }
        static int Written(KosToolbox.Core.Tweaks.Target target) => int.Parse(target.Value!);
        static string NeverWritten(IReadOnlyDictionary<string, KosToolbox.Core.Tweaks.Target> targets) => targets.Single(t => t.Value.AbsentAlsoMatches).Key;
        var none = CouchSettings.From(null, null, null);

        var (onEntry, on) = Of("kos-couch", "Enabled");
        Assert.Equal(new[] { "off", "on", "controller" }, onEntry.Options.Select(o => o.Key)); // "off" and "on" are what the switch wrote as two
        Assert.Equal((true, false), (CouchSettings.From(Written(on["on"]), null, null).Enabled, CouchSettings.From(Written(on["on"]), null, null).PadOnly));
        Assert.Equal((true, true), (CouchSettings.From(Written(on["controller"]), null, null).Enabled, CouchSettings.From(Written(on["controller"]), null, null).PadOnly));
        Assert.False(CouchSettings.From(Written(on["off"]), null, null).Enabled);
        Assert.Equal(none.Enabled ? "on" : "off", NeverWritten(on));

        var (holdEntry, hold) = Of("kos-couch-hold", "HoldMs");
        Assert.Equal(CouchSettings.HoldChoices.Select(h => h.ToString()), holdEntry.Options.Select(o => o.Key)); // every time the engine takes, in order
        foreach (var (option, target) in hold) Assert.Equal(int.Parse(option), CouchSettings.From(1, Written(target), null).HoldMs);
        Assert.Equal(none.HoldMs.ToString(), NeverWritten(hold));

        var (_, combo) = Of("kos-couch-combo", "Combo");
        var options = new Dictionary<string, CouchCombo> { ["view-menu"] = CouchCombo.ViewMenu, ["sticks"] = CouchCombo.Sticks, ["off"] = CouchCombo.Off };
        Assert.Equal(options.Keys.Order(), combo.Keys.Order());
        foreach (var (option, target) in combo) Assert.Equal(options[option], CouchSettings.From(1, null, Written(target)).Combo);
        Assert.Equal(none.Combo, options[NeverWritten(combo)]);

        // The opening sound is the app's own value, not the engine's: the window takes 1 as the other sound and anything else,
        // or nothing, as the default one (CouchAppTests holds that rule), and writes 0 or 1 itself.
        var (_, opening) = Of("kos-couch-open-sound", "OpenSound");
        Assert.Equal(new[] { "alternative", "default" }, opening.Keys.Order());
        Assert.Equal((1, 0, "default"), (Written(opening["alternative"]), Written(opening["default"]), NeverWritten(opening)));

        // phase 26d: the capture button and opening in TV mode, read by the engine; TV mode's HDR, read as CouchTvChoice
        var (_, capture) = Of("kos-couch-capture", "Capture");
        Assert.True(CouchSettings.From(1, null, null, capture: Written(capture["on"])).Capture);
        Assert.False(CouchSettings.From(1, null, null, capture: Written(capture["off"])).Capture);
        Assert.Equal(none.Capture ? "on" : "off", NeverWritten(capture));
        var (_, tvStart) = Of("kos-couch-tv-start", "TvAtStart");
        Assert.True(CouchSettings.From(1, null, null, tvAtStart: Written(tvStart["on"])).TvAtStart);
        Assert.False(CouchSettings.From(1, null, null, tvAtStart: Written(tvStart["off"])).TvAtStart);
        Assert.Equal(none.TvAtStart ? "on" : "off", NeverWritten(tvStart));
        var (_, tvHdr) = Of("kos-couch-tv-hdr", "TvHdr");
        Assert.Equal(1, CouchTvChoice.From("TV|x", null, Written(tvHdr["on"])).Hdr);
        Assert.Equal(0, CouchTvChoice.From("TV|x", null, Written(tvHdr["off"])).Hdr);
        Assert.Null(tvHdr["as-is"].Value); // deleted: as it is
        Assert.Equal(-1, CouchTvChoice.From("TV|x", null, null).Hdr);
        var (_, dim) = Of("kos-couch-dim", "DimMinutes"); // read by the app itself (CouchCore's DimAfterMs)
        Assert.Equal("5", NeverWritten(dim));

        // the switch first, then what it has to adjust, then the sound and phase 26d's extras
        Assert.Equal(new[] { "kos-couch", "kos-couch-hold", "kos-couch-combo", "kos-couch-open-sound", "kos-couch-capture", "kos-couch-dim", "kos-couch-tv-start", "kos-couch-tv-hdr" },
            KosToolbox.Core.Catalog.KosCatalog.Tweaks.Where(t => t.Id.StartsWith("kos-couch", StringComparison.Ordinal)).Select(t => t.Id));
    }

    // ---- XInput ----

    [Fact]
    public void XInputBitsMapByCastAndTheUnnamedBitIsDropped()
    {
        Assert.Equal(new PadState(PadButtons.Guide | PadButtons.A, -5, 7), XInputPads.Map(0x0400 | 0x1000, -5, 7));
        Assert.Equal(PadButtons.None, XInputPads.Map(0x0800, 0, 0).Buttons);
        var all = XInputPads.Map(0xFFFF, short.MinValue, short.MaxValue);
        Assert.Equal((PadButtons)0xF7FF, all.Buttons);
        Assert.Equal((short.MinValue, short.MaxValue), (all.LX, all.LY));
        foreach (var b in Enum.GetValues<PadButtons>()) Assert.Equal(b, XInputPads.Map((ushort)b, 0, 0).Buttons);
    }

    [Theory]
    [InlineData(0, 3, -1)]     // disconnected
    [InlineData(1, 3, -1)]     // wired
    [InlineData(0xFF, 2, -1)]  // unknown
    [InlineData(2, 0, 0)]      // alkaline, empty
    [InlineData(2, 1, 1)]
    [InlineData(3, 2, 2)]      // NiMH
    [InlineData(2, 3, 3)]
    [InlineData(2, 4, -1)]     // not a level
    public void BatteryLevels(int type, int level, int expected) => Assert.Equal(expected, XInputPads.BatteryLevel((byte)type, (byte)level));

    /// <summary>The engine has administrator rights: Windows' XInput is loaded from System32 and looked for nowhere else.</summary>
    [Fact]
    public void XInputIsLoadedFromSystem32Only()
    {
        var imports = typeof(XInputPads).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Where(m => m.Attributes.HasFlag(System.Reflection.MethodAttributes.PinvokeImpl)).ToList();
        Assert.Equal(["GetBattery", "GetState", "GetStateWithGuide"], imports.Select(m => m.Name).Order());
        foreach (var import in imports)
        {
            var paths = (System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute?)Attribute.GetCustomAttribute(import, typeof(System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute));
            Assert.True(paths?.Paths == System.Runtime.InteropServices.DllImportSearchPath.System32, import.Name);
        }
    }

    [Fact]
    public void ReadingAMissingSlotIsFalseWithoutThrowing()
    {
        var pads = new XInputPads();
        Assert.False(pads.Read(4, out _));
        Assert.False(pads.Read(-1, out _));
        Assert.Equal(-1, pads.Battery(7));
        for (var i = 0; i < 4; i++) { pads.Read(i, out _); pads.Battery(i); } // whatever is connected: never an exception
    }

    // ---- GuideButton ----

    const PadButtons G = PadButtons.Guide;

    /// <summary>Feeds (time, buttons) and returns the events by time, None left out.</summary>
    static List<(long, GuideEvent)> Run(GuideButton g, params (long T, PadButtons B)[] polls) =>
        polls.Select(p => (p.T, g.Update(p.T, p.B))).Where(e => e.Item2 != GuideEvent.None).ToList();

    [Fact]
    public void ATapFiresOnTheReleaseJustBeforeTheHoldTime() =>
        Assert.Equal([(1499L, GuideEvent.Tap)], Run(new GuideButton(500, CouchCombo.ViewMenu), (0, 0), (1000, G), (1499, G), (1499, 0), (1600, 0)));

    [Fact]
    public void AHoldFiresAtTheHoldTimeWithoutWaitingAndItsReleaseGivesNothing() =>
        Assert.Equal([(1500L, GuideEvent.Hold)], Run(new GuideButton(500, CouchCombo.ViewMenu), (0, 0), (1000, G), (1499, G), (1500, G), (1600, G), (1700, 0), (1800, 0)));

    [Fact]
    public void OneNeverFiresTheOtherAndANewPressStartsOver()
    {
        var g = new GuideButton(300, CouchCombo.Off);
        Assert.Equal([(400L, GuideEvent.Hold), (700L, GuideEvent.Tap), (1100L, GuideEvent.Hold)],
            Run(g, (0, 0), (100, G), (400, G), (500, 0), (600, G), (700, 0), (800, G), (1100, G), (2000, G), (2100, 0)));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    [InlineData(750)]
    [InlineData(1000)]
    public void TheHoldBoundaryIsExact(int hold)
    {
        var g = new GuideButton(hold, CouchCombo.ViewMenu);
        g.Update(0, 0);
        g.Update(10, G);
        Assert.Equal(GuideEvent.None, g.Update(10 + hold - 1, G));
        Assert.Equal(GuideEvent.Hold, g.Update(10 + hold, G));
    }

    [Fact]
    public void AReleaseFirstSeenLateIsStillATap() =>
        Assert.Equal([(5000L, GuideEvent.Tap)], Run(new GuideButton(500, CouchCombo.ViewMenu), (0, 0), (100, G), (5000, 0)));

    [Fact]
    public void APressAlreadyDownAtStartOrAfterResetIsNotOurs()
    {
        var g = new GuideButton(500, CouchCombo.ViewMenu);
        Assert.Empty(Run(g, (0, G), (1000, G), (1100, 0)));
        Assert.Equal([(1300L, GuideEvent.Tap)], Run(g, (1200, G), (1300, 0)));
        g.Reset();
        Assert.Empty(Run(g, (2000, G), (3000, G), (3100, 0)));
        Assert.Equal([(3700L, GuideEvent.Hold)], Run(g, (3200, G), (3700, G)));
        g.Reset(); // a press half way when the controller went away: starts over, no stale event
        Assert.Empty(Run(g, (4000, 0), (4100, 0)));
    }

    [Theory]
    [InlineData(CouchCombo.ViewMenu, PadButtons.View | PadButtons.Menu)]
    [InlineData(CouchCombo.Sticks, PadButtons.LeftStick | PadButtons.RightStick)]
    public void TheCombinationTapsAfterASecondHeldOnceUntilReleased(CouchCombo combo, PadButtons both)
    {
        var g = new GuideButton(500, combo);
        Assert.Equal([(1999L, GuideEvent.Tap)], Run(g, (0, 0), (999, both), (1998, both), (1999, both), (3000, both), (5000, both | PadButtons.A)));
        var one = both & (PadButtons.Menu | PadButtons.RightStick);
        Assert.Empty(Run(g, (5100, one), (7000, both), (7999, both))); // one released isn't enough: all of them first
        Assert.Equal([(9000L, GuideEvent.Tap)], Run(g, (7999, 0), (8000, both), (9000, both)));
    }

    [Theory]
    [InlineData(CouchCombo.ViewMenu, PadButtons.View | PadButtons.Menu)]
    [InlineData(CouchCombo.Sticks, PadButtons.LeftStick | PadButtons.RightStick)]
    public void TheCombinationReleasedEarlyGivesNothingAndCountsAgain(CouchCombo combo, PadButtons both)
    {
        var g = new GuideButton(500, combo);
        var one = both & (PadButtons.View | PadButtons.LeftStick);
        Assert.Empty(Run(g, (0, 0), (100, both), (1099, both), (1099, one), (1500, both), (2499, both)));
        Assert.Equal(GuideEvent.Tap, g.Update(2500, both));
    }

    [Fact]
    public void TheOtherCombinationAndOffNeverFire()
    {
        Assert.Empty(Run(new GuideButton(500, CouchCombo.ViewMenu), (0, 0), (10, PadButtons.LeftStick | PadButtons.RightStick), (5000, PadButtons.LeftStick | PadButtons.RightStick)));
        Assert.Empty(Run(new GuideButton(500, CouchCombo.Sticks), (0, 0), (10, PadButtons.View | PadButtons.Menu), (5000, PadButtons.View | PadButtons.Menu)));
        var all = PadButtons.View | PadButtons.Menu | PadButtons.LeftStick | PadButtons.RightStick;
        Assert.Empty(Run(new GuideButton(500, CouchCombo.Off), (0, 0), (10, all), (5000, all), (6000, 0)));
    }

    [Fact]
    public void TheLogoButtonWorksWithTheCombinationOff() =>
        Assert.Equal([(200L, GuideEvent.Tap), (900L, GuideEvent.Hold)], Run(new GuideButton(500, CouchCombo.Off), (0, 0), (100, G), (200, 0), (400, G), (900, G)));

    [Fact]
    public void ACombinationAlreadyHeldAtStartIsNotOurs()
    {
        var both = PadButtons.View | PadButtons.Menu;
        var g = new GuideButton(500, CouchCombo.ViewMenu);
        Assert.Empty(Run(g, (0, both), (5000, both)));
        Assert.Equal([(7000L, GuideEvent.Tap)], Run(g, (5100, PadButtons.View), (6000, both), (7000, both)));
    }

    [Fact]
    public void TheLogoButtonWinsWhenBothFireInOnePoll()
    {
        var both = PadButtons.View | PadButtons.Menu;
        var g = new GuideButton(1000, CouchCombo.ViewMenu);
        Assert.Equal([(1000L, GuideEvent.Hold)], Run(g, (0, 0), (0, both | G), (1000, both | G), (1100, both | G), (1200, 0)));
    }

    // ---- PadNavigator ----

    static List<PadKey> Nav(PadNavigator n, long t, PadButtons b, short lx = 0, short ly = 0)
    {
        var keys = new List<PadKey>();
        n.Update(t, new PadState(b, lx, ly), keys);
        return keys;
    }

    [Fact]
    public void ButtonsGiveOneKeyOnTheDownEdgeNeverRepeated()
    {
        var n = new PadNavigator();
        Assert.Empty(Nav(n, 0, 0));
        Assert.Equal([PadKey.A, PadKey.Y, PadKey.RB], Nav(n, 10, PadButtons.RB | PadButtons.Y | PadButtons.A));
        Assert.Empty(Nav(n, 5000, PadButtons.RB | PadButtons.Y | PadButtons.A));
        Assert.Equal([PadKey.B, PadKey.X, PadKey.LB], Nav(n, 5010, PadButtons.B | PadButtons.X | PadButtons.LB | PadButtons.A));
        Assert.Empty(Nav(n, 5020, PadButtons.Menu | PadButtons.View | PadButtons.Guide));
        Assert.Equal([PadKey.A], Nav(n, 5030, PadButtons.A));
    }

    [Fact]
    public void ADirectionRepeatsAfterTheFirstWaitThenEveryRepeat()
    {
        var n = new PadNavigator();
        Nav(n, 0, 0);
        var got = new List<long>();
        for (long t = 1000; t <= 1800; t += 1) if (Nav(n, t, PadButtons.Down) is [PadKey.Down]) got.Add(t);
        Assert.Equal([1000L, 1400, 1510, 1620, 1730], got);
        Assert.Empty(Nav(n, 1801, 0));
        Assert.Equal([PadKey.Down], Nav(n, 1802, PadButtons.Down)); // a new press: at once
    }

    [Fact]
    public void ChangingDirectionRestartsAtOnceAndALatePollGivesOneKey()
    {
        var n = new PadNavigator();
        Nav(n, 0, 0);
        Assert.Equal([PadKey.Right], Nav(n, 100, PadButtons.Right));
        Assert.Empty(Nav(n, 300, PadButtons.Right));
        Assert.Equal([PadKey.Left], Nav(n, 310, PadButtons.Left));
        Assert.Empty(Nav(n, 709, PadButtons.Left));
        Assert.Equal([PadKey.Left], Nav(n, 710, PadButtons.Left));
        Assert.Equal([PadKey.Left], Nav(n, 5000, PadButtons.Left)); // stalled: one key, not a burst
        Assert.Empty(Nav(n, 5001, PadButtons.Left));
        Assert.Equal([PadKey.Left], Nav(n, 5110, PadButtons.Left));
    }

    [Fact]
    public void TheStickHasHysteresisAndOnlyItsLargerAxis()
    {
        var n = new PadNavigator();
        Nav(n, 0, 0);
        Assert.Empty(Nav(n, 10, 0, 0, StickOn));                         // passing means more than StickOn
        Assert.Equal([PadKey.Up], Nav(n, 20, 0, 0, StickOn + 1));        // LY positive is up
        Assert.Empty(Nav(n, 30, 0, 0, StickOff));                        // still on until under StickOff
        Assert.Empty(Nav(n, 40, 0, 0, StickOff - 1));                    // off
        Assert.Empty(Nav(n, 50, 0, 0, StickOn - 1));                     // between the two: stays off
        Assert.Equal([PadKey.Down], Nav(n, 60, 0, 20000, -30000));       // the larger axis only, no diagonal
        Assert.Equal([PadKey.Left], Nav(n, 70, 0, short.MinValue, 100)); // full left doesn't overflow
        Assert.Equal([PadKey.Right], Nav(n, 80, 0, 25000, 12000));
    }

    const short StickOn = PadNavigator.StickOn, StickOff = PadNavigator.StickOff;

    [Fact]
    public void TheDPadWinsOverTheStickAndOppositeBitsCancel()
    {
        var n = new PadNavigator();
        Nav(n, 0, 0);
        Assert.Equal([PadKey.Left], Nav(n, 10, PadButtons.Left, 30000, 0));
        Assert.Equal([PadKey.Right], Nav(n, 20, PadButtons.Left | PadButtons.Right, 30000, 0)); // D-pad gives none: the stick's
        Assert.Empty(Nav(n, 30, PadButtons.Up | PadButtons.Down));
        Assert.Equal(PadKey.Up, PadNavigator.DPad(PadButtons.Up | PadButtons.Left, null));
        Assert.Equal(PadKey.Left, PadNavigator.DPad(PadButtons.Up | PadButtons.Left, PadKey.Left)); // a diagonal keeps what was held
    }

    [Fact]
    public void WhatIsHeldAtStartOrAfterResetIsIgnoredUntilReleased()
    {
        var n = new PadNavigator();
        Assert.Empty(Nav(n, 0, PadButtons.A | PadButtons.Down));
        Assert.Empty(Nav(n, 1000, PadButtons.A | PadButtons.Down));
        Assert.Equal([PadKey.B], Nav(n, 1010, PadButtons.A | PadButtons.Down | PadButtons.B)); // a new button counts
        Assert.Empty(Nav(n, 1020, 0));
        Assert.Equal([PadKey.Down, PadKey.A], Nav(n, 1030, PadButtons.A | PadButtons.Down));
        n.Reset();
        Assert.Empty(Nav(n, 2000, 0, 0, -30000));
        Assert.Empty(Nav(n, 3000, 0, 0, -30000));
        Assert.Empty(Nav(n, 3010, 0, 0, 0));
        Assert.Equal([PadKey.Down], Nav(n, 3020, 0, 0, -30000));
    }
}
