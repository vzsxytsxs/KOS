using System.Text.RegularExpressions;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Couch mode between the engine and KosCouch.exe: what the app may ask (a closed list, every value checked), the lines the
/// engine sends, which game runs now, the couch coming back when the game it stepped aside for closed, and the app's texts.</summary>
public sealed class CouchProtocolTests
{
    // ---- what the app may ask ----

    [Theory]
    [InlineData("ready", CouchVerbKind.Ready, "", 0)]
    [InlineData("shown", CouchVerbKind.Shown, "", 0)]
    [InlineData("left", CouchVerbKind.Left, "", 0)]
    [InlineData("open", CouchVerbKind.Open, "", 0)]
    [InlineData("back", CouchVerbKind.Back, "", 0)]
    [InlineData("close-game", CouchVerbKind.CloseGame, "", 0)]
    [InlineData("force-close", CouchVerbKind.ForceClose, "", 0)]
    [InlineData("gamebar-close", CouchVerbKind.GameBarClose, "", 0)]
    [InlineData("play\tsteam:730", CouchVerbKind.Play, "steam:730", 0)]
    [InlineData("play\tadded:C:\\Games\\Pixel Kart\\kart.exe", CouchVerbKind.Play, "added:C:\\Games\\Pixel Kart\\kart.exe", 0)]
    [InlineData("output\t1f2e", CouchVerbKind.Output, "1f2e", 0)]
    [InlineData("volume\t0", CouchVerbKind.Volume, "", 0)]
    [InlineData("volume\t100", CouchVerbKind.Volume, "", 100)]
    [InlineData("mute\t1", CouchVerbKind.Mute, "", 1)]
    [InlineData("gamemode\t0", CouchVerbKind.Gamemode, "", 0)]
    [InlineData("profile\t2", CouchVerbKind.Profile, "", 2)]
    [InlineData("power\tsleep", CouchVerbKind.Power, "sleep", 0)]
    [InlineData("power\trestart", CouchVerbKind.Power, "restart", 0)]
    [InlineData("power\tshutdown", CouchVerbKind.Power, "shutdown", 0)]
    [InlineData("power\tlock", CouchVerbKind.Power, "lock", 0)]
    [InlineData("frames\t120,833,190", CouchVerbKind.Frames, "120,833,190", 0)]
    [InlineData("frames\t0,0,0", CouchVerbKind.Frames, "0,0,0", 0)]
    [InlineData("frames\t12345678,12345678,12345678", CouchVerbKind.Frames, "12345678,12345678,12345678", 0)] // eight digits each, no more
    public void AVerbFromTheList(string line, CouchVerbKind kind, string text, int value) =>
        Assert.Equal(new CouchVerb(kind, text, value), CouchVerb.Parse(line));

    [Theory]
    [InlineData("")]
    [InlineData("format")]                 // not on the list
    [InlineData("Ready")]                  // the list is exact
    [InlineData("ready\t")]                // a verb without a value takes none
    [InlineData("back\tnow")]
    [InlineData("shown\t1")]
    [InlineData("left\t1")]
    [InlineData("open\t1")]
    [InlineData("close-game\tsteam:1")]
    [InlineData("force-close\tsteam:1")]
    [InlineData("gamebar-close\t1")]
    [InlineData("ready\ta\tb")]            // two fields too many: the second isn't read as "no value"
    [InlineData("back\ta\tb")]
    [InlineData("play")]                   // a value is missing
    [InlineData("play\t")]
    [InlineData("play\tsteam:1\textra")]   // a field too many
    [InlineData("play\tsteam\u0007:1")]    // a control character in an id
    [InlineData("volume\t101")]
    [InlineData("volume\t-1")]
    [InlineData("volume\t 5")]
    [InlineData("volume\t5 ")]
    [InlineData("volume\t+5")]
    [InlineData("volume\t0x10")]
    [InlineData("volume\t00005")]          // more digits than any value needs
    [InlineData("volume\tfive")]
    [InlineData("mute\t2")]
    [InlineData("gamemode\t2")]
    [InlineData("profile\t1000")]
    [InlineData("power\thibernate")]
    [InlineData("power\tSleep")]
    [InlineData("power\t")]
    [InlineData("frames")]
    [InlineData("frames\t120,833")]            // three numbers, no fewer
    [InlineData("frames\t120,833,190,1")]      // and no more
    [InlineData("frames\t-120,833,190")]       // digits only
    [InlineData("frames\t120, 833,190")]
    [InlineData("frames\t120,,190")]
    [InlineData("frames\t123456789,833,190")]  // eight digits at most
    [InlineData("frames\tmany,833,190")]
    public void AnythingElseIsDroppedWhole(string line) => Assert.Null(CouchVerb.Parse(line));

