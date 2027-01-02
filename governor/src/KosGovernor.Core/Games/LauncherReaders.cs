using System.Text.Json;
using System.Text.RegularExpressions;

namespace KosGovernor.Core;

/// <summary>The readers of every launcher but Steam (<see cref="SteamLibrary.Library"/>), in the order the library lists them.</summary>
public static partial class LauncherReaders
{
    // Left out, on purpose: Amazon Games and itch.io keep their lists in SQLite databases, which would take a new library (and itch's holds the
    // account's key). Their games still count through "Add a game". Rockstar comes after the stores that sell its games (GameLibrary.Scan).
    public static readonly (string Name, Func<LibraryRoots, IEnumerable<LibraryGame>> Read)[] All =
    [
        ("Epic", Epic), ("GOG", Gog), ("EA", Ea), ("Ubisoft", Ubisoft), ("Riot", Riot),
        ("Xbox", Xbox), ("Battle.net", BattleNet), ("Rockstar", Rockstar), ("Minecraft", Minecraft),
    ];

    /// <summary>The folders whose files list each launcher's games (watched by the engine; registry-only launchers are read at start and on Refresh).</summary>
    public static IEnumerable<(string Folder, string Filter, bool Subfolders)> Watched(LibraryRoots roots)
    {
        yield return (EpicManifests(roots), "*.item", false);
        yield return (Path.Combine(roots.ProgramData, "Riot Games", "Metadata"), "*.yaml", true);
    }

    const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", Uninstall32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>Every Uninstall entry (both views of HKLM, and HKCU): its key path and name.</summary>
    static IEnumerable<(string Path, string Name)> UninstallEntries(IRegistryView reg)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in (string[])[@"HKLM\" + Uninstall, @"HKLM\" + Uninstall32, @"HKCU\" + Uninstall])
            foreach (var name in reg.SubKeys(root).Take(5000))
                if (seen.Add(name)) yield return ($@"{root}\{name}", name);
    }

    /// <summary>A program file inside <paramref name="folder"/> from a path relative to it (no "..", no other drive); null otherwise.</summary>
    internal static string? ProgramIn(string folder, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Length > 260) return null;
        var rel = relative.Trim().Replace('/', '\\').TrimStart('\\');
        if (rel.Contains(':') || rel.Split('\\').Any(p => p == "..") || !rel.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var path = Path.Combine(folder, rel);
        return GameLibrary.InFolder(path, folder) && SteamLibrary.LocalFolder(path) is { } p ? p : null;
    }

    static string Clip(string s) => s.Length > 200 ? s[..200] : s;

    // ---------- Epic ----------

