using System.Text.Json;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The couch app's game page on the engine's side (phase 26d), from sample data: a game's sessions as lines, the captures made
/// during them, and the game's own settings read from and written to the entry the toolbox's Games page keeps.
/// </summary>
public sealed class CouchSheetTests
{
    static readonly DateTime Start = new(2026, 12, 18, 21, 0, 0, DateTimeKind.Utc);
    static readonly SheetSettings None = new(0, -1, -1, -1, [], SheetGrey.None);

    static CouchCapture Shot(DateTime local, bool clip = false) =>
        CouchCaptures.Of(clip ? $@"C:\Clips\KOS Replay {local:yyyy-MM-dd HH-mm-ss}.mp4" : $@"C:\Shots\Screenshot {local:yyyy-MM-dd HH-mm-ss}.png", clip)!;

    /// The config as the file keeps it: written and read again with the file's own serializer.
    static GovernorConfig Saved(GovernorConfig config) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;

    [Fact]
    public void AGamesSessions_AreSentNewestFirst_AtMostTwenty_AndOneWithoutDataSaysSo()
    {
        var file = new GameHistoryFile();
        file.Games["game"] = [.. Enumerable.Range(0, 25).Select(i => new GameSessionSummary { Start = Start.AddDays(-i), Minutes = 10 + i })];
        file.Games["game-launcher"] = [new GameSessionSummary { Start = Start.AddHours(1), Minutes = 72, Fps = 143.4, Low1 = 97.6, CpuTemp = 60, GpuTemp = 58, CpuTempMax = 71, GpuTempMax = 68 }];
        var sessions = GameHistory.For(file, ["Game.exe", "game-launcher"]);
        var lines = CouchSheet.Lines("steam:1", sessions, None).Split('\n');
        Assert.Equal(23, lines.Length); // the begin, twenty sessions, the settings, the end
        Assert.Equal(("sheet-begin\tsteam:1", "sheet-end"), (lines[0], lines[^1]));
        var unix = new DateTimeOffset(Start).ToUnixTimeSeconds();
        Assert.Equal($"session\t{unix + 3600}\t72\t143\t98\t71\t68", lines[1]); // the highest temperatures, not the averages
        Assert.Equal($"session\t{unix}\t10\t-1\t-1\t-1\t-1", lines[2]);         // nothing was measured: only when and how long
        Assert.Equal($"session\t{unix - 18 * 86400}\t28\t-1\t-1\t-1\t-1", lines[20]);
        Assert.StartsWith("sheet-settings\t", lines[21]);
        // a session from before the highest temperatures were kept has none to show
        Assert.Equal($"session\t{unix}\t5\t60\t-1\t-1\t-1", CouchSheet.Session(new GameSessionSummary { Start = Start, Minutes = 5, Fps = 60, CpuTemp = 70, GpuTemp = 65 }));
        Assert.Equal(["sheet-begin\tepic:2", "sheet-settings\t0\t0\t-1\t-1\t-1\t-1", "sheet-end"], CouchSheet.Lines("epic:2", [], None).Split('\n')); // never played
    }

    [Fact]
    public void ACapture_IsOfASession_WhenItsNameSaysItWasSavedDuringIt()
    {
        var local = Start.ToLocalTime(); // a capture's name says the local time
        var first = new GameSessionSummary { Start = Start, Minutes = 30 };
        var second = new GameSessionSummary { Start = Start.AddDays(1), Minutes = 10 };
        Assert.True(CouchSheet.In(Shot(local), first));
        Assert.True(CouchSheet.In(Shot(local.AddMinutes(31), clip: true), first)); // a clip saved as the game closed
        Assert.False(CouchSheet.In(Shot(local.AddSeconds(-1)), first));
        Assert.False(CouchSheet.In(Shot(local.AddMinutes(31).AddSeconds(1)), first));

        GameSessionSummary[] sessions = [second, first]; // newest first, as the app was sent them
        CouchCapture[] all = [Shot(local.AddDays(1).AddMinutes(5)), Shot(local.AddHours(5)), Shot(local.AddMinutes(10), clip: true), Shot(local.AddMinutes(20))];
        string[] Names(int which) => [.. all.Where(c => CouchSheet.Of(c, sessions, which)).Select(c => c.Name)];
        Assert.Equal([all[0].Name], Names(0));
        Assert.Equal([all[2].Name, all[3].Name], Names(1));
        Assert.Equal([all[0].Name, all[2].Name, all[3].Name], Names(CouchSheet.AllSessions)); // the game's: another game's five hours later is not
        Assert.Empty(Names(2));  // a place the app was never sent
        Assert.Empty(Names(-1));
        Assert.DoesNotContain(all, c => CouchSheet.Of(c, [], CouchSheet.AllSessions));
    }

