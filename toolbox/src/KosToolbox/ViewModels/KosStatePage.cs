using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>One difference found by the check; checked ones are put back.</summary>
public sealed class KosItemRow(KosStatePageViewModel page, KosItem item) : ObservableObject
{
    bool _checked = item.Section != KosSection.Toolbox && item.NotFixable is null;
    public KosItem Item { get; } = item;
    public string Title => Item.Title;
    public string Path => Item.Path;
    public string Values => Txt.KosValues(Item.Section, Item.Expected, Item.Current);
    public string Area => Txt.KosAreaName(Item.Area);
    public string? Tooltip => Item.NotFixable ?? (Item.Detail.Length == 0 ? null : Item.Detail);
    public bool CanCheck => Item.NotFixable is null;

    public bool IsChecked
    {
        get => _checked;
        set { if (CanCheck && Set(ref _checked, value)) page.Changed(); }
    }
}

/// <summary>Header of a section; its box checks or unchecks every row in it.</summary>
public sealed class KosSectionRow(KosStatePageViewModel page, KosSection section, IReadOnlyList<KosItemRow> rows) : ObservableObject
{
    public KosSection Section { get; } = section;
    public IReadOnlyList<KosItemRow> Rows { get; } = rows;
    public string Title => $"{Txt.KosSectionTitle(Section)} · {Rows.Count}";
    public string Note => Txt.KosSectionNote(Section);

    public bool? IsChecked
    {
        get
        {
            var on = Rows.Count(r => r.IsChecked);
            return on == 0 ? false : on == Rows.Count(r => r.CanCheck) ? true : null;
        }
        set
        {
            foreach (var r in Rows) r.IsChecked = value == true;
            page.Changed();
        }
    }

    internal void Refresh() => Raise(nameof(IsChecked));
}

/// <summary>The rows of one kind (setting, service, task...) as a collapsible group with a count; its box checks them all.</summary>
public sealed class KosAreaGroup(KosStatePageViewModel page, KosArea area, IReadOnlyList<KosItemRow> rows, bool expanded) : ObservableObject
{
    bool _expanded = expanded;
    public KosArea Area { get; } = area;
    public IReadOnlyList<KosItemRow> Rows { get; } = rows;
    public string Title => Txt.KosAreaName(Area);
    public override string ToString() => Title;   // what UI Automation reads for it
    public string Count => Rows.Count.ToString("N0");
    public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }

    public bool? IsChecked
    {
        get
        {
            var on = Rows.Count(r => r.IsChecked);
            return on == 0 ? false : on == Rows.Count(r => r.CanCheck) ? true : null;
        }
        set
        {
            // the user's own toolbox choices are checked one by one, or with the "changed in the toolbox" tile's filter on: a group's box
            // spans every section and must not put them back by accident
            foreach (var r in Rows.Where(r => r.Item.Section != KosSection.Toolbox || page.FilterSection == KosSection.Toolbox)) r.IsChecked = value == true;
            page.Changed();
        }
    }

    internal void Refresh() => Raise(nameof(IsChecked));
}

/// <summary>A difference found after a Windows update, with its own Reapply (the page's apply, for this item only).</summary>
public sealed class KosUndoneRowViewModel(KosUndoneRow row, Func<IReadOnlyList<KosItem>, Task> apply, Func<bool> idle)
{
    public KosUndoneRow Row { get; } = row;
    public string Text => Txt.KosUndoneRow(Row);
    public string? Tooltip => Row.Item.NotFixable ?? (Row.Item.Detail.Length == 0 ? null : Row.Item.Detail);
    public bool CanReapply => Row.Item.NotFixable is null;
    public ICommand ReapplyCommand { get; } = new AsyncCommand(() => apply(new[] { row.Item }), () => idle() && row.Item.NotFixable is null);
}

/// <summary>One line of the Windows Update, Store and winget health check.</summary>
public sealed record HealthRowViewModel(HealthRow Row)
{
    public string Status => Txt.HealthStatus(Row.Ok, Row.Reason);
}

/// <summary>sfc or DISM on the Repair Windows tab, with its own progress bar and result.</summary>
public sealed class RepairToolViewModel : ObservableObject
{
    bool _running, _indeterminate = true, _isError;
    double _percent;
    string? _status, _result;

