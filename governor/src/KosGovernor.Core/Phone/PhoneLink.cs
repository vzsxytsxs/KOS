using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KosGovernor.Core;

/// <summary>
/// One line of a phone's background connection (docs/phone-api.md, "The phone's panel"). The closed list: "ping", "pong", "l-status",
/// "l-note", "l-gone", "l-icon", "l-media", "l-done"; version 5 adds "l-photos", "l-photo", "l-call", "l-text" and, for a transfer, "l-go",
/// "l-got", "l-send", "l-data". Every field is checked by <see cref="PhoneLinkState.Take"/> as untrusted input.
/// </summary>
public sealed class PhoneLinkLine
{
    public string? T { get; set; }
    public int? N { get; set; }
    /// <summary>"l-status": the battery in %, whether it charges, the minutes until full (-1: Android doesn't say).</summary>
    public int? Battery { get; set; }
    public bool? Charging { get; set; }
    public int? FullMin { get; set; }
    /// <summary>"l-status": Do Not Disturb 1 on, 0 off, -1 the phone may not change it.</summary>
    public int? Dnd { get; set; }
    public bool? Ring { get; set; }
    /// <summary>"l-status": the app may read the notifications (and so what plays).</summary>
    public bool? Notes { get; set; }
    /// <summary>"l-note", "l-gone": the notification's id (the phone's own hash); "l-icon": the icon's.</summary>
    public string? Id { get; set; }
    public string? App { get; set; }
    public string? Icon { get; set; }
    public string? Title { get; set; }
    public string? Text { get; set; }
    /// <summary>"l-note": when it was posted, Unix milliseconds.</summary>
    public long? When { get; set; }
    /// <summary>"l-note": it can be dismissed; its app takes an answer.</summary>
    public bool? Clear { get; set; }
    public bool? Reply { get; set; }
    /// <summary>"l-icon": a PNG, base64.</summary>
    public string? Image { get; set; }
    /// <summary>"l-media": an empty title and artist mean nothing plays.</summary>
    public string? Artist { get; set; }
    public bool? Playing { get; set; }
    public bool? Next { get; set; }
    /// <summary>"l-done": the request N was done.</summary>
    public bool? Ok { get; set; }

    // ---------- version 5 ----------
    /// <summary>"l-status": what the person turned on in the app (<see cref="PhoneLinkState.Features"/>); absent from an older app.</summary>
    public string[]? Can { get; set; }
    /// <summary>"l-photos": the newest pictures' ids, newest first.</summary>
    public string[]? Ids { get; set; }
    /// <summary>"l-send": the picture asked for (N) comes: its name and size. "l-got": the bytes of the file N written so far.</summary>
    public string? Name { get; set; }
    public long? Size { get; set; }
    /// <summary>"l-data": the next bytes of the picture N, base64.</summary>
    public string? Data { get; set; }
    /// <summary>"l-call" (an empty Id: nobody is calling; Title: who): it can be declined, silenced, and is silent already.</summary>
    public bool? Decline { get; set; }
    public bool? Silence { get; set; }
    public bool? Silenced { get; set; }
}

public sealed class PanelCall
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Decline { get; set; }
    public bool Silence { get; set; }
    public bool Silenced { get; set; }
}

public sealed class PanelNote
{
    public string Id { get; set; } = "";
    public string App { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public long When { get; set; }
    public bool Clear { get; set; }
    public bool Reply { get; set; }
}

public sealed class PanelMedia
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public bool Playing { get; set; }
    public bool Next { get; set; }
}

/// <summary>
/// A line from the engine to KosStart.exe: "phone" (all the panel shows), "none" (no phone: forget everything), "icon" (one app's icon,
/// sent once), "photo" (one picture's small copy, sent once) or "done" (what a request came to). For a transfer: "file-go" and "file-got" (Size:
/// bytes on the phone), "photo-send" (Name, Size) and "photo-data" (Data), each with the Move it is about. "text": shared from the phone for this PC's clipboard.
/// </summary>
public sealed class PanelLine
{
    public string T { get; set; } = "";
    public string? Name { get; set; }
    public int? Battery { get; set; }
    public bool? Charging { get; set; }
    public int? FullMin { get; set; }
    public int? Dnd { get; set; }
    public bool? Ring { get; set; }
    /// <summary>The phone lets KOS read its notifications.</summary>
    public bool? NotesOn { get; set; }
    /// <summary>Gamemode is on: only how many there are, never what they say (0: gamemode is off).</summary>
    public int? Held { get; set; }
    public PanelNote[]? Notes { get; set; }
    public PanelMedia? Media { get; set; }
    public string? Id { get; set; }
    public string? Image { get; set; }
    public string? What { get; set; }
    public bool? Ok { get; set; }
    public string[]? Can { get; set; }
    public string[]? Photos { get; set; }
    public PanelCall? Call { get; set; }
    public long? Size { get; set; }
    public string? Data { get; set; }
    public string? Text { get; set; }
    /// <summary>The transfer a line is about, by the number KosStart.exe gave it: a late line never touches the next one.</summary>
    public int? Move { get; set; }
}