    [Fact]
    public void AGamesSettings_AreReadFromAndWrittenToTheEntryTheToolboxKeeps()
    {
        // as the toolbox's Games page saved it: a profile, an FPS limit typed by hand, a vibrance
        var config = new GovernorConfig();
        config.AutoGamemode.PerGame = [new PerGameSettings { Name = "game", Profile = "Competitive", FpsLimit = 75, Vibrance = 62, GpuProfile = "Quiet" }];
        string[] gpus = ["Cool", "Quiet"];
        var now = CouchSheet.Read(Saved(config).AutoGamemode.SettingsFor("Game.exe"), gpus, SheetGrey.None);
        Assert.Equal((75, 1, -1, 62), (now.Fps, now.Gpu, now.Hdr, now.Vibrance));
        Assert.Equal("sheet-settings\t0\t75\t1\t-1\t62\t-1\tCool\tQuiet", CouchSheet.Line(now));

        // each press: one step, kept in the same entry, and nothing else of it touched
        Assert.True(CouchSheet.Press(config, "Game.exe", now, SheetSetting.Fps, up: true));
        Assert.True(CouchSheet.Press(config, "game", now, SheetSetting.Hdr, up: true));
        Assert.True(CouchSheet.Press(config, "game", now, SheetSetting.Vibrance, up: false));
        Assert.True(CouchSheet.Press(config, "game", now, SheetSetting.Gpu, up: false));
        var own = Saved(config).AutoGamemode.SettingsFor("game")!; // what the toolbox reads when its page opens
        Assert.Equal((90, false, 60, "Cool", "Competitive"), (own.FpsLimit, own.Hdr, own.Vibrance, own.GpuProfile, own.Profile));
        Assert.Single(config.AutoGamemode.PerGame!);

        // down to "none of its own" removes the value, and an entry with nothing left is removed (as the toolbox's reset does)
        var bare = new GovernorConfig();
        Assert.True(CouchSheet.Press(bare, "Other.exe", CouchSheet.Read(null, gpus, SheetGrey.None), SheetSetting.Hdr, up: true));
        Assert.Equal(("Other", false), (bare.AutoGamemode.PerGame![0].Name, bare.AutoGamemode.PerGame[0].Hdr)); // named as the toolbox names it
        Assert.True(CouchSheet.Press(bare, "other", CouchSheet.Read(bare.AutoGamemode.SettingsFor("other"), gpus, SheetGrey.None), SheetSetting.Hdr, up: false));
        Assert.Null(bare.AutoGamemode.PerGame);
        // at an end, nothing changes
        Assert.False(CouchSheet.Press(bare, "other", CouchSheet.Read(null, gpus, SheetGrey.None), SheetSetting.Fps, up: false));
        Assert.Null(bare.AutoGamemode.PerGame);
    }

