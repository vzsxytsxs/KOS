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
        Assert.Equal("all,Steam,Epic,GOG,EA,Ubisoft,Riot,*,?", At(Base, "filters"));
        var hidden = Base + "\nhidden epic:2,STEAM:1";
        var s = State(hidden);
        Assert.Equal("all,Steam,Epic,GOG,EA,Ubisoft,Riot,*,#,?", s["filters"]);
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

    // ---- the page's rows: the game's settings, captures and sessions ----

    /// Final Route's page as the engine says it: a session on 18 December at 21:03 UTC with everything measured, one the day
    /// before at 20:00 with nothing; the FPS limit held off (anti-cheat), the second of two GPU profiles, no HDR of its own, vibrance 62.
    const string SheetLines = "\nfeed sheet-begin\tsteam:1\nfeed session\t1797627780\t72\t143\t98\t71\t68\nfeed session\t1797537600\t10\t-1\t-1\t-1\t-1"
        + "\nfeed sheet-settings\t2\t75\t1\t-1\t62\t-1\tCool\tQuiet\nfeed sheet-end";
    static string Page => Base + Press("A") + SheetLines; // not a field: Base is another file's, and may not be set yet

    [Fact]
    public void OpeningAGamesPage_AsksTheEngineForIt_AndItsRowsComeWhenTheyArrive()
    {
        Assert.Equal("press do=Sheet steam:1 verb=sheet\tsteam:1", Last(Base + Press("A")));
        Assert.Equal(("", "0"), (At(Base + Press("A"), "page"), At(Base + Press("A", "Down"), "di"))); // nothing arrived yet: the buttons alone
        var s = State(Page);
        Assert.Equal(("steam:1", "Held off (anti-cheat mode)(grey)|Quiet|Default|62%|Default"), (s["page"], s["sets"]));
        Assert.Equal("12/18 21:03  ·  1 h 12 min  ·  143 FPS  ·  1% low 98  ·  CPU up to 71 °C  ·  GPU up to 68 °C|12/17 20:00  ·  10 min", s["rows"]);
        Assert.StartsWith("18/12 21:03  ·  1 h 12 min  ·  143 FPS  ·  1% mín. 98  ·  CPU até 71 °C", At(Page + "\npt", "rows"));
        // another game's block isn't this page's; nor is a line out of its ranges taken
        Assert.Equal("", At(Page + "\nfeed sheet-begin\tepic:2\nfeed sheet-settings\t0\t0\t-1\t-1\t-1\t-1\nfeed sheet-end", "page"));
        foreach (var bad in new[] { "sheet-settings\t2\t75\t2\t-1\t62\t-1\tCool\tQuiet", "sheet-settings\t64\t75\t1\t-1\t62\t-1\tCool\tQuiet", "sheet-settings\t2\t75\t1\t2\t62\t-1",
            "sheet-settings\t2\t75\t-1\t-1\t101\t-1", "sheet-settings\t2\t75\t1\t-1\t62\t8\tCool\tQuiet", "sheet-settings\t2\t75\t1\t-1\t62\tCool\tQuiet" }) // the last: no light bar field
            Assert.Equal("Held off (anti-cheat mode)(grey)|Quiet|Default|62%|Default", At(Page + "\nfeed " + bad, "sets"));
        var many = Base + Press("A") + "\nfeed sheet-begin\tsteam:1" + string.Concat(Enumerable.Range(0, 30).Select(i => $"\nfeed session\t{1797537600 + i}\t10\t-1\t-1\t-1\t-1"))
            + "\nfeed session\tx\t10\t-1\t-1\t-1\t-1\nfeed sheet-settings\t4\t0\t-1\t-1\t-1\t-1\nfeed sheet-end";
        Assert.Equal(20, At(many, "rows").Split('|').Length);
        Assert.Equal("Default|No profile to choose: the toolbox's Games page gives one first|Default|Default|Default", At(many, "sets").Replace("(grey)", "")); // no names: nothing to choose
    }

    [Fact]
    public void OnThePagesRows_UpAndDownMove_AndLeftAndRightChangeASetting_UnlessItIsGrey()
    {
        Assert.Equal("3", At(Page + Press("Right", "Down"), "di")); // from any button, down to the first row
        Assert.Equal("0", At(Page + Press("Down", "Up"), "di"));
        Assert.Equal("10", At(Page + Times("Down", 12), "di"));     // the last session
        Assert.Equal("8", At(Page + Times("Down", 12) + Press("Up", "Up"), "di"));
        // the FPS limit is held off by anti-cheat compatibility: nothing is asked, and the press is denied
        Assert.Equal(("None", "Deny"), (Did(Last(Page + Press("Down", "Right"))), At(Page + Press("Down", "Right"), "cue")));
        Assert.Equal("None", Did(Last(Page + Press("Down", "A")))); // A changes no setting
        Assert.Equal("press do=GameSet verb=game-set\t3", Last(Page + Press("Down", "Down", "Right"))); // the GPU profile, up
        Assert.Equal("press do=GameSet verb=game-set\t2", Last(Page + Press("Down", "Down", "Left")));
        Assert.Equal("press do=GameSet verb=game-set\t6", Last(Page + Times("Down", 4) + Press("Left")));  // the vibrance, down
        Assert.Equal("press do=GameSet verb=game-set\t9", Last(Page + Times("Down", 5) + Press("Right")));  // the light bar's color, up
        Assert.Equal("4", At(Page + Press("Down", "Down", "Right"), "di")); // the focus stays on its row
        // the page shows what the engine answers, not what was asked
        Assert.Equal("Held off (anti-cheat mode)(grey)|Cool|On|Default|Yellow", At(Page + Press("Down", "Down", "Left") + "\nfeed sheet-settings\t2\t75\t0\t1\t-1\t3\tCool\tQuiet", "sets"));
        // the light bar's color counts only with the option set to By game: otherwise the row says so, and nothing is asked
        var notByGame = Page + "\nfeed sheet-settings\t34\t75\t1\t-1\t62\t3\tCool\tQuiet";
        Assert.EndsWith("|62%|Only with the light bar set to By game (Controls)(grey)", At(notByGame, "sets"));
        Assert.Equal("None", Did(Last(notByGame + Times("Down", 5) + Press("Right"))));
        // a game whose program isn't known: every setting is grey, and says why
        var unknown = Base + Press("A") + "\nfeed sheet-begin\tsteam:1\nfeed sheet-settings\t1\t0\t-1\t-1\t-1\t-1\nfeed sheet-end";
        Assert.Equal(string.Join('|', Enumerable.Repeat("Run the game once first(grey)", 5)), At(unknown, "sets"));
        foreach (var row in new[] { 1, 2, 3, 4, 5 }) Assert.Equal("None", Did(Last(unknown + Times("Down", row) + Press("Right"))));
        // the sessions push the page up, so the one in focus is on the screen
        Assert.Equal(("0", "146", "202"), (At(Page + Times("Down", 6), "scroll"), At(Page + Times("Down", 7), "scroll"), At(Page + Times("Down", 8), "scroll")));
    }

    [Fact]
    public void TheGamesCaptures_AndASessions_OpenInTheCapturesGrid_AndBGoesBackToThePage()
    {
        var all = Page + Times("Down", 6) + Press("A");
        Assert.Equal("press do=GameCaptures verb=game-captures\t99", Last(all));
        Assert.Equal(("Captures", "99", ""), (At(all, "screen"), At(all, "frompage"), At(all, "captures"))); // emptied until the game's arrive
        var listed = all + "\nfeed captures-begin\nfeed capture\tc\t30\tC:\\Clips\\KOS Replay 2026-12-18 21-10-00.mp4\nfeed capture\ts\t-1\tC:\\Shots\\Screenshot 2026-12-18 21-05-00.png\nfeed captures-end";
        Assert.Equal("KOS Replay 2026-12-18 21-10-00.mp4|c|0:30,Screenshot 2026-12-18 21-05-00.png|s|", At(listed, "captures"));
        // the same viewer and the same "open in its app" as the tab's
        Assert.Equal(("Viewer", "Screenshot 2026-12-18 21-05-00.png"), (At(listed + Press("Right", "A"), "screen"), At(listed + Press("Right", "A"), "viewing")));
        Assert.Equal("press do=OpenCapture KOS Replay 2026-12-18 21-10-00.mp4 verb=capture\tKOS Replay 2026-12-18 21-10-00.mp4", Last(listed + Press("X")));
        Assert.Equal(("Captures", "99"), (At(listed + Press("A", "B"), "screen"), At(listed + Press("A", "B"), "frompage")));
        Assert.Equal(("Detail", "8", "", "steam:1"), (At(listed + Press("B"), "screen"), At(listed + Press("B"), "di"), At(listed + Press("B"), "frompage"), At(listed + Press("B"), "detail")));
        // a session's: its place in the list the engine sent
        var second = Page + Times("Down", 8) + Press("A");
        Assert.Equal("press do=GameCaptures verb=game-captures\t1", Last(second));
        Assert.Equal(("Captures", "1"), (At(second, "screen"), At(second, "frompage")));
        Assert.Equal(("Detail", "10"), (At(second + Press("B"), "screen"), At(second + Press("B"), "di")));
        // another tab from there is the tab itself: the Captures tab asks for every capture again
        Assert.Equal(("Controls", ""), (At(all + Press("LB"), "screen"), At(all + Press("LB"), "frompage")));
        Assert.Equal("press do=Captures verb=captures", Last(all + Press("LB", "RB")));
        Assert.Equal("", At(all + Press("LB", "RB"), "frompage"));
    }
}