/// <summary>What KosStart.exe may ask: "ring", "dnd" (On), "dismiss" (Id), "clear", "reply" (Id, Text), "media" (Key: playpause, next);
/// "file" (Name, Size), "file-data" (Data), "photo" (Id), "stop", those four with their Move; "clip" (Text), "call" (Key: silence, decline); "open" (On): the panel is on screen; "copied" (On): the phone's text is on this PC's clipboard.</summary>
public sealed class PanelAsk
{
    public string? T { get; set; }
    public bool? On { get; set; }
    public string? Id { get; set; }
    public string? Text { get; set; }
    public string? Key { get; set; }
    public string? Name { get; set; }
    public long? Size { get; set; }
    public string? Data { get; set; }
    public int? Move { get; set; }
}

/// <summary>
/// What one phone's background connection has told, in memory only: it goes with the connection. Never logged and never written.
/// </summary>
public sealed partial class PhoneLinkState
{
    /// <summary>The longest line taken once signed in on the background connection; before that <see cref="PhoneServer.MaxLine"/> holds.</summary>
    public const int MaxLine = 16 * 1024;
    public const int MaxNotes = 50, MaxIcons = 60, MaxIconBytes = 8 * 1024, MaxIconPx = 96, MaxApp = 40, MaxTitle = 100, MaxText = 1000, MaxReply = 500;
    /// <summary>Only a transfer's "l-data" (and the panel's "file-data" and "clip") may be this long.</summary>
    public const int MaxDataLine = 96 * 1024;
    /// <summary>A transfer goes in parts of at most <see cref="MaxPart"/> bytes, at most <see cref="Window"/> bytes ahead of what the other end says it has.</summary>
    public const int MaxPart = 48 * 1024, Window = 8 * MaxPart;
    public const long MaxFile = 2L << 30, MaxPicture = 100L << 20;
    public const int MaxPhotos = 4, MaxPhotoBytes = 11 * 1024, MaxName = 120, MaxShared = 4000, MaxClip = 20_000;
    public static readonly string[] Features = ["files", "photos", "clip", "calls"];
    /// <summary>A longer time to full can't be true (some makers' Android gives a wrong number, and the first app sent it): not shown.</summary>
    public const int MaxFullMin = 12 * 60;

    readonly object _lock = new();
    readonly Dictionary<string, PanelNote> _notes = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _icons = new(StringComparer.Ordinal);
    PhoneLinkLine? _status;
    PanelMedia? _media;
    PanelCall? _call;
    string[] _photos = [];
    readonly Dictionary<string, string> _photoImages = new(StringComparer.Ordinal);
    /// <summary>The file going to the phone, and the picture coming from it: one of each at most.</summary>
    Transfer? _file, _picture;
    readonly Queue<PanelLine> _tell = new();

    sealed class Transfer(int n, long size, int? move) { public readonly int N = n; public readonly int? Move = move; public long Size = size, Moved, Got; public int Parts; public bool Going; }

    bool Can(string feature) => _status?.Can?.Contains(feature) == true;

    [GeneratedRegex("^[0-9a-f]{16}\\z")] private static partial Regex IdPattern();

    static bool IsId(string? id) => id is { Length: 16 } && IdPattern().IsMatch(id);