    static string EpicManifests(LibraryRoots roots) => Path.Combine(roots.ProgramData, "Epic", "EpicGamesLauncher", "Data", "Manifests");

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,64}$")] internal static partial Regex EpicPart();

    /// <summary>
    /// Epic Games Launcher: one JSON manifest per install in %ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item (DisplayName,
    /// InstallLocation, LaunchExecutable, AppName, CatalogNamespace, CatalogItemId). Add-ons, engine plugins and incomplete installs are
    /// left out. Epic keeps no cover locally: the program's icon is shown.
    /// </summary>
    public static IEnumerable<LibraryGame> Epic(LibraryRoots roots)
    {
        foreach (var f in GameLibrary.Files(EpicManifests(roots), "*.item", 2000))
            if (EpicItem(GameLibrary.ReadSmall(f)) is { } g) yield return g;
    }

    internal static LibraryGame? EpicItem(string? json)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = true });
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            string? S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            bool B(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            if (B("bIsIncompleteInstall")) return null;
            if (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array
                && cats.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.String && c.GetString() is "addons" or "plugins" or "plugins/engine"))
                return null;
            var (app, ns, item, name) = (S("AppName"), S("CatalogNamespace"), S("CatalogItemId"), S("DisplayName")?.Trim());
            if (app is null || ns is null || item is null || !EpicPart().IsMatch(app) || !EpicPart().IsMatch(ns) || !EpicPart().IsMatch(item)) return null;
            if (string.IsNullOrEmpty(name) || SteamLibrary.LocalFolder(S("InstallLocation")) is not { } folder) return null;
            var exe = ProgramIn(folder, S("LaunchExecutable"));
            return new LibraryGame
            {
                Id = "epic:" + app, Launcher = "Epic", Name = Clip(name), Folder = folder, Exe = exe, LaunchData = $"{ns}:{item}:{app}",
                Programs = exe is null ? [] : [GameList.Key(Path.GetFileName(exe))],
            };
        }
        catch (JsonException) { return null; }
    }

    // ---------- GOG ----------

    [GeneratedRegex(@"^([0-9]{1,15})_is1$")] private static partial Regex GogKey();

    /// <summary>
    /// GOG: its installers' Uninstall entries ("&lt;id&gt;_is1", publisher GOG.com: name and folder), and the game's own
    /// goggame-&lt;id&gt;.info (JSON) for the main program (the primary play task). DLC (another root game, no play task) is left out.
    /// GOG games carry no DRM, so Play starts that program directly.
    /// </summary>
    public static IEnumerable<LibraryGame> Gog(LibraryRoots roots)
    {
        foreach (var (path, key) in UninstallEntries(roots.Registry))
        {
            if (GogKey().Match(key) is not { Success: true } m || roots.Registry.Value(path, "Publisher") != "GOG.com") continue;
            var id = m.Groups[1].Value;
            if (SteamLibrary.LocalFolder(roots.Registry.Value(path, "InstallLocation")) is not { } folder || !Directory.Exists(folder)) continue;
            var name = roots.Registry.Value(path, "DisplayName")?.Trim();
            if (string.IsNullOrEmpty(name)) continue;
            if (GogInfo(GameLibrary.ReadSmall(Path.Combine(folder, $"goggame-{id}.info")), id, folder) is not { } exe) continue;
            yield return new LibraryGame
            {
                Id = "gog:" + id, Launcher = "GOG", Name = Clip(name), Folder = folder, Exe = exe, Programs = [GameList.Key(Path.GetFileName(exe))],
            };
        }
    }

    /// <summary>The primary play task's program from a goggame-&lt;id&gt;.info; null for DLC, no task or a path outside the folder.</summary>
    internal static string? GogInfo(string? json, string id, string folder)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = true });
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            if (r.TryGetProperty("rootGameId", out var root) && root.ValueKind == JsonValueKind.String && root.GetString() != id) return null; // DLC
            if (!r.TryGetProperty("playTasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array) return null;
            foreach (var t in tasks.EnumerateArray())
                if (t.ValueKind == JsonValueKind.Object && t.TryGetProperty("isPrimary", out var p) && p.ValueKind == JsonValueKind.True
                    && t.TryGetProperty("type", out var type) && type.GetString() == "FileTask" && t.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String)
                    return ProgramIn(folder, path.GetString());
        }
        catch (JsonException) { } // not well formed: the program stays unknown (learned when the game runs)
        return null;
    }

    // ---------- EA app ----------

    [GeneratedRegex(@"<contentID>\s*([A-Za-z0-9._:\-]{1,64})\s*</contentID>", RegexOptions.IgnoreCase)] private static partial Regex EaContent();

    /// <summary>
    /// EA app: the Uninstall entries its installer writes (UninstallString with EAInstaller and Cleanup.exe: name and folder) and the
    /// game's __Installer\installerdata.xml for its content id, which Play hands to the EA app (origin2://game/launch?offerIds=...).
    /// </summary>
    public static IEnumerable<LibraryGame> Ea(LibraryRoots roots)
    {
        foreach (var (path, _) in UninstallEntries(roots.Registry))
        {
            var uninstall = roots.Registry.Value(path, "UninstallString") ?? "";
            if (!uninstall.Contains("EAInstaller", StringComparison.OrdinalIgnoreCase) || !uninstall.Contains("Cleanup.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (SteamLibrary.LocalFolder(roots.Registry.Value(path, "InstallLocation")) is not { } folder || !Directory.Exists(folder)) continue;
            var name = roots.Registry.Value(path, "DisplayName")?.Trim();
            if (string.IsNullOrEmpty(name)) continue;
            if (EaContent().Match(GameLibrary.ReadSmall(Path.Combine(folder, "__Installer", "installerdata.xml")) ?? "") is not { Success: true } m) continue;
            yield return new LibraryGame { Id = "ea:" + m.Groups[1].Value, Launcher = "EA", Name = Clip(name), Folder = folder };
        }
    }

    // ---------- Ubisoft Connect ----------

    /// <summary>
    /// Ubisoft Connect: HKLM\SOFTWARE\Ubisoft\Launcher\Installs\&lt;id&gt; → InstallDir (either registry view). The name is the install
    /// folder's (the real title is only in its binary cache).
    /// </summary>
    public static IEnumerable<LibraryGame> Ubisoft(LibraryRoots roots)
    {
        var seen = new HashSet<string>();
        foreach (var root in (string[])[@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", @"HKLM\SOFTWARE\Ubisoft\Launcher\Installs"])
            foreach (var id in roots.Registry.SubKeys(root).Take(1000))
            {
                if (id.Length is 0 or > 10 || !id.All(char.IsAsciiDigit) || !seen.Add(id)) continue;
                if (SteamLibrary.LocalFolder(roots.Registry.Value($@"{root}\{id}", "InstallDir")) is not { } folder || !Directory.Exists(folder)) continue;
                yield return new LibraryGame { Id = "ubisoft:" + id, Launcher = "Ubisoft", Name = Clip(Path.GetFileName(folder)), Folder = folder };
            }
    }

    // ---------- Riot ----------

    [GeneratedRegex(@"^([a-z0-9_]{1,40})\.([a-z0-9_]{1,20})$")] private static partial Regex RiotFolder();

    static readonly Dictionary<string, string> RiotNames = new()
    {
        ["league_of_legends"] = "League of Legends", ["valorant"] = "VALORANT", ["teamfighttactics"] = "Teamfight Tactics",
        ["bacon"] = "Legends of Runeterra",
    };

    /// <summary>
    /// Riot Client: %ProgramData%\Riot Games\Metadata\&lt;product&gt;.&lt;patchline&gt;\&lt;product&gt;.&lt;patchline&gt;.product_settings.yaml
    /// names the install folder (product_install_full_path); RiotClientInstalls.json names the client that starts it (rc_default).
    /// </summary>
    public static IEnumerable<LibraryGame> Riot(LibraryRoots roots)
    {
        var root = Path.Combine(roots.ProgramData, "Riot Games");
        var client = RiotClient(GameLibrary.ReadSmall(Path.Combine(root, "RiotClientInstalls.json")));
        foreach (var dir in GameLibrary.Dirs(Path.Combine(root, "Metadata"), 200))
        {
            var id = Path.GetFileName(dir);
            if (RiotFolder().Match(id) is not { Success: true } m) continue; // "Riot Client", "league_of_legends.live.game_patch"
            var folder = SteamLibrary.LocalFolder(YamlValue(GameLibrary.ReadSmall(Path.Combine(dir, id + ".product_settings.yaml")), "product_install_full_path"));
            if (folder is null || !Directory.Exists(folder)) continue;
            var (product, patchline) = (m.Groups[1].Value, m.Groups[2].Value);
            var name = RiotNames.TryGetValue(product, out var n) ? n : product.Replace('_', ' ');
            if (patchline != "live") name += $" ({patchline.ToUpperInvariant()})";
            var icon = Path.Combine(dir, id + ".ico");
            yield return new LibraryGame
            {
                Id = "riot:" + id, Launcher = "Riot", Name = name, Folder = folder, LaunchData = client,
                Icon = File.Exists(icon) && new FileInfo(icon).Length <= GameLibrary.MaxCoverBytes ? icon : null,
            };
        }
    }

    /// <summary>The Riot Client's program from RiotClientInstalls.json (rc_default, else rc_live): a local RiotClientServices.exe only.</summary>
    internal static string? RiotClient(string? json)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var key in (string[])["rc_default", "rc_live"])
                if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                    && SteamLibrary.LocalFolder(v.GetString()) is { } exe && Path.GetFileName(exe).Equals("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase))
                    return exe;
        }
        catch (JsonException) { } // not well formed: Riot's games can't be started from KOS (still listed)
        return null;
    }

    /// <summary>A top-level "key: value" of a YAML file (quotes taken off); null when absent.</summary>
    internal static string? YamlValue(string? yaml, string key)
    {
        if (yaml is null) return null;
        foreach (var raw in yaml.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (!line.StartsWith(key + ":", StringComparison.Ordinal)) continue;
            var v = line[(key.Length + 1)..].Trim();
            if (v.Length >= 2 && v[0] == '"' && v[^1] == '"') v = v[1..^1];
            return v.Length == 0 ? null : v;
        }
        return null;
    }
}
