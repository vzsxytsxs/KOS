using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's couch app extras (shell\couch, through KosCouchCore.dll): TV mode's row and setup, the corner notices and
/// their list, and when the window goes dark.</summary>
public sealed partial class CouchAppTests
{
    [DllImport(D)] static extern long KosCouchDimAfter(int minutes, long windowsSeconds);

    const string TvScreens = "\nfeed tv-screens\t-1\t-1\t2\tLG TV\tDell U2720Q";

    [Fact]
    public void TvMode_BeforeATvIsChosen_AOpensItsSetup_AndSaveSendsTheChoice()
    {
        var setup = OnControl("Tv") + "\nfeed tv\t0\t0\t0" + Press("A");
        Assert.Equal("press do=TvScreens verb=tv-screens", Last(setup)); // the engine is asked for the screens
        Assert.Equal("TvSetup 1 0", At(setup, "note tvthen ti"));
        var listed = setup + TvScreens;
        Assert.Equal("2 -1 -1 2", At(listed, "tvscreens tvscreen tvoutput tvhdr"));
        // with no screen chosen, Save does nothing: the setup stays open
        Assert.Equal(("None", "TvSetup"), (Did(Last(listed + Press("A", "A"))), At(listed + Press("A", "A"), "note")));
        // screen: the first; sound: the first output; HDR: from "as it is" to on (2 -> 0 is off, 1 on: Right twice)
        var chosen = listed + Press("Right", "Down", "Right", "Down", "Right", "Right");
        Assert.Equal("0 0 1 2", At(chosen, "tvscreen tvoutput tvhdr ti"));
        var saved = chosen + Press("A", "A"); // A on a row goes to Save, A on Save sends it
        Assert.Equal("press do=TvSetup 0,0,1 verb=tv-setup\t0,0,1", Last(saved));
        Assert.Equal("None 1", At(saved, "note tvthen")); // TV mode is asked for only once the engine says it is saved (below)
        // once the engine says it is saved, TV mode goes on; not saved (or a setup opened from its own row), it doesn't
        Assert.Equal(("Tv 1", "tv\t1", "0"), (Did(Last(saved + "\nfeed done\ttv-saved")), Verb(Last(saved + "\nfeed done\ttv-saved")), At(saved + "\nfeed done\ttv-saved", "tvthen")));
        Assert.Equal(("None", "0"), (Did(Last(saved + "\nfeed done\tfailed")), At(saved + "\nfeed done\tfailed", "tvthen")));
        Assert.Equal("None", Did(Last(saved + "\nfeed done\tfailed\nfeed done\ttv-saved")));
        Assert.Equal("None", Did(Last(OnControl("TvSetup") + Press("A") + TvScreens + Press("Right", "A", "A") + "\nfeed done\ttv-saved")));
        // the first press on the screen row takes the first screen, either way; "leave the sound as it is" is sent as 99
        Assert.Equal("press do=TvSetup 0,99,2 verb=tv-setup\t0,99,2", Last(listed + Press("Left", "A", "A")));
        // Cancel, and B: closed, nothing asked, and TV mode isn't turned on after
        Assert.Equal(("None", "None 0"), (Did(Last(listed + Press("Right", "A", "Right", "A"))), At(listed + Press("Right", "A", "Right", "A"), "note tvthen")));
        Assert.Equal("None 0", At(listed + Press("B"), "note tvthen"));
        // its own row opens the setup too, without turning TV mode on after
        Assert.Equal("TvSetup 0", At(OnControl("TvSetup") + Press("A"), "note tvthen"));
    }

    [Fact]
    public void TvMode_OnceATvIsChosen_AOnItsRowSwitchesIt_AsTheEngineSays()
    {
        var on = OnControl("Tv") + "\nfeed tv\t0\t1\t0";
        Assert.Equal("press do=Tv 1 verb=tv\t1", Last(on + Press("A")));
        Assert.Equal("0", At(on + Press("A"), "tv")); // the row shows what the engine says, not what was asked
        Assert.Equal("press do=Tv 0 verb=tv\t0", Last(on + "\nfeed tv\t1\t1\t1" + Press("A")));
        Assert.Equal("1 1 1", At(on + "\nfeed tv\t1\t1\t1", "tv tvconf tvstart"));
        // a tv line out of its range changes nothing
        foreach (var bad in new[] { "tv\t2\t1\t0", "tv\t1\t1", "tv\t1\tx\t0" })
            Assert.Equal("0 1", At(on + "\nfeed " + bad, "tv tvconf"));
        // what didn't come back is said, by its names
        Assert.Contains("said=Not put back as before TV mode (changed meanwhile, or refused): the sound output, HDR.",
            Last(on + "\nfeed done\ttv-missed\tsound,hdr"));
        // each name once, in the app's order, however often and in whatever order the line says it; a name it doesn't know is left out
        Assert.EndsWith("said=Not put back as before TV mode (changed meanwhile, or refused): the screens, HDR.",
            Last(on + "\nfeed done\ttv-missed\t" + string.Concat(Enumerable.Repeat("hdr,screen,other,", 200)) + "screen"));
        Assert.DoesNotContain("said=", Last(on + "\nfeed done\ttv-missed\tother,screens"));
    }

