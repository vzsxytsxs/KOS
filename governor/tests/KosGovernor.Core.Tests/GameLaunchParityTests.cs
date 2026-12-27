using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Start builds Play itself (shell\start\StartCore.cpp, a port of <see cref="GameLaunch.For"/>): the same games through both must
/// give the same command, or none, so the two can't drift apart. Through shell\bin\KosStartCore.dll (shell\build.cmd; CI builds it
/// before the tests). A missing DLL fails: it is never skipped.
/// </summary>
public sealed class GameLaunchParityTests : IDisposable
{
    static readonly string Dll = FindDll();
    readonly string _dir = Directory.CreateTempSubdirectory("kos-parity-").FullName;

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        // above the output folder, else above this source file (a build with --artifacts-path outputs outside the repository)
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "start", "StartCore.cpp"))) return Path.Combine(dir.FullName, "shell", "bin", "KosStartCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static GameLaunchParityTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { } // a file still open: the temp folder is left
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartGameLaunch(string json, string id, string files, char[] output, int length);

    /// <summary>KOS Start's answer in GameLaunch's shape: a link opened through Explorer, or a program and its arguments; null = no Play.</summary>
    static LaunchCommand? Start(LibraryGame game, IEnumerable<string> existing)
    {
        var json = JsonSerializer.Serialize(new GameLibraryFile { Games = [game] }, GovernorJson.Default.GameLibraryFile);
        var buffer = new char[4096];
        var n = KosStartGameLaunch(json, game.Id, string.Join('|', existing), buffer, buffer.Length);
        Assert.True(n >= -1, $"launch returned {n}");
        if (n < 0) return null;
        var parts = new string(buffer, 0, n).Split('\n');
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        return parts[0] == "uri" ? new LaunchCommand(explorer, parts[1]) : new LaunchCommand(parts[1], parts[2]);
    }

    string File_(string relative)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return path;
    }

    /// <summary>The file's owner set to the signed-in account itself (not the Administrators group), as a file another account made.</summary>
    static string UserOwned(string path)
    {
        var acl = new FileInfo(path).GetAccessControl();
        acl.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User!);
        new FileInfo(path).SetAccessControl(acl);
        return path;
    }

    [Fact]
    public void KosStartAndTheEngineBuildTheSamePlay()
    {
        var riot = File_(@"Riot Games\Riot Client\RiotClientServices.exe");
        var gog = File_(@"GOG Games\Witcher 3\bin\x64\witcher3.exe");
        var added = File_(@"Games\Ünï\Game.exe");
        var outside = File_(@"Elsewhere\game.exe");
        var bnet = File_(@"Battle.net\Battle.net.exe");
        var gta = File_(@"Rockstar Games\Grand Theft Auto V\PlayGTAV.exe");
        var minecraft = File_(@"Minecraft Launcher\MinecraftLauncher.exe");
        var userBnet = UserOwned(File_(@"Planted\Battle.net\Battle.net.exe"));
        var userRiot = UserOwned(File_(@"Planted\Riot Client\RiotClientServices.exe"));
        var userGog = UserOwned(File_(@"GOG Games\Witcher 3\bin\x64\planted.exe"));
        var files = new[] { riot, gog, added, outside, userRiot, userGog, bnet, gta, minecraft, userBnet };
        Assert.Null(KosToolbox.Core.Persistence.AdminFolder.OwnerProblem(riot));   // made by the elevated test: the Administrators group owns it
        Assert.NotNull(KosToolbox.Core.Persistence.AdminFolder.OwnerProblem(userRiot));
        LibraryGame G(string id, string? exe = null, string? data = null, string folder = @"C:\Games\A") => new() { Id = id, Name = "A game", Launcher = "X", Folder = folder, Exe = exe, LaunchData = data };
        var cases = new List<LibraryGame>
        {
            G("steam:730"), G("steam:12345678901"), G("steam:73a"), G("steam:"),
            G("epic:Fortnite", data: "fn:4fe75bbc:Fortnite"), G("epic:Fortnite", data: "fn:4fe75bbc:Other"), G("epic:Fortnite", data: "fn:4fe75bbc"),
            G("epic:Fort nite", data: "fn:4fe75bbc:Fort nite"), G("epic:Fortnite", data: "fn/x:4fe75bbc:Fortnite"),
            G("ea:Origin.OFR.50.0001"), G("ea:Origin OFR"), G("ea:a&b=c"),
            G("ubisoft:635"), G("ubisoft:63a"),
            G("riot:valorant.live", data: riot), G("riot:league_of_legends.pbe", data: riot), G("riot:Valorant.live", data: riot),
            G("riot:valorant.live", data: outside), G("riot:valorant.live", data: @"\\server\share\RiotClientServices.exe"),
            G("gog:1207664663", exe: gog, folder: Path.Combine(_dir, @"GOG Games\Witcher 3")), G("gog:1207664663", exe: outside, folder: Path.Combine(_dir, @"GOG Games\Witcher 3")),
            G("gog:12a", exe: gog, folder: Path.Combine(_dir, @"GOG Games\Witcher 3")), G("gog:1207664663", exe: Path.Combine(_dir, @"GOG Games\Witcher 3\missing.exe"), folder: Path.Combine(_dir, @"GOG Games\Witcher 3")),
            G(GameLibrary.AddedId(added), exe: added), G(GameLibrary.AddedId(added), exe: outside), G(GameLibrary.AddedId(outside) + "x", exe: outside),
            G("battlenet:wow"), G("xbox:halo"), G(""),
            G("battlenet:hs_beta", data: "WTCG:" + bnet), G("battlenet:newgame", data: ":" + bnet), G("battlenet:hs_beta", data: bnet), G("battlenet:hs_beta", data: "W TCG:" + bnet), G("battlenet:hs_beta", data: "WTCG:" + outside),
            G("battlenet:HS", data: "WTCG:" + bnet), G("battlenet:hs_beta", data: "WTCG:" + userBnet), G("battlenet:hs_beta", data: "WTCG123456:" + bnet),
            G("xbox:windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"), // Settings: a package every Windows has
            G("xbox:Contoso.Racing_8wekyb3d8bbwe!Game"), G("xbox:Contoso.Racing_8wekyb3d8bbwe!A.B"), G("xbox:Contoso.Racing_8wekyb3d8bbwe"), G("xbox:Contoso.Racing_8WEKYB3D8BBWE!Game"), G("xbox:Contoso.Racing_8wekyb3d8bbwe!1a"),
            G("xbox:Contoso Racing_8wekyb3d8bbwe!Game"), G("xbox:Contoso.Racing_8wekyb3d8bbwe!Ga me"), G("xbox:a_b_8wekyb3d8bbwe!Game"), G("xbox:Co_8wekyb3d8bbwe!Game"), G("xbox:Contoso!Racing_8wekyb3d8bbwe!Game"),
            G("rockstar:gta5", exe: gta, folder: Path.GetDirectoryName(gta)!), G("rockstar:gta5", exe: outside, folder: Path.GetDirectoryName(gta)!), G("rockstar:GTA5", exe: gta, folder: Path.GetDirectoryName(gta)!), G("rockstar:gta5"),
            G("minecraft:java", data: minecraft), G("minecraft:java", data: outside), G("minecraft:java"), G("minecraft:bedrock", data: minecraft),
            G("riot:valorant.live", data: userRiot),                                                          // another account's program: refused by both
            G("gog:1207664663", exe: userGog, folder: Path.Combine(_dir, @"GOG Games\Witcher 3")),
        };
        var offered = 0;
        foreach (var game in cases)
        {
            var engine = GameLaunch.For(game, out _);
            var start = Start(game, files);
            Assert.True(Equals(engine, start), $"{game.Id} ({game.Exe ?? game.LaunchData}): engine {engine?.ToString() ?? "none"}, KOS Start {start?.ToString() ?? "none"}");
            if (engine is not null) offered++;
        }
        Assert.Equal(13, offered); // the valid ones above: the comparison isn't "none" everywhere
    }
}
