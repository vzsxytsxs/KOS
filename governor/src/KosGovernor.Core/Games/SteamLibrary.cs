using System.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// Steam's KeyValues text (.vdf, .acf): "key" "value" pairs and "key" { ... } blocks, with // comments and \ escapes. Read defensively:
/// these files are the user's (any program can write them) and the governor runs as administrator, so a file over the size cap, nested
/// too deep, with too many entries or not well formed gives null, never an exception.
/// </summary>
public static class Vdf
{
    public const int MaxChars = 4 << 20, MaxDepth = 16, MaxEntries = 20000, MaxToken = 4096;

    /// <summary>A block: names compared ignoring case (Steam writes both "libraryfolders" and "LibraryFolders"); a value is a string or a block.</summary>
    public sealed class Node : Dictionary<string, object>
    {
        public Node() : base(StringComparer.OrdinalIgnoreCase) { }
        public Node? Block(string name) => TryGetValue(name, out var v) ? v as Node : null;
        public string? Text(string name) => TryGetValue(name, out var v) ? v as string : null;
    }

    /// <summary>The top level as a block; null when the text isn't well formed or passes a limit.</summary>
    public static Node? Parse(string? text)
    {
        if (text is null || text.Length > MaxChars) return null;
        var pos = 0;
        var entries = 0;
        var root = new Node();
        return ReadBlock(text, ref pos, root, 0, ref entries, top: true) ? root : null;
    }

    static bool ReadBlock(string s, ref int pos, Node into, int depth, ref int entries, bool top)
    {
        while (true)
        {
            var key = Token(s, ref pos, out var kind);
            if (kind == Kind.End) return top;                 // the file ends: fine only at the top
            if (kind == Kind.Close) return !top;              // a } closes a block, never the top level
            if (kind != Kind.Text || ++entries > MaxEntries) return false;
            var value = Token(s, ref pos, out kind);
            if (kind == Kind.Text) into[key!] = value!;
            else if (kind == Kind.Open)
            {
                if (depth + 1 >= MaxDepth) return false;
                var child = new Node();
                if (!ReadBlock(s, ref pos, child, depth + 1, ref entries, top: false)) return false;
                into[key!] = child;
            }
            else return false;
        }
    }

    enum Kind { Text, Open, Close, End, Bad }

    static string? Token(string s, ref int pos, out Kind kind)
    {
        // A loop, never a recursion: a file of nothing but conditionals must not overflow the elevated process's stack
        while (true)
        {
            while (pos < s.Length)
            {
                if (char.IsWhiteSpace(s[pos])) { pos++; continue; }
                if (s[pos] == '/' && pos + 1 < s.Length && s[pos + 1] == '/') { while (pos < s.Length && s[pos] != '\n') pos++; continue; }
                break;
            }
            if (pos >= s.Length) { kind = Kind.End; return null; }
            var c = s[pos];
            if (c == '{') { pos++; kind = Kind.Open; return null; }
            if (c == '}') { pos++; kind = Kind.Close; return null; }
            var sb = new StringBuilder();
            if (c == '"')
            {
                pos++;
                while (pos < s.Length && s[pos] != '"')
                {
                    var ch = s[pos++];
                    if (ch == '\\' && pos < s.Length)
                    {
                        var e = s[pos++];
                        sb.Append(e switch { 'n' => '\n', 't' => '\t', _ => e }); // \\ and \" are the ones Steam writes
                    }
                    else sb.Append(ch);
                    if (sb.Length > MaxToken) { kind = Kind.Bad; return null; }
                }
                if (pos >= s.Length) { kind = Kind.Bad; return null; } // no closing quote
                pos++;
            }
            else
            {
                // an unquoted word, up to white space or a brace (older files)
                while (pos < s.Length && !char.IsWhiteSpace(s[pos]) && s[pos] is not ('{' or '}' or '"'))
                {
                    sb.Append(s[pos++]);
                    if (sb.Length > MaxToken) { kind = Kind.Bad; return null; }
                }
                // a conditional like [$WIN32] after a value is skipped
                if (sb.Length > 0 && sb[0] == '[') continue;
            }
            kind = Kind.Text;
            return sb.ToString();
        }
    }
}