    [Fact]
    public void ANotice_IsShownInTheCorner_AndKeptInItsList_WithoutMovingTheFocus()
    {
        var on = OnControl("Profile");
        var battery = on + "\nfeed notice\tbattery\t\t12";
        Assert.Equal("feed changed=1 show=0 hide=0 quit=0 do=None verb= toast= corner=The controller's battery is low (12%).", Last(battery));
        Assert.Equal("1 Profile None Notice", At(battery, "alerts control note cue"));
        Assert.EndsWith("corner=Neon Drift closed with an error.", Last(battery + "\nfeed notice\tcrash\tNeon Drift\t0"));
        Assert.EndsWith("corner=Steam finished downloading Adrift.", Last(battery + "\nfeed notice\tdownload\tAdrift\t0"));
        // what isn't a notice is left out: another kind, a game's notice without its name, a value out of range
        foreach (var bad in new[] { "notice\tupdate\tX\t0", "notice\tcrash\t\t0", "notice\tbattery\t\t101", "notice\tbattery\t12" })
            Assert.Equal("1", At(battery + "\nfeed " + bad, "alerts"));
        // the list keeps the last twenty, and opens from its row; A or B closes it
        var many = on + string.Concat(Enumerable.Range(0, 25).Select(i => "\nfeed notice\tdownload\tGame " + i + "\t0"));
        Assert.Equal("20", At(many, "alerts"));
        var list = many + Press("Down", "A");
        Assert.Equal("Alerts Alerts", At(list, "control note"));
        Assert.Equal("None", At(list + Press("B"), "note"));
        Assert.Equal("None", At(list + Press("A"), "note"));
    }

    [Fact]
    public void IdleLongEnough_InFront_TheWindowGoesDark_AndTheFirstPressOnlyBringsItBack()
    {
        // not before its time, not behind a game, not when turned off
        Assert.Equal(("idle dark=0", "0"), (Last(Base + "\nidle 299999 300000 1"), At(Base + "\nidle 299999 300000 1", "dim")));
        Assert.Equal("idle dark=0", Last(Base + "\nidle 900000 300000 0"));
        Assert.Equal("idle dark=0", Last(Base + "\nidle 900000 0 1"));
        var dark = Base + "\nidle 300000 300000 1";
        Assert.Equal(("idle dark=1", "1"), (Last(dark), At(dark, "dim")));
        Assert.Equal("idle dark=0", Last(dark + "\nidle 400000 300000 1")); // already dark: nothing new to draw
        // the first press only wakes: A doesn't open the game's page, and makes no sound; the second does what it always did
        Assert.Equal(("None", "0 Games Grid 0 None"), (Did(Last(dark + Press("A"))), At(dark + Press("A"), "dim screen zone gi cue")));
        Assert.Equal("0 Games Grid 0", At(dark + Press("Right"), "dim screen zone gi")); // nor does a direction move
        Assert.Equal("0 Detail", At(dark + Press("A", "A"), "dim screen"));
        // the logo button too: it wakes, and doesn't close couch mode
        Assert.Equal("None", Did(Last(dark + Press("Logo"))));
        // a window that opens again isn't dark
        Assert.Equal("0", At(dark + "\nfeed hide\nfeed show\ttap", "dim"));
    }

    [Theory]
    [InlineData(5, 0, 300_000)]    // Windows never turns the screen off: the user's minutes
    [InlineData(5, 900, 300_000)]  // Windows' fifteen minutes are after the user's five
    [InlineData(5, 120, 90_000)]   // Windows' two minutes are sooner: dark thirty seconds before them
    [InlineData(5, 40, 20_000)]    // under a minute: dark halfway
    [InlineData(5, 1, 1_000)]      // never sooner than a second
    [InlineData(0, 120, 0)]        // the user turned it off
    public void TheWindowGoesDark_BeforeWindowsTurnsTheScreenOff(int minutes, long windowsSeconds, long ms) =>
        Assert.Equal(ms, KosCouchDimAfter(minutes, windowsSeconds));
}
