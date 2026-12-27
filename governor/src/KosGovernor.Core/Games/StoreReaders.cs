using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace KosGovernor.Core;

/// <summary>Xbox / Game Pass, Battle.net, Rockstar and Minecraft: read from the registry and one small file per game, like the other launchers.</summary>
public static partial class LauncherReaders
{
    // ---------- packages (Xbox app, Microsoft Store) ----------

    /// <summary>The signed-in user's packages as Windows lists them for the shell: the full name, its folder (PackageRootFolder), and a subkey per app.</summary>
    internal const string Packages = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    [GeneratedRegex(@"^([A-Za-z0-9.\-]{3,50})_[0-9.]{1,40}_[A-Za-z0-9]{0,12}_[^_]{0,40}_([a-z0-9]{13})$")] private static partial Regex PackageFullName();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.]{0,63}$")] private static partial Regex AppId();

    const string BedrockName = "Microsoft.MinecraftUWP", MinecraftLauncherName = "Microsoft.4297127D64EC6";

    readonly record struct Package(string Key, string Name, string Family, string Folder);

    static IEnumerable<Package> PackagesOf(LibraryRoots roots)
    {
        foreach (var full in roots.Registry.SubKeys(Packages).Take(5000))
            if (PackageFullName().Match(full) is { Success: true } m && SteamLibrary.LocalFolder(roots.Registry.Value($@"{Packages}\{full}", "PackageRootFolder")) is { } folder)
                yield return new($@"{Packages}\{full}", m.Groups[1].Value, $"{m.Groups[1].Value}_{m.Groups[2].Value}", folder);
    }

    /// <summary>The app a package starts: <paramref name="wanted"/> when Windows lists it, else the first one listed; null with none.</summary>
    static string? AppOf(LibraryRoots roots, Package p, string? wanted)
    {
        var apps = roots.Registry.SubKeys(p.Key).Where(a => AppId().IsMatch(a)).ToList();
        return apps.Find(a => a.Equals(wanted, StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault();
    }

    /// <summary>
    /// Xbox app and Microsoft Store: a package with the game's own MicrosoftGame.config (the file every game made with Microsoft's game kit carries), with a
    /// program for the PC in it: add-ons have none. Older Store games without that file can't be told from any other app, so they are left out.
    /// </summary>
    public static IEnumerable<LibraryGame> Xbox(LibraryRoots roots)
    {
        foreach (var p in PackagesOf(roots))
        {
            if (p.Name.StartsWith(BedrockName, StringComparison.OrdinalIgnoreCase) || p.Name.Equals(MinecraftLauncherName, StringComparison.OrdinalIgnoreCase)) continue; // Minecraft's
            if (GameConfig(GameLibrary.ReadSmall(Path.Combine(p.Folder, "MicrosoftGame.config"))) is not { } config || AppOf(roots, p, config.App) is not { } app) continue;
            var exe = config.Programs.Select(x => ProgramIn(p.Folder, x)).FirstOrDefault(x => x is not null && !GameLibrary.IsHelper(Path.GetFileName(x)));
            yield return new LibraryGame
            {
                Id = $"xbox:{p.Family}!{app}", Launcher = "Xbox", Name = Clip(PackageTitle(config.Name, roots.Registry.Value(p.Key, "DisplayName"), p)), Folder = p.Folder, Exe = exe,
                Programs = config.Programs.Select(x => GameList.Key(Path.GetFileName(x))).Where(k => k.Length > 0 && !GameLibrary.IsHelper(k)).Distinct(StringComparer.OrdinalIgnoreCase).Take(GameLibrary.MaxPrograms).ToList(),
            };
        }
    }

    /// <summary>A plain name; one kept as a resource ("ms-resource:...", "@{...}") would need the package's resource file: its folder's or package's name then.</summary>
    static string PackageTitle(string? config, string? windows, Package p)
    {
        foreach (var n in (string?[])[config, windows])
            if (n?.Trim() is { Length: > 0 } name && !name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) && name[0] != '@') return name;
        // the Xbox app's own layout: <drive>:\XboxGames\<title>\Content
        if (Path.GetFileName(p.Folder).Equals("Content", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(Path.GetDirectoryName(p.Folder)) is { Length: > 0 } title) return title;
        return p.Name[(p.Name.LastIndexOf('.') + 1)..];
    }

    /// <summary>MicrosoftGame.config: the title, the PC program's app id and the PC programs; null when it isn't one or it has no PC program (an add-on).</summary>
    internal static (string? Name, string App, IReadOnlyList<string> Programs)? GameConfig(string? xml)
    {
        if (xml is null) return null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var game = XDocument.Load(reader).Root;
            if (game?.Name.LocalName != "Game") return null;
            string? A(XElement? e, string name) => e?.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
            var pc = game.Elements().Where(e => e.Name.LocalName == "ExecutableList").Elements().Where(e => e.Name.LocalName == "Executable"
                && A(e, "TargetDeviceFamily") is null or "PC" && !"true".Equals(A(e, "IsDevOnly"), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(A(e, "Name"))).Take(16).ToList();
            if (pc.Count == 0) return null;
            return (A(game.Elements().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals"), "DefaultDisplayName"), A(pc[0], "Id") ?? "Game", pc.Select(e => A(e, "Name")!).ToList());
        }
        catch (XmlException) { return null; }
    }

    // ---------- Battle.net ----------

    [GeneratedRegex(@"\\Battle\.net\\.*--uid=(?:""(?<uid>[A-Za-z0-9_]{1,40})""|(?<uid>[A-Za-z0-9_]{1,40})(?:\s|$))", RegexOptions.IgnoreCase)] private static partial Regex BattleNetUid();
    [GeneratedRegex(@"_(enus|engb|dede|eses|esmx|frfr|itit|jajp|kokr|plpl|ptbr|ptpt|ruru|thth|zhcn|zhtw)$")] private static partial Regex LocaleSuffix();

    /// <summary>Uninstall uid → the code Battle.net starts the game by (--exec="launch code"), where the case counts. A game not here opens its page in Battle.net.</summary>
    static readonly Dictionary<string, string> BattleNetCodes = new()
    {
        ["wow"] = "WoW", ["diablo3"] = "D3", ["fenris"] = "Fen", ["fen"] = "Fen", ["osi"] = "OSI", ["anbs"] = "ANBS", ["s1"] = "S1", ["s2"] = "S2", ["hs_beta"] = "WTCG",
        ["heroes"] = "Hero", ["prometheus"] = "Pro", ["w3"] = "W3", ["w1r"] = "W1R", ["w2r"] = "W2R", ["gryphon"] = "GRY", ["rtro"] = "RTRO", ["viper"] = "VIPR", ["odin"] = "ODIN",
        ["lazarus"] = "LAZR", ["zeus"] = "ZEUS", ["fore"] = "FORE", ["auks"] = "AUKS", ["wlby"] = "WLBY",
    };

    /// <summary>
    /// Battle.net: the Uninstall entries it writes for each game (its uninstaller with --uid=, name and folder). Its own list (product.db) has no published
    /// format and isn't read. Play goes to the Battle.net app (its own entry says where it is).
    /// </summary>
    public static IEnumerable<LibraryGame> BattleNet(LibraryRoots roots)
    {
        string? client = null;
        var games = new List<LibraryGame>();
        foreach (var (path, _) in UninstallEntries(roots.Registry))
        {
            var name = roots.Registry.Value(path, "DisplayName")?.Trim();
            if (string.IsNullOrEmpty(name) || SteamLibrary.LocalFolder(roots.Registry.Value(path, "InstallLocation")) is not { } folder) continue;
            if (name == "Battle.net") { client ??= ProgramIn(folder, "Battle.net.exe"); continue; }
            if (BattleNetUid().Match(roots.Registry.Value(path, "UninstallString") ?? "") is not { Success: true } m || !Directory.Exists(folder)) continue;
            var uid = LocaleSuffix().Replace(m.Groups["uid"].Value.ToLowerInvariant(), "");
            if (uid is "agent" or "battle_net") continue;
            games.Add(new LibraryGame { Id = "battlenet:" + uid, Launcher = "Battle.net", Name = Clip(name), Folder = folder });
        }
        foreach (var g in games) g.LaunchData = client is null ? null : $"{BattleNetCodes.GetValueOrDefault(g.Id["battlenet:".Length..])}:{client}";
        return games;
    }

    // ---------- Rockstar ----------

    [GeneratedRegex(@"-uninstall=([A-Za-z0-9_]{1,30})(?:""|\s|$)")] private static partial Regex RockstarTitle();

    /// <summary>Title → the program that starts it (the game's own: it brings the Rockstar launcher up) and the one that then runs, when it is another.</summary>
    static readonly Dictionary<string, (string Start, string? Runs)> RockstarPrograms = new()
    {
        ["gta5"] = ("PlayGTAV.exe", "GTA5"), ["gta5_gen9"] = ("PlayGTAV.exe", "GTA5_Enhanced"), ["rdr2"] = ("RDR2.exe", null), ["gta4"] = ("GTAIV.exe", null), ["gtasa"] = ("gta_sa.exe", null),
        ["gtavc"] = ("gta-vc.exe", null), ["gta3"] = ("gta3.exe", null), ["lanoire"] = ("LANoire.exe", null), ["mp3"] = ("MaxPayne3.exe", null), ["bully"] = ("Bully.exe", null),
        ["gta3unreal"] = (@"Gameface\Binaries\Win64\LibertyCity.exe", null), ["gtavcunreal"] = (@"Gameface\Binaries\Win64\ViceCity.exe", null), ["gtasaunreal"] = (@"Gameface\Binaries\Win64\SanAndreas.exe", null),
    };

    /// <summary>Rockstar Games Launcher: the Uninstall entries it writes (-uninstall=title, name and folder). One bought elsewhere is already listed there
    /// (<see cref="GameLibrary.Scan"/> leaves the second one out).</summary>
    public static IEnumerable<LibraryGame> Rockstar(LibraryRoots roots)
    {
        foreach (var (path, _) in UninstallEntries(roots.Registry))
        {
            var uninstall = roots.Registry.Value(path, "UninstallString") ?? "";
            if (!uninstall.Contains("Rockstar Games", StringComparison.OrdinalIgnoreCase) || RockstarTitle().Match(uninstall) is not { Success: true } m) continue;
            // it writes the folder with quotes around it, sometimes with an icon's ",0" after
            var location = roots.Registry.Value(path, "InstallLocation")?.Replace("\"", "");
            if (location?.EndsWith(",0", StringComparison.Ordinal) == true) location = location[..^2];
            var name = roots.Registry.Value(path, "DisplayName")?.Trim();
            if (string.IsNullOrEmpty(name) || SteamLibrary.LocalFolder(location) is not { } folder || !Directory.Exists(folder)) continue;
            var title = m.Groups[1].Value.ToLowerInvariant();
            var known = RockstarPrograms.TryGetValue(title, out var programs);
            var exe = known && ProgramIn(folder, programs.Start) is { } start && File.Exists(start) ? start : null;
            yield return new LibraryGame
            {
                Id = "rockstar:" + title, Launcher = "Rockstar", Name = Clip(name), Folder = folder, Exe = exe,
                Programs = exe is null ? [] : [programs.Runs ?? GameList.Key(Path.GetFileName(exe))],
            };
        }
    }

    // ---------- Minecraft ----------

    /// <summary>
    /// Minecraft: Java Edition, by its launcher (from the Microsoft Store, else the installer from minecraft.net), and Bedrock (a Store package). The Java
    /// game runs as javaw.exe, which the built-in game list already counts as Minecraft; the launcher alone counts as nothing.
    /// </summary>
    public static IEnumerable<LibraryGame> Minecraft(LibraryRoots roots)
    {
        var java = false;
        foreach (var p in PackagesOf(roots))
        {
            if (p.Name.Equals(BedrockName, StringComparison.OrdinalIgnoreCase) && AppOf(roots, p, null) is { } bedrock)
                yield return new LibraryGame { Id = $"xbox:{p.Family}!{bedrock}", Launcher = "Minecraft", Name = "Minecraft (Bedrock)", Folder = p.Folder, Programs = ["Minecraft.Windows"] };
            else if (!java && p.Name.Equals(MinecraftLauncherName, StringComparison.OrdinalIgnoreCase) && AppOf(roots, p, "Minecraft") is { } launcher)
            {
                java = true;
                var runtime = roots.LocalAppData is { } local ? Path.Combine(local, "Packages", p.Family, "LocalCache", "Local", "runtime") : null;
                yield return new LibraryGame { Id = $"xbox:{p.Family}!{launcher}", Launcher = "Minecraft", Name = JavaName, Folder = Directory.Exists(runtime) ? runtime : p.Folder, Programs = ["javaw"] };
            }
        }
        if (java) yield break;
        foreach (var (path, _) in UninstallEntries(roots.Registry))
        {
            if (roots.Registry.Value(path, "DisplayName")?.Trim() != "Minecraft Launcher" || SteamLibrary.LocalFolder(roots.Registry.Value(path, "InstallLocation")) is not { } folder) continue;
            if (ProgramIn(folder, "MinecraftLauncher.exe") is not { } launcher || !File.Exists(launcher)) continue;
            yield return new LibraryGame { Id = "minecraft:java", Launcher = "Minecraft", Name = JavaName, Folder = folder, LaunchData = launcher, Programs = ["javaw"] };
            yield break;
        }
    }

    const string JavaName = "Minecraft: Java Edition";
}