    /// <summary>Takes one line; false when it isn't from the list or a field is missing, too long or out of range (the connection is then closed).</summary>
    public bool Take(PhoneLinkLine l)
    {
        lock (_lock)
            switch (l.T)
            {
                case "l-status" when l is { Battery: >= 0 and <= 100, Charging: not null, FullMin: >= -1 and <= 6000, Dnd: >= -1 and <= 1, Ring: not null, Notes: not null }:
                    if (l.Can is { } can && (can.Length > Features.Length || can.Any(c => !Features.Contains(c)))) return false;
                    _status = l;
                    if (!Can("photos")) { _photos = []; _photoImages.Clear(); }
                    if (!Can("calls")) _call = null;
                    if (l.Notes == false) { _notes.Clear(); _icons.Clear(); _media = null; }
                    return true;
                case "l-note" when IsId(l.Id) && l.App is { Length: <= MaxApp } && (l.Icon is "" || IsId(l.Icon)) && l.Title is { Length: <= MaxTitle } && l.Text is { Length: <= MaxText }
                    && l is { When: >= 0 and <= 253402300799999, Clear: not null, Reply: not null }:
                    _notes[l.Id!] = new PanelNote { Id = l.Id!, App = Clean(l.App), Icon = l.Icon!, Title = Clean(l.Title), Text = Clean(l.Text, lines: true), When = l.When.Value, Clear = l.Clear.Value, Reply = l.Reply.Value };
                    if (_notes.Count > MaxNotes) _notes.Remove(_notes.Values.MinBy(n => n.When)!.Id);
                    return true;
                case "l-gone" when IsId(l.Id):
                    _notes.Remove(l.Id!);
                    return true;
                case "l-icon" when IsId(l.Id) && IsIcon(l.Image):
                    if (_icons.Count >= MaxIcons && !_icons.ContainsKey(l.Id!)) return true; // the panel shows its own glyph for the rest
                    _icons[l.Id!] = l.Image!;
                    return true;
                case "l-media" when l is { Title.Length: <= MaxTitle, Artist.Length: <= MaxTitle, Playing: not null, Next: not null }:
                    var media = new PanelMedia { Title = Clean(l.Title), Artist = Clean(l.Artist), Playing = l.Playing.Value, Next = l.Next.Value };
                    _media = media.Title.Length + media.Artist.Length == 0 ? null : media;
                    return true;
                case "l-photos" when Can("photos") && l.Ids is { Length: <= MaxPhotos } ids && ids.All(IsId):
                    _photos = ids.Distinct().ToArray();
                    foreach (var old in _photoImages.Keys.Except(_photos).ToList()) _photoImages.Remove(old);
                    return true;
                case "l-photo" when IsId(l.Id) && IsJpeg(l.Image):
                    if (_photos.Contains(l.Id)) _photoImages[l.Id!] = l.Image!; // else: it left the list meanwhile
                    return true;
                case "l-call" when Can("calls") && l is { Id: "", Title: "" }:
                    _call = null;
                    return true;
                case "l-call" when Can("calls") && IsId(l.Id) && l is { Title.Length: <= MaxTitle, Decline: not null, Silence: not null, Silenced: not null }:
                    _call = new PanelCall { Id = l.Id!, Name = Clean(l.Title), Decline = l.Decline.Value, Silence = l.Silence.Value, Silenced = l.Silenced.Value };
                    return true;
                case "l-text" when Can("clip") && l.Text is { Length: > 0 and <= MaxShared }:
                    _tell.Enqueue(new PanelLine { T = "text", Text = Clean(l.Text, lines: true) });
                    return true;
                // A transfer's lines about one that isn't under way any more (stopped here a moment ago) say nothing: taken and dropped.
                case "l-go" when l.N is { } n:
                    if (_file is { Going: false } f && f.N == n) { f.Going = true; _tell.Enqueue(new PanelLine { T = "file-go", Move = f.Move }); }
                    return true;
                case "l-got" when l is { N: { } n, Size: >= 0 and var got }:
                    if (_file is not { } g || g.N != n) return true;
                    if (got <= g.Got || got > g.Moved || g.Parts == 0) return false; // one answer for each part: it can't flood KOS Start's channel
                    g.Parts--;
                    g.Got = got;
                    _tell.Enqueue(new PanelLine { T = "file-got", Size = got, Move = g.Move });
                    return true;
                case "l-send" when l is { N: { } n, Name: { Length: > 0 and <= MaxName } name, Size: > 0 and <= MaxPicture and var size }:
                    if (_picture is not { } p || p.N != n) return true;
                    if (p.Going) return false;
                    (p.Going, p.Size) = (true, size);
                    _tell.Enqueue(new PanelLine { T = "photo-send", Name = Clean(name), Size = size, Move = p.Move });
                    return true;
                case "l-data" when l is { N: { } n, Data: { } data }:
                    if (_picture is not { } q || q.N != n) return data.Length <= MaxDataLine;
                    if (!q.Going || Bytes(data) is not { } part || q.Moved + part > q.Size || q.Moved + part - q.Got > Window) return false;
                    q.Moved += part;
                    _tell.Enqueue(new PanelLine { T = "photo-data", Data = data, Size = q.Moved, Move = q.Move });
                    return true;
                default:
                    return false;
            }
    }

    /// <summary>What the last line taken means for KOS Start beside the picture of the phone (<see cref="View"/>), in order.</summary>
    public PanelLine? Tell() { lock (_lock) return _tell.TryDequeue(out var line) ? line : null; }

