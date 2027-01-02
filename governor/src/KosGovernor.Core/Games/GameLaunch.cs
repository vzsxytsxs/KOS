using System.Text.RegularExpressions;

namespace KosGovernor.Core;

/// <summary>What Play starts: a program and its arguments, run as the signed-in user without administrator rights.</summary>
public sealed record LaunchCommand(string Program, string Arguments);

/// <summary>
/// Play: through the game's own launcher (steam://, the Riot Client, ...) so its DRM and anti-cheat start as they would from the
/// launcher; a program the user added starts directly. The command is built here from the cached entry's id, each part checked
/// against a strict pattern again (the cache came from files any program can write): nothing else from the cache is passed on.
/// </summary>
public static partial class GameLaunch
{
    [GeneratedRegex(@"^steam:([0-9]{1,10})$")] private static partial Regex SteamId();
    [GeneratedRegex(@"^ea:([A-Za-z0-9._:\-]{1,64})$")] private static partial Regex EaId();
    [GeneratedRegex(@"^ubisoft:([0-9]{1,10})$")] private static partial Regex UbisoftId();
    [GeneratedRegex(@"^(?:gog:[0-9]{1,15}|rockstar:[a-z0-9_]{1,30})$")] private static partial Regex OwnProgramId();
    [GeneratedRegex(@"^xbox:([A-Za-z0-9.\-]{3,50}_[a-z0-9]{13}![A-Za-z][A-Za-z0-9.]{0,63})$")] private static partial Regex PackageId();
    [GeneratedRegex(@"^battlenet:([a-z0-9_]{1,40})$")] private static partial Regex BattleNetId();
    [GeneratedRegex(@"^([A-Za-z0-9]{0,8}):(.+)$")] private static partial Regex BattleNetData();
    [GeneratedRegex(@"^riot:([a-z0-9_]{1,40})\.([a-z0-9_]{1,20})$")] private static partial Regex RiotId();

    /// <summary>Explorer opens a launcher's link (steam://...) as the user would by clicking it.</summary>
    internal static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>The command for <paramref name="game"/>; null with the reason when it can't be started.</summary>
    public static LaunchCommand? For(LibraryGame game, out string? problem)
    {
        problem = null;
        if (SteamId().Match(game.Id) is { Success: true } s) return new(Explorer, $"steam://rungameid/{s.Groups[1].Value}");
        if (RiotId().Match(game.Id) is { Success: true } r)
        {
            if (Client(game.LaunchData, "RiotClientServices.exe", "The Riot Client", out problem) is not { } client) return null;
            return new(client, $"--launch-product={r.Groups[1].Value} --launch-patchline={r.Groups[2].Value}");
        }
        if (game.Id.StartsWith("epic:", StringComparison.Ordinal))
        {
            var parts = (game.LaunchData ?? "").Split(':');
            if (parts.Length == 3 && parts.All(p => LauncherReaders.EpicPart().IsMatch(p)) && "epic:" + parts[2] == game.Id)
                return new(Explorer, $"com.epicgames.launcher://apps/{parts[0]}%3A{parts[1]}%3A{parts[2]}?action=launch&silent=true");
            problem = "The game's Epic manifest is incomplete.";
            return null;
        }
        if (EaId().Match(game.Id) is { Success: true } e) return new(Explorer, $"origin2://game/launch?offerIds={e.Groups[1].Value}&autoDownload=1");
        if (UbisoftId().Match(game.Id) is { Success: true } u) return new(Explorer, $"uplay://launch/{u.Groups[1].Value}");
        // an app of a package: Windows starts it, as its tile in the Start menu does
        if (PackageId().Match(game.Id) is { Success: true } x)
        {
            // still installed: with the package gone, a shortcut any program made with the same id would open instead
            if (InstalledPackages.Has(x.Groups[1].Value.Split('!')[0])) return new(Explorer, $@"shell:AppsFolder\{x.Groups[1].Value}");
            problem = "Windows says the game isn't installed.";
            return null;
        }
        if (BattleNetId().Match(game.Id) is { Success: true } b)
        {
            var data = BattleNetData().Match(game.LaunchData ?? "");
            if (Client(data.Success ? data.Groups[2].Value : null, "Battle.net.exe", "Battle.net", out problem) is not { } client) return null;
            // no known code: the game's page in Battle.net
            return new(client, data.Groups[1].Length > 0 ? $"--exec=\"launch {data.Groups[1].Value}\"" : $"--game={b.Groups[1].Value}");
        }
        if (game.Id == "minecraft:java") return Client(game.LaunchData, "MinecraftLauncher.exe", "The Minecraft Launcher", out problem) is { } minecraft ? new(minecraft, "") : null;
        if (OwnProgramId().IsMatch(game.Id))
        {
            // GOG games carry no DRM: the program the game's own .info names; a Rockstar game's own program brings its launcher up. Inside the game's folder.
            if (game.Exe is { } exe && GameLibrary.InFolder(exe, game.Folder) && SteamLibrary.LocalFolder(exe) == exe
                && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe))
            {
                if (NotAdmins(exe) is { } owner) { problem = owner; return null; }
                return new(exe, "");
            }
            problem = "The game's program wasn't found in its folder.";
            return null;
        }
        if (game.Id.StartsWith("added:", StringComparison.Ordinal))
            return Program(game.Exe, game.Id, out problem);
        problem = "KOS doesn't know how to start this launcher's games.";
        return null;
    }

    /// <summary>The launcher's own program, by its fixed name; null with the reason.</summary>
    static string? Client(string? path, string name, string who, out string? problem)
    {
        problem = path is null || SteamLibrary.LocalFolder(path) != path || !Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)
            ? $"{who} wasn't found." : NotAdmins(path);
        return problem is null ? path : null;
    }

    /// <summary>
    /// A launcher's program named by its own files or registry entry (Riot's client, a GOG game's program): those files can be written by any account, so
    /// the program must belong to SYSTEM, Administrators or TrustedInstaller, as an installer that ran elevated leaves it. Null = it does.
    /// </summary>
    static string? NotAdmins(string program) =>
        // a fixed drive only: a USB stick or a network drive can carry a file whose owner says Administrators from another PC
        !FixedDrive(program) ? $"{program} isn't on one of this PC's own drives, so KOS doesn't start it."
        : KosToolbox.Core.Persistence.AdminFolder.OwnerProblem(program) is null ? null
            : $"{program} isn't owned by an administrator (another account could have put it there), so KOS doesn't start it.";

    internal static bool FixedDrive(string path)
    {
        try { return Path.GetPathRoot(path) is { Length: 3 } root && new DriveInfo(root).DriveType == DriveType.Fixed; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>A program started directly: the cached path must still be the one the id names, local, an .exe, and exist.</summary>
    static LaunchCommand? Program(string? exe, string id, out string? problem)
    {
        problem = null;
        if (exe is null || SteamLibrary.LocalFolder(exe) is not { } path || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || GameLibrary.AddedId(path) != id)
        { problem = "The game's program isn't a local .exe."; return null; }
        if (!File.Exists(path)) { problem = $"{path} doesn't exist any more."; return null; }
        return new(path, "");
    }

    /// <summary>The launcher's own storage window (Steam: steam://open/storage); null when none is known.</summary>
    public static LaunchCommand? Storage(LibraryGame game) =>
        game.Storage == "steam://open/storage" && game.Id.StartsWith("steam:", StringComparison.Ordinal) ? new(Explorer, "steam://open/storage") : null;
}