    public RepairToolViewModel(string tool, string title, string command, string description, Func<RepairToolViewModel, Task> run, Func<bool> canRun)
    {
        Tool = tool; Title = title; Command = command; Description = description;
        RunCommand = new AsyncCommand(() => run(this), canRun);
    }

    public string Tool { get; }
    public string Title { get; }
    public string Command { get; }
    public string Description { get; }
    public ICommand RunCommand { get; }
    public bool IsRunning { get => _running; private set => Set(ref _running, value); }
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    /// <summary>Until the tool prints its first percent.</summary>
    public bool Indeterminate { get => _indeterminate; private set => Set(ref _indeterminate, value); }
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public string? Result { get => _result; private set => Set(ref _result, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }

    internal void Start()
    {
        IsRunning = Indeterminate = true;
        Percent = 0;
        Status = Txt.RepairStarting;
        Result = null;
        IsError = false;
    }

    internal void Show(RepairProgress p)
    {
        if (p.Percent is { } v) { Percent = v; Indeterminate = false; }
        Status = Txt.RepairRunning(p);
    }

    internal void Finish(string text, bool error)
    {
        IsRunning = false;
        Status = null;
        Result = text;
        IsError = error;
    }
}

/// <summary>
/// KOS state: checks what Windows Update, sfc or DISM put back (KosCheck, read-only, on every visit) and puts the checked items back
/// (catalog settings through the tweak engine, the rest through KosStateFix). After applying it checks again and reports only
/// what reading back confirmed.
/// </summary>
public sealed class KosStatePageViewModel : PageViewModel
{
    readonly IReadOnlyList<TweakViewModel> _tweaks;
    IReadOnlyList<KosSectionRow> _sections = Array.Empty<KosSectionRow>();
    IReadOnlyList<object> _rows = Array.Empty<object>();
    bool _busy, _applying, _suggestCheck;
    double _progress;
    string? _summary = Txt.KosNotChecked, _reference, _unreadable;
    int _checked;
    KosReport? _report;
    DateTime? _checkedAt;
    KosSection? _filterSection;
    string _searchText = "";
    IReadOnlyList<KosAreaGroup> _groups = Array.Empty<KosAreaGroup>();
    IReadOnlyList<SummaryTile> _tiles = Array.Empty<SummaryTile>();
    readonly PendingBar _bar;

    public KosStatePageViewModel(IEnumerable<TweakViewModel> tweaks) : base("kos-state", Txt.PageKosState, "", Txt.PageKosStateSubtitle)
    {
        _tweaks = tweaks.ToList();
        CheckCommand = new AsyncCommand(() => CheckAsync(saveIfClean: true), () => !_busy);
        Applier = ApplyAsync;
        ApplyCommand = new AsyncCommand(() => Applier(Checked()), () => !_busy && _checked > 0);
        // the checked items wait on the bar at the window's foot: Apply puts them back to the KOS value, Discard unchecks them
        _bar = UsePending(() => _busy ? Task.CompletedTask : Applier(Checked()),
            () => { foreach (var r in _sections.SelectMany(s => s.Rows).ToList()) r.IsChecked = false; }, Txt.KosCheckedCount, Txt.KosApplyChecked);
        _bar.Note = Txt.KosApplyNoteShort;
        DoctorCommand = new AsyncCommand(DoctorAsync, () => !_busy);
        DoctorRepairCommand = new AsyncCommand(() => { var items = DoctorItems(); Doctor = null; return Applier(items); }, () => !_busy && _doctor is { Empty: false });
        DoctorCancelCommand = new RelayCommand(() => Doctor = null);
        RestartAsAdminCommand = new RelayCommand(SettingsViewModel.RestartAsAdmin);
        Tabs = new[] { new OptionItem("check", Txt.TabKosCheck) { IsSelected = true }, new OptionItem("repair", Txt.TabWindowsRepair) };
        SelectTabCommand = new RelayCommand(p => SelectTab((string)p!));
        // One at a time: they all work on the component store.
        RepairTools = new[]
        {
            new RepairToolViewModel(WindowsRepair.Sfc, Txt.SfcTitle, Txt.SfcCommand, Txt.SfcDescription, RunRepairAsync, () => !RepairRunning),
            new RepairToolViewModel(WindowsRepair.Dism, Txt.DismTitle, Txt.DismCommand, Txt.DismDescription, RunRepairAsync, () => !RepairRunning),
            new RepairToolViewModel(WindowsRepair.StoreAnalyze, Txt.StoreAnalyzeTitle, Txt.StoreAnalyzeCommand, Txt.StoreAnalyzeDescription, RunRepairAsync, () => !RepairRunning),
            new RepairToolViewModel(WindowsRepair.StoreCleanup, Txt.StoreCleanupTitle, Txt.StoreCleanupCommand, Txt.StoreCleanupDescription, RunRepairAsync, () => !RepairRunning),
            new RepairToolViewModel(WindowsRepair.StoreResetBase, Txt.StoreResetBaseTitle, Txt.StoreResetBaseCommand, Txt.StoreResetBaseDescription, RunRepairAsync, () => !RepairRunning),
        };
        CheckAfterRepairCommand = new AsyncCommand(async () => { SelectTab("check"); await CheckAsync(saveIfClean: true); }, () => !_busy);
        FilterSectionCommand = new RelayCommand(p => { FilterSection = p is KosSection s && s != _filterSection ? s : null; });
        ExpandAllCommand = new RelayCommand(() => { foreach (var g in _groups) g.IsExpanded = true; });
        CollapseAllCommand = new RelayCommand(() => { foreach (var g in _groups) g.IsExpanded = false; });
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        HealthCommand = new AsyncCommand(RunHealthAsync, () => !_healthBusy);
    }

