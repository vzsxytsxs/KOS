using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// Whether notices stay off the screen: the user turned Do Not Disturb on (<paramref name="Manual"/>), or gamemode is on and the toolbox's
/// option for it is too (<paramref name="Auto"/>, the default). The two never touch each other: one turned on by hand stays on after the
/// game, one gamemode brought goes with it. It only keeps a notice off the screen; the list always has everything.
/// </summary>
internal readonly record struct Quiet(bool Manual, bool Auto, bool Gamemode)
{
    const string KeyPath = @"Software\TheKOS\Start", ManualName = "DoNotDisturb", AutoName = "QuietInGamemode";

    public bool On => Manual || Auto && Gamemode;
    /// <summary>On only because of gamemode: it goes off by itself.</summary>
    public bool ByGame => On && !Manual;

    /// <summary>Whether a notice stays off the screen. listed: KOS Start is connected, so its list shows it; without that nobody would
    /// ever see it, and every notice shows as if this didn't exist.</summary>
    public bool Holds(Notice n, bool listed) => On && listed && !n.Important;

    /// <summary>The user's own values (HKCU), read when a notice comes.</summary>
    public static Quiet Read(bool gamemode, Func<string, object?>? read = null)
    {
        read ??= name => { using var key = Registry.CurrentUser.OpenSubKey(KeyPath); return key?.GetValue(name); };
        try { return new(read(ManualName) is 1, read(AutoName) is not 0, gamemode); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return new(false, true, gamemode); }
    }

    public static void SetManual(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (on) key.SetValue(ManualName, 1, RegistryValueKind.DWord);
        else key.DeleteValue(ManualName, throwOnMissingValue: false);
    }
}

/// <summary>
/// The engine's notices kept for KOS Start's list, newest first, in memory only: gone with the engine, never written or logged. At most
/// <see cref="Max"/>. One leaves when what it says is over (its title ended, or <see cref="Notice.StillValid"/> says no), when it is
/// dismissed here or on the screen, or when newer ones push it out. Any thread.
/// </summary>
internal sealed class NoticeList(Func<DateTimeOffset>? clock = null)
{
    internal const int Max = 50, MaxTitle = 200;

    internal sealed record Item(int Id, Notice Notice, DateTimeOffset At);

    readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.Now);
    readonly List<Item> _items = new();
    readonly object _lock = new();
    int _nextId;

    public IReadOnlyList<Item> Items { get { lock (_lock) return _items.ToList(); } }

    /// <summary>The same notice again is one entry, at the top with the new time.</summary>
    public void Add(Notice n)
    {
        if (n.Unlisted) return;
        n = NoticePopup.Clip(n);
        lock (_lock)
        {
            _items.RemoveAll(i => i.Notice.Same(n));
            _items.Insert(0, new Item(++_nextId, n, _clock()));
            if (_items.Count > Max) _items.RemoveRange(Max, _items.Count - Max);
        }
    }

    public void End(string title) { lock (_lock) _items.RemoveAll(i => i.Notice.Title == title); }

    /// <summary>Closed on the screen by a click: read, so it leaves the list too.</summary>
    public void Remove(Notice n) { lock (_lock) _items.RemoveAll(i => i.Notice.Same(n)); }

    /// <summary>Takes it out and returns it (its action may run then); null when it left meanwhile.</summary>
    public Notice? Take(int id)
    {
        lock (_lock)
        {
            var item = _items.Find(i => i.Id == id);
            if (item is not null) _items.Remove(item);
            return item?.Notice;
        }
    }

    public void Clear() { lock (_lock) _items.Clear(); }

    /// <summary>The ones that no longer hold go ("battery low" once it charged).</summary>
    public void Prune()
    {
        foreach (var item in Items) // the checks run outside the lock: they read other parts of the engine
        {
            if (item.Notice.StillValid is not { } valid) continue;
            bool holds;
            try { holds = valid(); }
            catch (Exception ex) { Log.Warn($"A listed notice couldn't be checked ({ex.GetType().Name}); dropped."); holds = false; }
            if (!holds) lock (_lock) _items.RemoveAll(i => i.Id == item.Id);
        }
    }
}
