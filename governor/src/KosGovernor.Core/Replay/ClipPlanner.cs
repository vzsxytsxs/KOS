namespace KosGovernor.Core;

/// <summary>When a play becomes a clip: a moment after it, plays close to each other in one clip, and so many clips in a match.</summary>
internal sealed class ClipPlanner
{
    public const int MaxPerMatch = 10;
    internal const long AfterMs = 5_000, JoinMs = 15_000, LeadMs = 10_000;
    Play? _pending;
    long _first, _due;
    int _saved;

    public void NewMatch() => _saved = 0;

    public void Add(Play play, long now, int clipSeconds)
    {
        if (_saved >= MaxPerMatch) return;
        if (_pending is null) _first = now;
        _pending = _pending?.With(play) ?? play;
        // Nothing follows a win. After kills it waits for more, as long as the first of them stays in the clip with what led to it.
        var wait = play.Win ? AfterMs : Math.Clamp(clipSeconds * 1000L / 3, AfterMs, JoinMs);
        _due = Math.Min(now + wait, Math.Max(now + AfterMs, _first + clipSeconds * 1000L - LeadMs));
    }

    /// <summary>The clip to save now, if one is due.</summary>
    public Play? Take(long now)
    {
        if (_pending is not { } play || now < _due) return null;
        _pending = null;
        _saved++;
        return play;
    }

    /// <summary>The game closed: no more waiting.</summary>
    public void Hurry() => _due = long.MinValue;
    public void Forget() => _pending = null;
}

/// <summary>The automatic clips of any 60 minutes, by the engine's own clock: a match begins and ends when the game's data says so, and any
/// program of the user can forge that, so the limit per match alone holds nobody back.</summary>
internal sealed class ClipBudget
{
    public const int MaxPerHour = 20;
    const long HourMs = 3_600_000;
    readonly Queue<long> _saved = new();

    public bool Take(long now)
    {
        while (_saved.Count > 0 && now - _saved.Peek() >= HourMs) _saved.Dequeue();
        if (_saved.Count >= MaxPerHour) return false;
        _saved.Enqueue(now);
        return true;
    }
}
