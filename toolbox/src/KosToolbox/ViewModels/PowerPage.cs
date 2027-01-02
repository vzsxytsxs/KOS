using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Power;
using KosToolbox.Core.Text;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

public sealed record PlanItem(Guid Id, string Name, bool IsActive)
{
    public string Display => IsActive ? Txt.PlanActive(Name) : Name;
    public override string ToString() => Display;
}

/// <summary>Values of the same setting in another plan (comparison mode).</summary>
public sealed record PlanValue(string Plan, uint? Ac, uint? Dc);

public sealed record PowerCompareLine(string Text, bool Differs);

/// <summary>A setting of the selected plan, with separate pending values for AC and DC.</summary>
public sealed class PowerSettingViewModel : ObservableObject
{
    readonly PowerPageViewModel _page;
    uint? _pendingAc, _pendingDc;
    string _text = "";
    string? _error;
    bool _isOpen;
    IReadOnlyList<PlanValue>? _others;

    public PowerSettingViewModel(PowerPageViewModel page, PowerSettingInfo info)
    {
        _page = page;
        Info = info;
        _text = Value?.ToString(CultureInfo.InvariantCulture) ?? "";
        CustomValueCommand = new RelayCommand(() => _page.CustomValue(this), () => !_page.IsBusy && IsChoice);
        DiscardCommand = new RelayCommand(() => { Discard(); _page.UpdatePending(); }, () => !_page.IsBusy && (IsModified || HasError));
        RemoveValueCommand = new AsyncCommand(() => _page.RemoveValueAsync(this), () => !_page.IsBusy && IsStoredHere && !IsModifiedHere);
        ToggleHiddenCommand = new AsyncCommand(() => _page.ToggleHiddenAsync(this), () => !_page.IsBusy);
    }

    public PowerSettingInfo Info { get; private set; }
    public ICommand CustomValueCommand { get; }
    public ICommand DiscardCommand { get; }
    public ICommand RemoveValueCommand { get; }
    public ICommand ToggleHiddenCommand { get; }
    public bool IsHidden => Info.Hidden;
    public string HiddenMenuText => Info.Hidden ? Txt.PowerShowInWindows : Txt.PowerHideInWindows;
    /// <summary>The plan stores its own value in the displayed mode (otherwise the plan's own default applies).</summary>
    public bool IsStoredHere => _page.IsAc ? Info.StoredAc : Info.StoredDc;
    public bool IsDefaultHere => !IsStoredHere && Current is not null;

    /// <summary>Re-read of a setting after an operation, keeping the pending edits.</summary>
    public void Update(PowerSettingInfo info)
    {
        Info = info;
        Refresh();
        Raise(string.Empty);
    }

    /// <summary>Values in the other plans; null when comparison is off.</summary>
    public IReadOnlyList<PlanValue>? Others
    {
        get => _others;
        set { _others = value; RaiseComparison(); }
    }

    /// <summary>Compares the saved value (not the pending one), so the filter does not hide the row while editing.</summary>
    public bool Differs => _others?.Any(o => (_page.IsAc ? o.Ac : o.Dc) != Current) == true;
    public IReadOnlyList<PowerCompareLine> Comparison => _others?.Select(o =>
    {
        var v = _page.IsAc ? o.Ac : o.Dc;
        return new PowerCompareLine(Txt.PowerCompareLine(o.Plan, Format(v)), v != Current);
    }).ToList() ?? (IReadOnlyList<PowerCompareLine>)Array.Empty<PowerCompareLine>();

    void RaiseComparison()
    {
        Raise(nameof(Others));
        Raise(nameof(Differs));
        Raise(nameof(Comparison));
    }
    public string Name => Info.Name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public string Description => Info.Description;
    public bool HasDescription => Info.Description.Length > 0;
    public bool IsChoice => Info.Kind == PowerValueKind.Choice && Current is not null;
    public bool IsRange => Info.Kind == PowerValueKind.Range && Current is not null;
    public bool IsReadOnly => !IsChoice && !IsRange;
    /// <summary>The row opened (a click on its line): the description, the allowed range, the other plans' values and the commands.</summary>
    public bool IsOpen { get => _isOpen; set => Set(ref _isOpen, value); }
    /// <summary>What the closed row says after the name: a wrong entry, or why the value can't be changed.</summary>
    public string? Line => _error ?? ReadOnlyNote;
    public string? ReadOnlyNote => IsReadOnly ? ReadOnlyReason : null;
    public IReadOnlyList<PowerChoice> Choices => Info.Choices;
    public string RangeHint => Txt.PowerRangeHint(Info.Min, Info.Max, Info.Increment, Info.Units);
    public string Units => Info.Units;
    public string Technical => $"{Info.Subgroup:D} / {Info.Setting:D}";

