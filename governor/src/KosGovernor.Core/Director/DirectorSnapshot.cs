using KosToolbox.Core.Text;
using System.Text.Json;

namespace KosGovernor.Core;

/// <summary>
/// What the thread director is doing, as KOS Engine publishes it for KOS Governor's Director page and process column (read only: the
/// engine writes <see cref="DirectorChannel.FilePath"/>, nothing reads commands from it). Inactive = no game is being directed.
/// </summary>
public sealed class DirectorSnapshot
{
    public DateTime At { get; set; }
    public bool Active { get; set; }
    public string Game { get; set; } = "";
    public int Pid { get; set; }
    public DateTime Since { get; set; }
    /// <summary>The game's cores (CPU list text), and whether it is widened to the others right now.</summary>
    public string GameCores { get; set; } = "";
    public bool Widened { get; set; }
    /// <summary>The game's load (CPU used / its cores, 0..1) and the seconds counted toward widening or narrowing.</summary>
    public double Load { get; set; }
    public double HotSeconds { get; set; }
    public double CoolSeconds { get; set; }
    public double WidenAt { get; set; } = ThreadDirector.WidenAt;
    public double NarrowAt { get; set; } = ThreadDirector.NarrowAt;
    public double WidenSeconds { get; set; } = ThreadDirector.WidenSeconds;
    public double NarrowSeconds { get; set; } = ThreadDirector.NarrowSeconds;
    public List<DirectorCore> Cores { get; set; } = new();
    public List<DirectorThread> Threads { get; set; } = new();
    public List<DirectorEvent> History { get; set; } = new();
    public List<string> Moved { get; set; } = new();
    public List<string> Lowered { get; set; } = new();
    public int LoweredThreads { get; set; }

    int OwnCount => Cores.Count(c => c.Role == "Own");

    /// <summary>KOS Governor's Processes column: what the director did to that process ("" when nothing, or when not directing).</summary>
    public string ColumnFor(int pid, string name)
    {
        if (!Active) return "";
        if (pid == Pid) return Txt.EngDirGameColumn(OwnCount);
        if (Lowered.Contains(name, StringComparer.OrdinalIgnoreCase)) return Txt.EngDirRealtimeLowered;
        if (Moved.Contains(name, StringComparer.OrdinalIgnoreCase)) return Txt.EngDirMovedOff;
        return "";
    }

    /// <summary>The game process's panel: one line per thread with a core of its own ("" for any other process).</summary>
    public string OwnCoresFor(int pid) => Active && pid == Pid
        ? string.Join(Environment.NewLine, Cores.Where(c => c.Role == "Own").Select(c => c.Thread is { Length: > 0 } t ? $"{c.Tid} {t} → CPU {c.Cpu}" : $"{c.Tid} → CPU {c.Cpu}"))
        : "";
}

/// <summary>One logical processor: Game, Own (a thread's core of its own: <see cref="Tid"/>), Free (kept for a busy thread, none yet),
/// Avoided (input or interrupt work: <see cref="Reason"/>) or Other.</summary>
public sealed class DirectorCore
{
    public int Cpu { get; set; }
    public string Role { get; set; } = "";
    public int? Tid { get; set; }
    public string? Thread { get; set; }
    public double Busy { get; set; }
    public string? Reason { get; set; }
}

/// <summary>One of the game's threads over the last window: share of a core, context switches per second, what the director decided and why.</summary>
public sealed class DirectorThread
{
    public int Tid { get; set; }
    public string? Name { get; set; }
    public double Busy { get; set; }
    public double? Switches { get; set; }
    public string Decision { get; set; } = "";
}

public sealed class DirectorEvent
{
    public DateTime Time { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>
/// The engine → governor channel for <see cref="DirectorSnapshot"/>: a JSON file in the governor's data folder (admin-only, created by
/// <see cref="ConfigStore.PrepareDirectory"/>), replaced atomically by the engine at most once a second. One way: the engine never reads
/// it back, and the governor only reads it. Source-generated JSON (<see cref="GovernorJson"/>) because the engine is Native AOT.
/// </summary>
public static class DirectorChannel
{
    public static string FilePath => Path.Combine(ConfigStore.Directory, "director.json");
    /// <summary>Older than this, an "active" snapshot means the engine stopped publishing (it exited or hung).</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(5);

    /// <summary>After a failed write, how long the engine waits before trying again (directing or not).</summary>
    public const long RetryMs = 30_000;

    /// <summary>Whether the engine writes now: once a second while directing, once when it stops, every <see cref="RetryMs"/> after a failure.</summary>
    public static bool Due(bool active, bool idlePublished, bool failed, long sinceLastMs) =>
        failed ? sinceLastMs >= RetryMs : active ? sinceLastMs >= 1000 : !idlePublished;

    public static void Publish(DirectorSnapshot s)
    {
        ConfigStore.PrepareDirectory();
        Write(FilePath, Serialize(s));
    }

    /// <summary>Atomic replace through a fresh .tmp: an old .tmp is deleted first, since it could be a hard link to another file
    /// (or a file a standard user planted) and the engine writes as an administrator.</summary>
    internal static void Write(string path, string json)
    {
        var tmp = path + ".tmp";
        File.Delete(tmp);
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    public static string Serialize(DirectorSnapshot s) => JsonSerializer.Serialize(s, GovernorJson.Default.DirectorSnapshot);

    /// <summary>The last snapshot, or null when there is none or it can't be read; an active one that is too old reads as inactive.</summary>
    public static DirectorSnapshot? Read(string? path = null, DateTime? now = null) => Parse(TryRead(path ?? FilePath), now ?? DateTime.Now);

    internal static DirectorSnapshot? Parse(string? json, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        DirectorSnapshot? s;
        try { s = JsonSerializer.Deserialize(json, GovernorJson.Default.DirectorSnapshot); }
        catch (JsonException) { return null; }
        if (s is { Active: true } && now - s.At > Stale) s.Active = false;
        return s;
    }

    /// <summary>
    /// <see cref="Read"/> for a reader that polls (KOS Governor, every 500 ms): opens the file only when its write time or size changed,
    /// since the engine writes it at most once a second and only while directing. The staleness rule still runs on every call.
    /// </summary>
    public sealed class Reader(string? path = null)
    {
        (DateTime, long)? _stamp;
        string? _json;

        public DirectorSnapshot? Read(DateTime? now = null)
        {
            var file = new FileInfo(path ?? FilePath);
            (DateTime, long)? stamp = file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
            if (stamp != _stamp)
            {
                _json = stamp is null ? null : TryRead(file.FullName);
                _stamp = _json is null ? null : stamp; // not read (being replaced, or gone): read again next time
            }
            return Parse(_json, now ?? DateTime.Now);
        }
    }

    static string? TryRead(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }          // being replaced right now: the next poll reads it
        catch (UnauthorizedAccessException) { return null; }
    }
}
