using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Per-game history: a session's summary from the recorder (FPS from RTSS, temperatures), kept per program with its limits, and
/// the driver/Windows changes marked with the FPS before and after.</summary>
public sealed class GameHistoryTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-history-").FullName;
    string FilePath => Path.Combine(_dir, "game-history.json");
    static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    static GameSessionSummary S(int daysAgo, double? fps, string? driver = "566.36", string? windows = "26200.7000", int minutes = 30) =>
        new() { Start = Now.AddDays(-daysAgo), Minutes = minutes, Fps = fps, Driver = driver, Windows = windows };

    static ProcessEntry P(int pid, string name) => new(pid, 1, name, 1, 8, 0, 1, 0, Array.Empty<ThreadEntry>());

    [Fact]
    public void TheRecorderAveragesTheGamesFpsAndFindsTheLowestOnePercent()
    {
        var r = new SessionRecorder("Default", live: false);
        var readings = new Queue<int>(Enumerable.Range(0, 100).Select(i => i == 7 ? 30 : i == 9 ? 40 : 144));
        var asked = new List<int>();
        r.FpsOf = pid => { asked.Add(pid); return readings.Dequeue(); };
        var snapshot = new[] { P(4, "explorer.exe"), P(20, "cs2.exe") };
        ForceSecond(r);
        for (var i = 0; i < 100; i++)
        {
            r.Tick(snapshot, new CpuUsage(), n => n == "cs2.exe", n => "Counter-Strike 2");
            ForceSecond(r);
        }
        Assert.Equal("cs2", r.Program);
        Assert.All(asked, pid => Assert.Equal(20, pid));
        var (avg, low) = r.Fps()!.Value;
        Assert.Equal((98 * 144 + 30 + 40) / 100.0, avg, 3);
        Assert.Equal(30, low);                                        // 100 readings: the lowest one
        var s = r.Summary(DateTime.Now.AddMinutes(45), "566.36", "26200.7000")!;
        Assert.Equal((45, 30.0, "566.36", "26200.7000"), (s.Minutes, s.Low1, s.Driver, s.Windows));
        Assert.Null(s.CpuTemp);                                       // not measured: not guessed
        // whole minutes, as the session report counts them: 90 s is 1 (rounding says 2); the recorder's clock started when it was made, up to 29 s earlier
        Assert.Equal(1, r.Summary(DateTime.Now.AddSeconds(90), null, null)!.Minutes);
    }

    [Fact]
    public void WithoutRtssOrAGameThereIsNoFpsAndNoEntry()
    {
        var r = new SessionRecorder("Default", live: false) { FpsOf = _ => -1 };
        r.Tick([P(20, "cs2.exe")], new CpuUsage(), n => n == "cs2.exe", n => n);
        ForceSecond(r);
        r.Tick([P(20, "cs2.exe")], new CpuUsage(), n => n == "cs2.exe", n => n);
        Assert.Null(r.Fps());
        Assert.Null(r.Summary(DateTime.Now, null, null)!.Fps);
        var none = new SessionRecorder("Default", live: false);
        none.Tick([P(4, "explorer.exe")], new CpuUsage(), _ => false, n => n);
        Assert.Null(none.Summary(DateTime.Now, null, null));
    }

    [Fact]
    public void AGameThatRestartsIsFollowedToItsNewProcess()
    {
        var r = new SessionRecorder("Default", live: false);
        var asked = new List<int>();
        r.FpsOf = pid => { asked.Add(pid); return 100; };
        ForceSecond(r);
        r.Tick([P(20, "cs2.exe")], new CpuUsage(), n => n == "cs2.exe", n => n);
        ForceSecond(r);
        r.Tick([P(31, "CS2.exe")], new CpuUsage(), n => n.Equals("cs2.exe", StringComparison.OrdinalIgnoreCase), n => n);
        Assert.Equal([20, 31], asked);
    }

    static void ForceSecond(SessionRecorder r) =>
        typeof(SessionRecorder).GetField("_lastMs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(r, Environment.TickCount64 - 2000);

    [Fact]
    public void SessionsAreKeptNewestFirstWithinTheLimits()
    {
        var file = new GameHistoryFile();
        Assert.False(GameHistory.Add(file, "cs2", S(0, 100, minutes: 0), Now));   // opened and closed: not kept
        Assert.True(GameHistory.Add(file, "cs2.exe", S(400, 100), Now - TimeSpan.FromDays(10)));
        Assert.True(GameHistory.Add(file, "CS2", S(1, 120), Now));
        Assert.Equal([120.0], file.Games["cs2"].Select(s => s.Fps!.Value)); // a year old: dropped
        for (var i = 0; i < GameHistory.PerGame + 5; i++) GameHistory.Add(file, "cs2", S(0, i), Now);
        Assert.Equal(GameHistory.PerGame, file.Games["cs2"].Count);
        Assert.Equal(GameHistory.PerGame + 4, file.Games["cs2"][0].Fps);    // the newest first
        for (var i = 0; i < GameHistory.MaxGames + 3; i++) GameHistory.Add(file, $"game{i}", S(0, 60), Now.AddSeconds(i));
        Assert.Equal(GameHistory.MaxGames, file.Games.Count);
    }

    [Fact]
    public void TheFileRoundTripsAndABadOneReadsAsEmpty()
    {
        var file = new GameHistoryFile();
        GameHistory.Add(file, "cs2", S(1, 144.5), Now);
        GameHistory.Save(file, FilePath);
        var back = GameHistory.Load(FilePath);
        Assert.Equal(144.5, back.Games["CS2"].Single().Fps);           // looked up without case
        Assert.Single(GameHistory.For(back, ["cs2.exe", "CS2"]));      // a program named twice: once
        File.WriteAllText(FilePath, "{ not json");
        Assert.Empty(GameHistory.Load(FilePath).Games);
        Assert.Empty(GameHistory.Load(Path.Combine(_dir, "missing.json")).Games);
    }

    [Fact]
    public void ADriverChangeIsMarkedWithTheFpsBeforeAndAfter()
    {
        var newestFirst = new List<GameSessionSummary>
        {
            S(1, 100, driver: "571.02"), S(2, 104, driver: "571.02"),
            S(3, 140), S(4, 144), S(5, 142), S(6, 140, windows: "26200.6900"),
        };
        var marks = GameHistory.Marks(newestFirst);
        Assert.Equal(2, marks.Count);
        var driver = marks[0];                                         // newest first
        Assert.Equal(("GPU driver", "566.36", "571.02"), (driver.What, driver.From, driver.To));
        Assert.Equal(142, driver.FpsBefore!.Value, 3);                 // the 3 sessions before the change
        Assert.Equal(102, driver.FpsAfter!.Value, 3);
        Assert.True(driver.Dropped);
        var windows = marks[1];
        Assert.Equal(("Windows build", "26200.6900", "26200.7000", 140.0), (windows.What, windows.From, windows.To, windows.FpsBefore!.Value));
        Assert.False(windows.Dropped);

        Assert.False(GameHistory.Marks([S(1, 95, driver: "571.02"), S(2, 100)])[0].Dropped);   // within 10 %
        Assert.Null(GameHistory.Marks([S(1, null, driver: "571.02"), S(2, 100)])[0].FpsAfter); // not measured: no drop claimed
        Assert.Empty(GameHistory.Marks([S(1, 100, driver: null), S(2, 100)]));                 // unknown isn't a change
    }

    [Theory]
    [InlineData("NVIDIA GeForce GTX 1650 SUPER", "565.90")]
    [InlineData(null, "565.90")]
    [InlineData("Other card", "565.90")]
    public void TheDriverOfTheRecordedCardIsReadInNvidiasNumbering(string? gpu, string expected)
    {
        var list = new List<(string, string, string)> { ("Intel(R) UHD Graphics 630", "Intel Corporation", "31.0.101.2125"), ("NVIDIA GeForce GTX 1650 SUPER", "NVIDIA", "32.0.15.6590") };
        Assert.Equal(expected, GameHistory.PickDriver(list, gpu));
        Assert.Equal("31.0.101.2125", GameHistory.PickDriver(list, "Intel(R) UHD Graphics 630"));
        Assert.Null(GameHistory.PickDriver([], gpu));
    }

    [Fact]
    public void ThisPcsDriverAndBuildAreRead()
    {
        Assert.Matches(@"^\d{5}\.\d+$", GameHistory.WindowsBuild());
        Assert.NotEqual("", GameHistory.DriverVersion(null)?.Trim()); // a PC without a display driver (some CI machines) has none
    }
}