    uint? Current => _page.IsAc ? Info.Ac : Info.Dc;
    uint? Pending => _page.IsAc ? _pendingAc : _pendingDc;
    uint? Value => Pending ?? Current;

    public bool IsModified => _pendingAc is not null || _pendingDc is not null;
    /// <summary>Changed in the displayed mode (AC or DC).</summary>
    public bool IsModifiedHere => Pending is not null;
    public string? Error { get => _error; private set { if (Set(ref _error, value)) { Raise(nameof(HasError)); Raise(nameof(Line)); } } }
    public bool HasError => _error is not null;

    public PowerChoice? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Value == Value);
        set { if (value is not null) SetPending(value.Value); }
    }

    /// <summary>Current value that is not among the allowed ones (the list selects no item).</summary>
    public string ChoicePlaceholder => Value is { } v ? Txt.PowerValueNotListed(v) : Txt.ReadError;

    public string Text
    {
        get => _text;
        set
        {
            _text = value ?? "";
            if (!PowerPlans.TryParseValue(_text, out var v)) Error = Txt.PowerEnterNumber;
            else if (PowerPlans.Validate(Info, v) is { } problem) Error = problem;
            else { Error = null; SetPending(v); }
            _page.UpdatePending();
        }
    }

    /// <summary>Read-only value: option label, number with unit, or the read error.</summary>
    public string ReadOnlyText => Current is null ? Txt.ReadErrorWith(Info.ReadError ?? Txt.Unknown) : Format(Current);
    public string? ReadOnlyReason => Current is null ? null : Info.ReadOnlyReason ?? (Info.Kind == PowerValueKind.ReadOnly ? Txt.PowerNoMetadata : null);

    /// <summary>Option label, or number with unit; "—" when the read failed.</summary>
    string Format(uint? value) => value is not { } v ? "—"
        : Choices.FirstOrDefault(c => c.Value == v)?.Label ?? (Info.Units.Length > 0 ? $"{v} {Info.Units}" : v.ToString(CultureInfo.InvariantCulture));

    public uint? ShownValue => Value;

    /// <summary>Value typed in the ⋯ menu (may fall outside the list).</summary>
    public void SetCustom(uint v) => SetPending(v);

    void SetPending(uint v)
    {
        var pending = v == Current ? (uint?)null : v;
        if (_page.IsAc) _pendingAc = pending; else _pendingDc = pending;
        Raise(nameof(SelectedChoice));
        Raise(nameof(ChoicePlaceholder));
        Raise(nameof(IsModifiedHere));
        Raise(nameof(IsModified));
        _page.UpdatePending();
    }

    /// <summary>Switches between AC and DC: the text and the list show the other mode's value.</summary>
    public void Refresh()
    {
        _text = Value?.ToString(CultureInfo.InvariantCulture) ?? "";
        _error = null;
        foreach (var p in new[] { nameof(Text), nameof(Error), nameof(HasError), nameof(SelectedChoice), nameof(ChoicePlaceholder),
                     nameof(IsModifiedHere), nameof(IsModified), nameof(ReadOnlyText), nameof(IsChoice), nameof(IsRange), nameof(IsReadOnly),
                     nameof(IsStoredHere), nameof(IsDefaultHere), nameof(Line), nameof(ReadOnlyNote) })
            Raise(p);
        RaiseComparison();
    }

    public void Discard()
    {
        _pendingAc = _pendingDc = null;
        Refresh();
    }

    public IEnumerable<PowerWrite> Writes(Guid scheme)
    {
        if (_pendingAc is { } ac) yield return new PowerWrite { Scheme = scheme, Subgroup = Info.Subgroup, Setting = Info.Setting, Ac = true, Value = ac, Custom = IsCustom(ac) };
        if (_pendingDc is { } dc) yield return new PowerWrite { Scheme = scheme, Subgroup = Info.Subgroup, Setting = Info.Setting, Ac = false, Value = dc, Custom = IsCustom(dc) };
    }

    bool IsCustom(uint v) => Info.Kind == PowerValueKind.Choice && Choices.All(c => c.Value != v);

    public bool Matches(string q) => MainViewModel.Matches(Name, q) || MainViewModel.Matches(Description, q) || Technical.Contains(q, StringComparison.OrdinalIgnoreCase);
}

public sealed class PowerGroupViewModel(string name, bool hidden, IReadOnlyList<PowerSettingViewModel> settings) : ObservableObject
{
    bool _expanded;
    IReadOnlyList<PowerSettingViewModel> _visible = settings;

