using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's game page in the couch app (shell\couch, through KosCouchCore.dll): a game hidden from the grid, its
/// sessions and captures, and its own settings.</summary>
public sealed partial class CouchAppTests
{
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchToggleHidden(string startConfig, string id, out int result, char[] config, int configLength, char[] output, int outLength);

    /// What hiding (or showing again) a game leaves in KOS Start's config, after KOS Start itself read and wrote it; no id: only read.
    static (int Result, string Config, string[] Hidden) Hide(string config, string id)
    {
        char[] after = new char[1 << 16], ids = new char[1 << 16];
        var length = KosCouchToggleHidden(config, id, out var result, after, after.Length, ids, ids.Length);
        Assert.True(length >= 0, "the config didn't fit");
        return (result, new string(after).TrimEnd('\0'), new string(ids, 0, length).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void AHiddenGame_LeavesTheGrid_AndShowsOnlyUnderItsOwnFilter()
    {
        // nothing hidden: no such filter
        Assert.Equal("all,Steam,Epic,GOG,EA,Ubisoft,Riot,*", At(Base, "filters"));
        var hidden = Base + "\nhidden epic:2,STEAM:1";
        var s = State(hidden);
        Assert.Equal("all,Steam,Epic,GOG,EA,Ubisoft,Riot,*,#", s["filters"]);
        Assert.StartsWith("ea:3,gog:4,", s["list"]);
        Assert.Equal(14, s["list"].Split(',').Length);
        Assert.Equal("ea:3", s["continue"]); // nor is a hidden game the one to continue
        // under its store's filter and the favorites neither; under its own, only they
        Assert.Equal("steam:5,steam:7,steam:12,steam:15", At(hidden + Press("Up", "Right", "A"), "list"));
        Assert.Equal("steam:1,epic:2", At(hidden + Press("Up") + Times("Right", 8) + Press("A"), "list"));
        // the last one shown again: the filter is gone, and the grid is every game's
        Assert.Equal(("all", "16"), (At(hidden + Press("Up") + Times("Right", 8) + Press("A") + "\nhidden", "filter"),
            At(hidden + Press("Up") + Times("Right", 8) + Press("A") + "\nhidden", "list").Split(',').Length.ToString()));
    }

    [Fact]
    public void ThePagesThirdButton_HidesTheGame_OrShowsItAgain_AndGoesBackToTheGrid()
    {
        var page = Base + Press("A", "Right", "Right");
        Assert.Equal(("Detail", "2"), (At(page, "screen"), At(page, "di")));
        Assert.Contains("A:Hide,", At(page, "hints"));
        Assert.Equal("2", At(page + Press("Right"), "di")); // the last button
        Assert.Equal("press do=Hide steam:1 verb=", Last(page + Press("A"))); // the app's own: the engine is asked nothing
        Assert.Equal("Games", At(page + Press("A"), "screen"));
        // a hidden game's page (opened under its filter) offers to show it again
        var shown = Base + "\nhidden steam:1" + Press("Up") + Times("Right", 8) + Press("A", "Down", "A", "Right", "Right");
        Assert.Equal(("Detail", "steam:1"), (At(shown, "screen"), At(shown, "detail")));
        Assert.Contains("A:Show again,", At(shown, "hints"));
        Assert.Equal("press do=Hide steam:1 verb=", Last(shown + Press("A")));
    }

    [Fact]
    public void HidingAGame_IsKeptInKosStartsConfig_ThroughKosStartsOwnWrites_AndShowingAgainTakesItOut()
    {
        var (first, one, ids) = Hide("""{"version":1,"layout":"B1","pins":["game:steam:9"]}""", "steam:1");
        Assert.Equal((1, "steam:1"), (first, string.Join('|', ids)));
        Assert.Contains("\"hidden\":[\"steam:1\"]", one);
        Assert.Contains("\"game:steam:9\"", one); // the pins and the layout are KOS Start's and stay
        Assert.Contains("\"B1\"", one);
        // the app closed and opened: read again from the file's text alone
        Assert.Equal(new[] { "steam:1" }, Hide(one, "").Hidden);
        var (second, two, both) = Hide(one, @"added:C:\Games\Pixel Kart\kart.exe");
        Assert.Equal((1, "steam:1|" + @"added:C:\Games\Pixel Kart\kart.exe"), (second, string.Join("|", both)));
        var (third, three, left) = Hide(two, "STEAM:1"); // ids compare as the library's do
        Assert.Equal((0, @"added:C:\Games\Pixel Kart\kart.exe"), (third, string.Join("|", left)));
        var (_, four, none) = Hide(three, @"added:C:\Games\Pixel Kart\kart.exe");
        Assert.Empty(none);
        Assert.DoesNotContain("hidden", four); // nothing hidden: nothing written
        // what can't be a game's id is refused, and a file that names one isn't believed
        Assert.Equal(-1, Hide("", "notagame").Result);
        Assert.Equal(-1, Hide("", "steam:1\n").Result);
        Assert.Equal(new[] { "steam:2" }, Hide("""{"version":1,"hidden":["steam:2","steam:2","bad","steam:\u0007", 5]}""", "").Hidden);
    }
}
