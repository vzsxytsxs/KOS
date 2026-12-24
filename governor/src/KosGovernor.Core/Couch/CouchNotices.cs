using System.Globalization;

namespace KosGovernor.Core;

/// <summary>A notice of couch mode (phase 26d), shown in a corner of the app and kept in the Controls tab's list.</summary>
public enum CouchNoticeKind { Battery, Crash, Download }

/// <summary>What the end of a game's process means: nothing to say, a crash by its exit code, or one Windows may still record.</summary>
public enum GameEnd { Nothing, Crashed, MaybeReported }

/// <summary>The lines that tell the app a notice: its kind and the name it is about (a game's, a controller's), at most 120 characters.</summary>
public static class CouchNotices
{
    public static string Line(CouchNoticeKind kind, string name, int value = 0) => string.Join('\t', "notice",
        kind switch { CouchNoticeKind.Battery => "battery", CouchNoticeKind.Crash => "crash", _ => "download" },
        CouchGames.Field(name, 120), value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The controller's battery is low: 15 % or less, or XInput's level 1 (low) or 0 (empty). Said once until it rises again past
    /// what counts as low (<paramref name="said"/> is that memory, kept by the caller).
    /// </summary>
    public static bool BatteryLow(int percent, int level, ref bool said)
    {
        var low = percent is >= 0 and <= 15 || percent < 0 && level is 0 or 1;
        var known = percent >= 0 || level >= 0;
        if (!low) { if (known) said = false; return false; } // unknown (on a cable) neither says nor forgets
        if (said) return false;
        return said = true;
    }

    /// <summary>
    /// An exit code that is an exception (NTSTATUS 0xC0000000 and above: an access violation, a stack overflow, an abort). Plain
    /// nonzero codes are not taken: many games end with one on a normal quit.
    /// </summary>
    public static bool Crashed(uint exitCode) => exitCode >= 0xC0000000 && exitCode != 0xC000013A; // STATUS_CONTROL_C_EXIT: closed from outside

    /// <summary>What to make of the watched game's process: still running (259, it just isn't the game found now) or closed from
    /// couch mode is nothing, whatever its exit code (a game ended by force has an odd one); an exception's code is a crash; any
    /// other end may still get Windows' record (<see cref="Reported"/>).</summary>
    public static GameEnd Ended(uint exitCode, bool closedByUs) =>
        exitCode == 259 || closedByUs ? GameEnd.Nothing : Crashed(exitCode) ? GameEnd.Crashed : GameEnd.MaybeReported;

    /// <summary>
    /// Windows Error Reporting's folders (ReportArchive, ReportQueue) named for that program's crash or hang since it started: WER
    /// names them "AppCrash_" or "AppHang_" and the program's file name, cut at its own length, then "_" and a hash.
    /// </summary>
    public static bool Reported(IEnumerable<(string Name, DateTime CreatedUtc)> folders, string exe, DateTime sinceUtc)
    {
        foreach (var (name, created) in folders)
        {
            if (created < sinceUtc) continue;
            var rest = name.StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase) ? name[9..]
                : name.StartsWith("AppHang_", StringComparison.OrdinalIgnoreCase) ? name[8..] : null;
            if (rest is null) continue;
            // shortcut: WER cuts long names; the program's name, or a start of it of at least 4 characters, followed by "_" counts, so
            // two programs sharing a long start both match; upgrade by reading Report.wer's AppPath.
            for (var k = Math.Min(exe.Length, rest.Length - 1); k >= 4; k--)
                if (rest[k] == '_' && rest.AsSpan(0, k).Equals(exe.AsSpan(0, k), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>WER's folders on this PC (an engine with administrator rights reads them); empty when there are none.</summary>
    public static List<(string Name, DateTime CreatedUtc)> WerFolders()
    {
        var list = new List<(string, DateTime)>();
        var wer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER");
        foreach (var sub in new[] { "ReportArchive", "ReportQueue" })
            try
            {
                foreach (var dir in new DirectoryInfo(Path.Combine(wer, sub)).EnumerateDirectories().Take(2000))
                    list.Add((dir.Name, dir.CreationTimeUtc));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // none, or WER is off
        return list;
    }
}

/// <summary>A Steam app as its manifest says it: its state's flags (4 alone is fully installed and up to date) and its build.</summary>
public readonly record struct SteamApp(int AppId, string Name, long Flags, string Build);

/// <summary>
/// Steam downloads and updates that finished, read only from what Steam writes (each library's appmanifest_*.acf, through
/// <see cref="SteamLibrary"/>'s folders and limits); nothing is asked of Steam. A manifest is parsed again only when its file changed.
/// </summary>
public sealed class SteamDownloads
{
    readonly Dictionary<string, (DateTime Written, SteamApp? App)> _files = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<int, SteamApp>? _last;

    /// <summary>One manifest's app; null when it isn't one.</summary>
    public static SteamApp? Read(string? text)
    {
        if (Vdf.Parse(text)?.Block("AppState") is not { } app || !int.TryParse(app.Text("appid"), out var id) || id <= 0) return null;
        var name = app.Text("name")?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200) return null;
        long.TryParse(app.Text("StateFlags"), NumberStyles.None, CultureInfo.InvariantCulture, out var flags);
        return new SteamApp(id, name, flags, app.Text("buildid") ?? "");
    }

    /// <summary>The apps that finished between two looks: fully installed now (flags 4 alone), and before still downloading or
    /// updating, or on another build. An app first seen now is not one (nothing says it was downloading).</summary>
    public static List<SteamApp> Finished(IReadOnlyDictionary<int, SteamApp> before, IReadOnlyDictionary<int, SteamApp> now) =>
        [.. now.Values.Where(a => a.Flags == 4 && before.TryGetValue(a.AppId, out var b) && (b.Flags != 4 || b.Build != a.Build)).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Looks at the libraries now: what finished since the last look (none at the first, which only learns).</summary>
    public List<SteamApp> Look(string? steamPath)
    {
        if (steamPath is null) return [];
        var now = new Dictionary<int, SteamApp>();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var lib in SteamLibrary.Libraries(steamPath, SteamLibrary.ReadSmall(Path.Combine(steamPath, "steamapps", "libraryfolders.vdf"))))
        {
            try
            {
                foreach (var file in new DirectoryInfo(Path.Combine(lib, "steamapps")).EnumerateFiles("appmanifest_*.acf").Take(SteamLibrary.MaxManifests))
                {
                    present.Add(file.FullName);
                    if (!_files.TryGetValue(file.FullName, out var known) || known.Written != file.LastWriteTimeUtc)
                        _files[file.FullName] = known = (file.LastWriteTimeUtc, Read(SteamLibrary.ReadSmall(file.FullName)));
                    if (known.App is { } app) now.TryAdd(app.AppId, app);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // a library that isn't there now
        }
        foreach (var gone in _files.Keys.Where(k => !present.Contains(k)).ToList()) _files.Remove(gone);
        var finished = _last is null ? [] : Finished(_last, now);
        _last = now;
        return finished;
    }
}
