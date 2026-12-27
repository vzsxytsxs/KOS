using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

public sealed record StabilityRow(string Time, string Title, string Detail, bool Severe);
public sealed record SessionChoice(string Label, GamemodeSession Session);
/// <summary>Events of the history with the same title, folded into one row ("Blue screen · 5× · Nov 16 → Nov 27"); Detail lists every
/// folded event, newest first, with its time and own detail (bug check, dump, cause), so nothing the history read is hidden.</summary>
public sealed record StabilityGroup(string Title, string Count, string Range, bool Severe, string Detail);

/// <summary>
/// Hardware › Stability: crash and hardware-error history from the System log (newest first) and the kernel crash dumps, the first
/// place to look after an overclock; and the gamemode session reports KOS Governor saves. Read on every visit.
/// </summary>
public sealed class StabilityPageViewModel : PageViewModel
{
    IReadOnlyList<StabilityRow> _events = Array.Empty<StabilityRow>(); IReadOnlyList<StabilityGroup> _history = Array.Empty<StabilityGroup>(); IReadOnlyList<SummaryTile> _tiles = Array.Empty<SummaryTile>();
    IReadOnlyList<StabilityRow> _dumps = Array.Empty<StabilityRow>();
    string _summary = Txt.Reading, _dumpsNote = "";   // the first read of the System log takes a moment
    IReadOnlyList<SessionChoice> _sessions = Array.Empty<SessionChoice>();
    SessionChoice? _session;

    readonly IGamesHost _host;
    KosGovernor.Core.GovernorConfig? _config;
    InterruptersView? _interrupters;

