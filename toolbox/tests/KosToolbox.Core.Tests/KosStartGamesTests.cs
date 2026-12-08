using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's games (shell\start\StartCore.cpp): KOS Engine's library cache (games.json) read as untrusted text, games in the search,
/// a pinned game in start.json, and Play built with GameLaunch's own rules (governor\src\KosGovernor.Core\Games\GameLaunch.cs).
/// </summary>
public partial class KosStartCoreTests
{
    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartParseGames(string json, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartGameLaunch(string json, string id, string files, char[] output, int length);

    const int Game = 5;

    /// <summary>games.json as KOS Engine writes it (GovernorJson: PascalCase names, null fields left out).</summary>
    static string Library(params object[] games) => JsonSerializer.Serialize(new Dictionary<string, object> { ["Version"] = 1, ["Updated"] = "2026-12-08T10:00:00Z", ["Games"] = games, ["Launchers"] = new[] { "Steam" } });

    static Dictionary<string, object?> G(string id, string name = "A game", string launcher = "Steam", string folder = @"C:\Games\A", string? exe = null, string? launchData = null)
    {
        var g = new Dictionary<string, object?> { ["Id"] = id, ["Launcher"] = launcher, ["Name"] = name, ["Folder"] = folder, ["Programs"] = Array.Empty<string>() };
        if (exe is not null) g["Exe"] = exe;
        if (launchData is not null) g["LaunchData"] = launchData;
        return g;
    }

    /// <summary>The parsed games, each as its id, name, launcher, folder, exe, cover, icon and launch data.</summary>
    static string[][] Games(string json)
    {
        var buffer = new char[4 << 20];
        var n = KosStartParseGames(json, buffer, buffer.Length);
        Assert.True(n >= 0, $"parse returned {n}");
        var lines = new string(buffer, 0, Array.IndexOf(buffer, '\0')).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(n, lines.Length);
        return lines.Select(l => l.Split('\t')).ToArray();
    }

    [Fact]
    public void Games_AreReadFromTheEnginesCache()
    {
        var full = G("steam:730", "Counter-Strike 2", "Steam", @"D:\Steam\steamapps\common\CS2", @"D:\Steam\steamapps\common\CS2\game\bin\win64\cs2.exe");
        full["Cover"] = @"C:\Steam\appcache\librarycache\730\library_600x900.jpg";
        full["Icon"] = @"C:\Steam\steam\games\730.ico";
        full["LastPlayed"] = "2026-12-01T20:00:00Z";
        full["Storage"] = "steam://open/storage";
        var games = Games(Library(full, G("epic:Fortnite", "Fortnite", "Epic", launchData: "fn:4fe75bbc5a674f4f9b356b5c90567da5:Fortnite")));
        Assert.Equal(2, games.Length);
        Assert.Equal(["steam:730", "Counter-Strike 2", "Steam", @"D:\Steam\steamapps\common\CS2", @"D:\Steam\steamapps\common\CS2\game\bin\win64\cs2.exe",
            @"C:\Steam\appcache\librarycache\730\library_600x900.jpg", @"C:\Steam\steam\games\730.ico", ""], games[0]);
        Assert.Equal("fn:4fe75bbc5a674f4f9b356b5c90567da5:Fortnite", games[1][7]);
    }

    [Fact]
    public void Games_OddEntriesAreSkipped_OddFieldsAreEmpty_EachIdOnce()
    {
        var wrongExe = G("steam:2", "Two");
        wrongExe["Exe"] = 42;                                  // a field of another type: empty, the game stays
        var longCover = G("steam:3", "Three");
        longCover["Cover"] = @"C:\" + new string('x', 300);   // past the path cap: empty
        var noName = G("steam:4", "");                        // a game needs an id, a name and a launcher
        var numberName = G("steam:5");
        numberName["Name"] = 5;
        var longId = G("added:" + new string('a', 400));
        var games = Games(Library(G("steam:1", "One"), wrongExe, longCover, noName, numberName, longId, "a string", 7, new[] { 1 }, G("STEAM:1", "One again")));
        Assert.Equal(["steam:1", "steam:2", "steam:3"], games.Select(g => g[0]));
        Assert.Equal("", games[1][4]);
        Assert.Equal("", games[2][5]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"Games\":[{\"Id\":\"steam:1\",\"Name\":\"A\",\"Launcher\":\"Steam\"}]}")]               // no version
    [InlineData("{\"Version\":2,\"Games\":[{\"Id\":\"steam:1\",\"Name\":\"A\",\"Launcher\":\"Steam\"}]}")]  // a later format isn't guessed at
    [InlineData("{\"Version\":\"1\",\"Games\":[{\"Id\":\"steam:1\",\"Name\":\"A\",\"Launcher\":\"Steam\"}]}")]
    [InlineData("{\"Version\":1,\"Games\":{\"Id\":\"steam:1\"}}")]
    [InlineData("{\"Version\":1,\"Games\":[{\"Id\":\"steam:1\",\"Name\":\"A\",\"Launcher\":\"Steam\"}]")]  // cut short
    // Nested deeper than the file ever is: refused before the parser sees it.
    [InlineData("{\"Version\":1,\"Games\":[{\"Id\":\"steam:1\",\"Name\":\"A\",\"Launcher\":\"Steam\",\"Programs\":[[[[[[[]]]]]]]}]}")]
    public void Games_AFileThatIsntTheLibrary_HasNoGames(string json) => Assert.Empty(Games(json));

    [Fact]
    public void Games_AHugeOrDeepFile_HasNoGames_AndAtMost2000AreRead()
    {
        var valid = Library(G("steam:1"));
        Assert.Single(Games(valid));
        Assert.Empty(Games(valid + new string(' ', 16 << 20))); // past 16 MB, even when it parses
        Assert.Empty(Games("{\"Version\":1,\"Games\":[" + new string('[', 200000) + new string(']', 200000) + "]}"));
        Assert.Equal(2000, Games(Library(Enumerable.Range(0, 2500).Select(i => (object)G($"steam:{i}", $"Game {i}")).ToArray())).Length);
    }

    [Fact]
    public void Ranking_AGameIsFoundByAPartOfItsName_RightAfterTheApps()
    {
        Assert.Equal(["Counter-Strike 2"], Rank("strike", ("Counter-Strike 2", "", Game), ("Calculator", "", App)));
        Assert.Equal(["Counter-Strike 2"], Rank("ounter", ("Counter-Strike 2", "", Game), ("Calculator", "", App)));
        // A tie goes app, game, setting; a better match still wins whatever its kind.
        Assert.Equal(["Steam", "Stardew Valley", "Storage", "Rust Stories"], Rank("st", ("Storage", "", Setting), ("Rust Stories", "", Game), ("Stardew Valley", "", Game), ("Steam", "", App)));
    }

    [Fact]
    public void Pins_AGameIsPinnedByItsId_AndOnlyAKnownLaunchersId()
    {
        var c = Normalize("{\"version\":1,\"pins\":[\"game:steam:730\",\"game:added:c:\\\\games\\\\x.exe\",\"game:foo\",\"game:\",\"game:steam:\",\"game:riot:a.b\\u0007\",\"KOS Toolbox\",\"game:steam:730\"]}");
        Assert.Equal(["game:steam:730", @"game:added:c:\games\x.exe", "KOS Toolbox"], c.Pins);
        // Written back as read: the pin survives another round.
        Assert.Equal(c.Pins, Normalize(JsonSerializer.Serialize(new { version = 1, pins = c.Pins })).Pins);
    }

    /// <summary>The toolbox keeps a game pin as KOS Start does: its layout and animations writes, and a .kosprofile's import.</summary>
    [Fact]
    public void Pins_AGamePinSurvivesTheToolbox_AndAProfileKeepsWhatKosStartKeeps()
    {
        string[] pins = ["game:steam:730", @"game:added:c:\games\x.exe", "game:foo", "game:", "game:epic:", "game:riot:a.b\u0007", "game:gog:1\u0085", "KOS Toolbox"];
        var file = JsonSerializer.Serialize(new { version = 1, pins });
        var kosStart = Normalize(file).Pins;
        Assert.Equal(["game:steam:730", @"game:added:c:\games\x.exe", "KOS Toolbox"], kosStart);
        var (json, _, skipped) = Profiles.StartProfile.Plan(JsonSerializer.Serialize(new { pins }), null);
        Assert.Equal(kosStart, System.Text.Json.Nodes.JsonNode.Parse(json!)!["pins"]!.AsArray().Select(n => (string)n!));
        Assert.Equal(5, skipped.Count(s => s.What == "pins")); // each one dropped is said
        var written = Settings.StartMenus.WithAnimations(Settings.StartMenus.WithLayout(JsonSerializer.Serialize(new { version = 1, pins = kosStart }), "B1"), "off");
        Assert.Equal(kosStart, Normalize(written).Pins);
        Assert.Equal(kosStart, Normalize(Profiles.StartProfile.Plan(Profiles.StartProfile.Export(written)!, null).NewJson!).Pins);
    }

    static string? Play(Dictionary<string, object?> game, string files = "")
    {
        var buffer = new char[4096];
        var n = KosStartGameLaunch(Library(game), (string)game["Id"]!, files, buffer, buffer.Length);
        Assert.True(n >= -1, $"launch returned {n}");
        return n < 0 ? null : new string(buffer, 0, n);
    }

    [Fact]
    public void Play_EachLaunchersOwnWay()
    {
        Assert.Equal("uri\nsteam://rungameid/730", Play(G("steam:730")));
        Assert.Equal("uri\ncom.epicgames.launcher://apps/fn%3A4fe75bbc%3AFortnite?action=launch&silent=true", Play(G("epic:Fortnite", launchData: "fn:4fe75bbc:Fortnite")));
        Assert.Equal("uri\norigin2://game/launch?offerIds=Origin.OFR.50.0001&autoDownload=1", Play(G("ea:Origin.OFR.50.0001")));
        Assert.Equal("uri\nuplay://launch/635", Play(G("ubisoft:635")));
        // Riot's client and a GOG program run directly: real files, owned by the Administrators group (the elevated test made them)
        var dir = Directory.CreateTempSubdirectory("kos-play-").FullName;
        try
        {
            string Make(string relative) { var p = Path.Combine(dir, relative); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, []); return p; }
            var riot = Make(@"Riot Client\RiotClientServices.exe");
            Assert.Equal($"run\n{riot}\n--launch-product=valorant --launch-patchline=live", Play(G("riot:valorant.live", launchData: riot), riot));
            var gog = Make(@"GOG Games\Witcher 3\bin\x64\witcher3.exe");
            Assert.Equal($"run\n{gog}\n", Play(G("gog:1207664663", folder: Path.Combine(dir, @"GOG Games\Witcher 3"), exe: gog), gog));
            var acl = new FileInfo(riot).GetAccessControl();                     // the same file owned by the account itself: another account's
            acl.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User!);
            new FileInfo(riot).SetAccessControl(acl);
            Assert.Null(Play(G("riot:valorant.live", launchData: riot), riot));
        }
        finally { Directory.Delete(dir, true); }
        Assert.Equal("run\nD:\\Games\\Ünï\\Game.exe\n", Play(G("added:d:\\games\\ünï\\game.exe", exe: @"D:\Games\Ünï\Game.exe"), @"D:\Games\Ünï\Game.exe"));
    }

    [Fact]
    public void Play_IsNotOffered_ForAnIdOrDataOutsideTheRules()
    {
        // Ids: only the patterns GameLaunch knows.
        Assert.Null(Play(G("steam:12345678901")));
        Assert.Null(Play(G("steam:73a")));
        Assert.Null(Play(G("steam:730 ")));
        Assert.Null(Play(G("steam:730&x=1")));
        Assert.Null(Play(G("ubisoft:x")));
        Assert.Null(Play(G("ea:a&b")));
        Assert.Null(Play(G("ea:" + new string('a', 65))));
        Assert.Null(Play(G("battlenet:1")));
        // Riot's client and GOG programs below are real files the Administrators group owns (made by the elevated test), so each case
        // is refused by the rule it names, not by the owner check
        var dir = Directory.CreateTempSubdirectory("kos-noplay-").FullName;
        try { Refused(dir); }
        finally { Directory.Delete(dir, true); }
        // Added: the program is the one the id names, local, an .exe, and exists.
        Assert.Null(Play(G(@"added:c:\games\x\other.exe", exe: @"C:\Games\X\game.exe"), @"C:\Games\X\game.exe"));
        Assert.Null(Play(G(@"added:c:\games\x\game.bat", exe: @"C:\Games\X\game.bat"), @"C:\Games\X\game.bat"));
        Assert.Null(Play(G(@"added:\\srv\s\game.exe", exe: @"\\srv\s\game.exe"), @"\\srv\s\game.exe"));
        Assert.Null(Play(G(@"added:c:\games\x\game.exe", exe: @"C:\Games\X\game.exe")));
        Assert.Null(Play(G(@"added:c:\games\x\game.exe")));
    }

    static void Refused(string dir)
    {
        string Make(string relative) { var p = Path.Combine(dir, relative); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, []); return p; }
        var riot = Make(@"Riot Games\Riot Client\RiotClientServices.exe");
        var evil = Make(@"Riot Games\Evil.exe");
        var witcher = Path.Combine(dir, @"GOG Games\Witcher");
        var inWitcher = Make(@"GOG Games\Witcher\w.exe");
        var inWitcherX = Make(@"GOG Games\WitcherX\w.exe");
        var bat = Make(@"GOG Games\Witcher\run.bat");
        var outside = Make("evil.exe");
        Assert.Equal($"run\n{inWitcher}\n", Play(G("gog:1", folder: witcher, exe: inWitcher), inWitcher)); // the control: these files pass
        Assert.NotNull(Play(G("riot:valorant.live", launchData: riot), riot));
        Assert.Null(Play(G("gog:1234567890123456", folder: witcher, exe: inWitcher), inWitcher));
        // Epic: the launch data must be namespace:item:app, each plain, and its app the id's.
        Assert.Null(Play(G("epic:Fortnite", launchData: "fn:4fe75bbc:Other")));
        Assert.Null(Play(G("epic:Fortnite", launchData: "fn:4fe75bbc:x:Fortnite")));
        Assert.Null(Play(G("epic:Fortnite", launchData: "fn%26x:4fe75bbc:Fortnite")));
        Assert.Null(Play(G("epic:Fortnite")));
        // Riot: the client is RiotClientServices.exe itself, a local full path as written, and it exists.
        Assert.Null(Play(G("riot:valorant.live", launchData: riot)));                                             // not a file KOS Start was told exists
        Assert.Null(Play(G("riot:valorant.live", launchData: evil), evil));
        Assert.Null(Play(G("riot:valorant.live", launchData: @"\\server\share\RiotClientServices.exe"), @"\\server\share\RiotClientServices.exe"));
        var slashes = riot.Replace('\\', '/');                                                                     // the same file, written with /
        Assert.Null(Play(G("riot:valorant.live", launchData: slashes), slashes));
        var dots = Path.Combine(dir, @"Riot Games\Riot Client\..\Riot Client\RiotClientServices.exe");             // the same file, through ".."
        Assert.Null(Play(G("riot:valorant.live", launchData: dots), dots));
        Assert.Null(Play(G("riot:Valorant.live", launchData: riot), riot));
        Assert.Null(Play(G("riot:valorant.live.x", launchData: riot), riot));
        // GOG: the program is inside the game's folder (a whole folder name), local, an .exe, and exists.
        Assert.Null(Play(G("gog:1", folder: witcher, exe: inWitcherX), inWitcherX));
        var up = Path.Combine(witcher, @"..\..\evil.exe");
        Assert.Null(Play(G("gog:1", folder: witcher, exe: up), up));
        Assert.Null(Play(G("gog:1", folder: witcher, exe: bat), bat));
        Assert.Null(Play(G("gog:1", folder: witcher, exe: inWitcher)));
        Assert.Null(Play(G("gog:1", folder: @"C:\", exe: @"C:\w.exe"), @"C:\w.exe"));                              // a drive root is never a game's folder
        Assert.Equal($"run\n{outside}\n", Play(G("gog:1", folder: dir, exe: outside), outside));                     // (the same shape one folder down passes)
    }

    [Fact]
    public void Play_NeedsTheGameInTheLibrary()
    {
        var buffer = new char[256];
        Assert.Equal(-1, KosStartGameLaunch(Library(G("steam:730")), "steam:440", "", buffer, buffer.Length));
        Assert.Equal(-2, KosStartGameLaunch(Library(G("steam:730")), "steam:730", "", buffer, 5)); // too small a buffer: refused, not cut
    }
}