    /// <summary>What the app counted while something moved on screen becomes one line of the engine's log: the frames a second are
    /// what the screen's refresh rate should be.</summary>
    [Fact]
    public void TheFramesCount_BecomesOneLineOfTheLog_AndNoneWhenNothingMoved()
    {
        Assert.Equal("Couch mode: 120 frames while something moved, 144 a second, 1.6 ms to draw each.", CouchVerb.FramesLine("120,833,190"));
        Assert.Null(CouchVerb.FramesLine("0,833,190"));
        Assert.Null(CouchVerb.FramesLine("120,0,190"));
        Assert.Null(CouchVerb.FramesLine("120,833"));
    }

    [Fact]
    public void AnIdOrALineHasALimit()
    {
        Assert.NotNull(CouchVerb.Parse("play\t" + new string('a', CouchVerb.MaxId)));
        Assert.Null(CouchVerb.Parse("play\t" + new string('a', CouchVerb.MaxId + 1)));
        Assert.Null(CouchVerb.Parse("ready" + new string(' ', CouchVerb.MaxLine)));
    }

    /// <summary>While the couch isn't open the engine takes only "ready" and "open": no game is started or closed, and the sound and the
    /// power aren't touched, for an app the user doesn't have in front of them. The frames count, which the app sends as it leaves
    /// the front, is a line for the log and changes nothing.</summary>
    [Fact]
    public void WhileTheCouchIsntOpen_OnlyReadyAndOpenAreTaken()
    {
        foreach (var kind in Enum.GetValues<CouchVerbKind>())
        {
            Assert.True(new CouchVerb(kind).AllowedWhen(couchOpen: true), kind.ToString());
            Assert.True(new CouchVerb(kind).AllowedWhen(couchOpen: false) == (kind is CouchVerbKind.Ready or CouchVerbKind.Open or CouchVerbKind.Frames), kind.ToString());
        }
    }

    // ---- the engine's lines ----

    static CouchGame Game(string id, string name, string profile = "") => new(id, name, "Steam", "", "", "", 0, 0, profile);

    [Fact]
    public void TheGameOpenNow()
    {
        Assert.Equal("running", CouchLines.Running(null, 123));
        Assert.Equal("running\tsteam:5\tNeon Drift\tSteam\tCompetitive\t1797552540", CouchLines.Running(Game("steam:5", "Neon Drift", "Competitive"), 1797552540));
        Assert.Equal("running\tsteam:5\tNeon Drift\tSteam\t\t0", CouchLines.Running(Game("steam:5", "Neon Drift"), -7)); // no profile of its own; never a negative time
    }

    [Fact]
    public void ANameCanNeverAddAFieldOrALine()
    {
        var line = CouchLines.Running(Game("steam:5", "Neon\tDrift\nquit", "A\tB"), 1);
        Assert.Equal(6, line.Split('\t').Length);
        Assert.DoesNotContain('\n', line);
        Assert.Equal("profiles\t0\tOne Two\tThree", CouchLines.Profiles(0, ["One\tTwo", "Three\r\n"]));
        Assert.Equal("outputs\t0\tid 1\tTV quit", CouchLines.Outputs([("id\t1", "TV\nquit", true)]));
    }

    [Fact]
    public void GamemodeSoundAndBattery()
    {
        Assert.Equal(("gamemode\t1", "gamemode\t0"), (CouchLines.Gamemode(true), CouchLines.Gamemode(false)));
        Assert.Equal(("audio\t70\t0", "audio\t100\t1", "audio\t0\t0"), (CouchLines.Audio(70, false), CouchLines.Audio(250, true), CouchLines.Audio(-3, false)));
        Assert.Equal(new[] { "battery\t-1", "battery\t0", "battery\t3", "battery\t-1" }, new[] { -1, 0, 3, 4 }.Select(CouchLines.Battery));
    }

