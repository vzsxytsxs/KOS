using Microsoft.Win32;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Couch mode's decisions: what the logo button does, the Game Bar notice, the app's game list and its pipe lines, and "Close the
/// game", which never kills by itself.</summary>
public sealed class CouchLogicTests
{
    // ---- CouchLogic ----

    [Theory]
    [InlineData(false, false, false, CouchAction.None)]
    [InlineData(false, true, true, CouchAction.None)]
    [InlineData(false, true, false, CouchAction.None)]
    [InlineData(true, false, false, CouchAction.Open)]
    [InlineData(true, false, true, CouchAction.Open)]     // not shown: whatever "in front" says
    [InlineData(true, true, true, CouchAction.Forward)]   // the app decides: a notice, back to the game, or close
    [InlineData(true, true, false, CouchAction.Front)]    // behind another window, a game included
    public void TheTap(bool enabled, bool shown, bool inFront, CouchAction expected)
    {
        Assert.Equal(expected, CouchLogic.OnTap(new CouchScene(enabled, shown, inFront)));
        // a game in front changes nothing for a tap: couch mode opens over it, or comes in front of it
        Assert.Equal(expected, CouchLogic.OnTap(new CouchScene(enabled, shown, inFront, GameInFront: true)));
    }

    [Theory] // shown, in front, a game in front, the overlay open
    [InlineData(false, false, true, false, CouchAction.Overlay)]      // a game in front, couch mode not open
    [InlineData(true, false, true, false, CouchAction.Overlay)]       // couch mode open behind the game
    [InlineData(false, false, false, false, CouchAction.None)]        // the desktop or another program in front: nothing
    [InlineData(true, false, false, false, CouchAction.None)]
    [InlineData(true, true, false, false, CouchAction.Forward)]       // couch mode in front: the app says what a hold is for
    [InlineData(true, true, true, false, CouchAction.Forward)]
    [InlineData(false, false, true, true, CouchAction.CloseOverlay)]  // open already: the button again closes it
    [InlineData(false, false, false, true, CouchAction.CloseOverlay)]
    [InlineData(true, true, false, true, CouchAction.CloseOverlay)]
    public void TheHold_OpensTheOverlayOnlyWithAGameInFront(bool shown, bool inFront, bool game, bool overlay, CouchAction expected)
    {
        Assert.Equal(expected, CouchLogic.OnHold(new CouchScene(true, shown, inFront, game, overlay)));
        Assert.Equal(CouchAction.None, CouchLogic.OnHold(new CouchScene(false, shown, inFront, game, overlay))); // couch mode off
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ATapWithTheOverlayOpen_ClosesIt_AndNeverOpensCouchMode(bool shown, bool inFront)
    {
        Assert.Equal(CouchAction.CloseOverlay, CouchLogic.OnTap(new CouchScene(true, shown, inFront, Overlay: true)));
        Assert.Equal(CouchAction.CloseOverlay, CouchLogic.OnTap(new CouchScene(true, shown, inFront, GameInFront: true, Overlay: true)));
        Assert.Equal(CouchAction.None, CouchLogic.OnTap(new CouchScene(false, shown, inFront, Overlay: true)));
    }

    [Fact]
    public void SteamsOverlayIsOn_WhenItsProgramRunsInTheUsersSession()
    {
        static ProcessEntry P(string name, int session) => new(1, 0, name, 0, 8, 0, session, 0, Array.Empty<ThreadEntry>());
        Assert.True(CouchLogic.SteamOverlay([P("game.exe", 1), P("gameoverlayui.exe", 1)], 1));
        Assert.True(CouchLogic.SteamOverlay([P("GameOverlayUI64.exe", 2)], 2)); // the one of 64-bit games, in any case
        Assert.False(CouchLogic.SteamOverlay([P("gameoverlayui.exe", 2), P("gameoverlayui64.exe", 0)], 1)); // another user's
        Assert.False(CouchLogic.SteamOverlay([P("steam.exe", 1), P("steamwebhelper.exe", 1), P("game.exe", 1)], 1)); // Steam open is not its overlay on a game
        Assert.False(CouchLogic.SteamOverlay([P("gameoverlayui.exe.bak", 1), P("mygameoverlayui.exe", 1), P("gameoverlayui", 1)], 1));
        Assert.False(CouchLogic.SteamOverlay([], 1));
    }

    [Fact]
    public void TheSteamNoticeShowsOnce_AndOnlyWithSteamsOverlayOn()
    {
        Assert.True(CouchLogic.SteamNotice(saidBefore: false, () => true));
        Assert.False(CouchLogic.SteamNotice(saidBefore: false, () => false));
        // said once ever: after that the processes aren't even looked at
        Assert.False(CouchLogic.SteamNotice(saidBefore: true, () => throw new InvalidOperationException("looked for Steam's overlay again")));
    }

    /// <summary>In a key of its own, never couch mode's: the real mark stays as the user's PC has it.</summary>
    [Fact]
    public void TheSteamNoticesMark_IsReadBackOnceSet_AndOnlyAsTheNumberOne()
    {
        var path = @"Software\TheKOS-test-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.False(CouchSettings.SteamNoticed(path)); // no key: not said yet
            CouchSettings.MarkSteamNoticed(path);
            Assert.True(CouchSettings.SteamNoticed(path));
            using var key = Registry.CurrentUser.OpenSubKey(path, writable: true)!;
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("SteamNoticed"));
            key.SetValue("SteamNoticed", "1"); // a text is not the mark
            Assert.False(CouchSettings.SteamNoticed(path));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, false)]
    public void TheGameBarNoticeShowsOncePerOpeningByTheButton(bool byButton, bool gameBar, bool shown, bool expected) =>
        Assert.Equal(expected, CouchLogic.GameBarNotice(byButton, gameBar, shown));

    // ---- CouchGames ----

    static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    static long U(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    static GameHistoryFile History(params (string Program, int DaysAfter, int Minutes)[] sessions)
    {
        var h = new GameHistoryFile();
        foreach (var (p, d, m) in sessions) (h.Games.TryGetValue(p, out var l) ? l : h.Games[p] = []).Add(new GameSessionSummary { Start = Day.AddDays(d), Minutes = m });
        return h;
    }

    [Fact]
    public void LastPlayedIsTheNewerOfTheLauncherAndTheHistory()
    {
        var library = new List<LibraryGame>
        {
            new() { Id = "steam:730", Name = "Counter-Strike 2", Launcher = "Steam", Programs = ["cs2"], LastPlayed = Day.AddDays(5) },
            new() { Id = "epic:a", Name = "Epic Game", Launcher = "Epic", Programs = ["epicgame"] },
            new() { Id = "steam:440", Name = "Team Fortress 2", Launcher = "Steam", Programs = ["hl2"], LastPlayed = Day.AddDays(1) },
            new() { Id = "riot:v", Name = "never", Launcher = "Riot", Programs = ["valorant"] },
        };
        var games = CouchGames.Build(library, History(("cs2", 2, 30), ("epicgame", 3, 10), ("hl2", 8, 5)), new GovernorConfig());
        Assert.Equal(["steam:440", "steam:730", "epic:a", "riot:v"], games.Select(g => g.Id));
        Assert.Equal([U(Day.AddDays(8)), U(Day.AddDays(5)), U(Day.AddDays(3)), 0L], games.Select(g => g.LastPlayed));
    }

    [Fact]
    public void MinutesAddEveryProgramsSessionsOnceAndProfileIsThePhones()
    {
        var config = new GovernorConfig();
        config.AutoGamemode.PerGame = [new PerGameSettings { Name = "launcher", Dpi = 800 }, new PerGameSettings { Name = "game64", Profile = "Competitive" }];
        var library = new List<LibraryGame>
        {
            new() { Id = "added:x", Name = "X", Launcher = "Added", Programs = ["launcher", "game64", "GAME64.exe", "Launcher"] },
            new() { Id = "added:y", Name = "Y", Launcher = "Added" },
        };
        var history = History(("launcher", 1, 10), ("launcher", 0, 20), ("game64", 2, 45), ("other", 9, 999));
        var games = CouchGames.Build(library, history, config);
        Assert.Equal(75, games.Single(g => g.Id == "added:x").Minutes);
        Assert.Equal("Competitive", games.Single(g => g.Id == "added:x").Profile);
        Assert.Equal((0, ""), (games.Single(g => g.Id == "added:y").Minutes, games.Single(g => g.Id == "added:y").Profile));
    }

    [Fact]
    public void TheOrderIsNewestThenNameWithNoCap()
    {
        var library = Enumerable.Range(0, 400).Select(i => new LibraryGame { Id = $"steam:{i}", Name = $"g{i:D3}", Launcher = "Steam" }).ToList();
        library.Add(new LibraryGame { Id = "steam:b", Name = "B", Launcher = "Steam", LastPlayed = Day });
        library.Add(new LibraryGame { Id = "steam:a", Name = "a", Launcher = "Steam", LastPlayed = Day });
        var games = CouchGames.Build(library, new GameHistoryFile(), new GovernorConfig());
        Assert.Equal(402, games.Count);
        Assert.Equal(["steam:a", "steam:b", "steam:0", "steam:1"], games.Take(4).Select(g => g.Id));
    }

    [Fact]
    public void ALineHasTenFieldsWhateverTheTextHolds()
    {
        var g = new CouchGame("steam:1\t\tx", "Bad\tName\r\nsecond\u2028line\u0000", "Steam\n", null!, null!, null!, 1765000000, 42, "Pro\tfile");
        var line = CouchGames.Line(g);
        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain('\r', line);
        var fields = line.Split('\t');
        Assert.Equal(10, fields.Length);
        Assert.Equal(["game", "steam:1  x", "Bad Name  second line", "Steam", "", "", "", "1765000000", "42", "Pro file"], fields);
    }

    [Fact]
    public void ALibraryGameWithoutCoverExeOrIconStillGivesTenFields()
    {
        var games = CouchGames.Build([new LibraryGame { Id = "riot:v", Name = "V\tA\nL", Launcher = "Riot" }], new GameHistoryFile(), new GovernorConfig());
        Assert.Equal(["game", "riot:v", "V A L", "Riot", "", "", "", "0", "0", ""], CouchGames.Line(games[0]).Split('\t'));
    }

    [Theory]
    [InlineData(null, 10, "")]
    [InlineData("", 10, "")]
    [InlineData("  a\tb\r\nc\u0085d\u007f  ", 40, "a b  c d")]
    [InlineData("abcdef", 4, "abcd")]
    [InlineData("\tabcdef", 4, "abcd")]
    public void FieldsHaveNoControlCharactersAndAreCut(string? text, int max, string expected) => Assert.Equal(expected, CouchGames.Field(text, max));

    [Fact]
    public void AFieldIsNeverCutInsideASurrogatePair() => Assert.Equal("ab", CouchGames.Field("ab\U0001F3AEc", 3));

    [Fact]
    public void EachFieldHasItsOwnLimit()
    {
        var long_ = new string('x', 1000);
        var fields = CouchGames.Line(new CouchGame(long_, long_, long_, long_, long_, long_, 0, 0, long_)).Split('\t');
        Assert.Equal([4, 300, 260, 40, 260, 260, 260, 1, 1, 80], fields.Select(f => f.Length));
    }

    // ---- GameClose ----

    [Fact]
    public void AskThenClosedWhenTheGameEnds()
    {
        var c = new GameClose();
        Assert.Equal(GameClose.Step.None, c.Request(0, gameRunning: false));
        Assert.Equal(GameClose.Step.Ask, c.Request(0, true));
        Assert.Equal(GameClose.Step.None, c.Request(10, true));       // already waiting
        Assert.Equal(GameClose.Step.None, c.Tick(5000, true));
        Assert.Equal(GameClose.Step.Closed, c.Tick(6000, false));
        Assert.Equal(GameClose.Step.None, c.Tick(7000, false));       // once
        Assert.False(c.TimedOutNow);
    }

    [Fact]
    public void TimedOutOnceAtTenSecondsThenTheOfferStays()
    {
        var c = new GameClose();
        c.Request(1000, true);
        Assert.Equal(GameClose.Step.None, c.Force(1000, true, false));         // not before TimedOut
        Assert.Equal(GameClose.Step.None, c.Tick(1000 + GameClose.TimeoutMs - 1, true));
        Assert.Equal(GameClose.Step.None, c.Force(1000 + GameClose.TimeoutMs - 1, true, false));
        Assert.Equal(GameClose.Step.TimedOut, c.Tick(1000 + GameClose.TimeoutMs, true));
        Assert.True(c.TimedOutNow);
        Assert.Equal(GameClose.Step.None, c.Tick(50_000, true));               // once
        Assert.Equal(GameClose.Step.None, c.Request(50_000, true));
        Assert.Equal(GameClose.Step.Closed, c.Tick(60_000, false));            // it ended by itself after all
        Assert.False(c.TimedOutNow);
        Assert.Equal(GameClose.Step.None, c.Force(60_000, true, false));
    }

    [Fact]
    public void ForceNeverKillsInExclusiveFullScreenAndTheOfferStays()
    {
        var c = new GameClose();
        c.Request(0, true);
        c.Tick(GameClose.TimeoutMs, true);
        Assert.Equal(GameClose.Step.RefusedFullScreen, c.Force(11_000, true, exclusiveFullScreen: true));
        Assert.True(c.TimedOutNow);
        Assert.Equal(GameClose.Step.None, c.Force(11_500, gameAlive: false, false));
        Assert.Equal(GameClose.Step.Kill, c.Force(12_000, true, false));
        Assert.False(c.TimedOutNow);
        Assert.Equal(GameClose.Step.None, c.Force(12_100, true, false));       // one Kill
        Assert.Equal(GameClose.Step.None, c.Tick(12_200, true));
        Assert.Equal(GameClose.Step.Closed, c.Tick(12_500, false));
    }

    [Fact]
    public void ResetDismissesTheOffer()
    {
        var c = new GameClose();
        c.Request(0, true);
        c.Tick(GameClose.TimeoutMs, true);
        c.Reset();
        Assert.False(c.TimedOutNow);
        Assert.Equal(GameClose.Step.None, c.Force(20_000, true, false));
        Assert.Equal(GameClose.Step.None, c.Tick(20_000, false));
        Assert.Equal(GameClose.Step.Ask, c.Request(20_000, true));
    }

    /// <summary>Every sequence of up to 6 operations: Kill comes only from Force, after a TimedOut in the same request, with the game alive
    /// and no exclusive full screen; Request and Tick never give it.</summary>
    [Fact]
    public void KillOnlyEverComesFromAForceAfterTimedOut()
    {
        const int Ops = 9, Length = 6;
        var sequences = 0;
        for (var code = 0; code < (int)Math.Pow(Ops, Length); code++)
        {
            var c = new GameClose();
            long now = 0;
            var timedOut = false;
            for (int i = 0, rest = code; i < Length; i++, rest /= Ops)
            {
                var op = rest % Ops;
                var step = op switch
                {
                    0 => c.Request(now, true), 1 => c.Request(now, false),
                    2 => c.Tick(now, true), 3 => c.Tick(now, false),
                    4 => c.Force(now, true, false), 5 => c.Force(now, true, true), 6 => c.Force(now, false, false),
                    7 => GameClose.Step.None, // ten seconds pass
                    _ => Reset(c),
                };
                if (op == 7) now += GameClose.TimeoutMs;
                if (op != 4) Assert.NotEqual(GameClose.Step.Kill, step);
                if (step == GameClose.Step.Kill) { Assert.True(timedOut); timedOut = false; }
                if (op == 5) Assert.NotEqual(GameClose.Step.Kill, step);
                if (step == GameClose.Step.TimedOut) timedOut = true;
                if (step is GameClose.Step.Closed or GameClose.Step.Ask || op == 8) timedOut = false;
                Assert.Equal(timedOut, c.TimedOutNow);
            }
            sequences++;
        }
        Assert.Equal(531441, sequences);

        static GameClose.Step Reset(GameClose c) { c.Reset(); return GameClose.Step.None; }
    }

    /// <summary>What "Close the game" may touch: a program from that game's own folder, or its own program file. A game's name on a
    /// program somewhere else is not enough.</summary>
    [Fact]
    public void ClosingTakesOnlyAProgramFromTheGamesOwnFolder_OrItsOwnProgramFile()
    {
        var kart = new LibraryGame { Id = "added:kart", Name = "Pixel Kart", Folder = @"D:\Games\Pixel Kart", Exe = @"D:\Games\Pixel Kart\kart.exe" };
        var mod = new LibraryGame { Id = "added:mod", Name = "Kart Mod", Folder = @"D:\Games\Pixel Kart\Mod" };
        var loose = new LibraryGame { Id = "added:loose", Name = "Loose", Exe = @"D:\Tools\loose.exe" }; // no folder of its own
        LibraryGame[] games = [kart, mod, loose];
        Assert.True(CouchRunning.IsOf(games, kart, @"D:\Games\Pixel Kart\bin\kart-game.exe"));
        Assert.True(CouchRunning.IsOf(games, kart, @"d:\games\pixel kart\KART.EXE"));
        Assert.False(CouchRunning.IsOf(games, kart, @"D:\Games\Pixel Kart\Mod\mod.exe"));   // the deepest folder's game has it
        Assert.True(CouchRunning.IsOf(games, mod, @"D:\Games\Pixel Kart\Mod\mod.exe"));
        Assert.False(CouchRunning.IsOf(games, kart, @"D:\Elsewhere\kart.exe"));             // the same name, somewhere else
        Assert.False(CouchRunning.IsOf(games, kart, @"D:\Games\Pixel Kart 2\kart.exe"));
        Assert.True(CouchRunning.IsOf(games, loose, @"D:\Tools\loose.exe"));
        Assert.False(CouchRunning.IsOf(games, loose, @"D:\Tools\other.exe"));
        Assert.False(CouchRunning.IsOf(games, mod, @"D:\Tools\loose.exe"));                 // a game without a program file has none
    }

    // ---- CouchPace ----

    static CouchVerb Profile(int index) => new(CouchVerbKind.Profile, "", index);
    static CouchVerb Gamemode(int on) => new(CouchVerbKind.Gamemode, "", on);

    [Theory]
    [InlineData(CouchVerbKind.Ready, 0)]
    [InlineData(CouchVerbKind.Left, 0)]
    [InlineData(CouchVerbKind.Shown, CouchPace.LightMs)]
    [InlineData(CouchVerbKind.Volume, CouchPace.LightMs)]
    [InlineData(CouchVerbKind.Mute, CouchPace.LightMs)]
    [InlineData(CouchVerbKind.Output, CouchPace.LightMs)]
    [InlineData(CouchVerbKind.Open, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Play, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Back, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.CloseGame, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.ForceClose, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Gamemode, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Profile, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Power, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.GameBarClose, CouchPace.HeavyMs)]
    [InlineData(CouchVerbKind.Frames, CouchPace.HeavyMs)] // a line in the log: no more than two a second, whoever sends them
    public void HowOftenEachKindIsDone(CouchVerbKind kind, int everyMs)
    {
        Assert.Equal((50, 500), (CouchPace.LightMs, CouchPace.HeavyMs));
        Assert.Equal(everyMs, CouchPace.IntervalMs(kind));
        var pace = new CouchPace();
        Assert.True(pace.Take(new CouchVerb(kind), 1000));
        Assert.Equal(everyMs == 0, pace.Take(new CouchVerb(kind), 1000));           // the app's own state is never held back
        if (everyMs == 0) return;
        Assert.False(pace.Take(new CouchVerb(kind), 1000 + everyMs - 1));
        Assert.True(pace.Take(new CouchVerb(kind), 1000 + everyMs));                // and the ones that waited are passed over
        Assert.Empty(pace.Due(long.MaxValue / 2));
    }

    [Fact]
    public void TheFirstOfEachKindIsDoneAtOnce_KindsDontHoldEachOtherBack()
    {
        var pace = new CouchPace();
        foreach (var kind in Enum.GetValues<CouchVerbKind>()) Assert.True(pace.Take(new CouchVerb(kind), 0), kind.ToString());
        Assert.Null(pace.WaitMs(0));
        Assert.Empty(pace.Due(10_000));
    }

    /// <summary>A direction held on the profile sends one every <see cref="PadNavigator.RepeatMs"/>: the engine changes it once every
    /// half second and ends on the last one sent, however many came.</summary>
    [Fact]
    public void AHeldDirection_IsDoneEveryHalfSecond_AndEndsOnItsLastValue()
    {
        var pace = new CouchPace();
        var done = new List<int>();
        long now = 0;
        for (var i = 1; i <= 20; i++, now += PadNavigator.RepeatMs)
        {
            done.AddRange(pace.Due(now).Select(v => v.Value));
            if (pace.Take(Profile(i), now)) done.Add(i);
        }
        now -= PadNavigator.RepeatMs; // 2090: the last one was sent then, 60 ms before its turn
        Assert.Equal(new[] { 1, 5, 10, 15 }, done);
        Assert.Equal(60, pace.WaitMs(now));
        Assert.Empty(pace.Due(now + 59));
        Assert.Equal(new[] { Profile(20) }, pace.Due(now + 60));
        Assert.Null(pace.WaitMs(now + 60));
        Assert.Empty(pace.Due(now + 10_000));                                       // done once
    }

    [Fact]
    public void TheVolumeFollowsAHeldDirection_StepByStep()
    {
        var pace = new CouchPace();
        for (var i = 0; i < 30; i++) Assert.True(pace.Take(new CouchVerb(CouchVerbKind.Volume, "", i), i * PadNavigator.RepeatMs));
        Assert.False(pace.Take(new CouchVerb(CouchVerbKind.Volume, "", 99), 29 * PadNavigator.RepeatMs + 10)); // faster than any hand
        Assert.Equal(40, pace.WaitMs(29 * PadNavigator.RepeatMs + 10));
    }

    [Fact]
    public void WhatWaits_IsDoneInTheOrderOfTheList_EachKindAtItsOwnTime()
    {
        var pace = new CouchPace();
        Assert.True(pace.Take(Profile(1), 0));
        Assert.True(pace.Take(Gamemode(1), 100));
        Assert.False(pace.Take(Profile(2), 200));
        Assert.False(pace.Take(Gamemode(0), 300));
        Assert.False(pace.Take(Profile(3), 400));                                   // takes the place of the 2 that waited
        Assert.Equal(100, pace.WaitMs(400));                                        // the profile's turn, at 500
        Assert.Equal(new[] { Profile(3) }, pace.Due(599));
        Assert.Equal(new[] { Gamemode(0) }, pace.Due(600));
        Assert.False(pace.Take(Profile(4), 1098));                                  // the 3 was done at 599
        Assert.False(pace.Take(Gamemode(1), 1099));
        Assert.Equal(new[] { Gamemode(1), Profile(4) }, pace.Due(1100));
    }

    /// <summary>Leaving the couch does what was last chosen before it closes, once; that counts as done for what comes after.</summary>
    [Fact]
    public void LeavingTheCouch_DoesWhatWaits()
    {
        var pace = new CouchPace();
        pace.Take(Gamemode(1), 0);
        Assert.False(pace.Take(Gamemode(0), 100));
        Assert.Empty(pace.Due(150));
        Assert.Equal(new[] { Gamemode(0) }, pace.Due(150, all: true));
        Assert.Empty(pace.Due(150, all: true));
        Assert.False(pace.Take(Gamemode(1), 649));                                  // half a second from when it was done, at 150
        Assert.Equal(new[] { Gamemode(1) }, pace.Due(650));
    }

    [Fact]
    public void AnAppThatIsGone_LeavesNothingWaiting()
    {
        var pace = new CouchPace();
        pace.Take(Profile(1), 0);
        pace.Take(Profile(2), 10);
        pace.Reset();
        Assert.Null(pace.WaitMs(20));
        Assert.Empty(pace.Due(10_000, all: true));
        Assert.True(pace.Take(Profile(3), 20));
    }
}
