using System.Diagnostics;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The game library (L1, synthetic files in a temp folder and a fake registry): each launcher's reader, a corrupt file and a missing
/// launcher skipped in silence, covers only from the launcher's own cache, added programs, what the engine learned kept across scans,
/// the engine counting a process that runs from a game's folder, and Play built only from the id.
/// </summary>
[Collection("ConfigStore.Root")] // the engine and the scan log, and the log folder follows ConfigStore.Root
public sealed class GameLibraryTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-gamelib-" + Guid.NewGuid().ToString("N"));
    string ProgramData => Path.Combine(_root, "ProgramData");
    string Steam => Path.Combine(_root, "Steam");

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { } // a file still open: the temp folder is left
    }

    string Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    static string Acf(int id, string name, string dir, string flags = "4", long played = 0) =>
        $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"{name}\" \"StateFlags\" \"{flags}\" \"installdir\" \"{dir}\" \"LastPlayed\" \"{played}\" }}";

    sealed class FakeRegistry : IRegistryView
    {
        public readonly Dictionary<string, Dictionary<string, string>> Keys = new(StringComparer.OrdinalIgnoreCase);
        public string[] SubKeys(string path) => Keys.Keys.Where(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase) && !k[(path.Length + 1)..].Contains('\\'))
            .Select(k => k[(path.Length + 1)..]).ToArray();
        public string? Value(string path, string name) => Keys.TryGetValue(path, out var v) && v.TryGetValue(name, out var s) ? s : null;
    }

    LibraryRoots Roots(string? steam = null, FakeRegistry? reg = null) => new(ProgramData, steam, reg ?? new FakeRegistry());

    void SteamFixture()
    {
        var lib = Path.Combine(_root, "Lib");
        Write(@"Steam\steamapps\libraryfolders.vdf", $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{Steam.Replace("\\", "\\\\")}\" }} \"1\" {{ \"path\" \"{lib.Replace("\\", "\\\\")}\" }} }}");
        Write(@"Steam\steamapps\appmanifest_730.acf", Acf(730, "Counter-Strike 2", "Counter-Strike Global Offensive", "4", 1796687698));
        Write(@"Lib\steamapps\appmanifest_620.acf", Acf(620, "Portal 2", "Portal 2", "6"));          // being updated: still playable
        Write(@"Lib\steamapps\appmanifest_9.acf", Acf(9, "Downloading", "Dl", "1026"));             // first download: not yet
        Write(@"Lib\steamapps\appmanifest_228980.acf", Acf(228980, "Steamworks Common Redistributables", "Steamworks Shared"));
        Write(@"Lib\steamapps\appmanifest_5.acf", Acf(5, "Escapes", @"..\\..\\Windows"));          // installdir isn't a plain name
        Write(@"Lib\steamapps\appmanifest_6.acf", "\"AppState\" { \"appid\" \"6\" \"name\" ");     // corrupt: cut off
        // covers: the newer layout with a hash folder, and the older flat one
        Write(@"Steam\appcache\librarycache\620\abc123\library_600x900.jpg", "jpg");
        Write(@"Steam\appcache\librarycache\730_library_600x900.jpg", "jpg");
    }

    [Fact]
    public void Steam_games_come_with_their_folder_cover_and_last_played_and_nothing_else()
    {
        SteamFixture();
        var games = GameLibrary.Scan(Roots(Steam), null).Games;
        Assert.Equal(new[] { "steam:730", "steam:620" }, games.Select(g => g.Id).OrderByDescending(i => i));
        var cs = games.Single(g => g.Id == "steam:730");
        Assert.Equal(Path.Combine(Steam, "steamapps", "common", "Counter-Strike Global Offensive"), cs.Folder);
        Assert.Equal(Path.Combine(Steam, @"appcache\librarycache\730_library_600x900.jpg"), cs.Cover);
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(1796687698), cs.LastPlayed);
        var portal = games.Single(g => g.Id == "steam:620");
        Assert.Equal(Path.Combine(Steam, @"appcache\librarycache\620\abc123\library_600x900.jpg"), portal.Cover);
        Assert.Equal(Path.Combine(_root, "Lib", "steamapps", "common", "Portal 2"), portal.Folder);
        Assert.Null(portal.LastPlayed);
    }

    [Fact]
    public void The_users_own_cover_wins_over_the_launchers_and_its_removal_brings_the_launchers_back()
    {
        SteamFixture();
        var covers = Path.Combine(_root, "Covers");
        LibraryRoots WithCovers() => Roots(Steam) with { Covers = covers };
        string Cover(string id) => GameLibrary.Scan(WithCovers(), null).Games.Single(g => g.Id == id).Cover!;
        var launchers730 = Path.Combine(Steam, @"appcache\librarycache\730_library_600x900.jpg");
        var launchers620 = Path.Combine(Steam, @"appcache\librarycache\620\abc123\library_600x900.jpg");
        Assert.Equal(launchers730, Cover("steam:730"));                                  // no folder yet: the launcher's

        var old = Write($@"Covers\{GameCovers.Key("steam:730")}.png", "png");             // Phase 17's name
        Assert.Equal(old, Cover("steam:730"));
        var newer = Write($@"Covers\{GameCovers.Key("steam:730")}-1.png", "png");          // two files (a replace cut short): the newest
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(newer, Cover("steam:730"));
        Assert.Equal(newer, GameCovers.Own(covers, "steam:730"));
        Assert.Equal(launchers620, Cover("steam:620"));                                   // another game keeps its own

        // refused: over the size cap, not a .png, a name that isn't a key and a stamp
        File.WriteAllBytes(Path.Combine(covers, GameCovers.Key("steam:620") + ".png"), new byte[GameLibrary.MaxCoverBytes + 1]);
        Write($@"Covers\{GameCovers.Key("steam:620")}-2.jpg", "jpg");
        Write($@"Covers\{GameCovers.Key("steam:620")}x.png", "png");
        Assert.Equal(launchers620, Cover("steam:620"));
        Assert.Null(GameCovers.Own(covers, "steam:620"));

        File.Delete(old); File.Delete(newer);                                             // "Use the default cover"
        Assert.Equal(launchers730, Cover("steam:730"));
        Assert.Equal(launchers730, GameLibrary.Scan(Roots(Steam), null).Games.Single(g => g.Id == "steam:730").Cover); // no folder: nothing read
    }

    [Fact]
    public void A_launcher_file_over_the_limit_is_not_read_even_one_that_grows_after_its_length_was_checked()
    {
        var at = Write(@"Other\at.json", new string('a', 10));
        Assert.Equal(new string('a', 10), GameLibrary.ReadSmall(at, 10));
        Assert.Null(GameLibrary.ReadSmall(Write(@"Other\over.json", new string('a', 11)), 10));
        Assert.Null(GameLibrary.ReadSmall(Path.Combine(_root, "missing.json"), 10));
        // what the one handle reads after the length check: more than the limit (the file grew in between) is refused too
        Assert.Equal("abc", GameLibrary.AtMost(new StringReader("abc"), 3));
        Assert.Null(GameLibrary.AtMost(new StringReader("abcd"), 3));
    }

    [Fact]
    public void A_riot_or_gog_program_must_be_on_one_of_this_pcs_own_fixed_drives()
    {
        Assert.True(GameLaunch.FixedDrive(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")));
        var unused = Enumerable.Range('G', 20).Select(c => (char)c).First(c => !Directory.Exists(c + @":\"));
        Assert.False(GameLaunch.FixedDrive(unused + @":\Riot Games\Riot Client\RiotClientServices.exe")); // no drive there (a USB stick, a network drive: not Fixed either)
        Assert.False(GameLaunch.FixedDrive(@"\\server\share\RiotClientServices.exe"));
        Assert.False(GameLaunch.FixedDrive("RiotClientServices.exe"));
    }

    [Fact]
    public void A_launchers_folder_that_is_a_shared_top_folder_holds_no_game_and_windows_own_programs_are_no_games()
    {
        string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var windows = F(Environment.SpecialFolder.Windows);
        var profile = F(Environment.SpecialFolder.UserProfile);
        LibraryGame G(string folder) => new() { Id = "epic:x", Name = "Fake", Folder = folder };
        // what another account's Epic or Riot file could name, with a program always running in the user's session under it
        Assert.Null(GameLibrary.Owner([G(windows)], Path.Combine(windows, "System32", "sihost.exe")));
        Assert.Null(GameLibrary.Owner([G(Path.Combine(windows, "System32"))], Path.Combine(windows, "System32", "ctfmon.exe")));
        Assert.Null(GameLibrary.Owner([G(Path.GetPathRoot(windows)!)], Path.Combine(windows, "explorer.exe")));
        Assert.Null(GameLibrary.Owner([G(@"D:\")], @"D:\Tools\tool.exe"));                                     // a drive's root
        Assert.Null(GameLibrary.Owner([G(F(Environment.SpecialFolder.ProgramFiles))], Path.Combine(F(Environment.SpecialFolder.ProgramFiles), "App", "app.exe")));
        Assert.Null(GameLibrary.Owner([G(F(Environment.SpecialFolder.ProgramFilesX86) + @"\")], Path.Combine(F(Environment.SpecialFolder.ProgramFilesX86), "App", "app.exe")));
        Assert.Null(GameLibrary.Owner([G(F(Environment.SpecialFolder.CommonApplicationData))], Path.Combine(F(Environment.SpecialFolder.CommonApplicationData), "App", "app.exe")));
        Assert.Null(GameLibrary.Owner([G(Path.GetDirectoryName(profile)!)], Path.Combine(profile, "AppData", "x.exe")));   // C:\Users
        Assert.Null(GameLibrary.Owner([G(profile)], Path.Combine(profile, "AppData", "Local", "x.exe")));                  // a user's own folder
        var game = G(Path.Combine(F(Environment.SpecialFolder.ProgramFiles), "Epic Games", "Fortnite"));
        Assert.Same(game, GameLibrary.Owner([G(F(Environment.SpecialFolder.ProgramFiles)), game], Path.Combine(game.Folder, "FortniteClient.exe")));
        Assert.Same(game, GameLibrary.Owner([game], Path.Combine(game.Folder, "bin", "game.exe")));
    }

    [Fact]
    public void A_games_json_that_cant_be_written_because_the_folder_isnt_KOSs_own_doesnt_stop_the_scan()
    {
        var saves = 0;
        using var host = new GameLibraryHost(() => new GovernorConfig(), () => Roots(),
            _ => { saves++; throw new InvalidOperationException("the folder isn't KOS's own"); });
        using var changed = new ManualResetEventSlim();
        host.Changed += changed.Set;                                     // raised after the write: a throw there would end the scan
        host.Refresh();
        host.Sync(Environment.TickCount64);
        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, saves);
    }

    sealed class CoverServer : HttpMessageHandler
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Interlocked.Increment(ref Asked);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6]) });
        }
    }

    [Fact]
    public void Covers_are_downloaded_only_with_the_option_on_and_the_library_then_shows_them()
    {
        Write(@"Steam\steamapps\libraryfolders.vdf", $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{Steam.Replace("\\", "\\\\")}\" }} }}");
        Write(@"Steam\steamapps\appmanifest_730.acf", Acf(730, "Counter-Strike 2", "cs2"));            // no cover in Steam's cache
        var folder = Path.Combine(_root, "Downloaded");
        var server = new CoverServer();
        var config = new GovernorConfig();
        GameLibraryFile? last = null;
        using var host = new GameLibraryHost(() => config, () => Roots(Steam) with { Downloaded = folder }, f => { last = f; return true; },
            new CoverDownload(folder, () => server, TimeSpan.Zero));
        using var changed = new AutoResetEvent(false);
        host.Changed += () => changed.Set();
        void Scan() { host.Refresh(); host.Sync(Environment.TickCount64); Assert.True(changed.WaitOne(TimeSpan.FromSeconds(10))); }

        Scan();
        Thread.Sleep(300);
        Assert.Equal(0, server.Asked);                                                                    // off by default: nothing asked
        Assert.Null(last!.Games.Single().Cover);

        config.AutoGamemode.DownloadCovers = true;
        Scan();
        var deadline = Environment.TickCount64 + 10_000;
        while (last!.Games.Single().Cover is null && Environment.TickCount64 < deadline) { host.Sync(Environment.TickCount64); Thread.Sleep(50); } // the round, then the read again
        Assert.Equal(1, server.Asked);
        Assert.Equal(CoverDownload.Cached(folder, "steam:730"), last.Games.Single().Cover);

        Thread.Sleep(300); changed.Reset();                                                              // the read that found it has signalled
        config.AutoGamemode.DownloadCovers = false;                                                       // off again: the kept one isn't shown
        Scan();
        Assert.Null(last.Games.Single().Cover);
        Assert.Equal(1, server.Asked);
    }

    [Fact]
    public void A_cover_outside_the_launchers_cache_too_big_or_not_an_image_is_left_out()
    {
        var cache = Path.Combine(Steam, "appcache", "librarycache");
        Assert.Null(SteamLibrary.Cover(cache, 1)); // none kept
        Write(@"Steam\appcache\librarycache\2\library_600x900.exe", "x");
        Assert.Null(SteamLibrary.Cover(cache, 2));
        var big = Write(@"Steam\appcache\librarycache\3\library_600x900.jpg", "");
        File.WriteAllBytes(big, new byte[GameLibrary.MaxCoverBytes + 1]);
        Assert.Null(SteamLibrary.Cover(cache, 3));
        Write(@"Steam\appcache\librarycache\4\header.jpg", "jpg"); // landscape header when no portrait one is kept
        Assert.EndsWith(@"4\header.jpg", SteamLibrary.Cover(cache, 4));
        Assert.Null(GameLibrary.CoverFile(Write(@"Other\a.jpg", "jpg"), cache));
    }

    [Fact]
    public void Riot_products_come_from_the_metadata_folder_and_odd_entries_are_skipped()
    {
        var games = Path.Combine(_root, "Games");
        Directory.CreateDirectory(Path.Combine(games, "VALORANT", "live"));
        Directory.CreateDirectory(Path.Combine(games, "League of Legends (PBE)"));
        var client = Path.Combine(games, "Riot Client", "RiotClientServices.exe");
        Write(@"ProgramData\Riot Games\RiotClientInstalls.json", $$"""{ "rc_default": "{{client.Replace('\\', '/')}}" }""");
        Write(@"ProgramData\Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml",
            $"auto_patching_enabled_by_player: false\nproduct_install_full_path: \"{Path.Combine(games, "VALORANT", "live").Replace('\\', '/')}\"\n");
        Write(@"ProgramData\Riot Games\Metadata\valorant.live\valorant.live.ico", "ico");
        Write(@"ProgramData\Riot Games\Metadata\league_of_legends.pbe\league_of_legends.pbe.product_settings.yaml",
            $"product_install_full_path: \"{Path.Combine(games, "League of Legends (PBE)").Replace('\\', '/')}\"");
        Write(@"ProgramData\Riot Games\Metadata\league_of_legends.live.game_patch\x.yaml", "product_install_full_path: \"C:/\"");      // not a product
        Write(@"ProgramData\Riot Games\Metadata\bacon.live\bacon.live.product_settings.yaml", "product_install_full_path: \"Z:/Missing\""); // folder gone
        Write(@"ProgramData\Riot Games\Metadata\lion.live\lion.live.product_settings.yaml", "\0\0 not yaml at all");                      // corrupt
        Write(@"ProgramData\Riot Games\Metadata\share.live\share.live.product_settings.yaml", "product_install_full_path: \"//server/share\"");

        var found = LauncherReaders.Riot(Roots()).OrderBy(g => g.Id).ToList();
        Assert.Equal(new[] { "riot:league_of_legends.pbe", "riot:valorant.live" }, found.Select(g => g.Id));
        Assert.Equal(new[] { "League of Legends (PBE)", "VALORANT" }, found.Select(g => g.Name));
        Assert.Equal(Path.Combine(games, "VALORANT", "live"), found[1].Folder);
        Assert.EndsWith("valorant.live.ico", found[1].Icon);
        Assert.Equal(client, found[1].LaunchData);
        Assert.Null(LauncherReaders.RiotClient("""{ "rc_default": "C:/Windows/System32/cmd.exe" }""")); // only the Riot Client itself
        Assert.Null(LauncherReaders.RiotClient("{ not json"));
    }

    static string Json(string s) => s.Replace("\\", "\\\\");

    [Fact]
    public void Epic_manifests_give_games_and_skip_addons_incomplete_and_broken_ones()
    {
        var folder = Path.Combine(_root, "Epic Games", "Fortnite");
        Directory.CreateDirectory(folder);
        string Item(string app, string extra = "") =>
            $$"""{ "AppName": "{{app}}", "DisplayName": "Game {{app}}", "InstallLocation": "{{Json(folder)}}", "LaunchExecutable": "Bin/Game.exe", "CatalogNamespace": "ns1", "CatalogItemId": "item1"{{extra}} }""";
        var dir = @"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\";
        Write(dir + "a.item", Item("Fortnite"));
        Write(dir + "b.item", Item("Addon", ", \"AppCategories\": [\"addons\"]"));
        Write(dir + "c.item", Item("Half", ", \"bIsIncompleteInstall\": true"));
        Write(dir + "d.item", Item("Bad%20Id"));
        Write(dir + "e.item", "{ \"AppName\": "); // cut off
        Write(dir + "f.item", "");                 // created empty
        Write(dir + "g.item", Item("Escape").Replace("Bin/Game.exe", "../../Windows/System32/cmd.exe"));

        var games = LauncherReaders.Epic(Roots()).OrderBy(g => g.Id).ToList();
        Assert.Equal(new[] { "epic:Escape", "epic:Fortnite" }, games.Select(g => g.Id));
        var f = games[1];
        Assert.Equal((folder, Path.Combine(folder, "Bin", "Game.exe"), "Game", "ns1:item1:Fortnite"), (f.Folder, f.Exe, f.Program, f.LaunchData));
        Assert.Null(games[0].Exe); // a program outside the game's folder is never taken
        Assert.Equal("com.epicgames.launcher://apps/ns1%3Aitem1%3AFortnite?action=launch&silent=true", GameLaunch.For(f, out _)!.Arguments);
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "epic:Fortnite", LaunchData = "ns1:item1:Other" }, out _)); // the data must be the id's
    }

    FakeRegistry Uninstall(string key, string publisher, string name, string folder, string? uninstall = null)
    {
        var reg = new FakeRegistry();
        reg.Keys[$@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{key}"] = new()
        {
            ["Publisher"] = publisher, ["DisplayName"] = name, ["InstallLocation"] = folder, ["UninstallString"] = uninstall ?? "",
        };
        return reg;
    }

    [Fact]
    public void Gog_games_come_from_their_uninstall_entry_and_info_file()
    {
        var folder = Path.Combine(_root, "GOG Games", "Witcher");
        Write(@"GOG Games\Witcher\goggame-1207664643.info", """{ "gameId": "1207664643", "playTasks": [ { "isPrimary": false, "type": "FileTask", "path": "tool.exe" }, { "isPrimary": true, "type": "FileTask", "path": "bin\\witcher.exe" } ] }""");
        Write(@"GOG Games\Witcher\bin\witcher.exe", "MZ");
        var reg = Uninstall("1207664643_is1", "GOG.com", "The Witcher", folder);
        var g = Assert.Single(LauncherReaders.Gog(Roots(reg: reg)));
        Assert.Equal(("gog:1207664643", "The Witcher", Path.Combine(folder, "bin", "witcher.exe"), "witcher"), (g.Id, g.Name, g.Exe, g.Program));
        Assert.Equal(new LaunchCommand(g.Exe!, ""), GameLaunch.For(g, out _));

        Assert.Empty(LauncherReaders.Gog(Roots(reg: Uninstall("1207664643_is1", "Someone else", "X", folder))));
        Assert.Null(LauncherReaders.GogInfo("""{ "rootGameId": "1", "playTasks": [ { "isPrimary": true, "type": "FileTask", "path": "a.exe" } ] }""", "2", folder)); // DLC
        Assert.Null(LauncherReaders.GogInfo("""{ "playTasks": [ { "isPrimary": true, "type": "URLTask", "path": "a.exe" } ] }""", "2", folder));
        Assert.Null(LauncherReaders.GogInfo("not json", "2", folder));
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "gog:1", Folder = folder, Exe = @"C:\Windows\System32\cmd.exe" }, out _)); // only inside its folder
    }

    [Fact]
    public void Ea_games_need_their_installer_entry_and_a_content_id()
    {
        var folder = Path.Combine(_root, "EA Games", "Apex");
        Write(@"EA Games\Apex\__Installer\installerdata.xml", "<DiPManifest><contentIDs><contentID>Origin.OFR.50.0002694</contentID></contentIDs></DiPManifest>");
        var reg = Uninstall("Apex", "Electronic Arts", "Apex Legends", folder, @"""C:\Program Files\Common Files\EAInstaller\Apex\Cleanup.exe"" uninstall_game");
        var g = Assert.Single(LauncherReaders.Ea(Roots(reg: reg)));
        Assert.Equal(("ea:Origin.OFR.50.0002694", "Apex Legends", folder), (g.Id, g.Name, g.Folder));
        Assert.Equal("origin2://game/launch?offerIds=Origin.OFR.50.0002694&autoDownload=1", GameLaunch.For(g, out _)!.Arguments);
        Assert.Empty(LauncherReaders.Ea(Roots(reg: Uninstall("Apex", "Electronic Arts", "Apex Legends", folder, "msiexec /x {GUID}"))));
        Write(@"EA Games\Apex\__Installer\installerdata.xml", "<contentID>bad id & calc</contentID>");
        Assert.Empty(LauncherReaders.Ea(Roots(reg: reg)));
    }

    [Fact]
    public void Ubisoft_games_come_from_its_install_keys()
    {
        var folder = Path.Combine(_root, "Ubisoft", "Rainbow Six Siege");
        Directory.CreateDirectory(folder);
        var reg = new FakeRegistry();
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\635"] = new() { ["InstallDir"] = folder.Replace('\\', '/') + "/" };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\abc"] = new() { ["InstallDir"] = folder };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\7"] = new() { ["InstallDir"] = @"Z:\Gone" };
        var g = Assert.Single(LauncherReaders.Ubisoft(Roots(reg: reg)));
        Assert.Equal(("ubisoft:635", "Rainbow Six Siege", folder), (g.Id, g.Name, g.Folder));
        Assert.Equal("uplay://launch/635", GameLaunch.For(g, out _)!.Arguments);
    }

    [Fact]
    public void No_launcher_installed_gives_an_empty_library_without_a_word()
    {
        var file = GameLibrary.Scan(Roots(Path.Combine(_root, "NoSteam")), null);
        Assert.Empty(file.Games);
        Assert.Empty(file.Launchers);
    }

    [Fact]
    public void Added_programs_join_once_with_their_own_folder_and_a_bad_path_is_ignored()
    {
        var exe = Write(@"Games\Indie\indie.exe", "MZ");
        var file = GameLibrary.Scan(Roots(), [new AddedGame { Name = "My Indie", Path = exe }, new AddedGame { Path = exe.ToUpperInvariant() },
            new AddedGame { Path = @"\\server\share\x.exe" }, new AddedGame { Path = Write(@"Games\notes.txt", "") }]);
        var g = Assert.Single(file.Games);
        Assert.Equal(("My Indie", "Added", Path.GetDirectoryName(exe), "indie"), (g.Name, g.Launcher, g.Folder, g.Program));
        Assert.Equal(new LaunchCommand(exe, ""), GameLaunch.For(g, out _));
        Assert.Null(GameLaunch.For(new LibraryGame { Id = g.Id, Exe = @"C:\Windows\System32\cmd.exe" }, out var why)); // the path must be the id's
        Assert.NotNull(why);
    }

    [Fact]
    public void Play_is_built_from_the_id_only()
    {
        Assert.Equal("steam://rungameid/730", GameLaunch.For(new LibraryGame { Id = "steam:730" }, out _)!.Arguments);
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "steam:730 & calc" }, out _));
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "riot:valorant.live", LaunchData = @"C:\Windows\System32\cmd.exe" }, out _));
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "riot:val --x.live", LaunchData = @"C:\Riot\RiotClientServices.exe" }, out _));
        Assert.Null(GameLaunch.For(new LibraryGame { Id = "unknown:1" }, out var why));
        Assert.NotNull(why);
        Assert.Null(GameLaunch.Storage(new LibraryGame { Id = "riot:x.live", Storage = "steam://open/storage" }));
    }

    [Fact]
    public void What_the_engine_learned_carries_over_to_the_next_scan()
    {
        SteamFixture();
        var first = GameLibrary.Scan(Roots(Steam), null);
        var cs = first.Games.Single(g => g.Id == "steam:730");
        cs.Programs.Add("cs2");
        cs.Exe = Path.Combine(cs.Folder, "game", "bin", "cs2.exe");
        var again = GameLibrary.Scan(Roots(Steam), null, first).Games.Single(g => g.Id == "steam:730");
        Assert.Equal(("cs2", cs.Exe), (again.Program, again.Exe));
        // a program path no longer inside the game's folder (the cache was edited) isn't carried over
        cs.Exe = @"C:\Windows\System32\cmd.exe";
        Assert.Null(GameLibrary.Scan(Roots(Steam), null, first).Games.Single(g => g.Id == "steam:730").Exe);
    }

    [Theory]
    [InlineData(@"D:\Games\Portal 2\portal2.exe", @"D:\Games\Portal 2", true)]
    [InlineData(@"D:\Games\Portal 2 Mods\x.exe", @"D:\Games\Portal 2", false)] // a longer name isn't inside
    [InlineData(@"D:\Games\Portal 2", @"D:\Games\Portal 2", false)]
    [InlineData(@"d:\games\portal 2\BIN\a.exe", @"D:\Games\Portal 2", true)]
    [InlineData(@"D:\x.exe", @"D:", false)]                                    // a drive root is never a game's folder
    public void A_program_is_inside_a_game_folder_only_by_whole_folder_names(string path, string folder, bool inside) =>
        Assert.Equal(inside, GameLibrary.InFolder(path, folder));

    [Fact]
    public void The_deepest_folder_owns_a_program_and_helpers_never_count()
    {
        var outer = new LibraryGame { Id = "a", Folder = @"D:\Games" };
        var inner = new LibraryGame { Id = "b", Folder = @"D:\Games\Inner" };
        Assert.Same(inner, GameLibrary.Owner([outer, inner], @"D:\Games\Inner\x.exe"));
        Assert.Same(outer, GameLibrary.Owner([inner, outer], @"D:\Games\Other\x.exe"));
        Assert.True(GameLibrary.IsHelper("UnityCrashHandler64.exe"));
        Assert.True(GameLibrary.IsHelper("EasyAntiCheat_EOS_Setup"));
        Assert.False(GameLibrary.IsHelper("cs2.exe"));
    }

    static readonly int Session = Process.GetCurrentProcess().SessionId;
    static ProcessEntry P(int pid, string name, long create, int session = -1) => new(pid, 1, name, create, 8, 0, session < 0 ? Session : session, 0, Array.Empty<ThreadEntry>());

    sealed class Saved { public int Count; public GameLibraryFile? Last; }

    GameLibraryHost Host(Saved saved, params LibraryGame[] games)
    {
        var host = new GameLibraryHost(() => new GovernorConfig(), () => Roots(), f => { saved.Count++; saved.Last = f; return true; });
        host.Use(new GameLibraryFile { Games = games.ToList() }); // the cache as if read at start, without a scan
        return host;
    }

    [Fact]
    public void A_process_running_from_a_library_folder_turns_automatic_gamemode_on_and_is_looked_up_once()
    {
        var portal = new LibraryGame { Id = "steam:620", Name = "Portal 2", Folder = @"D:\Lib\Portal 2" };
        var saved = new Saved();
        using var host = Host(saved, portal);
        var engine = new Engine { SystemEffects = false, Library = host };
        engine.Use(new GovernorConfig { AutoGamemode = new() { OffDelaySeconds = 0 } });
        var lookups = 0;
        string? Path(int pid) { lookups++; return pid switch { 10 => @"D:\Lib\Portal 2\portal2.exe", 11 => @"D:\Lib\Portal 2\bin\crashhandler.exe", 12 => @"C:\Tools\tool.exe", _ => null }; }

        var game = P(10, "kostestportal2.exe", 100);
        var crash = P(11, "crashhandler.exe", 100);
        var tool = P(12, "kostesttool.exe", 100);
        var other = P(13, "kostestother.exe", 100, session: Session + 1); // another Windows session: never looked up
        engine.LearnLibrary([game, crash, tool, other], Path);
        Assert.Equal(2, lookups); // the crash handler is a helper by name: never even looked up
        Assert.True(engine.IsGame("kostestportal2"));
        Assert.False(engine.IsGame("crashhandler"));
        Assert.Equal("Portal 2", engine.GameLabel("kostestportal2.exe"));
        Assert.Equal(new[] { "kostestportal2" }, host.Games.Single().Programs);
        Assert.Equal(@"D:\Lib\Portal 2\portal2.exe", host.Games.Single().Exe);

        engine.LearnLibrary([game, crash, tool], Path);
        Assert.Equal(2, lookups); // the same processes: nothing looked up again
        engine.Automatic([game, tool]);
        Assert.True(engine.Gamemode);
        engine.Automatic([tool]);
        Assert.False(engine.Gamemode);
    }

    [Fact]
    public void A_game_from_the_game_list_running_from_a_library_folder_becomes_that_games_program_and_names_its_library_id()
    {
        var hollow = new LibraryGame { Id = "steam:367520", Name = "Hollow Knight", Folder = @"D:\Lib\Hollow Knight" };
        var saved = new Saved();
        using var host = Host(saved, hollow);
        var engine = new Engine { SystemEffects = false, Library = host };
        engine.Use(new GovernorConfig { AutoGamemode = new() { OffDelaySeconds = 0, Games = [new GameEntry("kostesthollow", null, false)] } });
        var lookups = 0;
        string? Path(int pid) { lookups++; return pid == 10 ? @"D:\Lib\Hollow Knight\kostesthollow.exe" : null; }
        var game = P(10, "kostesthollow.exe", 100);
        Assert.True(engine.IsGame("kostesthollow"));                     // a game already, by the user's list
        engine.LearnLibrary([game], Path);
        Assert.Equal(1, lookups);
        Assert.Equal(new[] { "kostesthollow" }, host.Games.Single().Programs);
        engine.LearnLibrary([game, P(11, "kostesthollow.exe", 200)], Path);  // the same program again (a restart): known, not looked up
        Assert.Equal(1, lookups);
        engine.Automatic([game]);
        Assert.True(engine.Gamemode);
        Assert.Equal("steam:367520", engine.GamemodeLibraryId);             // the phone rings this game in its library
    }

    [Fact]
    public void A_game_turned_off_or_marked_never_a_game_doesnt_turn_gamemode_on()
    {
        var portal = new LibraryGame { Id = "steam:620", Name = "Portal 2", Folder = @"D:\Lib\Portal 2", Programs = ["kostestportal2"] };
        using var host = Host(new Saved(), portal);
        var engine = new Engine { SystemEffects = false, Library = host };
        engine.Use(new GovernorConfig { AutoGamemode = new() { LibraryOff = ["steam:620"] } });
        engine.LearnLibrary([], _ => null);
        Assert.False(engine.IsGame("kostestportal2"));

        engine.Use(new GovernorConfig { AutoGamemode = new() { Games = [new GameEntry("kostestportal2", null, true)] } });
        engine.LearnLibrary([], _ => null);
        Assert.False(engine.IsGame("kostestportal2")); // "never a game" in the game list wins

        engine.Use(new GovernorConfig());
        engine.LearnLibrary([], _ => null);
        Assert.True(engine.IsGame("kostestportal2"));
    }

    [Fact]
    public void Without_a_library_the_engine_looks_nothing_up()
    {
        var engine = new Engine { SystemEffects = false };
        engine.Use(new GovernorConfig());
        var lookups = 0;
        engine.LearnLibrary([P(10, "a.exe", 1)], _ => { lookups++; return null; });
        using var host = Host(new Saved());
        engine.Library = host;
        engine.LearnLibrary([P(10, "a.exe", 1)], _ => { lookups++; return null; });
        Assert.Equal(0, lookups);
    }

    [Fact]
    public void A_rescan_that_found_nothing_new_doesnt_count_as_a_change()
    {
        var a = "{\n  \"Version\": 1,\n  \"Updated\": \"2026-12-08T10:00:00Z\",\n  \"Games\": []\n}";
        Assert.True(GameLibrary.Same(a, a.Replace("10:00", "11:00")));
        Assert.False(GameLibrary.Same(a, a.Replace("[]", "[{}]")));
        Assert.True(GameLibraryHost.Counts("appmanifest_730.acf"));
        Assert.False(GameLibraryHost.Counts("downloading"));
        Assert.False(GameLibraryHost.Counts("730_chunk.tmp"));
    }

    /// <summary>
    /// The per-tick cost once every process was looked at: 300 processes, a 200-game library, no lookup. With KOS_MEASURE=1 it also reads
    /// this PC's own launchers and prints what it found and how long it took:
    /// $env:KOS_MEASURE=1; dotnet test governor\tests\KosGovernor.Core.Tests --filter GameLibraryTests.Cost --logger "console;verbosity=detailed"
    /// </summary>
    [Fact]
    public void Cost()
    {
        var games = Enumerable.Range(0, 200).Select(i => new LibraryGame { Id = $"steam:{i}", Name = $"G{i}", Folder = $@"D:\Lib\G{i}" }).ToArray();
        using var host = Host(new Saved(), games);
        var engine = new Engine { SystemEffects = false, Library = host };
        engine.Use(new GovernorConfig());
        var snapshot = Enumerable.Range(100, 300).Select(i => P(i, $"kostestp{i}.exe", i)).ToList();
        var lookups = 0;
        engine.LearnLibrary(snapshot, _ => { lookups++; return @"C:\Windows\x.exe"; });
        Assert.Equal(300, lookups);
        for (var i = 0; i < 5000; i++) engine.LearnLibrary(snapshot, _ => { lookups++; return null; }); // past the JIT's first tier
        var sw = Stopwatch.StartNew();
        const int Rounds = 20000;
        for (var i = 0; i < Rounds; i++) engine.LearnLibrary(snapshot, _ => { lookups++; return null; });
        sw.Stop();
        Assert.Equal(300, lookups); // nothing looked up again
        if (Environment.GetEnvironmentVariable("KOS_MEASURE") != "1") return;
        output.WriteLine($"LearnLibrary, 300 processes already seen, 200 games: {sw.Elapsed.TotalMicroseconds / Rounds:0.00} µs per tick");
        var scan = Stopwatch.StartNew();
        var real = GameLibrary.Scan(LibraryRoots.Local(), null);
        output.WriteLine($"This PC: {real.Games.Count} game(s) from {string.Join(", ", real.Launchers)} in {scan.ElapsedMilliseconds} ms");
        foreach (var g in real.Games) output.WriteLine($"  {g.Id} · {g.Name} · {g.Folder} · cover {(g.Cover is null ? "none" : Path.GetFileName(g.Cover))} · icon {g.Icon is not null} · played {g.LastPlayed:yyyy-MM-dd}");
        var json = System.Text.Json.JsonSerializer.Serialize(real, GovernorJson.Default.GameLibraryFile);
        output.WriteLine($"games.json would be {json.Length / 1024.0:0.0} KB");
    }

    readonly Xunit.Abstractions.ITestOutputHelper output;
    public GameLibraryTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;

    [Fact]
    public void The_cache_round_trips_through_its_json()
    {
        var file = new GameLibraryFile { Games = [new LibraryGame { Id = "steam:1", Name = "A", Folder = @"C:\A", Programs = ["a"], LastPlayed = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) }] };
        var json = System.Text.Json.JsonSerializer.Serialize(file, GovernorJson.Default.GameLibraryFile);
        Assert.DoesNotContain("Cover", json); // nothing written for what isn't there
        var back = System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GameLibraryFile)!;
        Assert.Equal(("steam:1", "a", file.Games[0].LastPlayed), (back.Games[0].Id, back.Games[0].Program, back.Games[0].LastPlayed));
    }
}
