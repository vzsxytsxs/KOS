namespace KosGovernor.Core;

/// <summary>
/// One notice of the engine. <paramref name="Click"/>: what a click on it does besides closing it (null = only closes).
/// <paramref name="StillValid"/>: for an information held back over an exclusive full-screen game, whether it is still worth showing
/// once the game leaves full screen (null = it is dropped then).
/// </summary>
internal sealed record Notice(string Title, string Text, bool Warning, Action? Click = null, Func<bool>? StillValid = null)
{
    /// <summary>The same notice: same title, text and kind (the actions don't count).</summary>
    public bool Same(Notice other) => Title == other.Title && Text == other.Text && Warning == other.Warning;
}

/// <summary>
/// The notices on screen and the ones held back, without windows (the tests drive it): at most <see cref="MaxShown"/> shown, oldest on
/// top and the newest at the bottom; a notice equal to one shown only renews its time; each goes at its own time
/// (<see cref="NoticePopup.InfoMs"/>, <see cref="NoticePopup.WarningMs"/>) or on a click. Over a game in exclusive full screen an
/// information is held back (a warning is shown anyway, as Windows does); when the game leaves full screen the held ones that are
/// still valid are shown and the rest dropped.
/// </summary>
internal sealed class NoticeQueue
{
    /// <summary>The KOS's own number: more than this on screen at once and the oldest goes.</summary>
    internal const int MaxShown = 3;

    internal sealed class Entry(int id, Notice notice, long until)
    {
        public int Id { get; } = id;
        public Notice Notice { get; } = notice;
        public long Until { get; set; } = until;
    }

    readonly List<Entry> _shown = new();
    readonly List<Notice> _held = new();
    int _nextId;

    /// <summary>Oldest first (the top of the stack).</summary>
    public IReadOnlyList<Entry> Shown => _shown;
    public IReadOnlyList<Notice> Held => _held;

    internal static long Duration(bool warning) => warning ? NoticePopup.WarningMs : NoticePopup.InfoMs;

    /// <summary>Adds a notice; true when what is shown changed.</summary>
    public bool Add(Notice n, long nowMs, bool fullscreen)
    {
        if (_shown.Find(e => e.Notice.Same(n)) is { } same)
        {
            same.Until = nowMs + Duration(n.Warning); // shown already: no second copy, it just stays longer
            return true;
        }
        if (!n.Warning && fullscreen)
        {
            if (n.StillValid is not null && !_held.Exists(h => h.Same(n))) _held.Add(n);
            return false;
        }
        _shown.Add(new Entry(++_nextId, n, nowMs + Duration(n.Warning)));
        if (_shown.Count > MaxShown) _shown.RemoveAt(0);
        return true;
    }

    /// <summary>Closes (and forgets, if held) every notice with this title: "Gamemode on" when gamemode turns off.</summary>
    public bool End(string title)
    {
        _held.RemoveAll(h => h.Title == title);
        return _shown.RemoveAll(e => e.Notice.Title == title) > 0;
    }

    /// <summary>The ones whose time is up go; true when any went.</summary>
    public bool Expire(long nowMs) => _shown.RemoveAll(e => e.Until <= nowMs) > 0;

    /// <summary>A click: the notice goes and is returned (its action runs then).</summary>
    public Entry? Clicked(int id)
    {
        var e = _shown.Find(x => x.Id == id);
        if (e is not null) _shown.Remove(e);
        return e;
    }

    /// <summary>The game left full screen: the held notices still valid are shown, the rest dropped. True when what is shown changed.</summary>
    public bool Release(long nowMs)
    {
        var held = _held.ToList();
        _held.Clear();
        var changed = false;
        foreach (var n in held)
        {
            bool valid;
            try { valid = n.StillValid?.Invoke() == true; }
            catch (Exception ex) { Log.Warn($"Notice \"{n.Title}\": checking it is still valid failed ({ex.Message}); dropped."); valid = false; }
            if (valid) changed |= Add(n, nowMs, fullscreen: false);
        }
        return changed;
    }

    /// <summary>When the next one goes, or null with none shown.</summary>
    public long? NextExpiry => _shown.Count == 0 ? null : _shown.Min(e => e.Until);

    public void Clear()
    {
        _shown.Clear();
        _held.Clear();
    }
}