    [Fact]
    public void TheProfilesAndWhichIsActive()
    {
        Assert.Equal("profiles\t1\tCompetitive\tBalanced\tQuiet", CouchLines.Profiles(1, ["Competitive", "Balanced", "Quiet"]));
        Assert.Equal("profiles\t2\tA\tB\tC", CouchLines.Profiles(9, ["A", "B", "C"])); // an index past the end points at the last
        Assert.Equal("profiles\t0", CouchLines.Profiles(3, []));
        var many = CouchLines.Profiles(40, Enumerable.Range(0, 50).Select(i => "P" + i).ToList()).Split('\t');
        Assert.Equal(2 + CouchLines.MaxProfiles, many.Length);
        Assert.Equal((CouchLines.MaxProfiles - 1).ToString(), many[1]); // the active one is among those sent
    }

    [Fact]
    public void TheOutputsInPairsAndWhichIsTheDefault()
    {
        Assert.Equal("outputs\t1\ta\tHeadphones\tb\tTV (HDMI)\tc\tSpeakers",
            CouchLines.Outputs([("a", "Headphones", false), ("b", "TV (HDMI)", true), ("c", "Speakers", false)]));
        Assert.Equal("outputs\t0", CouchLines.Outputs([]));
        // One without an id or a name is left out, and the default's index is counted among those sent.
        Assert.Equal("outputs\t1\ta\tHeadphones\tc\tSpeakers", CouchLines.Outputs([("a", "Headphones", false), ("", "Nameless id", false), ("b", "", false), ("c", "Speakers", true)]));
        var many = CouchLines.Outputs(Enumerable.Range(0, 30).Select(i => ("id" + i, "Output " + i, i == 29)).ToList()).Split('\t');
        Assert.Equal(2 + 2 * CouchLines.MaxOutputs, many.Length);
        Assert.Equal("0", many[1]);
    }

    // ---- which game runs now ----

    static readonly LibraryGame Kart = new() { Id = "added:kart", Name = "Pixel Kart", Launcher = "Added", Programs = ["kart"] };
    static readonly LibraryGame Drift = new() { Id = "steam:5", Name = "Neon Drift", Launcher = "Steam", Programs = ["drift", "drift-launcher"] };
    static readonly Dictionary<string, LibraryGame> Programs = Engine.LibraryPrograms([Kart, Drift], null);

    const long Epoch = 116444736000000000; // 1970 as a FILETIME
    static ProcessEntry P(int pid, string name, long unixSeconds, int session = 1) => new(pid, 4, name, Epoch + unixSeconds * TimeSpan.TicksPerSecond, 8, 0, session, 0, []);

    [Fact]
    public void NoGameRuns_WhenNoProgramOfTheLibraryDoes()
    {
        Assert.Null(CouchRunning.Find([], 1, Programs, null));
        Assert.Null(CouchRunning.Find([P(10, "explorer.exe", 100), P(11, "notepad.exe", 200)], 1, Programs, "steam:5"));
        Assert.Null(CouchRunning.Find([P(10, "drift.exe", 100, session: 2)], 1, Programs, null)); // another user's session
        Assert.Null(CouchRunning.Find([P(4, "drift.exe", 100)], 1, Programs, null));              // never the system's own pids
    }

    [Fact]
    public void AGamesProcessesAreTakenTogether_SinceTheFirstStarted()
    {
        var found = CouchRunning.Find([P(10, "explorer.exe", 50), P(21, "drift.exe", 1_000_300), P(20, "drift-launcher.exe", 1_000_000)], 1, Programs, null)!;
        Assert.Equal("steam:5", found.Game.Id);
        Assert.Equal(new[] { 20, 21 }, found.Pids.Order());
        Assert.Equal(1_000_000, found.SinceUnix);
    }

    [Fact]
    public void OfTwoGames_TheOneTheCouchOpened_ElseTheOneStartedLast()
    {
        ProcessEntry[] both = [P(20, "drift.exe", 1_000_000), P(30, "kart.exe", 2_000_000)];
        Assert.Equal("added:kart", CouchRunning.Find(both, 1, Programs, null)!.Game.Id);
        Assert.Equal("steam:5", CouchRunning.Find(both, 1, Programs, "steam:5")!.Game.Id);
        Assert.Equal("added:kart", CouchRunning.Find(both, 1, Programs, "epic:gone")!.Game.Id); // the one asked for doesn't run
        Assert.Equal(new[] { 30 }, CouchRunning.Find(both, 1, Programs, null)!.Pids);           // only that game's processes
    }

