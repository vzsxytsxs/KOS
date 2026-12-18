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
        Assert.Equal(CouchAction.None, CouchLogic.OnHold(new CouchScene(enabled, shown, inFront)));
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
}
