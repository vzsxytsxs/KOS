using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Couch (phase 26a), the app's side without its window: what is in focus and what each button does on every screen, the
/// notices, what the engine's lines change, the favorites kept as KOS Start's game pins, the times shown and the layout at three
/// screen sizes (shell\couch\CouchCore.cpp and CouchDraw.cpp through shell\bin\KosCouchCore.dll, built by shell\build.cmd; a
/// missing DLL fails, it is never skipped). Every script runs over a new state.
/// </summary>
public sealed partial class CouchAppTests
{
    internal static readonly string ShellFolder = FindShell();
    static readonly string Dll = Path.Combine(ShellFolder, "bin", "KosCouchCore.dll");

    static string FindShell([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "couch", "CouchCore.cpp"))) return Path.Combine(dir.FullName, "shell");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static CouchAppTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosCouchCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchRun(string script, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchRender(string script, int width, int height, string png, string clock, long now, int offsetMinutes, string? toast, char[] boxes, int boxesLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchMoves(string script, char[] output, int outLength);
    [DllImport(D)] static extern int KosCouchColumns(int width, int height);
    [DllImport(D)] static extern int KosCouchCaptureColumns(int width, int height);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchFavoriteIds(string startConfig, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchToggleFavorite(string startConfig, string id, out int result, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchTime(long played, long now, int offsetMinutes, int portuguese, char[] output, int outLength);
    [DllImport(D)] static extern int KosCouchWave(int cue, byte[]? output, int outLength);

    // ---- the scene every test starts from: the preview's library ----

    static string G(string id, string name, string launcher, long lastPlayed, int minutes = 0, string profile = "") =>
        $"feed game\t{id}\t{name}\t{launcher}\t\t\t\t{lastPlayed}\t{minutes}\t{profile}";

    /// Sixteen games as the engine lists them (last played first; the two last never played), three of them favorites.
    static readonly string Library = string.Join('\n',
        "feed games-begin",
        G("steam:1", "Final Route", "Steam", 1797473400, 2475, "Competitive"), G("epic:2", "Echoes of Mars", "Epic", 1797300000, 300, "Balanced"),
        G("ea:3", "League 26", "EA", 1797200000), G("gog:4", "Dark Valley", "GOG", 1796900000, 95), G("steam:5", "Neon Drift", "Steam", 1796800000, 38, "Competitive"),
        G("ubisoft:6", "Fort Nine", "Ubisoft", 1796700000), G("steam:7", "High Tide", "Steam", 1796600000), G(@"added:C:\Games\Pixel Kart\kart.exe", "Pixel Kart", "Added", 1796500000),
        G("riot:9", "Steel Sky", "Riot", 1796400000), G("ea:10", "Last Lap", "EA", 1796300000), G("epic:11", "Slow City", "Epic", 1796200000), G("steam:12", "Thin Ice", "Steam", 1796100000),
        G("gog:13", "White Noise", "GOG", 1796000000), G("ubisoft:14", "Tower 7", "Ubisoft", 1795900000), G("steam:15", "Adrift", "Steam", 0), G("riot:16", "Gunpowder", "Riot", 0),
        "feed games-end",
        "favorites ea:3,ubisoft:6,ea:10");

    const string Facts = "\nfeed audio\t70\t0\nfeed gamemode\t1\nfeed profiles\t0\tCompetitive\tBalanced\tQuiet\nfeed outputs\t1\ta\tHeadphones (USB)\tb\tTV (HDMI)\tc\tSpeakers\nfeed battery\t2";
    const string Open = "\nfeed show\ttap";
    const string NeonDriftRuns = "\nfeed running\tsteam:5\tNeon Drift\tSteam\tCompetitive\t1797552540";
    /// Couch mode just opened by the button, no game running: the focus on the first cover.
    static readonly string Base = Library + Facts + Open;
    /// Opened by the button with a game behind: "playing now".
    static readonly string Playing = Library + Facts + NeonDriftRuns + Open;

    static string Press(params string[] buttons) => string.Concat(buttons.Select(b => "\npress " + b));
    static string Times(string button, int count) => Press(Enumerable.Repeat(button, count).ToArray());

    static string[] Run(string script)
    {
        var output = new char[1 << 16];
        var length = KosCouchRun(script, output, output.Length);
        Assert.True(length >= 0, "the answer didn't fit");
        return new string(output, 0, length).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// The answer to the script's last feed or press.
    static string Last(string script) => Run(script)[^1];

    static readonly string[] Keys = ["screen", "zone", "gi", "fi", "hi", "di", "ci", "control", "held", "ni", "filter", "detail", "note", "hero", "continue", "running", "volume", "muted", "gamemode",
        "profile", "out", "battery", "percent", "pad", "where", "screens", "hdr", "seconds", "sounds", "opensound", "cue", "ki", "viewing", "captures", "scroll",
        "tv", "tvconf", "tvstart", "tvthen", "ti", "tvscreen", "tvscreens", "tvoutput", "tvhdr", "alerts", "dim",
        "keys", "key", "abc", "light", "pi", "overlay", "typing", "query", "test", "page", "sets", "rows", "frompage", "filters", "list", "hints"];

    /// The state the script leaves, by name (CouchTest.cpp's dump).
    static Dictionary<string, string> State(string script)
    {
        var dump = Run(script + "\ndump")[^1];
        var state = new Dictionary<string, string>();
        var at = 0;
        for (var i = 0; i < Keys.Length; i++)
        {
            var start = dump.IndexOf(Keys[i] + "=", at, StringComparison.Ordinal);
            Assert.True(start >= 0, $"no {Keys[i]} in: {dump}");
            start += Keys[i].Length + 1;
            var end = i + 1 < Keys.Length ? dump.IndexOf(" " + Keys[i + 1] + "=", start, StringComparison.Ordinal) : dump.Length;
            Assert.True(end >= 0, $"no {Keys[i + 1 < Keys.Length ? i + 1 : i]} in: {dump}");
            state[Keys[i]] = dump[start..end];
            at = end;
        }
        return state;
    }

    /// Some of the state's values, in the order asked: "zone gi" gives "Grid 3".
    static string At(string script, string keys)
    {
        var state = State(script);
        return string.Join(' ', keys.Split(' ').Select(k => state[k]));
    }

    // ---- the games tab: the grid ----

    [Fact]
    public void ItOpensOnTheFirstCover_WithContinueAbove()
    {
        var s = State(Base);
        Assert.Equal(("Games", "Grid", "0", "all", "None"), (s["screen"], s["zone"], s["gi"], s["filter"], s["note"]));
        Assert.Equal(("1", "steam:1", ""), (s["hero"], s["continue"], s["running"]));
        Assert.Equal(("70", "0", "1", "0", "1", "2"), (s["volume"], s["muted"], s["gamemode"], s["profile"], s["out"], s["battery"]));
        Assert.Equal(16, s["list"].Split(',').Length);
        Assert.StartsWith("steam:1,epic:2,ea:3,gog:4,", s["list"]);
        Assert.Equal("A:Open,B:Back,X:Filters,Y:Favorite,|:,Tabs:Tabs,Logo:Close couch mode", s["hints"]);
    }

    [Fact]
    public void TheGrid_MovesByColumnAndRow_AndStopsAtItsEdges()
    {
        Assert.Equal("Grid 1", At(Base + Press("Right"), "zone gi"));
        Assert.Equal("Grid 9", At(Base + Press("Right", "Down"), "zone gi"));
        Assert.Equal("Grid 9", At(Base + Press("Right", "Down", "Down"), "zone gi"));          // the last row
        Assert.Equal("Grid 8", At(Base + Press("Right", "Down", "Left"), "zone gi"));
        Assert.Equal("Grid 8", At(Base + Press("Right", "Down", "Left", "Left"), "zone gi"));  // the first column: never to the row above's end
        Assert.Equal("Grid 0", At(Base + Press("Right", "Down", "Left", "Up"), "zone gi"));
        Assert.Equal("Grid 7", At(Base + Times("Right", 7), "zone gi"));
        Assert.Equal("Grid 7", At(Base + Times("Right", 8), "zone gi"));                       // the last column: never to the next row's start
        Assert.Equal("Grid 15", At(Base + Press("Down") + Times("Right", 9), "zone gi"));      // the last game
    }

    [Fact]
    public void AboveTheGridAreTheFilters_AndAboveThemTheBigBlock()
    {
        Assert.Equal("Filters 0", At(Base + Press("Up"), "zone gi"));
        Assert.Equal("Hero 0", At(Base + Press("Up", "Up"), "zone hi"));
        Assert.Equal("Hero", At(Base + Press("Up", "Up", "Up"), "zone"));
        Assert.Equal("Filters", At(Base + Press("Up", "Up", "Down"), "zone"));
        Assert.Equal("Grid 2", At(Base + Press("Right", "Right", "Up", "Down"), "zone gi")); // back on the cover it left
    }

    [Fact]
    public void AShortLastRow_IsReachedFromAnyColumn()
    {
        var five = Library + Facts + "\ncols 5" + Open; // rows of 5: the sixteenth game is alone on the fourth
        Assert.Equal("8", At(five + Times("Right", 3) + Press("Down"), "gi"));
        Assert.Equal("13", At(five + Times("Right", 3) + Press("Down", "Down"), "gi"));
        Assert.Equal("15", At(five + Times("Right", 3) + Press("Down", "Down", "Down"), "gi"));
        Assert.Equal("15", At(five + Times("Right", 3) + Times("Down", 4), "gi"));
        Assert.Equal("10", At(five + Times("Right", 3) + Times("Down", 3) + Press("Up"), "gi"));
        Assert.Equal("4", At(five + Times("Right", 9), "gi"));
    }

    [Fact]
    public void BOnTheGrid_GoesBackToTheFirstCover()
    {
        Assert.Equal("Grid 0 Games", At(Base + Press("Right", "Down", "B"), "zone gi screen"));
        Assert.Equal("Filters 2", At(Base + Press("Up", "Right", "Right", "B"), "zone fi")); // only on the grid
    }

    [Fact]
    public void FromTheSecondRowOn_ThePageIsPushedUpSoTheRowInFocusSitsAtTheSamePlace()
    {
        Assert.Equal("0", At(Base, "scroll"));
        Assert.Equal("0", At(Base + Times("Right", 7), "scroll"));
        Assert.Equal("420", At(Base + Press("Down"), "scroll"));    // 132 + 380 + 30 + 50 + 30 + 371 - 573
        Assert.Equal("0", At(Base + Press("Down", "Up"), "scroll"));
        Assert.Equal("0", At(Base + Press("Down", "X"), "scroll")); // only while the focus is on the grid
        var five = Library + Facts + "\ncols 5" + Open;
        Assert.Equal("791", At(five + Press("Down", "Down"), "scroll"));
        var neverPlayed = "feed games-begin\n" + string.Join('\n', Enumerable.Range(1, 12).Select(i => G("steam:" + i, "Game " + i, "Steam", 0))) + "\nfeed games-end" + Open;
        Assert.Equal("0 10", At(neverPlayed + Press("Down"), "hero scroll")); // no block above: the grid starts higher
    }

    // ---- the games tab: Continue ----

    [Fact]
    public void Continue_IsTheGamePlayedLast_AndAPlaysIt()
    {
        Assert.Equal("play\tsteam:1", Verb(Last(Base + Press("Up", "Up", "A"))));
        Assert.Equal("Play steam:1", Did(Last(Base + Press("Up", "Up", "A"))));
        Assert.StartsWith("A:Play,", At(Base + Press("Up", "Up"), "hints"));
        Assert.Equal("0", At(Base + Press("Up", "Up", "Right"), "hi")); // one button only: "Close the game" is for a game that runs
        // By the time played, whatever the order the list came in.
        var shuffled = "feed games-begin\n" + G("steam:1", "Old", "Steam", 1000) + "\n" + G("gog:4", "Newest", "GOG", 3000) + "\n" + G("epic:2", "Middle", "Epic", 2000) + "\nfeed games-end" + Open;
        Assert.Equal("gog:4", At(shuffled, "continue"));
        Assert.Equal("play\tgog:4", Verb(Last(shuffled + Press("Up", "Up", "A"))));
    }

    [Fact]
    public void WithNothingEverPlayed_ThereIsNoContinue()
    {
        var neverPlayed = "feed games-begin\n" + G("steam:1", "One", "Steam", 0) + "\n" + G("epic:2", "Two", "Epic", 0) + "\nfeed games-end" + Open;
        Assert.Equal("0  Grid", At(neverPlayed, "hero continue zone"));
        Assert.Equal("Filters", At(neverPlayed + Press("Up", "Up"), "zone")); // nothing above the filters
        Assert.Equal("None", Did(Last(neverPlayed + Press("Up", "Up", "A"))));
    }

    // ---- the games tab: filters ----

    [Fact]
    public void TheFilters_AreAllGames_TheStoresThatHaveGames_AndTheFavorites()
    {
        Assert.Equal("all,Steam,Epic,GOG,EA,Ubisoft,Riot,*,?", At(Base, "filters")); // the last is the search
        var two = "feed games-begin\n" + G("steam:1", "One", "Steam", 5) + "\n" + G(@"added:C:\a.exe", "Mine", "Added", 4) + "\nfeed games-end" + Open;
        Assert.Equal("all,Steam,*,?", At(two, "filters")); // no button for a store without a game, none for the user's own programs
        var riot = "feed games-begin\n" + G("riot:9", "Only", "Riot", 5) + "\nfeed games-end" + Open;
        Assert.Equal("all,Riot,*,?", At(riot, "filters"));
        var newer = "feed games-begin\n" + G("minecraft:java", "J", "Minecraft", 5) + "\n" + G("rockstar:gta5", "V", "Rockstar", 4) + "\n" + G("battlenet:wow", "W", "Battle.net", 3) + "\n" + G("xbox:A.B_8wekyb3d8bbwe!Game", "X", "Xbox", 2) + "\nfeed games-end" + Open;
        Assert.Equal("all,Xbox,Battle.net,Rockstar,Minecraft,*,?", At(newer, "filters"));
        Assert.Equal("all,*,?", At("feed games-begin\nfeed games-end" + Open, "filters"));
    }

    [Fact]
    public void AFilter_ShowsOnlyThatStoresGames_FromTheFirstCover()
    {
        Assert.Equal("Filters 1 all", At(Base + Press("Right", "X", "Right"), "zone fi filter")); // moving over a filter doesn't apply it
        var steam = Base + Press("Right", "Right", "X", "Right", "A");
        Assert.Equal("Steam steam:1,steam:5,steam:7,steam:12,steam:15 0", At(steam, "filter list gi"));
        Assert.Equal("Grid 0", At(steam + Press("Down"), "zone gi"));
        Assert.Equal("gog:4,gog:13", At(Base + Press("X", "Right", "Right", "Right", "A"), "list"));
        Assert.Equal(16, At(steam + Press("Left", "A"), "list").Split(',').Length); // back to every game
        Assert.StartsWith("A:Filter,", At(Base + Press("X"), "hints"));
        Assert.Equal("8", At(Base + Press("X") + Times("Right", 12), "fi")); // the row ends at the search
    }

    [Fact]
    public void TheFavoritesFilter_ShowsTheFavorites()
    {
        var favorites = Base + Press("X") + Times("Right", 7) + Press("A");
        Assert.Equal("* ea:3,ubisoft:6,ea:10", At(favorites, "filter list"));
        Assert.Equal("Favorite ubisoft:6", Did(Last(favorites + Press("Down", "Right", "Y"))));
        // None marked yet: an empty grid can't take the focus.
        var none = Library + "\nfavorites" + Open + Press("X") + Times("Right", 7) + Press("A");
        Assert.Equal("*  Filters", At(none, "filter list zone"));
        Assert.Equal("Filters", At(none + Press("Down"), "zone"));
        Assert.Equal("None", Did(Last(none + Press("Down", "Y"))));
    }

    [Fact]
    public void AFilterWhoseStoreLostItsGames_GoesBackToEveryGame()
    {
        var riot = Base + Press("X") + Times("Right", 6) + Press("A", "Down");
        Assert.Equal("Riot riot:9,riot:16 Grid", At(riot, "filter list zone"));
        var gone = riot + "\nfeed games-begin\n" + G("steam:1", "Final Route", "Steam", 1797473400) + "\n" + G("epic:2", "Echoes of Mars", "Epic", 1797300000) + "\nfeed games-end";
        Assert.Equal("all steam:1,epic:2 all,Steam,Epic,*,? 4", At(gone, "filter list filters fi"));
    }

    // ---- a game's page ----

    [Fact]
    public void AOnACover_OpensItsPage_AndBGoesBackToThatCover()
    {
        var page = Base + Press("Right", "A");
        Assert.Equal("Detail epic:2 0", At(page, "screen detail di"));
        Assert.Equal("A:Play,B:Back,Y:Favorite,|:,Logo:Close couch mode", At(page, "hints"));
        Assert.Equal("Games Grid 1", At(page + Press("B"), "screen zone gi"));
        Assert.Equal("Detail", At(page + Press("LB", "RB", "X", "Up", "Down"), "screen")); // the tabs don't change under a page
    }

    [Fact]
    public void OnThePage_PlayOpensThatGame_AndTheOtherButtonAndYMarkItFavorite()
    {
        var page = Base + Press("Right", "A");
        Assert.Equal(("Play epic:2", "play\tepic:2"), (Did(Last(page + Press("A"))), Verb(Last(page + Press("A")))));
        Assert.Equal(("Favorite epic:2", ""), (Did(Last(page + Press("Right", "A"))), Verb(Last(page + Press("Right", "A"))))); // the app's own: no line to the engine
        Assert.Equal("Favorite epic:2", Did(Last(page + Press("Y"))));
        Assert.Equal("Favorite epic:2", Did(Last(page + Press("Right", "Y"))));
        Assert.StartsWith("A:Favorite,", At(page + Press("Right"), "hints"));
        Assert.Equal("Play epic:2", Did(Last(page + Press("Right", "Left", "A"))));
        Assert.Equal("play\t" + @"added:C:\Games\Pixel Kart\kart.exe", Verb(Last(Base + Times("Right", 7) + Press("A", "A")))); // an id with a space and a path, whole
    }

    [Fact]
    public void YOnACover_MarksThatGame()
    {
        Assert.Equal(("Favorite ea:3", ""), (Did(Last(Base + Press("Right", "Right", "Y"))), Verb(Last(Base + Press("Right", "Right", "Y")))));
        Assert.Equal("Favorite steam:5", Did(Last(Base + Press("X", "Right", "A", "Down", "Right", "Y")))); // the game under the focus in a filtered grid
        Assert.Equal("None", Did(Last(Base + Press("Up", "Y"))));       // not from the filters
        Assert.Equal("None", Did(Last(Base + Press("Up", "Up", "Y")))); // nor from Continue
    }

    [Fact]
    public void APageWhoseGameLeftTheLibrary_Closes()
    {
        var gone = Base + Press("Right", "A") + "\nfeed games-begin\n" + G("steam:1", "Final Route", "Steam", 1797473400) + "\nfeed games-end";
        Assert.Equal("Games", At(gone, "screen"));
    }

    // ---- the logo button's tap, and a game open behind ----

    [Fact]
    public void WithNoGameOpen_TheTapClosesCouchMode_FromAnyScreen()
    {
        Assert.Equal(("Exit", ""), (Did(Last(Base + Press("Logo"))), Verb(Last(Base + Press("Logo")))));
        Assert.Equal("Exit", Did(Last(Base + Press("A", "Logo"))));
        Assert.Equal("Exit", Did(Last(Base + Press("RB", "Down", "Logo"))));
        Assert.Equal("Exit", Did(Last(Base + Press("X", "Logo"))));
    }

    [Fact]
    public void WithAGameOpenBehind_TheTapGoesBackToIt_FromAnyScreen()
    {
        Assert.Equal(("Back", "back"), (Did(Last(Playing + Press("Logo"))), Verb(Last(Playing + Press("Logo")))));
        Assert.Equal("Back", Did(Last(Playing + Press("Down", "Down", "A", "Logo"))));
        Assert.Equal("Back", Did(Last(Playing + Press("RB", "Logo"))));
        Assert.EndsWith("Logo:Tap: back to the game", At(Playing, "hints"));
        Assert.EndsWith("Logo:Tap: back to the game", At(Playing + Press("RB"), "hints"));
    }

    [Fact]
    public void PlayingNow_OpensOnBackToTheGame_WithCloseTheGameBeside()
    {
        Assert.Equal("Games Hero 0 steam:5@1797552540 1", At(Playing, "screen zone hi running hero"));
        Assert.StartsWith("A:Back to the game,", At(Playing, "hints"));
        Assert.Equal(("Back", "back"), (Did(Last(Playing + Press("A"))), Verb(Last(Playing + Press("A")))));
        Assert.StartsWith("A:Close the game,", At(Playing + Press("Right"), "hints"));
        Assert.Equal(("CloseGame", "close-game"), (Did(Last(Playing + Press("Right", "A"))), Verb(Last(Playing + Press("Right", "A"))))); // a polite close: never the kill
        Assert.Equal("1", At(Playing + Press("Right", "Right"), "hi"));
        Assert.Equal("Back", Did(Last(Playing + Press("Right", "Left", "A"))));
    }

    [Fact]
    public void TheRunningGamesPage_OffersBackToTheGame_InsteadOfPlay()
    {
        var its = Playing + Press("Down", "Down") + Times("Right", 4) + Press("A"); // Neon Drift is the fifth cover
        Assert.Equal("Detail steam:5", At(its, "screen detail"));
        Assert.StartsWith("A:Back to the game,", At(its, "hints"));
        Assert.Equal(("Back", "back"), (Did(Last(its + Press("A"))), Verb(Last(its + Press("A")))));
        Assert.Equal("Favorite steam:5", Did(Last(its + Press("Right", "A"))));
        Assert.Equal("Games Hero 0", At(its + Press("Right", "B"), "screen zone hi")); // back from a page: on "Back to the game" again
        // Another game's page still plays that other game.
        Assert.Equal("play\tsteam:1", Verb(Last(Playing + Press("Down", "Down", "A", "A"))));
    }

    [Fact]
    public void WhenTheGameCloses_TheFocusLeavesItsButtons_AndTheTapClosesCouchModeAgain()
    {
        var closed = Playing + Press("Right") + "\nfeed running";
        Assert.Equal("Grid  0 1", At(closed, "zone running hi hero")); // Continue is still there; the focus didn't land on its "Play"
        Assert.Equal("Exit", Did(Last(closed + Press("Logo"))));
        Assert.Equal("Controls", At(Playing + Press("RB") + "\nfeed running", "screen")); // whatever is open stays open
    }

    [Fact]
    public void BackAfterAGameClosed_TheFocusIsWhereItWas_ANewOpeningStartsOver()
    {
        var left = Base + Press("Right", "Right", "Down"); // on the eleventh cover when Play hid the app
        Assert.Equal("Grid 10", At(left + "\nfeed hide\nfeed show\tclosed", "zone gi"));
        Assert.Equal("Grid 0", At(left + "\nfeed hide\nfeed show\ttap", "zone gi"));
        Assert.Equal("Grid 0", At(left + "\nfeed hide\nfeed show\topen", "zone gi"));
        Assert.Equal("Games Grid 0", At(Base + Press("RB", "Down") + Open, "screen zone gi")); // and on the games tab
        Assert.Equal("Games Hero 0", At(Playing + Press("RB", "Down", "Down") + Open, "screen zone hi"));
    }

    [Fact]
    public void ShowHideAndQuit_AreForTheWindow()
    {
        Assert.Equal("feed changed=1 show=1 hide=0 quit=0 do=None verb= toast=", Last(Library + Open));
        Assert.Equal("feed changed=1 show=0 hide=1 quit=0 do=None verb= toast=", Last(Base + "\nfeed hide"));
        Assert.Equal("feed changed=1 show=0 hide=0 quit=1 do=None verb= toast=", Last(Base + "\nfeed quit"));
    }

    // ---- the notices ----

    [Fact]
    public void TheGameBarNotice_StartsOnUninstall_AndEachButtonDoesItsOwn()
    {
        var notice = Base + Press("Right") + "\nfeed note\tgamebar";
        Assert.Equal("GameBar 1", At(notice, "note ni"));
        Assert.Equal(("GameBarRemove", ""), (Did(Last(notice + Press("A"))), Verb(Last(notice + Press("A"))))); // the app's own: as the Toolbox removes a Store app
        Assert.Equal(("GameBarClose", "gamebar-close"), (Did(Last(notice + Press("Left", "A"))), Verb(Last(notice + Press("Left", "A")))));
        Assert.Equal("GameBarRemove", Did(Last(notice + Press("Left", "Right", "A"))));
        Assert.Equal("None", At(notice + Press("A"), "note"));
        Assert.Equal("None", At(notice + Press("Left", "A"), "note"));
    }

    [Fact]
    public void ANotice_TakesEveryButton_UntilItIsAnsweredOrDismissed()
    {
        var notice = Base + Press("Right") + "\nfeed note\tgamebar";
        Assert.Equal("Games Grid 1 GameBar", At(notice + Press("Down", "Up", "X", "Y", "LB", "RB"), "screen zone gi note")); // nothing behind it moves
        Assert.Equal("None", Did(Last(notice + Press("Y"))));
        Assert.Equal(("None", "None"), (Did(Last(notice + Press("B"))), At(notice + Press("B"), "note")));
        Assert.Equal(("None", "None"), (Did(Last(notice + Press("Logo"))), At(notice + Press("Logo"), "note"))); // the tap closes the notice, not couch mode
        Assert.Equal("Grid 2", At(notice + Press("B", "Right"), "zone gi"));
        Assert.Equal("None", At(notice + "\nfeed hide", "note")); // gone with the window
        Assert.Equal("None", At(notice + Open, "note"));
    }

    [Fact]
    public void AGameThatDidntClose_IsOnlyKilledByForce_AndTheFocusStartsOnWaiting()
    {
        var stuck = Playing + Press("Right", "A") + "\nfeed note\tstuck";
        Assert.Equal("Stuck 0", At(stuck, "note ni"));
        Assert.Equal(("None", ""), (Did(Last(stuck + Press("A"))), Verb(Last(stuck + Press("A"))))); // keep waiting: nothing is sent
        Assert.Equal("None", At(stuck + Press("A"), "note"));
        Assert.Equal(("ForceClose", "force-close"), (Did(Last(stuck + Press("Right", "A"))), Verb(Last(stuck + Press("Right", "A")))));
        Assert.Equal("None", Did(Last(stuck + Press("Right", "Left", "A"))));
        Assert.Equal("None", Did(Last(stuck + Press("B"))));
        Assert.Equal("None", Did(Last(stuck + Press("Right", "Logo"))));
        Assert.Equal("None", At(stuck + "\nfeed running", "note")); // it closed by itself meanwhile: nothing left to force
        Assert.Equal("GameBar", At(Base + "\nfeed note\tgamebar\nfeed running", "note")); // the other notice isn't about the game
    }

    [Fact]
    public void AResultFromTheEngine_IsAToast()
    {
        static string Toast(string line) => line[(line.IndexOf(" toast=", StringComparison.Ordinal) + 7)..];
        Assert.Equal("The game was closed.", Toast(Last(Base + "\nfeed done\tclosed")));
        Assert.StartsWith("Not forced: the game is in exclusive full screen", Toast(Last(Base + "\nfeed done\tforce-refused"))); // says why
        Assert.Equal("The Game Bar was closed.", Toast(Last(Base + "\nfeed done\tgamebar-closed")));
        Assert.Equal("The game couldn't be started.", Toast(Last(Base + "\nfeed done\tplay-failed")));
        Assert.Equal("That didn't work.", Toast(Last(Base + "\nfeed done\tfailed")));
        // the logo button held in couch mode itself (the engine opens the overlay only over a game)
        Assert.Equal("Holding the logo button opens the overlay only with a game in front.", Toast(Last(Base + "\nfeed done\thold-needs-game")));
        Assert.Equal("Segurar o botão do logo só abre o overlay com um jogo na frente.", Toast(Last(Base + "\npt\nfeed done\thold-needs-game")));
        Assert.Equal("O jogo foi fechado.", Toast(Last(Base + "\npt\nfeed done\tclosed")));
        Assert.Equal("feed changed=0 show=0 hide=0 quit=0 do=None verb= toast=", Last(Base + "\nfeed done\tformatted"));
    }

    // ---- the controls tab ----

    /// <summary>The controls, in CouchCore.h's order: a control's number is its place here.</summary>
    static readonly string[] Controls = ["Volume", "Mute", "Output", "Gamemode", "Profile", "Where", "Hdr", "Sleep", "Restart", "Shutdown", "Lock", "Desktop", "Sounds", "OpenSound",
        "Tv", "TvSetup", "Alerts", "Pads"];

    /// <summary>The presses that take the focus from the tab's first control (the volume) to another, as the tab is drawn (phase
    /// 26d: each direction goes to the control drawn at that side): the Sound block's rows and the Display block's under them, the
    /// Game block at their right, and the Power block's tiles under that one.
    /// EveryControlIsReachedByTheDirections_AsTheTabIsDrawn holds that each lands where it says.</summary>
    static string To(string control) => control switch
    {
        "Volume" => "", "Mute" => Press("Down"), "Output" => Press("Down", "Down"), "Sounds" => Times("Down", 3), "OpenSound" => Times("Down", 4),
        "Where" => Times("Down", 5), "Hdr" => Times("Down", 6),
        "Gamemode" => Press("Right"), "Profile" => Press("Right", "Down"), "Alerts" => Press("Right", "Down", "Down"), "Pads" => Press("Right") + Times("Down", 3), "Sleep" => To("Pads") + Press("Down"),
        "Restart" => To("Sleep") + Press("Right"), "Shutdown" => To("Sleep") + Times("Right", 2), "Lock" => To("Sleep") + Times("Right", 3),
        "Desktop" => To("Sleep") + Press("Down"), "Tv" => Times("Down", 7), "TvSetup" => Times("Down", 8),
        _ => throw new ArgumentException(control),
    };

    /// <summary>The controls tab open, with the focus on that control.</summary>
    static string OnControl(string control) => Base + Press("RB") + To(control);

    [Fact]
    public void EveryControlIsReachedByTheDirections_AsTheTabIsDrawn()
    {
        foreach (var (control, index) in Controls.Select((c, i) => (c, i)))
            Assert.Equal($"Controls {index} {control} 0", At(OnControl(control), "screen ci control held"));
        // each direction from each control, written out (CouchCore.cpp's Beside): Up, Down, Left, Right
        var beside = new Dictionary<string, string[]>
        {
            ["Volume"] = ["Volume", "Mute", "Volume", "Gamemode"], ["Mute"] = ["Volume", "Output", "Mute", "Profile"], ["Output"] = ["Mute", "Sounds", "Output", "Alerts"],
            ["Gamemode"] = ["Gamemode", "Profile", "Volume", "Gamemode"], ["Profile"] = ["Gamemode", "Alerts", "Mute", "Profile"],
            ["Where"] = ["OpenSound", "Hdr", "Where", "Sleep"], ["Hdr"] = ["Where", "Tv", "Hdr", "Sleep"],
            ["Sleep"] = ["Pads", "Desktop", "Where", "Restart"], ["Restart"] = ["Pads", "Desktop", "Sleep", "Shutdown"],
            ["Shutdown"] = ["Pads", "Desktop", "Restart", "Lock"], ["Lock"] = ["Pads", "Desktop", "Shutdown", "Lock"],
            ["Desktop"] = ["Sleep", "TvSetup", "Tv", "Desktop"],
            // the Sound block's fourth and fifth rows; beside them is the controllers' row, the Game block's last
            ["Sounds"] = ["Output", "OpenSound", "Sounds", "Pads"], ["OpenSound"] = ["Sounds", "Where", "OpenSound", "Pads"],
            // phase 26d: TV mode's two rows under the Display block's, the notices' row under the Game block's
            ["Tv"] = ["Hdr", "TvSetup", "Tv", "Desktop"], ["TvSetup"] = ["Tv", "TvSetup", "TvSetup", "Desktop"],
            ["Alerts"] = ["Profile", "Pads", "Output", "Alerts"],
            // the controllers' row (the light bar, the test), the Game block's fourth
            ["Pads"] = ["Alerts", "Sleep", "Sounds", "Pads"],
        };
        Assert.Equal(Controls, beside.Keys);
        foreach (var (control, to) in beside)
            foreach (var (direction, i) in new[] { "Up", "Down", "Left", "Right" }.Select((d, i) => (d, i)))
            {
                var after = OnControl(control) + Press(direction);
                Assert.True(to[i] == At(after, "control"), $"{direction} from {control} goes to {At(after, "control")}, not to {to[i]}");
                Assert.Equal("None", Did(Last(after))); // a direction only moves: nothing is asked of the engine, whatever the control
            }
        // so no control is more than eight presses from the tab's first (TV's setup, the left column's ninth row), where a list of eighteen would take seventeen
        Assert.Equal(8, Controls.Max(c => To(c).Split("press").Length - 1));
    }

    /// <summary>The table of EveryControlIsReachedByTheDirections_AsTheTabIsDrawn, held against the picture: a direction goes to a
    /// control drawn at that side. Of the ones in line with the control it leaves (sharing some of its height, for Left and Right,
    /// or of its width, for Up and Down), the nearest; with none in line, the nearest in height of the ones nearest at that side.
    /// With nothing drawn at that side, the focus stays.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void EachDirection_GoesToTheControlDrawnAtThatSide(int width, int height)
    {
        var boxes = Draw(Base + Press("RB"), width, height).Where(b => b.Part == Control).ToDictionary(b => b.Index);
        Assert.Equal(Controls.Length, boxes.Count);
        foreach (var (control, from) in Controls.Select((c, i) => (c, boxes[i])))
            foreach (var direction in new[] { "Up", "Down", "Left", "Right" })
            {
                bool across = direction is "Left" or "Right";
                // how far a box lies at that side of the one left (negative: it doesn't lie wholly there)
                float Gap(Box b) => direction switch { "Up" => from.Top - b.Bottom, "Down" => b.Top - from.Bottom, "Left" => from.Left - b.Right, _ => b.Left - from.Right };
                bool InLine(Box b) => across ? b.Top < from.Bottom && from.Top < b.Bottom : b.Left < from.Right && from.Left < b.Right;
                float Height(Box b) => Math.Abs(b.Top + b.Bottom - from.Top - from.Bottom);
                var there = boxes.Values.Where(b => b.Index != from.Index && Gap(b) >= 0).ToList();
                var to = boxes[int.Parse(At(OnControl(control) + Press(direction), "ci"), CultureInfo.InvariantCulture)];
                var what = $"{direction} from {control} at {width}x{height}: to {Controls[to.Index]}";
                if (there.Count == 0) { Assert.True(to.Index == from.Index, what + ", with nothing drawn at that side"); continue; }
                Assert.True(there.Contains(to), what + ", which isn't drawn at that side");
                var inLine = there.Where(InLine).ToList();
                var pool = inLine.Count > 0 ? inLine : there;
                Assert.True(pool.Contains(to), what + ", with another control in line");
                Assert.True(Gap(to) == pool.Min(Gap), what + ", past a nearer one");
                if (inLine.Count == 0 && across) Assert.True(Height(to) == pool.Where(b => Gap(b) == Gap(to)).Min(Height), what + ", not the nearest in height");
            }
    }

    [Fact]
    public void LbAndRb_SwitchBetweenTheTabs()
    {
        // Games, Controls, Captures: RB goes on to the next and LB back, round and round (TheShoulderButtons_GoRoundTheThreeTabs).
        Assert.Equal("Controls 0", At(Base + Press("Right", "RB"), "screen ci"));
        Assert.Equal("Controls 0", At(Base + Press("LB", "LB"), "screen ci"));
        Assert.Equal("Games Grid 1", At(Base + Press("Right", "RB", "Down", "LB"), "screen zone gi"));
        Assert.Equal("Games", At(Base + Press("RB", "LB"), "screen"));
        Assert.Equal("Games", At(Base + Press("RB", "B"), "screen"));
        Assert.Equal("Controls 0", At(Base + Press("RB", "Down", "Down", "RB", "RB", "RB"), "screen ci")); // it opens on its first control
        Assert.Equal("Games Hero 0", At(Playing + Press("Down", "RB", "B"), "screen zone hi"));      // with a game behind: on "Back to the game"
    }

    [Fact]
    public void TheVolume_ChangesByFive_BetweenZeroAndAHundred()
    {
        var controls = Base + Press("RB");
        var taken = controls + Press("A"); // phase 26d: A takes a value, and left and right change it from then on
        Assert.Equal(("None", "Volume 1"), (Did(Last(taken)), At(taken, "control held"))); // taking it asks nothing of the engine
        Assert.Equal(("Volume 75", "volume\t75"), (Did(Last(taken + Press("Right"))), Verb(Last(taken + Press("Right")))));
        Assert.Equal("volume\t65", Verb(Last(taken + Press("Left"))));
        Assert.Equal("volume\t100", Verb(Last(taken + Times("Right", 6))));
        Assert.Equal(("volume\t100", "100"), (Verb(Last(taken + Times("Right", 9))), At(taken + Times("Right", 9), "volume")));
        Assert.Equal(("volume\t0", "0"), (Verb(Last(taken + Times("Left", 20))), At(taken + Times("Left", 20), "volume")));
        Assert.Equal("Volume 1", At(taken + Times("Right", 9), "control held")); // it stays taken, and in focus, while it changes
        Assert.StartsWith("A:Adjust,B:Back,", At(controls, "hints"));
        Assert.StartsWith("A:Done,B:Back,", At(taken, "hints"));
        Assert.StartsWith("A:Ajustar,B:Voltar,", At(controls + "\npt", "hints"));
        Assert.StartsWith("A:Pronto,B:Voltar,", At(taken + "\npt", "hints"));
        // not taken, left and right only move: nothing is asked and the volume stays
        Assert.Equal(("None", "70 Gamemode"), (Did(Last(controls + Press("Right"))), At(controls + Press("Right"), "volume control")));
        Assert.Equal(("None", "70 Volume"), (Did(Last(controls + Press("Left"))), At(controls + Press("Left"), "volume control")));
    }

    /// <summary>Phase 26d: a value stays taken until A or B lets it go, or the focus goes elsewhere. B then lets go only: the tab stays.</summary>
    [Fact]
    public void ATakenValue_IsLetGoByAOrB_AMove_AnotherTab_ANotice_AndHiding()
    {
        var taken = OnControl("Output") + Press("A");
        Assert.Equal("Controls Output 1", At(taken, "screen control held"));
        // A again, or B: let go where it is, and nothing asked; B a second time is "back", as it always was
        foreach (var button in new[] { "A", "B" })
            Assert.Equal(("None", "Controls Output 0"), (Did(Last(taken + Press(button))), At(taken + Press(button), "screen control held")));
        Assert.Equal("Games", At(taken + Press("B", "B"), "screen"));
        Assert.Equal("Controls Output 1", At(taken + Press("A", "A"), "screen control held")); // and taken again
        // let go, left and right move again and ask nothing
        Assert.Equal(("None", "Alerts 1"), (Did(Last(taken + Press("B", "Right"))), At(taken + Press("B", "Right"), "control out")));
        // up and down let go and move; the value isn't changed by them
        Assert.Equal(("None", "Mute 0 1"), (Did(Last(taken + Press("Up"))), At(taken + Press("Up"), "control held out")));
        Assert.Equal(("None", "Sounds 0 1"), (Did(Last(taken + Press("Down"))), At(taken + Press("Down"), "control held out")));
        // and it isn't taken when the focus comes back to it
        Assert.Equal(("None", "Output 0"), (Did(Last(taken + Press("Up", "Down", "Right"))), At(taken + Press("Up", "Down"), "control held")));
        // from another value too (two screens: "Show on" is one, with the opening sound's row above it)
        Assert.Equal("OpenSound 0", At(OnWhere + Press("A", "Up"), "control held"));
        // and a direction with nothing drawn at that side lets go as well, though the focus stays
        Assert.Equal("Volume 0", At(OnControl("Volume") + Press("A", "Up"), "control held"));
        // another tab and back: nothing is taken out of sight, and the tab opens on its first control
        Assert.Equal("Captures 0", At(taken + Press("RB"), "screen held"));
        Assert.Equal("Controls Volume 0", At(taken + Press("RB", "LB"), "screen control held"));
        Assert.Equal("Controls Volume 0", At(OnControl("Volume") + Press("A", "LB", "RB"), "screen control held"));
        // X and Y have no use here: it stays taken
        Assert.Equal("Output 1", At(taken + Press("X", "Y"), "control held"));
        // a notice over it takes every press, and when it closes nothing is taken
        Assert.Equal("0", At(taken + "\nfeed note\tgamebar", "held"));
        Assert.Equal(("None", "Alerts 0 1"), (Did(Last(taken + "\nfeed note\tgamebar" + Press("B", "Right"))), At(taken + "\nfeed note\tgamebar" + Press("B", "Right"), "control held out")));
        // hidden, and shown again: nothing is taken
        Assert.Equal("0", At(taken + "\nfeed hide", "held"));
        Assert.Equal("0", At(taken + "\nfeed hide" + Open + Press("RB", "Down", "Down"), "held"));
        // a choice that lost its others while taken (an output unplugged) is let go
        Assert.Equal("Output 0", At(taken + "\nfeed outputs\t0\ta\tSpeakers", "control held"));
        Assert.Equal("None", Did(Last(taken + "\nfeed outputs\t0\ta\tSpeakers" + Press("Left"))));
        // the logo button does what it does anywhere on the tab
        Assert.Equal("Exit", Did(Last(taken + Press("Logo"))));
    }

    /// <summary>The mouse takes nothing: a click on a value changes it at once, down on the left of its row and up on the right, as
    /// it did before phase 26d, and a click on any other control presses it.</summary>
    [Fact]
    public void AClickOnAValueChangesItAtOnce_AndOnAnyOtherControlPressesIt()
    {
        var controls = Base + Press("RB");
        static string Click(string control, string side) => "\nclick " + Array.IndexOf(Controls, control) + " " + side;
        Assert.Equal(("press do=Volume 75 verb=volume\t75", "Volume 0 75"), (Last(controls + Click("Volume", "right")), At(controls + Click("Volume", "right"), "control held volume")));
        Assert.Equal("press do=Volume 65 verb=volume\t65", Last(controls + Click("Volume", "left")));
        Assert.Equal(("press do=Output c verb=output\tc", "Output 0 2"), (Last(controls + Click("Output", "right")), At(controls + Click("Output", "right"), "control held out")));
        Assert.Equal("press do=Output a verb=output\ta", Last(controls + Click("Output", "left")));
        Assert.Equal("press do=Profile 2 verb=profile\t2", Last(controls + Click("Profile", "left")));
        Assert.Equal("press do=Where 2 verb=display\t2", Last(Base + "\nfeed display\t1\t2\t0" + Press("RB") + Click("Where", "right")));
        // a switch and a tile: pressed, whatever the side
        foreach (var side in new[] { "left", "right" })
        {
            Assert.Equal(("press do=Mute 1 verb=mute\t1", "Mute 1"), (Last(controls + Click("Mute", side)), At(controls + Click("Mute", side), "control muted")));
            Assert.Equal("press do=Power lock verb=power\tlock", Last(controls + Click("Lock", side)));
            Assert.Equal("press do=Exit verb=", Last(controls + Click("Desktop", side)));
        }
        // a value with nothing else to choose (one screen connected): the focus goes there and nothing is asked
        Assert.Equal(("press do=None verb=", "Where"), (Last(controls + Click("Where", "right")), At(controls + Click("Where", "right"), "control")));
        // a click lets go what the controller took, on the row clicked too
        Assert.Equal("Mute 0", At(controls + Press("A") + Click("Mute", "left"), "control held"));
        Assert.Equal("Volume 0 75", At(controls + Press("A") + Click("Volume", "right"), "control held volume"));
        // a notice takes every press, the mouse's too; a control that isn't there is no control; nor is one of a tab that isn't open
        Assert.Equal(("press do=None verb=", "70"), (Last(controls + "\nfeed note\tgamebar" + Click("Volume", "right")), At(controls + "\nfeed note\tgamebar" + Click("Volume", "right"), "volume")));
        foreach (var index in new[] { -1, Controls.Length, 99 }) Assert.Equal(("press do=None verb=", "0"), (Last(controls + "\nclick " + index + " right"), At(controls + "\nclick " + index + " right", "ci")));
        Assert.Equal(("press do=None verb=", "70"), (Last(Base + Click("Volume", "right")), At(Base + Click("Volume", "right"), "volume")));
    }

    /// <summary>Phase 26d: a taken value looks taken, so the person sees that left and right change it now: the volume's knob grows
    /// and gets a ring, a choice's two arrows become light buttons. Nothing else on the tab changes but the hints at the foot.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void ATakenValue_LooksTaken_AndNothingElseChangesButTheHints(int width, int height)
    {
        var k = height / 1080f;
        foreach (var (control, on) in new[] { ("Volume", OnControl("Volume")), ("Output", OnControl("Output")), ("Profile", OnControl("Profile")), ("Where", OnWhere) })
        {
            var (boxes, free) = Shot(on, width, height);
            var (takenBoxes, taken) = Shot(on + Press("A"), width, height);
            Assert.Equal(boxes, takenBoxes); // nothing moves
            var row = boxes.Single(b => b.Part == Control && b.Index == Array.IndexOf(Controls, control));
            Assert.True(row.Focus);
            bool Differs(int x, int y) => Math.Abs(free.Light(x, y) - taken.Light(x, y)) >= 40;
            // What is lit when taken, in the app's units from the row's right end (20 of padding). The volume: its knob, at 70 of a
            // track 300 long, goes from 10 to 12 of radius (138 more) and gets a ring of 17, 2 thick (214). A choice: each of its two
            // arrows, right of its name (270 wide at most), gets a light card of 26 by 30 (780 each, less the arrow).
            float mid = (row.Top + row.Bottom) / 2, knob = row.Right - (20 + 300 - 3 * 70) * k;
            var (left, right, high, more) = control == "Volume" ? (knob - 22 * k, knob + 22 * k, 22 * k, 250) : (row.Left + 300 * k, row.Right - 14 * k, 16 * k, 1200);
            int Lit(Picture p) => p.Count(left, mid - high, right, mid + high, (x, y) => p.Light(x, y) >= 0x80);
            Assert.True(Lit(taken) >= Lit(free) + more * k * k, $"{control} taken looks as it did at {width}x{height}: {Lit(free)} lit pixels, {Lit(taken)} taken");
            // and each arrow is dark on its card: the right one's place is 16 wide, ending 20 from the row's end; the left one is the
            // only other thing that got darker
            int DarkInk(float from, float to) => taken.Count(from, mid - 10 * k, to, mid + 10 * k, (x, y) => taken.Light(x, y) < 0x80 && Differs(x, y));
            var (leftArrow, rightArrow) = (DarkInk(row.Left + 300 * k, row.Right - 42 * k), DarkInk(row.Right - 37 * k, row.Right - 19 * k));
            if (control != "Volume") Assert.True(leftArrow >= 4 && rightArrow >= 4, $"{control}'s arrows aren't dark on their cards at {width}x{height}: {leftArrow} and {rightArrow} dark pixels");
            Assert.Equal(0, free.Count(row.Left + 4 * k, row.Top + 4 * k, row.Left + 280 * k, row.Bottom - 4 * k, Differs)); // its name is as it was
            // outside the row only the foot differs: "Adjust" became "Done"
            var foot = height - 110 * k;
            Assert.Equal(0, free.Count(0, 0, width, row.Top, Differs) + free.Count(0, row.Bottom, width, foot, Differs)
                + free.Count(0, row.Top, row.Left, row.Bottom, Differs) + free.Count(row.Right, row.Top, width, row.Bottom, Differs));
            Assert.True(free.Count(0, foot, width / 2f, height, Differs) >= 20 * k, $"the foot says the same with {control} taken at {width}x{height}");
        }
    }

    [Fact]
    public void MuteAndGamemode_AreSwitches()
    {
        var mute = OnControl("Mute");
        Assert.Equal(("Mute 1", "mute\t1", "1"), (Did(Last(mute + Press("A"))), Verb(Last(mute + Press("A"))), At(mute + Press("A"), "muted")));
        Assert.Equal("mute\t0", Verb(Last(mute + Press("A", "A"))));
        Assert.Equal(("None", "0"), (Did(Last(mute + Press("Right"))), At(mute + Press("Right"), "muted")));
        Assert.Equal("Mute 0", At(mute + Press("A"), "control held")); // a switch changes at once: it is never taken
        Assert.StartsWith("A:Turn on or off,", At(mute, "hints"));
        var gamemode = OnControl("Gamemode");
        Assert.Equal(("Gamemode 0", "gamemode\t0", "0"), (Did(Last(gamemode + Press("A"))), Verb(Last(gamemode + Press("A"))), At(gamemode + Press("A"), "gamemode")));
        Assert.Equal("gamemode\t1", Verb(Last(gamemode + Press("A", "A"))));
    }

    /// <summary>Phase 26d: the menu's sounds have a switch, the Sound block's last row. It is the app's own: nothing is asked of the
    /// engine (the window keeps the choice), and though it comes after the power tiles in the app's list, it is none of them.</summary>
    [Fact]
    public void TheMenuSounds_HaveASwitch_ThatAsksNothingOfTheEngine()
    {
        var sounds = OnControl("Sounds");
        Assert.Equal("Controls 12 1", At(sounds, "screen ci sounds")); // on, until someone turns them off
        Assert.Equal(("Sounds 0", "", "0 None"), (Did(Last(sounds + Press("A"))), Verb(Last(sounds + Press("A"))), At(sounds + Press("A"), "sounds note")));
        Assert.Equal(("Sounds 1", "", "1"), (Did(Last(sounds + Press("A", "A"))), Verb(Last(sounds + Press("A", "A"))), At(sounds + Press("A", "A"), "sounds")));
        Assert.Equal("Sounds 0", At(sounds + Press("A"), "control held")); // a switch is never taken
        Assert.Equal(("None", "Sounds 1"), (Did(Last(sounds + Press("Left"))), At(sounds + Press("Left"), "control sounds")));
        Assert.StartsWith("A:Turn on or off,", At(sounds, "hints"));
        Assert.Equal("press do=Sounds 0 verb=", Last(Base + Press("RB") + "\nclick 12 left")); // the mouse presses it, whatever the side
    }

    /// <summary>The window's two own settings as the registry holds them (KosCouch.cpp's Refresh hands this rule what it read, after
    /// the line that opens couch mode): the menu's sounds are on unless the value is there and 0, and the other opening sound is
    /// chosen only by a value that is there and 1, which is what the row itself and the toolbox's entry write.</summary>
    [Theory]
    [InlineData("0 0 0 0", "1 0", "Open")]              // nothing there
    [InlineData("1 1 1 1", "1 1", "OpenDeep")]
    [InlineData("0 0 1 1", "1 1", "OpenDeep")]          // the sounds never written: on
    [InlineData("1 1 1 0", "1 0", "Open")]
    [InlineData("1 1 1 2", "1 0", "Open")]              // another number is not the other sound
    [InlineData("1 1 1 4294967295", "1 0", "Open")]
    [InlineData("1 1 0 1", "1 0", "Open")]              // a value of another type isn't found, whatever was read into the number
    [InlineData("1 7 0 0", "1 0", "Open")]              // any number but 0 leaves the sounds on
    [InlineData("0 0 0 1", "1 0", "Open")]
    [InlineData("1 0 1 1", "0 1", "None")]              // the sounds off: the choice is kept, in silence
    public void TheWindowsOwnSettings_AreTakenFromTheRegistry_ByThisRule(string kept, string soundsAndOpening, string heardAtOpening)
    {
        var opened = Base + "\nfeed hide" + Open + "\nkept " + kept;
        Assert.Equal((soundsAndOpening, heardAtOpening), (At(opened, "sounds opensound"), At(opened, "cue")));
    }

    /// <summary>Phase 26d: couch mode's opening sound is a choice of two, the Sound block's fifth row: taken with A, and either
    /// side is the other one. It is the app's own: nothing is asked of the engine (the window keeps the choice; a step that
    /// asked for anything else would reach the engine as that). Each change is heard as the sound just chosen, and couch mode
    /// then opens with it.</summary>
    [Fact]
    public void TheOpeningSound_IsAChoiceOfTwo_ThatAsksNothingOfTheEngine()
    {
        static string Cue(string script) => At(script, "cue");
        var row = OnControl("OpenSound");
        Assert.Equal("Controls 13 0", At(row, "screen ci opensound")); // the default one, until someone chooses the other
        Assert.StartsWith("A:Adjust,B:Back,", At(row, "hints"));
        var taken = row + Press("A");
        Assert.Equal(("None", "OpenSound 1"), (Did(Last(taken)), At(taken, "control held")));
        Assert.StartsWith("A:Done,B:Back,", At(taken, "hints"));
        foreach (var side in new[] { "Left", "Right" })
        {
            var (once, twice) = (taken + Press(side), taken + Press(side, side));
            Assert.Equal(("OpenSound 1", "", "1 OpenDeep"), (Did(Last(once)), Verb(Last(once)), At(once, "opensound cue")));
            Assert.Equal(("OpenSound 0", "", "0 Open"), (Did(Last(twice)), Verb(Last(twice)), At(twice, "opensound cue")));
        }
        // not taken, a direction only moves (or, with nothing at that side, does nothing)
        Assert.Equal(("None", "OpenSound 0"), (Did(Last(row + Press("Left"))), At(row + Press("Left"), "control opensound")));
        Assert.Equal(("None", "Pads 0"), (Did(Last(row + Press("Right"))), At(row + Press("Right"), "control opensound"))); // the controllers' row, the Game block's last
        // the mouse changes it at once, whatever the side, and that is heard too
        Assert.Equal("press do=OpenSound 1 verb=", Last(Base + Press("RB") + "\nclick 13 left"));
        Assert.Equal(("1", "OpenDeep"), (At(Base + Press("RB") + "\nclick 13 right", "opensound"), Cue(Base + Press("RB") + "\nclick 13 right")));
        // couch mode opens with the one chosen, and with the default one again once the choice went back
        var other = taken + Press("Right", "A");
        Assert.Equal("OpenDeep", Cue(other + "\nfeed hide" + Open));
        Assert.Equal("Open", Cue(other + Press("A", "Left", "A") + "\nfeed hide" + Open));
        // any other sound is the same whichever was chosen
        Assert.Equal(("Select", "Move", "Close"), (Cue(other), Cue(other + Press("Up")), Cue(other + Press("Logo"))));
        // with the menu's sounds off the choice still changes, in silence
        var off = OnControl("Sounds") + Press("A", "Down", "A", "Right");
        Assert.Equal(("OpenSound 1", "1", "None"), (Did(Last(off)), At(off, "opensound"), Cue(off)));
    }

    /// <summary>The opening sound's row as drawn: named, with the name of the one chosen and the two arrows of a choice; choosing
    /// the other changes that name and nothing else on the screen.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheOpeningSoundsRow_IsDrawn_WithTheOneChosen(int width, int height)
    {
        var k = height / 1080f;
        // the focus on the menu sounds' switch in both, so that only the choice's name differs
        var (boxes, one) = Shot(OnControl("Sounds"), width, height);
        var (otherBoxes, other) = Shot(OnControl("OpenSound") + Press("A", "Right", "Up"), width, height);
        Assert.Equal(boxes, otherBoxes);
        var row = boxes.Single(b => b.Part == Control && b.Index == 13);
        var (name, arrow) = (row.Left + 290 * k, row.Right - 37 * k); // where the row's name ends, and where its right arrow starts (16 wide, ending 20 from the row's end)
        int Ink(Picture p, float left, float right) => p.Count(left, row.Top + 4 * k, right, row.Bottom - 4 * k, (x, y) => p.Light(x, y) >= 0x0A + 50);
        foreach (var p in new[] { one, other })
        {
            Assert.True(Ink(p, row.Left + 4 * k, name) >= 40 * k, $"the opening sound's row has no name at {width}x{height}");
            Assert.True(Ink(p, name, arrow) >= 40 * k, $"the opening sound's row doesn't say which is chosen at {width}x{height}");
            Assert.True(Ink(p, arrow, row.Right - 19 * k) >= 4, $"no arrow beside the opening sound at {width}x{height}");
        }
        bool Differs(int x, int y) => Math.Abs(one.Light(x, y) - other.Light(x, y)) >= 40;
        Assert.True(one.Count(name, row.Top, arrow, row.Bottom, Differs) >= 20 * k, $"the other opening sound has the same name at {width}x{height}");
        Assert.Equal(0, one.Count(0, 0, width, row.Top, Differs) + one.Count(0, row.Bottom, width, height, Differs) + one.Count(0, row.Top, name, row.Bottom, Differs)
            + one.Count(arrow, row.Top, width, row.Bottom, Differs));
    }

    /// <summary>Phase 26d: each press, and each line of the engine's, names the sound the window is to play (CouchCore.h's Cue), by
    /// what it did: a move, something chosen, back, another tab, nothing at all, a notice, couch mode coming and going. With the
    /// menu's sounds off there is none to play.</summary>
    [Fact]
    public void EachPress_NamesItsSound_ByWhatItDid_AndNoneWithTheSoundsOff()
    {
        static string Cue(string script) => At(script, "cue");
        var controls = Base + Press("RB");
        Assert.Equal("Open", Cue(Base));                                   // couch mode came to the front
        Assert.Equal("Tab", Cue(controls));
        Assert.Equal("Move", Cue(controls + Press("Down")));
        Assert.Equal("Deny", Cue(controls + Press("Up")));                 // nothing above the volume: the focus stayed
        Assert.Equal("Deny", Cue(controls + Press("X")));                  // a button with no use here
        Assert.Equal("Select", Cue(controls + Press("A")));                // the volume taken
        Assert.Equal("Move", Cue(controls + Press("A", "Right")));         // each step of a taken value ticks,
        Assert.Equal("Move", Cue(controls + Press("A") + Times("Right", 9))); // at the end of its range too (the engine is still asked)
        Assert.Equal("Select", Cue(controls + Press("A", "A")));           // let go by A,
        Assert.Equal("Back", Cue(controls + Press("A", "B")));             // and by B
        Assert.Equal("Back", Cue(controls + Press("B")));                  // back to the games
        Assert.Equal("Select", Cue(OnControl("Mute") + Press("A")));
        Assert.Equal("Close", Cue(OnControl("Desktop") + Press("A")));     // couch mode leaves the front
        Assert.Equal("Close", Cue(controls + Press("Logo")));
        Assert.Equal("Close", Cue(Playing + Press("Logo")));               // back to the game
        // a notice is heard when it opens, whoever opened it, and B closes it as B sounds anywhere
        Assert.Equal("Notice", Cue(Base + "\nfeed note\tgamebar"));
        Assert.Equal("Back", Cue(Base + "\nfeed note\tgamebar" + Press("B")));
        // a line that only brings a fact is silent, and so is hiding
        Assert.Equal("None", Cue(controls + "\nfeed audio\t50\t0"));
        Assert.Equal("None", Cue(Base + "\nfeed hide"));
        // the mouse: a tab, a control pressed, the exit; a click that does nothing is silent (a miss isn't a wrong button)
        Assert.Equal("Tab", Cue(Base + "\ntab 1"));
        Assert.Equal("None", Cue(Base + "\ntab 0"));
        Assert.Equal("Select", Cue(controls + "\nclick 1 left"));
        Assert.Equal("Close", Cue(controls + "\nclick 11 left"));
        Assert.Equal("None", Cue(controls + "\nclick 5 right"));           // one screen: nothing else to choose
        // the sounds off: none for the press that turned them off, for a move, or for couch mode opening; A turns them on, and is heard
        var off = OnControl("Sounds") + Press("A");
        Assert.Equal(("0", "None"), (At(off, "sounds"), Cue(off)));
        Assert.Equal("None", Cue(off + Press("Up")));
        Assert.Equal("None", Cue(off + "\nfeed hide" + Open));
        Assert.Equal("Select", Cue(off + Press("A")));
    }

    /// <summary>Phase 26d: the menu's sounds are made by the app itself (no audio file is shipped or read). Each is a WAV file in
    /// memory that Windows plays as it is: one channel, 16 bits, 44.1 kHz, silent at both ends (no click). They are the ones the
    /// user chose by ear among candidates: each file is held against what the chosen candidate's file holds (how many samples,
    /// its peak, how often it crosses zero, how much sound there is in all), near enough to tell it from any other and loose
    /// enough for another processor's last bit.</summary>
    [Fact]
    public void TheMenuSounds_AreTheOnesChosen_AsWaveFilesSilentAtBothEnds()
    {
        static byte[] Wave(int cue)
        {
            var file = new byte[KosCouchWave(cue, null, 0)];
            Assert.Equal(file.Length, KosCouchWave(cue, file, file.Length));
            return file;
        }
        // The chosen candidates' files, in Cue's order: samples, zero crossings, the sum of every sample's size.
        (string Name, int Samples, int Crossings, long Sum)[] chosen =
        [
            ("Move", 1543, 98, 2344655), ("Select", 7056, 346, 9783827), ("Back", 3528, 108, 6420580), ("Tab", 5292, 1534, 9752365), ("Deny", 5292, 48, 5817345),
            ("Notice", 15434, 1070, 30011647), ("Open", 41894, 3298, 62239477), ("Close", 13230, 78, 24241877), ("OpenDeep", 26460, 1734, 36929019),
        ];
        foreach (var none in new[] { 0, -1, 10 }) Assert.Empty(Wave(none)); // nothing for None, nor for a number that names no sound
        var files = Enumerable.Range(1, 9).Select(Wave).ToList();
        var pitch = new Dictionary<string, double>(); // zero crossings a second: how high it sounds
        foreach (var (file, (name, count, crossings, sum)) in files.Zip(chosen))
        {
            int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
            int Short(int at) => BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(at));
            string Tag(int at) => System.Text.Encoding.ASCII.GetString(file, at, 4);
            // a PCM WAV file's header, field by field: one channel, 44100 samples a second, 88200 bytes a second, 2 bytes and 16 bits a sample
            Assert.Equal(("RIFF", file.Length - 8, "WAVE", "fmt ", 16), (Tag(0), Int(4), Tag(8), Tag(12), Int(16)));
            Assert.Equal((1, 1, 44100, 88200, 2, 16), (Short(20), Short(22), Int(24), Int(28), Short(32), Short(34)));
            Assert.Equal(("data", file.Length - 44), (Tag(36), Int(40)));
            var samples = Enumerable.Range(0, (file.Length - 44) / 2).Select(i => Short(44 + 2 * i)).ToArray();
            Assert.True(samples.Length == count, $"{name} has {samples.Length} samples, not the chosen sound's {count}");
            Assert.Equal(18021, samples.Max(Math.Abs)); // 55 % of full scale, as loud as the candidates were heard
            // no click: it starts and ends at silence, and its last millisecond has faded already
            Assert.Equal((0, 0), (samples[0], samples[^1]));
            Assert.True(samples[^44..].Max(Math.Abs) <= 100, $"{name} ends at {samples[^44..].Max(Math.Abs)} of 32767: it isn't faded out");
            var crossed = Enumerable.Range(1, samples.Length - 1).Count(i => (samples[i - 1] < 0) != (samples[i] < 0));
            var total = samples.Sum(s => (long)Math.Abs(s));
            Assert.True(Math.Abs(crossed - crossings) <= 4, $"{name} crosses zero {crossed} times, the chosen sound {crossings}");
            Assert.True(Math.Abs(total - sum) <= sum / 10000, $"{name}'s samples sum to {total}, the chosen sound's to {sum}");
            pitch[name] = crossed * 44100.0 / samples.Length;
        }
        Assert.Equal(9, files.Select(Convert.ToHexString).Distinct().Count()); // each sound is its own
        // what can't be done is low and dull, and a move is a high tick
        Assert.True(pitch["Deny"] < 600 && pitch["Move"] > 1500, $"Deny crosses zero {pitch["Deny"]:0} times a second and Move {pitch["Move"]:0}");
    }

    /// <summary>The menu sounds' switch as drawn: a named row under the output, its switch light when on and dark when off, and
    /// turning it changes nothing else on the screen.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheMenuSoundsSwitch_IsDrawn_LightWhenOn(int width, int height)
    {
        var k = height / 1080f;
        // the focus on the output in both, so that only the switch differs
        var (boxes, on) = Shot(OnControl("Output"), width, height);
        var (offBoxes, off) = Shot(OnControl("Sounds") + Press("A", "Up"), width, height);
        Assert.Equal(boxes, offBoxes);
        var row = boxes.Single(b => b.Part == Control && b.Index == 12);
        // its switch's place, as HDR's: 58 by 30, ending 20 from the row's end
        var (left, top, right, bottom, area) = (row.Right - 78 * k, row.Top + 19 * k, row.Right - 20 * k, row.Bottom - 19 * k, 58 * k * 30 * k);
        int SwitchLight(Picture p) => p.Count(left, top, right, bottom, (x, y) => p.Light(x, y) >= LightInk);
        Assert.True(SwitchLight(on) >= 0.5f * area, $"the menu sounds on aren't a light switch at {width}x{height}: {SwitchLight(on)} light pixels of {area}");
        Assert.Equal(0, SwitchLight(off));
        Assert.True(off.Count(left, top, right, bottom, (x, y) => off.Light(x, y) >= 0x0A + 50) >= 0.1f * area, $"the menu sounds off have no switch at {width}x{height}"); // its knob
        Assert.True(on.Count(row.Left + 4 * k, row.Top + 4 * k, row.Left + 280 * k, row.Bottom - 4 * k, (x, y) => on.Light(x, y) >= 0x0A + 50) >= 40 * k, $"the switch has no name at {width}x{height}");
        bool Differs(int x, int y) => Math.Abs(on.Light(x, y) - off.Light(x, y)) >= 40;
        Assert.Equal(0, on.Count(0, 0, width, row.Top, Differs) + on.Count(0, row.Bottom, width, height, Differs) + on.Count(0, row.Top, left - 6 * k, row.Bottom, Differs)
            + on.Count(right + 6 * k, row.Top, width, row.Bottom, Differs));
    }

    [Fact]
    public void TheOutputAndTheProfile_GoRound()
    {
        var output = OnControl("Output") + Press("A");
        Assert.Equal(("Output c", "output\tc", "2"), (Did(Last(output + Press("Right"))), Verb(Last(output + Press("Right"))), At(output + Press("Right"), "out")));
        Assert.Equal("output\ta", Verb(Last(output + Press("Right", "Right")))); // past the last: the first
        Assert.Equal("output\ta", Verb(Last(output + Press("Left"))));
        Assert.Equal("output\tc", Verb(Last(output + Press("Left", "Left"))));
        var profile = OnControl("Profile") + Press("A");
        Assert.Equal(("Profile 2", "profile\t2"), (Did(Last(profile + Press("Left"))), Verb(Last(profile + Press("Left"))))); // before the first: the last
        Assert.Equal("profile\t1", Verb(Last(profile + Press("Right"))));
        Assert.Equal("profile\t0", Verb(Last(profile + Times("Right", 3))));
        Assert.StartsWith("A:Adjust,B:Back,", At(OnControl("Output"), "hints"));
        Assert.StartsWith("A:Done,B:Back,", At(profile, "hints"));
        // Nothing to choose from (none listed, or only one): A takes nothing, so nothing is ever asked, and A has no hint.
        foreach (var facts in new[] { "", "\nfeed profiles\t0\tOnly\nfeed outputs\t0\ta\tSpeakers" })
            foreach (var control in new[] { "Output", "Profile" })
            {
                var on = Library + facts + Open + Press("RB") + To(control);
                Assert.Equal(control + " 0", At(on + Press("A"), "control held"));
                Assert.Equal(("None", "None", "None"), (Did(Last(on + Press("A"))), Did(Last(on + Press("A", "Left"))), Did(Last(on + Press("A", "Right")))));
                Assert.StartsWith("B:Back,", At(on, "hints"));
            }
    }

    /// <summary>Phase 26d: the sound output and the profile show their arrows only when there is another one to choose, as "Show on"
    /// does: with none, A takes nothing and the arrows would promise a change that can't be made.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void AChoiceWithNothingElseToChoose_ShowsNoArrows(int width, int height)
    {
        var k = height / 1080f;
        foreach (var control in new[] { "Output", "Profile" })
        {
            // ink at the right arrow's place: 16 wide, ending 20 from the row's end
            int Arrow(string facts)
            {
                var (boxes, picture) = Shot(Library + facts + Open + Press("RB"), width, height);
                var row = boxes.Single(b => b.Part == Control && b.Index == Array.IndexOf(Controls, control));
                return picture.Count(row.Right - 37 * k, row.Top + 4 * k, row.Right - 19 * k, row.Bottom - 4 * k, (x, y) => picture.Light(x, y) >= 0x0A + 50);
            }
            Assert.True(Arrow(Facts) >= 4, $"no arrow beside {control} at {width}x{height}");
            Assert.Equal(0, Arrow("\nfeed profiles\t0\tOnly\nfeed outputs\t0\ta\tSpeakers"));
            Assert.Equal(0, Arrow(""));
        }
    }

    [Fact]
    public void ThePowerTiles_FireOnlyOnA_EachItsOwnAction()
    {
        var sleep = OnControl("Sleep");
        Assert.Equal("7", At(sleep, "ci"));
        Assert.StartsWith("A:Choose,", At(sleep, "hints"));
        Assert.Equal(("Power sleep", "power\tsleep"), (Did(Last(sleep + Press("A"))), Verb(Last(sleep + Press("A")))));
        Assert.Equal(("None", "8"), (Did(Last(sleep + Press("Right"))), At(sleep + Press("Right"), "ci"))); // moving over a tile never fires it
        Assert.Equal("power\trestart", Verb(Last(sleep + Press("Right", "A"))));
        Assert.Equal("power\tshutdown", Verb(Last(sleep + Press("Right", "Right", "A"))));
        Assert.Equal("power\tlock", Verb(Last(sleep + Times("Right", 3) + Press("A"))));
        Assert.Equal(("Exit", ""), (Did(Last(OnControl("Desktop") + Press("A"))), Verb(Last(OnControl("Desktop") + Press("A"))))); // "Exit to the desktop" closes couch mode
        Assert.Equal("10", At(sleep + Times("Right", 9), "ci")); // the row of tiles ends at the last one
        Assert.Equal("11", At(sleep + Press("Down"), "ci"));  // and under it is the wide one
        Assert.Equal("15", At(sleep + Times("Down", 9), "ci"));  // and lower still only TV's setup row, at the Display block's foot (phase 26d)
        Assert.Equal("power\tshutdown", Verb(Last(sleep + Times("Right", 3) + Press("Left", "A"))));
        Assert.Equal("Sleep 0", At(sleep + Press("A"), "control held")); // a tile is pressed, never taken
        Assert.Equal("0", At(Base + Press("RB", "Down", "Up", "Up"), "ci"));
    }

    // ---- the controls tab: the Display block (phase 26c) ----

    /// Two screens connected, each with its own picture, HDR off; the focus on "Show on".
    static readonly string OnWhere = Base + "\nfeed display\t1\t2\t0" + Press("RB") + To("Where");

    /// The engine's word on a switch's count: the seconds left (0: it is over).
    static string Count(int seconds) => "\nfeed note\tdisplay\t" + seconds.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void WhereThePictureIsShown_IsAskedOfTheEngine_AndShownOnlyWhenItSaysSo()
    {
        Assert.Equal("5 1 2 0", At(OnWhere, "ci where screens hdr"));
        Assert.StartsWith("A:Adjust,", At(OnWhere, "hints"));
        var taken = OnWhere + Press("A"); // phase 26d: a value is taken first
        Assert.Equal(("None", "Where 1"), (Did(Last(taken)), At(taken, "control held"))); // taking it asks nothing of the engine
        // right: the next way (the same on all), left: the one before (this screen only); round and round
        Assert.Equal(("Where 2", "display\t2"), (Did(Last(taken + Press("Right"))), Verb(Last(taken + Press("Right")))));
        Assert.Equal(("Where 0", "display\t0"), (Did(Last(taken + Press("Left"))), Verb(Last(taken + Press("Left")))));
        Assert.Equal("display\t0", Verb(Last(Base + "\nfeed display\t2\t2\t0" + Press("RB") + To("Where") + Press("A", "Right")))); // past the last: the first
        Assert.Equal("display\t2", Verb(Last(Base + "\nfeed display\t0\t2\t0" + Press("RB") + To("Where") + Press("A", "Left"))));  // before the first: the last
        // the picture may not follow: what is shown stays what the engine said, until it says otherwise
        Assert.Equal("1", At(taken + Press("Right"), "where"));
        Assert.Equal("2", At(taken + Press("Right") + "\nfeed display\t2\t2\t0", "where"));
        // not taken, right goes on to the tiles beside it and asks nothing
        Assert.Equal(("None", "Sleep 1"), (Did(Last(OnWhere + Press("Right"))), At(OnWhere + Press("Right"), "control where")));
        // one screen connected: nowhere else to show it, so it isn't taken and nothing is asked
        var alone = Base + "\nfeed display\t0\t1\t0" + Press("RB") + To("Where");
        Assert.Equal("Where 0", At(alone + Press("A"), "control held"));
        Assert.Equal("None", Did(Last(alone + Press("A", "Right"))));
        Assert.Equal("None", Did(Last(alone + Press("A", "Left"))));
        Assert.Equal("5", At(alone + Press("Left"), "ci")); // and nothing is drawn at its left: the focus stays on it
        Assert.StartsWith("B:Back,", At(alone, "hints"));
        Assert.Equal("None", Did(Last(Base + Press("RB") + To("Where") + Press("A", "Right")))); // nor before the engine said anything
    }

    [Fact]
    public void Hdr_IsASwitch_OnlyOnAScreenThatHasIt()
    {
        var hdr = OnWhere + Press("Down");
        Assert.Equal("6", At(hdr, "ci"));
        Assert.StartsWith("A:Turn on or off,", At(hdr, "hints"));
        Assert.Equal(("Hdr 1", "hdr\t1", "1"), (Did(Last(hdr + Press("A"))), Verb(Last(hdr + Press("A"))), At(hdr + Press("A"), "hdr")));
        Assert.Equal("hdr\t0", Verb(Last(hdr + Press("A", "A"))));
        Assert.Equal("hdr\t0", Verb(Last(Base + "\nfeed display\t1\t2\t1" + Press("RB") + To("Hdr") + Press("A"))));
        Assert.Equal(("None", "0"), (Did(Last(hdr + Press("Right"))), At(hdr + Press("Right"), "hdr"))); // not a value: left and right only move
        Assert.Equal("Hdr 0", At(hdr + Press("A"), "control held")); // a switch is never taken
        // a screen without HDR: nothing to turn on
        var none = Base + "\nfeed display\t1\t2\t-1" + Press("RB") + To("Hdr");
        Assert.Equal(("None", "-1"), (Did(Last(none + Press("A"))), At(none + Press("A"), "hdr")));
        Assert.Equal("-1", At(Base, "hdr")); // nor before the engine said anything
        Assert.Equal("None", Did(Last(Base + Press("RB") + To("Hdr") + Press("A"))));
        // the engine's word comes after the press and is what stays (Windows refused: off again)
        Assert.Equal("0", At(hdr + Press("A") + "\nfeed display\t1\t2\t0", "hdr"));
    }

    /// <summary>"Show on" taken, and the other way asked for (the same picture on all).</summary>
    static readonly string AskedWhere = OnWhere + Press("A", "Right");

    [Fact]
    public void AfterASwitch_TheQuestionCountsDown_AndAKeepsThePicture()
    {
        var asked = AskedWhere + "\nfeed display\t2\t2\t0" + Count(15);
        Assert.Equal("Where 0", At(asked, "control held")); // the question took every press: nothing stays taken behind it
        Assert.Equal("Where 0", At(asked + Press("A"), "control held"));
        Assert.Equal("Display 0 15", At(asked, "note ni seconds")); // on "Keep"
        Assert.Equal("Display 0 9", At(asked + Count(14) + Count(9), "note ni seconds"));
        Assert.Equal(("DisplayKeep", "display-keep"), (Did(Last(asked + Press("A"))), Verb(Last(asked + Press("A")))));
        Assert.Equal("None", At(asked + Press("A"), "note"));
        // the focus stays where the person put it while the seconds go by
        Assert.Equal("Display 1 12", At(asked + Press("Right") + Count(12), "note ni seconds"));
        Assert.Equal(("DisplayBack", "display-back"), (Did(Last(asked + Press("Right", "A"))), Verb(Last(asked + Press("Right", "A")))));
        Assert.Equal("DisplayKeep", Did(Last(asked + Press("Right", "Left", "A"))));
        // it takes every button, as any notice does: nothing behind it moves, no second switch is asked
        Assert.Equal("Controls 5 Display", At(asked + Press("Down", "Up", "X", "Y", "LB", "RB"), "screen ci note"));
        Assert.Equal("None", Did(Last(asked + Press("Down"))));
    }

    [Fact]
    public void LeavingTheQuestion_PutsThePictureBack_OnlyKeepKeepsIt()
    {
        var asked = AskedWhere + Count(15);
        Assert.Equal(("DisplayBack", "display-back", "None"), (Did(Last(asked + Press("B"))), Verb(Last(asked + Press("B"))), At(asked + Press("B"), "note")));
        Assert.Equal(("DisplayBack", "display-back", "None"), (Did(Last(asked + Press("Logo"))), Verb(Last(asked + Press("Logo"))), At(asked + Press("Logo"), "note")));
        Assert.Equal("Controls", At(asked + Press("Logo"), "screen")); // the tap answers the question: couch mode stays open
        // the other notices' B still asks nothing
        Assert.Equal("None", Did(Last(Base + "\nfeed note\tgamebar" + Press("B"))));
    }

    [Fact]
    public void TheCountsEnd_ClosesTheQuestion_AndTheTimeRunningOutSaysSo()
    {
        static string Toast(string line) => line[(line.IndexOf(" toast=", StringComparison.Ordinal) + 7)..];
        var asked = AskedWhere + Count(15) + Count(1);
        Assert.Equal("Display 1", At(asked, "note seconds"));
        Assert.Equal("None 0", At(asked + Count(0), "note seconds"));
        Assert.Equal("The picture went back to how it was.", Toast(Last(asked + Count(0) + "\nfeed done\tdisplay-back")));
        Assert.Equal("A imagem voltou a como estava.", Toast(Last(asked + "\npt\nfeed done\tdisplay-back")));
        Assert.Equal("None", At(Base + Count(0), "note")); // with no question up: nothing
        // a line that doesn't fit changes nothing
        const string nothing = "feed changed=0 show=0 hide=0 quit=0 do=None verb= toast=";
        foreach (var line in new[] { "note\tdisplay", "note\tdisplay\t16", "note\tdisplay\t-1", "note\tdisplay\tsoon", "note\tdisplay\t5\t5", "note\tscreen\t5", "note\tgamebar\t5",
            "display", "display\t3\t2\t0", "display\t-1\t2\t0", "display\t1\t0\t0", "display\t1\t100\t0", "display\t1\t2\t2", "display\t1\t2\t-2", "display\t1\t2", "display\t1\t2\t0\t0" })
            Assert.Equal(nothing, Last(Base + "\nfeed " + line));
        Assert.Equal("1 2 0", At(OnWhere + "\nfeed display\t3\t2\t1\nfeed display\t2\t0\t1\nfeed display\t2\t2\t5", "where screens hdr")); // and what was said before stays
        Assert.Equal("2 99 -1", At(Base + "\nfeed display\t2\t99\t-1", "where screens hdr"));
    }

    [Fact]
    public void TheCountsQuestion_AndTheOtherNotices_DontTakeEachOthersPlace()
    {
        var asked = AskedWhere + Count(15);
        Assert.Equal("Display 0", At(asked + "\nfeed note\tgamebar", "note ni")); // its time is running: it stays up
        Assert.Equal("Display", At(asked + "\nfeed note\tstuck", "note"));
        var gameBar = Base + "\nfeed note\tgamebar";
        Assert.Equal("GameBar 1 0", At(gameBar + Count(15), "note ni seconds"));  // nor does it push another notice out (the engine puts the picture back by itself)
        Assert.Equal("GameBar", At(gameBar + Count(0), "note"));                  // or close it
        Assert.Equal("Stuck", At(Playing + "\nfeed note\tstuck" + Count(8), "note"));
        // hidden and shown again while the count runs: the question is back with the next second, on "Keep"
        Assert.Equal("None", At(asked + "\nfeed hide", "note"));
        Assert.Equal("Display 0 11", At(asked + Press("Right") + "\nfeed hide" + Open + Count(11), "note ni seconds"));
    }

    /// <summary>The Display block shows what the engine says: where the picture is, with arrows only when there is another screen to
    /// show it on; HDR as a switch, light when it is on, and no switch on a screen that has no HDR.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheDisplayBlock_ShowsWhereThePictureIs_AndTheHdr(int width, int height)
    {
        var k = height / 1080f;
        (Box Where, Box Hdr, Picture Picture) Drawn(string display)
        {
            var (boxes, picture) = Shot(Base + "\nfeed display\t" + display + Press("RB"), width, height);
            return (boxes.Single(b => b.Part == Control && b.Index == 5), boxes.Single(b => b.Part == Control && b.Index == 6), picture);
        }
        // what is written or drawn in gray or lighter, over the block's dark surface
        static int Ink(Picture p, float left, float top, float right, float bottom) => p.Count(left, top, right, bottom, (x, y) => p.Light(x, y) >= 0x0A + 50);
        // "Show on": its value, right of its name up to where the right arrow is; and that arrow's place (16 wide, ending 20 from the row's end)
        int Value((Box Where, Box Hdr, Picture Picture) d) => Ink(d.Picture, d.Where.Left + 300 * k, d.Where.Top + 4 * k, d.Where.Right - 38 * k, d.Where.Bottom - 4 * k);
        int Arrow((Box Where, Box Hdr, Picture Picture) d) => Ink(d.Picture, d.Where.Right - 37 * k, d.Where.Top + 4 * k, d.Where.Right - 19 * k, d.Where.Bottom - 4 * k);
        // HDR: its switch's place (58 by 30, ending 20 from the row's end), and the row's value left of it
        int SwitchLight((Box Where, Box Hdr, Picture Picture) d) =>
            d.Picture.Count(d.Hdr.Right - 78 * k, d.Hdr.Top + 19 * k, d.Hdr.Right - 20 * k, d.Hdr.Bottom - 19 * k, (x, y) => d.Picture.Light(x, y) >= LightInk);
        int SwitchInk((Box Where, Box Hdr, Picture Picture) d) => Ink(d.Picture, d.Hdr.Right - 78 * k, d.Hdr.Top + 19 * k, d.Hdr.Right - 20 * k, d.Hdr.Bottom - 19 * k);
        int LeftOfSwitch((Box Where, Box Hdr, Picture Picture) d) => Ink(d.Picture, d.Hdr.Left + 300 * k, d.Hdr.Top + 4 * k, d.Hdr.Right - 84 * k, d.Hdr.Bottom - 4 * k);

        var (one, extend, duplicate) = (Drawn("0\t2\t0"), Drawn("1\t2\t0"), Drawn("2\t2\t0"));
        // "This screen only", "Duplicate", "Extend": each its own name, the longer the more ink
        Assert.True(Value(one) > Value(duplicate) + 20 * k && Value(duplicate) > Value(extend) + 20 * k,
            $"the three ways aren't told apart at {width}x{height}: {Value(one)}, {Value(extend)}, {Value(duplicate)} pixels of ink");
        Assert.True(Value(extend) >= 40 * k, $"nothing says where the picture is at {width}x{height}");
        foreach (var d in new[] { one, extend, duplicate }) Assert.True(Arrow(d) >= 4, $"no arrow beside where the picture is at {width}x{height} ({Arrow(d)})");
        // one screen connected: its name alone, no arrow on either side
        var alone = Drawn("0\t1\t0");
        Assert.Equal(0, Arrow(alone));
        Assert.True(Value(alone) >= 40 * k && Value(alone) <= Value(one) - 4, $"one screen: {Value(alone)} pixels of ink, {Value(one)} with the arrows, at {width}x{height}");

        // HDR on: the switch is light. Off: it is there, dark. No HDR: no switch, and the row says so.
        var (on, none) = (Drawn("1\t2\t1"), Drawn("1\t2\t-1"));
        var area = 58 * k * 30 * k;
        Assert.True(SwitchLight(on) >= 0.5f * area, $"HDR on isn't a light switch at {width}x{height}: {SwitchLight(on)} light pixels of {area}");
        Assert.Equal(0, SwitchLight(extend));
        Assert.True(SwitchInk(extend) >= 0.1f * area, $"HDR off has no switch at {width}x{height}: {SwitchInk(extend)}"); // its knob
        Assert.Equal((0, 0), (LeftOfSwitch(on), LeftOfSwitch(extend)));
        Assert.Equal(0, SwitchLight(none));
        Assert.True(LeftOfSwitch(none) >= 40 * k, $"a screen without HDR isn't said to be one at {width}x{height}: {LeftOfSwitch(none)}");
    }

    /// <summary>The count's question: the seconds left are written in it, and "Keep" is its light button.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheCountsQuestion_ShowsTheSecondsLeft_AndKeepIsItsLightButton(int width, int height)
    {
        var k = height / 1080f;
        var (boxes15, at15) = Shot(OnWhere + Count(15), width, height);
        var (boxes7, at7) = Shot(OnWhere + Count(15) + Count(7), width, height);
        var buttons = boxes15.Where(b => b.Part == NoticeButton).OrderBy(b => b.Index).ToList();
        Assert.Equal(new[] { (0, true), (1, false) }, buttons.Select(b => (b.Index, b.Focus)));
        Assert.Equal(buttons, boxes7.Where(b => b.Part == NoticeButton).OrderBy(b => b.Index)); // the seconds change nothing else
        foreach (var b in buttons) Inside(b, width, height);
        Assert.True(buttons[1].Left >= buttons[0].Right);
        // the text, above the buttons: the two pictures differ there (the number), and nowhere on the buttons
        int Differ(float left, float top, float right, float bottom) => at15.Count(left, top, right, bottom, (x, y) => Math.Abs(at15.Light(x, y) - at7.Light(x, y)) >= 40);
        var text = Differ(buttons[0].Left, buttons[0].Top - 70 * k, buttons[0].Left + 830 * k, buttons[0].Top - 12 * k);
        Assert.True(text >= 8, $"the seconds left aren't written at {width}x{height}: 15 and 7 look the same ({text} pixels differ)");
        foreach (var b in buttons) Assert.Equal(0, Differ(b.Left, b.Top, b.Right, b.Bottom));
        // "Keep" is filled light, "Go back now" isn't
        int Light(Box b) => at15.Count(b.Left, b.Top, b.Right, b.Bottom, (x, y) => at15.Light(x, y) >= LightInk);
        float Area(Box b) => (b.Right - b.Left) * (b.Bottom - b.Top);
        Assert.True(Light(buttons[0]) >= 0.6f * Area(buttons[0]), $"\"Keep\" isn't the light button at {width}x{height}");
        Assert.True(Light(buttons[1]) <= 0.3f * Area(buttons[1]), $"\"Go back now\" is light too at {width}x{height}");
    }

    // ---- the engine's lines ----

    [Fact]
    public void ALineOutOfItsRange_ChangesNothing()
    {
        const string nothing = "feed changed=0 show=0 hide=0 quit=0 do=None verb= toast=";
        // all but the sound of opening, which was the line before's: a line that is refused asks for none
        var before = Run(Base + "\ndump")[^1].Replace(" cue=Open ", " cue=None ");
        Assert.Contains(" cue=None ", before);
        foreach (var line in new[] { "audio\t101\t0", "audio\t-1\t0", "audio\t50\t2", "audio\t50", "audio\t5 \t0", "battery\t9", "battery\t-2", "gamemode\t2", "gamemode\ton",
            "battery\t-1\t101", "battery\t-1\t-1", "battery\t-1\t80\t1", "battery\t-1\tfull", "battery\t9\t50", "controller\tswitch", "controller", "controller\tps\txbox", "controller\tPS",
            "pad\tStart", "pad\tA\tB", "pad", "profiles\tx\tOne", "outputs\t0\ta", "outputs\t-1\ta\tOne", "note\tother", "note", "running\tsteam:5\tNeon Drift\tSteam",
            "running\tsteam:5\tNeon Drift\tSteam\tCompetitive\tsoon", "format\tC:", "", "running\tsteam:5\t" + new string('N', 4096) + "\tSteam\t\t5" })
        {
            var answers = Run(Base + "\nfeed " + line + "\ndump");
            Assert.True(nothing == answers[^2] && before == answers[^1], $"\"{(line.Length > 80 ? line[..80] : line)}\" changed something: {answers[^2]}");
        }
        Assert.Equal("steam:5@5", At(Base + "\nfeed running\tsteam:5\t" + new string('N', 4000) + "\tSteam\t\t5", "running")); // the same line under the limit is taken
    }

    [Fact]
    public void AGameLineThatIsOff_IsLeftOut_AndAListShowsOnlyOnceItIsWhole()
    {
        var list = "feed games-begin\n" + G("steam:1", "Good", "Steam", 10, 5) + "\nfeed game\tsteam:2\tNine fields\tSteam\t\t\t\t10\t5\n" + G("", "No id", "Steam", 1) + "\n" + G("steam:3", "", "Steam", 1)
            + "\n" + G("steam:4", "Negative", "Steam", -5) + "\nfeed game\tsteam:6\tWords\tSteam\t\t\t\tnow\t5\t\nfeed game\tsteam:7\tWords\tSteam\t\t\t\t10\tfive\t\n" + G("epic:8", "Also good", "Epic", 0);
        Assert.Equal("steam:1,epic:8", At(list + "\nfeed games-end" + Open, "list"));
        Assert.Equal("", At(list + Open, "list")); // not yet whole
        Assert.Equal(16, At(Base + "\n" + list, "list").Split(',').Length); // the list shown stays until the new one ended
        Assert.Equal("steam:1,epic:8", At(Base + "\n" + list + "\nfeed games-end", "list"));
    }

    [Fact]
    public void TheEnginesFacts_AreTaken()
    {
        var s = State(Library + "\nfeed audio\t35\t1\nfeed gamemode\t0\nfeed profiles\t2\tA\tB\tC\nfeed outputs\t0\tx\tOne\ty\tTwo\nfeed battery\t-1" + Open);
        Assert.Equal(("35", "1", "0", "2", "0", "-1"), (s["volume"], s["muted"], s["gamemode"], s["profile"], s["out"], s["battery"]));
        Assert.Equal("output\ty", Verb(Last(Library + "\nfeed outputs\t0\tx\tOne\ty\tTwo" + Open + Press("RB", "Down", "Down", "A", "Right"))));
        Assert.Equal("1", At(Library + "\nfeed profiles\t7\tA\tB" + Open, "profile")); // an index past the end: the last
        Assert.Equal("@77", At(Base + "\nfeed running\t\tSomething else\t\t\t77", "running")); // a game the library doesn't have still counts as open
    }

    // ---- the controller in use: its icons and its battery ----

    [Fact]
    public void TheControllerInUse_AndItsBattery_AreTaken()
    {
        Assert.Equal("2 -1 xbox", At(Base, "battery percent pad")); // until the engine says otherwise: Xbox's icons
        Assert.Equal("-1 80 ps", At(Base + "\nfeed controller\tps\nfeed battery\t-1\t80", "battery percent pad"));
        Assert.Equal("-1 0 ps", At(Base + "\nfeed controller\tps\nfeed battery\t-1\t0", "battery percent pad"));
        Assert.Equal("-1 100 ps", At(Base + "\nfeed controller\tps\nfeed battery\t-1\t100", "battery percent pad"));
        // back to an Xbox controller: its level, and no percentage left over
        Assert.Equal("3 -1 xbox", At(Base + "\nfeed controller\tps\nfeed battery\t-1\t80\nfeed controller\txbox\nfeed battery\t3", "battery percent pad"));
        Assert.Equal("feed changed=1 show=0 hide=0 quit=0 do=None verb= toast=", Last(Base + "\nfeed controller\tps")); // drawn again at once
        // the hints are the same buttons whichever controller: only how they are drawn changes
        Assert.Equal(At(Base, "hints"), At(Base + "\nfeed controller\tps", "hints"));
    }

    /// <summary>The middles of the round button signs at the foot, left to right, in pixels: the row just above a shoulder sign's box
    /// and any text has only the tops of the rings (gray, 0x8C; the covers behind the foot's shade stay darker than that).</summary>
    static List<float> Rings(Picture picture, int width, float k)
    {
        var row = (int)MathF.Round((1080 - 44 - 16) * k);
        var middles = new List<float>();
        for (var x = 0; x < width; x++)
        {
            if (picture.Light(x, row) < 110) continue;
            var from = x;
            while (x + 1 < width && picture.Light(x + 1, row) >= 110) x++;
            middles.Add((from + x + 1) / 2f);
        }
        return middles;
    }

    /// <summary>
    /// With a PlayStation controller in use the foot's signs are its shapes: Cross (two diagonals), Circle, Square and Triangle
    /// (hollow), where an Xbox controller has the letters A, B, X and Y. Looked at in the picture, around each sign's middle.
    /// </summary>
    [Fact]
    public void TheFootsSigns_AreThePlayStationShapes_WhenThatControllerIsInUse()
    {
        const int width = 3840, height = 2160;
        const float k = 2, mid = (1080 - 44) * k;
        var xbox = Shot(Base, width, height).Picture;
        var ps = Shot(Base + "\nfeed controller\tps", width, height).Picture;
        var at = Rings(ps, width, k);
        Assert.Equal(Rings(xbox, width, k), at); // the same signs at the same places
        Assert.Equal(5, at.Count);               // A, B, X, Y and the logo button
        Assert.True(Math.Abs(at[0] - (72 + 17) * k) <= 1, $"the first sign is at {at[0]}");

        // Ink within a pixel and a half of a point (in the preview's units from the sign's middle), and none at all around it.
        bool Ink(Picture p, int sign, float dx, float dy) => p.Count(at[sign] + dx * k - 1.5f, mid + dy * k - 1.5f, at[sign] + dx * k + 1.5f, mid + dy * k + 1.5f, (x, y) => p.Light(x, y) >= 110) > 0;
        bool Empty(Picture p, int sign, float dx, float dy) => p.Count(at[sign] + dx * k - 2, mid + dy * k - 2, at[sign] + dx * k + 2, mid + dy * k + 2, (x, y) => p.Light(x, y) >= 60) == 0;
        void Shape(int sign, string name, (float X, float Y)[] ink, (float X, float Y)[] empty)
        {
            foreach (var (x, y) in ink) Assert.True(Ink(ps, sign, x, y), $"{name}: nothing drawn at {x}, {y}");
            foreach (var (x, y) in empty) Assert.True(Empty(ps, sign, x, y), $"{name}: something drawn at {x}, {y}");
        }
        Shape(0, "Cross", [(0, 0), (-4, -4), (4, 4), (-4, 4), (4, -4)], [(0, -7), (0, 7), (-7, 0), (7, 0)]);
        Shape(1, "Circle", [(6, 0), (-6, 0), (0, 6), (0, -6)], [(0, 0), (6.5f, 6.5f), (-6.5f, -6.5f)]);
        Shape(2, "Square", [(5.5f, 0), (-5.5f, 0), (0, 5.5f), (0, -5.5f), (6, 6), (-6, -6), (6, -6), (-6, 6)], [(0, 0)]); // its corners: where a circle has nothing
        Shape(3, "Triangle", [(0, -6.5f), (6.5f, 4.5f), (-6.5f, 4.5f), (0, 4.5f)], [(0, 1), (6, -5), (-6, -5)]);
        // The letters are not those shapes: B, X and Y have ink in their middle, where the hollow shapes have none.
        for (var sign = 1; sign <= 3; sign++) Assert.True(Ink(xbox, sign, 0, 0), $"the Xbox sign {sign} has no letter in its middle");
        // The logo button's sign changed too (an icon, or "PS").
        Assert.NotEqual(Enumerable.Range(-8, 17).Select(dx => ps.Light((int)at[4] + dx * 2, (int)mid)), Enumerable.Range(-8, 17).Select(dx => xbox.Light((int)at[4] + dx * 2, (int)mid)));
    }

    /// <summary>The shoulder signs say L1 and R1, and the battery is a percentage, in the top bar too: the two pictures differ there.</summary>
    [Fact]
    public void TheTopBar_ShowsThePlayStationShouldersAndThePercentage()
    {
        const int width = 1920, height = 1080;
        var (boxes, xbox) = Shot(Base, width, height);
        var ps = Shot(Base + "\nfeed controller\tps", width, height).Picture;
        var percent = Shot(Base + "\nfeed controller\tps\nfeed battery\t-1\t80", width, height).Picture;
        int Different(Picture a, Picture b, float left, float right) => a.Count(left, 36, right, 100, (x, y) => Math.Abs(a.Light(x, y) - b.Light(x, y)) >= 60);
        // the left shoulder's sign is before the first tab, the right one's after the last
        float firstTab = boxes.Where(b => b.Part == Tab).Min(b => b.Left), lastTab = boxes.Where(b => b.Part == Tab).Max(b => b.Right);
        Assert.True(Different(xbox, ps, 72, firstTab) >= 10, "the left shoulder's sign is the same with a PlayStation controller");
        Assert.True(Different(xbox, ps, lastTab, lastTab + 100) >= 10, "the right shoulder's sign is the same with a PlayStation controller");
        Assert.Equal(0, Different(xbox, ps, firstTab, lastTab));      // the tabs' names stay
        Assert.Equal(0, Different(xbox, ps, 1000, width));            // the battery's text didn't change with the icons alone
        Assert.True(Different(ps, percent, 1000, width) >= 20, "the battery's text is the same with a percentage");
        Assert.Equal(0, Different(ps, percent, 72, 1000));
        // The percentage is drawn (a controller that says no battery at all shows nothing there), and it is the controller's.
        var silent = Shot(Base + "\nfeed controller\tps\nfeed battery\t-1", width, height).Picture;
        var other = Shot(Base + "\nfeed controller\tps\nfeed battery\t-1\t35", width, height).Picture;
        Assert.True(Different(silent, percent, 1000, width) >= 20, "no percentage is drawn");
        Assert.True(Different(other, percent, 1000, width) >= 10, "80% and 35% are drawn the same");
    }

    // ---- favorites: KOS Start's game pins ----

    static (int Result, string Config) Toggle(string config, string id)
    {
        var output = new char[1 << 16];
        var length = KosCouchToggleFavorite(config, id, out var result, output, output.Length);
        Assert.True(length >= 0, "the config didn't fit");
        return (result, new string(output, 0, length));
    }

    static string[] Favorites(string config)
    {
        var output = new char[1 << 16];
        var length = KosCouchFavoriteIds(config, output, output.Length);
        Assert.True(length >= 0, "the ids didn't fit");
        return new string(output, 0, length).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void MarkingAFavorite_PinsTheGameInKosStartsConfig_AndUnmarkingUnpinsIt()
    {
        var (first, one) = Toggle("", "steam:1");
        Assert.Equal(1, first);
        Assert.Equal(new[] { "steam:1" }, Favorites(one));
        Assert.Contains("\"game:steam:1\"", one); // as KOS Start writes a game pin: the same star there and here
        var (second, two) = Toggle(one, @"added:C:\Games\Pixel Kart\kart.exe");
        Assert.Equal(1, second);
        Assert.Equal(new[] { "steam:1", @"added:C:\Games\Pixel Kart\kart.exe" }, Favorites(two));
        var (third, three) = Toggle(two, "STEAM:1"); // ids compare as the library's do
        Assert.Equal(0, third);
        Assert.Equal(new[] { @"added:C:\Games\Pixel Kart\kart.exe" }, Favorites(three));
        Assert.Empty(Favorites(""));
    }

    [Fact]
    public void AFavorite_IsThereAfterTheAppClosed_AndTheFilterShowsIt()
    {
        // What is written is all there is: the favorites are read back from the file's text alone, by the app when it opens.
        var config = Toggle(Toggle("", "gog:13").Config, "steam:5").Config;
        var again = Library + "\nfavorites " + string.Join(',', Favorites(config)) + Open + Press("X") + Times("Right", 7) + Press("A");
        Assert.Equal("steam:5,gog:13", At(again, "list")); // in the library's order
        var without = Library + "\nfavorites " + string.Join(',', Favorites(Toggle(config, "gog:13").Config)) + Open + Press("X") + Times("Right", 7) + Press("A");
        Assert.Equal("steam:5", At(without, "list"));
    }

    [Fact]
    public void TheRestOfKosStartsConfig_IsKept()
    {
        const string config = """{"version":1,"layout":"B3","animations":"off","quick":[],"pins":["C:\\Tools\\notes.lnk","game:epic:2"],"folders":["music"]}""";
        Assert.Equal(new[] { "epic:2" }, Favorites(config)); // only the game pins are favorites
        var (result, after) = Toggle(config, "steam:1");
        Assert.Equal(1, result);
        Assert.Equal(new[] { "epic:2", "steam:1" }, Favorites(after));
        foreach (var kept in new[] { "\"layout\":\"B3\"", "\"animations\":\"off\"", "\"quick\":[]", "C:\\\\Tools\\\\notes.lnk", "\"folders\":[\"music\"]" }) Assert.Contains(kept, after);
        var (off, back) = Toggle(after, "epic:2");
        Assert.Equal(0, off);
        Assert.Equal(new[] { "steam:1" }, Favorites(back));
        Assert.Contains("C:\\\\Tools\\\\notes.lnk", back);
    }

    [Fact]
    public void WithKosStartsPinsFull_OrAnIdThatCantBeAPin_NothingIsWritten()
    {
        var full = "{\"version\":1,\"pins\":[" + string.Join(',', Enumerable.Range(100, 24).Select(i => $"\"game:steam:{i}\"")) + "]}";
        Assert.Equal(24, Favorites(full).Length);
        Assert.Equal((-1, full), Toggle(full, "epic:2"));
        var (off, room) = Toggle(full, "steam:110"); // unmarking still works when full
        Assert.Equal((0, 23), (off, Favorites(room).Length));
        Assert.Equal(1, Toggle(room, "epic:2").Result);
        const string one = """{"version":1,"pins":["game:steam:1"]}""";
        foreach (var id in new[] { "", "steam:", "nostore:5", "steam:1\u0007", "c:\\windows\\system32\\cmd.exe" }) Assert.Equal((-1, one), Toggle(one, id));
    }

    // ---- the times shown ----

    static string Time(long played, long now, int offsetMinutes = -180, bool portuguese = false)
    {
        var output = new char[128];
        var length = KosCouchTime(played, now, offsetMinutes, portuguese ? 1 : 0, output, output.Length);
        Assert.True(length >= 0);
        return new string(output, 0, length);
    }

    const long Now = 1797554820; // 21:47 at three hours west of UTC
    const long Day = 86400;

    [Theory]
    [InlineData(3600, "Today, 20:47")]
    [InlineData(21 * 3600 + 47 * 60, "Today, 00:00")]
    [InlineData(21 * 3600 + 48 * 60, "Yesterday, 23:59")]
    [InlineData(Day, "Yesterday, 21:47")]
    [InlineData(2 * Day, "2 days ago")]
    [InlineData(6 * Day, "6 days ago")]
    [InlineData(7 * Day, "1 week ago")]
    [InlineData(13 * Day, "1 week ago")]
    [InlineData(14 * Day, "2 weeks ago")]
    [InlineData(29 * Day, "4 weeks ago")]
    [InlineData(30 * Day, "1 month ago")]
    [InlineData(59 * Day, "1 month ago")]
    [InlineData(60 * Day, "2 months ago")]
    [InlineData(364 * Day, "12 months ago")]
    [InlineData(365 * Day, "Over a year ago")]
    [InlineData(3000 * Day, "Over a year ago")]
    public void WhenAGameWasLastPlayed(long secondsAgo, string text) => Assert.Equal(text, Time(Now - secondsAgo, Now));

    [Fact]
    public void LastPlayed_GoesByTheCalendarDayWhereTheUserIs()
    {
        Assert.Equal("Never", Time(0, Now));
        Assert.Equal("Yesterday, 23:50", Time(1797563400 - 1200, 1797563400)); // twenty minutes ago, at ten past midnight
        Assert.Equal("Today, 00:30", Time(1797561000 - 23 * 3600, 1797561000));  // twenty-three hours ago, at half past eleven at night
        Assert.Equal("Today, 20:47", Time(Now - 3600, Now));
        Assert.Equal("Yesterday, 23:47", Time(Now - 3600, Now, offsetMinutes: 0)); // the same hour ago where it is already 00:47
        Assert.Equal("Yesterday, 22:47", Time(Now - 3 * 3600, Now, offsetMinutes: 60));
        Assert.Equal("Today, 21:57", Time(Now + 600, Now));                         // a clock that was set back: never "-1 days ago"
        Assert.Equal("Today, 21:47", Time(Now + 2 * Day, Now));
    }

    [Fact]
    public void TheTimes_InPortuguese()
    {
        Assert.Equal("Hoje, 20:47", Time(Now - 3600, Now, portuguese: true));
        Assert.Equal("Ontem, 21:47", Time(Now - Day, Now, portuguese: true));
        Assert.Equal("Há 3 dias", Time(Now - 3 * Day, Now, portuguese: true));
        Assert.Equal("Nunca", Time(0, Now, portuguese: true));
        Assert.Equal("Today, 20:47", Time(Now - 3600, Now)); // one call's language doesn't stay for the next
    }

    [Theory]
    [InlineData(1, "1 min")]
    [InlineData(38, "38 min")]
    [InlineData(59, "59 min")]
    [InlineData(60, "1 h")]
    [InlineData(95, "1 h 35 min")]
    [InlineData(125, "2 h 05 min")]
    [InlineData(599, "9 h 59 min")]
    [InlineData(600, "10 h")]
    [InlineData(659, "10 h")]
    [InlineData(2475, "41 h")]
    public void TheTimePlayed(int minutes, string text) => Assert.Equal(text, Time(-minutes, Now));

    // ---- what moves, for how long, and when a frame is owed ----

    /// <summary>A "moves" line of a script (CouchTest.cpp's KosCouchMoves): whether another frame is owed, how far each move is (0 to
    /// 1000), where the page is, how far the scene has gone away after Play, and the glow the backdrop changes from (how strong, in
    /// thousandths, and whose).</summary>
    readonly record struct Move(bool Moving, int Scroll, int Focus, int Open, int Page, int Tint, int Note, int Toast, int Y, int Leaving, int Glow, string From);

    static List<Move> Moves(string script)
    {
        var output = new char[1 << 12];
        var length = KosCouchMoves(script, output, output.Length);
        Assert.True(length >= 0, "the answer didn't fit");
        return new string(output, 0, length).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            var from = line.IndexOf(" from=", StringComparison.Ordinal); // the last one: a game's id may have spaces
            var v = line[..from].Split(' ').Select(p => int.Parse(p[(p.IndexOf('=') + 1)..])).ToArray();
            return new Move(v[0] == 1, v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], line[(from + 6)..]);
        }).ToList();
    }

    static string At(int ms) => "\nat " + ms + "\nmoves";

    [Fact]
    public void TheFocusMoves_For120Ms_AndThenNoFrameIsOwed()
    {
        // from a filter to the next: the mark alone moves (the glow behind and the page stay)
        var m = Moves(Base + Press("Up") + "\nrest\nmoves\nat 1000" + Press("Right") + "\nmoves" + At(1060) + At(1119) + At(1120) + At(5000));
        Assert.Equal((false, 1000, 1000), (m[0].Moving, m[0].Scroll, m[0].Focus)); // at rest nothing moves
        Assert.Equal((true, 0), (m[1].Moving, m[1].Focus));
        Assert.Equal((true, 500), (m[2].Moving, m[2].Focus));
        Assert.Equal((true, 992), (m[3].Moving, m[3].Focus));
        Assert.Equal((false, 1000), (m[4].Moving, m[4].Focus)); // over: the window draws nothing more until something changes
        Assert.Equal((false, 1000), (m[5].Moving, m[5].Focus));
        Assert.All(m, x => Assert.Equal((1000, m[0].Y), (x.Scroll, x.Y))); // the same row: the page stays

        // from a cover to the next: the cover grows over the same 120 ms, and the glow behind goes on changing (300 ms)
        var cover = Moves(Base + "\nrest\nat 1000" + Press("Right") + "\nmoves" + At(1060) + At(1120) + At(1299) + At(1300));
        Assert.Equal(new[] { 0, 500, 1000, 1000, 1000 }, cover.Select(x => x.Focus));
        Assert.Equal(new[] { true, true, true, true, false }, cover.Select(x => x.Moving));
    }

    /// <summary>Phase 26c item 12: whatever takes the focus has its mark come in over those 120 ms, on every screen and in a notice.</summary>
    [Fact]
    public void TheMarkOfWhatIsInFocus_ComesIn_OnEveryScreen()
    {
        var there = new (string Script, string Button)[]
        {
            (Playing, "Right"),                              // the hero's two buttons
            (Base + Press("Right", "A"), "Right"),           // a game's page
            (Base + Press("RB"), "Down"),                    // the controls
            (OnCaptures, "Right"),                           // the captures
            (Playing + "\nfeed note\tstuck", "Right"),       // a notice's buttons
        };
        foreach (var (script, button) in there)
        {
            var m = Moves(script + "\nrest\nat 1000" + Press(button) + "\nmoves" + At(1060) + At(1120));
            Assert.Equal((true, 0), (m[0].Moving, m[0].Focus));
            Assert.Equal((true, 500), (m[1].Moving, m[1].Focus));
            Assert.Equal((false, 1000), (m[2].Moving, m[2].Focus)); // none of these changes the page or the glow behind: the mark alone
        }
    }

    /// <summary>A notice comes in over 150 ms. Opening or closing it moves no mark: its buttons come in with it, and what it covered
    /// kept its own all along.</summary>
    [Fact]
    public void ANoticeComesIn_For150Ms_AndMovesNoMark()
    {
        var m = Moves(Playing + "\nrest\nat 1000\nfeed note\tstuck\nmoves" + At(1075) + At(1149) + At(1150) + "\nat 2000" + Press("B") + "\nmoves");
        Assert.Equal("None", State(Playing + "\nfeed note\tstuck" + Press("B"))["note"]); // B closes it
        Assert.Equal(new[] { 0, 500, 993, 1000, 1000 }, m.Select(x => x.Note));
        Assert.Equal(new[] { true, true, true, false, false }, m.Select(x => x.Moving)); // closing it owes no frame but the one that draws it gone
        Assert.All(m, x => Assert.Equal(1000, x.Focus));
    }

    /// <summary>Couch mode opens behind another window (the engine brings it to the front a moment later): the scene waits in the dark,
    /// owing no frame, and comes out of it over 180 ms from when the window is in front. A wait of 400 ms ends with the scene whole.</summary>
    [Fact]
    public void CouchModeOpening_WaitsInTheDark_ForTheWindowToBeInFront()
    {
        var m = Moves(Base + "\nrest\nfront 0\nat 1000\nopening\nmoves" + At(1099) + "\nat 1100\nfront 1\nmoves" + At(1190) + At(1279) + At(1280));
        Assert.Equal(new[] { 0, 0, 0, 500, 994, 1000 }, m.Select(x => x.Open));
        Assert.Equal(new[] { false, false, true, true, true, false }, m.Select(x => x.Moving));

        // never in front: whole after 400 ms, and coming to the front later moves nothing
        var never = Moves(Base + "\nrest\nfront 0\nat 1000\nopening" + At(1399) + At(1400) + "\nat 1500\nfront 1\nmoves");
        Assert.Equal(new[] { 0, 1000, 1000 }, never.Select(x => x.Open));
        Assert.All(never, x => Assert.False(x.Moving));

        Assert.Equal(1000, Moves(Base + "\nrest\nmoves")[0].Open);                                    // opened in front already: no dark
        Assert.Equal(1000, Moves(Base + "\nfront 0\nat 1000\nopening\nrest" + At(1001))[0].Open);     // hidden, or opened again, while it waited
        Assert.Equal(1000, Moves(Base + "\nrest\nat 1000\nfront 0\nfront 1\nmoves")[0].Open);         // back in front with no opening: no dark
    }

    /// <summary>Another tab, a game's page and the way back from it come in over 180 ms, each at its own place: a page isn't pushed
    /// there from where the last one was.</summary>
    [Fact]
    public void APageComesIn_For180Ms_AtItsOwnPlace()
    {
        foreach (var (script, button) in new[] { (Base, "RB"), (Base + Press("Right"), "A"), (Base + Press("Right", "A"), "B") })
        {
            var m = Moves(script + "\nrest\nmoves\nat 1000" + Press(button) + "\nmoves" + At(1090) + At(1179) + At(1180));
            Assert.Equal(new[] { 1000, 0, 500, 994, 1000 }, m.Select(x => x.Page));
            Assert.Equal(new[] { false, true, true, true }, m.Take(4).Select(x => x.Moving));
        }
        var rows = Base + "\ncols 4" + Times("Down", 2); // the grid's third row: the page is pushed up
        var back = Moves(rows + "\nrest\nmoves\nat 1000" + Press("A") + "\nmoves\nat 2000" + Press("B") + "\nmoves" + At(2180));
        Assert.True(back[0].Y > 100, $"the third row pushes the page: {back[0].Y}");
        Assert.Equal((0, 1000), (back[1].Y, back[1].Scroll));                 // a game's page isn't pushed
        Assert.Equal((back[0].Y, 1000), (back[2].Y, back[2].Scroll));         // and back: the grid where it was, at once
        Assert.Equal(back[0].Y, back[3].Y);
    }

    /// <summary>The glow behind the tabs changes over 300 ms, from the game it was of and from how strong it was: another cover in
    /// focus, another tab (the same game's, weaker), back from a game's page (which has none).</summary>
    [Fact]
    public void TheGlowBehind_ChangesFor300Ms_FromWhatItWas()
    {
        var m = Moves(Base + "\nrest\nmoves\nat 1000" + Press("Right") + "\nmoves" + At(1150) + At(1299) + At(1300));
        Assert.Equal(new[] { 1000, 0, 500, 997, 1000 }, m.Select(x => x.Tint));
        Assert.Equal(new[] { false, true, true, true, false }, m.Select(x => x.Moving)); // at 1299 the glow alone keeps the frames coming
        Assert.Equal((420, "steam:1"), (m[1].Glow, m[1].From));

        var tab = Moves(Base + Press("Right") + "\nrest\nat 1000" + Press("RB") + "\nmoves")[0];
        Assert.Equal((0, 420, "epic:2"), (tab.Tint, tab.Glow, tab.From)); // from the cover's game, strong, to the one to continue, weak
        var games = Moves(Base + Press("RB") + "\nrest\nat 1000" + Press("LB") + "\nmoves")[0];
        Assert.Equal((0, 200, "steam:1"), (games.Tint, games.Glow, games.From)); // and back to the games: the same game's, from the weak one
        var page = Moves(Base + "\nrest\nat 1000" + Press("A") + "\nat 2000" + Press("B") + "\nmoves")[0];
        Assert.Equal((0, 0), (page.Tint, page.Glow)); // out of nothing
        // the focus leaves the first cover for the filters: the game behind is the same one (the one to continue), as strong
        Assert.Equal(1000, Moves(Base + "\nrest\nat 1000" + Press("Up") + "\nmoves")[0].Tint);
    }

    [Fact]
    public void AToastComesIn_For150Ms()
    {
        var m = Moves(Base + "\nrest\nmoves\nat 1000\ntoast\nmoves" + At(1075) + At(1149) + At(1150));
        Assert.Equal(new[] { 1000, 0, 500, 993, 1000 }, m.Select(x => x.Toast));
        Assert.Equal(new[] { false, true, true, true, false }, m.Select(x => x.Moving));
    }

    /// <summary>After Play the scene goes away over 160 ms (the window hides then) and stays gone, owing no frame, until couch mode is
    /// at rest again: hidden, or shown anew.</summary>
    [Fact]
    public void AfterPlay_TheSceneGoesAway_For160Ms()
    {
        var m = Moves(Base + "\nrest\nmoves\nat 1000\nleave\nmoves" + At(1080) + At(1159) + At(1160) + At(9000) + "\nrest\nmoves");
        Assert.Equal(new[] { 0, 0, 500, 994, 1000, 1000, 0 }, m.Select(x => x.Leaving));
        Assert.Equal(new[] { false, true, true, true, false, false, false }, m.Select(x => x.Moving));
        // behind another window, or with the animations off, it owes no frame either way (the window hides at once then)
        Assert.All(new[] { "front 0", "animate 0" }, off => Assert.False(Moves(Base + "\nrest\n" + off + "\nat 1000\nleave\nmoves")[0].Moving));
    }

    [Fact]
    public void BackOnTheSameCover_FromTheFilters_ItGrowsAgain()
    {
        var m = Moves(Base + "\nrest\nat 1000" + Press("Up") + "\nmoves\nat 2000\nmoves" + Press("Down") + "\nmoves" + At(2120));
        Assert.Equal("0", State(Base + Press("Up", "Down"))["gi"]);                // the same cover
        Assert.NotEqual("Grid", State(Base + Press("Up"))["zone"]);                // by way of the filters
        Assert.False(m[1].Moving);
        Assert.Equal((true, 0), (m[2].Moving, m[2].Focus));
        Assert.Equal((false, 1000), (m[3].Moving, m[3].Focus));
    }

    [Fact]
    public void CouchModeOpens_AtRest_WhateverTheClockSays()
    {
        var m = Moves(Base + "\nat 100\nrest\nmoves" + At(101));
        Assert.All(m, x => Assert.Equal((false, 1000, 1000), (x.Moving, x.Scroll, x.Focus)));
    }

    [Fact]
    public void ThePagesPush_Takes220Ms_FastFirst_AndASecondOneStartsFromWhereThePageIs()
    {
        var rows = Base + "\ncols 4"; // four rows of four: the second and the third each push the page
        var m = Moves(rows + "\nrest\nmoves\nat 1000" + Press("Down") + "\nmoves" + At(1110) + At(1219) + At(1220));
        int from = m[0].Y, to = m[4].Y;
        Assert.True(to - from > 100, $"the second row pushes the page: {from} to {to}");
        Assert.Equal((true, 0, from), (m[1].Moving, m[1].Scroll, m[1].Y));
        Assert.Equal((true, 500), (m[2].Moving, m[2].Scroll));
        Assert.InRange(m[2].Y - (from + (to - from) * 0.875), -1, 1); // half the time, seven eighths of the way
        Assert.Equal((995, 1000), (m[3].Scroll, m[4].Scroll));

        // pushed again in the middle of the first push: no jump, and 220 ms from then
        var again = Moves(rows + "\nrest\nat 1000" + Press("Down") + At(1110) + Press("Down") + "\nmoves" + At(1329) + At(1330));
        Assert.InRange(again[1].Y - again[0].Y, -1, 1);
        Assert.Equal((true, 0), (again[1].Moving, again[1].Scroll));
        Assert.Equal((995, 1000), (again[2].Scroll, again[3].Scroll));
        Assert.True(again[3].Y - to > 100, $"the third row's place: {again[3].Y}");

        // The captures' third row pushes their page the same way, and there nothing else moves that long (the glow behind stays, the
        // mark's move ends at 120 ms): the push alone keeps the frames coming, to its last millisecond.
        var captures = Moves(OnCaptures + Press("Down") + "\nrest\nmoves\nat 1000" + Press("Down") + "\nmoves" + At(1219) + At(1220));
        Assert.True(captures[3].Y - captures[0].Y > 100, $"the third row pushes the captures: {captures[0].Y} to {captures[3].Y}");
        Assert.Equal(new[] { false, true, true, false }, captures.Select(x => x.Moving));
    }

    [Theory]
    [InlineData("animate 0")] // KOS's animations switch is off
    [InlineData("front 0")]   // behind a game: no frame of a move is drawn there
    public void WithAnimationsOff_OrBehindAnotherWindow_NothingMoves(string off)
    {
        var moving = Moves(Base + "\nrest\nat 1000" + Press("Down") + At(1220));
        var m = Moves(Base + "\nrest\n" + off + "\nat 1000" + Press("Down") + "\nmoves" + At(1050));
        Assert.Equal(2, m.Count);
        Assert.All(m, x => Assert.Equal((false, 1000, 1000, moving[0].Y), (x.Moving, x.Scroll, x.Focus, x.Y))); // there at once
        // nor does another tab come in, the glow behind change, a notice or a toast come in: each is at its end at once
        var rest = Moves(Playing + "\nrest\n" + off + "\nat 1000" + Press("RB") + "\nfeed note\tstuck\ntoast\nmoves")[0];
        Assert.Equal(new Move(false, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 0, 0, rest.Glow, rest.From), rest);
    }

    [Fact]
    public void AChangeThatMovesNothing_OwesNoFrame()
    {
        var m = Moves(Base + "\nrest\nat 1000\nfeed gamemode\t0\nmoves");
        Assert.Equal((false, 1000, 1000), (m[0].Moving, m[0].Scroll, m[0].Focus));
    }

    // ---- the moves as drawn: a scene part of the way through one ("scene <move> <thousandths>" in the script) ----

    /// How many pixels inside the rectangle differ between two pictures.
    static int Unlike(Picture a, Picture b, float left, float top, float right, float bottom) => a.Count(left, top, right, bottom, (x, y) => a.Color(x, y) != b.Color(x, y));

    /// The first row, from `top` down, where a picture is lighter than another by that much somewhere between two columns; -1 when
    /// there is none above `bottom`.
    static int FirstLighterRow(Picture p, Picture than, float left, float right, float top, float bottom, int by)
    {
        for (var y = (int)top; y < bottom; y++)
            if (p.Count(left, y, right, y + 1, (x, row) => p.Light(x, row) - than.Light(x, row) >= by) > 0) return y;
        return -1;
    }

    /// <summary>The mark of what is in focus is drawn as far as its move has come: at the move's start there is none (each box is as
    /// in the scene where it hasn't the focus), for every kind of thing that takes the focus. What a notice covers keeps its mark.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void AtItsMovesStart_TheFocusMarkIsntDrawnYet(int width, int height)
    {
        var m = 6 * height / 1080f; // around a box: past its border, and the ring outside it
        const string plain = "\nscene tint 0", start = plain + "\nscene focus 0"; // no glow behind: it is another game's from one cover to the next
        var controls = Base + Press("RB");
        var stuck = Playing + "\nfeed note\tstuck";
        var pairs = new (string One, string Other)[]
        {
            (Base, Base + Press("Right")),                                                // two covers
            (Base + Press("Up"), Base + Press("Up", "Right", "Right")),                   // the chosen filter and another
            (Playing, Playing + Press("Right")),                                          // the hero's buttons
            (Base + Press("Right", "A"), Base + Press("Right", "A", "Right")),            // a game's page
            (controls, controls + Press("Down")),                                         // two rows
            (controls + To("Sleep"), controls + To("Sleep") + Press("Right")),  // two tiles
            (stuck, stuck + Press("Right")),                                              // a notice's buttons
            (OnCaptures, OnCaptures + Press("Right")),                                    // two captures
        };
        static Box InFocus(List<Box> boxes) => Assert.Single(boxes, x => x.Focus && x.Part != Tab && (x.Part == NoticeButton || !boxes.Any(n => n.Part == NoticeButton)));
        int Around(Picture a, Picture b, Box box) => Unlike(a, b, box.Left - m, box.Top - m, box.Right + m, box.Bottom + m);
        foreach (var (one, other) in pairs)
        {
            var (a, b, whole) = (Shot(one + start, width, height), Shot(other + start, width, height), Shot(one + plain, width, height));
            Box mine = InFocus(a.Boxes), theirs = InFocus(b.Boxes);
            Assert.NotEqual((mine.Part, mine.Index), (theirs.Part, theirs.Index));
            Assert.Equal((0, 0), (Around(a.Picture, b.Picture, mine), Around(a.Picture, b.Picture, theirs)));
            Assert.True(Around(whole.Picture, a.Picture, mine) > 0, $"part {mine.Part} number {mine.Index} has no mark at its move's end");
        }
        // under a notice, the hero's button in focus keeps its mark while the notice's own button gets its
        var (covered, coveredWhole) = (Shot(stuck + start, width, height), Shot(stuck + plain, width, height));
        Assert.Equal(0, Around(covered.Picture, coveredWhole.Picture, Assert.Single(coveredWhole.Boxes, x => x.Part == HeroButton && x.Focus)));
    }

    /// <summary>Half-way through the move a control's mark is half there: its surface is between its two looks.</summary>
    [Fact]
    public void HalfWayThroughItsMove_AControlsMarkIsHalfThere()
    {
        var controls = Base + Press("RB");
        foreach (var script in new[] { controls, controls + To("Sleep") }) // a row, and a tile
        {
            var (none, half, whole) = (Shot(script + "\nscene focus 0", 1920, 1080), Shot(script + "\nscene focus 500", 1920, 1080), Shot(script, 1920, 1080));
            var box = Assert.Single(whole.Boxes, b => b.Focus && b.Part == Control);
            int x = (int)box.Left + 8, y = (int)(box.Top + box.Bottom) / 2; // its surface, clear of the border and of what is written on it
            int from = none.Picture.Light(x, y), to = whole.Picture.Light(x, y);
            Assert.True(to - from >= 8, $"the focus makes the surface lighter: {from} to {to}");
            Near((from + to) / 2f, half.Picture.Light(x, y), 1.5f, "the surface half-way");
        }
        // a cover: half grown (3.5% bigger about its middle, of the 7%), inside a ring half as strong
        const string plain = "\nscene tint 0"; // no glow behind
        var (flat, part, grown) = (Shot(Base + plain + "\nscene focus 0", 1920, 1080).Picture, Shot(Base + plain + "\nscene focus 500", 1920, 1080).Picture, Shot(Base + plain, 1920, 1080));
        var cover = Assert.Single(grown.Boxes, b => b.Focus && b.Part == Cover);
        int Edge(Picture p, int by) => FirstLighterRow(p, flat, cover.Left + 80, cover.Left + 120, cover.Top - 30, cover.Top + 30, by); // the ring's top
        Near(cover.Top - (0.035f * 297 + 4 * 1.07f), Edge(grown.Picture, 60), 1.6f, "the top of the ring around the cover, grown");
        Near(cover.Top - (0.0175f * 297 + 4 * 1.035f), Edge(part, 30), 1.6f, "the top of the ring around the cover, half grown");
        var (cx, cy) = ((int)cover.Left + 100, Edge(part, 30) + 2); // inside the ring's four units
        Near((flat.Light(cx, cy) + 0xF2) / 2f, part.Light(cx, cy), 14, "the ring half-way");
    }

    /// <summary>A page coming in is drawn fainter and lower than its place, fast first (a fifth of the time in, 18 x 0.8^3 = 9.2 units
    /// are left to go), under a top bar that stays as it is. What the mouse can press is marked where it will be.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void APageComingIn_IsFainterAndLower_UnderTheTopBarThatStays(int width, int height)
    {
        var k = height / 1080f;
        var (none, fifth, half, whole) = (Shot(Base + "\nscene page 0", width, height), Shot(Base + "\nscene page 200", width, height),
            Shot(Base + "\nscene page 500", width, height), Shot(Base, width, height));
        Assert.Equal(whole.Boxes, fifth.Boxes);
        Assert.Equal(0, Unlike(none.Picture, whole.Picture, 0, 0, width, 100 * k)); // the top bar
        int Ink(Picture p) => p.Count(0, 108 * k, width, 980 * k, (x, y) => p.Light(x, y) >= LightInk);
        Assert.Equal(0, Ink(none.Picture)); // at the start nothing of the page is drawn
        Assert.True(Ink(whole.Picture) > 500);
        // the chosen filter is a light box: its top edge, down a few columns clear of its text
        var filter = Assert.Single(whole.Boxes, b => b.Part == Filter && b.Index == 0);
        int Top(Picture p, int by) => FirstLighterRow(p, none.Picture, filter.Left + 6 * k, filter.Left + 16 * k, filter.Top - 8 * k, filter.Bottom + 30 * k, by);
        Near(Top(whole.Picture, 60) + 18 * 0.512f * k, Top(fifth.Picture, 12), 1.6f, "the page a fifth of the way in");
        // the cover in focus, drawn bigger about its own middle, comes with the page: the top edge of the ring around it
        var cover = Assert.Single(whole.Boxes, b => b.Part == Cover && b.Focus);
        int Ring(Picture p, int by) => FirstLighterRow(p, none.Picture, cover.Right - 60 * k, cover.Right - 40 * k, filter.Bottom + 11 * k, cover.Top + 30 * k, by);
        Assert.InRange(Ring(whole.Picture, 60), filter.Bottom + 12 * k, cover.Top - 8 * k);
        Near(Ring(whole.Picture, 60) + 18 * 0.512f * k, Ring(fifth.Picture, 12), 1.6f, "the cover in focus a fifth of the way in");
        int x = (int)(filter.Left + 11 * k), y = (int)((filter.Top + filter.Bottom) / 2);
        Near((none.Picture.Light(x, y) + whole.Picture.Light(x, y)) / 2f, half.Picture.Light(x, y), 3, "the page half-way in");
    }

    /// <summary>A notice coming in rises to its place and a toast comes down to its own, both fainter on the way and fast first (a
    /// fifth of the time in, 0.8^3 of the way is left: of 24 units for the notice, of 12 for the toast).</summary>
    [Fact]
    public void ANoticeComingIn_RisesToItsPlace_AndAToastComesDownToIts()
    {
        const int width = 1920, height = 1080;
        var stuck = Playing + "\nfeed note\tstuck" + Press("Right"); // the focus on "Force": "Wait", the light button, has no ring around it
        var (none, fifth, whole) = (Shot(stuck + "\nscene note 0", width, height), Shot(stuck + "\nscene note 200", width, height), Shot(stuck, width, height));
        Assert.Equal(whole.Boxes, fifth.Boxes);
        var wait = Assert.Single(whole.Boxes, b => b.Part == NoticeButton && b.Index == 0);
        // at the start nothing of the notice is drawn: where its card will be, the picture is the one with no notice
        var under = Shot(Playing, width, height).Picture;
        Assert.Equal(0, Unlike(none.Picture, under, 510, wait.Top - 150, 1410, wait.Bottom + 25));
        Assert.True(Unlike(whole.Picture, under, 510, wait.Top - 150, 1410, wait.Bottom + 25) > 100_000);
        int Top(Picture p, int by) => FirstLighterRow(p, none.Picture, wait.Left + 6, wait.Left + 16, wait.Top - 8, wait.Bottom + 40, by);
        Near(Top(whole.Picture, 60) + 24 * 0.512f, Top(fifth.Picture, 12), 1.6f, "the notice a fifth of the way in");

        const string said = "Saved to the captures.";
        var (bare, start, part, shown) = (Shot(Base, width, height), Shot(Base + "\nscene toast 0", width, height, said),
            Shot(Base + "\nscene toast 200", width, height, said), Shot(Base, width, height, said));
        Assert.Equal(0, Unlike(start.Picture, bare.Picture, 0, 0, width, height)); // at its start nothing of the toast is drawn
        int Text(Picture p, int by) => FirstLighterRow(p, bare.Picture, width / 2f - 60, width / 2f + 60, 100, 220, by); // its text's top
        Assert.InRange(Text(shown.Picture, 100), 121, 200);
        Near(Text(shown.Picture, 100) - 12 * 0.512f, Text(part.Picture, 20), 1.6f, "the toast a fifth of the way in");
    }

    /// <summary>While the glow behind changes, the one it was goes as the new one comes: at the start it is all the old game's, and
    /// half-way each has half its strength, the new one over the old one.</summary>
    [Fact]
    public void TheGlowBehind_AsItChanges_IsTheOldOneGoingUnderTheNewOneComing()
    {
        const int width = 1920, height = 1080;
        const string from = "\nscene from 420 steam:1";
        var second = Base + Press("Right");
        var (was, now, start, half) = (Shot(Base, width, height).Picture, Shot(second, width, height).Picture,
            Shot(second + "\nscene tint 0" + from, width, height).Picture, Shot(second + "\nscene tint 500" + from, width, height).Picture);
        const float top = 106, bottom = 128; // a strip between the top bar and the page: nothing but the glow
        Assert.True(Unlike(was, now, 0, top, width, bottom) > 5000, "the two games' glows should differ");
        Assert.Equal(0, Unlike(start, was, 0, top, width, bottom));
        // Half-way, over the dark (10, 10, 11): the old one at 0.21 under the new one at 0.21, each 0.42 when alone. So the old one's
        // light counts 0.21 x 0.79 / 0.42 and the new one's 0.21 / 0.42.
        static double Mixed(int a, int b, int dark) => dark + 0.395 * (a - dark) + 0.5 * (b - dark);
        Assert.Equal(0, half.Count(0, top, width, bottom, (x, y) =>
        {
            var (a, b, h) = (was.Color(x, y), now.Color(x, y), half.Color(x, y));
            return Math.Abs(h.R - Mixed(a.R, b.R, 10)) > 4 || Math.Abs(h.G - Mixed(a.G, b.G, 10)) > 4 || Math.Abs(h.B - Mixed(a.B, b.B, 11)) > 4;
        }));
        Assert.True(Unlike(half, was, 0, top, width, bottom) > 5000 && Unlike(half, now, 0, top, width, bottom) > 5000, "half-way it is neither one");
    }

    /// <summary>Couch mode opening comes out of the dark, and after Play the scene goes into it while coming a little closer (4% bigger
    /// at the end, about the screen's middle). What the mouse can press stays marked where it is.</summary>
    [Fact]
    public void OpeningComesOutOfTheDark_AndAfterPlayTheSceneGoesIntoIt_ComingCloser()
    {
        const int width = 1920, height = 1080;
        var whole = Shot(Base, width, height);
        var black = Shot(Base + "\nscene open 0", width, height).Picture;
        static int Lit(Picture p) => p.Count(0, 0, width, height, (x, y) => p.Color(x, y) != (0x0A, 0x0A, 0x0B));
        Assert.Equal((0, 0), (Lit(black), Lit(Shot(Base + "\nscene leaving 1000", width, height).Picture)));
        Assert.True(Lit(whole.Picture) > 100_000);
        // half-way out of the dark: every pixel half-way to its color
        var half = Shot(Base + "\nscene open 500", width, height).Picture;
        Assert.Equal(0, half.Count(0, 0, width, height, (x, y) =>
        {
            var (w, h) = (whole.Picture.Color(x, y), half.Color(x, y));
            return Math.Abs(h.R - (0x0A + w.R) / 2.0) > 1.5 || Math.Abs(h.G - (0x0A + w.G) / 2.0) > 1.5 || Math.Abs(h.B - (0x0B + w.B) / 2.0) > 1.5;
        }));
        // half-way gone after Play: half as light, and 2% bigger about the middle: the top bar's first letters are higher up
        var leaving = Shot(Base + "\nscene leaving 500", width, height);
        Assert.Equal(whole.Boxes, leaving.Boxes);
        int Top(Picture p, int by) => FirstLighterRow(p, black, 72, 150, 0, 100, by);
        var at = Top(whole.Picture, 100);
        Assert.InRange(at, 30, 70);
        Near(540 + (at - 540) * 1.02f, Top(leaving.Picture, 50), 1.6f, "the scene half-way gone");
    }

    // ---- the layout, at three screen sizes ----

    [Theory]
    [InlineData(3840, 2160, 8)]  // a 4K TV
    [InlineData(1920, 1080, 8)]  // the preview's size
    [InlineData(1280, 800, 7)]   // a laptop's 800p: a narrower shape, a column fewer
    [InlineData(1280, 720, 8)]
    [InlineData(2560, 1080, 10)] // a wide monitor: more columns, never bigger covers
    [InlineData(3440, 1440, 10)]
    [InlineData(1024, 768, 5)]
    [InlineData(200, 1080, 1)]   // never none
    [InlineData(0, 0, 8)]
    public void TheGridsColumns_FollowTheScreensShape(int width, int height, int columns) => Assert.Equal(columns, KosCouchColumns(width, height));

    // ---- the captures tab ----

    static string CaptureLine(char kind, int seconds, string path) => $"\nfeed capture\t{kind}\t{seconds}\t{path}";
    static string Clip(string at, int seconds) => CaptureLine('c', seconds, @"C:\Clips\KOS Replay " + at + ".mp4");
    static string Screenshot(string at) => CaptureLine('s', -1, @"C:\Shots\Screenshot " + at + ".png");

    /// Ten captures as the engine lists them, the newest first: clips with their lengths, and screenshots.
    static readonly string TenCaptures = "\nfeed captures-begin" + Clip("2026-12-18 21-03-08", 30) + Screenshot("2026-12-18 21-03-07") + Clip("2026-12-18 20-00-00", 754)
        + Screenshot("2026-12-18 19-00-00 (2)") + Clip("2026-12-17 10-00-00", 3723) + Clip("2026-12-16 10-00-00", -1) + Screenshot("2026-12-15 10-00-00")
        + Clip("2026-12-14 10-00-00", 5) + Screenshot("2026-12-13 10-00-00") + Clip("2026-12-12 10-00-00", 60) + "\nfeed captures-end";
    /// The Captures tab open, with those ten.
    static readonly string OnCaptures = Base + Press("RB", "RB") + TenCaptures;

    [Fact]
    public void TheShoulderButtons_GoRoundTheThreeTabs()
    {
        Assert.Equal("Controls", At(Base + Press("RB"), "screen"));
        Assert.Equal("Captures", At(Base + Press("RB", "RB"), "screen"));
        Assert.Equal("Games", At(Base + Press("RB", "RB", "RB"), "screen"));
        Assert.Equal("Captures", At(Base + Press("LB"), "screen"));
        Assert.Equal("Controls", At(Base + Press("LB", "LB"), "screen"));
        Assert.Equal("Games", At(Base + Press("LB", "LB", "LB"), "screen"));
        // Opening the tab asks the engine for the list, every time; no other tab asks for anything.
        Assert.Equal("press do=Captures verb=captures", Last(Base + Press("RB", "RB")));
        Assert.Equal("press do=Captures verb=captures", Last(Base + Press("LB")));
        Assert.Equal("press do=None verb=", Last(Base + Press("RB")));
        Assert.Equal("press do=None verb=", Last(Base + Press("LB", "RB")));
        Assert.Equal("Games Grid", At(OnCaptures + Press("B"), "screen zone"));
        Assert.Equal("press do=Exit verb=", Last(OnCaptures + Press("Logo")));
        Assert.Equal("press do=Back verb=back", Last(Playing + Press("RB", "RB", "Logo")));
    }

    [Fact]
    public void AClickOnATab_OpensIt()
    {
        Assert.Equal("press do=Captures verb=captures", Last(Base + "\ntab 2"));
        Assert.Equal("Captures", At(Base + "\ntab 2", "screen"));
        Assert.Equal("Controls 0", At(Base + "\ntab 1", "screen ci"));
        Assert.Equal("Games", At(OnCaptures + "\ntab 0", "screen"));
        Assert.Equal("press do=None verb=", Last(OnCaptures + "\ntab 1"));
        // an open notice takes every press: the tab behind it doesn't change
        Assert.Equal("Games GameBar", At(Playing + "\nfeed note\tgamebar\ntab 2", "screen note"));
        Assert.Equal("press do=None verb=", Last(Playing + "\nfeed note\tgamebar\ntab 2"));
    }

    [Fact]
    public void TheCaptures_AreTheEnginesList_EachWithItsKindAndAClipsLength()
    {
        var s = State(OnCaptures);
        var captures = s["captures"].Split(',');
        Assert.Equal(10, captures.Length);
        Assert.Equal("KOS Replay 2026-12-18 21-03-08.mp4|c|0:30", captures[0]);
        Assert.Equal("Screenshot 2026-12-18 21-03-07.png|s|", captures[1]);
        Assert.Equal("KOS Replay 2026-12-18 20-00-00.mp4|c|12:34", captures[2]);
        Assert.Equal("Screenshot 2026-12-18 19-00-00 (2).png|s|", captures[3]);
        Assert.Equal("KOS Replay 2026-12-17 10-00-00.mp4|c|1:02:03", captures[4]);
        Assert.Equal("KOS Replay 2026-12-16 10-00-00.mp4|c|", captures[5]); // a clip whose length couldn't be read shows none
        Assert.Equal("KOS Replay 2026-12-14 10-00-00.mp4|c|0:05", captures[7]);
        Assert.Equal("KOS Replay 2026-12-12 10-00-00.mp4|c|1:00", captures[9]);
        Assert.Equal(("0", "A:Open,B:Back,X:Open in an app,|:,Tabs:Tabs,Logo:Close couch mode"), (s["ki"], s["hints"]));
        // Before the tab was ever opened there is none; a list replaces the one before it whole, and only when it ends.
        Assert.Equal("", At(Base, "captures"));
        Assert.Equal(10, At(OnCaptures + "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9), "captures").Split(',').Length);
        Assert.Equal("KOS Replay 2026-12-19 10-00-00.mp4|c|0:09", At(OnCaptures + "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9) + "\nfeed captures-end", "captures"));
        Assert.Equal("", At(OnCaptures + "\nfeed captures-begin\nfeed captures-end", "captures"));
        // a list that never ended leaves nothing in the next one
        Assert.Equal("KOS Replay 2026-12-20 10-00-00.mp4|c|0:07", At(OnCaptures + "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9)
            + "\nfeed captures-begin" + Clip("2026-12-20 10-00-00", 7) + "\nfeed captures-end", "captures"));
        // the focus stays inside a list that shrank
        Assert.Equal("0", At(OnCaptures + Times("Right", 9) + "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9) + "\nfeed captures-end", "ki"));
    }

    [Fact]
    public void ACaptureLineThatDoesntFit_IsLeftOut()
    {
        string List(string lines) => At(Base + "\nfeed captures-begin" + lines + Screenshot("2026-12-13 10-00-00") + "\nfeed captures-end", "captures");
        const string good = "Screenshot 2026-12-13 10-00-00.png|s|";
        Assert.Equal(good, List(""));
        foreach (var line in new[] { "capture\tx\t5\tC:\\a.mp4", "capture\tc\t-2\tC:\\a.mp4", "capture\tc\t360000\tC:\\a.mp4", "capture\tc\tlong\tC:\\a.mp4", "capture\tc\t5\t",
                     "capture\tc\t5", "capture\tc\t5\tC:\\a.mp4\textra", "capture\tC\t5\tC:\\a.mp4", "capture" })
            Assert.Equal(good, List("\nfeed " + line));
        Assert.Equal("a.mp4|c|99:59:59," + good, List("\nfeed capture\tc\t359999\tC:\\a.mp4")); // the longest length shown
        // no more than two hundred are kept
        var many = string.Concat(Enumerable.Range(0, 205).Select(i => CaptureLine('s', -1, $@"C:\Shots\{i}.png")));
        var kept = At(Base + "\nfeed captures-begin" + many + "\nfeed captures-end", "captures").Split(',');
        Assert.Equal((200, "0.png|s|", "199.png|s|"), (kept.Length, kept[0], kept[^1]));
    }

    [Fact]
    public void TheCapturesGrid_GoesThroughEveryCapture_AndByRows()
    {
        // four a row on the preview's screen: 0 1 2 3 / 4 5 6 7 / 8 9
        Assert.Equal("1", At(OnCaptures + Press("Right"), "ki"));
        Assert.Equal("4", At(OnCaptures + Times("Right", 4), "ki"));                // past a row's end: on to the next row
        Assert.Equal("3", At(OnCaptures + Times("Right", 4) + Press("Left"), "ki")); // and back to the row above's end
        Assert.Equal("0", At(OnCaptures + Press("Left"), "ki"));
        Assert.Equal("9", At(OnCaptures + Times("Right", 12), "ki"));               // the last one
        Assert.Equal("5", At(OnCaptures + Press("Right", "Down"), "ki"));
        Assert.Equal("9", At(OnCaptures + Press("Right", "Down", "Down"), "ki"));
        Assert.Equal("9", At(OnCaptures + Times("Right", 3) + Press("Down", "Down"), "ki")); // none right below: the last one
        Assert.Equal("9", At(OnCaptures + Times("Down", 5), "ki"));
        Assert.Equal("1", At(OnCaptures + Press("Right", "Down", "Up"), "ki"));
        Assert.Equal("0", At(OnCaptures + Times("Right", 2) + Press("Up"), "ki"));  // from the first row up goes to the first one
        Assert.Equal("5", At(OnCaptures + Times("Right", 9) + Press("Up"), "ki"));
        // the rows are the screen's: three a row
        Assert.Equal("3", At(Base + "\ncapturecols 3" + Press("RB", "RB") + TenCaptures + Press("Down"), "ki"));
        Assert.Equal("0", At(Base + "\ncapturecols 0" + Press("RB", "RB") + TenCaptures + Press("Up"), "ki")); // never none a row
        // coming back to the tab starts at its first capture
        Assert.Equal("0", At(OnCaptures + Times("Right", 5) + Press("RB", "LB"), "ki"));
    }

    /// <summary>X has the engine open the capture in its own app (it was A before the viewer: A now shows it here).</summary>
    [Fact]
    public void X_OpensTheCaptureInFocusInItsApp_ByItsFileName()
    {
        Assert.Equal("press do=OpenCapture KOS Replay 2026-12-18 21-03-08.mp4 verb=capture\tKOS Replay 2026-12-18 21-03-08.mp4", Last(OnCaptures + Press("X")));
        Assert.Equal("press do=OpenCapture Screenshot 2026-12-18 19-00-00 (2).png verb=capture\tScreenshot 2026-12-18 19-00-00 (2).png", Last(OnCaptures + Times("Right", 3) + Press("X")));
        Assert.Equal("Captures 3", At(OnCaptures + Times("Right", 3) + Press("X"), "screen ki")); // couch mode stays as it was behind what opens
        // never a path: only the name goes back to the engine, which looks it up in the list it sent
        Assert.DoesNotContain(@"C:\", Last(OnCaptures + Press("X")));
        Assert.Equal("press do=None verb=", Last(Base + Press("RB", "RB", "X")));    // nothing listed: nothing to open
        Assert.Equal("press do=None verb=", Last(Base + Press("RB", "RB", "A")));
        Assert.Equal("press do=None verb=", Last(OnCaptures + Press("Y")));
        Assert.Equal("feed changed=1 show=0 hide=0 quit=0 do=None verb= toast=That one couldn't be opened.", Last(OnCaptures + "\nfeed done\tcapture-failed"));
        Assert.Equal("feed changed=1 show=0 hide=0 quit=0 do=None verb= toast=N\u00E3o foi poss\u00EDvel abrir esse.", Last(OnCaptures + "\npt\nfeed done\tcapture-failed"));
    }

    // ---- the viewer ----

    /// The viewer open on the ten's first capture (a clip of 30 s), and on their second (a screenshot).
    static readonly string ViewingClip = OnCaptures + Press("A"), ViewingShot = OnCaptures + Press("Right", "A");

    [Fact]
    public void A_ShowsTheCaptureInFocusHere_AndAsksTheEngineNothing()
    {
        Assert.Equal("press do=None verb=", Last(ViewingClip));
        Assert.Equal("Viewer 0 KOS Replay 2026-12-18 21-03-08.mp4", At(ViewingClip, "screen ki viewing"));
        Assert.Equal("Viewer 3 Screenshot 2026-12-18 19-00-00 (2).png", At(OnCaptures + Times("Right", 3) + Press("A"), "screen ki viewing"));
        Assert.Equal("Captures", At(Base + Press("RB", "RB", "A"), "screen")); // nothing listed: nothing to show
        // B goes back to the tab, on the capture that was shown; the tab's push is kept under the viewer
        Assert.Equal("Captures 3 ", At(OnCaptures + Times("Right", 3) + Press("A", "B"), "screen ki viewing"));
        Assert.Equal("262", At(OnCaptures + Press("Down", "Down", "A"), "scroll"));
        // X opens it in its own app from here too, by its name alone, and the viewer stays behind what opens
        Assert.Equal("press do=OpenCapture Screenshot 2026-12-18 21-03-07.png verb=capture\tScreenshot 2026-12-18 21-03-07.png", Last(ViewingShot + Press("X")));
        Assert.Equal("Viewer", At(ViewingShot + Press("X"), "screen"));
        // the logo button leaves couch mode, or goes back to the game, as everywhere
        Assert.Equal("press do=Exit verb=", Last(ViewingShot + Press("Logo")));
        Assert.Equal("press do=Back verb=back", Last(Playing + Press("RB", "RB") + TenCaptures + Press("A", "Logo")));
        // couch mode opened again starts on the games, never in the viewer
        Assert.Equal("Games", At(ViewingShot + "\nfeed show\ttap", "screen"));
    }

    [Fact]
    public void InTheViewer_TheShoulderButtonsGoToTheCaptureBeforeAndAfter_AndSoDoLeftAndRightOnAScreenshot()
    {
        Assert.Equal("Viewer 2 KOS Replay 2026-12-18 20-00-00.mp4", At(ViewingShot + Press("RB"), "screen ki viewing"));
        Assert.Equal("Viewer 0 KOS Replay 2026-12-18 21-03-08.mp4", At(ViewingShot + Press("LB"), "screen ki viewing"));
        Assert.Equal("2", At(ViewingShot + Press("Right"), "ki"));
        Assert.Equal("0", At(ViewingShot + Press("Left"), "ki"));
        // at the list's ends it stays; the shoulder buttons are the viewer's here, so no tab is turned and no list is asked for
        Assert.Equal("Viewer 0", At(ViewingClip + Press("LB"), "screen ki"));
        Assert.Equal("Viewer 9", At(OnCaptures + Times("Right", 9) + Press("A", "RB"), "screen ki"));
        Assert.Equal("press do=None verb=", Last(ViewingClip + Press("LB")));
        Assert.Equal("press do=None verb=", Last(ViewingShot + Press("RB")));
        // up, down and Y do nothing, and neither does A on a screenshot
        foreach (var button in new[] { "Up", "Down", "Y", "A" })
        {
            Assert.Equal("press do=None verb=", Last(ViewingShot + Press(button)));
            Assert.Equal("Viewer 1", At(ViewingShot + Press(button), "screen ki"));
        }
    }

    [Fact]
    public void OnAClip_APlaysOrPauses_AndLeftAndRightGoTenSeconds_AllWithoutTheEngine()
    {
        Assert.Equal("press do=ClipPlay verb=", Last(ViewingClip + Press("A")));
        Assert.Equal("press do=ClipSeek -10 verb=", Last(ViewingClip + Press("Left")));
        Assert.Equal("press do=ClipSeek 10 verb=", Last(ViewingClip + Press("Right")));
        Assert.Equal("Viewer 0", At(ViewingClip + Press("A", "Left", "Right"), "screen ki")); // the clip stays the one shown
        // none of the three sounds: nothing of the menu's goes over the clip's own sound (the press that opened the clip did sound)
        Assert.Equal(("Select", "None", "None", "None"),
            (At(ViewingClip, "cue"), At(ViewingClip + Press("A"), "cue"), At(ViewingClip + Press("Left"), "cue"), At(ViewingClip + Press("Right"), "cue")));
        // what the window said of one clip is forgotten with it: the next starts as one that plays
        Assert.StartsWith("A:Play,", At(ViewingClip + "\nclip 12 30 1 0", "hints"));
        Assert.StartsWith("A:Pause,", At(ViewingClip + "\nclip 12 30 1 0" + Press("RB", "RB"), "hints"));
    }

    [Fact]
    public void TheHints_SayWhatTheCapturesTabAndTheViewerTake()
    {
        // the tab: A opens here, X in an app; with nothing listed neither is offered
        Assert.Equal("A:Open,B:Back,X:Open in an app,|:,Tabs:Tabs,Logo:Close couch mode", At(OnCaptures, "hints"));
        Assert.Equal("B:Back,|:,Tabs:Tabs,Logo:Close couch mode", At(Base + Press("RB", "RB"), "hints"));
        // the viewer: the shoulder buttons are "previous or next"; A is a clip's alone, by what it would do now
        Assert.Equal("B:Back,X:Open in an app,|:,Tabs:Previous or next,Logo:Close couch mode", At(ViewingShot, "hints"));
        Assert.Equal("A:Pause,B:Back,X:Open in an app,|:,Tabs:Previous or next,Logo:Close couch mode", At(ViewingClip, "hints"));
        Assert.StartsWith("A:Play,", At(ViewingClip + "\nclip 30 30 1 0", "hints")); // paused, or at its end
        Assert.StartsWith("B:Back,", At(ViewingClip + "\nclip 0 0 0 1", "hints"));   // it can't be played here: nothing for A
        Assert.Equal("A:Reproduzir,B:Voltar,X:Abrir em um app,|:,Tabs:Anterior ou pr\u00F3ximo,Logo:Fechar o modo sof\u00E1", At(ViewingClip + "\nclip 5 30 1 0\npt", "hints"));
    }

    [Fact]
    public void AListThatArrives_KeepsTheViewerOnItsCapture_AndClosesItWhenTheFileIsGone()
    {
        // a newer clip arrives above the ten: the screenshot shown is now the third, and still the one shown
        var newer = "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9) + TenCaptures.Replace("\nfeed captures-begin", "");
        Assert.Equal("Viewer 2 Screenshot 2026-12-18 21-03-07.png", At(ViewingShot + newer, "screen ki viewing"));
        // its file left the list: back to the tab
        Assert.Equal("Captures 0 ", At(ViewingShot + "\nfeed captures-begin" + Clip("2026-12-19 10-00-00", 9) + "\nfeed captures-end", "screen ki viewing"));
        Assert.Equal("Captures", At(ViewingShot + "\nfeed captures-begin\nfeed captures-end", "screen"));
    }

    [Fact]
    public void OverAClip_ItsOwnPressesAreSilent_AndTheOthersSoundAsElsewhere()
    {
        Assert.Equal("Select", At(ViewingClip, "cue")); // A opened the viewer
        foreach (var button in new[] { "A", "Left", "Right" }) Assert.Equal("None", At(ViewingClip + Press(button), "cue")); // the clip's own sound answers
        Assert.Equal("Move", At(ViewingShot + Press("Right"), "cue")); // another capture
        Assert.Equal("Move", At(ViewingShot + Press("RB"), "cue"));
        Assert.Equal("Deny", At(ViewingClip + Press("LB"), "cue"));    // none before the first
        Assert.Equal("Deny", At(ViewingShot + Press("A"), "cue"));     // a screenshot has nothing to play
        Assert.Equal("Back", At(ViewingShot + Press("B"), "cue"));
        Assert.Equal("Select", At(ViewingShot + Press("X"), "cue"));
        Assert.Equal("Close", At(ViewingShot + Press("Logo"), "cue"));
    }

    [Fact]
    public void TheCapturesPage_ScrollsByRows_KeepingTheRowAboveTheFocus()
    {
        Assert.Equal("0", At(OnCaptures, "scroll"));
        Assert.Equal("0", At(OnCaptures + Press("Down"), "scroll"));          // the second row is on the screen already
        Assert.Equal("262", At(OnCaptures + Press("Down", "Down"), "scroll")); // the third: one row up (a tile's 236 and the gap's 26)
        Assert.Equal("0", At(OnCaptures + Press("Down", "Down", "Up"), "scroll"));
        Assert.Equal("0", At(OnCaptures + Press("Down", "Down", "B"), "scroll")); // the games tab has its own
    }

    [Theory]
    [InlineData(1920, 1080, 4)]  // the preview's four
    [InlineData(3840, 2160, 4)]
    [InlineData(1280, 800, 4)]
    [InlineData(1280, 720, 4)]
    [InlineData(2560, 1080, 6)]  // a wide monitor: more a row, never wider tiles than the preview's
    [InlineData(3440, 1440, 6)]
    [InlineData(1024, 768, 3)]
    [InlineData(200, 1080, 1)]   // never none
    [InlineData(0, 0, 4)]
    public void TheCapturesARow_FollowTheScreensShape(int width, int height, int columns) => Assert.Equal(columns, KosCouchCaptureColumns(width, height));

    readonly record struct Box(int Part, int Index, float Left, float Top, float Right, float Bottom, bool Focus);
    const int Tab = 0, HeroButton = 1, Filter = 2, Cover = 3, PageButton = 4, Control = 5, NoticeButton = 6, CaptureTile = 7;

    /// Draws the scene the script leaves to a PNG of that size; returns the boxes of what can be pressed, in pixels.
    static List<Box> Draw(string script, int width, int height) => Shot(script, width, height).Boxes;

    /// The same, with the picture that was drawn (and a toast over it, when one is given). bare: a scene with nothing to press
    /// (the viewer), which must then have no box at all.
    static (List<Box> Boxes, Picture Picture) Shot(string script, int width, int height, string? toast = null, bool bare = false)
    {
        var png = Path.Combine(Path.GetTempPath(), $"kos-couch-test-{Guid.NewGuid():N}.png");
        try
        {
            var boxes = new char[1 << 16];
            var length = KosCouchRender(script, width, height, png, "21:47", Now, -180, toast, boxes, boxes.Length);
            Assert.True(bare ? length == 0 : length > 0, $"the drawing failed ({length})");
            var file = File.ReadAllBytes(png);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, file[..8]);
            Assert.Equal((width, height), (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20)))); // the picture is the screen's size
            static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            return (new string(boxes, 0, length).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' '))
                .Select(f => new Box(int.Parse(f[0]), int.Parse(f[1]), F(f[2]), F(f[3]), F(f[4]), F(f[5]), f[6] == "1")).ToList(), new Picture(file));
        }
        finally { File.Delete(png); }
    }

    /// A drawn PNG's pixels, read back here: 8 bits a channel with alpha and not interlaced, as the app's encoder writes it.
    sealed class Picture
    {
        readonly byte[] _rgba;
        readonly int _width, _height;

        public Picture(byte[] png)
        {
            (_width, _height) = (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
            Assert.Equal((8, 6, 0), (png[24], png[25], png[28])); // depth, red green blue alpha, no interlace
            using var packed = new MemoryStream();
            for (var at = 8; at < png.Length;)
            {
                var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
                if (png.AsSpan(at + 4, 4).SequenceEqual("IDAT"u8)) packed.Write(png, at + 8, length);
                at += 12 + length;
            }
            packed.Position = 0;
            using var lines = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionMode.Decompress);
            var stride = _width * 4;
            _rgba = new byte[stride * _height];
            var line = new byte[stride + 1]; // a filter's number, then the row
            for (var y = 0; y < _height; y++)
            {
                lines.ReadExactly(line);
                for (var x = 0; x < stride; x++)
                {
                    int left = x >= 4 ? _rgba[y * stride + x - 4] : 0, up = y > 0 ? _rgba[(y - 1) * stride + x] : 0, corner = x >= 4 && y > 0 ? _rgba[(y - 1) * stride + x - 4] : 0;
                    var guess = line[0] switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner), _ => throw new InvalidDataException($"PNG filter {line[0]}") };
                    _rgba[y * stride + x] = (byte)(line[x + 1] + guess);
                }
            }
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        /// A pixel's lightness, 0 to 255 (the app draws in grays but for the covers).
        public int Light(int x, int y) => (_rgba[(y * _width + x) * 4] + _rgba[(y * _width + x) * 4 + 1] + _rgba[(y * _width + x) * 4 + 2]) / 3;

        /// A pixel's color (a capture's picture is the one thing here that isn't gray or a cover).
        public (int R, int G, int B) Color(int x, int y) => (_rgba[(y * _width + x) * 4], _rgba[(y * _width + x) * 4 + 1], _rgba[(y * _width + x) * 4 + 2]);

        /// How many pixels whose middle is inside the rectangle pass.
        public int Count(float left, float top, float right, float bottom, Func<int, int, bool> pass)
        {
            var count = 0;
            for (var y = Math.Max(0, (int)MathF.Ceiling(top - 0.5f)); y < _height && y + 0.5f < bottom; y++)
                for (var x = Math.Max(0, (int)MathF.Ceiling(left - 0.5f)); x < _width && x + 0.5f < right; x++)
                    if (pass(x, y)) count++;
            return count;
        }
    }

    /// The app's light color (0xF2F2F2: texts, the focus border, the open tab's line), a little antialiasing allowed.
    const int LightInk = 0xF2 - 24;

    /// <summary>
    /// How much of a box's left and right edges is lighter in one picture than in the other, in pixels: the focus mark. A box in focus
    /// has a light border just inside it or a ring just outside; a cover in focus grows by 7% and has its ring past that, so only where
    /// that ring is counts there (what the growing uncovers doesn't). The middle of the edges only: away from the round corners.
    /// </summary>
    static int Lit(Picture focused, Picture other, Box b, float k)
    {
        float top = b.Top + 0.2f * (b.Bottom - b.Top), bottom = b.Bottom - 0.2f * (b.Bottom - b.Top);
        var (from, to) = b.Part == Cover ? (8 * k, 13 * k) : (-3 * k, 5 * k); // outward from the edge
        bool Lighter(int x, int y) => focused.Light(x, y) - other.Light(x, y) >= 40;
        return focused.Count(b.Left - to, top, b.Left - from, bottom, Lighter) + focused.Count(b.Right + from, top, b.Right + to, bottom, Lighter);
    }

    /// <summary>The focus can be seen: of two scenes that differ only in what is in focus, each one's box has the mark in its own scene
    /// and not in the other. Every kind of thing that takes the focus, the light buttons and the chosen filter included.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void WhatIsInFocus_IsMarkedOnTheScreen(int width, int height)
    {
        var k = height / 1080f;
        var controls = Base + Press("RB");
        var gameBar = Playing + "\nfeed note\tgamebar";
        var stuck = Playing + "\nfeed note\tstuck";
        var pairs = new (string One, string Other, int Part)[]
        {
            (Base, Base + Press("Right"), Cover),                                           // two covers
            (Base + Press("Up"), Base + Press("Up", "Right", "Right"), Filter),             // the chosen filter (a light box) and another
            (Base + Press("Up", "Up"), Base, -1),                                           // Continue's "Play" (a light button) and a cover
            (Playing, Playing + Press("Right"), HeroButton),                                // "Back to the game" and "Close the game"
            (Base + Press("Right", "A"), Base + Press("Right", "A", "Right"), PageButton),  // a game's page: "Play" and the favorite
            (controls, controls + Press("Down"), Control),                                  // two rows
            (controls + To("Where"), controls + To("Hdr"), Control),            // the display's two rows
            (controls + To("Sleep"), controls + To("Sleep") + Press("Right"), Control), // two tiles
            (gameBar, gameBar + Press("Left"), NoticeButton),
            (stuck, stuck + Press("Right"), NoticeButton),
            (OnWhere + Count(15), OnWhere + Count(15) + Press("Right"), NoticeButton),      // the count's "Keep" and "Go back now"
            (OnCaptures, OnCaptures + Press("Right"), CaptureTile),                         // two captures
        };
        foreach (var (one, other, part) in pairs)
        {
            var (a, b) = (Shot(one, width, height), Shot(other, width, height));
            // a notice takes the focus from what is under it, which keeps its own mark
            static Box InFocus(List<Box> boxes) => Assert.Single(boxes, x => x.Focus && x.Part != Tab && (x.Part == NoticeButton || !boxes.Any(n => n.Part == NoticeButton)));
            Box inA = InFocus(a.Boxes), inB = InFocus(b.Boxes);
            Assert.NotEqual((inA.Part, inA.Index), (inB.Part, inB.Index));
            if (part >= 0) Assert.Equal((part, part), (inA.Part, inB.Part));
            foreach (var (mine, theirs, box) in new[] { (a, b, inA), (b, a, inB) })
            {
                // the same box is in the other scene, at the same place, without the focus
                Assert.Equal(box with { Focus = false }, Assert.Single(theirs.Boxes, x => x.Part == box.Part && x.Index == box.Index));
                var edge = 0.6f * (box.Bottom - box.Top); // of each side's height that is looked at
                var lit = Lit(mine.Picture, theirs.Picture, box, k);
                Assert.True(lit >= edge, $"part {box.Part} number {box.Index} in focus has no mark at {width}x{height}: {lit} lighter pixels on its sides, at least {edge} expected");
                Assert.Equal(0, Lit(theirs.Picture, mine.Picture, box, k));
            }
        }
    }

    /// <summary>The open tab has a light line under its name, and the others have none.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheOpenTab_IsUnderlined(int width, int height)
    {
        var k = height / 1080f;
        foreach (var (script, open) in new[] { (Base, 0), (Base + Press("RB"), 1), (OnCaptures, 2) })
        {
            var (boxes, picture) = Shot(script, width, height);
            foreach (var tab in boxes.Where(b => b.Part == Tab))
            {
                // the line: the tab's last 3 rows (of 1080), 16 in from each side
                float left = tab.Left + 16 * k + 2, right = tab.Right - 16 * k - 2;
                var light = picture.Count(left, tab.Bottom - 3 * k, right, tab.Bottom, (x, y) => picture.Light(x, y) >= LightInk);
                // at least one whole row of pixels of it (on a small screen its 3 rows of 1080 are two, one of them half covered)
                if (tab.Index == open) Assert.True(light >= 0.9f * (right - left), $"the open tab has no line under it at {width}x{height} ({light} light pixels)");
                else Assert.Equal(0, light);
            }
        }
    }

    /// <summary>Under each cover its store is written: gray, and light under the cover in focus.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void UnderEachCover_ItsStoreIsWritten(int width, int height)
    {
        var k = height / 1080f;
        var (boxes, picture) = Shot(Base, width, height);
        var row = boxes.Where(b => b.Part == Cover && b.Index < KosCouchColumns(width, height)).ToList();
        Assert.True(row.Count >= 4);
        foreach (var cover in row)
        {
            // the line of text under the cover, below where the ring of a cover in focus ends
            float top = cover.Bottom + 16 * k, bottom = cover.Bottom + 40 * k;
            var ink = picture.Count(cover.Left, top, cover.Right, bottom, (x, y) => picture.Light(x, y) >= 0x0A + 50);
            var light = picture.Count(cover.Left, top, cover.Right, bottom, (x, y) => picture.Light(x, y) >= LightInk);
            Assert.True(ink >= 20, $"nothing is written under cover {cover.Index} at {width}x{height} ({ink} pixels of ink)");
            if (cover.Focus) Assert.True(light >= 5, $"the store under the cover in focus isn't light at {width}x{height} ({light} light pixels)");
            else Assert.Equal(0, light);
        }
    }

    static void Inside(Box b, int width, int height) =>
        Assert.True(b.Left >= 0 && b.Top >= 0 && b.Right <= width && b.Bottom <= height && b.Right > b.Left && b.Bottom > b.Top, $"{b} isn't whole on a {width}x{height} screen");

    static void Near(float expected, float actual, float tolerance, string what) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"{what}: {actual}, expected {expected}");

    [Theory]
    [InlineData(3840, 2160)]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheGamesTab_FitsTheScreen_AtTheSameProportions(int width, int height)
    {
        float k = height / 1080f, tolerance = 0.01f * k + 0.01f;
        var boxes = Draw(Base, width, height);
        var focused = Assert.Single(boxes, b => b.Focus && b.Part != Tab);
        Assert.Equal((Cover, 0), (focused.Part, focused.Index));
        Assert.Equal(new[] { (0, true), (1, false), (2, false) }, boxes.Where(b => b.Part == Tab).Select(b => (b.Index, b.Focus))); // a tab's mark: the one that is open
        Assert.Equal(Enumerable.Range(0, 9), boxes.Where(b => b.Part == Filter).Select(b => b.Index));
        Assert.Equal(new[] { 0 }, boxes.Where(b => b.Part == HeroButton).Select(b => b.Index)); // Continue has "Play" alone
        foreach (var b in boxes.Where(b => b.Part is Tab or Filter or HeroButton)) Inside(b, width, height);

        var columns = KosCouchColumns(width, height);
        var row = boxes.Where(b => b.Part == Cover && b.Index < columns).OrderBy(b => b.Index).ToList();
        Assert.Equal(columns, row.Count);
        Near(72 * k, row[0].Left, tolerance, "the left margin");
        Near((132 + 380 + 30 + 50 + 30) * k, row[0].Top, tolerance, "the grid's top");
        for (var i = 0; i < row.Count; i++)
        {
            Inside(row[i], width, height);
            Near(198 * k, row[i].Right - row[i].Left, tolerance, $"cover {i}'s width"); // a cover is the preview's size times the screen's height
            Near(297 * k, row[i].Bottom - row[i].Top, tolerance, $"cover {i}'s height");
            Near(row[0].Top, row[i].Top, tolerance, $"cover {i}'s top");
            if (i > 0) Near(26 * k, row[i].Left - row[i - 1].Right, tolerance, $"the gap before cover {i}");
        }
        Assert.True(row[^1].Right <= width - 72 * k + tolerance, $"the row ends at {row[^1].Right}, past the right margin of a {width} wide screen");
        // The next row starts under the first column, a row lower.
        var next = boxes.Single(b => b.Part == Cover && b.Index == columns);
        Near(row[0].Left, next.Left, tolerance, "the second row's left");
        Near(row[0].Top + 371 * k, next.Top, tolerance, "the second row's top");
    }

    [Theory]
    [InlineData(3840, 2160)]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheSecondRowInFocus_IsWholeOnTheScreen(int width, int height)
    {
        var columns = KosCouchColumns(width, height);
        var boxes = Draw(Base + Press("Down", "Right"), width, height);
        var focused = Assert.Single(boxes, b => b.Focus && b.Part != Tab);
        Assert.Equal((Cover, columns + 1), (focused.Part, focused.Index));
        Inside(focused, width, height);
        Near(573 * height / 1080f, focused.Top, 0.02f * height / 1080f + 0.01f, "the top of the row in focus"); // always at the same height
    }

    [Theory]
    [InlineData(3840, 2160)]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheControlsTab_IsWholeOnTheScreen(int width, int height)
    {
        var boxes = Draw(Base + Press("RB", "Down", "Down"), width, height);
        var controls = boxes.Where(b => b.Part == Control).OrderBy(b => b.Index).ToList();
        Assert.Equal(Enumerable.Range(0, Controls.Length), controls.Select(b => b.Index));
        foreach (var b in controls) Inside(b, width, height);
        Assert.Equal(2, Assert.Single(boxes, b => b.Focus && b.Part != Tab).Index);
        Assert.Equal(new[] { (0, false), (1, true), (2, false) }, boxes.Where(b => b.Part == Tab).Select(b => (b.Index, b.Focus)));
        // The preview's arrangement, two blocks a row: the sound's rows on the left (three, and since phase 26d the menu sounds'
        // switch as the fourth and the opening sound as the fifth) and the game's two beside them; below, the display's two rows
        // on the left and, beside them, the four power tiles on one line with "Exit to the desktop" under the tiles.
        for (var i = 1; i <= 2; i++) Assert.True(controls[i].Top >= controls[i - 1].Bottom && controls[i].Left == controls[0].Left, $"control {i} isn't under control {i - 1}");
        Assert.True(controls[12].Top >= controls[2].Bottom && controls[12].Left == controls[0].Left, "the menu sounds' switch isn't under the output");
        Assert.True(controls[3].Left >= controls[0].Right && controls[3].Top == controls[0].Top, "the game's block isn't beside the sound's");
        Assert.True(controls[4].Top >= controls[3].Bottom && controls[4].Left == controls[3].Left, "the profile isn't under the gamemode switch");
        Assert.True(controls[13].Top >= controls[12].Bottom && controls[13].Left == controls[0].Left, "the opening sound isn't under the menu sounds' switch");
        Assert.True(controls[5].Top >= controls[13].Bottom && controls[5].Left == controls[0].Left, "the display's block isn't under the sound's");
        Assert.True(controls[6].Top >= controls[5].Bottom && controls[6].Left == controls[5].Left, "HDR isn't under where the picture is shown");
        Assert.True(controls[7].Left == controls[3].Left && controls[7].Top == controls[5].Top, "the tiles aren't beside the display's block, under the game's");
        for (var i = 8; i <= 10; i++) Assert.True(controls[i].Left >= controls[i - 1].Right && controls[i].Top == controls[7].Top, $"tile {i} isn't beside tile {i - 1}");
        Assert.True(controls[11].Top >= controls[7].Bottom && controls[11].Left == controls[7].Left, "the exit isn't under the tiles");
        foreach (var a in controls)
            foreach (var b in controls.Where(b => b.Index > a.Index))
                Assert.True(a.Right <= b.Left || b.Right <= a.Left || a.Bottom <= b.Top || b.Bottom <= a.Top, $"controls {a.Index} and {b.Index} are over each other");
        Assert.DoesNotContain(boxes, b => b.Part is Cover or Filter or HeroButton); // nothing of the other tab can be pressed
    }

    [Theory]
    [InlineData(3840, 2160)]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void AGamesPage_AndTheNotices_AreWholeOnTheScreen(int width, int height)
    {
        var page = Draw(Base + Press("Right", "A", "Right"), width, height);
        var buttons = page.Where(b => b.Part == PageButton).OrderBy(b => b.Index).ToList();
        Assert.Equal(new[] { (0, false), (1, true), (2, false) }, buttons.Select(b => (b.Index, b.Focus))); // play, favorite, hide
        foreach (var b in buttons) Inside(b, width, height);
        Assert.True(buttons[1].Left >= buttons[0].Right && buttons[2].Left >= buttons[1].Right);
        Assert.DoesNotContain(page, b => b.Part == Cover);

        foreach (var (note, focus) in new[] { ("gamebar", 1), ("stuck", 0), ("display\t15", 0) })
        {
            var notice = Draw(Playing + "\nfeed note\t" + note, width, height).Where(b => b.Part == NoticeButton).OrderBy(b => b.Index).ToList();
            Assert.Equal(new[] { 0, 1 }, notice.Select(b => b.Index));
            foreach (var b in notice) Inside(b, width, height);
            Assert.True(notice[1].Left >= notice[0].Right);
            Assert.Equal(focus, Assert.Single(notice, b => b.Focus).Index);
        }

        var playing = Draw(Playing, width, height).Where(b => b.Part == HeroButton).OrderBy(b => b.Index).ToList();
        Assert.Equal(new[] { (0, true), (1, false) }, playing.Select(b => (b.Index, b.Focus))); // "Back to the game" and "Close the game"
        foreach (var b in playing) Inside(b, width, height);
    }

    static string Did(string answer)
    {
        var start = answer.IndexOf(" do=", StringComparison.Ordinal) + 4;
        return answer[start..answer.IndexOf(" verb=", start, StringComparison.Ordinal)];
    }

    static string Verb(string answer)
    {
        var start = answer.IndexOf(" verb=", StringComparison.Ordinal) + 6;
        var end = answer.IndexOf(" toast=", start, StringComparison.Ordinal);
        return end < 0 ? answer[start..] : answer[start..end];
    }

    /// A BMP file written by hand: 24 bits a pixel, the rows from the bottom up, each padded to four bytes.
    static byte[] Bmp(int width, int height, Func<int, int, (int R, int G, int B)> at)
    {
        int stride = (width * 3 + 3) & ~3, size = 54 + stride * height;
        var file = new byte[size];
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), size);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(34), stride * height);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = at(x, y);
                var i = 54 + (height - 1 - y) * stride + x * 3;
                (file[i], file[i + 1], file[i + 2]) = ((byte)b, (byte)g, (byte)r);
            }
        return file;
    }

    /// <summary>
    /// The Captures tab as drawn: a line that says what it holds, then a tile per capture, four a row across the screen's width.
    /// Each tile shows the middle of its picture in the tile's own shape (here a screenshot's file: a clip's picture is the one
    /// Windows keeps for it), a clip has its length on it, and a file that gives no picture leaves the tile dark.
    /// </summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheCapturesTab_ShowsEachCapturesPicture_AndAClipsLength(int width, int height)
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-shots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // A wide red picture with green at its two ends, and a tall blue one with yellow at its top and bottom: a tile shows
            // the middle, so no green and no yellow.
            string wide = Path.Combine(folder, "Screenshot 2026-12-18 21-03-07.bmp"), tall = Path.Combine(folder, "Screenshot 2026-12-18 21-03-06.bmp");
            File.WriteAllBytes(wide, Bmp(400, 100, (x, _) => x is < 60 or >= 340 ? (0, 255, 0) : (255, 0, 0)));
            File.WriteAllBytes(tall, Bmp(100, 400, (_, y) => y is < 100 or >= 300 ? (255, 255, 0) : (0, 0, 255)));
            var script = Base + Press("RB", "RB") + "\nfeed captures-begin" + CaptureLine('s', -1, wide) + CaptureLine('s', -1, tall)
                + CaptureLine('s', -1, Path.Combine(folder, "Screenshot 2026-12-18 21-03-05.bmp")) // no such file
                + Clip("2026-12-18 20-00-00", 754) + Clip("2026-12-18 19-00-00", -1) + "\nfeed captures-end";
            var (boxes, picture) = Shot(script, width, height);
            float k = height / 1080f, tolerance = 0.01f * k + 0.01f, units = width / k, tile = (units - 2 * 72 - 3 * 26) / 4;

            var tiles = boxes.Where(b => b.Part == CaptureTile).OrderBy(b => b.Index).ToList();
            Assert.Equal(new[] { (0, true), (1, false), (2, false), (3, false), (4, false) }, tiles.Select(b => (b.Index, b.Focus)));
            Assert.Equal(new[] { (0, false), (1, false), (2, true) }, boxes.Where(b => b.Part == Tab).Select(b => (b.Index, b.Focus)));
            Assert.DoesNotContain(boxes, b => b.Part is Cover or Filter or HeroButton or Control); // nothing of the other tabs can be pressed
            for (var i = 0; i < tiles.Count; i++)
            {
                Inside(tiles[i], width, height);
                Near((72 + i % 4 * (tile + 26)) * k, tiles[i].Left, tolerance, $"tile {i}'s left");
                Near((132 + 28 + 30 + i / 4 * (236 + 26)) * k, tiles[i].Top, tolerance, $"tile {i}'s top");
                Near(tile * k, tiles[i].Right - tiles[i].Left, tolerance, $"tile {i}'s width");
                Near(236 * k, tiles[i].Bottom - tiles[i].Top, tolerance, $"tile {i}'s height");
            }
            Near(width - 72 * k, tiles[3].Right, tolerance, "the row's end: the right margin");

            // A point of a tile, as parts of its width and height.
            (int R, int G, int B) At(Box b, float x, float y) => picture.Color((int)(b.Left + x * (b.Right - b.Left)), (int)(b.Top + y * (b.Bottom - b.Top)));
            foreach (var (x, y) in new[] { (0.5f, 0.5f), (0.06f, 0.5f), (0.94f, 0.5f), (0.5f, 0.1f) })
            {
                var (r, g, b) = At(tiles[0], x, y);
                Assert.True(r >= 200 && g <= 60 && b <= 60, $"the wide picture's tile isn't its red middle at {x}, {y}: {r} {g} {b} ({width}x{height})");
                (r, g, b) = At(tiles[1], x, y);
                Assert.True(b >= 200 && r <= 60 && g <= 60, $"the tall picture's tile isn't its blue middle at {x}, {y}: {r} {g} {b} ({width}x{height})");
            }
            foreach (var i in new[] { 2, 3, 4 }) // no picture: the tile's own dark
                Assert.True(picture.Light((int)((tiles[i].Left + tiles[i].Right) / 2), (int)((tiles[i].Top + tiles[i].Bottom) / 2)) <= 30, $"tile {i} isn't dark");

            // Light ink in a tile's corner: where a clip's length is (bottom right), and where every tile says what it is (bottom left).
            int Ink(Box b, bool right) => right
                ? picture.Count(b.Right - 90 * k, b.Bottom - 48 * k, b.Right - 12 * k, b.Bottom - 12 * k, (x, y) => picture.Light(x, y) >= LightInk)
                : picture.Count(b.Left + 12 * k, b.Bottom - 40 * k, b.Left + 40 * k, b.Bottom - 12 * k, (x, y) => picture.Light(x, y) >= LightInk);
            Assert.True(Ink(tiles[3], right: true) >= 8, "the clip has no length on it");
            Assert.Equal(0, Ink(tiles[4], right: true));  // a clip whose length isn't known has none
            Assert.Equal(0, Ink(tiles[2], right: true));  // nor has a screenshot
            Assert.Equal(0, Ink(tiles[0], right: true));
            foreach (var b in tiles) Assert.True(Ink(b, right: false) >= 4, $"tile {b.Index} doesn't say what it is");
            // a clip's sign isn't a screenshot's
            static IEnumerable<int> Sign(Picture p, Box b, float k) =>
                from y in Enumerable.Range(0, 14) from x in Enumerable.Range(0, 14) select p.Light((int)(b.Left + (14 + x * 1.6f) * k), (int)(b.Bottom - (36 - y * 1.6f) * k)) >= 110 ? 1 : 0;
            // (the same sign on two tiles differs only where a tile's place on the pixels moves an edge; two signs differ all over)
            static int Differ(IEnumerable<int> a, IEnumerable<int> b) => a.Zip(b).Count(p => p.First != p.Second);
            int same = Differ(Sign(picture, tiles[3], k), Sign(picture, tiles[4], k)), other = Differ(Sign(picture, tiles[2], k), Sign(picture, tiles[3], k));
            Assert.True(other >= 20 && same * 3 <= other, $"a clip's sign and a screenshot's aren't told apart: two clips differ in {same} places, a clip and a screenshot in {other} ({width}x{height})");

            // the line above the tiles
            Assert.True(picture.Count(72 * k, 132 * k, 700 * k, 160 * k, (x, y) => picture.Light(x, y) >= 90) >= 40, "nothing is written above the captures");
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void WithNoCaptures_TheTabSaysSo()
    {
        var (boxes, picture) = Shot(Base + Press("RB", "RB") + "\nfeed captures-begin\nfeed captures-end", 1920, 1080);
        Assert.DoesNotContain(boxes, b => b.Part == CaptureTile);
        Assert.True(picture.Count(72, 132, 700, 160, (x, y) => picture.Light(x, y) >= 90) >= 40, "the empty tab says nothing");
        Assert.Equal(0, picture.Count(72, 190, 1848, 900, (x, y) => picture.Light(x, y) >= 90)); // and shows nothing under it
    }

    /// <summary>The third row in focus: the page went up a row, the row before the focus is whole under the top bar, and the first
    /// row can't be pressed (it is off the screen).</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheCapturesRowInFocus_IsWholeOnTheScreen(int width, int height)
    {
        float k = height / 1080f, tolerance = 0.02f * k + 0.01f;
        var boxes = Draw(OnCaptures + Press("Down", "Down"), width, height);
        var focused = Assert.Single(boxes, b => b.Focus && b.Part != Tab);
        Assert.Equal((CaptureTile, 8), (focused.Part, focused.Index));
        Inside(focused, width, height);
        Near((190 + 262) * k, focused.Top, tolerance, "the top of the row in focus");
        Near(190 * k, boxes.Single(b => b.Part == CaptureTile && b.Index == 4).Top, tolerance, "the top of the row before it");
        Assert.DoesNotContain(boxes, b => b.Part == CaptureTile && b.Index < 4);
    }

    /// <summary>The capture in focus has, besides its light border, the faint ring outside it that the other things in focus have:
    /// the border is drawn inside the tile, so what is lighter just outside its sides is the ring alone.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheCaptureInFocus_HasTheRingOutsideItsBorder(int width, int height)
    {
        var k = height / 1080f;
        var (a, b) = (Shot(OnCaptures, width, height), Shot(OnCaptures + Press("Right"), width, height));
        foreach (var (mine, theirs) in new[] { (a, b), (b, a) })
        {
            var box = Assert.Single(mine.Boxes, x => x.Focus && x.Part == CaptureTile);
            float top = box.Top + 0.2f * (box.Bottom - box.Top), bottom = box.Bottom - 0.2f * (box.Bottom - box.Top);
            bool Lighter(int x, int y) => mine.Picture.Light(x, y) - theirs.Picture.Light(x, y) >= 20;
            foreach (var (from, to) in new[] { (box.Left - 3 * k, box.Left - k), (box.Right + k, box.Right + 3 * k) })
            {
                var lit = mine.Picture.Count(from, top, to, bottom, Lighter);
                Assert.True(lit >= 0.5f * (bottom - top), $"the capture in focus has no ring outside its border at {width}x{height}: {lit} lighter pixels beside it");
            }
        }
    }

    /// <summary>
    /// The viewer as drawn: a screenshot whole on black, as large as fits the screen and never cut (its tile showed its middle
    /// alone), with nothing of the tabs around it and nothing to press. One whose file gives no picture says so.
    /// </summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheViewer_ShowsAScreenshotWhole_OnBlack(int width, int height)
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // the pictures of the tab's own test: a wide red one with green at its two ends, a tall blue one with yellow at its top and bottom
            string wide = Path.Combine(folder, "Screenshot 2026-12-18 21-03-07.bmp"), tall = Path.Combine(folder, "Screenshot 2026-12-18 21-03-06.bmp");
            File.WriteAllBytes(wide, Bmp(400, 100, (x, _) => x is < 60 or >= 340 ? (0, 255, 0) : (255, 0, 0)));
            File.WriteAllBytes(tall, Bmp(100, 400, (_, y) => y is < 100 or >= 300 ? (255, 255, 0) : (0, 0, 255)));
            var listed = Base + Press("RB", "RB") + "\nfeed captures-begin" + CaptureLine('s', -1, wide) + CaptureLine('s', -1, tall)
                + CaptureLine('s', -1, Path.Combine(folder, "Screenshot 2026-12-18 21-03-05.bmp")) + "\nfeed captures-end"; // the third: no such file
            float k = height / 1080f, foot = 980 * k; // the hints lie under that line
            static bool Is((int R, int G, int B) c, int r, int g, int b) => Math.Abs(c.R - r) <= 55 && Math.Abs(c.G - g) <= 55 && Math.Abs(c.B - b) <= 55;

            // the wide one: the screen's whole width and a quarter of that high, in the middle
            var picture = Shot(listed + Press("A"), width, height, bare: true).Picture;
            int middle = height / 2, half = width / 8, edge = (int)(6 * k);
            Assert.True(Is(picture.Color(width / 2, middle), 255, 0, 0), $"the wide picture's middle isn't red ({width}x{height})");
            Assert.True(Is(picture.Color(width / 40, middle), 0, 255, 0) && Is(picture.Color(width - width / 40, middle), 0, 255, 0), $"the wide picture's two ends are cut ({width}x{height})");
            Assert.True(Is(picture.Color(width / 2, middle - half + edge), 255, 0, 0) && Is(picture.Color(width / 2, middle + half - edge), 255, 0, 0), $"the wide picture isn't a quarter of the screen's width high ({width}x{height})");
            Assert.Equal(0, picture.Count(0, 0, width, middle - half - edge, (x, y) => picture.Light(x, y) > 8)); // black above it: no top bar, no tabs
            Assert.Equal(0, picture.Count(0, middle + half + edge, width, foot, (x, y) => picture.Light(x, y) > 8));

            // the tall one: the screen's whole height and a quarter of that wide
            picture = Shot(listed + Press("A", "Right"), width, height, bare: true).Picture;
            (middle, half) = (width / 2, height / 8);
            Assert.True(Is(picture.Color(middle, height / 2), 0, 0, 255), $"the tall picture's middle isn't blue ({width}x{height})");
            Assert.True(Is(picture.Color(middle, height / 20), 255, 255, 0) && Is(picture.Color(middle, height * 17 / 20), 255, 255, 0), $"the tall picture's top and bottom are cut ({width}x{height})");
            Assert.True(Is(picture.Color(middle - half + edge, height / 2), 0, 0, 255) && Is(picture.Color(middle + half - edge, height / 2), 0, 0, 255), $"the tall picture isn't a quarter of the screen's height wide ({width}x{height})");
            Assert.Equal(0, picture.Count(0, 0, middle - half - edge, foot, (x, y) => picture.Light(x, y) > 8));
            Assert.Equal(0, picture.Count(middle + half + edge, 0, width, foot, (x, y) => picture.Light(x, y) > 8));

            // the one without a file: it says so in the middle of the screen, and shows nothing else
            picture = Shot(listed + Press("A", "Right", "Right"), width, height, bare: true).Picture;
            Assert.True(picture.Count(width / 2f - 250 * k, 515 * k, width / 2f + 250 * k, 565 * k, (x, y) => picture.Light(x, y) >= 90) >= 40, "a screenshot that can't be shown says nothing");
            Assert.Equal(0, picture.Count(0, 0, width, 500 * k, (x, y) => picture.Light(x, y) > 8));
            Assert.Equal(0, picture.Count(0, 580 * k, width, foot, (x, y) => picture.Light(x, y) > 8));
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>
    /// A capture is read from where its path really ends (review of phase 26e: a link in a capture folder may lead to another
    /// PC, and that one is refused). A folder link that stays on this PC is followed as before: the screenshot behind one is
    /// shown. A link to a share needs rights a test doesn't have to make one: that side has no test.
    /// </summary>
    [Fact]
    public void AScreenshotBehindAFolderLinkOnThisPC_IsStillShown()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-link-" + Guid.NewGuid().ToString("N"));
        string real = Path.Combine(folder, "real"), link = Path.Combine(folder, "link");
        Directory.CreateDirectory(real);
        try
        {
            File.WriteAllBytes(Path.Combine(real, "Screenshot 2026-12-18 21-03-07.bmp"), Bmp(400, 100, (_, _) => (255, 0, 0)));
            // a junction: the one folder link Windows lets any user make
            using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{real}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            {
                made.WaitForExit();
                Assert.Equal(0, made.ExitCode);
            }
            var listed = Base + Press("RB", "RB") + "\nfeed captures-begin" + CaptureLine('s', -1, Path.Combine(link, "Screenshot 2026-12-18 21-03-07.bmp")) + "\nfeed captures-end";
            var (r, g, b) = Shot(listed + Press("A"), 1920, 1080, bare: true).Picture.Color(960, 540);
            Assert.True(r >= 200 && g <= 55 && b <= 55, $"the screenshot behind a folder link isn't shown: the screen's middle is ({r}, {g}, {b})");
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link); // the link alone, not what it leads to
            Directory.Delete(folder, true);
        }
    }

    /// <summary>A screenshot is read only under 64 MB, by the size of the file the path leads to (asked of the open file). The
    /// two here are the same small picture, one with its file's length set to the limit: it is the length that keeps it out.</summary>
    [Fact]
    public void AScreenshotOf64MBOrMore_IsNotRead()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-big-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            (int R, int G, int B) Middle(string name, long? length)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path, Bmp(400, 100, (_, _) => (255, 0, 0)));
                if (length is { } l) { using var file = new FileStream(path, FileMode.Open, FileAccess.Write); file.SetLength(l); }
                var listed = Base + Press("RB", "RB") + "\nfeed captures-begin" + CaptureLine('s', -1, path) + "\nfeed captures-end";
                return Shot(listed + Press("A"), 1920, 1080, bare: true).Picture.Color(960, 540);
            }
            var small = Middle("Screenshot 2026-12-18 21-03-07.bmp", null);
            Assert.True(small.R >= 200 && small.G <= 55 && small.B <= 55, $"the small screenshot isn't shown: the screen's middle is {small}");
            var under = Middle("Screenshot 2026-12-18 21-03-08.bmp", (64L << 20) - 1);
            Assert.True(under.R >= 200 && under.G <= 55 && under.B <= 55, $"one byte under 64 MB isn't shown: the screen's middle is {under}");
            var big = Middle("Screenshot 2026-12-18 21-03-09.bmp", 64L << 20);
            // not the picture's red: what is there instead is the line that says it can't be shown (gray on black)
            Assert.True(Math.Abs(big.R - big.G) <= 12 && big.R < 200, $"a screenshot of 64 MB was read: the screen's middle is {big}");
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>A clip in the viewer: its picture is the window's to play (black here, down to the line the model names), and
    /// under that a bar says how far it has played. One that can't be played says so, and has no bar.</summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void UnderAClip_ABarSaysHowFarItHasPlayed(int width, int height)
    {
        var k = height / 1080f;
        // The light ink on the bar's line (the time written at its end is in a softer color).
        int Played(string clip)
        {
            var picture = Shot(ViewingClip + clip, width, height, bare: true).Picture;
            Assert.Equal(0, picture.Count(0, 0, width, 960 * k, (x, y) => picture.Light(x, y) > 8)); // nothing is drawn where the clip plays
            return picture.Count(72 * k, 975 * k, width - 72 * k, 977 * k, (x, y) => picture.Light(x, y) >= LightInk);
        }
        int whole = Played("\nclip 30 30 0 0"), half = Played("\nclip 15 30 0 0");
        Assert.True(whole >= 2 * 0.75f * (width - 144 * k), $"a clip played to its end has a bar of {whole} light pixels at {width}x{height}");
        Assert.True(Math.Abs(2 * half - whole) <= 0.03f * whole, $"half-way the bar is {half} of {whole} light pixels at {width}x{height}");
        Assert.Equal(0, Played(""));               // just opened
        Assert.Equal(0, Played("\nclip 0 30 0 0")); // at its start

        var failed = Shot(ViewingClip + "\nclip 12 30 0 1", width, height, bare: true).Picture;
        Assert.True(failed.Count(width / 2f - 250 * k, 515 * k, width / 2f + 250 * k, 565 * k, (x, y) => failed.Light(x, y) >= 90) >= 40, "a clip that can't be played says nothing");
        Assert.Equal(0, failed.Count(0, 960 * k, width, 980 * k, (x, y) => failed.Light(x, y) > 8)); // no bar and no time under it
    }
}
