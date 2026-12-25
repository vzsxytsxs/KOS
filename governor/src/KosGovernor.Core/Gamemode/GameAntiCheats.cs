using System.IO.Enumeration;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>What was found in a game's folder. <see cref="Problem"/>: why it couldn't be checked whole, which counts as found.</summary>
public sealed record AntiCheatScan(IReadOnlyList<string> Found, string? Problem)
{
    public bool Clean => Found.Count == 0 && Problem is null;
}

/// <summary>
/// Anti-cheats a game carries in its own folder, by file and folder name only (nothing is opened). The file names are SteamDB's public detection rules
/// (github.com/SteamDatabase/FileDetectionRuleSets, rules.ini [AntiCheat], MIT; read 2026-12-25); the folder names are the ones those files sit in.
/// A clean folder doesn't prove there is none: some leave nothing there (Steam's VAC), so the user's own word is asked for too (<see cref="AntiCheatGuard"/>).
/// </summary>
public static class GameAntiCheats
{
    const string Eac = "Easy Anti-Cheat", Ace = "Anti-Cheat Expert", GameGuard = "nProtect GameGuard", Punk = "PunkBuster", Xigncode = "XIGNCODE3", Cipher = "BlackCipher";

    static readonly (string Name, string AntiCheat)[] Folders =
    [
        ("EasyAntiCheat", Eac), ("BattlEye", "BattlEye"), ("GameGuard", GameGuard), ("XIGNCODE", Xigncode), ("AntiCheatExpert", Ace), ("AceAntibotClient", Ace),
        ("HShield", "HackShield"), ("Punkbuster", Punk), ("FredaikisAntiCheat", "Fredaikis AntiCheat"),
    ];

    static readonly (string Name, string AntiCheat)[] Files =
    [
        ("EasyAntiCheat_Setup.exe", Eac), ("EasyAntiCheat_EOS_Setup.exe", Eac), ("EasyAntiCheat.dll", Eac), ("EasyAntiCheat_x64.dll", Eac), ("eac_server64.dll", Eac),
        ("BEService.exe", "BattlEye"), ("BEService_x64.exe", "BattlEye"), ("gameguard.des", GameGuard), ("EAAntiCheat.Installer.exe", "EA Javelin"),
        ("Randgrid.sys", "Ricochet"), ("anybrainSDK.dll", "Anybrain"), ("Cerebro.dll", "Anybrain"), ("BlackCall.aes", Cipher), ("BlackCall64.aes", Cipher), ("BlackCat64.sys", Cipher),
        ("equ8_conf.json", "EQU8"), ("HSInst.dll", "HackShield"), ("NeacSafe64.sys", "NetEase Anti-Cheat Expert"), ("NeacSafe64_ex.sys", "NetEase Anti-Cheat Expert"),
        ("NEP2.dll", "NetEase Yidun"), ("PnkBstrA.exe", Punk), ("pbsvc.exe", Punk), ("pbsv.dll", Punk), ("TP3Helper.exe", "TenProtect"),
    ];

    /// <summary>More entries than any game has; past it the folder counts as not checked.</summary>
    internal const int MaxEntries = 500_000;
    /// <summary>Folders waiting to be looked at, and how long a path may be: a folder made to exhaust the engine's memory isn't followed to its end.</summary>
    const int MaxWaiting = 50_000, MaxPath = 1024;
    /// <summary>Folders above the program's own looked at by name when no launcher says where the game starts (Unreal: Game\Binaries\Win64\game.exe).</summary>
    const int Above = 3;

    internal static string? Match(ReadOnlySpan<char> name, bool folder)
    {
        foreach (var (n, antiCheat) in folder ? Folders : Files) if (name.Equals(n, StringComparison.OrdinalIgnoreCase)) return antiCheat;
        return !folder && name.EndsWith(".xem", StringComparison.OrdinalIgnoreCase) ? Xigncode : null;
    }

    /// <summary>The folder the engine looks through for a library game: its install folder, or for an added program (no launcher says where the game starts) the program's own and the ones above.</summary>
    internal static (string? Folder, bool Above) Where(LibraryGame game) => (game.Folder, game.Launcher == "Added");