    /// <summary>KOS Start has the picture's bytes up to there: the phone may send more. Null: that transfer is over.</summary>
    public PhoneMessage? PictureTaken(int? move, long moved)
    {
        lock (_lock)
        {
            if (_picture is not { } p || p.Move != move) return null;
            p.Got = moved;
            var n = p.N;
            if (moved == p.Size) _picture = null;
            return new PhoneMessage { T = "l-got", N = n, Size = moved };
        }
    }

    /// <summary>The phone said the transfer is over (done or not); false when it was over here already (stopped, or the picture whole).</summary>
    public bool Ended(int n, out int? move)
    {
        lock (_lock)
        {
            move = _file?.N == n ? _file.Move : _picture?.N == n ? _picture.Move : null;
            var was = _file?.N == n || _picture?.N == n;
            if (_file?.N == n) _file = null;
            if (_picture?.N == n) _picture = null;
            return was;
        }
    }

    public PanelCall? Call { get { lock (_lock) return _call; } }
    public string? Photo(string id) { lock (_lock) return _photoImages.GetValueOrDefault(id); }

    /// <summary>A line that comes with a transfer under way, at its own pace (<see cref="Window"/>), not counted with the others.</summary>
    public bool Moving(string? t) { lock (_lock) return t == "l-data" && _picture is { Going: true } || t == "l-got" && _file is { Going: true }; }

