using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Drivers;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>One gamemode session of a game, as its history keeps it (the toolbox's Games panel, the phone's session summary).</summary>
public sealed class GameSessionSummary
{
    /// <summary>UTC.</summary>
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    /// <summary>Average FPS and the lowest 1 % of the once-a-second FPS readings, from RTSS while it measured the game; null without RTSS.</summary>
    public double? Fps { get; set; }
    public double? Low1 { get; set; }
    /// <summary>Average temperatures in °C; null when not measured (CPU: PawnIO; GPU: NVIDIA).</summary>
    public int? CpuTemp { get; set; }
    public int? GpuTemp { get; set; }
    /// <summary>The highest temperatures in °C (couch mode's game page shows these); null when not measured, and in a session kept before they were.</summary>
    public int? CpuTempMax { get; set; }
    public int? GpuTempMax { get; set; }
    /// <summary>The display driver's version (NVIDIA's own numbering for an NVIDIA card) and Windows' build (26200.1234).</summary>
    public string? Driver { get; set; }
    public string? Windows { get; set; }
    /// <summary>How many stutters, and how many with each cause (no list: that is the session report's); null in a session kept before they were recorded.</summary>
    public KosToolbox.Core.SystemInfo.SessionStutters? Stutters { get; set; }
}

public sealed class GameHistoryFile
{
    public int Version { get; set; } = 1;
    /// <summary>Per game program (without ".exe", as <see cref="GameList.Key"/>), newest first.</summary>
    public Dictionary<string, List<GameSessionSummary>> Games { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A mark in a game's history: the driver or Windows changed before a session, and whether the average FPS dropped after.</summary>
public sealed record GameHistoryMark(DateTime Start, string What, string From, string To, double? FpsBefore, double? FpsAfter)
{
    /// <summary>Average FPS fell by at least <see cref="GameHistory.DropShare"/> after the change.</summary>
    public bool Dropped => FpsBefore is { } b && FpsAfter is { } a && a < b * (1 - GameHistory.DropShare);
}

/// <summary>
/// game-history.json in the Governor folder (Users can read it): a summary of each game's gamemode sessions, written by KOS Engine when
/// gamemode ends. Local only. Kept: the newest <see cref="PerGame"/> sessions of the newest <see cref="MaxGames"/> games, none older than
/// <see cref="MaxAge"/>.
/// </summary>
public static class GameHistory
{
    public const int PerGame = 50, MaxGames = 200;
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(365);
    /// <summary>A session shorter than this isn't kept (a game opened and closed).</summary>
    public const int MinSeconds = 60;
    /// <summary>Sessions compared on each side of a change, and the fall that counts as a drop.</summary>
    public const int Compared = 3;
    public const double DropShare = 0.1;

    public static string FilePath => Path.Combine(ConfigStore.Directory, "game-history.json");

    /// <summary>Empty with no file, or a file that can't be trusted or read.</summary>
    public static GameHistoryFile Load(string? path = null)
    {
        path ??= FilePath;
        try
        {
            if (!File.Exists(path) || (path == FilePath && (ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(path)) is not null)) return new();
            if (new FileInfo(path).Length > 8 << 20) return new();
            var file = JsonSerializer.Deserialize(File.ReadAllText(path), GovernorJson.Default.GameHistoryFile) ?? new();
            file.Games = new(file.Games ?? new(), StringComparer.OrdinalIgnoreCase);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"Game history: {path} can't be read ({ex.Message}).");
            return new();
        }
    }

    /// <summary>The game's sessions, newest first, from every program it is known by.</summary>
    public static List<GameSessionSummary> For(GameHistoryFile file, IEnumerable<string> programs) =>
        programs.Select(GameList.Key).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(p => file.Games.GetValueOrDefault(p) ?? []).OrderByDescending(s => s.Start).ToList();

    /// <summary>Engine: adds a session (newest first) and applies the limits. False when it is too short to keep.</summary>
    public static bool Add(GameHistoryFile file, string program, GameSessionSummary session, DateTime nowUtc)
    {
        if (session.Minutes * 60 < MinSeconds) return false;
        var key = GameList.Key(program);
        var list = file.Games.GetValueOrDefault(key) ?? new();
        list.Insert(0, session);
        file.Games[key] = list;
        foreach (var (k, v) in file.Games.ToList())
        {
            v.RemoveAll(s => nowUtc - s.Start > MaxAge);
            if (v.Count > PerGame) v.RemoveRange(PerGame, v.Count - PerGame);
            if (v.Count == 0) file.Games.Remove(k);
        }
        foreach (var k in file.Games.OrderByDescending(g => g.Value[0].Start).Skip(MaxGames).Select(g => g.Key).ToList()) file.Games.Remove(k);
        return true;
    }

    public static void Save(GameHistoryFile file, string? path = null)
    {
        if (path is null) { ConfigStore.PrepareDirectory(); path = FilePath; }
        File.Delete(path + ".tmp"); // an old .tmp could be a hard link to another file
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(file, GovernorJson.Default.GameHistoryFile));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>Engine: adds the session to the file and saves it; failures are logged (a report is never lost for it).</summary>
    public static void Record(string program, GameSessionSummary session)
    {
        try
        {
            var file = Load();
            if (Add(file, program, session, DateTime.UtcNow)) Save(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warn($"Game history: the session of {program} wasn't saved ({ex.Message}).");
        }
    }

    /// <summary>Each driver or Windows change between two sessions (newest first), with the average FPS of up to <see cref="Compared"/>
    /// sessions on each side (null where none of them was measured).</summary>
    public static List<GameHistoryMark> Marks(IReadOnlyList<GameSessionSummary> newestFirst)
    {
        var marks = new List<GameHistoryMark>();
        var s = newestFirst.Reverse().ToList(); // oldest first
        for (var i = 1; i < s.Count; i++)
        {
            Mark(KosToolbox.Core.Text.Txt.GameHistoryDriver, s[i - 1].Driver, s[i].Driver, i);
            Mark(KosToolbox.Core.Text.Txt.GameHistoryWindows, s[i - 1].Windows, s[i].Windows, i);
        }
        marks.Reverse();
        return marks;

        void Mark(string what, string? from, string? to, int i)
        {
            if (from is null || to is null || from == to) return;
            marks.Add(new GameHistoryMark(s[i].Start, what, from, to, Average(s.Take(i).TakeLast(Compared)), Average(s.Skip(i).Take(Compared))));
        }
        static double? Average(IEnumerable<GameSessionSummary> list) =>
            list.Where(x => x.Fps is not null).Select(x => x.Fps!.Value).DefaultIfEmpty(double.NaN).Average() is var a && double.IsNaN(a) ? null : a;
    }

    /// <summary>Windows' build with its update number (26200.1234), from the registry.</summary>
    public static string? WindowsBuild()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return k?.GetValue("CurrentBuild") is string build ? k.GetValue("UBR") is int ubr ? $"{build}.{ubr.ToString(CultureInfo.InvariantCulture)}" : build : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    /// <summary>The display driver's version: the card named <paramref name="gpu"/> first, else the first NVIDIA one, else the first;
    /// NVIDIA's in its own numbering (566.36).</summary>
    public static string? DriverVersion(string? gpu)
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(DisplayClass);
            if (cls is null) return null;
            var drivers = new List<(string Desc, string Provider, string Version)>();
            foreach (var name in cls.GetSubKeyNames())
            {
                if (name.Length != 4 || !name.All(char.IsAsciiDigit)) continue;
                using var k = cls.OpenSubKey(name);
                if (k?.GetValue("DriverVersion") is string v) drivers.Add((k.GetValue("DriverDesc") as string ?? "", k.GetValue("ProviderName") as string ?? "", v));
            }
            return PickDriver(drivers, gpu);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    internal static string? PickDriver(IReadOnlyList<(string Desc, string Provider, string Version)> drivers, string? gpu)
    {
        var d = drivers.FirstOrDefault(x => gpu is not null && x.Desc.Equals(gpu, StringComparison.OrdinalIgnoreCase));
        if (d.Version is null) d = drivers.FirstOrDefault(x => x.Provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));
        if (d.Version is null) d = drivers.FirstOrDefault();
        if (d.Version is null) return null;
        return d.Provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? NvidiaDriver.FriendlyVersion(d.Version) ?? d.Version : d.Version;
    }
}
