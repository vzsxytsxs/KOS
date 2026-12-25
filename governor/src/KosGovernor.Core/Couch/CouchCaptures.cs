using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace KosGovernor.Core;

/// <summary>
/// A clip of the replay or a screenshot, as the couch app lists it: when its name says it was saved, the number KOS adds to a second
/// name in the same second (1 without one), and a clip's length in seconds (-1 for a screenshot, or when it couldn't be read).
/// </summary>
public sealed record CouchCapture(string Path, bool Clip, DateTime At, int Number, int Seconds = -1)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The couch app's Captures tab: the clips KOS Replay saved and the screenshots KOS took, told by the names KOS gives them
/// (<c>KOS Replay 2026-12-18 21-03-07.mp4</c>, <c>Screenshot 2026-12-18 21-03-07 (2).png</c>) in the folders they are saved to. Any
/// other file there is none of them. The app is sent their paths (it makes the thumbnails, with the user's rights); what it asks to
/// open is a name from the list it was sent, never a path.
/// </summary>
public static partial class CouchCaptures
{
    public const int Max = 200, MaxPath = 400, MaxSeconds = 100 * 3600 - 1;

    [GeneratedRegex(@"^KOS Replay ([0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2})(?:" + AutoClipName.Pattern + @")?(?: \(([0-9]{1,4})\))?\.mp4$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClipName();
    [GeneratedRegex(@"^Screenshot ([0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2})(?: \(([0-9]{1,4})\))?\.(?:png|bmp)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShotName();

    /// <summary>The capture a file is, by its name; null: not one KOS saved, or a path the app's line can't carry as it is.</summary>
    public static CouchCapture? Of(string path, bool clip)
    {
        var m = (clip ? ClipName() : ShotName()).Match(System.IO.Path.GetFileName(path));
        if (!m.Success || path.Length > MaxPath || CouchGames.Field(path, MaxPath) != path
            || !DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        return new(path, clip, at, m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1);
    }

    /// <summary>The newest first, at most <see cref="Max"/>: by the time in the name, then the higher number (saved later in that
    /// second), then a clip before a screenshot, then by name.</summary>
    public static List<CouchCapture> Order(IEnumerable<CouchCapture> captures) =>
        [.. captures.OrderByDescending(c => c.At).ThenByDescending(c => c.Number).ThenByDescending(c => c.Clip).ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase).Take(Max)];

    /// <summary>What the two folders hold now (a folder that is missing or can't be read holds nothing); only the clips listed are opened for their length.</summary>
    /// <param name="only">Which of them are listed (a game's page: the ones made during its sessions); null: all.</param>
    public static List<CouchCapture> List(string clips, string shots, Func<string, int>? seconds = null, Func<CouchCapture, bool>? only = null) =>
        [.. Order(In(clips, "KOS Replay *.mp4", true).Concat(In(shots, "Screenshot *", false)).Where(c => only?.Invoke(c) ?? true)).Select(c => c.Clip ? c with { Seconds = (seconds ?? Mp4Seconds)(c.Path) } : c)];

    static List<CouchCapture> In(string folder, string pattern, bool clip)
    {
        try { return [.. Directory.EnumerateFiles(folder, pattern).Select(p => Of(p, clip)).OfType<CouchCapture>()]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return []; }
    }

    /// <summary>The block of lines the app is sent: one fact for <c>SendChanged</c>, named by its first line.</summary>
    public static string Lines(IReadOnlyList<CouchCapture> captures) => string.Join('\n',
        ["captures-begin", .. captures.Select(c => $"capture\t{(c.Clip ? 'c' : 's')}\t{c.Seconds.ToString(CultureInfo.InvariantCulture)}\t{c.Path}"), "captures-end"]);

    /// <summary>The capture of the list the app was sent that has this file name; null: it was never told of one (a path is no name).</summary>
    public static CouchCapture? Named(IReadOnlyList<CouchCapture>? sent, string name) =>
        sent?.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What opens a capture: KOS Video for a clip and KOS Photos for a screenshot when installed, else Explorer, which
    /// hands the file to the program Windows opens that kind with.</summary>
    public static LaunchCommand Open(CouchCapture capture, string? video, string? photos, string explorer) =>
        new((capture.Clip ? video : photos) ?? explorer, $"\"{capture.Path}\"");

    /// <summary>A clip's length in whole seconds; -1 when the file can't be read or doesn't say.</summary>
    public static int Mp4Seconds(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            return Mp4Seconds(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return -1; }
    }

    /// <summary>
    /// An MP4's length from its movie header: the file is boxes (a size and a four-letter type each), "moov" holds "mvhd", and that
    /// says the length and how many units make a second. Every size is checked against what holds it and at most 64 boxes are looked
    /// at on each level, so a file that lies costs a few short reads and says nothing.
    /// </summary>
    public static int Mp4Seconds(Stream file)
    {
        if (Box(file, 0, file.Length, "moov") is not { } moov || Box(file, moov.From, moov.To, "mvhd") is not { } mvhd) return -1;
        Span<byte> b = stackalloc byte[32];
        var n = (int)Math.Min(b.Length, mvhd.To - mvhd.From);
        file.Position = mvhd.From;
        if (n < 20 || file.ReadAtLeast(b[..n], n, false) < n) return -1;
        // a version (one byte) and flags (three); then when it was made and changed, the units in a second and the length: 32 bits
        // each in version 0, the two times and the length 64 bits in version 1
        uint scale;
        ulong length;
        if (b[0] == 0) (scale, length) = (BinaryPrimitives.ReadUInt32BigEndian(b[12..]), BinaryPrimitives.ReadUInt32BigEndian(b[16..]));
        else if (b[0] == 1 && n == 32) (scale, length) = (BinaryPrimitives.ReadUInt32BigEndian(b[20..]), BinaryPrimitives.ReadUInt64BigEndian(b[24..]));
        else return -1;
        if (scale == 0 || length == 0 || length / scale > MaxSeconds) return -1; // 0: a file written in pieces keeps its length elsewhere
        return (int)((length + scale / 2) / scale);
    }

    /// <summary>The inside of the first box of that type between two places of the file; null when there is none, or a size doesn't fit.</summary>
    static (long From, long To)? Box(Stream file, long from, long to, string type)
    {
        Span<byte> head = stackalloc byte[16];
        for (var i = 0; i < 64 && to - from >= 8; i++)
        {
            file.Position = from;
            if (file.ReadAtLeast(head[..8], 8, false) < 8) return null;
            long size = BinaryPrimitives.ReadUInt32BigEndian(head), header = 8;
            if (size == 1) // the real size follows the type, in 64 bits
            {
                if (to - from < 16 || file.ReadAtLeast(head[8..], 8, false) < 8) return null;
                var large = BinaryPrimitives.ReadUInt64BigEndian(head[8..]);
                if (large > long.MaxValue) return null;
                (size, header) = ((long)large, 16);
            }
            else if (size == 0) size = to - from; // the last box: to the end of what holds it
            if (size < header || size > to - from) return null;
            if (head[4] == type[0] && head[5] == type[1] && head[6] == type[2] && head[7] == type[3]) return (from + header, from + size);
            from += size;
        }
        return null;
    }
}

/// <summary>
/// The Captures tab's list, read off the couch's thread: a folder that doesn't answer (a share that is gone, a file another program
/// holds) keeps this read waiting and never the couch, whose thread counts a switch of screens back and reads the logo button. One
/// read at a time: what is asked while one is out waits for it (the last asked only), so a folder that never answers costs one
/// thread however often the tab is opened. The list is handed back to the couch's thread (<see cref="Take"/>), only to whom it was
/// read for.
/// </summary>
// shortcut: a read that never comes back leaves the tab with the list it has until the engine starts again; end the read after a
// time (its handle cancelled) if a share does that to someone.
internal sealed class CaptureListing(Action arrived)
{
    sealed record Asked(object Who, Func<List<CouchCapture>> Read);
    sealed record Listed(object For, List<CouchCapture> List);

    readonly object _gate = new();
    bool _out;
    Asked? _asked;
    Listed? _ready;

    /// <summary>Has the list read for <paramref name="who"/> on a thread of its own. While a read is out this one waits for it, in
    /// place of any that waited: an app that asked while another's read was out still gets its list, and what was saved meanwhile
    /// is in it.</summary>
    public void Ask(object who, Func<List<CouchCapture>> read)
    {
        lock (_gate)
        {
            _asked = new(who, read);
            if (_out) return;
            _out = true;
        }
        new Thread(Run) { IsBackground = true, Name = "KOS Couch captures" }.Start();
    }

    void Run()
    {
        while (true)
        {
            Asked asked;
            lock (_gate)
            {
                if (_asked is null) { _out = false; return; }
                (asked, _asked) = (_asked, null);
            }
            List<CouchCapture> list = [];
            try { list = asked.Read(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Couch mode: the captures weren't listed: {ex.Message}"); } // no Explorer to take the user from
            Volatile.Write(ref _ready, new Listed(asked.Who, list));
            arrived();
        }
    }

    /// <summary>The list that came since the last call, once, and only to whom it was read for; null: none came, or it was read for
    /// another (an app that is gone: dropped).</summary>
    public List<CouchCapture>? Take(object? who) => Interlocked.Exchange(ref _ready, null) is { } listed && ReferenceEquals(listed.For, who) ? listed.List : null;
}