/// <summary>An installed Steam game: its app id, name and folder under steamapps\common (Steam's files don't name its program).</summary>
/// <remarks><paramref name="Library"/> is the library folder it was found in, <paramref name="LastPlayed"/> Steam's Unix time (0 = never).</remarks>
public sealed record SteamGame(int AppId, string Name, string InstallDir, string Library = "", long LastPlayed = 0);

/// <summary>A suggestion for the game list: the Steam game and, when the game list knows it by name, its program and whether it already counts as a game.</summary>
public sealed record SteamSuggestion(SteamGame Game, string? Program, bool InList);

/// <summary>
/// The Steam games installed on this PC, read only from Steam's own files: the library folders (steamapps\libraryfolders.vdf) and each
/// library's app manifests (steamapps\appmanifest_*.acf). Read by the game list's Steam suggestions and by KOS Engine's game library
/// (<see cref="GameLibrary"/>: at start and when these files change).
/// </summary>
public static class SteamLibrary
{
    public const int MaxManifests = 3000, MaxManifestBytes = 256 * 1024, MaxLibraries = 64;

    /// <summary>Steam's folder from HKCU\Software\Valve\Steam SteamPath; null when Steam isn't installed for this user.</summary>
    public static string? SteamPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath") is string p && LocalFolder(p.Replace('/', '\\')) is { } path ? path : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>
    /// A full local folder path (a drive letter, no share, device path or ".."), normalized; null otherwise. The files name any folder
    /// and the governor reads them as administrator: a share would send this PC's credentials to it, so only local drives are read.
    /// </summary>
    public static string? LocalFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 260) return null;
        var p = path.Trim().Replace('/', '\\');
        if (p.Length < 3 || !char.IsAsciiLetter(p[0]) || p[1] != ':' || p[2] != '\\') return null;
        if (p.Split('\\').Any(part => part == "..") || p.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || p.IndexOf(':', 2) >= 0) return null;
        return p.TrimEnd('\\');
    }

    /// <summary>The library folders listed in libraryfolders.vdf (both formats: "1" "D:\\Lib" and "0" { "path" "D:\\Lib" }), Steam's own first.</summary>
    public static List<string> Libraries(string steamPath, string? libraryFoldersText)
    {
        var list = new List<string>();
        void Add(string? p) { if (LocalFolder(p) is { } f && !list.Contains(f, StringComparer.OrdinalIgnoreCase) && list.Count < MaxLibraries) list.Add(f); }
        Add(steamPath);
        if (Vdf.Parse(libraryFoldersText)?.Block("libraryfolders") is { } root)
            foreach (var (k, v) in root)
            {
                if (!int.TryParse(k, out _)) continue; // "contentstatsid" and other values
                Add(v is Vdf.Node n ? n.Text("path") : v as string);
            }
        return list;
    }

    /// <summary>One app manifest; null when it isn't one (no AppState, no app id or name).</summary>
    public static SteamGame? Manifest(string? text)
    {
        if (Vdf.Parse(text)?.Block("AppState") is not { } app) return null;
        if (!int.TryParse(app.Text("appid"), out var id) || id <= 0) return null;
        var name = app.Text("name")?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200) return null;
        // StateFlags bit 4 = fully installed (an update in progress keeps it); a first download in progress has no game to play yet
        if (app.Text("StateFlags") is { } flags && (!long.TryParse(flags, out var f) || (f & 4) == 0)) return null;
        long.TryParse(app.Text("LastPlayed"), out var played);
        return new SteamGame(id, name, app.Text("installdir")?.Trim() ?? "", LastPlayed: Math.Max(0, played));
    }

    /// <summary>The games installed in every library (each app once). Files that can't be read or parsed are skipped.</summary>
    public static List<SteamGame> Installed(string steamPath)
    {
        var games = new Dictionary<int, SteamGame>();
        foreach (var lib in Libraries(steamPath, ReadSmall(Path.Combine(steamPath, "steamapps", "libraryfolders.vdf"))))
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(Path.Combine(lib, "steamapps"), "appmanifest_*.acf"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            try
            {
                foreach (var f in files.Take(MaxManifests))
                    if (Manifest(ReadSmall(f)) is { } g) games.TryAdd(g.AppId, g with { Library = lib });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a library that went away while listed */ }
        }
        return games.Values.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A file's text when it exists and is small; null otherwise.</summary>
    internal static string? ReadSmall(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxManifestBytes * 4L) return null;
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Each Steam game matched to the game list by name (letters and digits, ignoring case): its program and whether it counts as a game
    /// now. A game the list doesn't know has no program: the user names it (Steam's files don't say which .exe is the game).
    /// </summary>
    public static List<SteamSuggestion> Suggest(IEnumerable<SteamGame> installed, GameList list)
    {
        var byName = new Dictionary<string, GameEntry>();
        foreach (var e in list.Entries)
            if (e.DisplayName is { Length: > 0 } d) byName.TryAdd(Normalize(d), e);
        return installed.Select(g => byName.TryGetValue(Normalize(g.Name), out var e)
            ? new SteamSuggestion(g, GameList.Key(e.Name) + ".exe", !e.IsBlacklisted)
            : new SteamSuggestion(g, null, false)).ToList();
    }

    /// <summary>Steam's own tools that install like games but aren't (Steamworks Common Redistributables, runtimes).</summary>
    static bool IsTool(SteamGame g) => g.AppId is 228980 or 1070560 or 1391110 or 1628350 or 1493710
        || g.InstallDir.Equals("Steamworks Shared", StringComparison.OrdinalIgnoreCase);

    /// <summary>The library entries: folder steamapps\common\installdir (a plain folder name only), cover from Steam's own cache, Steam's last played.</summary>
    public static IEnumerable<LibraryGame> Library(string? steamPath)
    {
        if (steamPath is null) yield break;
        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        foreach (var g in Installed(steamPath))
        {
            if (IsTool(g) || g.InstallDir.Length == 0 || g.InstallDir.IndexOfAny(['\\', '/', ':']) >= 0 || g.InstallDir.Contains("..")) continue;
            yield return new LibraryGame
            {
                Id = $"steam:{g.AppId}", Launcher = "Steam", Name = g.Name, Folder = Path.Combine(g.Library, "steamapps", "common", g.InstallDir),
                Cover = Cover(cache, g.AppId), LastPlayed = g.LastPlayed > 0 ? DateTime.UnixEpoch.AddSeconds(g.LastPlayed) : null,
                Storage = "steam://open/storage",
            };
        }
    }

    /// <summary>
    /// The portrait cover Steam keeps for the library, in either layout: librarycache\&lt;id&gt;_library_600x900.jpg (older) or
    /// librarycache\&lt;id&gt;\[&lt;hash&gt;\]library_600x900.jpg / library_capsule.jpg (newer); header.jpg when no portrait one is kept.
    /// </summary>
    internal static string? Cover(string cache, int appId)
    {
        var dir = Path.Combine(cache, appId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var folders = new List<string> { dir };
        folders.AddRange(GameLibrary.Dirs(dir, 16));
        foreach (var name in (string[])["library_600x900.jpg", "library_capsule.jpg", "header.jpg"])
        {
            if (name == "library_600x900.jpg" && GameLibrary.CoverFile(Path.Combine(cache, $"{appId}_library_600x900.jpg"), cache) is { } old) return old;
            foreach (var f in folders)
                if (GameLibrary.CoverFile(Path.Combine(f, name), cache) is { } c) return c;
        }
        return null;
    }

    internal static string Normalize(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
