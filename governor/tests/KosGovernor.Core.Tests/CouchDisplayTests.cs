using KosToolbox.Core.Gpu;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's Display block (phase 26c), the engine's side: a switch of where the picture is shown goes back by itself after 15
/// seconds unless it is kept, the screens as they were are on the disk before anything changes (an engine that closes meanwhile
/// puts them back at its next start), and what the app is told while the count runs. The screens here are a fake: no real one is
/// read or changed.
/// </summary>
public sealed class CouchDisplayTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "kos-couch-display-" + Guid.NewGuid().ToString("N"));
    string Journal => Path.Combine(_folder, "couch-display.json");

    public CouchDisplayTests() => Directory.CreateDirectory(_folder);
    public void Dispose() => Directory.Delete(_folder, true);

    /// A path as Windows gives it, as far as these tests go: which source it shows (two paths of one source: the same picture twice).
    static byte[] PathOf(uint source, uint target)
    {
        var path = new byte[72];
        BitConverter.GetBytes(source).CopyTo(path, 8);
        BitConverter.GetBytes(target).CopyTo(path, 28);
        return path;
    }

    static DisplayLayout Layout(params byte[][] paths) => new([.. paths.SelectMany(p => p)], new byte[64 * paths.Length]);
    static readonly DisplayLayout OneScreen = Layout(PathOf(0, 100)), Extended = Layout(PathOf(0, 100), PathOf(1, 101)), Duplicated = Layout(PathOf(0, 100), PathOf(0, 101));

    internal sealed class Screens(string journal) : ICouchScreens // CouchHostTests' screens too
    {
        public int Count = 2;
        public DisplayLayout Now = Extended;
        public bool? HasHdr = false;
        public readonly List<string> Did = [];
        public Exception? SetFails, RestoreFails, LayoutFails;
        /// Whether the journal was on the disk when the screens were changed.
        public bool? SavedFirst;

        public int Connected() => Count;
        public DisplayLayout Layout() => LayoutFails is { } e ? throw e : Now;
        public bool? Hdr() => HasHdr;
        public void SetHdr(bool on) { Did.Add("hdr " + on); HasHdr = on; }

        public void Set(DisplayWhere where)
        {
            SavedFirst ??= File.Exists(journal);
            if (SetFails is { } e) throw e;
            Did.Add("set " + where);
            Now = where switch { DisplayWhere.One => OneScreen, DisplayWhere.Extend => Extended, _ => Duplicated };
            Lone = null;
        }

        public void Restore(DisplayLayout layout)
        {
            if (RestoreFails is { } e) throw e;
            Did.Add("restore");
            (Now, Lone) = (layout, null);
        }

        // TV mode's (CouchTvTests): one screen on is the PC's monitor unless OnlyOn put another there.
        public string? Lone;
        IReadOnlyList<(string Key, string Name, bool On)> ICouchScreens.Screens() => [("PC|Monitor", "Monitor", true), ("TV|Living room", "Living room", Lone == "TV|Living room")];
        public string? Alone() => Now.Paths.Length == 72 ? Lone ?? "PC|Monitor" : null;
        public void OnlyOn(string key)
        {
            SavedFirst ??= File.Exists(journal);
            if (SetFails is { } e) throw e;
            Did.Add("only " + key);
            (Now, Lone) = (OneScreen, key);
        }
    }

    (CouchDisplay Display, Screens Screens) New()
    {
        var screens = new Screens(Journal);
        return (new CouchDisplay(screens, Journal), screens);
    }

    [Fact]
    public void ASwitch_GoesBackByItselfAfter15Seconds_UnlessItIsKept()
    {
        var (display, screens) = New();
        Assert.Equal(15_000, CouchDisplay.ReturnMs);
        Assert.True(display.Switch(DisplayWhere.One, 1000));
        Assert.Equal(["set One"], screens.Did);
        Assert.True(display.Pending);
        Assert.True(File.Exists(Journal));

        Assert.False(display.Tick(1000));
        Assert.False(display.Tick(15_999)); // a millisecond short of 15 s
        Assert.Equal(["set One"], screens.Did);
        Assert.True(display.Tick(16_000));  // 15 s: back, by itself
        Assert.Equal(["set One", "restore"], screens.Did);
        Assert.Same(Extended.Paths, screens.Now.Paths); // the very screens that were on before
        Assert.Same(Extended.Modes, screens.Now.Modes);
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal));
        Assert.False(display.Tick(17_000)); // once
        Assert.Equal(["set One", "restore"], screens.Did);
    }

    [Fact]
    public void Kept_TheScreensStay_AndNothingGoesBackLater()
    {
        var (display, screens) = New();
        Assert.True(display.Switch(DisplayWhere.Duplicate, 0));
        Assert.False(display.Tick(14_999));
        display.Keep();
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal)); // nothing left to put back at the engine's next start
        Assert.False(display.Tick(15_000));
        Assert.False(display.Tick(1_000_000));
        Assert.Equal(["set Duplicate"], screens.Did);
        display.Keep();                     // with none waiting: nothing
        display.Back();
        Assert.Equal(["set Duplicate"], screens.Did);
        // and a new switch counts from its own start
        Assert.True(display.Switch(DisplayWhere.One, 2_000_000));
        Assert.False(display.Tick(2_014_999));
        Assert.True(display.Tick(2_015_000));
        Assert.Same(Duplicated.Paths, screens.Now.Paths); // back to what was kept, not to what was first
    }

    [Fact]
    public void Back_PutsTheScreensBackAtOnce()
    {
        var (display, screens) = New();
        Assert.True(display.Switch(DisplayWhere.One, 0));
        display.Back();
        Assert.Equal(["set One", "restore"], screens.Did);
        Assert.Same(Extended.Paths, screens.Now.Paths);
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal));
        Assert.False(display.Tick(15_000)); // the count ended with it
        display.Back();
        Assert.Equal(["set One", "restore"], screens.Did);
    }

    [Fact]
    public void TheScreensAsTheyWere_AreOnTheDiskBeforeAnythingChanges()
    {
        var (display, screens) = New();
        Assert.True(display.Switch(DisplayWhere.One, 0));
        Assert.True(screens.SavedFirst);
        var saved = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(Journal), GovernorJson.Default.CouchDisplayState)!;
        Assert.Equal(DisplayWhere.Extend, saved.Where);
        Assert.Equal(Extended.Paths, saved.Paths);
        Assert.Equal(Extended.Modes, saved.Modes);
    }

    [Fact]
    public void WhileASwitchWaits_AnotherIsRefused()
    {
        var (display, screens) = New();
        Assert.True(display.Switch(DisplayWhere.One, 0));
        Assert.False(display.Switch(DisplayWhere.Duplicate, 5000));
        Assert.Equal(["set One"], screens.Did);
        Assert.True(display.Tick(15_000)); // the first one's count wasn't started again
        Assert.Same(Extended.Paths, screens.Now.Paths);
    }

    [Fact]
    public void WithOneScreen_OrShownThatWayAlready_NothingIsDone()
    {
        var (display, screens) = New();
        screens.Count = 1;
        Assert.False(display.Switch(DisplayWhere.One, 0)); // one screen: no other place to show it
        screens.Count = 2;
        Assert.False(display.Switch(DisplayWhere.Extend, 0)); // it is shown that way
        screens.Now = Duplicated;
        Assert.False(display.Switch(DisplayWhere.Duplicate, 0));
        screens.Now = OneScreen;
        Assert.False(display.Switch(DisplayWhere.One, 0));
        Assert.Empty(screens.Did);
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal));
        Assert.True(display.Switch(DisplayWhere.Extend, 0)); // from one screen to both: that is a switch
        Assert.Equal(["set Extend"], screens.Did);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhenWindowsRefusesTheSwitch_NothingWaits_AndNothingIsLeftToPutBack(bool readingFails)
    {
        var (display, screens) = New();
        if (readingFails) screens.LayoutFails = new InvalidOperationException("QueryDisplayConfig failed (error 5).");
        else screens.SetFails = new InvalidOperationException("SetDisplayConfig failed (error 87).");
        Assert.False(display.Switch(DisplayWhere.One, 0));
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal));
        Assert.Empty(screens.Did);
        Assert.False(display.Tick(15_000));
        Assert.Null(display.Tell(15_000));
    }

    [Fact]
    public void AnEngineThatClosedBeforeTheAnswer_PutsTheScreensBackAtItsNextStart()
    {
        var (first, before) = New();
        Assert.True(first.Switch(DisplayWhere.One, 0));
        // the engine is gone; a new one starts, and finds the screens as the switch left them
        var screens = new Screens(Journal) { Now = OneScreen };
        var next = new CouchDisplay(screens, Journal);
        next.RecoverAtStart();
        Assert.Equal(["restore"], screens.Did);
        Assert.Equal(Extended.Paths, screens.Now.Paths); // read back from the disk, byte for byte
        Assert.Equal(Extended.Modes, screens.Now.Modes);
        Assert.False(File.Exists(Journal));
        Assert.False(next.Pending);
        next.RecoverAtStart(); // nothing was left: nothing is touched
        Assert.Equal(["restore"], screens.Did);
        Assert.Equal(["set One"], before.Did);
    }

    [Fact]
    public void AfterAnAnswer_TheNextStartTouchesNothing()
    {
        foreach (var keep in new[] { true, false })
        {
            var (display, _) = New();
            Assert.True(display.Switch(DisplayWhere.One, 0));
            if (keep) display.Keep(); else display.Back();
            var screens = new Screens(Journal);
            new CouchDisplay(screens, Journal).RecoverAtStart();
            Assert.Empty(screens.Did);
        }
        // a journal that isn't one is no reason to touch the screens either
        File.WriteAllText(Journal, "{ not json");
        var untouched = new Screens(Journal);
        new CouchDisplay(untouched, Journal).RecoverAtStart();
        Assert.Empty(untouched.Did);
    }

    /// <summary>After a restart Windows numbers the adapters anew and refuses the saved screens: it is asked for the same kind of
    /// layout instead (each screen its own picture, here), which is the best that can be put back.</summary>
    [Fact]
    public void WhenTheSavedScreensAreRefused_WindowsIsAskedForTheSameKindOfLayout()
    {
        var (display, screens) = New();
        Assert.True(display.Switch(DisplayWhere.One, 0));
        screens.RestoreFails = new InvalidOperationException("SetDisplayConfig failed (error 87).");
        Assert.True(display.Tick(15_000));
        Assert.Equal(["set One", "set Extend"], screens.Did);
        Assert.False(display.Pending);
        Assert.False(File.Exists(Journal));

        // and when that is refused too, it is over all the same: nothing waits, nothing is tried again for ever
        var (second, stuck) = New();
        Assert.True(second.Switch(DisplayWhere.Duplicate, 0));
        stuck.RestoreFails = stuck.SetFails = new InvalidOperationException("SetDisplayConfig failed (error 5).");
        Assert.True(second.Tick(15_000));
        Assert.False(second.Pending);
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void TheSecondsLeft_Are15DownTo1_And0WhenNothingWaits()
    {
        var (display, _) = New();
        Assert.Equal(0, display.SecondsLeft(0));
        Assert.True(display.Switch(DisplayWhere.One, 10_000));
        Assert.Equal(15, display.SecondsLeft(10_000));
        Assert.Equal(15, display.SecondsLeft(10_001));
        Assert.Equal(15, display.SecondsLeft(10_999)); // a started second counts whole: 14.001 s left reads 15
        Assert.Equal(14, display.SecondsLeft(11_000));
        Assert.Equal(14, display.SecondsLeft(11_001));
        Assert.Equal(1, display.SecondsLeft(24_999));
        Assert.Equal(1, display.SecondsLeft(25_000));  // never 0 while it waits: 0 says "over"
        Assert.Equal(15, display.SecondsLeft(0));      // a clock that went back doesn't show more than the whole count
        display.Keep();
        Assert.Equal(0, display.SecondsLeft(12_000));
    }

    /// <summary>What the app is told as the time goes: the seconds left when they change (it shows the count), and the end: kept or
    /// put back by the person (the notice closes), or put back by the time (the notice closes and it says so).</summary>
    [Fact]
    public void TheAppIsTold_EachSecondOfTheCount_AndHowItEnded()
    {
        var (display, screens) = New();
        Assert.Null(display.Tell(0)); // nothing waits: nothing to say
        Assert.True(display.Switch(DisplayWhere.One, 1000));
        Assert.Equal("note\tdisplay\t15", display.Tell(1000));
        Assert.Null(display.Tell(1016));  // the same second: said once
        Assert.Null(display.Tell(1999));
        Assert.Equal("note\tdisplay\t14", display.Tell(2000));
        Assert.Null(display.Tell(2001));
        Assert.Equal("note\tdisplay\t3", display.Tell(13_500)); // a slow round skips seconds, it doesn't say old ones
        Assert.Equal("note\tdisplay\t1", display.Tell(15_999));
        Assert.Equal(["set One"], screens.Did);
        Assert.Equal("note\tdisplay\t0\ndone\tdisplay-back", display.Tell(16_000)); // the time ran out: back, and the app says so
        Assert.Equal(["set One", "restore"], screens.Did);
        Assert.Null(display.Tell(16_016));

        Assert.True(display.Switch(DisplayWhere.One, 20_000));
        Assert.Equal("note\tdisplay\t15", display.Tell(20_000));
        display.Keep();
        Assert.Equal("note\tdisplay\t0", display.Tell(20_500)); // kept: the notice closes, and nothing "went back"
        Assert.Null(display.Tell(40_000));

        Assert.True(display.Switch(DisplayWhere.Extend, 50_000));
        Assert.Equal("note\tdisplay\t15", display.Tell(50_000));
        display.Back();
        Assert.Equal("note\tdisplay\t0", display.Tell(50_500)); // the person's own "go back now": no need to say it went back
        Assert.Null(display.Tell(70_000));
    }

    [Fact]
    public void TheAppsLine_SaysWhereThePictureIs_HowManyScreens_AndTheHdr()
    {
        Assert.Equal("display\t0\t1\t-1", CouchDisplay.Line(DisplayWhere.One, 1, null));
        Assert.Equal("display\t1\t2\t0", CouchDisplay.Line(DisplayWhere.Extend, 2, false));
        Assert.Equal("display\t2\t3\t1", CouchDisplay.Line(DisplayWhere.Duplicate, 3, true));
        Assert.Equal("display\t0\t1\t0", CouchDisplay.Line(DisplayWhere.One, 0, false));    // the screen it is drawn on is one
        Assert.Equal("display\t0\t99\t0", CouchDisplay.Line(DisplayWhere.One, 5000, false));

        var (display, screens) = New();
        Assert.Equal("display\t1\t2\t0", display.Line());
        (screens.Now, screens.Count, screens.HasHdr) = (Duplicated, 3, true);
        Assert.Equal("display\t2\t3\t1", display.Line());
        (screens.Now, screens.Count, screens.HasHdr) = (OneScreen, 1, null);
        Assert.Equal("display\t0\t1\t-1", display.Line());
        screens.LayoutFails = new InvalidOperationException("QueryDisplayConfig failed (error 5).");
        Assert.Equal("display\t0\t1\t-1", display.Line()); // Windows doesn't say: nothing to choose
    }

    [Fact]
    public void Hdr_IsSetOnlyWhereThereIsOne()
    {
        var (display, screens) = New();
        Assert.True(display.SetHdr(true));
        Assert.True(display.SetHdr(false));
        Assert.Equal(["hdr True", "hdr False"], screens.Did);
        Assert.False(display.Pending);         // no count: the picture stays where it is
        Assert.False(File.Exists(Journal));
        screens.HasHdr = null;
        Assert.False(display.SetHdr(true));    // a screen without HDR
        Assert.Equal(["hdr True", "hdr False"], screens.Did);
    }

    // ---- what the app may ask ----

    [Fact]
    public void TheDisplayVerbs_AreAClosedList()
    {
        Assert.Equal(new CouchVerb(CouchVerbKind.Display, "", 0), CouchVerb.Parse("display\t0"));
        Assert.Equal(new CouchVerb(CouchVerbKind.Display, "", 2), CouchVerb.Parse("display\t2"));
        Assert.Equal(new CouchVerb(CouchVerbKind.DisplayKeep), CouchVerb.Parse("display-keep"));
        Assert.Equal(new CouchVerb(CouchVerbKind.DisplayBack), CouchVerb.Parse("display-back"));
        Assert.Equal(new CouchVerb(CouchVerbKind.Hdr, "", 1), CouchVerb.Parse("hdr\t1"));
        Assert.Equal(new CouchVerb(CouchVerbKind.Hdr, "", 0), CouchVerb.Parse("hdr\t0"));
        foreach (var line in new[] { "display", "display\t3", "display\t-1", "display\tone", "display\t1\t2", "display-keep\t1", "display-back\t0", "hdr", "hdr\t2", "hdr\ton", "Display\t1" })
            Assert.Null(CouchVerb.Parse(line));
        // 0, 1 and 2 are the three ways, in the app's order
        Assert.Equal((0, 1, 2), ((int)DisplayWhere.One, (int)DisplayWhere.Extend, (int)DisplayWhere.Duplicate));
        // only for a couch the person has in front of them
        foreach (var kind in new[] { CouchVerbKind.Display, CouchVerbKind.DisplayKeep, CouchVerbKind.DisplayBack, CouchVerbKind.Hdr })
        {
            Assert.False(new CouchVerb(kind).AllowedWhen(couchOpen: false));
            Assert.True(new CouchVerb(kind).AllowedWhen(couchOpen: true));
        }
        // the answer to the count is never held back behind another request; a switch is paced like anything that changes the PC
        Assert.Equal(0, CouchPace.IntervalMs(CouchVerbKind.DisplayKeep));
        Assert.Equal(0, CouchPace.IntervalMs(CouchVerbKind.DisplayBack));
        Assert.Equal(CouchPace.HeavyMs, CouchPace.IntervalMs(CouchVerbKind.Display));
        Assert.Equal(CouchPace.HeavyMs, CouchPace.IntervalMs(CouchVerbKind.Hdr));
    }
}
