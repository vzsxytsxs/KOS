using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.ViewModels;

/// <summary>What applying the option did, as read back afterwards.</summary>
internal enum AbApplied { Applied, NotApplied, Changed }

/// <summary>Checks, applies and puts the previous state back, through a tweak card's own view model (the High-risk confirmation included).</summary>
internal interface IAbTweaks
{
    /// <summary>Reads the tweak before any run: why the option can't be tried now (already set, not changeable, refused, confirmation
    /// declined), or null; and what it reads now.</summary>
    Task<(string? Problem, string Before)> CheckAsync(Tweak tweak, string option);
    /// <summary>Applies the option checked last. Applied only when it reads back as that option; Changed when something else changed.</summary>
    Task<(AbApplied Result, string Now)> ApplyAsync(Tweak tweak, string option);
    /// <summary>Restores the state saved before the apply; returns what the tweak reads now.</summary>
    Task<string> RestoreAsync(Tweak tweak);
    /// <summary>Reads the tweak now (after a restart): whether it reads as the option, and its label.</summary>
    Task<(bool IsOption, string Now)> ReadAsync(Tweak tweak, string option);
    /// <summary>The session ended (finished, refused, cancelled or failed): nothing accepted for it carries over.</summary>
    void EndSession();
}

internal sealed class RealAbTweaks : IAbTweaks
{
    readonly IRiskConfirmer _confirmer;
    readonly Func<Tweak, IRiskConfirmer, TweakViewModel> _make;
    TweakViewModel? _vm;
    string? _accepted; // the risk question the user accepted before the runs: the apply after them doesn't ask it again

    public RealAbTweaks() : this(new DialogRiskConfirmer(), (t, c) => new TweakViewModel(t, c, null, null)) { }

    /// <summary>The confirmation and the view model (with its engine) are given so that tests run without the system.</summary>
    internal RealAbTweaks(IRiskConfirmer confirmer, Func<Tweak, IRiskConfirmer, TweakViewModel> make) => (_confirmer, _make) = (confirmer, make);

    /// <summary>Answers the view model's confirmation: yes to the one question accepted before the runs (once), the real dialog otherwise.</summary>
    sealed class Gate(RealAbTweaks owner) : IRiskConfirmer
    {
        public bool Confirm(string title, string consequence, string applyText)
        {
            if (owner._accepted is { } a && a == consequence) { owner._accepted = null; return true; }
            return owner._confirmer.Confirm(title, consequence, applyText);
        }
    }

    public async Task<(string? Problem, string Before)> CheckAsync(Tweak tweak, string option)
    {
        _accepted = null;
        _vm = _make(tweak, new Gate(this));
        await _vm.RefreshAsync();
        var before = _vm.CurrentLabel;
        if (!_vm.CanChange) return (Txt.AbCantChange(_vm.StatusDetail ?? before), before);
        // Applying the option already set changes nothing: the "after" runs would measure the same system and Restore would go to an older change.
        if (_vm.State is { Status: TweakStatus.Matched } s && s.Option == option) return (Txt.AbAlreadySet(_vm.Label(option)!), before);
        if (tweak.Refuse?.Invoke(option) is { } refused) return (Txt.AbCantChange(refused), before);
        if (tweak.ConfirmationFor(option) is { } consequence)
        {
            // asked before the first run, not after minutes of measuring; the same question the card asks
            var message = Txt.RiskMessage(consequence);
            if (!_confirmer.Confirm(Txt.RiskTitle(tweak.Name), message, Txt.RiskApply)) return (Txt.AbDeclined, before);
            _accepted = message;
        }
        return (null, before);
    }

    public async Task<(AbApplied Result, string Now)> ApplyAsync(Tweak tweak, string option)
    {
        var vm = _vm?.Tweak == tweak ? _vm! : throw new InvalidOperationException("The tweak wasn't checked first.");
        try
        {
            await vm.RefreshAsync(); // the runs before took minutes: apply from what it reads now
            var before = vm.State;
            if (before is { Status: TweakStatus.Matched } b && b.Option == option) return (AbApplied.NotApplied, vm.CurrentLabel);
            await vm.ApplyAsync(option);
            var now = vm.State;
            if (now is { Status: TweakStatus.Matched } n && n.Option == option) return (AbApplied.Applied, vm.CurrentLabel);
            return (now?.Status == before?.Status && now?.Option == before?.Option ? AbApplied.NotApplied : AbApplied.Changed, vm.CurrentLabel);
        }
        finally { _accepted = null; }
    }

    public void EndSession() => _accepted = null;