    public string Name { get; } = name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public bool Hidden { get; } = hidden;
    public IReadOnlyList<PowerSettingViewModel> Settings { get; } = settings;
    public IReadOnlyList<PowerSettingViewModel> Visible { get => _visible; set { if (Set(ref _visible, value)) Changed(); } }
    public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }
    /// <summary>On the right of the group's header: how many of its settings wait to be saved (the bar's own words), or how many it shows.</summary>
    public string CountText => Settings.Count(s => s.IsModified) is > 0 and var n ? Txt.PowerPending(n) : Txt.SettingsCount(_visible.Count);
    internal void Changed() => Raise(nameof(CountText));
}

/// <summary>One of the KOS power plans on the Power page: whether it is for this PC and installed, and what differs from how KOS makes it.</summary>
public sealed class KosPlanRow : ObservableObject
{
    readonly PowerPageViewModel _page;
    bool _isOpen, _recommended, _installed, _active, _otherPc, _previous;
    IReadOnlyList<string> _differences = Array.Empty<string>();
    string? _skipped, _error;

    internal KosPlanRow(PowerPageViewModel page, KosPowerPlan plan)
    {
        _page = page;
        Plan = plan;
        UseCommand = new AsyncCommand(() => _page.UseKosAsync(this), () => !_page.IsBusy && !IsActive);
        ResetCommand = new AsyncCommand(() => _page.ResetKosAsync(this), () => !_page.IsBusy && IsInstalled);
    }

    public KosPowerPlan Plan { get; }
    public string Name => Plan.Name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public ICommand UseCommand { get; }
    public ICommand ResetCommand { get; }
    public bool IsRecommended => _recommended;
    public bool IsInstalled => _installed;
    public bool IsActive => _active;
    public string Line => Plan.Why;
    public string UseText => _active ? Txt.Active : Txt.KosPlanUse;
    public IReadOnlyList<string> Differences => _differences;
    public string DifferencesText => _error ?? (!_installed ? Txt.KosPlanNotInstalled : _differences.Count == 0 ? Txt.KosPlanNoDifferences : Txt.KosPlanDifferences(_differences.Count));
    public string? Skipped => _skipped;
    /// <summary>What to know before using it: made for another processor, never tried on a real one, the X3D's cores, the older KOS plan that stays.</summary>
    public string Notes => string.Join("\n", new[]
    {
        _otherPc ? Txt.KosPlanOtherPc : null,
        Plan.Id == "intel" ? null : Txt.KosPlanNotTried,
        Plan.Id == "ryzen-x3d" ? Txt.KosPlanX3D : null,
        _recommended && _previous ? Txt.KosPlanPrevious : null,
    }.Where(s => s is not null));
    public bool IsOpen { get => _isOpen; set { if (Set(ref _isOpen, value) && value) MainViewModel.Fire(_page.LoadKosAsync(this)); } }

    internal void Update(KosPowerPlan? recommended, IReadOnlyList<PowerPlan> installed)
    {
        _recommended = recommended?.Id == Plan.Id;
        _otherPc = !_recommended;
        _installed = installed.Any(p => p.Id == Plan.Scheme);
        _active = installed.Any(p => p.Id == Plan.Scheme && p.IsActive);
        _previous = installed.Any(p => p.Id == KosPowerPlans.Previous);
        Raise(string.Empty);
    }

    /// <param name="error">Why the comparison couldn't be made.</param>
    internal void Show(IReadOnlyList<string> differences, IReadOnlyList<KosPlanSetting> skipped, string? error = null)
    {
        _error = error;
        _differences = differences;
        _skipped = skipped.Count == 0 ? null : Txt.KosPlanSkipped(string.Join(", ", skipped.Select(s => s.Name)));
        Raise(string.Empty);
    }
}

/// <summary>
/// Power page: KOS profiles (catalog) and the editor of the selected plan. The edited plan is
/// separate from the active plan. Changes stay pending until Apply and are confirmed by re-reading the plan.
/// </summary>
public sealed class PowerPageViewModel : PageViewModel
{
    PlanItem? _plan;
    bool _ac = true, _advanced, _busy, _isError, _compare, _onlyDifferent;
    string _search = "", _planDescription = "";
    string? _message, _loadError;
    int _pendingCount;
    IReadOnlyList<PowerGroupViewModel> _groups = Array.Empty<PowerGroupViewModel>();
    IReadOnlyList<PowerGroupViewModel> _visibleGroups = Array.Empty<PowerGroupViewModel>();
    readonly IPowerService _svc;
    readonly NamePrompt _prompt;
    readonly Action<Action> _post;
    readonly PendingBar _bar;
    CountChip _filter;

