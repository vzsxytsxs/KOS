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

    public async Task<string> RestoreAsync(Tweak tweak)
    {
        _accepted = null; // what was accepted was the apply: a restore always asks its own question
        if (_vm?.Tweak != tweak) { _vm = _make(tweak, new Gate(this)); await _vm.RefreshAsync(); }
        await _vm.RestoreAsync(RestoreTarget.Previous);
        return _vm.CurrentLabel;
    }
}

public sealed record AbRow(string Metric, string Before, string After, string Change, string Verdict, bool IsBetter, bool IsWorse);

/// <summary>Latency › A/B: measure → apply → measure for one catalog tweak (<see cref="AbSession"/>), then keep or restore.</summary>
public sealed class AbViewModel : ObservableObject
{
    readonly ILatencyService _svc;
    readonly Func<bool> _isAdmin;
    readonly IAbTweaks _tweaks;
    readonly Action<string> _copy;
    Choice<Tweak>? _tweak;
    Choice<string>? _option;
    Choice<string> _source;
    string? _program;
    Choice<int> _seconds, _runs;
    CancellationTokenSource? _cts;
    AbOutcome? _outcome;
    Tweak? _applied;
    string _status = "", _evidence = "";
    bool _isError;

    public AbViewModel() : this(new RealLatencyService(), () => Elevation.IsAdmin, new RealAbTweaks(), KosCatalog.Tweaks, t => System.Windows.Clipboard.SetText(t)) { }

    /// <summary>The measurements, the tweak engine and the clipboard, given so that tests run without the system.</summary>
    internal AbViewModel(ILatencyService service, Func<bool> isAdmin, IAbTweaks tweaks, IEnumerable<Tweak> catalog, Action<string> copy)
    {
        _svc = service;
        _isAdmin = isAdmin;
        _tweaks = tweaks;
        _copy = copy;
        // a tweak that needs a restart can't be measured before and after in one session; one that can't be restored isn't tried
        Tweaks = catalog.Where(t => !t.RequiresReboot && t.Restorable && t.Options.Count >= 2)
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Select(t => new Choice<Tweak>(t.Name, t)).ToList();
        Sources = new[] { new Choice<string>(Txt.AbSourceTimer, "timer"), new Choice<string>(Txt.AbSourceFrames, "frames"), new Choice<string>(Txt.AbSourceDpc, "dpc") };
        SecondsChoices = new[] { 10, 30, 60 }.Select(s => new Choice<int>(Txt.AbSecondsChoice(s), s)).ToList();
        RunsChoices = new[] { 5, 8, 10, 15, 20 }.Select(n => new Choice<int>(n.ToString(CultureInfo.CurrentCulture), n)).ToList();
        _source = Sources[0];
        _seconds = SecondsChoices[1];
        _runs = RunsChoices[1];
        StartCommand = new AsyncCommand(StartAsync, () => IsIdle && _tweak is not null && _option is not null);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => !IsIdle);
        RestoreCommand = new AsyncCommand(RestoreAsync, () => IsIdle && _applied is not null);
        // nothing measured is no evidence: there is no line to copy
        CopyCommand = new RelayCommand(Copy, () => _outcome is { Evidence: not Core.Tweaks.Evidence.NotMeasured });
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
    public bool UsesSeconds => _source.Value != "timer";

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

    /// <summary>Why the chosen measurement can't run now, or null.</summary>
    string? Problem() => _source.Value switch
    {
        "frames" when _svc.FrameCaptureExe() is null => Txt.AbNoPresentMon,
        "frames" when string.IsNullOrEmpty(_program) || !FrameCapture.ValidProgram(_program) => Txt.AbNoProgram,
        "dpc" when !_isAdmin() => Txt.AbNeedsAdmin,
        "dpc" when _svc.TraceRunning => Txt.LatencyTraceBusy,
        _ => null,
    };

    AbMeasure Measure(string source, string? program, int seconds) => source switch
    {
        "frames" => AbSession.Frames(ct => _svc.CaptureFramesAsync(program!, seconds, ct)),
        "dpc" => AbSession.Dpc(async ct =>
        {
            var trace = await Task.Run(_svc.StartTrace, ct);
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), ct); return trace.Report(); }
            finally { trace.Dispose(); }
        }),
        _ => AbSession.Timer(ct => _svc.RunTimer(0, 1000, ct)),
    };

    async Task StartAsync()
    {
        if (Problem() is { } problem) { Show(problem, true); return; }
        var (tweak, option, optionLabel, source, program, seconds, runs) = (_tweak!.Value, _option!.Value, _option.Label, _source.Value, _program, _seconds.Value, _runs.Value);
        var label = source switch { "frames" => Txt.AbLabelFrames(program!, seconds), "dpc" => Txt.AbLabelDpc(seconds), _ => Txt.AbLabelTimer };
        _cts = new CancellationTokenSource();
        Rows.Clear(); Evidence = ""; _outcome = null;
        Raise(nameof(IsIdle)); Raise(nameof(HasResult));
        CommandManager.InvalidateRequerySuggested();
        var result = AbApplied.NotApplied;
        var now = "";
        var changedNow = false; // this session changed the system (an earlier one may have, too: _applied)
        try
        {
            // before any run: an option already set, a tweak that can't change, or a declined confirmation would waste every run
            var (refused, before) = await _tweaks.CheckAsync(tweak, option);
            if (refused is not null) { Show(refused, true); return; }
            var outcome = await AbSession.RunAsync(tweak.Id, option, label, runs, Measure(source, program, seconds), async () =>
            {
                (result, now) = await _tweaks.ApplyAsync(tweak, option);
                if (result != AbApplied.NotApplied) { _applied = tweak; changedNow = true; } // anything changed can be restored
                return result == AbApplied.Applied;
            }, new Progress<string>(s => Show(Txt.AbProgress(s), false)), _cts.Token, before: before, optionLabel: optionLabel);
            if (outcome is null) { Show(result == AbApplied.Changed ? Txt.AbNotConfirmed(now) : Txt.AbNotApplied, true); return; }
            ShowOutcome(outcome, Txt.AbDone(tweak.Name, optionLabel));
            Log.Info($"A/B {tweak.Id} {before} -> {option} ({label}, {runs}+{runs} runs): " + string.Join("; ", outcome.Results.Select(r =>
                $"{r.Metric.Key} {r.BaseMedian:0.###} -> {r.AfterMedian:0.###} ({r.ChangePercent:+0.0;-0.0} %, p {r.PValue:0.####}, {r.Verdict})")) + $"; evidence {outcome.Evidence}");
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
            _cts.Dispose(); _cts = null;
            Raise(nameof(IsIdle)); Raise(nameof(HasResult));
            CommandManager.InvalidateRequerySuggested();
        }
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
            Show(Txt.AbRestored(tweak.Name, now), false);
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
