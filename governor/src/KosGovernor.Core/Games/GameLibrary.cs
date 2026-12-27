using System.Text.Json.Serialization;

namespace KosGovernor.Core;

/// <summary>
/// One installed game, as KOS Engine caches it in games.json for the toolbox's Games page, KOS Start and the phone.
/// <see cref="Id"/> is the launcher and the launcher's own id ("steam:730", "riot:valorant.live", "added:..."): Play builds the launch
/// from it on the PC (<see cref="GameLaunch"/>), never from text another program wrote.
/// </summary>
public sealed class LibraryGame
{
    public string Id { get; set; } = "";
    /// <summary>The launcher's name as shown ("Steam", "Riot", ...; "Added" for a program the user added).</summary>
    public string Launcher { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The install folder: a process whose program is inside it counts as this game.</summary>
    public string Folder { get; set; } = "";
    /// <summary>The game's program when the launcher names it, or the first one KOS Engine saw running from the folder; null = not known yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Exe { get; set; }
    /// <summary>Every program name (without ".exe") seen running from the folder, first the main one.</summary>
    public List<string> Programs { get; set; } = new();
    /// <summary>The cover the user chose (<see cref="GameCovers"/>), else one from the launcher's own local cache, else one downloaded
    /// (opt-in, <see cref="CoverDownload"/>); null = show <see cref="Exe"/>'s icon.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Cover { get; set; }
    /// <summary>An icon file the launcher keeps (.ico); used when there is no cover and no program yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Icon { get; set; }
    /// <summary>The launcher's last-played time (UTC); null when it doesn't record one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTime? LastPlayed { get; set; }
    /// <summary>The launcher's own window where its storage is managed (null = none known): Steam's storage manager.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Storage { get; set; }
    /// <summary>Launcher-specific part Play needs (Riot: RiotClientServices.exe; Epic: namespace:catalog:app; Battle.net: code:Battle.net.exe; Minecraft: MinecraftLauncher.exe); validated again at launch.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? LaunchData { get; set; }

    /// <summary>The program name the per-game settings and the game list use: the main program, else null (not known yet).</summary>
    [JsonIgnore] public string? Program => Programs.Count > 0 ? Programs[0] : Exe is { } e ? GameList.Key(Path.GetFileName(e)) : null;
}

/// <summary>games.json: the library KOS Engine keeps (admin-written, readable by the user for KOS Start).</summary>
public sealed class GameLibraryFile
{
    public int Version { get; set; } = 1;
    public DateTime Updated { get; set; }
    public List<LibraryGame> Games { get; set; } = new();
    /// <summary>Launchers found on this PC, and the ones whose files couldn't be read (shown on the Games page).</summary>
    public List<string> Launchers { get; set; } = new();
}

/// <summary>A program the user added as a game (the Games page's "Add a game"), kept in config.json.</summary>
public sealed class AddedGame
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

/// <summary>Where the readers look; the tests point it at synthetic folders and a fake registry. <see cref="Covers"/>: the user's chosen covers
/// (<see cref="GameCovers"/>); <see cref="Downloaded"/>: the covers downloaded before, null while the option is off (<see cref="CoverDownload"/>).</summary>
public sealed record LibraryRoots(string ProgramData, string? SteamPath, IRegistryView Registry, string? Covers = null, string? Downloaded = null, string? LocalAppData = null, Func<string, string?>? PackageFolder = null)
{
    public static LibraryRoots Local() => new(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), SteamLibrary.SteamPath(), LocalRegistry.Local, GameCovers.Folder,
        LocalAppData: Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}

/// <summary>The registry as the readers see it: "HKLM\..." or "HKCU\..." paths; a missing key or value is null, never an exception.</summary>
public interface IRegistryView
{
    string[] SubKeys(string path);
    string? Value(string path, string name);
}

public sealed class LocalRegistry : IRegistryView
{
    public static readonly LocalRegistry Local = new();

    static Microsoft.Win32.RegistryKey? Open(string path)
    {
        var hive = path.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase)
            ? Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
            : Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64);
        using (hive) return hive.OpenSubKey(path[5..]);
    }

    public string[] SubKeys(string path)
    {
        try { using var k = Open(path); return k?.GetSubKeyNames() ?? []; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return []; }
    }

    public string? Value(string path, string name)
    {
        try { using var k = Open(path); return k?.GetValue(name) as string; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }
}

/// <summary>
/// Reads the installed games of every launcher from their own local files and registry values: no sign-in, no network. Each reader
/// skips a launcher that isn't installed and a file that is missing, too big or not well formed, in silence (no exception leaves).
/// These files are the user's (any program can write them) and the engine reads them as administrator: paths must be full local
/// folders (<see cref="SteamLibrary.LocalFolder"/>), files have size caps, and nothing here runs or opens what they name.
/// </summary>
public static class GameLibrary
{
    public const int MaxGames = 2000, MaxCoverBytes = 4 << 20, MaxSmallFile = 1 << 20;

