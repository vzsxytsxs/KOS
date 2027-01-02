using Xunit;
using Xunit.Abstractions;

namespace KosGovernor.Core.Tests;

/// <summary>Xbox, Battle.net, Rockstar and Minecraft from a made-up registry and files written here: what each reads, what it leaves out, hostile values, and Play.</summary>
[Collection("ConfigStore.Root")]
public sealed class StoreReadersTests(ITestOutputHelper output) : IDisposable
{
    const string Un = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\", Pub = "8wekyb3d8bbwe";
    readonly string _root = Directory.CreateTempSubdirectory("kos-stores-").FullName;
    readonly Fake _reg = new();

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { /* a file still open: the temp folder is left */ }
    }

    sealed class Fake : IRegistryView
    {
        public readonly Dictionary<string, Dictionary<string, string>> Keys = new(StringComparer.OrdinalIgnoreCase);
        public string[] SubKeys(string path) => Keys.Keys.Where(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)).Select(k => k[(path.Length + 1)..].Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        public string? Value(string path, string name) => Keys.TryGetValue(path, out var v) && v.TryGetValue(name, out var s) ? s : null;
    }

    /// <summary>What "Windows" says is installed, by full name; the registry's own folder value is never believed.</summary>
    readonly Dictionary<string, string> _installed = new();
    LibraryRoots Roots => new(Path.Combine(_root, "ProgramData"), null, _reg, LocalAppData: Path.Combine(_root, "Local"), PackageFolder: n => _installed.GetValueOrDefault(n));
    string Dir(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative)).FullName;
    string File_(string relative, string text = "") { var p = Path.Combine(_root, relative); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); return p; }
    void Uninstall(string key, string name, string? folder, string uninstall) => _reg.Keys[Un + key] = new() { ["DisplayName"] = name, ["UninstallString"] = uninstall, ["InstallLocation"] = folder ?? "" };

    string Package(string name, string folder, string? app = "Game", string? display = null, string publisher = Pub)
    {
        var key = $@"{LauncherReaders.Packages}\{name}_1.2.3.0_x64__{publisher}";
        _installed[key[(LauncherReaders.Packages.Length + 1)..]] = folder;
        _reg.Keys[key] = new() { ["PackageRootFolder"] = @"C:\Planted", ["DisplayName"] = display ?? "@{x?ms-resource://x/y}" };
        // "" = no manifest; null = one without an app. The registry's own subkey is only there for some apps, and "Applications" is not one.
        if (app != "" && !folder.StartsWith(@"\\")) File.WriteAllText(Path.Combine(folder, "AppxManifest.xml"), $"""<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"><Applications>{(app is null ? "" : $"<Application Id=\"{app}\" />")}</Applications></Package>""");
        _reg.Keys[$@"{key}\Applications"] = new();
        return key;
    }

    static string Config(string name, string executables) =>
        $"""<?xml version="1.0" encoding="utf-8"?><Game configVersion="1"><Identity Name="A" /><ExecutableList>{executables}</ExecutableList><ShellVisuals DefaultDisplayName="{name}" StoreLogo="a.png" /></Game>""";

    // ---------- Xbox ----------

    [Fact]
    public void An_xbox_game_is_a_package_with_the_games_own_file_and_a_program_for_the_pc()
    {
        var racing = Dir(@"XboxGames\Racing\Content");
        File_(@"XboxGames\Racing\Content\MicrosoftGame.config", Config("Contoso Racing", """<Executable Name="gamelaunchhelper.exe" Id="Game" TargetDeviceFamily="PC" /><Executable Name="Bin\Racing.exe" Id="Two" TargetDeviceFamily="PC" /><Executable Name="Console.exe" Id="X" TargetDeviceFamily="Scarlett" /><Executable Name="Dev.exe" Id="D" IsDevOnly="true" />"""));
        Package("Contoso.Racing", racing);
        File_(@"XboxGames\Hidden Title\Content\MicrosoftGame.config", Config("ms-resource:Name", """<Executable Name="t.exe" Id="Main" />"""));
        Package("Contoso.Hidden", Path.Combine(_root, @"XboxGames\Hidden Title\Content"), app: "Main");
        File_(@"Apps\Plain\MicrosoftGame.config", Config("ms-resource:Name", """<Executable Name="p.exe" />"""));
        Package("Contoso.PlainGame", Path.Combine(_root, @"Apps\Plain"), app: "Other");                          // the config's id isn't the package's: the package's is used
        File_(@"Apps\NoManifest\MicrosoftGame.config", Config("No Manifest", """<Executable Name="m.exe" Id="Own" />"""));
        Package("Contoso.NoManifest", Path.Combine(_root, @"Apps\NoManifest"), app: "");                         // can't be read: the config's id
        // left out: an add-on (no program), an app without the file, no app to start, a broken file, a DTD, another kind of XML
        File_(@"Apps\Dlc\MicrosoftGame.config", """<Game configVersion="1"><ShellVisuals DefaultDisplayName="DLC" /></Game>""");
        Package("Contoso.Dlc", Path.Combine(_root, @"Apps\Dlc"));
        Package("Microsoft.Paint", Dir(@"Apps\Paint"), "App");
        File_(@"Apps\NoApp\MicrosoftGame.config", Config("No app", """<Executable Name="n.exe" />"""));
        Package("Contoso.NoApp", Path.Combine(_root, @"Apps\NoApp"), app: null);
        File_(@"Apps\Broken\MicrosoftGame.config", "<Game><ExecutableList><Exec");
        Package("Contoso.Broken", Path.Combine(_root, @"Apps\Broken"));
        File_(@"Apps\Dtd\MicrosoftGame.config", """<!DOCTYPE Game [<!ENTITY a SYSTEM "file:///c:/windows/win.ini">]><Game><ExecutableList><Executable Name="a.exe" /></ExecutableList><ShellVisuals DefaultDisplayName="&a;" /></Game>""");
        Package("Contoso.Dtd", Path.Combine(_root, @"Apps\Dtd"));
        Package("Contoso.Share", @"\\server\share\Game");
        Package("Contoso.Big", Path.GetDirectoryName(File_(@"Apps\Big\MicrosoftGame.config", new string(' ', GameLibrary.MaxSmallFile + 1)))!);
        _reg.Keys[$@"{LauncherReaders.Packages}\Planted.Game_1.0.0.0_x64__{Pub}"] = new() { ["PackageRootFolder"] = racing, ["DisplayName"] = "Planted" }; // only in the registry: not installed
        _reg.Keys[$@"{LauncherReaders.Packages}\not a package"] = new() { ["PackageRootFolder"] = racing };

        var games = LauncherReaders.Xbox(Roots).OrderBy(g => g.Id).ToList();
        Assert.Equal([$"xbox:Contoso.Hidden_{Pub}!Main", $"xbox:Contoso.NoManifest_{Pub}!Own", $"xbox:Contoso.PlainGame_{Pub}!Other", $"xbox:Contoso.Racing_{Pub}!Game"], games.Select(g => g.Id));
        Assert.Equal(["Hidden Title", "No Manifest", "PlainGame", "Contoso Racing"], games.Select(g => g.Name)); // the folder's title, then the package's name
        Assert.All(games, g => Assert.Equal("Xbox", g.Launcher));
        Assert.Equal(["Racing"], games[3].Programs); // not the helper, the console's or the developer's
        Assert.Equal(Path.Combine(racing, @"Bin\Racing.exe"), games[3].Exe);
        Assert.Null(GameLaunch.For(games[3], out var why)); // made up here: Windows doesn't have it
        Assert.Contains("installed", why);
        const string settings = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"; // a package every Windows has
        Assert.Equal(new LaunchCommand(GameLaunch.Explorer, $@"shell:AppsFolder\{settings}"), GameLaunch.For(new LibraryGame { Id = "xbox:" + settings }, out _));
    }

    [Theory]
    [InlineData("xbox:A.B_8wekyb3d8bbwe!App /select,C:\\")]
    [InlineData("xbox:A.B_8wekyb3d8bbwe!..\\x")]
    [InlineData("xbox:A.B_8wekyb3d8bbwe")]
    [InlineData("xbox:A B_8wekyb3d8bbwe!App")]
    [InlineData("xbox:A.B_short!App")]
    [InlineData("battlenet:wow --x")]
    [InlineData("rockstar:gta5")]
    [InlineData("minecraft:bedrock")]
    [InlineData("minecraft:java")]
    public void An_id_that_isnt_exactly_right_or_has_no_program_starts_nothing(string id)
    {
        Assert.Null(GameLaunch.For(new LibraryGame { Id = id, Folder = _root, LaunchData = @"WoW:C:\Windows\System32\cmd.exe" }, out var why));
        Assert.NotNull(why);
    }

    // ---------- Battle.net ----------

    [Fact]
    public void Battle_net_games_come_from_their_uninstall_entries_and_start_through_the_app()
    {
        const string Tool = @"""C:\ProgramData\Battle.net\Agent\Blizzard Uninstaller.exe"" --lang=enUS --uid=";
        var client = File_(@"Battle.net\Battle.net.exe");
        Uninstall("Battle.net", "Battle.net", Path.GetDirectoryName(client), Tool + "battle.net --displayname=\"Battle.net\"");
        Uninstall("Hearthstone", "Hearthstone", Dir(@"Games\Hearthstone"), Tool + "hs_beta --displayname=\"Hearthstone\"");
        Uninstall("Diablo III", "Diablo III", Dir(@"Games\Diablo III"), Tool + "diablo3_enus --displayname=\"Diablo III\"");
        Uninstall("New", "A Newer Game", Dir(@"Games\New"), Tool + "newgame");                                        // no known code
        Uninstall("Gone", "Gone", Path.Combine(_root, "Games", "Gone"), Tool + "w3");                                     // its folder is gone
        Uninstall("Share", "Share", @"\\server\share\x", Tool + "s1");
        Uninstall("Other", "Another program", Dir(@"Games\Other"), @"C:\Other\unins000.exe --uid=wow");                   // not Battle.net's uninstaller
        Uninstall("Odd", "Odd", Dir(@"Games\Odd"), Tool + "\"a b\"");
        Uninstall("Long", "Long", Dir(@"Games\Long"), Tool + "w3 " + new string('x', 2048));                                // no real one is this long

        var games = LauncherReaders.BattleNet(Roots).OrderBy(g => g.Id).ToList();
        Assert.Equal(["battlenet:diablo3", "battlenet:hs_beta", "battlenet:newgame"], games.Select(g => g.Id));
        Assert.Equal(["Diablo III", "Hearthstone", "A Newer Game"], games.Select(g => g.Name));
        Assert.Equal([$"D3:{client}", $"WTCG:{client}", $":{client}"], games.Select(g => g.LaunchData));
        Assert.Equal(new LaunchCommand(client, "--exec=\"launch WTCG\""), GameLaunch.For(games[1], out _));
        Assert.Equal(new LaunchCommand(client, "--game=newgame"), GameLaunch.For(games[2], out _));
        File.Delete(client);
        Assert.Null(GameLaunch.For(games[1], out var why));
        Assert.Contains("Battle.net", why);
        _reg.Keys.Remove(Un + "Battle.net");
        Assert.All(LauncherReaders.BattleNet(Roots), g => Assert.Null(g.LaunchData)); // listed, not startable
    }

    // ---------- Rockstar ----------

    [Fact]
    public void Rockstar_games_start_by_their_own_program_and_one_bought_elsewhere_is_listed_once()
    {
        const string Tool = @"""C:\Program Files\Rockstar Games\Launcher\Launcher.exe"" -enableFullMode -uninstall=";
        var gta = File_(@"Rockstar\Grand Theft Auto V\PlayGTAV.exe");
        Uninstall("{5EFC6C07}", "Grand Theft Auto V", $"\"{Path.GetDirectoryName(gta)}\"", Tool + "gta5");
        Uninstall("RDR2", "Red Dead Redemption 2", "\"" + Dir(@"Rockstar\RDR2") + "\",0", @"""C:\Program Files\Rockstar Games\RDR2\uninstall.exe"" -uninstall=rdr2"); // its program isn't there
        Uninstall("Future", "A Future Game", Dir(@"Rockstar\Future"), Tool + "gta6");
        Uninstall("Launcher", "Rockstar Games Launcher", Dir(@"Rockstar\Launcher"), @"""C:\Program Files\Rockstar Games\Launcher\uninstall.exe""");
        Uninstall("NotTheirs", "Not theirs", Dir(@"Rockstar\Not"), @"C:\x\unins.exe -uninstall=gta5");

        var games = LauncherReaders.Rockstar(Roots).OrderBy(g => g.Id).ToList();
        Assert.Equal(["rockstar:gta5", "rockstar:gta6", "rockstar:rdr2"], games.Select(g => g.Id));
        Assert.Equal((gta, "GTA5"), (games[0].Exe, games[0].Program));
        Assert.Equal(new LaunchCommand(gta, ""), GameLaunch.For(games[0], out _));
        Assert.All(games.Skip(1), g => { Assert.Null(g.Exe); Assert.Null(GameLaunch.For(g, out _)); });

        // the same folder from a store read before: that entry stays, Rockstar's doesn't come
        Assert.Contains(GameLibrary.Scan(Roots, null).Games, g => g.Id == "rockstar:gta5");
        File_(@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\a.item", $$"""{"AppName":"gta","CatalogNamespace":"ns","CatalogItemId":"it","DisplayName":"GTA V","InstallLocation":"{{Path.GetDirectoryName(gta)!.Replace("\\", "\\\\").ToUpperInvariant()}}"}""");
        var all = GameLibrary.Scan(Roots, null).Games;
        Assert.Contains(all, g => g.Id == "epic:gta");
        Assert.DoesNotContain(all, g => g.Id == "rockstar:gta5");
        Assert.Contains(all, g => g.Id == "rockstar:rdr2");
    }

    // ---------- Minecraft ----------

    [Fact]
    public void Minecraft_is_java_by_its_launcher_and_bedrock_by_its_package_and_never_an_xbox_game_too()
    {
        var bedrock = Path.GetDirectoryName(File_(@"XboxGames\Minecraft for Windows\Content\MicrosoftGame.config", Config("Minecraft", """<Executable Name="Minecraft.Windows.exe" Id="Game" />""")))!;
        Package("Microsoft.MinecraftUWP", bedrock);
        var launcher = Path.GetDirectoryName(File_(@"XboxGames\Minecraft Launcher\Content\MicrosoftGame.config", Config("Minecraft Launcher", """<Executable Name="Minecraft.exe" Id="Minecraft" />""")))!;
        Package("Microsoft.4297127D64EC6", launcher, "Minecraft");
        var old = File_(@"Minecraft Launcher\MinecraftLauncher.exe");
        Uninstall("{MSI}", "Minecraft Launcher", Path.GetDirectoryName(old), "MsiExec.exe /X{MSI}");

        Assert.Empty(LauncherReaders.Xbox(Roots));
        var games = LauncherReaders.Minecraft(Roots).ToList();
        Assert.Equal([$"xbox:Microsoft.MinecraftUWP_{Pub}!Game", $"xbox:Microsoft.4297127D64EC6_{Pub}!Minecraft"], games.Select(g => g.Id));
        Assert.Equal(["Minecraft (Bedrock)", "Minecraft: Java Edition"], games.Select(g => g.Name));
        Assert.All(games, g => Assert.Equal("Minecraft", g.Launcher));
        Assert.Equal(["Minecraft.Windows", "javaw"], games.Select(g => g.Program));
        Assert.Equal(launcher, games[1].Folder);
        var runtime = Dir($@"Local\Packages\Microsoft.4297127D64EC6_{Pub}\LocalCache\Local\runtime");
        Assert.Equal(runtime, LauncherReaders.Minecraft(Roots).Last().Folder);

        foreach (var k in _reg.Keys.Keys.Where(k => k.Contains("4297127D64EC6")).ToList()) _reg.Keys.Remove(k); // only the installer from minecraft.net
        var java = LauncherReaders.Minecraft(Roots).Last();
        Assert.Equal(("minecraft:java", old), (java.Id, java.LaunchData));
        Assert.Equal(new LaunchCommand(old, ""), GameLaunch.For(java, out _));
        File.Delete(old);
        Assert.Single(LauncherReaders.Minecraft(Roots)); // an entry left behind
    }

    /// <summary>The real answer, not the stand-in the other tests use: Settings is a package every Windows has, in this folder.</summary>
    [Fact]
    public void Windows_gives_the_folder_of_an_installed_package_only()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ImmersiveControlPanel");
        var identity = System.Xml.Linq.XDocument.Load(Path.Combine(folder, "AppxManifest.xml")).Root!.Elements().First(e => e.Name.LocalName == "Identity");
        var version = (string)identity.Attribute("Version")!;
        Assert.Equal(folder, InstalledPackages.Folder($"windows.immersivecontrolpanel_{version}_neutral_neutral_cw5n1h2txyewy"), ignoreCase: true);
        Assert.Null(InstalledPackages.Folder($"Contoso.Racing_1.0.0.0_x64__{Pub}"));
        Assert.True(InstalledPackages.Has("windows.immersivecontrolpanel_cw5n1h2txyewy"));
        Assert.False(InstalledPackages.Has($"Contoso.Racing_{Pub}"));
    }

    [Fact]
    public void Only_a_folder_on_a_fixed_drive_is_read()
    {
        Assert.NotNull(LauncherReaders.OwnDrive(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        var used = Environment.GetLogicalDrives().Select(d => char.ToUpperInvariant(d[0])).ToHashSet();
        Assert.Null(LauncherReaders.OwnDrive($@"{"ZYXWVUTSRQPONMLKJIHGFED".First(c => !used.Contains(c))}:\Games\Racing")); // not a fixed drive, as a mapped one isn't
        Assert.Null(LauncherReaders.OwnDrive(@"\\server\share\Racing"));
    }

    /// <summary>The longest id a package can give is one the phone may ask to play and show the cover of.</summary>
    [Fact]
    public void The_longest_package_id_fits_the_phone()
    {
        var id = $"xbox:{new string('a', 50)}_{Pub}!{new string('b', 64)}";
        GameLaunch.For(new LibraryGame { Id = id }, out var valid);
        Assert.Contains("installed", valid); // understood, only not installed
        Assert.True(id.Length <= PhoneServer.MaxGameId);
        GameLaunch.For(new LibraryGame { Id = id + "b" }, out var tooLong);
        Assert.DoesNotContain("installed", tooLong);
    }

    /// <summary>The built-in list already counts the programs Minecraft runs as, and never its launcher.</summary>
    [Fact]
    public void The_minecraft_launcher_alone_turns_nothing_on()
    {
        var list = new GameList(Array.Empty<GameEntry>());
        Assert.True(list.IsGame("javaw"));
        Assert.True(list.IsGame("Minecraft.Windows"));
        Assert.False(list.IsGame("MinecraftLauncher"));
    }

    [Fact]
    public void With_none_of_the_four_installed_nothing_is_listed()
    {
        foreach (var name in new[] { "Xbox", "Battle.net", "Rockstar", "Minecraft" }) Assert.Empty(LauncherReaders.All.Single(l => l.Name == name).Read(Roots));
    }

    /// <summary>This PC's own registry (printed): any answer is fine, none may throw, and the packages' manifests give the app ids Windows starts them by.</summary>
    [Fact]
    public void This_pcs_registry_is_read()
    {
        var roots = LibraryRoots.Local();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var name in new[] { "Xbox", "Battle.net", "Rockstar", "Minecraft" }) output.WriteLine($"{name}: {string.Join(", ", LauncherReaders.All.Single(l => l.Name == name).Read(roots).Select(g => g.Id))}");
        var read = roots.Registry.SubKeys(LauncherReaders.Packages).Select(p => LauncherReaders.ManifestApps(InstalledPackages.Folder(p) is { } f ? GameLibrary.ReadSmall(Path.Combine(f, "AppxManifest.xml")) : null)).ToList();
        output.WriteLine($"{read.Count(a => a is null)} manifests not read, {read.Count(a => a is { Count: > 0 })} with apps: {string.Join(", ", read.OfType<IReadOnlyList<string>>().SelectMany(a => a).Distinct().Take(40))}");
        output.WriteLine($"{roots.Registry.SubKeys(LauncherReaders.Packages).Length} packages, {watch.ElapsedMilliseconds} ms");
    }
}