    public StabilityPageViewModel() : this(new GamesHost()) { }
    internal StabilityPageViewModel(IGamesHost host) : base("stability", Txt.PageStability, "", Txt.PageStabilitySubtitle)
    {
        _host = host;
        OpenDumpsCommand = new RelayCommand(() =>
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var folder = Path.Combine(windows, "Minidump");
            if (!Directory.Exists(folder)) { Toasts.Show(Txt.FolderNotFound(folder), ToastKind.Info); return; }
            Process.Start(new ProcessStartInfo(Path.Combine(windows, "explorer.exe"), ProcessRunner.Quote(folder)) { UseShellExecute = true })?.Dispose();
        });
    }

    public ICommand OpenDumpsCommand { get; }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public IReadOnlyList<StabilityRow> Events { get => _events; private set { Set(ref _events, value); Raise(nameof(NoEvents)); } }
    /// <summary>The history folded by title (newest group first), and the summary tiles of the last 30 days.</summary>
    public IReadOnlyList<StabilityGroup> History { get => _history; private set => Set(ref _history, value); }
    public IReadOnlyList<SummaryTile> Tiles { get => _tiles; private set => Set(ref _tiles, value); }
    public bool NoEvents => _events.Count == 0;
    public IReadOnlyList<StabilityRow> Dumps { get => _dumps; private set => Set(ref _dumps, value); }
    public string DumpsNote { get => _dumpsNote; private set => Set(ref _dumpsNote, value); }
    public IReadOnlyList<SessionChoice> Sessions { get => _sessions; private set { Set(ref _sessions, value); Raise(nameof(HasSessions)); Raise(nameof(NoSessions)); } }
    public bool HasSessions => _sessions.Count > 0;
    public bool NoSessions => _sessions.Count == 0;
    public SessionChoice? SelectedSession
    {
        get => _session;
        set { if (Set(ref _session, value)) { Raise(nameof(SessionSections)); Raise(nameof(Stutters)); ShowInterrupters(); } }
    }
    public IReadOnlyList<SessionSection> SessionSections => _session?.Session.Sections ?? new List<SessionSection>();
    /// <summary>Null without a listed game, or in a report from before stutters were recorded.</summary>
    public StutterReportView? Stutters => _session?.Session.Stutters is { } s ? new(s) : null;

    /// <summary>Null when the session had no look at them.</summary>
    public InterruptersView? Interrupters { get => _interrupters; private set => Set(ref _interrupters, value); }
    void ShowInterrupters() => Interrupters = _session?.Session is { Interrupters: not null } s ? new(s, _config, KosGovernor.Core.ProcessControl.EfficiencyWorks(), change => GamesPageViewModel.Mutate(_host, c => { change(c); _config = c; })) : null;

    public override async Task RefreshAsync()
    {
        var (events, error) = await Task.Run(() =>
        {
            try { return (Stability.Events(300), (string?)null); }
            catch (Exception ex) { return (new List<StabilityEvent>(), ex.Message); }
        });
        if (error is not null) Log.Warn($"Stability: {error}");
        Summary = error ?? Txt.StabilitySummary(Recent(events));
        // volmgr 46 repeats at every start while the page file is off: a setting, not an incident, so only the newest is listed.
        var dumpFailed = events.FirstOrDefault(e => e.Kind == StabilityKind.DumpFailed);
        var listed = events.Where(e => e.Kind != StabilityKind.DumpFailed || e == dumpFailed).ToList();
        Events = listed.Select(e => new StabilityRow(e.Time.ToString("g"), e.Title, e.Detail, e.Severe)).ToList();
        History = Fold(listed);

        var (dumps, note) = await Task.Run(() =>
        {
            try
            {
                var list = Stability.Dumps();
                return (list, list.Count > 0 ? "" : dumpFailed is not null ? Txt.StabilityDumpsOff : Txt.StabilityNoDumps);
            }
            catch (UnauthorizedAccessException) { return (new List<CrashDump>(), Txt.StabilityDumpsNeedAdmin); }
            catch (Exception ex) { return (new List<CrashDump>(), ex.Message); }
        });
        var sessions = await Task.Run(() =>
        {
            try { return GamemodeSessions.Load(); }
            catch (Exception ex) { Log.Warn($"Stability: the gamemode sessions couldn't be read: {ex.Message}"); return new List<GamemodeSession>(); }
        });
        _config = await Task.Run(() =>
        {
            try { return _host.LoadGovernor(); }
            catch (Exception ex) { Log.Warn($"Stability: the Governor's rules couldn't be read: {ex.Message}"); return null; }
        });
        Sessions = sessions.Select(s => new SessionChoice(Txt.StabilitySessionLabel(s.Start, s.End, s.Game), s)).ToList();
        SelectedSession = Sessions.FirstOrDefault();

        Dumps = dumps.Select(d => new StabilityRow(d.Time.ToString("g"), Path.GetFileName(d.Path), $"{d.Size / 1048576.0:N1} MB · {d.Path}", false)).ToList();
        DumpsNote = note;
        Tiles = TilesOf(Recent(events), dumps.Count, dumpFailed is not null, error is null);
    }

    /// <summary>Events with the same title in one row, with how many and from when to when; newest group first.</summary>
    internal static IReadOnlyList<StabilityGroup> Fold(IEnumerable<StabilityEvent> events) =>
        events.GroupBy(e => e.Title)
            .Select(g => (Last: g.Max(e => e.Time), Group: new StabilityGroup(g.Key, Txt.StabilityTimes(g.Count()), Txt.StabilityRange(g.Min(e => e.Time), g.Max(e => e.Time)),
                g.Any(e => e.Severe), string.Join(Environment.NewLine, g.OrderByDescending(e => e.Time).Select(e => $"{e.Time:g}  {e.Detail}")))))
            .OrderByDescending(x => x.Last).Select(x => x.Group).ToList();

    /// <summary>The 30 days' counts by kind, and whether a crash can leave a dump.</summary>
    internal static IReadOnlyList<SummaryTile> TilesOf(IReadOnlyDictionary<StabilityKind, int> recent, int dumps, bool dumpsOff, bool read)
    {
        int N(StabilityKind k) => recent.TryGetValue(k, out var n) ? n : 0;
        SummaryTile Count(string key, StabilityKind k) => new(key, read ? N(k).ToString() : "?", N(k) > 0 ? Txt.StabilityLast30 : "", N(k) > 0);
        return
        [
            Count(Txt.StabilityTileRestarts, StabilityKind.UnexpectedRestart), Count(Txt.StabilityTileBlueScreens, StabilityKind.BlueScreen),
            Count(Txt.StabilityTileDriverResets, StabilityKind.DriverReset), Count(Txt.StabilityTileHardware, StabilityKind.HardwareError),
            dumpsOff && dumps == 0
                ? new SummaryTile(Txt.StabilityTileDumps, Txt.StabilityOff, Txt.StabilityDumpsOffShort, true, Txt.StabilityDumpsOff) { Muted = true }
                : new SummaryTile(Txt.StabilityTileDumps, Txt.StabilityDumpsCount(dumps), ""),
        ];
    }

    /// <summary>Incidents of the last 30 days, by kind (a clock set to the future once logged events years ahead: those don't count).</summary>
    internal static Dictionary<StabilityKind, int> Recent(IEnumerable<StabilityEvent> events)
    {
        var now = DateTime.Now;
        return events.Where(e => e.Kind != StabilityKind.DumpFailed && e.Time >= now.AddDays(-30) && e.Time <= now.AddDays(1))
            .GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count());
    }
}