    public PowerPageViewModel(IEnumerable<ICatalogItem> profiles) : this(profiles, new RealPowerService(), Dialog.Prompt,
        a => System.Windows.Application.Current.Dispatcher.BeginInvoke(a)) { }

    /// <summary>What the page uses besides the catalog, given so that tests run it without Windows' power plans, dialogs or a WPF application.</summary>
    internal PowerPageViewModel(IEnumerable<ICatalogItem> profiles, IPowerService service, NamePrompt prompt, Action<Action> post)
        : base("power", Txt.PagePower, "", Txt.PagePowerSubtitle)
    {
        _svc = service;
        _prompt = prompt;
        _post = post;
        Profiles = profiles.GroupBy(i => i.Group ?? "").Select(g => new GroupViewModel(g.Key, g.ToList())).ToList();
        Modes = new[] { new OptionItem("ac", Txt.PowerAc) { IsSelected = true }, new OptionItem("dc", Txt.PowerDc) };
        SelectModeCommand = new RelayCommand(p => IsAc = (string)p! == "ac");
        ActivateCommand = new AsyncCommand(() => ActivateAsync(_plan!), () => !_busy && _plan is { IsActive: false });
        ApplyCommand = new AsyncCommand(() => ApplyAsync(), () => !_busy && _pendingCount > 0 && !AllSettings.Any(s => s.HasError));
        DiscardCommand = new RelayCommand(Discard, () => !_busy && _pendingCount > 0);
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        SaveCopyCommand = new AsyncCommand(SaveCopyAsync, () => !_busy && _plan is not null);
        RenameCommand = new AsyncCommand(RenameAsync, () => !_busy && _plan is not null);
        DeletePlanCommand = new AsyncCommand(DeleteAsync, () => !_busy && _plan is not null);
        ImportCommand = new AsyncCommand(ImportAsync, () => !_busy);
        ExportCommand = new AsyncCommand(ExportAsync, () => !_busy && _plan is not null);
        RestoreDefaultsCommand = new AsyncCommand(RestoreDefaultsAsync, () => !_busy);
        KosPlans = KosPowerPlans.All.Select(p => new KosPlanRow(this, p)).ToList();
        Filters = [new("all", Txt.PowerFilterAll), new("changed", Txt.PowerFilterChanged)];
        _filter = Filters[0];
        // The bar's Apply is always there: the page's own guard (busy, a wrong entry) runs inside it, and a wrong entry says why.
        _bar = UsePending(() =>
        {
            if (ApplyCommand.CanExecute(null)) return ApplyAsync();
            if (AllSettings.Any(s => s.HasError)) Toasts.Show(Txt.FixValueFirst, ToastKind.Warning);
            return Task.CompletedTask;
        }, () => { if (!_busy) Discard(); }, Txt.PowerPending);
    }

    public override bool ScrollsItself => true;
    public IReadOnlyList<GroupViewModel> Profiles { get; }
    public IReadOnlyList<KosPlanRow> KosPlans { get; }
    string? _kosWarning;
    /// <summary>The active KOS plan was made for another type of processor (the processor or its BIOS settings changed).</summary>
    public string? KosWarning { get => _kosWarning; private set => Set(ref _kosWarning, value); }
    public IReadOnlyList<OptionItem> Modes { get; }
    public ObservableCollection<PlanItem> Plans { get; } = new();
    public ICommand SelectModeCommand { get; }
    public ICommand ActivateCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand DiscardCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand SaveCopyCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand DeletePlanCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand RestoreDefaultsCommand { get; }