    // ----- after a Windows update: what differs now, grouped, each with its own Reapply -----
    KosUpdateReport? _update;
    IReadOnlyList<KosUndoneRowViewModel> _undone = Array.Empty<KosUndoneRowViewModel>();
    public KosUpdateReport? Update
    {
        get => _update;
        private set { Set(ref _update, value); Raise(nameof(ShowUpdate)); Raise(nameof(UpdateTitle)); Raise(nameof(UpdateOther)); Raise(nameof(UpdateNothing)); }
    }
    public bool ShowUpdate => _update is not null;
    public string? UpdateTitle => _update is { } u ? Txt.KosUpdateTitle(u.Since) : null;
    public string? UpdateOther => _update is { } u ? Txt.KosUpdateOther(u.Other) : null;
    public bool UpdateNothing => _update is { Rows.Count: 0 };
    public IReadOnlyList<KosUndoneRowViewModel> UndoneRows { get => _undone; private set => Set(ref _undone, value); }

    // ----- Windows Update, Store and winget: read-only health -----
    bool _healthBusy;
    IReadOnlyList<HealthRowViewModel> _health = Array.Empty<HealthRowViewModel>();
    public IReadOnlyList<HealthRowViewModel> HealthRows { get => _health; private set => Set(ref _health, value); }
    public ICommand HealthCommand { get; }
    /// <summary>What the health check reads (a test gives its own).</summary>
    internal Func<HealthReader> HealthReaderFactory { get; set; } = WindowsHealth.Real;

    internal async Task RunHealthAsync()
    {
        _healthBusy = true;
        CommandManager.InvalidateRequerySuggested();
        try { HealthRows = (await Task.Run(() => WindowsHealth.Evaluate(HealthReaderFactory()))).Select(r => new HealthRowViewModel(r)).ToList(); }
        catch (Exception ex)
        {
            Log.Error("Health check failed", ex);
            Toasts.Show(Txt.ReadErrorWith(ex.Message), ToastKind.Error);
        }
        finally { _healthBusy = false; CommandManager.InvalidateRequerySuggested(); }
    }

