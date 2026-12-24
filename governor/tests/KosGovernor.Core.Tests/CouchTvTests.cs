using KosToolbox.Core.Gpu;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's TV mode (phase 26d), the engine's side: one press puts the picture on the TV alone, the sound on its output and HDR as
/// chosen; it goes back by itself in 15 s unless kept, like a switch of where; leaving it puts back what it changed, read back, and
/// leaves alone (and names) what someone changed meanwhile; an engine that stopped puts it back at its next start; the choice is kept.
/// Screens and sound are fakes: nothing real is read or changed.
/// </summary>
public sealed class CouchTvTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "kos-couch-tv-" + Guid.NewGuid().ToString("N"));
    string Journal => Path.Combine(_folder, "couch-display.json");

    public CouchTvTests() => Directory.CreateDirectory(_folder);
    public void Dispose() => Directory.Delete(_folder, true);

    sealed class Sound : ICouchSound
    {
        public string? Now = "speakers";
        public readonly List<string> Did = [];
        public string? Default() => Now;
        public string? Set(string id) { Did.Add(id); Now = id; return null; }
    }

    static readonly CouchTvChoice Tv = new("TV|Living room", "tv-hdmi", 1);

    (CouchDisplay Display, CouchDisplayTests.Screens Screens, Sound Sound) New()
    {
        var screens = new CouchDisplayTests.Screens(Journal) { HasHdr = false };
        var sound = new Sound();
        return (new CouchDisplay(screens, Journal) { Sound = sound }, screens, sound);
    }

    [Fact]
    public void OnePress_TheTvAlone_ItsSound_AndHdr_SavedFirst_AndBackIn15sUnlessKept()
    {
        var (display, screens, sound) = New();
        Assert.True(display.TvSwitch(Tv, 0));
        Assert.True(screens.SavedFirst);
        Assert.Equal(["only TV|Living room", "hdr True"], screens.Did);
        Assert.Equal("tv-hdmi", sound.Now);
        Assert.True(display.TvOn);
        Assert.True(display.Pending);
        Assert.False(display.Tick(14_999));
        Assert.True(display.Tick(15_000)); // nobody kept it
        Assert.Equal(["only TV|Living room", "hdr True", "hdr False", "restore"], screens.Did); // HDR while the TV is still the screen
        Assert.Equal("speakers", sound.Now);
        Assert.Null(screens.Alone()); // both screens on again, as before
        Assert.False(display.TvOn);
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void Kept_StaysOnUntilLeft_ThenEverythingGoesBack()
    {
        var (display, screens, sound) = New();
        Assert.True(display.TvSwitch(Tv, 0));
        display.Keep();
        Assert.False(display.Pending);
        Assert.True(display.TvOn);
        Assert.True(File.Exists(Journal)); // kept, but still to put back when TV mode is left
        Assert.False(display.Tick(1_000_000));
        Assert.False(display.TvSwitch(Tv, 0));                     // on already
        Assert.False(display.Switch(DisplayWhere.Extend, 0));      // the screens are TV mode's meanwhile
        Assert.Empty(display.TvOff());
        Assert.Equal("speakers", sound.Now);
        Assert.Equal(["only TV|Living room", "hdr True", "hdr False", "restore"], screens.Did);
        Assert.False(display.TvOn);
        Assert.False(File.Exists(Journal));
        Assert.Empty(display.TvOff()); // off already: nothing
    }

    [Fact]
    public void WhatWasChangedMeanwhile_IsLeftAlone_AndNamed()
    {
        var (display, screens, sound) = New();
        Assert.True(display.TvSwitch(Tv, 0));
        display.Keep();
        sound.Now = "headset";   // the person picked another output by hand
        screens.HasHdr = false;  // and turned HDR off
        Assert.Equal(["hdr", "sound"], display.TvOff());
        Assert.Equal("headset", sound.Now);
        Assert.Equal(["tv-hdmi"], sound.Did); // never set back over theirs
        Assert.Equal(["only TV|Living room", "hdr True", "restore"], screens.Did); // the screens still as TV mode left them: back
    }

    [Fact]
    public void ScreensChangedMeanwhile_StayAsTheyAre()
    {
        var (display, screens, _) = New();
        Assert.True(display.TvSwitch(Tv, 0));
        display.Keep();
        screens.Now = CouchDisplayTestsLayouts.Extended; // Win+P meanwhile
        Assert.Equal(["hdr", "screen"], display.TvOff()); // HDR isn't touched off the TV either
        Assert.DoesNotContain("restore", screens.Did);
    }

    [Fact]
    public void WhatWasSoAlready_IsNotChanged_NorPutBack()
    {
        var (display, screens, sound) = New();
        screens.Lone = "TV|Living room";
        screens.Now = CouchDisplayTestsLayouts.One;
        screens.HasHdr = true;
        sound.Now = "tv-hdmi";
        Assert.True(display.TvSwitch(Tv, 0));
        display.Keep();
        Assert.Empty(screens.Did);
        Assert.Empty(sound.Did);
        Assert.Empty(display.TvOff());
        Assert.Empty(screens.Did);
        Assert.Empty(sound.Did);
    }

    [Fact]
    public void AnEngineThatStopped_PutsItBackAtItsNextStart()
    {
        var (display, screens, sound) = New();
        Assert.True(display.TvSwitch(Tv, 0));
        display.Keep();
        var next = new CouchDisplay(screens, Journal) { Sound = sound }; // the engine started again
        next.RecoverAtStart();
        Assert.Equal("speakers", sound.Now);
        Assert.Contains("restore", screens.Did);
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void NoTvChosen_OrWindowsRefusing_ChangesNothing()
    {
        var (display, screens, sound) = New();
        Assert.False(display.TvSwitch(new CouchTvChoice("", "tv-hdmi", 1), 0));
        screens.SetFails = new InvalidOperationException("refused");
        Assert.False(display.TvSwitch(Tv, 0));
        Assert.False(display.TvOn);
        Assert.Equal("speakers", sound.Now);
        Assert.False(File.Exists(Journal));
    }

    [Theory]
    [InlineData("TV|Living room", "out", 1, "TV|Living room", "out", 1)]
    [InlineData(null, null, null, "", null, -1)]
    [InlineData("a\nb", "x\ty", 2, "", null, -1)]
    [InlineData("TV|Living room", "", 0, "TV|Living room", null, 0)]
    public void TheChoice_TakesOnlyWhatFits(string? screen, string? output, int? hdr, string wantScreen, string? wantOutput, int wantHdr) =>
        Assert.Equal(new CouchTvChoice(wantScreen, wantOutput, wantHdr), CouchTvChoice.From(screen, output, hdr));

    [Theory]
    [InlineData("tv\t1", CouchVerbKind.Tv, 1)]
    [InlineData("tv\t0", CouchVerbKind.Tv, 0)]
    [InlineData("tv-screens", CouchVerbKind.TvScreens, 0)]
    [InlineData("tv-setup\t0,99,2", CouchVerbKind.TvSetup, 0)]
    [InlineData("tv-setup\t7,15,1", CouchVerbKind.TvSetup, 0)]
    public void TheAppsTvLines_AreTaken(string line, CouchVerbKind kind, int value)
    {
        var verb = CouchVerb.Parse(line);
        Assert.Equal(kind, verb?.Kind);
        Assert.Equal(value, verb!.Value.Value);
        Assert.False(verb.Value.AllowedWhen(couchOpen: false)); // none of them for a couch that isn't open
    }

    [Theory]
    [InlineData("tv\t2")]
    [InlineData("tv")]
    [InlineData("tv-screens\tx")]
    [InlineData("tv-setup\t8,0,0")]   // a ninth screen: never sent
    [InlineData("tv-setup\t0,16,0")]  // an output past the list's limit, not "leave it"
    [InlineData("tv-setup\t0,0,3")]
    [InlineData("tv-setup\t0,0")]
    [InlineData("tv-setup\t-1,0,0")]
    [InlineData("tv-setup\t0, 0,0")]
    public void AnythingElse_IsRefused(string line) => Assert.Null(CouchVerb.Parse(line));

    [Fact]
    public void TheEnginesTvLines()
    {
        Assert.Equal("tv\t1\t0\t1", CouchLines.Tv(true, false, true));
        Assert.Equal("tv-screens\t1\t-1\t2\tMonitor\tLiving room", CouchLines.TvScreens(["Monitor", "Living\troom"], 1, -1, -1));
        Assert.Equal("tv-screens\t-1\t3\t0\tA", CouchLines.TvScreens(["A"], 5, 3, 0)); // a place past the list is none
    }

    [Fact]
    public void TheChoice_IsKept()
    {
        var path = @"Software\TheKOS\Tests\CouchTv-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.False(CouchTvChoice.Read(path).Configured);
            Assert.True(Tv.Save(path));
            Assert.Equal(Tv, CouchTvChoice.Read(path));
            Assert.True((Tv with { Output = null, Hdr = -1 }).Save(path));
            Assert.Equal(Tv with { Output = null, Hdr = -1 }, CouchTvChoice.Read(path));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }
}

/// <summary>CouchDisplayTests' layouts, for the TV tests.</summary>
static class CouchDisplayTestsLayouts
{
    static byte[] PathOf(uint source, uint target)
    {
        var path = new byte[72];
        BitConverter.GetBytes(source).CopyTo(path, 8);
        BitConverter.GetBytes(target).CopyTo(path, 28);
        return path;
    }

    public static readonly DisplayLayout One = new(PathOf(0, 100), new byte[64]), Extended = new([.. PathOf(0, 100), .. PathOf(1, 101)], new byte[128]);
}