    IEnumerable<PowerSettingViewModel> AllSettings => _groups.SelectMany(g => g.Settings);
    public IReadOnlyList<PowerGroupViewModel> Groups { get => _visibleGroups; private set { Set(ref _visibleGroups, value); Raise(nameof(NoMatches)); } }
    public bool NoMatches => _groups.Count > 0 && _visibleGroups.Count == 0;
    public string? LoadError { get => _loadError; private set { Set(ref _loadError, value); Raise(nameof(HasLoadError)); } }
    public bool HasLoadError => _loadError is not null;
    public string? Message { get => _message; private set => Set(ref _message, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); } }
    public int PendingCount { get => _pendingCount; private set { if (Set(ref _pendingCount, value)) Raise(nameof(PendingText)); Filters[1].Count = value; } }
    public string PendingText => Txt.PowerPending(_pendingCount);
    /// <summary>All (what the switches beside it leave) and Changed (every setting with an unsaved change, in either power source).</summary>
    public IReadOnlyList<CountChip> Filters { get; }
    // The chip list tries to clear the selection when its items change: a null is not a filter.
    public CountChip SelectedFilter { get => _filter; set { if (value is not null && Set(ref _filter, value)) { Refilter(); Raise(nameof(ShowProfiles)); } } }
    /// <summary>The KOS profiles apply at once: they are never "changed and not saved", so Changed leaves the plan's settings alone.</summary>
    public bool ShowProfiles => _filter.Key == "all";
    public string PlanStatus => _plan is null ? "" : _plan.IsActive ? Txt.PlanIsActive : Txt.PlanNotActive;
    public string PlanDescription { get => _planDescription; private set => Set(ref _planDescription, value); }
    string ModeName => _ac ? Txt.PowerAc : Txt.PowerDc;

    public bool IsAc
    {
        get => _ac;
        set
        {
            if (!Set(ref _ac, value)) return;
            foreach (var m in Modes) m.IsSelected = (m.Key == "ac") == value;
            foreach (var s in AllSettings) s.Refresh();
            if (_compare && _onlyDifferent) Refilter();
        }
    }

    public bool ShowAdvanced { get => _advanced; set { if (Set(ref _advanced, value)) Refilter(); } }

    /// <summary>Shows, on each row, the value of the same setting in the other plans (read-only).</summary>
    public bool Compare
    {
        get => _compare;
        set { if (Set(ref _compare, value)) MainViewModel.Fire(LoadCompareAsync()); }
    }

    public bool OnlyDifferent { get => _onlyDifferent; set { if (Set(ref _onlyDifferent, value)) Refilter(); } }
    public string SearchText { get => _search; set { if (Set(ref _search, value ?? "")) Refilter(); } }

    public PlanItem? SelectedPlan
    {
        get => _plan;
        set
        {
            if (value is null || value.Id == _plan?.Id) return;
            // During a write the switch is refused, so the same edits are not applied twice.
            if (_busy) { _post(() => Raise(nameof(SelectedPlan))); return; }
            if (_pendingCount > 0)
            {
                // As on the other pages: switching discards unapplied edits and warns.
                Toasts.Show(Txt.PendingDiscarded(_pendingCount), ToastKind.Info);
                Discard();
            }
            Select(value);
            MainViewModel.Fire(LoadPlanAsync());
        }
    }

    void Select(PlanItem plan)
    {
        _plan = plan;
        Raise(nameof(SelectedPlan));
        Raise(nameof(PlanStatus));
        CommandManager.InvalidateRequerySuggested();
    }

    public override async Task RefreshAsync()
    {
        foreach (var item in Profiles.SelectMany(g => g.Items)) await item.RefreshAsync();
        await LoadPlansAsync();
        // Pending edits are not discarded when returning to the page.
        if (_pendingCount == 0) await LoadPlanAsync();
    }

    async Task LoadPlansAsync()
    {
        try
        {
            var (plans, recommended) = await Task.Run(() => (_svc.List(), _svc.KosRecommended()));
            foreach (var row in KosPlans) row.Update(recommended, plans);
            KosWarning = KosPlans.FirstOrDefault(r => r.IsActive) is { IsRecommended: false } other ? Txt.KosPlanWrongPc(other.Name, recommended?.Name) : null;
            foreach (var row in KosPlans.Where(r => r.IsOpen)) await LoadKosAsync(row);
            var keep = _plan?.Id;
            Plans.Clear();
            foreach (var p in plans) Plans.Add(new PlanItem(p.Id, p.Name, p.IsActive));
            var kept = Plans.FirstOrDefault(p => p.Id == keep);
            // The edited plan disappeared (removed or changed outside the toolbox): the edits must not go to another plan.
            if (kept is null && _pendingCount > 0) Discard();
            var selected = kept ?? Plans.FirstOrDefault(p => p.IsActive) ?? Plans.FirstOrDefault();
            if (selected is not null) Select(selected);
            LoadError = null;
        }
        catch (Exception ex)
        {
            Log.Error("Reading the power plans failed", ex);
            LoadError = Txt.PowerPlansFailed(ex.Message);
        }
    }

    async Task LoadPlanAsync()
    {
        if (_plan is not { } plan) return;
        try
        {
            var subgroups = await Task.Run(() => _svc.Read(plan.Id));
            var description = await Task.Run(() => _svc.Description(plan.Id));
            if (_plan?.Id != plan.Id) return;
            PlanDescription = description;
            var expanded = _groups.Where(g => g.IsExpanded).Select(g => g.Name).ToHashSet();
            _groups = subgroups.Select(sg => new PowerGroupViewModel(sg.Name, sg.Hidden,
                sg.Settings.Select(s => new PowerSettingViewModel(this, s)).ToList()) { IsExpanded = expanded.Contains(sg.Name) }).ToList();
            Refilter();
            UpdatePending();
            LoadError = null;
            if (_compare) await LoadCompareAsync();
        }
        catch (Exception ex)
        {
            Log.Error($"Reading power plan {plan.Id} failed", ex);
            LoadError = Txt.PowerPlanReadFailed(plan.Name, ex.Message);
        }
    }

    void Refilter()
    {
        var q = _search.Trim();
        var changed = _filter.Key == "changed";
        // All: what the three switches leave. Changed: every setting Apply would write, hidden ones included.
        bool InAll(PowerGroupViewModel g, PowerSettingViewModel s) =>
            (_advanced || !(g.Hidden || s.Info.Hidden)) && (!_compare || !_onlyDifferent || s.Differs);
        var list = new List<PowerGroupViewModel>();
        foreach (var g in _groups)
        {
            var visible = g.Settings.Where(s => (changed ? s.IsModified : InAll(g, s)) && (q.Length == 0 || s.Matches(q))).ToList();
            g.Visible = visible;
            if (visible.Count == 0) continue;
            if (q.Length > 0 || changed) g.IsExpanded = true;
            list.Add(g);
        }
        Groups = list;
        Filters[0].Count = _groups.Sum(g => g.Settings.Count(s => InAll(g, s)));
    }

    /// <summary>The counts follow each edit; the rows shown change only with a filter, the search or the plan (a row put back to its
    /// saved value stays under Changed while it is being edited).</summary>
    internal void UpdatePending()
    {
        PendingCount = AllSettings.Count(s => s.IsModified);
        // A wrong entry waits too, even alone: the bar is the only place that discards it.
        _bar.Count = AllSettings.Count(s => s.IsModified || s.HasError);
        foreach (var g in _groups) g.Changed();
        CommandManager.InvalidateRequerySuggested();
    }

    void Discard()
    {
        foreach (var s in AllSettings) s.Discard();
        UpdatePending();
        Message = null;
    }

    async Task ActivateAsync(PlanItem plan)
    {
        IsBusy = true;
        IsError = false;
        try
        {
            await Task.Run(() => _svc.Activate(plan.Id));
            var active = await Task.Run(_svc.ActiveScheme);
            Log.Info($"Power plan activated: {plan.Name} ({plan.Id})");
            IsError = active != plan.Id;
            Message = IsError ? Txt.PlanNotConfirmed : Txt.PlanActivated(plan.Name);
        }
        catch (Exception ex)
        {
            Log.Error("Activating the power plan failed", ex);
            Message = ex.Message;
            IsError = true;
        }
        finally { IsBusy = false; }
        await LoadPlansAsync();
    }

    /// <summary>Writes the edits, re-reads the plan and compares each written value with the one read.</summary>
    async Task<bool> ApplyAsync()
    {
        if (_busy || _plan is not { } plan) return false;
        var writes = AllSettings.SelectMany(s => s.Writes(plan.Id)).ToList();
        if (writes.Count == 0) return true;
        IsBusy = true;
        IsError = false;
        Message = Txt.Applying;
        try
        {
            await _svc.WriteAsync(writes);
            var failed = await Task.Run(() => writes.Where(w =>
            {
                try { return _svc.ReadValue(w.Scheme, w.Subgroup, w.Setting, w.Ac) != w.Value; }
                catch { return true; }
            }).ToList());
            IsError = failed.Count > 0;
            Message = IsError ? Txt.PowerNotConfirmed(failed.Count, writes.Count) : Txt.PowerSaved(writes.Count);
            await LoadPlanAsync(); // the screen shows what Windows has now, not what was requested
            return !IsError;
        }
        catch (ElevationCancelledException ex)
        {
            Message = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Saving power settings failed", ex);
            Message = ex.Message;
            IsError = true;
            return false;
        }
        finally { IsBusy = false; }
    }

    // ---------- KOS plans ----------

    /// <summary>Makes the plan when it isn't installed (an installed one may have been edited: kept as it is), then activates it.</summary>
    internal async Task UseKosAsync(KosPlanRow row)
    {
        if (BlockedByPending()) return;
        var plan = row.Plan;
        if (row.IsInstalled || await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.CreateKos, Scheme = plan.Scheme }, Txt.PlanCopied(plan.Name)))
        {
            await ActivateAsync(new PlanItem(plan.Scheme, plan.Name, false));
            if (!IsError && plan.Id == "ryzen-x3d") Message += " " + Txt.KosPlanX3D;
            await ReloadAsync(plan.Scheme);
        }
        else await ReloadAsync();
    }

    internal async Task ResetKosAsync(KosPlanRow row)
    {
        if (BlockedByPending()) return;
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.ResetKos, Scheme = row.Plan.Scheme }, Txt.KosPlanReset(row.Name));
        await ReloadAsync();
    }

    internal async Task LoadKosAsync(KosPlanRow row)
    {
        try
        {
            var (lines, skipped) = await Task.Run(() => (row.IsInstalled ? _svc.KosDifferences(row.Plan).Select(Describe).ToList() : new List<string>(), _svc.KosSkipped(row.Plan)));
            row.Show(lines, skipped);
        }
        catch (Exception ex)
        {
            Log.Error($"Comparing {row.Name} failed", ex);
            row.Show([], [], ex.Message);
        }

        string Describe(KosPlanDifference d)
        {
            var info = _svc.ReadSetting(row.Plan.Scheme, d.Subgroup, d.Setting);
            string Value(uint v) => info.Choices.FirstOrDefault(c => c.Value == v)?.Label ?? (info.Units.Length > 0 ? $"{v} {info.Units}" : $"{v}");
            return Txt.KosPlanDifference(info.Name, d.Ac ? Txt.PowerAc : Txt.PowerDc, Value(d.Now), Value(d.Original));
        }
    }

    // ---------- Comparison ----------

    async Task LoadCompareAsync()
    {
        var rows = AllSettings.ToList();
        if (!_compare || _plan is not { } plan)
        {
            foreach (var s in rows) s.Others = null;
            Refilter();
            return;
        }
        var others = Plans.Where(p => p.Id != plan.Id).ToList();
        var keys = rows.Select(s => (s.Info.Subgroup, s.Info.Setting)).ToList();
        var values = await Task.Run(() => keys.Select(k => (IReadOnlyList<PlanValue>)others.Select(p => new PlanValue(p.Name,
            _svc.TryReadValue(p.Id, k.Subgroup, k.Setting, true), _svc.TryReadValue(p.Id, k.Subgroup, k.Setting, false))).ToList()).ToList());
        if (!_compare || _plan?.Id != plan.Id) return;
        for (var i = 0; i < rows.Count; i++) rows[i].Others = values[i];
        Refilter();
    }

    // ---------- Manage plans ----------

    /// <summary>Plan operations reload the page: pending edits must be applied or discarded first.</summary>
    bool BlockedByPending()
    {
        if (_pendingCount == 0) return false;
        Toasts.Show(Txt.PowerPendingFirst, ToastKind.Warning);
        return true;
    }

    /// <summary>Runs the operation (UAC if needed), re-reads Windows to confirm and shows the result.</summary>
    async Task<bool> RunOpAsync(PowerPlanOp op, string done)
    {
        IsBusy = true;
        IsError = false;
        Message = Txt.Applying;
        var started = DateTime.UtcNow;
        try
        {
            await _svc.RunAsync(op);
            var ok = await Task.Run(() => _svc.Verify(op, started));
            IsError = !ok;
            Message = ok ? done : Txt.PowerOpNotConfirmed;
            return ok;
        }
        catch (ElevationCancelledException ex)
        {
            Message = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            Log.Error($"Power plan operation {op.Op} failed", ex);
            Message = ex.Message;
            IsError = true;
            return false;
        }
        finally { IsBusy = false; }
    }

    /// <summary>Re-reads the plan list (even after a partial failure) and opens the requested plan, if it exists.</summary>
    async Task ReloadAsync(Guid? select = null)
    {
        await LoadPlansAsync();
        if (select is { } id && Plans.FirstOrDefault(p => p.Id == id) is { } item) Select(item);
        await LoadPlanAsync();
    }

    async Task SaveCopyAsync()
    {
        if (BlockedByPending() || _plan is not { } plan) return;
        var (ok, name, _) = _prompt(Txt.PlanSaveCopy, Txt.SaveCopyPrompt, Txt.CopyName(plan.Name), PowerPlans.NameProblem, null);
        if (!ok || PowerPlans.NameProblem(name) is not null) return;
        var id = Guid.NewGuid();
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.Duplicate, Scheme = plan.Id, NewScheme = id, Name = name }, Txt.PlanCopied(name));
        await ReloadAsync(id);
    }

    async Task RenameAsync()
    {
        if (BlockedByPending() || _plan is not { } plan) return;
        var (ok, name, _) = _prompt(Txt.RenamePlanTitle, Txt.RenamePlanPrompt, plan.Name, PowerPlans.NameProblem, null);
        if (!ok || PowerPlans.NameProblem(name) is not null) return;
        var (okDescription, description, _) = _prompt(Txt.PlanDescriptionTitle, Txt.PlanDescriptionPrompt, _planDescription, PowerPlans.DescriptionProblem, null);
        if (!okDescription || PowerPlans.DescriptionProblem(description) is not null) return;
        // Only what changed is rewritten: in Windows plans the original text is translated (MUI).
        var newName = name == plan.Name ? null : name;
        var newDescription = description == _planDescription ? null : description;
        if (newName is null && newDescription is null) return;
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.Rename, Scheme = plan.Id, Name = newName, Description = newDescription },
            newName is null ? Txt.PlanDescriptionChanged(plan.Name) : Txt.PlanRenamed(newName));
        await ReloadAsync();
    }

    async Task DeleteAsync()
    {
        if (BlockedByPending() || _plan is not { } plan) return;
        if (plan.IsActive) { Toasts.Show(Txt.PowerDeleteActive, ToastKind.Warning); return; }
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.Delete, Scheme = plan.Id }, Txt.PlanDeleted(plan.Name));
        await ReloadAsync();
    }

    async Task ImportAsync()
    {
        if (BlockedByPending()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Txt.ImportPlanTitle, Filter = Txt.PowFilter, CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        if (PowerPlans.PowFileProblem(dialog.FileName, mustExist: true) is { } problem) { IsError = true; Message = problem; return; }
        var id = Guid.NewGuid();
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.Import, NewScheme = id, Path = dialog.FileName }, Txt.PlanImported(Path.GetFileName(dialog.FileName)));
        await ReloadAsync(id);
    }

    async Task ExportAsync()
    {
        if (BlockedByPending() || _plan is not { } plan) return;
        var invalid = Path.GetInvalidFileNameChars();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Txt.ExportPlanTitle,
            Filter = Txt.PowFilter,
            FileName = new string(plan.Name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()) + ".pow",
        };
        if (dialog.ShowDialog() != true) return;
        if (PowerPlans.PowFileProblem(dialog.FileName, mustExist: false) is { } problem) { IsError = true; Message = problem; return; }
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.Export, Scheme = plan.Id, Path = dialog.FileName }, Txt.PlanExported(dialog.FileName));
    }

    async Task RestoreDefaultsAsync()
    {
        if (BlockedByPending()) return;
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.RestoreDefaults }, Txt.PlansRestored);
        await ReloadAsync();
    }

    // ---------- ⋯ menu of a setting ----------

    internal void CustomValue(PowerSettingViewModel row)
    {
        var (ok, text, _) = _prompt(Txt.PowerCustomTitle, Txt.PowerCustomPrompt(row.Name, ModeName),
            row.ShownValue?.ToString(CultureInfo.InvariantCulture) ?? "", t => PowerPlans.TryParseValue(t, out _) ? null : Txt.PowerEnterNumber, null);
        if (ok && PowerPlans.TryParseValue(text, out var value)) row.SetCustom(value);
    }

    internal async Task RemoveValueAsync(PowerSettingViewModel row)
    {
        if (_plan is not { } plan) return;
        var info = row.Info;
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.RemoveValue, Scheme = plan.Id, Subgroup = info.Subgroup, Setting = info.Setting, Ac = _ac },
            Txt.PowerValueRemoved(row.Name));
        await RereadAsync(plan, row);
    }

    internal async Task ToggleHiddenAsync(PowerSettingViewModel row)
    {
        var hide = !row.Info.Hidden;
        // The setting inherits ATTRIBUTE_HIDE from the subgroup: showing only it would have no effect.
        if (!hide && _groups.FirstOrDefault(g => g.Settings.Contains(row)) is { Hidden: true } group)
        {
            Toasts.Show(Txt.PowerSubgroupIsHidden(row.Name, group.Name), ToastKind.Warning);
            return;
        }
        if (_plan is not { } plan) return;
        var info = row.Info;
        await RunOpAsync(new PowerPlanOp { Op = PowerPlanOp.SetHidden, Subgroup = info.Subgroup, Setting = info.Setting, Hidden = hide },
            Txt.PowerAttributeChanged(row.Name, hide));
        await RereadAsync(plan, row);
        Refilter();
    }

    /// <summary>Re-reads only the changed setting, without losing the pending edits of the others.</summary>
    async Task RereadAsync(PlanItem plan, PowerSettingViewModel row)
    {
        try
        {
            var info = row.Info;
            var fresh = await Task.Run(() => _svc.ReadSetting(plan.Id, info.Subgroup, info.Setting));
            if (_plan?.Id == plan.Id) row.Update(fresh);
        }
        catch (Exception ex)
        {
            Log.Error($"Reading power setting {row.Info.Setting} failed", ex);
            IsError = true;
            Message = ex.Message;
        }
    }
}