    [Theory]
    [InlineData(SheetSetting.Fps, 0, true, 30)]
    [InlineData(SheetSetting.Fps, 30, false, 0)]
    [InlineData(SheetSetting.Fps, 75, false, 72)]     // a limit typed in the toolbox: to the step below
    [InlineData(SheetSetting.Fps, 360, true, 360)]
    [InlineData(SheetSetting.Fps, 1000, false, 360)]
    [InlineData(SheetSetting.Gpu, -1, true, 0)]
    [InlineData(SheetSetting.Gpu, 1, true, 1)]        // two profiles: the last
    [InlineData(SheetSetting.Gpu, 0, false, -1)]
    [InlineData(SheetSetting.Hdr, -1, true, 0)]
    [InlineData(SheetSetting.Hdr, 1, true, 1)]
    [InlineData(SheetSetting.Hdr, -1, false, -1)]
    [InlineData(SheetSetting.Vibrance, -1, true, 0)]
    [InlineData(SheetSetting.Vibrance, 62, true, 65)]
    [InlineData(SheetSetting.Vibrance, 62, false, 60)]
    [InlineData(SheetSetting.Vibrance, 100, true, 100)]
    [InlineData(SheetSetting.Vibrance, 0, false, -1)]
    public void ASettingsStep(SheetSetting which, int now, bool up, int next) => Assert.Equal(next, CouchSheet.Step(which, now, up, gpus: 2));

    [Theory]
    [InlineData("sheet\tsteam:1", CouchVerbKind.Sheet, 0)]
    [InlineData("game-set\t0", CouchVerbKind.GameSet, 0)]
    [InlineData("game-set\t9", CouchVerbKind.GameSet, 9)]
    [InlineData("game-captures\t0", CouchVerbKind.GameCaptures, 0)]
    [InlineData("game-captures\t19", CouchVerbKind.GameCaptures, 19)]
    [InlineData("game-captures\t99", CouchVerbKind.GameCaptures, 99)]
    public void ThePagesLines_AreTaken_ForACouchThatIsOpen(string line, CouchVerbKind kind, int value)
    {
        var verb = CouchVerb.Parse(line);
        Assert.Equal((kind, value), (verb?.Kind, verb!.Value.Value));
        Assert.False(verb.Value.AllowedWhen(couchOpen: false));
    }

    [Theory]
    [InlineData("sheet")]
    [InlineData("sheet\t")]
    [InlineData("sheet\tsteam:1\tx")]
    [InlineData("sheet\tsteam:\u00071")]
    [InlineData("game-set")]
    [InlineData("game-set\t10")]
    [InlineData("game-set\t-1")]
    [InlineData("game-set\t1,1")]
    [InlineData("game-captures")]
    [InlineData("game-captures\t20")]
    [InlineData("game-captures\t98")]
    [InlineData("game-captures\t100")]
    public void AnythingElseOfThePage_IsRefused(string line) => Assert.Null(CouchVerb.Parse(line));

    [Fact]
    public void WhatIsGrey_IsNotChanged_TheFpsLimitInAntiCheatMode_AndEverythingWithoutTheGamesProgram()
    {
        var config = new GovernorConfig();
        var held = CouchSheet.Read(null, ["Cool"], SheetGrey.FpsHeld | SheetGrey.NoVibrance);
        Assert.Equal((true, false, false, true), (held.IsGrey(SheetSetting.Fps), held.IsGrey(SheetSetting.Gpu), held.IsGrey(SheetSetting.Hdr), held.IsGrey(SheetSetting.Vibrance)));
        Assert.StartsWith("sheet-settings\t18\t", CouchSheet.Line(held));
        Assert.False(CouchSheet.Press(config, "game", held, SheetSetting.Fps, up: true));      // held off by anti-cheat compatibility
        Assert.False(CouchSheet.Press(config, "game", held, SheetSetting.Vibrance, up: true)); // this PC's driver has none
        Assert.Null(config.AutoGamemode.PerGame);
        Assert.True(CouchSheet.Press(config, "game", held, SheetSetting.Hdr, up: true));       // only those are held
        var unknown = CouchSheet.Read(null, ["Cool"], SheetGrey.NoProgram);
        foreach (var which in Enum.GetValues<SheetSetting>())
        {
            Assert.True(unknown.IsGrey(which));
            Assert.False(CouchSheet.Press(new GovernorConfig(), null, unknown, which, up: true));
        }
    }
}
