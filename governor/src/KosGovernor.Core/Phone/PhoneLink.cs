using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KosGovernor.Core;

/// <summary>
/// One line of a phone's background connection (docs/phone-api.md, "The phone's panel"). The closed list: "ping", "pong", "l-status",
/// "l-note", "l-gone", "l-icon", "l-media", "l-done". Every field is checked by <see cref="PhoneLinkState.Take"/> as untrusted input.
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
/// sent once) or "done" (what a request came to).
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
}

/// <summary>What KosStart.exe may ask: "ring", "dnd" (On), "dismiss" (Id), "clear", "reply" (Id, Text), "media" (Key: playpause, next).</summary>
public sealed class PanelAsk
{
    public string? T { get; set; }
    public bool? On { get; set; }
    public string? Id { get; set; }
    public string? Text { get; set; }
    public string? Key { get; set; }
}

/// <summary>
/// What one phone's background connection has told, in memory only: it goes with the connection. Never logged and never written.
/// </summary>
public sealed partial class PhoneLinkState
{
    /// <summary>The longest line taken once signed in on the background connection; before that <see cref="PhoneServer.MaxLine"/> holds.</summary>
    public const int MaxLine = 16 * 1024;
    public const int MaxNotes = 50, MaxIcons = 60, MaxIconBytes = 8 * 1024, MaxIconPx = 96, MaxApp = 40, MaxTitle = 100, MaxText = 1000, MaxReply = 500;
    /// <summary>A longer time to full can't be true (some makers' Android gives a wrong number, and the first app sent it): not shown.</summary>
    public const int MaxFullMin = 12 * 60;

    readonly object _lock = new();
    readonly Dictionary<string, PanelNote> _notes = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _icons = new(StringComparer.Ordinal);
    PhoneLinkLine? _status;
    PanelMedia? _media;

    [GeneratedRegex("^[0-9a-f]{16}\\z")] private static partial Regex IdPattern();

    static bool IsId(string? id) => id is { Length: 16 } && IdPattern().IsMatch(id);

    /// <summary>Takes one line; false when it isn't from the list or a field is missing, too long or out of range (the connection is then closed).</summary>
    public bool Take(PhoneLinkLine l)
    {
        lock (_lock)
            switch (l.T)
            {
                case "l-status" when l is { Battery: >= 0 and <= 100, Charging: not null, FullMin: >= -1 and <= 6000, Dnd: >= -1 and <= 1, Ring: not null, Notes: not null }:
                    _status = l;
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
                default:
                    return false;
            }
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
            };
        }
    }

    public string? Icon(string id) { lock (_lock) return _icons.GetValueOrDefault(id); }

    /// <summary>The request as the phone's line, or null when it isn't from the list or names nothing this phone showed.</summary>
    public PhoneMessage? Ask(PanelAsk ask)
    {
        lock (_lock)
            return ask.T switch
            {
                "ring" when ask.On is { } on => new PhoneMessage { T = "l-ring", On = on },
                "dnd" when ask.On is { } on && _status?.Dnd is 0 or 1 => new PhoneMessage { T = "l-dnd", On = ask.On },
                "dismiss" when ask.Id is { } id && _notes.TryGetValue(id, out var n) && n.Clear => new PhoneMessage { T = "l-dismiss", Id = id },
                "clear" => new PhoneMessage { T = "l-clear" },
                "reply" when ask.Id is { } id && _notes.TryGetValue(id, out var n) && n.Reply && ask.Text is { Length: > 0 and <= MaxReply } text && Clean(text).Trim() is { Length: > 0 } clean =>
                    new PhoneMessage { T = "l-reply", Id = id, Text = clean },
                "media" when _media is not null && ask.Key is "playpause" or "next" => new PhoneMessage { T = "l-media", Key = ask.Key },
                _ => null,
            };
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
