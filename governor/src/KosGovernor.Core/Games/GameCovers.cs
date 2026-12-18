using KosToolbox.Core.Persistence;

namespace KosGovernor.Core;

/// <summary>
/// The covers the user chose for games (the toolbox's Choose image): PNGs the toolbox saved, reduced and re-encoded, in the user's own
/// KOS data folder, named by a hash of the game's library id and a stamp ("&lt;hash&gt;-&lt;stamp&gt;.png"; Phase 17's "&lt;hash&gt;.png" too).
/// A new image gets a new name, so whatever keeps pictures by path (KOS Start, couch mode, the phone) shows the new one. The engine only
/// reads this folder (it runs elevated and the folder is the user's): it names the file in games.json as the game's cover.
/// </summary>
public static class GameCovers
{
    public static string Folder => Path.Combine(AppPaths.DataRoot, "Covers");

    /// <summary>The first 32 hex digits of the id's SHA-256, lower case (an id can hold any character).</summary>
    public static string Key(string gameId) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(gameId)))[..32].ToLowerInvariant();

    /// <summary>A new file name for the game's cover in <paramref name="folder"/>.</summary>
    public static string NewPath(string folder, string gameId) => Path.Combine(folder, $"{Key(gameId)}-{DateTime.UtcNow.Ticks:x}.png");

    /// <summary>The game's own cover in <paramref name="folder"/> (a file <see cref="GameLibrary.CoverFile"/> accepts, the newest), or null.</summary>
    public static string? Own(string folder, string gameId) =>
        Others(folder, gameId, null).Where(f => KeyOf(f) == Key(gameId)).Select(f => GameLibrary.CoverFile(f, folder)).OfType<string>().MaxBy(File.GetLastWriteTimeUtc);

    /// <summary>The key a cover file is named by ("&lt;key&gt;.png" or "&lt;key&gt;-&lt;stamp&gt;.png"); null for any other name.</summary>
    static string? KeyOf(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length == 32 || name.Length > 33 && name[32] == '-' ? name[..32] : null;
    }

    /// <summary>Every game's own cover in <paramref name="folder"/> by <see cref="Key"/>, read once (a library of 2000 games is one folder listing).</summary>
    public static Dictionary<string, string> All(string folder)
    {
        var found = new Dictionary<string, (string Path, DateTime Written)>(StringComparer.Ordinal);
        foreach (var f in GameLibrary.Files(folder, "*.png", 4 * GameLibrary.MaxGames))
        {
            if (KeyOf(f) is not { } key || GameLibrary.CoverFile(f, folder) is not { } cover) continue;
            var written = File.GetLastWriteTimeUtc(cover);
            if (!found.TryGetValue(key, out var had) || written > had.Written) found[key] = (cover, written);
        }
        return found.ToDictionary(p => p.Key, p => p.Value.Path, StringComparer.Ordinal);
    }

    /// <summary>The game's cover files in <paramref name="folder"/> but <paramref name="keep"/> (a replaced image, or all of them with null).</summary>
    public static IEnumerable<string> Others(string folder, string gameId, string? keep) =>
        GameLibrary.Files(folder, Key(gameId) + "*.png", 64).Where(f => !string.Equals(f, keep, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every game whose own cover is in <paramref name="folder"/> shows it instead of the launcher's (null folder: none).</summary>
    internal static void Apply(GameLibraryFile file, string? folder)
    {
        if (folder is null) return;
        var own = All(folder);
        if (own.Count == 0) return;
        foreach (var g in file.Games)
            if (own.TryGetValue(Key(g.Id), out var cover)) g.Cover = cover;
    }
}
