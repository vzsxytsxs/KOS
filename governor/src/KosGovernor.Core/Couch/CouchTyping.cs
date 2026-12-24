namespace KosGovernor.Core;

/// <summary>
/// Couch mode's text field as a paired phone sees it (phase 26d): open or not, and the texts a phone sent that the couch thread hasn't
/// handed to the app yet. A text only ever goes to the couch app's own field, never to Windows as keys. Any thread.
/// </summary>
public sealed class CouchTyping
{
    public const int MaxText = 200, MaxWaiting = 4;
    /// <summary>The engine's one: the couch thread opens and empties it, the phone API's threads fill it.</summary>
    public static readonly CouchTyping Shared = new();

    readonly object _lock = new();
    readonly Queue<(string Text, bool Enter)> _waiting = new();
    bool _open;

    /// <summary>The field opened or closed (the phones are told); a text arrived (the couch thread looks at once).</summary>
    public Action? Changed, Arrived;

    public bool Open { get { lock (_lock) return _open; } }

    /// <summary>The app's field opened or closed. Closed, what waited is dropped.</summary>
    public void Set(bool open)
    {
        lock (_lock)
        {
            if (_open == open) return;
            _open = open;
            if (!open) _waiting.Clear();
        }
        Changed?.Invoke();
    }

    /// <summary>A phone's text: null when kept for the app, "type-closed" with no field open, "type-busy" with too many waiting.</summary>
    public string? Offer(string text, bool enter)
    {
        lock (_lock)
        {
            if (!_open) return "type-closed";
            if (_waiting.Count >= MaxWaiting) return "type-busy";
            _waiting.Enqueue((text, enter));
        }
        Arrived?.Invoke();
        return null;
    }

    public bool Take(out (string Text, bool Enter) next)
    {
        lock (_lock) return _waiting.TryDequeue(out next);
    }

    /// <summary>Pure: what a phone may send: at most <see cref="MaxText"/> UTF-16 units, no control character (C0, DEL, C1, so one line
    /// and no tab), no U+2028 or U+2029, no surrogate without its pair.</summary>
    public static bool Valid(string? text)
    {
        if (text is null || text.Length > MaxText) return false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsControl(c) || c is '\u2028' or '\u2029' || char.IsLowSurrogate(c)) return false;
            if (char.IsHighSurrogate(c) && (++i == text.Length || !char.IsLowSurrogate(text[i]))) return false;
        }
        return true;
    }
}
