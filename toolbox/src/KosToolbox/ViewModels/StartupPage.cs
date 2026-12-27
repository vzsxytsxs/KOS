using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Startup;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

public sealed class StartupRowViewModel(StartupEntry entry) : ObservableObject
{
    ImageSource? _icon;
    bool _iconRequested;

    public StartupEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public string Source => Entry.Source;
    public string Status => Entry.StatusText;
    public string StartupType => Entry.StartupType;
    public string Command => Entry.Command;
    public string GroupName => Txt.GroupName(Entry.Group);
    public bool IsDisabled => Entry.Enabled == false;
    public bool IsUnknown => Entry.Enabled is null;
    public bool IsCritical => Entry.CriticalReason is not null;
    /// <summary>What the row's switch shows: on only when the entry reads as enabled.</summary>
    public bool IsOn => Entry.Enabled == true;
    public bool CanToggle => Entry.CanToggle;
    /// <summary>The user turned it off in KOS and it is on again.</summary>
    public bool CameBack { get; init; }
    /// <summary>Why the row has its state as text and no switch.</summary>
    public string? ReadOnlyTip => Entry.CanToggle ? null : Entry.ReadOnlyReason ?? Txt.StateUnknownCantChange;
    /// <summary>The switch flips by itself on a click; when nothing was changed (a declined question) it must show what was read again.</summary>
    internal void Reread() => Raise(nameof(IsOn));
    public string SearchText => $"{Name} {Source} {Command} {Entry.Location} {StartupType} {Entry.Publisher} {Signer}";
    string? _signer;
    /// <summary>Who signed the file ("" while being checked or without a file; "Not signed" when nobody did).</summary>
    public string? Signer { get => _signer; set => Set(ref _signer, value); }
    public bool MicrosoftSigned { get; set; }
    /// <summary>Null = can be removed; otherwise, the reason (trash button tooltip).</summary>
    public string? CannotRemove { get; } = StartupRemoval.CannotRemove(entry);
    public bool CanRemove => CannotRemove is null;
    public string RemoveTip => CannotRemove ?? Txt.StartupRemoveTip;

    /// <summary>Icon loaded only when the row appears on screen (virtualized list).</summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconRequested) { _iconRequested = true; LoadIcon(); }
            return _icon;
        }
    }

    async void LoadIcon()
    {
        _icon = await IconCache.GetAsync(Entry.ImagePath, large: false);
        if (_icon is not null) Raise(nameof(Icon));
    }
}

/// <summary>
/// Startup in the style of Autoruns: one source per provider, Standard (what the user installed) and Advanced
/// (Microsoft tasks, hidden ones and services). Drivers only with their own filter and a warning. Nothing is deleted; one entry
/// at a time, through the source's own mechanism.
/// </summary>
/// <summary>What the window's drawer shows for the selected entry: the page's own data, under a type of its own for the drawer's template.</summary>
public sealed record StartupDrawer(StartupPageViewModel Page);

public sealed class StartupPageViewModel : PageViewModel
{
    readonly StartupDrawer _details;
    const string FilterAll = "all", FilterLogon = "logon", FilterTasks = "tasks", FilterServices = "services", FilterDrivers = "drivers", FilterHooks = "hooks";
    bool _hideMicrosoft;
    readonly IStartupService _svc;
    readonly IRiskConfirmer _confirmer;

    public bool HideMicrosoft { get => _hideMicrosoft; set { if (Set(ref _hideMicrosoft, value)) Refilter(); } }

