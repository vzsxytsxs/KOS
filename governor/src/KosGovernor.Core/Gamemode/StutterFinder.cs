namespace KosGovernor.Core;

/// <summary>A stutter, in ms of the performance counter. <paramref name="Frozen"/>: so long that a loading screen looks the same.</summary>
internal sealed record FoundStutter(double Start, double End, double Ms, bool Frozen = false);

/// <summary>
/// Finds stutters in a game's frame times by comparing each frame with the normal of the seconds around it, never with a fixed FPS.
/// Not counted: a frame where the pace itself changes (a menu, a pause, a level that starts), a run of long frames (loading), and
/// anything near a <see cref="Disturb"/> (the game wasn't in front, a menu showed the mouse pointer, frame events were lost).
/// shortcut: a hitch in the middle of a menu that runs at a steady pace still counts; telling it apart would need reading the game.
/// </summary>
internal sealed class StutterFinder
{
    /// <summary>A frame is judged only when this much came after it (the frames after it say whether the pace changed).</summary>
    internal const double SettleMs = 3500, AroundMs = 2000;
    /// <summary>Longer than its neighbours by this much and this many times: below it nobody sees it.</summary>
    internal const double Times = 3, MoreMs = 20;
    internal const double FrozenMs = 2000, TooLongMs = 20_000, MergeMs = 500;
    const double KeepMs = 10_000, LoadingMs = 1500;
    const int MinFrames = 20, LoadingFrames = 4;

    readonly List<(double End, double Ms)> _frames = new();
    readonly List<double> _disturbed = new();
    double _last = double.NaN, _judged = double.NegativeInfinity;
    FoundStutter? _pending;

    /// <summary>How much of the game's time was looked at: without it, "no stutters" would say more than is known.</summary>
    public double JudgedMs { get; private set; }

    /// <summary>A frame was presented.</summary>
    public void Add(double at)
    {
        if (!double.IsNaN(_last) && at > _last) _frames.Add((at, at - _last));
        _last = at;
    }

    /// <summary>What happens around <paramref name="at"/> says nothing about the game.</summary>
    public void Disturb(double at) => _disturbed.Add(at);

    /// <summary>The frames start over (another program or swap chain).</summary>
    public void Restart(double at) { _last = double.NaN; Disturb(at); }

    /// <summary>The stutters that can be judged by <paramref name="now"/> and weren't returned yet.</summary>
    public List<FoundStutter> Take(double now)
    {
        var found = new List<FoundStutter>();
        var until = now - SettleMs;
        foreach (var f in _frames)
        {
            if (f.End <= _judged || f.End > until) continue;
            JudgedMs += Math.Min(f.Ms, FrozenMs);
            if (Judge(f) is not { } s) continue;
            if (_pending is { } p && s.Start - p.End <= MergeMs) _pending = new(p.Start, s.End, Math.Max(p.Ms, s.Ms), p.Frozen || s.Frozen);
            else { if (_pending is not null) found.Add(_pending); _pending = s; }
        }
        _judged = Math.Max(_judged, until);
        if (_pending is { } done && _judged - done.End > MergeMs) { found.Add(done); _pending = null; }
        _frames.RemoveAll(f => f.End < until - KeepMs);
        _disturbed.RemoveAll(d => d < until - KeepMs - TooLongMs);
        return found;
    }

    FoundStutter? Judge((double End, double Ms) f)
    {
        if (f.Ms <= MoreMs || f.Ms > TooLongMs) return null;
        var start = f.End - f.Ms;
        if (_disturbed.Any(d => d >= start - AroundMs && d <= f.End + AroundMs / 2)) return null;
        var before = Between(start - AroundMs, start);
        var after = Between(f.End + 0.0001, f.End + AroundMs);
        if (before.Count < MinFrames || after.Count < MinFrames) return null;
        var normal = Median(before);
        if (!Long(f.Ms, normal)) return null;
        if (Median(after) is var next && (next > normal * 2 || next < normal / 2)) return null;
        var run = Between(start - LoadingMs, f.End + LoadingMs).Where(ms => Long(ms, normal)).ToList();
        if (run.Count >= LoadingFrames && run.Sum() > LoadingMs) return null;
        return new(start, f.End, f.Ms, f.Ms >= FrozenMs);
    }

    static bool Long(double ms, double normal) => ms >= normal * Times && ms - normal >= MoreMs;

    /// <summary>The times of the frames that ended in the window.</summary>
    List<double> Between(double from, double to) => _frames.Where(f => f.End >= from && f.End <= to).Select(f => f.Ms).ToList();

    internal static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }
}
