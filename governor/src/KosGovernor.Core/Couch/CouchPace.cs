namespace KosGovernor.Core;

/// <summary>
/// How often the engine does what the couch app asks, whoever makes it ask: each kind of request at most once per its interval. One
/// that comes sooner waits, and a newer one of its kind takes its place, so a held direction ends on the last value it reached and
/// a stream of requests is a bounded amount of work for the engine. Pure; the caller does what <see cref="Take"/> lets through and
/// what <see cref="Due"/> hands back.
/// </summary>
public sealed class CouchPace
{
    public const int LightMs = 50, HeavyMs = 500;

    readonly Dictionary<CouchVerbKind, long> _free = [];          // when each kind may be done again
    readonly Dictionary<CouchVerbKind, CouchVerb> _waiting = [];  // the newest of each kind that came too soon

    /// <summary>
    /// The app's own state (it started, the user left it) and the answer to a switch of screens (keep it, go back) are never held
    /// back. The sound and coming to the front are light. The rest changes the PC (a game started or closed, gamemode, a profile,
    /// the power, where the picture is shown, HDR) and no hand repeats it faster than twice a second.
    /// </summary>
    public static int IntervalMs(CouchVerbKind kind) => kind switch
    {
        CouchVerbKind.Ready or CouchVerbKind.Left or CouchVerbKind.DisplayKeep or CouchVerbKind.DisplayBack => 0,
        CouchVerbKind.Field => 0, // a field that closed must stop taking a phone's text at once
        CouchVerbKind.Shown or CouchVerbKind.Volume or CouchVerbKind.Mute or CouchVerbKind.Output => LightMs,
        _ => HeavyMs,
    };

    /// <summary>True: do it now. False: it waits for <see cref="Due"/>, in place of one of its kind that was waiting.</summary>
    public bool Take(CouchVerb verb, long nowMs)
    {
        if (_free.TryGetValue(verb.Kind, out var free) && nowMs < free)
        {
            _waiting[verb.Kind] = verb;
            return false;
        }
        _waiting.Remove(verb.Kind); // an older one that was still waiting is passed over by this one
        _free[verb.Kind] = nowMs + IntervalMs(verb.Kind);
        return true;
    }

    /// <summary>
    /// Those whose wait is over, to be done now, in the order of the list of kinds. <paramref name="all"/>: every one that waits (the
    /// user is leaving the couch: what they last chose is done before it closes).
    /// </summary>
    public List<CouchVerb> Due(long nowMs, bool all = false)
    {
        var due = _waiting.Values.Where(v => all || nowMs >= _free[v.Kind]).OrderBy(v => v.Kind).ToList();
        foreach (var verb in due)
        {
            _waiting.Remove(verb.Kind);
            _free[verb.Kind] = nowMs + IntervalMs(verb.Kind);
        }
        return due;
    }

    /// <summary>How long until one that waits is due; null: none waits.</summary>
    public int? WaitMs(long nowMs) => _waiting.Count == 0 ? null : (int)Math.Clamp(_waiting.Keys.Min(k => _free[k]) - nowMs, 0, HeavyMs);

    public void Reset()
    {
        _free.Clear();
        _waiting.Clear();
    }
}