    /// <summary>Signers are read after the list shows (one check per file, in parallel); rows fill in as they finish.</summary>
    async Task LoadSignersAsync(IReadOnlyList<StartupRowViewModel> rows, int scan)
    {
        var paths = rows.Select(r => r.Entry.ImagePath).Where(p => p is not null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var signers = new System.Collections.Concurrent.ConcurrentDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        await Task.Run(() => Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) },
            p => signers[p!] = _svc.Signer(p!)));
        if (scan != _scan) return;
        foreach (var r in rows)
        {
            if (r.Entry.ImagePath is not { } p) { r.Signer = ""; continue; }
            var signer = signers.GetValueOrDefault(p);
            var host = _svc.IsHost(p);
            r.MicrosoftSigned = !host && _svc.IsMicrosoft(signer); // a script or DLL run by a Windows host always shows
            r.Signer = signer is null ? (System.IO.File.Exists(Environment.ExpandEnvironmentVariables(p)) ? Txt.StartupNotSigned : Txt.StartupFileNotFound)
                : host ? $"{signer} ({System.IO.Path.GetFileName(p)})" : signer;
        }
        if (_hideMicrosoft) Refilter();
    }

    ListCollectionView _view = new(new List<StartupRowViewModel>());
    StartupRowViewModel? _selected;
    OptionItem _filter;
    string _search = "", _coverage = "", _count = "";
    bool _advanced, _loading, _busy, _driversLoaded, _isError, _loaded;
    double _progress;
    string? _progressText, _message;
    IReadOnlyList<string> _problems = Array.Empty<string>();
    IReadOnlyList<OptionItem> _filters;
    int _scan;

    public StartupPageViewModel() : this(new RealStartupService(), new DialogRiskConfirmer()) { }

    /// <summary>What the page uses, given so that tests run it without the registry, the task scheduler, signature checks or dialogs.</summary>
    internal StartupPageViewModel(IStartupService service, IRiskConfirmer confirmer) : base("startup", Txt.PageStartup, "", Txt.PageStartupSubtitle)
    {
        _svc = service;
        _confirmer = confirmer;
        Modes = new[] { new OptionItem(Txt.Standard, Txt.Standard) { IsSelected = true }, new OptionItem(Txt.Advanced, Txt.Advanced) };
        SelectModeCommand = new AsyncCommand(p => SetModeAsync((string)p! == Txt.Advanced), _ => !_loading && !_busy);
        _filters = BuildFilters();
        _filter = _filters[0];
        EnableCommand = new AsyncCommand(() => ToggleAsync(_selected, true), () => CanToggle(false));
        DisableCommand = new AsyncCommand(() => ToggleAsync(_selected, false), () => CanToggle(true));
        // A row's switch acts on its own row (the selected one or not): on becomes off and off becomes on, from what was read.
        ToggleCommand = new AsyncCommand(p => p is StartupRowViewModel { Entry.Enabled: { } on } row ? ToggleAsync(row, !on) : Task.CompletedTask,
            p => !_busy && !_loading && p is StartupRowViewModel { CanToggle: true });
        _details = new StartupDrawer(this);
        TurnOffAgainCommand = new AsyncCommand(() => ToggleAsync(_selected, false), () => _selected is { CameBack: true } && CanToggle(true));
        KeepOnCommand = new AsyncCommand(KeepOnAsync, () => _selected is { CameBack: true } && !_busy && !_loading);
        // The window's Esc closes the drawer: the row is then no longer the selected one, so a click on it opens the drawer again.
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Drawer) && Drawer is null) Selected = null; };
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        RemoveCommand = new AsyncCommand(p => RemoveAsync(p as StartupRowViewModel ?? _selected), p => !_busy && !_loading && (p as StartupRowViewModel ?? _selected) is { CanRemove: true });
        DelayChoices = new[] { new OptionItem("0", Txt.StartupAtSignIn) }.Concat(DelayedStartup.Choices.Select(s => new OptionItem(s.ToString(), s < 60 ? $"{s} s" : $"{s / 60} min"))).ToArray();
        SelectDelayCommand = new AsyncCommand(p => SetDelayAsync(int.Parse((string)p!)), _ => !_busy && !_loading && CanDelaySelected);
    }

    public IReadOnlyList<OptionItem> DelayChoices { get; }
    public ICommand SelectDelayCommand { get; }
    public bool CanDelaySelected => _selected?.Entry is { } e && _svc.CanDelay(e);

    /// <summary>Marks the selected entry's current start: its delay task, else "At sign-in" when the entry is on, else nothing.</summary>
    async Task LoadDelayAsync()
    {
        foreach (var c in DelayChoices) c.IsSelected = false;
        if (_selected?.Entry is not { } e || !_svc.CanDelay(e)) return;
        var delay = await Task.Run(() => _svc.Delay(e));
        if (_selected?.Entry != e) return;
        var key = delay?.ToString() ?? (e.Enabled == true ? "0" : null);
        foreach (var c in DelayChoices) c.IsSelected = c.Key == key;
    }

    async Task SetDelayAsync(int seconds)
    {
        if (_selected?.Entry is not { } e || !_svc.CanDelay(e)) return;
        _busy = true;
        IsError = false;
        Message = Txt.Applying;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            if (seconds == 0) await _svc.RemoveDelayAsync(e, enable: true);
            else await _svc.SetDelayAsync(e, seconds);
            Message = seconds == 0 ? Txt.StartupAtSignInAgain(e.Name) : Txt.StartupDelayed(e.Name, DelayChoices.First(c => c.Key == seconds.ToString()).Label, _svc.DelayTaskName(e));
        }
        catch (ElevationCancelledException ex) { Message = ex.Message; }
        catch (Exception ex)
        {
            Core.Persistence.Log.Error($"Startup: delay of {e.Id} failed", ex);
            Message = ex.Message;
            IsError = true;
        }
        finally { _busy = false; }
        await ScanAsync(_driversLoaded && _filter.Key == FilterDrivers);
    }

    public ICommand RemoveCommand { get; }

    async Task RemoveAsync(StartupRowViewModel? row)
    {
        if (row?.Entry is not { } e || !row.CanRemove) return;
        _busy = true;
        IsError = false;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            if (_svc.CanDelay(e)) await _svc.RemoveDelayAsync(e, enable: false);
            var backup = await _svc.RemoveAsync(e);
            Message = Txt.StartupRemoved(e.Name, $"{backup}");
        }
        catch (Exception ex)
        {
            Core.Persistence.Log.Error($"Startup: removing {e.Id} failed", ex);
            Message = ex.Message;
            IsError = true;
        }
        finally { _busy = false; }
        if (Selected == row) Selected = null;
        await ScanAsync(_driversLoaded && _filter.Key == FilterDrivers); // the state shown always comes from a fresh read
    }

    public ICommand TurnOffAgainCommand { get; }
    public ICommand KeepOnCommand { get; }

    async Task KeepOnAsync()
    {
        if (_selected is not { CameBack: true } row) return;
        try { await Task.Run(() => _svc.KeepOn(row.Entry)); (Message, IsError) = (Txt.StartupKept(row.Name), false); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException) { (Message, IsError) = (ex.Message, true); }
        await ScanAsync(_driversLoaded && _filter.Key == FilterDrivers);
    }

    /// <summary>Home's button: turns the user's own sign-in entries off again as the row's switch does (read back). The ids come from a file any program of the user
    /// can write, so nothing else is changed from Home: true when a service, driver, task or all-users entry is left, to be seen on this page first.</summary>
    internal async Task<bool> TurnOffAgainAsync(IReadOnlyCollection<string> ids)
    {
        while (_busy || _loading) await Task.Delay(100); // the page is reading or changing something: after it
        var scan = await Task.Run(() => _svc.Scan(true, false, null)); // every entry, whatever the page shows
        var on = scan.Entries.Where(e => e.Enabled == true && ids.Contains(e.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        var own = on.Where(e => e is { Group: StartupGroup.Logon, MachineWide: false, WindowsComponent: false, CriticalReason: null }).ToList();
        foreach (var e in own)
        {
            await ToggleAsync(new StartupRowViewModel(e), false);
            if (Message is { } said) Toasts.Show(said, IsError ? ToastKind.Error : ToastKind.Success);
        }
        return on.Count > own.Count || ids.Any(i => i.StartsWith("driver|", StringComparison.OrdinalIgnoreCase));
    }

    public override bool ScrollsItself => true;
    public IReadOnlyList<OptionItem> Modes { get; }
    public ICommand SelectModeCommand { get; }
    public ICommand EnableCommand { get; }
    public ICommand ToggleCommand { get; }
    public ICommand DisableCommand { get; }
    public ICommand ClearSearchCommand { get; }

    public ListCollectionView View { get => _view; private set => Set(ref _view, value); }
    public IReadOnlyList<OptionItem> Filters { get => _filters; private set => Set(ref _filters, value); }
    public bool IsLoading { get => _loading; private set { if (Set(ref _loading, value)) CommandManager.InvalidateRequerySuggested(); } }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public string? ProgressText { get => _progressText; private set => Set(ref _progressText, value); }
    public string Coverage { get => _coverage; private set { if (Set(ref _coverage, value)) Raise(nameof(Foot)); } }
    public string CountText { get => _count; private set { if (Set(ref _count, value)) Raise(nameof(Foot)); } }
    /// <summary>The one line under the list: how many entries show and what was read.</summary>
    public string Foot => string.Join(" · ", new[] { _count, _coverage }.Where(s => s.Length > 0));
    public IReadOnlyList<string> Problems { get => _problems; private set { Set(ref _problems, value); Raise(nameof(HasProblems)); } }
    public bool HasProblems => _problems.Count > 0;
    public string? Message { get => _message; private set => Set(ref _message, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public string ModeDetail => _advanced ? Txt.StartupAdvancedDetail : Txt.StartupStandardDetail;

    public string SearchText
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) Refilter(); }
    }

    public OptionItem SelectedFilter
    {
        get => _filter;
        set
        {
            if (value is null || value == _filter) return;
            if (value.Key == FilterDrivers && !_driversLoaded)
            {
                _filter = value;
                Raise();
                Toasts.Show(Txt.DriversWarning, ToastKind.Warning);
                MainViewModel.Fire(ScanAsync(includeDrivers: true));
                return;
            }
            _filter = value;
            Raise();
            Refilter();
        }
    }

    public StartupRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Drawer = value is null ? null : _details;
            Raise(nameof(HasSelection));
            Raise(nameof(SelectedDetails));
            Raise(nameof(SelectedWarning));
            Raise(nameof(SelectedReadOnly));
            Raise(nameof(CanDelaySelected));
            _ = LoadDelayAsync();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HasSelection => _selected is not null;
    public string? SelectedWarning => _selected?.Entry.CriticalReason;
    public string? SelectedReadOnly => _selected?.Entry is { CanToggle: false } e ? e.ReadOnlyReason ?? Txt.StateUnknownCantChange : null;

    public IReadOnlyList<KeyValuePair<string, string>> SelectedDetails
    {
        get
        {
            if (_selected?.Entry is not { } e) return Array.Empty<KeyValuePair<string, string>>();
            var list = new List<KeyValuePair<string, string>>
            {
                new(Txt.ColStatus, e.StatusText + (e.StatusDetail.Length > 0 ? " · " + e.StatusDetail : "")),
                new(Txt.ColStartupType, e.StartupType),
            };
            if (e.RunState is not null) list.Add(new(Txt.ColRunState, e.RunState));
            list.Add(new(Txt.ColSource, e.Source));
            list.Add(new(Txt.ColLocation, e.Location));
            if (e.Command.Length > 0) list.Add(new(Txt.ColCommand, e.Command));
            if (e.ImagePath is not null) list.Add(new(Txt.DetailFile, e.ImagePath));
            list.AddRange(e.Details);
            return list;
        }
    }

    public override Task RefreshAsync() => ScanAsync(_driversLoaded && _filter.Key == FilterDrivers);

    async Task SetModeAsync(bool advanced)
    {
        if (advanced == _advanced) return;
        _advanced = advanced;
        foreach (var m in Modes) m.IsSelected = (m.Key == Txt.Advanced) == advanced;
        Raise(nameof(ModeDetail));
        Filters = BuildFilters();
        _filter = Filters[0];
        Raise(nameof(SelectedFilter));
        await ScanAsync(includeDrivers: false);
    }

    IReadOnlyList<OptionItem> BuildFilters()
    {
        var list = new List<OptionItem>
        {
            new(FilterAll, _advanced ? Txt.FilterAllNoDrivers : Txt.FilterAll),
            new(FilterLogon, Txt.GroupLogon),
            new(FilterTasks, Txt.GroupTasks),
            new(FilterServices, Txt.GroupServices),
        };
        if (_advanced) { list.Add(new(FilterHooks, Txt.GroupHooks)); list.Add(new(FilterDrivers, Txt.GroupDrivers)); }
        return list;
    }

    async Task ScanAsync(bool includeDrivers)
    {
        var id = ++_scan;
        var keep = _selected?.Entry.Id;
        IsLoading = true;
        Progress = 0;
        var progress = new Progress<(int Done, int Total, string Source)>(p =>
        {
            if (id != _scan) return;
            Progress = p.Total == 0 ? 100 : 100.0 * p.Done / p.Total;
            ProgressText = p.Source.Length > 0 ? Txt.ReadingSource(p.Source) : null;
        });
        try
        {
            var advanced = _advanced;
            var (result, off) = await Task.Run(() => (_svc.Scan(advanced, includeDrivers, progress), _svc.TurnedOff()));
            if (id != _scan) return; // another read started later (mode or filter change)
            var rows = result.Entries
                .OrderBy(e => e.Group).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(e => new StartupRowViewModel(e) { CameBack = e.Enabled == true && off.Contains(e.Id) }).ToList();
            var view = new ListCollectionView(rows) { Filter = o => Visible((StartupRowViewModel)o) };
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(StartupRowViewModel.GroupName)));
            _driversLoaded = includeDrivers;
            View = view;
            Problems = result.Problems;
            Coverage = Txt.StartupCoverage(_svc.ActiveSources(advanced, includeDrivers));
            Selected = keep is null ? null : rows.FirstOrDefault(r => r.Entry.Id == keep);
            _loaded = true;
            UpdateCount();
            _ = LoadSignersAsync(rows, id);
        }
        catch (Exception ex)
        {
            Core.Persistence.Log.Error("Startup scan failed", ex);
            if (id != _scan) return;
            Problems = new[] { Txt.StartupScanFailed(ex.Message) };
            // Drivers were not read: go back to the general filter so an empty list is not shown as if it were the result.
            if (_filter.Key == FilterDrivers && !_driversLoaded) { _filter = Filters[0]; Raise(nameof(SelectedFilter)); Refilter(); }
        }
        finally
        {
            if (id == _scan) { IsLoading = false; ProgressText = null; }
        }
    }

    bool Visible(StartupRowViewModel r)
    {
        var group = r.Entry.Group;
        var byFilter = _filter.Key switch
        {
            FilterLogon => group == StartupGroup.Logon,
            FilterTasks => group == StartupGroup.ScheduledTasks,
            FilterServices => group == StartupGroup.Services,
            FilterDrivers => group == StartupGroup.Drivers,
            FilterHooks => group == StartupGroup.Hooks,
            _ => group != StartupGroup.Drivers,
        };
        if (_hideMicrosoft && r.MicrosoftSigned) return false;
        var q = _search.Trim();
        return byFilter && (q.Length == 0 || MainViewModel.Matches(r.SearchText, q));
    }

    void Refilter()
    {
        _view.Refresh();
        UpdateCount();
    }

    void UpdateCount()
    {
        if (!_loaded) return;
        var total = _view.SourceCollection.Cast<StartupRowViewModel>().Count(r => _filter.Key == FilterDrivers || r.Entry.Group != StartupGroup.Drivers);
        CountText = Txt.EntriesCount(_view.Count, total);
    }

    bool CanToggle(bool enabled) => !_busy && !_loading && _selected?.Entry is { CanToggle: true } e && e.Enabled == enabled;

    async Task ToggleAsync(StartupRowViewModel? row, bool enable)
    {
        if (row?.Entry is not { CanToggle: true } e) return;
        var kind = e.Group switch { StartupGroup.Drivers => Txt.WordDriver, StartupGroup.Services => Txt.WordService, StartupGroup.ScheduledTasks => Txt.WordTask, _ => Txt.WordEntry };
        // Disabling something critical or part of Windows itself: applies and warns in a notification.
        var warning = enable ? null : e.CriticalReason is { } critical ? Txt.CriticalWarning(kind, critical) : e.WindowsComponent ? Txt.WindowsComponentWarning(kind) : null;
        // A service of a High-risk entry (Windows Update, the firewall) is disabled here around that entry's own confirmation: ask here.
        if (!enable && e.ServiceName is { } service && TweakEngine.HighRiskNotesForServices([service]) is { Count: > 0 } notes
            && !_confirmer.Confirm(Txt.RiskTitle(e.Name), Txt.RiskMessage(string.Join("\n\n", notes)), Txt.RiskApply)) { row.Reread(); return; }

        _busy = true;
        IsError = false;
        Message = Txt.Applying;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            if (enable && _svc.CanDelay(e)) await _svc.RemoveDelayAsync(e, enable: false); // else it would start twice
            await _svc.SetEnabledAsync(e, enable);
            Message = Txt.StartupChanged(e.Name, enable);
            if (warning is not null) Toasts.Show($"{e.Name}: {warning}", ToastKind.Warning);
        }
        catch (ElevationCancelledException ex) { Message = ex.Message; }
        catch (Exception ex)
        {
            Message = ex.Message;
            IsError = true;
        }
        finally
        {
            _busy = false;
        }
        await ScanAsync(_driversLoaded && _filter.Key == FilterDrivers); // the state shown always comes from a fresh read
    }
}