    public static string FilePath => Path.Combine(ConfigStore.Directory, "games.json");

    static string? Problem() => ConfigStore.FolderProblem() ?? (File.Exists(FilePath) ? ConfigStore.OwnerProblem(FilePath) : null);

    /// <summary>All launchers, then the added programs; each game once (by id), named, with a folder.</summary>
    public static GameLibraryFile Scan(LibraryRoots roots, IEnumerable<AddedGame>? added, GameLibraryFile? previous = null)
    {
        var file = new GameLibraryFile { Updated = DateTime.UtcNow };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Take(string launcher, Func<IEnumerable<LibraryGame>> read)
        {
            List<LibraryGame> games;
            try { games = read().ToList(); }
            catch (Exception ex) { Log.Warn($"Game library: {launcher} couldn't be read ({ex.GetType().Name}: {ex.Message})."); return; }
            if (games.Count > 0) file.Launchers.Add(launcher);
            foreach (var g in games)
            {
                // Rockstar's launcher also lists its games bought on another store: that store's entry starts them as they were bought
                if (launcher == "Rockstar" && file.Games.Exists(o => o.Folder.Equals(g.Folder, StringComparison.OrdinalIgnoreCase))) continue;
                if (file.Games.Count < MaxGames && g.Id.Length > 0 && g.Name.Length > 0 && seen.Add(g.Id)) file.Games.Add(g);
            }
        }
        Take("Steam", () => SteamLibrary.Library(roots.SteamPath));
        foreach (var (name, reader) in LauncherReaders.All) Take(name, () => reader(roots));
        Take("Added", () => Added(added));
        Remember(file, previous);
        GameCovers.Apply(file, roots.Covers);
        CoverDownload.Apply(file, roots.Downloaded);
        return file;
    }