    [Fact]
    public void OfTwoGamesWithAProgramOfTheSameName_TheOneWhoseFolderItRunsFrom()
    {
        var mars = new LibraryGame { Id = "epic:mars", Name = "Echoes of Mars", Launcher = "Epic", Folder = @"D:\Games\Mars", Programs = ["game"] };
        // a store's game learns its program when it first runs, and never does when another game has that name already
        var drift = new LibraryGame { Id = "steam:5", Name = "Neon Drift", Launcher = "Steam", Folder = @"D:\Games\Neon Drift" };
        var tool = new LibraryGame { Id = "added:tool", Name = "Tool", Launcher = "Added", Folder = @"D:\Tools", Exe = @"D:\Tools\tool.exe", Programs = ["tool"] };
        var other = new LibraryGame { Id = "added:other", Name = "Other", Launcher = "Added", Folder = @"D:\Tools", Exe = @"D:\Tools\other.exe", Programs = ["other"] };
        LibraryGame[] games = [mars, drift, tool, other];
        var programs = Engine.LibraryPrograms(games, null); // "game" is the first game's there
        string Id(ProcessEntry[] processes, string? prefer, Func<int, string?> path) => CouchRunning.Find(processes, 1, programs, prefer, games, path)!.Game.Id;

        ProcessEntry[] one = [P(40, "game.exe", 1_000_000)];
        Assert.Equal("epic:mars", CouchRunning.Find(one, 1, programs, "steam:5")!.Game.Id); // nothing says where it runs from
        Assert.Equal("steam:5", Id(one, "steam:5", _ => @"D:\Games\Neon Drift\bin\game.exe"));
        Assert.Equal("steam:5", Id(one, null, _ => @"D:\Games\Neon Drift\bin\game.exe"));   // also when the couch didn't open it
        Assert.Equal(new[] { 40 }, CouchRunning.Find(one, 1, programs, null, games, _ => @"D:\Games\Neon Drift\game.exe")!.Pids);
        Assert.Equal("epic:mars", Id(one, null, _ => @"D:\Games\Mars\game.exe"));
        Assert.Equal("epic:mars", Id(one, null, _ => @"D:\Elsewhere\game.exe"));            // in no game's folder: the name says, as before
        Assert.Equal("epic:mars", Id(one, null, _ => null));                                // a program file that can't be read
        // two programs added from one folder: each is its own game, though the folder alone names the first
        Assert.Equal("added:other", Id([P(41, "other.exe", 1_000_000)], null, _ => @"D:\Tools\other.exe"));
        // a program no game has is no game's, wherever it runs from
        Assert.Null(CouchRunning.Find([P(42, "notepad.exe", 1_000_000)], 1, programs, null, games, _ => @"D:\Games\Neon Drift\notepad.exe"));
        // the two running at once: each process is its own game's
        ProcessEntry[] both = [P(40, "game.exe", 1_000_000), P(50, "game.exe", 2_000_000)];
        var each = CouchRunning.Find(both, 1, programs, "steam:5", games, pid => pid == 40 ? @"D:\Games\Neon Drift\game.exe" : @"D:\Games\Mars\game.exe")!;
        Assert.Equal(("steam:5", 40), (each.Game.Id, each.Pids.Single()));
    }

    // ---- back when the game closed ----

    [Fact]
    public void TheCouchComesBack_OnceTheGameItOpenedRanAndIsGone()
    {
        var watch = new GameWatch();
        watch.Watch("steam:5", 0, running: false);
        Assert.False(watch.Tick(5_000, false));   // the launcher is still starting it
        Assert.False(watch.Tick(20_000, true));   // it runs
        Assert.False(watch.Tick(600_000, true));
        Assert.False(watch.Tick(601_000, false)); // gone for a second: a launcher handing over leaves such a gap
        Assert.True(watch.Tick(600_000 + GameWatch.GoneMs, false));
        Assert.Null(watch.Id);
        Assert.False(watch.Tick(700_000, false)); // once
    }