    public static AntiCheatScan ScanGame(LibraryGame game) { var (folder, above) = Where(game); return Scan(folder, above); }

    /// <summary>Looks through the whole of <paramref name="folder"/>. <paramref name="above"/>: it is only the program's own folder, so the ones over it are looked at too (their own entries, not what is inside).</summary>
    /// <param name="stop">The answer isn't needed anymore (the game closed).</param>
    public static AntiCheatScan Scan(string? folder, bool above = false, int max = MaxEntries, Func<bool>? stop = null)
    {
        if (string.IsNullOrEmpty(folder)) return new([], Txt.AntiCheatScanNoFolder);
        if (SteamLibrary.LocalFolder(folder) is null || !OnThisPc(folder)) return new([], Txt.AntiCheatScanNotLocal); // never a share: it would get this PC's credentials
        if (GameLibrary.SharedFolder(folder)) return new([], Txt.AntiCheatScanShared);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        string? problem = IsLink(folder) ? Txt.AntiCheatScanLink(Path.GetFileName(folder)) : null;
        var left = max;
        var folders = new Stack<string>();
        folders.Push(folder);
        try
        {
            while (problem is null && left >= 0 && folders.TryPop(out var dir))
                foreach (var (path, isLink) in Look(dir, found, More))
                {
                    // Not followed (it could lead anywhere, or in circles), so what is behind it wasn't checked.
                    if (isLink) problem ??= Txt.AntiCheatScanLink(Path.GetFileName(path)); else if (path.Length > MaxPath || folders.Count >= MaxWaiting) problem ??= Txt.AntiCheatScanTooBig;
                    else folders.Push(path);
                }
            var up = above ? Path.GetDirectoryName(folder.TrimEnd('\\')) : null;
            for (var i = 0; i < Above && up is not null && !GameLibrary.SharedFolder(up); i++, up = Path.GetDirectoryName(up))
                foreach (var _ in Look(up, found, More)) { }
            if (left < 0) problem ??= Txt.AntiCheatScanTooBig;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { problem ??= ex.Message; }
        return new(found.ToList(), problem);

        bool More()
        {
            if (stop?.Invoke() == true) left = 0; // counts as not checked
            return --left >= 0;
        }
    }

    /// <summary>Not a network drive with a letter.</summary>
    internal static bool OnThisPc(string folder, Func<string, DriveType>? type = null)
    {
        try { return (type ?? (d => new DriveInfo(d).DriveType))(folder[..1]) is not (DriveType.Network or DriveType.NoRootDirectory or DriveType.Unknown); }
        catch (ArgumentException) { return false; }
    }

    static bool IsLink(string folder)
    {
        try { return (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } // the search itself says why
    }

    /// <summary>The folders in <paramref name="dir"/>; what matches goes to <paramref name="found"/>. A folder that can't be read throws.</summary>
    static FileSystemEnumerable<(string Path, bool IsLink)> Look(string dir, SortedSet<string> found, Func<bool> goOn)
    {
        var more = true;
        return new(dir, (ref FileSystemEntry e) => (e.ToFullPath(), (e.Attributes & FileAttributes.ReparsePoint) != 0),
            new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0, RecurseSubdirectories = false })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
            {
                if (!more || !(more = goOn())) return false;
                if (Match(e.FileName, e.IsDirectory) is { } name) found.Add(name);
                return e.IsDirectory;
            },
        };
    }

    /// <summary>
    /// Riot Vanguard and FACEIT while one of their services or drivers isn't stopped (<see cref="AntiCheats"/> names them). One whose state Windows doesn't tell counts as loaded.
    /// </summary>
    public static IReadOnlyList<string> Loaded(Func<string, uint?>? state = null)
    {
        state ??= GamemodeSystem.Scm.State;
        return AntiCheats.Installed(name =>
        {
            try { return state(name) is not (null or GamemodeSystem.Scm.Stopped); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return true; }
        });
    }
}