    /// <summary>What the engine learned before (the programs seen running from a game's folder) carries over to the new scan.</summary>
    internal static void Remember(GameLibraryFile file, GameLibraryFile? previous)
    {
        if (previous is null) return;
        var old = previous.Games.Where(g => g.Id.Length > 0).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var g in file.Games)
        {
            if (!old.TryGetValue(g.Id, out var was)) continue;
            foreach (var p in was.Programs) if (g.Programs.Count < MaxPrograms && GameList.Key(p) is { Length: > 0 } k && !g.Programs.Contains(k, StringComparer.OrdinalIgnoreCase)) g.Programs.Add(k);
            g.Exe ??= was.Exe is { } e && InFolder(e, g.Folder) ? e : null;
        }
    }

    public const int MaxPrograms = 8;

    /// <summary>Programs the user added: an existing local .exe; the folder is the program's own.</summary>
    internal static IEnumerable<LibraryGame> Added(IEnumerable<AddedGame>? added)
    {
        foreach (var a in added ?? [])
        {
            if (SteamLibrary.LocalFolder(a.Path) is not { } path || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            var name = string.IsNullOrWhiteSpace(a.Name) ? Path.GetFileNameWithoutExtension(path) : a.Name.Trim();
            yield return new LibraryGame
            {
                Id = AddedId(path), Launcher = "Added", Name = name.Length > 200 ? name[..200] : name,
                Folder = Path.GetDirectoryName(path) ?? "", Exe = path, Programs = [GameList.Key(Path.GetFileName(path))],
            };
        }
    }

    /// <summary>"added:" and the program's path in lower case: the same program added twice is one game.</summary>
    public static string AddedId(string path) => "added:" + path.ToLowerInvariant();

    /// <summary>Whether <paramref name="path"/> is inside <paramref name="folder"/> (a whole folder name, ignoring case).</summary>
    public static bool InFolder(string? path, string? folder) =>
        !string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(folder) && folder.Length >= 4
        && path.Length > folder.Length + 1 && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && path[folder.TrimEnd('\\').Length] == '\\';

    /// <summary>
    /// The game whose folder holds <paramref name="imagePath"/>: the deepest folder wins (a game inside another's folder). A launcher's files
    /// can name any folder (another account can write them): a <see cref="SharedFolder"/> holds no game (so Windows' own programs are no game's).
    /// </summary>
    public static LibraryGame? Owner(IReadOnlyList<LibraryGame> games, string imagePath)
    {
        LibraryGame? best = null;
        foreach (var g in games)
            if (InFolder(imagePath, g.Folder) && (best is null || g.Folder.Length > best.Folder.Length) && !SharedFolder(g.Folder)) best = g;
        return best;
    }

    static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
    static readonly string? Users = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'));
    static readonly string[] Top = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData }
        .Select(f => Environment.GetFolderPath(f).TrimEnd('\\')).Append(Users ?? "").Where(p => p.Length > 0).ToArray();

    /// <summary>A drive's root, the Windows folder or one inside it, a whole Program Files, ProgramData or Users folder, or a user's own folder.</summary>
    internal static bool SharedFolder(string folder)
    {
        var f = folder.TrimEnd('\\');
        return f.Length <= 2 || f.Equals(Windows, StringComparison.OrdinalIgnoreCase) || InFolder(f, Windows)
            || Top.Any(t => f.Equals(t, StringComparison.OrdinalIgnoreCase)) || Users is not null && string.Equals(Path.GetDirectoryName(f), Users, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Programs that run from a game's folder but aren't the game: crash reporters, installers, redistributables, anti-cheat setups,
    /// launchers' helpers. They never turn gamemode on by themselves and never become a game's program.
    /// </summary>
    public static bool IsHelper(string program)
    {
        var n = GameList.Key(program).ToLowerInvariant();
        foreach (var part in HelperParts) if (n.Contains(part)) return true;
        return false;
    }

    static readonly string[] HelperParts =
    [
        "crash", "report", "unins", "setup", "install", "redist", "vcredist", "dxsetup", "directx", "dotnet", "easyanticheat", "eac_",
        "battleye", "beservice", "updater", "update", "cefprocess", "webhelper", "helper", "uploader", "bugsplat", "sentry", "launcherpatcher",
        "prereq", "touchup", "cleanup",
    ];

    // ---------- the cache ----------

    /// <summary>The cache as the engine wrote it; null with no file, a refused folder/file or a file that isn't the library.</summary>
    public static GameLibraryFile? Load()
    {
        try
        {
            if (!File.Exists(FilePath) || Problem() is not null) return null;
            if (new FileInfo(FilePath).Length > 16 << 20) return null;
            return System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(FilePath), GovernorJson.Default.GameLibraryFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Engine only (elevated): writes the cache when it changed. Returns whether it wrote.</summary>
    public static bool Save(GameLibraryFile file)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(file, GovernorJson.Default.GameLibraryFile);
        ConfigStore.PrepareDirectory();
        if (Problem() is { } problem) { Log.Warn($"Game library: not saved ({problem})."); return false; }
        try { if (File.Exists(FilePath) && Same(File.ReadAllText(FilePath), json)) return false; }
        catch (IOException) { } // the old cache can't be read: written again
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        File.WriteAllText(FilePath + ".tmp", json);
        File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        return true;
    }

    /// <summary>The same library apart from the "Updated" time (a rescan that found nothing new doesn't rewrite the file).</summary>
    internal static bool Same(string a, string b) => Strip(a) == Strip(b);

    static string Strip(string json)
    {
        var i = json.IndexOf("\"Updated\"", StringComparison.Ordinal);
        if (i < 0) return json;
        var end = json.IndexOf('\n', i);
        return end < 0 ? json[..i] : json[..i] + json[end..];
    }

    /// <summary>A cover file a launcher keeps: inside <paramref name="cacheFolder"/>, .jpg/.png, not empty, under the size cap.</summary>
    internal static string? CoverFile(string path, string cacheFolder)
    {
        try
        {
            if (!InFolder(path, cacheFolder)) return null;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png")) return null;
            var info = new FileInfo(path);
            return info.Exists && info.Length is > 0 and <= MaxCoverBytes && (info.Attributes & FileAttributes.ReparsePoint) == 0 ? info.FullName : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>A small text file (missing, too big or unreadable = null).</summary>
    internal static string? ReadSmall(string path, int max = MaxSmallFile)
    {
        try
        {
            if (!File.Exists(path)) return null;
            // one handle: the length checked is the length read (a file swapped between a check and a second open can't be huge)
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length > max) return null;
            using var reader = new StreamReader(f);
            return AtMost(reader, max);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>The text, or null when it has more than <paramref name="max"/> characters (a file that grew after its length was checked).</summary>
    internal static string? AtMost(TextReader reader, int max)
    {
        var buffer = new char[max + 1];
        var n = reader.ReadBlock(buffer, 0, buffer.Length);
        return n > max ? null : new string(buffer, 0, n);
    }

    /// <summary>Files in a folder (missing or unreadable = none), at most <paramref name="max"/>.</summary>
    internal static List<string> Files(string dir, string pattern, int max)
    {
        try { return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern).Take(max).ToList() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    internal static List<string> Dirs(string dir, int max)
    {
        try { return Directory.Exists(dir) ? Directory.EnumerateDirectories(dir).Take(max).ToList() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }
}
