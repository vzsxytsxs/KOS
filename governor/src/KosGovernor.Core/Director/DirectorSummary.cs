using KosToolbox.Core.Text;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// The thread director over a gamemode session, from the snapshots the engine publishes: the game's cores, which threads had a core of
/// their own, how often and how long the game was widened, which programs were moved or lowered. It becomes the "Director" section of the
/// session report (sessions.json, shown on the toolbox's Stability page).
/// </summary>
public sealed class DirectorSummary
{
    string _game = "", _cores = "";
    readonly SortedDictionary<int, string> _own = new();
    readonly SortedSet<string> _moved = new(StringComparer.OrdinalIgnoreCase), _lowered = new(StringComparer.OrdinalIgnoreCase);
    int _widenings, _loweredThreads;
    double _wideSeconds;
    bool _wasWide, _seen;

    /// <summary>One published snapshot, <paramref name="seconds"/> after the previous one.</summary>
    public void Observe(DirectorSnapshot s, double seconds)
    {
        if (!s.Active) { _wasWide = false; return; }
        _seen = true;
        (_game, _cores) = (s.Game, s.GameCores);
        foreach (var c in s.Cores.Where(c => c.Role == "Own" && c.Tid is not null))
            _own[c.Tid!.Value] = (c.Thread is { Length: > 0 } n ? $"{n} " : "") + $"→ CPU {c.Cpu}";
        if (s.Widened) { if (!_wasWide) _widenings++; _wideSeconds += seconds; }
        _wasWide = s.Widened;
        _moved.UnionWith(s.Moved);
        _lowered.UnionWith(s.Lowered);
        _loweredThreads = Math.Max(_loweredThreads, s.LoweredThreads);
    }

    /// <summary>The report's section, or null when the director didn't direct a game in this session.</summary>
    public SessionSection? Section()
    {
        if (!_seen) return null;
        var s = new SessionSection { Title = Txt.EngDirSection };
        void Line(string label, string value) => s.Lines.Add(new SessionLine { Label = label, Value = value });
        Line(Txt.EngSrGame, _game);
        Line(Txt.EngDirGameCores, $"CPU {_cores}");
        Line(Txt.EngDirOwnCoreLabel, _own.Count == 0 ? Txt.EngSrNone : Txt.EngDirThreads(_own.Count, string.Join(", ", _own.Select(o => $"{o.Key} {o.Value}"))));
        Line(Txt.EngDirWidenedLabel, _widenings == 0 ? Txt.EngSrNever : Txt.EngDirWidenings(_widenings, $"{_wideSeconds:0}"));
        Line(Txt.EngDirMovedLabel, _moved.Count == 0 ? Txt.EngSrNone : Txt.EngDirPrograms(_moved.Count, $"{string.Join(", ", _moved.Take(8))}{(_moved.Count > 8 ? ", …" : "")}"));
        Line(Txt.EngDirLoweredLabel, _lowered.Count == 0 ? Txt.EngSrNone : $"{string.Join(", ", _lowered)}{(_loweredThreads > 0 ? Txt.EngDirTimeCritical(_loweredThreads) : "")}");
        return s;
    }
}
