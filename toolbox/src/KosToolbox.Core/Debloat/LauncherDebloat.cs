using System.Text.Json;
using KosToolbox.Core.Startup;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Debloat;

/// <summary>A game launcher or GPU app: its id, name, icon, main program and the folders its own startup entries run from.</summary>
public sealed record Launcher(string Id, string Name, string Icon, Func<string?> Executable, Func<IReadOnlyList<string>> Roots, string[] Processes);

/// <summary>
/// Game launchers and GPU apps (Steam, Epic, Riot Client, EA app, Battle.net, NVIDIA App, AMD Software): one option each, starting with
/// Windows, turned off through Windows' own switches (Run and Startup-folder entries through StartupApproved, as Task Manager does;
/// scheduled tasks through their Enabled flag), so the entries stay where they are and come back with Undo. Only the entries whose program
/// lives in the launcher's own folders count, and never an anticheat's (Riot Vanguard's tray, Easy Anti-Cheat, BattlEye, FACEIT,
/// EA Javelin). Overlays, interface hardware acceleration, telemetry and the launchers' background services aren't offered: their settings
/// aren't documented by the vendors or the services install and update games (KOS-private decision 0027).
/// </summary>
public static class LauncherDebloat
{
    static readonly string[] DeniedFiles =
    {
        "vgtray.exe", "vgc.exe", "vgk.sys", "EasyAntiCheat.exe", "EasyAntiCheat_EOS.exe", "EasyAntiCheat_Setup.exe", "BEService.exe", "BEService_x64.exe",
        "FACEIT.exe", "FACEITService.exe", "EAAntiCheat.GameService.exe", "EAAntiCheat.GameServiceLauncher.exe", "EAAntiCheat.Installer.exe",
    };
    static readonly string[] DeniedFolders = { @"\Riot Vanguard\", @"\EasyAntiCheat", @"\BattlEye\", @"\FACEIT AC\", @"\EA\AC\" };

    /// <summary>An anticheat's program: never turned off from here, whatever folder it is in.</summary>
    public static bool IsAnticheat(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        var p = path.Replace('/', '\\');
        return DeniedFiles.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            || DeniedFolders.Any(f => p.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>An entry this launcher's option handles: a startup entry that can be switched, whose program is inside one of its folders and isn't an anticheat's.</summary>
    public static bool Owns(Launcher launcher, StartupEntry e)
    {
        if (e.Group is not (StartupGroup.Logon or StartupGroup.ScheduledTasks) || e.ImagePath is not { Length: > 0 } image) return false;
        if (IsAnticheat(image) || IsAnticheat(e.Command)) return false;
        var full = Normalize(image);
        return launcher.Roots().Any(r => full.StartsWith(Normalize(r).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    static string Normalize(string path)
    {
        try { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Replace('/', '\\'))); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }

    static readonly IStartupProvider[] Sources = { new RunKeyProvider(), new StartupFolderProvider(), new ScheduledTaskProvider() };

    /// <summary>Every Run, Startup-folder and scheduled-task entry now; a source that can't be read is left out (the log says why).</summary>
    public static IReadOnlyList<StartupEntry> Entries()
    {
        var list = new List<StartupEntry>();
        foreach (var source in Sources)
            try { list.AddRange(source.Collect(advanced: false)); }
            catch (Exception ex) { Persistence.Log.Warn($"Launcher debloat: {source.Name} couldn't be read: {ex.Message}"); }
        return list;
    }

    /// <summary>Not applied when every entry of the launcher starts, applied when none does (no entry at all: nothing starts), partly otherwise.</summary>
    internal static DebloatState State(IEnumerable<StartupEntry> owned)
    {
        var known = owned.Where(e => e.CanToggle).ToList();
        if (known.All(e => e.Enabled == false)) return DebloatState.Applied;
        return known.All(e => e.Enabled == true) ? DebloatState.NotApplied : DebloatState.Partial;
    }

    public static DebloatApp App(Launcher l) => App(l, Entries, StartupManager.SetEnabledAsync);

    /// <summary>The entries and the switch are given so that tests use fake entries and never touch this PC's startup.</summary>
    internal static DebloatApp App(Launcher l, Func<IReadOnlyList<StartupEntry>> entries, Func<StartupEntry, bool, CancellationToken, Task> set)
    {
        IEnumerable<StartupEntry> Owned() => entries().Where(e => Owns(l, e));
        async Task Switch(bool enable, CancellationToken ct)
        {
            foreach (var e in Owned().Where(e => e.CanToggle && e.Enabled == !enable).ToList())
            {
                ct.ThrowIfCancellationRequested();
                await set(e, enable, ct);
            }
        }
        return new DebloatApp
        {
            Id = l.Id, Name = l.Name, Icon = l.Icon, Processes = l.Processes,
            ForceClose = false, // a game or an update may be running: never ended from here
            Executable = l.Executable,
            Options = new[]
            {
                new DebloatOption
                {
                    // machine-wide entries and tasks need administrator; the elevated side finds the entries again from the catalog
                    Id = "autostart", Name = Txt.DebloatAutostart, Description = Txt.LauncherAutostartInfo(l.Name), NeedsAdmin = true,
                    Read = () => State(Owned()),
                    Apply = ct => Switch(enable: false, ct),
                    Undo = ct => Switch(enable: true, ct),
                },
            },
        };
    }

    // ---------- the launchers ----------

    static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    static string? Existing(params string[] paths) => paths.FirstOrDefault(File.Exists);

    /// <summary>Steam writes where it lives to HKCU\Software\Valve\Steam (SteamExe); the default folder otherwise.</summary>
    static string? SteamExe()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        var exe = (key?.GetValue("SteamExe") as string)?.Replace('/', '\\');
        return Existing(exe ?? "", Path.Combine(ProgramFilesX86, "Steam", "steam.exe"));
    }

    /// <summary>The Riot Client writes its path to ProgramData\Riot Games\RiotClientInstalls.json ("rc_default").</summary>
    internal static string? RiotClientExe(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("rc_default", out var p) && p.GetString() is { Length: > 0 } path && File.Exists(path) ? Path.GetFullPath(path.Replace('/', '\\')) : null;
        }
        catch (JsonException) { return null; }
    }

    static string? ReadRiotInstalls()
    {
        try { return File.ReadAllText(Path.Combine(ProgramData, "Riot Games", "RiotClientInstalls.json")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    static IReadOnlyList<string> Folder(string? exe) => exe is null ? Array.Empty<string>() : new[] { Path.GetDirectoryName(exe)! };

    public static IReadOnlyList<Launcher> All => new[]
    {
        new Launcher("steam", "Steam", "steam", SteamExe, () => Folder(SteamExe()), new[] { "steam" }),
        new Launcher("epic", "Epic Games Launcher", "epic",
            () => Existing(Path.Combine(ProgramFilesX86, @"Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"),
                Path.Combine(ProgramFilesX86, @"Epic Games\Launcher\Portal\Binaries\Win32\EpicGamesLauncher.exe")),
            () => new[] { Path.Combine(ProgramFilesX86, @"Epic Games\Launcher") }, new[] { "EpicGamesLauncher" }),
        new Launcher("riot", "Riot Client", "riot", () => RiotClientExe(ReadRiotInstalls()), () => Folder(RiotClientExe(ReadRiotInstalls())), new[] { "RiotClientServices", "Riot Client" }),
        new Launcher("ea", "EA app", "ea", () => Existing(Path.Combine(ProgramFiles, @"Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe")),
            () => new[] { Path.Combine(ProgramFiles, @"Electronic Arts\EA Desktop") }, new[] { "EADesktop" }),
        new Launcher("battlenet", "Battle.net", "battlenet", () => Existing(Path.Combine(ProgramFilesX86, @"Battle.net\Battle.net Launcher.exe"), Path.Combine(ProgramFilesX86, @"Battle.net\Battle.net.exe")),
            () => new[] { Path.Combine(ProgramFilesX86, "Battle.net") }, new[] { "Battle.net" }),
        new Launcher("nvidia-app", "NVIDIA App", "nvidia", () => Existing(Path.Combine(ProgramFiles, @"NVIDIA Corporation\NVIDIA app\CEF\NVIDIA App.exe")),
            () => new[] { Path.Combine(ProgramFiles, @"NVIDIA Corporation\NVIDIA app") }, new[] { "NVIDIA App" }),
        new Launcher("amd-software", "AMD Software: Adrenalin Edition", "amd", () => Existing(Path.Combine(ProgramFiles, @"AMD\CNext\CNext\RadeonSoftware.exe")),
            () => new[] { Path.Combine(ProgramFiles, @"AMD\CNext") }, new[] { "RadeonSoftware" }),
    };
}