    [Fact]
    public void AGapWhileTheLauncherHandsOver_IsNotTheGameClosing()
    {
        var watch = new GameWatch();
        watch.Watch("riot:9", 0, running: false);
        Assert.False(watch.Tick(1_000, true));
        Assert.False(watch.Tick(2_500, false));
        Assert.False(watch.Tick(2_900, true));                       // there again within the gap
        Assert.False(watch.Tick(2_900 + GameWatch.GoneMs - 1, false)); // and the wait starts over from when it was last seen
        Assert.Equal("riot:9", watch.Id);
        Assert.True(watch.Tick(2_900 + GameWatch.GoneMs, false));
    }

    [Fact]
    public void AGameThatNeverStarted_IsForgottenWithoutBringingTheCouchBack()
    {
        var watch = new GameWatch();
        watch.Watch("steam:5", 1_000, running: false);
        Assert.False(watch.Tick(1_000 + GameWatch.StartMs - 1, false));
        Assert.Equal("steam:5", watch.Id);
        Assert.False(watch.Tick(1_000 + GameWatch.StartMs, false));
        Assert.Null(watch.Id);
        Assert.False(watch.Tick(1_000 + GameWatch.StartMs + GameWatch.GoneMs, false));
    }

    [Fact]
    public void GoingBackToAGameThatRuns_WatchesItToo_AndLeavingTheCouchForgetsIt()
    {
        var watch = new GameWatch();
        watch.Watch("steam:5", 10_000, running: true);
        Assert.False(watch.Tick(10_500, false));
        Assert.True(watch.Tick(10_000 + GameWatch.GoneMs, false)); // seen running already: no start to wait for

        watch.Watch("steam:5", 20_000, running: true);
        watch.Forget();
        Assert.False(watch.Tick(90_000, false));
    }

    // ---- the status window ----

    [Fact]
    public void CouchModesStateIsALine()
    {
        var sample = new TaskMeter.Sample(0, 0, new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length]);
        StatusLine Line(EngineFacts f) => EngineStatus.Build(f, sample).Lines.Single(l => l.Name == "Couch mode");
        Assert.Equal(("Off", false), (Line(new()).State, Line(new()).Active));
        Assert.True(Line(new() { Couch = "On" }).Active);
        Assert.True(Line(new() { Couch = "On (the logo button can't be read here: use the button combination)" }).Active);
        Assert.True(Line(new() { Couch = KosToolbox.Core.Text.Txt.CouchWaitingController }).Active); // the third choice with no controller: on, nothing running
        var gaveUp = Line(new() { Couch = "KosCouch.exe kept closing; turn couch mode off and on to try again." });
        Assert.Equal(("KosCouch.exe kept closing; turn couch mode off and on to try again.", false), (gaveUp.State, gaveUp.Active));
    }

    // ---- the app's texts ----

    /// <summary>shell\couch\Text.h: every text has both languages, with the same printf specifiers in the same order, and the file is
    /// plain ASCII (the compiler doesn't read it as UTF-8: an accent typed as itself would show as two wrong letters).</summary>
    [Theory]
    [InlineData("Text.h", 80)]
    [InlineData("TextExtras.h", 30)] // phase 26d's texts
    public void EveryTextOfTheAppHasBothLanguages(string name0, int least)
    {
        var file = Path.Combine(CouchAppTests.ShellFolder, "couch", name0);
        var bytes = File.ReadAllBytes(file);
        Assert.DoesNotContain(bytes, b => b >= 0x80);
        var text = File.ReadAllText(file);
        var pairs = Regex.Matches(text, """inline const Pair (\w+)\{\s*L"((?:[^"\\]|\\.)*)",\s*L"((?:[^"\\]|\\.)*)"\s*\};""");
        Assert.Equal(Regex.Matches(text, "inline const Pair ").Count, pairs.Count); // none is written in a way this test can't read
        Assert.True(pairs.Count >= least, $"only {pairs.Count} texts were found");
        static string[] Specifiers(string s) => Regex.Matches(s, "%[-0-9.]*[a-zA-Z]").Select(m => m.Value).ToArray();
        foreach (Match p in pairs)
        {
            string name = p.Groups[1].Value, en = p.Groups[2].Value, pt = p.Groups[3].Value;
            Assert.True(en.Trim().Length > 0 && pt.Trim().Length > 0, $"{name} is empty in a language");
            Assert.True(Specifiers(en).SequenceEqual(Specifiers(pt)), $"{name}: \"{en}\" and \"{pt}\" take different values");
        }
    }
}