    // ----- KOS Doctor: "Repair what Windows Update undid" checks again, previews only what changed outside the toolbox, and Repair applies exactly that -----
    DoctorPlan? _doctor;
    IReadOnlyList<ProfilePreviewGroup> _doctorGroups = Array.Empty<ProfilePreviewGroup>();
    public ICommand DoctorCommand { get; }
    public ICommand DoctorRepairCommand { get; }
    public ICommand DoctorCancelCommand { get; }
    /// <summary>Applies a list of items (the page's own apply; a test replaces it to see what would be applied).</summary>
    internal Func<IReadOnlyList<KosItem>, Task> Applier { get; set; }
    public DoctorPlan? Doctor
    {
        get => _doctor;
        private set
        {
            Set(ref _doctor, value);
            DoctorGroups = value is null ? Array.Empty<ProfilePreviewGroup>() : DoctorGroupsOf(value);
            Raise(nameof(ShowDoctor));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool ShowDoctor => _doctor is not null;
    public IReadOnlyList<ProfilePreviewGroup> DoctorGroups { get => _doctorGroups; private set => Set(ref _doctorGroups, value); }
    public string? DoctorNote => _doctor is { } d ? Txt.DoctorLeft(d.LeftAsChosen, d.Other) : null;

    async Task DoctorAsync()
    {
        Doctor = null;
        if (await CheckAsync(saveIfClean: true) is not { } report) return;
        ShowDoctorPlan(report);
    }

    internal void ShowDoctorPlan(KosReport report)
    {
        var plan = KosDoctor.Plan(report, id => _tweaks.FirstOrDefault(t => t.Tweak.Id == id)?.Tweak, t => t.DefaultFor(KosProfiles.Current));
        if (plan.Empty && plan.NotFixable.Count == 0) { Toasts.Show(Txt.DoctorNothing, ToastKind.Success); return; }
        Doctor = plan;
        Raise(nameof(DoctorNote));
    }

    /// <summary>The plan's items that the latest check still lists (the preview is cleared by every new check).</summary>
    internal IReadOnlyList<KosItem> DoctorItems()
    {
        if (_doctor is not { } d || _report is not { } r) return Array.Empty<KosItem>();
        var now = r.Items.Select(i => i.Id).ToHashSet();
        return d.Repair.Select(x => x.Item).Where(i => now.Contains(i.Id)).ToList();
    }

    static IReadOnlyList<ProfilePreviewGroup> DoctorGroupsOf(DoctorPlan d)
    {
        var groups = new List<ProfilePreviewGroup>();
        if (d.Repair.Count > 0) groups.Add(new(Txt.DoctorRepairHeader(d.Repair.Count), d.Repair.Select(x => Txt.DoctorRow(x.Item.Title, x.Item.Current, x.Item.Expected, x.AsksFirst)).ToList()));
        if (d.NotFixable.Count > 0) groups.Add(new(Txt.DoctorNotFixableHeader, d.NotFixable.Select(i => $"{i.Title}: {i.NotFixable}").ToList()));
        return groups;
    }

    // ----- layout system: tiles on top, the differences grouped by kind, filtered by a tile or by text (display only: Apply works on every checked item) -----
    public IReadOnlyList<SummaryTile> Tiles { get => _tiles; private set => Set(ref _tiles, value); }
    public IReadOnlyList<KosAreaGroup> Groups { get => _groups; private set { Set(ref _groups, value); Raise(nameof(NoGroups)); } }
    public bool NoGroups => _report is not null && _groups.Count == 0;
    public ICommand FilterSectionCommand { get; }
    public ICommand ExpandAllCommand { get; }
    public ICommand CollapseAllCommand { get; }
    public ICommand ClearSearchCommand { get; }
    /// <summary>Only this section's items (a tile clicked again shows them all).</summary>
    public KosSection? FilterSection { get => _filterSection; set { if (Set(ref _filterSection, value)) Regroup(); } }
    public string SearchText { get => _searchText; set { if (Set(ref _searchText, value ?? "")) Regroup(); } }

    /// <summary>Groups by kind of the rows that pass the filters (closed until opened; a tile's filter or a search opens what it finds).</summary>
    internal static IReadOnlyList<(KosArea Area, List<KosItemRow> Rows)> GroupRows(IEnumerable<KosItemRow> rows, KosSection? section, string search) =>
        rows.Where(r => section is null || r.Item.Section == section)
            .Where(r => search.Length == 0 || r.Title.Contains(search, StringComparison.OrdinalIgnoreCase) || r.Path.Contains(search, StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.Item.Area).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => (g.Key, g.ToList())).ToList();

    void Regroup()
    {
        var old = _groups.ToDictionary(g => g.Area, g => g.IsExpanded);
        var found = _filterSection is not null || _searchText.Trim().Length > 0;
        Groups = GroupRows(_sections.SelectMany(s => s.Rows), _filterSection, _searchText.Trim())
            .Select(g => new KosAreaGroup(this, g.Area, g.Rows, found || (old.TryGetValue(g.Area, out var e) && e))).ToList();
        Tiles = TilesOf();
    }

    IReadOnlyList<SummaryTile> TilesOf()
    {
        if (_report is null)
            return [new SummaryTile(Txt.KosTileChecked, "—", Txt.KosLastCheck(null)) { Command = CheckCommand }];
        SummaryTile Section(KosSection s)
        {
            var n = _report.Items.Count(i => i.Section == s);
            return new SummaryTile(Txt.KosSectionTitle(s), n.ToString("N0"), Txt.KosSectionShort(s), n > 0 && s != KosSection.Toolbox, Txt.KosSectionNote(s))
                { Command = FilterSectionCommand, Parameter = s, IsSelected = _filterSection == s };
        }
        return
        [
            Section(KosSection.Outside), Section(KosSection.Other), Section(KosSection.Toolbox),
            new SummaryTile(Txt.KosTileUnreadable, _report.Unreadable.ToString("N0"), _report.Unreadable > 0 ? Txt.KosUnreadableWhich : "", _report.Unreadable > 0, _unreadable),
            new SummaryTile(Txt.KosTileChecked, _report.Compared.ToString("N0"), Txt.KosLastCheck(_checkedAt), false, _reference) { Command = CheckCommand },
        ];
    }

    public IReadOnlyList<OptionItem> Tabs { get; }
    public ICommand SelectTabCommand { get; }
    public bool ShowCheck => Tabs[0].IsSelected;
    public bool ShowRepair => Tabs[1].IsSelected;
    public IReadOnlyList<RepairToolViewModel> RepairTools { get; }
    bool RepairRunning => RepairTools.Any(t => t.IsRunning);
    /// <summary>After sfc or DISM ran: they can put back what the KOS removed.</summary>
    public bool SuggestCheck { get => _suggestCheck; private set => Set(ref _suggestCheck, value); }
    public ICommand CheckAfterRepairCommand { get; }

    void SelectTab(string key)
    {
        foreach (var t in Tabs) t.IsSelected = t.Key == key;
        Raise(nameof(ShowCheck));
        Raise(nameof(ShowRepair));
        _bar.Count = ShowCheck ? _checked : 0;
        if (key == "repair" && _health.Count == 0 && !_healthBusy) MainViewModel.Fire(RunHealthAsync());
    }

    async Task RunRepairAsync(RepairToolViewModel tool)
    {
        tool.Start();
        SuggestCheck = false;
        CommandManager.InvalidateRequerySuggested();
        var job = new RepairJob { Tool = tool.Tool, RunId = Guid.NewGuid().ToString() };
        try
        {
            var engine = TweakEngine.Instance;
            // Through the engine's queue: no other system change meanwhile, and closing the window warns.
            var result = await engine.RunExclusiveAsync(async () =>
            {
                if (Elevation.IsAdmin)
                {
                    var progress = new Progress<RepairProgress>(tool.Show);
                    return await Task.Run(() => WindowsRepair.RunAsync(job, progress));
                }
                var run = engine.RunElevated(new ElevatedJob { Repair = job }, CancellationToken.None);
                while (!run.IsCompleted)
                {
                    if (WindowsRepair.ReadProgress(tool.Tool) is { } p) tool.Show(p);
                    await Task.WhenAny(run, Task.Delay(500));
                }
                await run;
                return WindowsRepair.LoadResult(tool.Tool, job.RunId);
            });
            if (result is null) { tool.Finish(Txt.RepairNoResult, true); return; }
            // sfc's exit code says little; its verdict is the text. DISM's is reliable.
            tool.Finish(Txt.RepairFinished(result), result.Error is not null || result.ExitCode == -1 || result.Tool != WindowsRepair.Sfc && result.ExitCode != 0);
            if (WindowsRepair.SourceMissing(result)) Toasts.Show(Txt.DismSourceHint, ToastKind.Warning);
            if (result.Tool == WindowsRepair.StoreResetBase && result.Error is null && result.ExitCode == 0) Toasts.Show(Txt.StoreResetBaseNote, ToastKind.Warning);
            if (result.Error is null && result.Tool is WindowsRepair.Sfc or WindowsRepair.Dism)
            {
                SuggestCheck = true;
                Toasts.Show(Txt.RepairCheckSuggestion, ToastKind.Info);
            }
        }
        catch (ElevationCancelledException ex) { tool.Finish(ex.Message, true); }
        catch (Exception ex)
        {
            Log.Error($"Windows repair: {tool.Tool} failed", ex);
            tool.Finish(ex.Message, true);
        }
        finally { CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>Opens this page (Home's notice after a Windows update).</summary>
    public static Action? Open { get; set; }
    public override bool ScrollsItself => true;
    public ICommand CheckCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand RestartAsAdminCommand { get; }

    /// <summary>Section headers followed by their rows, in one virtualized list.</summary>
    public IReadOnlyList<object> Rows { get => _rows; private set => Set(ref _rows, value); }
    public bool IsBusy
    {
        get => _busy;
        private set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); }
    }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    /// <summary>Applying has no measurable progress: the bar just runs.</summary>
    public bool Applying { get => _applying; private set => Set(ref _applying, value); }
    public string? Summary { get => _summary; private set => Set(ref _summary, value); }
    public string? Reference { get => _reference; private set => Set(ref _reference, value); }
    public string? Unreadable { get => _unreadable; private set { Set(ref _unreadable, value); Raise(nameof(ShowRestartAsAdmin)); } }
    public bool ShowRestartAsAdmin => _unreadable is not null && !Elevation.IsAdmin;
    public string CheckedText => Txt.KosCheckedCount(_checked);
    List<KosItem> Checked() => _sections.SelectMany(s => s.Rows).Where(r => r.IsChecked).Select(r => r.Item).ToList();
    /// <summary>The verdict's dot: null before the first check, true when nothing differs outside the user's own choices.</summary>
    public bool? IsClean => _report?.Clean;

    public override Task RefreshAsync() => _busy ? Task.CompletedTask : CheckAsync(saveIfClean: true);

    internal void Changed()
    {
        _checked = _sections.Sum(s => s.Rows.Count(r => r.IsChecked));
        foreach (var s in _sections) s.Refresh();
        foreach (var g in _groups) g.Refresh();
        Raise(nameof(CheckedText));
        _bar.Count = ShowCheck ? _checked : 0;   // Repair Windows has nothing to apply
        CommandManager.InvalidateRequerySuggested();
    }

    async Task<KosReport?> CheckAsync(bool saveIfClean)
    {
        IsBusy = true;
        Progress = 0;
        Summary = Txt.KosChecking;
        try
        {
            var progress = new Progress<double>(p => Progress = p * 100);
            var report = await Task.Run(() => KosCheck.Run(progress));
            Show(report);
            // Home's notice is about this build until Windows changes it again.
            AppSettings.Current.KosCheckedBuild = KosSnapshots.BuildText(report.MachineNow.Windows);
            AppSettings.Current.KosCheckedUpdates = report.MachineNow.Windows?.Updates;
            AppSettings.Current.Save();
            KosStateSummary.Write(report); // KOS Start's KOS state line
            if (saveIfClean && report.Clean)
            {
                await Task.Run(() => KosStateFix.SaveClean(report));
                Summary += " " + Txt.KosSavedLastGood;
            }
            return report;
        }
        catch (Exception ex)
        {
            Log.Error("KOS state: the check failed", ex);
            Summary = Txt.ReadErrorWith(ex.Message);
            return null;
        }
        finally { IsBusy = false; }
    }

    internal void Show(KosReport report)
    {
        Doctor = null; // a preview always belongs to the report it was made from
        _sections = report.Items.GroupBy(i => i.Section).OrderBy(g => g.Key)
            .Select(g => new KosSectionRow(this, g.Key, g.Select(i => new KosItemRow(this, i)).ToList())).ToList();
        Rows = _sections.SelectMany(s => s.Rows.Cast<object>().Prepend(s)).ToList();
        Summary = Txt.KosSummary(report.Compared, Count(KosSection.Outside), Count(KosSection.Other), Count(KosSection.Toolbox));
        Reference = Txt.KosReferenceText(report.MachineReference, report.UserReference);
        Unreadable = report.Unreadable > 0 ? Txt.KosUnreadable(report.Unreadable, Elevation.IsAdmin) : null;
        _report = report;
        Raise(nameof(IsClean));
        _checkedAt = DateTime.Now;
        Update = KosUpdateReport.From(report);
        UndoneRows = _update is { } u ? u.Rows.Select(r => new KosUndoneRowViewModel(r, i => Applier(i), () => !_busy)).ToList() : Array.Empty<KosUndoneRowViewModel>();
        Regroup();
        Changed();
        int Count(KosSection s) => report.Items.Count(i => i.Section == s);
    }

    // Seams for the tests: the Defender question, the raw items' apply and the check after (the real ones show a dialog, write the system, read it).
    internal IRiskConfirmer DefenderConfirmer { get; set; } = new DialogRiskConfirmer();
    internal Func<IReadOnlyList<string>, Task> RawApplier { get; set; } = raw =>
        TweakEngine.Instance.RunExclusiveAsync(async () => { await KosStateFix.ApplyAsync(raw, TweakEngine.Instance.RunElevated); return true; });
    internal Func<Task<KosReport?>>? Recheck { get; set; }

    async Task ApplyAsync(IReadOnlyList<KosItem> chosen)
    {
        if (chosen.Count == 0) return;
        var declined = new HashSet<string>(); // risk questions answered no: left as they are, not a failure
        // Defender and SmartScreen items here are the raw keys and tasks of the KOS list (the values of the "defender" catalog entry are shown, not offered):
        // one question before changing them; a no leaves only them out
        if (chosen.Any(i => i.Area == KosArea.Defender)
            && !DefenderConfirmer.Confirm(Txt.RiskTitle(Txt.KosDefenderRiskName), Txt.RiskMessage(Txt.KosDefenderRisk), Txt.RiskApply))
            foreach (var i in chosen.Where(i => i.Area == KosArea.Defender)) declined.Add(i.Id);
        IsBusy = Applying = true;
        var warned = new List<string>(); // one warning at the end, as "KOS defaults" does
        string? error = null;
        try
        {
            foreach (var item in chosen.Where(i => i.TweakId is not null && !declined.Contains(i.Id)))
            {
                if (_tweaks.FirstOrDefault(t => t.Tweak.Id == item.TweakId) is not { } t) continue;
                await t.EnsureLoadedAsync();
                // the option the user chose in the toolbox when an update undid it, else the KOS one
                if ((item.Option ?? t.KosDefault) is not { } option) continue;
                if (await t.ApplyAsync(option, warn: false)) { if (t.NeedsWarning(option)) warned.Add(t.Name); }
                else if (t.Declined) declined.Add(item.Id);
            }
            var raw = chosen.Where(i => i.TweakId is null && !declined.Contains(i.Id)).Select(i => i.Id).ToList();
            // nothing raw left (all declined, or only catalog items): KosStateFix isn't run, so it doesn't save a "last good state" either
            if (raw.Count > 0) await RawApplier(raw);
        }
        catch (ElevationCancelledException ex) { error = ex.Message; }
        catch (Exception ex)
        {
            Log.Error("KOS state: applying failed", ex);
            error = ex.Message;
        }
        finally { IsBusy = Applying = false; }

        var after = await (Recheck ?? (() => CheckAsync(saveIfClean: false)))();
        var still = after?.Items.Select(i => i.Id).ToHashSet() ?? chosen.Select(i => i.Id).ToHashSet();
        var ok = chosen.Count(i => !still.Contains(i.Id));
        var total = chosen.Count(i => !declined.Contains(i.Id) || !still.Contains(i.Id));
        if (error is not null) Toasts.Show(Txt.KosApplyError(error), ToastKind.Error);
        if (total > 0) Toasts.Show(Txt.KosApplied(ok, total), ok == total ? ToastKind.Success : ToastKind.Error);
        if (declined.Count > 0) Toasts.Show(Txt.KosDeclined(declined.Count), ToastKind.Info);
        if (warned.Count > 0) Toasts.Show(Txt.KosDefaultsWarned(warned), ToastKind.Warning);
        if (chosen.Any(i => i.Area == KosArea.Defender && !declined.Contains(i.Id) && !still.Contains(i.Id))) Toasts.Show(Txt.KosDefenderNote, ToastKind.Warning);
        if (chosen.Any(i => i.Id.StartsWith("f:", StringComparison.Ordinal) && !still.Contains(i.Id))) Toasts.Show(Txt.KosRestartToFinish, ToastKind.Info);
    }
}