    public async Task<(bool IsOption, string Now)> ReadAsync(Tweak tweak, string option)
    {
        _accepted = null;
        _vm = _make(tweak, new Gate(this));
        await _vm.RefreshAsync();
        return (_vm.State is { Status: TweakStatus.Matched } s && s.Option == option, _vm.CurrentLabel);
    }

    public async Task<string> RestoreAsync(Tweak tweak)
    {
        _accepted = null; // what was accepted was the apply: a restore always asks its own question
        if (_vm?.Tweak != tweak) { _vm = _make(tweak, new Gate(this)); await _vm.RefreshAsync(); }
        await _vm.RestoreAsync(RestoreTarget.Previous);
        return _vm.CurrentLabel;
    }
}

/// <summary>Where an A/B session that waits for a restart is kept (<see cref="AbPending"/>), and when Windows started.</summary>
internal interface IAbPendingStore
{
    (AbPending? Session, string? Problem) Load();
    void Save(AbPending session);
    void Delete();
    DateTime BootUtc { get; }
    long? BootId { get; }
}

internal sealed class RealAbPendingStore : IAbPendingStore
{
    public (AbPending? Session, string? Problem) Load() => AbPending.Load();
    public void Save(AbPending session) => session.Save();
    public void Delete() => AbPending.Delete();
    public DateTime BootUtc => PendingRebootStore.BootTimeUtc;
    public long? BootId => AbPending.CurrentBootId();
}

public sealed record AbRow(string Metric, string Before, string After, string Change, string Verdict, bool IsBetter, bool IsWorse);

/// <summary>
/// Latency › A/B: measure → apply → measure for one catalog tweak (<see cref="AbSession"/>), then keep or restore. A tweak that needs a
/// restart is measured across it: the runs before and the apply, then the session is saved (<see cref="AbPending"/>) and the page asks
/// for a restart; reopened afterwards, the Toolbox offers to read the tweak again and run the "after" half.
/// </summary>
public sealed class AbViewModel : ObservableObject
{
    readonly ILatencyService _svc;
    readonly Func<bool> _isAdmin;
    readonly IAbTweaks _tweaks;
    readonly Action<string> _copy;
    readonly IAbPendingStore _store;
    readonly Action _restart;
    readonly IReadOnlyList<Tweak> _catalog;
    Choice<Tweak>? _tweak;
    Choice<string>? _option;
    Choice<string> _source;
    string? _program;
    Choice<int> _seconds, _runs;
    CancellationTokenSource? _cts;
    AbOutcome? _outcome;
    Tweak? _applied;
    AbPending? _pending;
    string? _pendingProblem;
    string _status = "", _evidence = "";
    bool _isError, _needsRestart;

    public AbViewModel() : this(new RealLatencyService(), () => Elevation.IsAdmin, new RealAbTweaks(), KosCatalog.Tweaks, t => System.Windows.Clipboard.SetText(t),
        new RealAbPendingStore(), RestartWindows) { }

