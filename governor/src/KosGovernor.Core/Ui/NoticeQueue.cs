namespace KosGovernor.Core;

/// <summary>
/// One notice of the engine. <paramref name="Click"/>: what a click on it does besides closing it (null = only closes). KOS Start's list can
/// ask for it too, and any program of the user can stand in for KOS Start: it may only open a KOS window, never change anything.
/// <paramref name="StillValid"/>: for an information held back over an exclusive full-screen game, whether it is still worth showing
/// once the game leaves full screen (null = it is dropped then). <paramref name="Private"/>: what it says goes to no log (who is calling). <paramref name="HoldOverGame"/>: a warning that waits for the game too
/// (low battery, killswitch on: the user's choice, decision 0059); other warnings show at once. <paramref name="Important"/>: shown even
/// with Do Not Disturb on (<see cref="Quiet"/>). <paramref name="Unlisted"/>: only on the screen, never in KOS Start's list (what was copied
/// from the screen may be a password).
/// </summary>
internal sealed record Notice(string Title, string Text, bool Warning, Action? Click = null, Func<bool>? StillValid = null, bool HoldOverGame = false, bool Important = false, bool Private = false, bool Unlisted = false)
{
    /// <summary>Held over an exclusive full-screen game rather than shown over it.</summary>
    public bool WaitsForGame => !Warning || HoldOverGame;

    /// <summary>What a log may say of it.</summary>
    public string ForLog => Private ? "its text isn't logged" : $"{Title}: {Text}";

    /// <summary>The same notice: same title, text and kind (the actions don't count).</summary>
    public bool Same(Notice other) => Title == other.Title && Text == other.Text && Warning == other.Warning;
}

/// <summary>
/// The notices on screen and the ones held back, without windows (the tests drive it): at most <see cref="MaxShown"/> shown, oldest on
/// top and the newest at the bottom, the next ones waiting (none lost) and shown, with their full time, as a place frees; a notice equal
/// to one shown or waiting only renews its time; each goes at its own time
/// (<see cref="NoticePopup.InfoMs"/>, <see cref="NoticePopup.WarningMs"/>) or on a click. Over a game in exclusive full screen an
/// information is held back, and so is a warning marked <see cref="Notice.HoldOverGame"/> (any other warning is shown anyway, as
/// Windows does); when the game leaves full screen the held ones that are still valid are shown and the rest dropped.
/// </summary>
internal sealed class NoticeQueue
{
    /// <summary>The KOS's own number: at most this many on screen at once; more wait their turn.</summary>
    internal const int MaxShown = 3;

    internal sealed class Entry(int id, Notice notice, long until)
    {
        public int Id { get; } = id;
        public Notice Notice { get; } = notice;
        public long Until { get; set; } = until;
    }

    readonly List<Entry> _shown = new();
    readonly List<Notice> _held = new();
    readonly List<Notice> _waiting = new();
    int _nextId;

    /// <summary>Oldest first (the top of the stack).</summary>
    public IReadOnlyList<Entry> Shown => _shown;
    public IReadOnlyList<Notice> Held => _held;
    /// <summary>Behind the three shown, oldest first.</summary>
    public IReadOnlyList<Notice> Waiting => _waiting;

    internal static long Duration(bool warning) => warning ? NoticePopup.WarningMs : NoticePopup.InfoMs;

    /// <summary>Adds a notice; true when what is shown changed.</summary>
    public bool Add(Notice n, long nowMs, bool fullscreen)
    {
        if (_shown.Find(e => e.Notice.Same(n)) is { } same)
        {
            same.Until = nowMs + Duration(n.Warning); // shown already: no second copy, it just stays longer
            return true;
        }
        if (_waiting.Exists(w => w.Same(n))) return false; // waiting already: its time starts when it shows
        if (fullscreen && n.WaitsForGame)
        {
            if (n.StillValid is not null && !_held.Exists(h => h.Same(n))) _held.Add(n);
            return false;
        }
        if (_shown.Count >= MaxShown)
        {
            _waiting.Add(n);
            return false;
        }
        _shown.Add(new Entry(++_nextId, n, nowMs + Duration(n.Warning)));
        return true;
    }

    /// <summary>Closes (and forgets, if held) every notice with this title: "Gamemode on" when gamemode turns off.</summary>
    public bool End(string title, long nowMs, bool fullscreen = false)
    {
        _held.RemoveAll(h => h.Title == title);
        _waiting.RemoveAll(w => w.Title == title);
        return Fill(_shown.RemoveAll(e => e.Notice.Title == title) > 0, nowMs, fullscreen);
    }

    /// <summary>The ones whose time is up go (the waiting take their places); true when any went.</summary>
    public bool Expire(long nowMs, bool fullscreen = false) => Fill(_shown.RemoveAll(e => e.Until <= nowMs) > 0, nowMs, fullscreen);

    /// <summary>A click: the notice goes and is returned (its action runs then).</summary>
    public Entry? Clicked(int id, long nowMs, bool fullscreen = false)
    {
        var e = _shown.Find(x => x.Id == id);
        if (e is not null) Fill(_shown.Remove(e), nowMs, fullscreen);
        return e;
    }

    /// <summary>Places freed: the waiting ones show, oldest first, their time starting now; one that waits for a game now in exclusive
    /// full screen is held (or dropped) as if it had just come.</summary>
    bool Fill(bool freed, long nowMs, bool fullscreen)
    {
        while (freed && _shown.Count < MaxShown && _waiting.Count > 0)
        {
            var n = _waiting[0];
            _waiting.RemoveAt(0);
            if (fullscreen && n.WaitsForGame)
            {
                if (n.StillValid is not null && !_held.Exists(h => h.Same(n))) _held.Add(n);
                continue;
            }
            _shown.Add(new Entry(++_nextId, n, nowMs + Duration(n.Warning)));
        }
        return freed;
    }

    /// <summary>The shown ones can't be seen now (the open quick panel covers their column): each keeps at least its whole time from now,
    /// so it is read once the panel closes.</summary>
    public void Renew(long nowMs)
    {
        foreach (var e in _shown) e.Until = Math.Max(e.Until, nowMs + Duration(e.Notice.Warning));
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
        _waiting.Clear();
    }
}