    /// <summary>The bytes a part holds, or null when it is empty, too long or not base64.</summary>
    static int? Bytes(string data)
    {
        if (data.Length is 0 or > (MaxPart + 2) / 3 * 4) return null;
        var b = System.Buffers.ArrayPool<byte>.Shared.Rent(MaxPart + 3);
        try { return Convert.TryFromBase64String(data, b, out var n) && n is > 0 and <= MaxPart ? n : null; }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(b, clearArray: true); }
    }

    /// <summary>A picture's small copy: a JPEG by its first bytes, at most <see cref="MaxPhotoBytes"/> (decoded only by KosStart.exe).</summary>
    static bool IsJpeg(string? image)
    {
        if (image is null || image.Length is 0 or > (MaxPhotoBytes + 2) / 3 * 4) return false;
        var b = new byte[MaxPhotoBytes + 3];
        return Convert.TryFromBase64String(image, b, out var n) && n is > 100 and <= MaxPhotoBytes && b.AsSpan(0, 3).SequenceEqual((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
    }

    /// <summary>The panel's picture of this phone; null until it has said its state. With gamemode on, the notifications are only counted.</summary>
    public PanelLine? View(string name, bool gamemode)
    {
        lock (_lock)
        {
            if (_status is not { } s) return null;
            return new PanelLine
            {
                T = "phone", Name = name, Battery = s.Battery, Charging = s.Charging, FullMin = s.Charging == true && s.FullMin is > 0 and <= MaxFullMin ? s.FullMin : -1, Dnd = s.Dnd, Ring = s.Ring, NotesOn = s.Notes,
                Held = gamemode ? _notes.Count : 0, Notes = gamemode ? [] : _notes.Values.OrderByDescending(n => n.When).ToArray(), Media = _media,
                Can = s.Can ?? [], Photos = _photos, Call = _call,
            };
        }
    }

    public string? Icon(string id) { lock (_lock) return _icons.GetValueOrDefault(id); }

    /// <summary>The request as the phone's line, or null when it isn't from the list or names nothing this phone showed.</summary>
    /// <param name="n">The number the answer will carry (a transfer's parts keep the one it started with).</param>
    public PhoneMessage? Ask(PanelAsk ask, int n = 1)
    {
        lock (_lock)
            return ask.T switch
            {
                "file" => StartFile(ask, n),
                "file-data" => FilePart(ask),
                "photo" when _picture is null && ask.Id is { } id && _photos.Contains(id) => StartPicture(id, n, ask.Move),
                "stop" => Stop(ask.Move),
                "clip" when Can("clip") && ask.Text is { Length: > 0 and <= MaxClip } text => new PhoneMessage { T = "l-clip", N = n, Text = Clean(text, lines: true) },
                "call" when _call is { } call && (ask.Key == "silence" && call.Silence || ask.Key == "decline" && call.Decline) => new PhoneMessage { T = "l-call", N = n, Id = call.Id, Key = ask.Key },
                "ring" when ask.On is { } on => new PhoneMessage { T = "l-ring", On = on },
                "dnd" when ask.On is { } on && _status?.Dnd is 0 or 1 => new PhoneMessage { T = "l-dnd", On = ask.On },
                "dismiss" when ask.Id is { } id && _notes.TryGetValue(id, out var note) && note.Clear => new PhoneMessage { T = "l-dismiss", Id = id },
                "clear" => new PhoneMessage { T = "l-clear" },
                "reply" when ask.Id is { } id && _notes.TryGetValue(id, out var note) && note.Reply && ask.Text is { Length: > 0 and <= MaxReply } text && Clean(text).Trim() is { Length: > 0 } clean =>
                    new PhoneMessage { T = "l-reply", Id = id, Text = clean },
                "media" when _media is not null && ask.Key is "playpause" or "next" => new PhoneMessage { T = "l-media", Key = ask.Key },
                _ => null,
            };
    }

    PhoneMessage? StartFile(PanelAsk ask, int n)
    {
        if (_file is not null || !Can("files") || ask.Name is not { Length: > 0 and <= MaxName } name || ask.Size is not (>= 0 and <= MaxFile and var size) || Clean(name).Trim() is not { Length: > 0 } clean) return null;
        _file = new Transfer(n, size, ask.Move);
        return new PhoneMessage { T = "l-file", N = n, Name = clean, Size = size };
    }

    PhoneMessage? FilePart(PanelAsk ask)
    {
        if (_file is not { Going: true } f || f.Move != ask.Move || ask.Data is not { } data || Bytes(data) is not { } part || f.Moved + part > f.Size || f.Moved + part - f.Got > Window) return null;
        f.Moved += part;
        f.Parts++;
        return new PhoneMessage { T = "l-data", N = f.N, Data = data };
    }

    PhoneMessage StartPicture(string id, int n, int? move)
    {
        _picture = new Transfer(n, 0, move);
        return new PhoneMessage { T = "l-get", N = n, Id = id };
    }

    /// <summary>That transfer ends here at once; the phone hears which one.</summary>
    PhoneMessage? Stop(int? move)
    {
        if (_file is { } f && f.Move == move) { _file = null; return new PhoneMessage { T = "l-stop", N = f.N }; }
        if (_picture is { } p && p.Move == move) { _picture = null; return new PhoneMessage { T = "l-stop", N = p.N }; }
        return null;
    }

    /// <summary>KosStart.exe is gone, or shows another phone: both end, and the phone hears it.</summary>
    public PhoneMessage[] StopAll()
    {
        lock (_lock)
        {
            var all = new[] { _file, _picture }.OfType<Transfer>().Select(t => new PhoneMessage { T = "l-stop", N = t.N }).ToArray();
            _file = _picture = null;
            return all;
        }
    }

    /// <summary>
    /// Text from the phone as the panel may draw it: no control character (a line break stays when <paramref name="lines"/>, else becomes a
    /// space), no half of a surrogate pair, no character that turns the direction of what follows.
    /// </summary>
    internal static string Clean(string text, bool lines = false)
    {
        var b = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { b.Append(c).Append(text[++i]); continue; }
            if (c is '\n' or '\u2028' or '\u2029') { b.Append(lines ? '\n' : ' '); continue; }
            if (c == '\t') { b.Append(' '); continue; }
            if (char.IsControl(c) || char.IsSurrogate(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069') continue;
            b.Append(c);
        }
        return b.ToString();
    }

    /// <summary>A PNG of at most <see cref="MaxIconBytes"/> whose header says 1 to <see cref="MaxIconPx"/> pixels a side (read here, decoded only by KosStart.exe).</summary>
    internal static bool IsIcon(string? image)
    {
        if (image is null || image.Length is 0 or > (MaxIconBytes + 2) / 3 * 4) return false;
        var b = new byte[MaxIconBytes + 3];
        if (!Convert.TryFromBase64String(image, b, out var n) || n is < 33 or > MaxIconBytes) return false;
        if (!b.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) || !b.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return false;
        uint w = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(16)), h = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(20));
        return w is >= 1 and <= MaxIconPx && h is >= 1 and <= MaxIconPx;
    }
}

/// <summary>So many at once, then so many a second (the clock is given: tested as is).</summary>
internal sealed class Allowance(int burst, double perSecond)
{
    double _left = burst;
    long? _at;

    /// <summary>0: taken; otherwise the milliseconds until one may be taken.</summary>
    public int Take(long nowMs)
    {
        _left = Math.Min(burst, _left + (nowMs - (_at ?? nowMs)) * perSecond / 1000);
        _at = nowMs;
        if (_left < 1) return (int)Math.Ceiling((1 - _left) * 1000 / perSecond);
        _left--;
        return 0;
    }
}