    /// <summary>The measurements, the tweak engine, the clipboard, the saved session and the restart, given so that tests run without the system.</summary>
    internal AbViewModel(ILatencyService service, Func<bool> isAdmin, IAbTweaks tweaks, IEnumerable<Tweak> catalog, Action<string> copy, IAbPendingStore store, Action restart)
    {
        _svc = service;
        _isAdmin = isAdmin;
        _tweaks = tweaks;
        _copy = copy;
        _store = store;
        _restart = restart;
        _catalog = catalog.ToList();
        // only what can change performance or latency (the catalog's "measurable"), with an option to switch to and a way back
        Tweaks = _catalog.Where(Offered).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Select(t => new Choice<Tweak>(t.Name, t)).ToList();
        Sources = new[] { new Choice<string>(Txt.AbSourceTimer, "timer"), new Choice<string>(Txt.AbSourceFrames, "frames"), new Choice<string>(Txt.AbSourceDpc, "dpc"), new Choice<string>(Txt.AbSourceWake, "wake") };
        SecondsChoices = new[] { 10, 30, 60 }.Select(s => new Choice<int>(Txt.AbSecondsChoice(s), s)).ToList();
        RunsChoices = new[] { 5, 8, 10, 15, 20 }.Select(n => new Choice<int>(n.ToString(CultureInfo.CurrentCulture), n)).ToList();
        _source = Sources[0];
        _seconds = SecondsChoices[1];
        _runs = RunsChoices[1];
        // a saved session is finished or discarded before another starts: a new one would overwrite its "before" runs
        StartCommand = new AsyncCommand(StartAsync, () => IsIdle && !HasPending && _tweak is not null && _option is not null);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => !IsIdle);
        RestoreCommand = new AsyncCommand(RestoreAsync, () => IsIdle && _applied is not null);
        // nothing measured is no evidence: there is no line to copy
        CopyCommand = new RelayCommand(Copy, () => _outcome is { Evidence: not Core.Tweaks.Evidence.NotMeasured });
        ContinueCommand = new AsyncCommand(ContinueAsync, () => IsIdle && _pending is not null);
        DiscardCommand = new RelayCommand(Discard, () => IsIdle && HasPending);
        RestartCommand = new RelayCommand(() => _restart(), () => IsIdle && NeedsRestart);
        (_pending, _pendingProblem) = _store.Load();
        RaisePending();
    }

    /// <summary>Offered by the A/B tab: measurable, restorable, with at least two options. A restart is no longer a reason to leave one out.</summary>
    internal static bool Offered(Tweak t) => t.Measurable && t.Restorable && t.Options.Count >= 2;

    internal static void RestartWindows()
    {
        Log.Info("Restart requested by the user (A/B session waiting for its runs after).");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
            { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
    }

    public ICommand ContinueCommand { get; }
    public ICommand DiscardCommand { get; }
    public ICommand RestartCommand { get; }
    /// <summary>A saved session exists (usable or not): the panel that offers to continue or discard it shows.</summary>
    public bool HasPending => _pending is not null || _pendingProblem is not null;
    /// <summary>The saved session waits for Windows to restart (the option was applied in this Windows session).</summary>
    public bool NeedsRestart { get => _needsRestart; private set => Set(ref _needsRestart, value); }
    public string PendingText => _pendingProblem
        ?? (_pending is { } p ? Txt.AbPendingWaiting(_catalog.FirstOrDefault(t => t.Id == p.TweakId)?.Name ?? p.TweakId, p.OptionLabel, p.Before, p.AppliedUtc.ToLocalTime()) : "");

    void RaisePending()
    {
        NeedsRestart = _pending is { } p && p.WaitsForRestart(_store.BootUtc, DateTime.UtcNow, _store.BootId);
        Raise(nameof(HasPending)); Raise(nameof(PendingText));
        CommandManager.InvalidateRequerySuggested();
    }

    public IReadOnlyList<Choice<Tweak>> Tweaks { get; }
    public IReadOnlyList<Choice<string>> Sources { get; }
    public IReadOnlyList<Choice<int>> SecondsChoices { get; }
    public IReadOnlyList<Choice<int>> RunsChoices { get; }
    public IReadOnlyList<string> Programs { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<Choice<string>> Options => _tweak?.Value.Options.Select(o => new Choice<string>(o.Label, o.Key)).ToList() ?? new();

    public Choice<Tweak>? Tweak
    {
        get => _tweak;
        set { if (Set(ref _tweak, value)) { Raise(nameof(Options)); Option = Options.FirstOrDefault(); } }
    }
    public Choice<string>? Option { get => _option; set => Set(ref _option, value); }
    public Choice<string> Source { get => _source; set { if (Set(ref _source, value ?? _source)) { Raise(nameof(UsesProgram)); Raise(nameof(UsesSeconds)); } } }
    public string? Program { get => _program; set => Set(ref _program, value); }
    public Choice<int> Seconds { get => _seconds; set => Set(ref _seconds, value ?? _seconds); }
    public Choice<int> Runs { get => _runs; set => Set(ref _runs, value ?? _runs); }
    public bool UsesProgram => _source.Value == "frames";
    public bool UsesSeconds => _source.Value is not ("timer" or "wake");
    /// <summary>Wakes per processor in each A/B run of the thread wake source: a few seconds a run on a 16-thread CPU.</summary>
    internal const int AbWakes = 200;

    public ICommand StartCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand CopyCommand { get; }
    public bool IsIdle => _cts is null;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public string Evidence { get => _evidence; private set => Set(ref _evidence, value); }
    public ObservableCollection<AbRow> Rows { get; } = new();
    public bool HasResult => Rows.Count > 0;

    public void RefreshPrograms()
    {
        Programs = _svc.WindowedPrograms();
        Raise(nameof(Programs));
        if (_program is null || !Programs.Contains(_program)) Program = Programs.FirstOrDefault();
    }

    /// <summary>Why a measurement can't run now, or null.</summary>
    string? Problem(string source, string? program) => source switch
    {
        "frames" when _svc.FrameCaptureExe() is null => Txt.AbNoPresentMon,
        "frames" when string.IsNullOrEmpty(program) || !FrameCapture.ValidProgram(program) => Txt.AbNoProgram,
        "dpc" when !_isAdmin() => Txt.AbNeedsAdmin,
        "dpc" when _svc.TraceRunning => Txt.LatencyTraceBusy,
        _ => null,
    };

    static string Label(string source, string? program, int seconds) =>
        source switch { "frames" => Txt.AbLabelFrames(program!, seconds), "dpc" => Txt.AbLabelDpc(seconds), "wake" => Txt.AbLabelWake(AbWakes), _ => Txt.AbLabelTimer };

    void Busy(bool busy)
    {
        if (busy) _cts = new CancellationTokenSource();
        else { _cts?.Dispose(); _cts = null; }
        Raise(nameof(IsIdle)); Raise(nameof(HasResult));
        CommandManager.InvalidateRequerySuggested();
    }

    AbMeasure Measure(string source, string? program, int seconds) => source switch
    {
        "frames" => AbSession.Frames(ct => _svc.CaptureFramesAsync(program!, seconds, ct)),
        "dpc" => AbSession.Dpc(async ct =>
        {
            var trace = await Task.Run(_svc.StartTrace, ct);
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), ct); return trace.Report(); }
            finally { trace.Dispose(); }
        }),
        "wake" => AbSession.Wake(ct => _svc.RunWake(AbWakes, ct)),
        _ => AbSession.Timer(ct => _svc.RunTimer(0, 1000, ct)),
    };

    async Task StartAsync()
    {
        if (Problem(_source.Value, _program) is { } problem) { Show(problem, true); return; }
        var (tweak, option, optionLabel, source, program, seconds, runs) = (_tweak!.Value, _option!.Value, _option.Label, _source.Value, _program, _seconds.Value, _runs.Value);
        var label = Label(source, program, seconds);
        Rows.Clear(); Evidence = ""; _outcome = null;
        Busy(true);
        var changedNow = false; // this session changed the system (an earlier one may have, too: _applied)
        try
        {
            // before any run: an option already set, a tweak that can't change, or a declined confirmation would waste every run
            var (refused, before) = await _tweaks.CheckAsync(tweak, option);
            if (refused is not null) { Show(refused, true); return; }
            var measure = Measure(source, program, seconds);
            var progress = new Progress<string>(s => Show(Txt.AbProgress(s), false));
            var baseRuns = await AbSession.Collect("before", runs, measure, progress, _cts!.Token);
            Show(Txt.AbProgress("applying"), false);
            var (result, now) = await _tweaks.ApplyAsync(tweak, option);
            if (result != AbApplied.NotApplied) { _applied = tweak; changedNow = true; } // anything changed can be restored
            if (result != AbApplied.Applied) { Show(result == AbApplied.Changed ? Txt.AbNotConfirmed(now) : Txt.AbNotApplied, true); return; }
            if (tweak.RequiresReboot)
            {
                // the "after" runs would measure the old state until Windows restarts: the session waits on disk for them
                var pending = AbPending.Create(tweak.Id, option, optionLabel, before, source, program, seconds, runs, DateTime.UtcNow, baseRuns, _store.BootId);
                _store.Save(pending);
                (_pending, _pendingProblem) = (pending, null);
                RaisePending();
                Show(Txt.AbRestartToContinue(tweak.Name, optionLabel), false);
                Log.Info($"A/B {tweak.Id} {before} -> {option} ({label}, {runs} runs before): saved, waiting for a restart.");
                return;
            }
            var after = await AbSession.Collect("after", runs, measure, progress, _cts.Token);
            Finish(AbSession.Compare(tweak.Id, option, label, runs, baseRuns, after, DateTime.Now, before, optionLabel), tweak.Name);
        }
        catch (OperationCanceledException) { Show(changedNow ? Txt.AbCancelledApplied : Txt.AbCancelled, changedNow); }
        catch (Exception ex)
        {
            Log.Error("A/B failed", ex);
            Show(changedNow ? Txt.AbFailedApplied(ex.Message) : ex.Message, true);
        }
        finally
        {
            _tweaks.EndSession(); // a confirmation accepted for a session that ended without its apply is forgotten
            Busy(false);
        }
    }

    void Finish(AbOutcome outcome, string tweakName)
    {
        ShowOutcome(outcome, Txt.AbDone(tweakName, outcome.OptionLabel ?? outcome.Option));
        Log.Info($"A/B {outcome.TweakId} {outcome.Before} -> {outcome.Option} ({outcome.Source}, {outcome.Runs}+{outcome.Runs} runs): " + string.Join("; ", outcome.Results.Select(r =>
            $"{r.Metric.Key} {r.BaseMedian:0.###} -> {r.AfterMedian:0.###} ({r.ChangePercent:+0.0;-0.0} %, p {r.PValue:0.####}, {r.Verdict})")) + $"; evidence {outcome.Evidence}");
    }

    /// <summary>The "after" half of a saved session: only after a restart, and only when the tweak still reads as the option applied.</summary>
    async Task ContinueAsync()
    {
        var p = _pending!;
        if (p.WaitsForRestart(_store.BootUtc, DateTime.UtcNow, _store.BootId)) { RaisePending(); Show(Txt.AbPendingNotRestarted, true); return; }
        if (_catalog.FirstOrDefault(t => t.Id == p.TweakId) is not { } tweak) { Show(Txt.AbPendingUnknownTweak(p.TweakId), true); return; }
        if (Problem(p.Source, p.Program) is { } problem) { Show(problem, true); return; }
        Rows.Clear(); Evidence = ""; _outcome = null;
        Busy(true);
        try
        {
            var (isOption, now) = await _tweaks.ReadAsync(tweak, p.Option);
            _applied = tweak; // the session applied it before the restart: its previous state can be restored from here
            if (!isOption) { Show(Txt.AbPendingNotApplied(now), true); return; }
            var after = await AbSession.Collect("after", p.Runs, Measure(p.Source, p.Program, p.Seconds), new Progress<string>(s => Show(Txt.AbProgress(s), false)), _cts!.Token);
            var outcome = AbSession.Compare(p.TweakId, p.Option, Label(p.Source, p.Program, p.Seconds), p.Runs, p.BaseRunsByMetric(), after, DateTime.Now, p.Before, p.OptionLabel);
            _store.Delete();
            (_pending, _pendingProblem) = (null, null);
            RaisePending();
            Finish(outcome, tweak.Name);
        }
        catch (OperationCanceledException) { Show(Txt.AbPendingCancelled, false); } // the saved session stays: it can be continued again
        catch (Exception ex)
        {
            Log.Error("A/B (after the restart) failed", ex);
            Show(ex.Message, true);
        }
        finally { Busy(false); }
    }

    void Discard()
    {
        if (_pending is { } p && _catalog.FirstOrDefault(t => t.Id == p.TweakId) is { } tweak) _applied = tweak; // still restorable from here
        _store.Delete();
        (_pending, _pendingProblem) = (null, null);
        RaisePending();
        Show(Txt.AbDiscarded, false);
    }

    /// <summary>The result table, the evidence line and the status of a finished session (the ui-shot probe calls it with sample runs).</summary>
    void ShowOutcome(AbOutcome outcome, string status)
    {
        _outcome = outcome;
        Rows.Clear();
        foreach (var r in outcome.Results) Rows.Add(Row(r));
        Evidence = Txt.AbEvidence(outcome.Evidence);
        Show(status, false);
        Raise(nameof(HasResult));
    }

    static AbRow Row(AbResult r)
    {
        string N(double v) => double.IsNaN(v) ? "–" : v.ToString(v >= 100 ? "0.0" : "0.###", CultureInfo.CurrentCulture);
        var change = double.IsNaN(r.ChangePercent) ? "–" : string.Format(CultureInfo.CurrentCulture, "{0:+0.0;-0.0} % ({1:+0.0;-0.0} … {2:+0.0;-0.0})", r.ChangePercent, r.CiLowPercent, r.CiHighPercent);
        return new AbRow($"{r.Metric.Label} ({r.Metric.Unit})", $"{N(r.BaseMedian)} ± {N(r.BaseSpread)}", $"{N(r.AfterMedian)} ± {N(r.AfterSpread)}", change,
            Txt.AbVerdict(r.Verdict), r.Verdict == AbVerdict.Better, r.Verdict == AbVerdict.Worse);
    }

    async Task RestoreAsync()
    {
        var tweak = _applied!;
        try
        {
            var now = await _tweaks.RestoreAsync(tweak);
            _applied = null;
            if (_pending?.TweakId == tweak.Id) { _store.Delete(); (_pending, _pendingProblem) = (null, null); RaisePending(); }   // nothing left to measure after
            Show(tweak.RequiresReboot ? Txt.AbRestoredRestart(tweak.Name, now) : Txt.AbRestored(tweak.Name, now), false);
        }
        catch (Exception ex) { Show(ex.Message, true); }
        CommandManager.InvalidateRequerySuggested();
    }

    void Copy()
    {
        if (_outcome?.EvidenceJson() is not { } line) return;
        _copy(line);
        Toasts.Show(Txt.AbCopied, ToastKind.Info);
    }

    void Show(string text, bool error) { Status = text; IsError = error; }
}
