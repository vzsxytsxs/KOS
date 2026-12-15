using System.IO;
using System.Diagnostics;
using System.Windows.Input;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

public abstract class PageViewModel(string key, string title, string glyph, string subtitle) : ObservableObject
{
    PendingBar? _pending;
    object? _drawer;

    public string Key { get; } = key;
    public string Title { get; } = title;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Title;
    public string Glyph { get; } = glyph;
    /// <summary>Drawn icon (Path data) for when the icon font has no suitable one; null = uses the Glyph.</summary>
    public virtual string? IconPath => null;
    public string Subtitle { get; } = subtitle;
    /// <summary>The page has its own scrollable (virtualized) list; the window does not scroll the whole page.</summary>
    public virtual bool ScrollsItself => false;
    public virtual Task RefreshAsync() => Task.CompletedTask;
    /// <summary>The page's own button in the window header, next to refresh; null = none.</summary>
    public virtual ICommand? HeaderCommand => null;
    public virtual string? HeaderGlyph => null;
    public virtual string? HeaderTooltip => null;
    /// <summary>A KOS app's master switch, in its window header (AppWindow); null = none. Raise MasterOn and MasterText when they change.</summary>
    public virtual ICommand? MasterCommand => null;
    public virtual bool MasterOn => false;
    public virtual string? MasterText => null;
    public virtual string? MasterTooltip => null;
    /// <summary>The page became (or stopped being) the one displayed; used for periodic reads only while visible.</summary>
    public virtual void OnShown(bool shown) { }
    /// <summary>The tabs this page is one of, when its sidebar entry holds more than one page; null = the entry is this page alone.</summary>
    public PageTabsViewModel? PageTabs { get; internal set; }
    /// <summary>The sidebar entry this page shows under (itself, or the first of its tabs): the row marked and the title in the window's header.</summary>
    public PageViewModel NavPage => PageTabs?.Tabs[0].Page ?? this;
    /// <summary>The bar at the window's foot while changes wait to be applied (the page sets its Count); null = the page applies at once.</summary>
    public PendingBar? PendingBar { get => _pending; protected set => Set(ref _pending, value); }
    /// <summary>Gives the page its pending bar, with the app's words (or the page's own for the count and for Apply).</summary>
    protected PendingBar UsePending(Func<Task> apply, Action discard, Func<int, string>? text = null, string? applyText = null) =>
        PendingBar = new PendingBar(text ?? Txt.ChangesNotApplied, Txt.Discard, applyText ?? Txt.Apply, apply, discard);
    /// <summary>What the drawer at the window's right shows (a view model with its DataTemplate); null = closed. Esc closes it.</summary>
    public object? Drawer { get => _drawer; set => Set(ref _drawer, value); }
}

public sealed class GroupViewModel : ObservableObject
{
    bool _isExpanded = true;

    public GroupViewModel(string title, IReadOnlyList<ICatalogItem> items)
    {
        Title = Txt.CatalogHeading(title);
        Items = _shown = items;
        // The header follows its own rows, on every page that shows a group (Tweaks, GPU, Services, Power). Weakly: the search
        // results build new groups over the same rows at each query, and a row must not keep every one of them alive.
        foreach (var t in items.OfType<TweakViewModel>())
            System.ComponentModel.PropertyChangedEventManager.AddHandler(t, RowChanged, nameof(TweakViewModel.NotKosValue));
    }

    void RowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Raise(nameof(CountText));

    /// <summary>The catalog group's English key, shown in the language (Txt.CatalogHeading); pages group and order by the key.</summary>
    public string Title { get; }
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Title;
    public IReadOnlyList<ICatalogItem> Items { get; }
    IReadOnlyList<ICatalogItem> _shown;
    /// <summary>The rows a filter of the page leaves (all of them without one); a group with none is not drawn.</summary>
    public IReadOnlyList<ICatalogItem> Shown { get => _shown; private set { if (Set(ref _shown, value)) Raise(nameof(IsVisible)); } }
    public bool IsVisible => _shown.Count > 0;
    internal void Show(Func<ICatalogItem, bool> filter) => Shown = Items.Where(filter).ToList();
    /// <summary>On the right of the group's card header: "6 settings", or how many of them are not at the KOS value.</summary>
    public string CountText => Summary ?? (Items.Count(CatalogFilter.NotKos) is > 0 and var n ? Core.Text.Txt.SettingsNotKos(n) : Core.Text.Txt.SettingsCount(Items.Count));
    /// <summary>The header's right side for a group whose rows are not settings ("2 actions"); null = the count of settings.</summary>
    public string? Summary { get; init; }
    public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
}

public sealed record TabViewModel(string Title, IReadOnlyList<GroupViewModel> Groups);

/// <summary>A chip of a page's filter row: its name with how many rows it shows.</summary>
public class CountChip(string key, Func<int, string> text) : ObservableObject
{
    int _count;
    public string Key { get; } = key;
    public int Count { get => _count; set { if (Set(ref _count, value)) Raise(nameof(Text)); } }
    public string Text => text(_count);
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Text;
}

/// <summary>A tab that says how many things are in it ("Updates 2"); with none, its name alone. The tab mold shows Title.</summary>
public sealed class CountTab : CountChip
{
    public CountTab(string key, string title) : base(key, n => n > 0 ? $"{title} {n}" : title) =>
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Text)) Raise(nameof(Title)); };
    public string Title => Text;
}

/// <summary>A filter of the Tweaks page, over what its rows already read (nothing new is checked): its name with how many rows of the
/// tab it shows.</summary>
public sealed class CatalogFilter(string key, Func<int, string> text, Func<ICatalogItem, bool> shows) : CountChip(key, text)
{
    public Func<ICatalogItem, bool> Shows { get; } = shows;

    internal static bool NotKos(ICatalogItem i) => i is TweakViewModel { NotKosValue: true };
    internal static bool Restart(ICatalogItem i) => i is TweakViewModel { RebootPending: true };
}

/// <summary>Page generated from the catalog: tabs → expandable groups → cards.</summary>
public sealed class CatalogPageViewModel : PageViewModel
{
    TabViewModel? _selectedTab;
    bool _refreshing;

    public CatalogPageViewModel(string key, string title, string glyph, string subtitle,
        IEnumerable<ICatalogItem> items, Func<ICatalogItem, string>? groupOf = null, bool singleTab = false)
        : base(key, title, glyph, subtitle)
    {
        groupOf ??= i => i.Group ?? "";
        Items = items.ToList();
        Tabs = Items.GroupBy(i => singleTab ? "" : i.Tab ?? "")
            .OrderBy(t => Array.IndexOf(Core.Catalog.Pages.WindowsTabs, t.Key))
            .Select(t => new TabViewModel(Txt.CatalogHeading(t.Key), t.GroupBy(groupOf).OrderBy(g => GroupRank(g.Key))
                .Select(g => new GroupViewModel(g.Key, g.ToList())).ToList()))
            .ToList();
        _selectedTab = Tabs.FirstOrDefault();
        ApplyKosDefaultsCommand = new AsyncCommand(ApplyKosDefaultsAsync);
        Filters =
        [
            new("all", Core.Text.Txt.CatalogFilterAll, _ => true),
            new("changed", Core.Text.Txt.CatalogFilterNotKos, CatalogFilter.NotKos),
            new("restart", Core.Text.Txt.CatalogFilterRestart, CatalogFilter.Restart),
        ];
        _filter = Filters[0];
        ShowFilters = !singleTab && HasKosDefaults;
        // The counts follow the rows as they are read and changed; the rows shown change only with the filter or the tab.
        // Only the page that shows the filters listens (it is built once; the search results are built at each query).
        if (ShowFilters)
            foreach (var tab in Tabs)
                foreach (var t in tab.Groups.SelectMany(g => g.Items).OfType<TweakViewModel>())
                    t.PropertyChanged += (_, e) =>
                    {
                        if ((e.PropertyName is nameof(TweakViewModel.NotKosValue) or nameof(TweakViewModel.RebootPending)) && ReferenceEquals(tab, _selectedTab)) Count();
                    };
        Count();
    }

    CatalogFilter _filter;
    /// <summary>All, Not the KOS value, Waiting for restart: each with its count on the chosen tab.</summary>
    public IReadOnlyList<CatalogFilter> Filters { get; }
    public bool ShowFilters { get; }
    // The chip list tries to clear the selection when its items change: a null is not a filter.
    public CatalogFilter SelectedFilter { get => _filter; set { if (value is not null && Set(ref _filter, value)) Filter(); } }
    /// <summary>The filter leaves no row on this tab.</summary>
    public bool NothingShown => Items.Count > 0 && _selectedTab is { } tab && !tab.Groups.Any(g => g.IsVisible);

    void Count()
    {
        foreach (var f in Filters) f.Count = _selectedTab?.Groups.Sum(g => g.Items.Count(f.Shows)) ?? 0;
    }

    void Filter()
    {
        foreach (var g in Tabs.SelectMany(t => t.Groups)) g.Show(_filter.Shows);
        Raise(nameof(NothingShown));
    }

    static int GroupRank(string group) => Array.IndexOf(Core.Catalog.Pages.WindowsGroups, group) is var i and >= 0 ? i : int.MaxValue;

    public IReadOnlyList<ICatalogItem> Items { get; }
    public IReadOnlyList<TabViewModel> Tabs { get; }
    public bool HasTabs => Tabs.Count > 1;
    public bool IsEmpty => Items.Count == 0;
    // The tab list is reused across pages and tries to reset the selection when ItemsSource changes.
    public TabViewModel? SelectedTab { get => _selectedTab; set { if (value is not null && Set(ref _selectedTab, value)) { Count(); Filter(); } } }

    IEnumerable<TweakViewModel> Tweaks => Items.OfType<TweakViewModel>();
    public bool HasKosDefaults => Tweaks.Any(t => t.KosDefault is not null);
    public ICommand ApplyKosDefaultsCommand { get; }

    public override async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try { foreach (var item in Items) await item.RefreshAsync(); }
        finally { _refreshing = false; }
    }

    public async Task EnsureLoadedAsync()
    {
        foreach (var item in Items) await item.EnsureLoadedAsync();
    }

    async Task ApplyKosDefaultsAsync()
    {
        await EnsureLoadedAsync();
        var todo = Tweaks.Where(t => t.KosDefault is { } d && t.CanChange
            && !(t.State is { Status: TweakStatus.Matched } s && s.Option == d)).ToList();
        if (todo.Count == 0)
        {
            Toasts.Show(Txt.KosDefaultsNothing, ToastKind.Info);
            return;
        }
        var ok = 0;
        var warned = new List<string>(); // a single warning at the end, instead of one per tweak
        foreach (var t in todo)
        {
            if (!await t.ApplyAsync(t.KosDefault!, warn: false)) continue;
            ok++;
            if (t.NeedsWarning(t.KosDefault)) warned.Add(t.Name);
        }
        Toasts.Show(Txt.KosDefaultsResult(ok, todo.Count), ok == todo.Count ? ToastKind.Success : ToastKind.Error);
        if (warned.Count > 0) Toasts.Show(Txt.KosDefaultsWarned(warned), ToastKind.Warning);
    }
}

public enum HomeLevel { Muted, Normal, Warning, Error }

/// <summary>A line of Home's state card: what it is about and what it says now; a click opens its section under it. Lines with nothing to say are hidden.</summary>
public sealed class HomeSystemRow(string key, string name, HomeViewModel home) : ObservableObject
{
    string _sub = "";
    HomeLevel _level;
    bool _visible, _open;

    public string Key => key;
    public string Name => name;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    public HomeViewModel Home => home;
    public string Sub { get => _sub; set => Set(ref _sub, value); }
    /// <summary>The colour of its dot: warning and error brushes only for warnings and errors.</summary>
    public HomeLevel Level { get => _level; set => Set(ref _level, value); }
    public bool IsVisible { get => _visible; set => Set(ref _visible, value); }
    public bool IsOpen { get => _open; set => Set(ref _open, value); }
    /// <summary>Counted in the card's sentence: a warning, an error, a restart that waits or a KOS update (not a line that only says all is well).</summary>
    public bool NeedsALook => IsVisible && (Level >= HomeLevel.Warning || Key is "pending" or "update");
}

/// <summary>Home › Overview: what needs a look first (each line opens its section in place), the live tiles (a click opens Home › Hardware on
/// that device), the last gamemode session and the games played last. The hardware's details are Home › Hardware, over this same object.</summary>
public sealed partial class HomeViewModel : PageViewModel
{
    IReadOnlyList<string> _pending = Array.Empty<string>();
    PostSetupReport? _postSetup;
    string? _kosNotice, _kosCheckedFor, _lastSession;
    object? _selection, _inspector;
    IReadOnlyList<GameTile> _recent = Array.Empty<GameTile>();

    public HomeViewModel() : base("home", Txt.PageHome, "", Txt.PageHomeSubtitle)
    {
        RestartCommand = new RelayCommand(Restart);
        OpenPostSetupCommand = new RelayCommand(() =>
        {
            if (_postSetup is { } p && Directory.Exists(p.Folder))
                Process.Start(new ProcessStartInfo("explorer.exe", ProcessRunner.Quote(p.Folder)) { UseShellExecute = true })?.Dispose();
        });
        OpenKosStateCommand = new RelayCommand(() => KosStatePageViewModel.Open?.Invoke());
        SelectCommand = new RelayCommand(p => { if (p is not null) Select(p); });
        OpenHardwareCommand = new RelayCommand(p => { if (p is not null) Select(p); OpenHardware?.Invoke(); });
        OpenGameCommand = new RelayCommand(p => { if (p is GameTile t) OpenGame?.Invoke(t.Game.Id); });
        OpenGamesCommand = new RelayCommand(() => OpenGames?.Invoke());
        OpenEveryGameCommand = new RelayCommand(() => GamesPageViewModel.OpenEveryGame?.Invoke("performance"));
        Logs = new LogStatusViewModel();
        Logs.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(LogStatusViewModel.HasProblem)) UpdateSystemRows(); };
        Update.PropertyChanged += (_, _) => UpdateSystemRows();
        AntiCheat.PropertyChanged += (_, _) => UpdateSystemRows();
        BootGuard.Dismissed += UpdateSystemRows;
        SystemRows = new[]
        {
            new HomeSystemRow("bootguard", Txt.BootGuardHomeTitle, this),
            new HomeSystemRow("update", Txt.UpdateHomeTitle, this), new HomeSystemRow("kos", Txt.KosHomeTitle, this), new HomeSystemRow("post", Txt.PostSetupTitle, this),
            new HomeSystemRow("anticheat", Txt.AntiCheatTitle, this),
            new HomeSystemRow("pending", Txt.HomePendingTitle, this), new HomeSystemRow("logs", Txt.LogProblemTitle, this),
        };
        InitLive();
        UpdateSystemRows();
        Select(Cpu);
    }

    public IReadOnlyList<HomeSystemRow> SystemRows { get; }
    /// <summary>The state card's sentence: how many lines need a look.</summary>
    public string StateTitle => Txt.HomeLook(LookCount);
    public int LookCount => SystemRows.Count(r => r.NeedsALook);
    /// <summary>Home › Hardware: the chosen device's graph, figures and details.</summary>
    public object? Inspector { get => _inspector; private set => Set(ref _inspector, value); }
    public ICommand SelectCommand { get; }
    /// <summary>A live tile of Overview: Home › Hardware, on that device.</summary>
    public ICommand OpenHardwareCommand { get; }
    public ICommand OpenGameCommand { get; }
    public ICommand OpenGamesCommand { get; }
    public ICommand OpenEveryGameCommand { get; }
    /// <summary>Set by the window: where the cards' clicks go (another page of the Toolbox).</summary>
    internal Action? OpenHardware { get; set; }
    internal Action<string>? OpenGame { get; set; }
    internal Action? OpenGames { get; set; }
    /// <summary>The games played last and the last gamemode session's line, from the Games page (the engine's library file and the history file: nothing is scanned).</summary>
    internal Func<Task<(IReadOnlyList<GameTile> Recent, string? LastSession)>>? GamesSource { get; set; }
    public IReadOnlyList<GameTile> RecentGames { get => _recent; private set { Set(ref _recent, value); Raise(nameof(HasRecentGames)); } }
    public bool HasRecentGames => _recent.Count > 0;
    public string LastSession { get => _lastSession ?? Txt.HomeNoSession; private set => Set(ref _lastSession, value); }

    async Task LoadGamesAsync()
    {
        if (GamesSource is null) return;
        (RecentGames, LastSession) = await GamesSource();
    }

    /// <summary>A device's tile; its details are read in the background (cached, except disks).</summary>
    internal void Select(object item)
    {
        if (ReferenceEquals(item, _selection) || item is not MonitorCard card) return;
        _selection = item;
        foreach (var c in Hardware.Concat(Resources)) c.IsSelected = ReferenceEquals(c, item);
        var inspector = new HardwareInspector(card);
        Inspector = inspector;
        if (card.LoadDetail is { } load) MainViewModel.Fire(LoadDetailAsync(inspector, load));
    }

    async Task LoadDetailAsync(HardwareInspector inspector, Func<Task<HardwareDetail?>> load)
    {
        var detail = await load();
        if (ReferenceEquals(Inspector, inspector)) inspector.Detail = detail; // another row may have been chosen meanwhile
    }

    void UpdateSystemRows()
    {
        void Row(string key, bool visible, string sub, HomeLevel level)
        {
            var r = SystemRows.First(x => x.Key == key);
            (r.IsVisible, r.Sub, r.Level) = (visible, sub, level);
        }
        Row("bootguard", BootGuard.ShowUndone, BootGuard.UndoneText, HomeLevel.Warning);
        Row("update", Update.ShowRow, Update.AskPending ? Txt.UpdateAskTitle : Update.Status, Update.IsError ? HomeLevel.Warning : HomeLevel.Normal);
        Row("kos", ShowKosNotice, _kosNotice ?? "", HomeLevel.Warning);
        Row("post", ShowPostSetup, _postSetup?.Summary ?? "", _postSetup is { Errors: > 0 } ? HomeLevel.Error : HomeLevel.Warning);
        Row("anticheat", true, AntiCheat.Sub, AntiCheat.Level);
        Row("pending", HasPending, Txt.HomePending(_pending.Count), HomeLevel.Normal);
        Row("logs", Logs.HasProblem, Logs.Problem ?? "", HomeLevel.Warning);
        Raise(nameof(LookCount));
        Raise(nameof(StateTitle));
    }

    public IReadOnlyList<string> Pending { get => _pending; private set { Set(ref _pending, value); Raise(nameof(HasPending)); } }
    public bool HasPending => _pending.Count > 0;
    /// <summary>Latest KOS post-install; Home only shows the card when there are warnings or errors.</summary>
    public PostSetupReport? PostSetup { get => _postSetup; private set { Set(ref _postSetup, value); Raise(nameof(ShowPostSetup)); } }
    public bool ShowPostSetup => _postSetup?.HasProblems == true;
    public LogStatusViewModel Logs { get; }
    public ICommand RestartCommand { get; }
    public ICommand OpenPostSetupCommand { get; }
    /// <summary>After a Windows update (a new build or update number): how many KOS items it put back; null = nothing to say.</summary>
    public string? KosNotice { get => _kosNotice; private set { Set(ref _kosNotice, value); Raise(nameof(ShowKosNotice)); } }
    public bool ShowKosNotice => _kosNotice is not null;
    /// <summary>Boot safety net: the last undo (what and why) until dismissed.</summary>
    public BootGuardViewModel BootGuard => BootGuardViewModel.Shared;
    public ICommand OpenKosStateCommand { get; }
    /// <summary>KOS updates (opt-in): the row is shown only when there is an update or a refused release.</summary>
    public UpdateViewModel Update => UpdateViewModel.Shared;
    /// <summary>Anti-cheat compatibility: the read-only check (run in both profiles whenever Home opens) and the switch.</summary>
    public AntiCheatViewModel AntiCheat { get; } = new(switchTweak: KosCatalog.Find(AntiCheatCompat.TweakId) is { } t ? new TweakViewModel(t) : null);

    public override async Task RefreshAsync()
    {
        MainViewModel.Fire(LoadGamesAsync()); // beside the rest: the cards fill in when the two files are read
        var (pending, postSetup) = await Task.Run(() =>
        {
            var names = TweakEngine.Instance.Pending.Current().Keys
                .Select(id => KosCatalog.Find(id)?.Name ?? KosCatalog.Actions.FirstOrDefault(a => a.Id == id)?.Name ?? id)
                .Select(Txt.ChangedByToolbox);
            List<string> windows;
            try { windows = SystemSummary.WindowsRebootReasons(); }
            catch (Exception ex) { windows = new() { Txt.RebootCheckFailed(ex.Message) }; }
            PostSetupReport? report = null;
            try { report = PostSetupLog.Latest(); }
            catch (Exception ex) { Log.Warn($"Home: reading the post-setup logs failed: {ex.Message}"); }
            return (names.Concat(windows).ToList(), report);
        });
        Pending = pending;
        PostSetup = postSetup;
        KosNotice = await KosNoticeAsync();
        BootGuard.Refresh();
        UpdateSystemRows();
        await AntiCheat.RunAsync(); // read-only, in Basic and Advanced alike
    }

    /// <summary>
    /// Read-only KOS check, once per build in this run, when Windows isn't at the build of the last check on the KOS state page.
    /// The notice stays until that page checks again; with nothing put back, this build counts as checked.
    /// </summary>
    async Task<string?> KosNoticeAsync()
    {
        try
        {
            var windows = await Task.Run(KosSnapshots.WindowsBuild); // reads the installed updates: off the UI thread
            var now = KosSnapshots.BuildText(windows);
            var last = AppSettings.Current.KosCheckedBuild;
            // the build, or an update installed without a new build (servicing stack, .NET): compared with the last check's
            var since = KosUpdates.Since(new KosWindowsBuild { Build = last, Updates = AppSettings.Current.KosCheckedUpdates }, windows);
            if (now is null || last is not null && since is null) return null;
            var key = $"{now}|{string.Join(",", windows.Updates ?? new())}";
            if (_kosCheckedFor == key) return _kosNotice;
            _kosCheckedFor = key;
            var report = await Task.Run(() => KosCheck.Run());
            var count = report.Items.Count(i => i.Section != KosSection.Toolbox);
            if (count == 0)
            {
                AppSettings.Current.KosCheckedBuild = now;
                AppSettings.Current.KosCheckedUpdates = windows.Updates;
                AppSettings.Current.Save();
                return null;
            }
            // Before the first check, the build the last good state (or the setup's baseline) was saved on.
            var before = last ?? KosSnapshots.BuildText((report.MachineReference ?? report.UserReference)?.Snapshot.Windows);
            return Txt.KosHomeNotice(before == now ? null : before, now, count);
        }
        catch (Exception ex)
        {
            Log.Warn($"Home: the KOS state check failed: {ex.Message}");
            return null;
        }
    }

    void Restart()
    {
        Log.Info("Restart requested by the user.");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
    }
}

/// <summary>State of the log: an English warning when it cannot be written, and the two log folders (the normal Toolbox's and the administrator tasks').</summary>
public sealed class LogStatusViewModel : ObservableObject
{
    public LogStatusViewModel()
    {
        Log.ProblemChanged += () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => { Raise(nameof(Problem)); Raise(nameof(HasProblem)); });
        OpenUserCommand = new RelayCommand(() => Open(UserDirectory));
        OpenElevatedCommand = new RelayCommand(() => Open(ElevatedDirectory));
    }

    /// <summary>The folder this process writes.</summary>
    public string Directory => Log.Directory;
    /// <summary>The normal (not elevated) Toolbox's log, in the user's profile.</summary>
    public string UserDirectory => Log.UserDirectory;
    /// <summary>What elevated processes write (administrator tasks, Firewall, Equalizer, the engine): only administrators can change it.</summary>
    public string ElevatedDirectory => Log.ElevatedDirectory;
    public string? Problem => Log.Problem;
    public bool HasProblem => Log.Problem is not null;
    public ICommand OpenUserCommand { get; }
    public ICommand OpenElevatedCommand { get; }

    static void Open(string directory)
    {
        if (!System.IO.Directory.Exists(directory)) { Toasts.Show(Txt.FolderNotFound(directory), ToastKind.Error); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", ProcessRunner.Quote(directory)) { UseShellExecute = true })?.Dispose();
    }
}

/// <summary>Binary preference of the toolbox itself: a switch when it is on or off, the segmented control when its two choices have names (the language).</summary>
public sealed class PreferenceViewModel : ObservableObject
{
    public PreferenceViewModel(string name, string description, Func<bool> get, Action<bool> set, string? offLabel = null, string? onLabel = null)
    {
        Name = name;
        Description = description;
        Options = new[] { new OptionItem(Tweak.Off, offLabel ?? Txt.Disabled), new OptionItem(Tweak.On, onLabel ?? Txt.Enabled) };
        SelectCommand = new RelayCommand(p =>
        {
            set((string)p! == Tweak.On);
            AppSettings.Current.Save();
            Sync(get());
        });
        IsSwitch = offLabel is null && onLabel is null;
        ToggleCommand = new RelayCommand(() => SelectCommand.Execute(IsOn ? Tweak.Off : Tweak.On));
        Sync(get());
    }

    public string Name { get; }
    public string Description { get; }
    public IReadOnlyList<OptionItem> Options { get; }
    public ICommand SelectCommand { get; }
    public bool IsSwitch { get; }
    /// <summary>What was read back after the last change: once the command ends the switch shows this, whatever the click did.</summary>
    public bool IsOn => Options[1].IsSelected;
    public ICommand ToggleCommand { get; }

    void Sync(bool on) { Options[0].IsSelected = !on; Options[1].IsSelected = on; Raise(nameof(IsOn)); }
}

/// <summary>A change in Settings › Change history: what changed, the option before and after, the values in the tooltip, and Undo.</summary>
public sealed class HistoryRowViewModel
{
    public HistoryRowViewModel(HistoryEntry e, bool latest, Func<HistoryEntry, Task> undo)
    {
        var tweak = KosCatalog.Find(e.TweakId);
        string Label(string? key, string fallback) => tweak?.Options.FirstOrDefault(o => o.Key == key)?.Label ?? fallback;
        Time = e.At.ToString("g");
        Name = tweak?.Name ?? e.TweakId;
        Change = e.Option is null ? $"{Txt.HistoryRestoredValues} → {Label(e.After, Txt.Partial)}"
            : $"{Label(e.Before.Option, Txt.HistoryCustom)} → {Label(e.Option, e.Option)}";
        Note = e.Confirmed ? null : Txt.HistoryNotConfirmed;
        // Only the values that changed, by their display name.
        var values = tweak?.Specs.Select(s => s.Setting)
            .Where(s => (e.Before.Values.ContainsKey(s.Key) || e.AfterValues.ContainsKey(s.Key))
                        && e.Before.Values.GetValueOrDefault(s.Key) != e.AfterValues.GetValueOrDefault(s.Key))
            .Select(s => $"{s.Display}: {e.Before.Values.GetValueOrDefault(s.Key) ?? Txt.HistoryAbsent} → {e.AfterValues.GetValueOrDefault(s.Key) ?? Txt.HistoryAbsent}")
            .ToList();
        Values = values is { Count: > 0 } ? string.Join("\n", values) : null;
        CanUndo = latest && tweak is not null;
        UndoCommand = new AsyncCommand(() => undo(e));
    }

    public string Time { get; }
    public string Name { get; }
    public string Change { get; }
    public string? Note { get; }
    public string? Values { get; }
    public bool CanUndo { get; }
    public ICommand UndoCommand { get; }
}

public sealed class SettingsViewModel : PageViewModel
{
    public SettingsViewModel() : base("settings", Txt.PageSettings, "", Txt.PageSettingsSubtitle)
    {
        var s = AppSettings.Current;
        Preferences = new[]
        {
            new PreferenceViewModel(Txt.PrefAnimations, Txt.PrefAnimationsDetail, () => s.EnableAnimations, v => s.EnableAnimations = v),
            new PreferenceViewModel(Txt.PrefMemoryRead, Txt.PrefMemoryReadDetail, () => s.ReadMemoryOnStart, v => s.ReadMemoryOnStart = v),
            new PreferenceViewModel(Txt.PrefUpdates, Txt.PrefUpdatesDetail, () => UpdateViewModel.Shared.Enabled, v => UpdateViewModel.Shared.Enabled = v),
            new PreferenceViewModel(Txt.PrefLanguage, Txt.PrefLanguageDetail, UiLanguage.ReadSaved, SaveLanguage, Txt.LanguageEnglish, Txt.LanguagePortuguese),
        };
        Logs = new LogStatusViewModel();
        OpenDataCommand = new RelayCommand(() =>
        {
            Directory.CreateDirectory(AppPaths.DataRoot);
            Process.Start(new ProcessStartInfo("explorer.exe", ProcessRunner.Quote(AppPaths.DataRoot)) { UseShellExecute = true })?.Dispose();
        });
        RestartAsAdminCommand = new RelayCommand(RestartAsAdmin);
        OpenGitHubCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(GitHubUrl) { UseShellExecute = true })?.Dispose());
        OpenFirstBootCommand = new AsyncCommand(async () =>
            new Views.FirstBootWindow { DataContext = await FirstBootViewModel.CreateAsync(new FirstBootServices()), Owner = System.Windows.Application.Current.MainWindow }.ShowDialog()); // modal: one at a time
        OpenWhatsNewCommand = new RelayCommand(() => Views.WhatsNewWindow.ShowOver(System.Windows.Application.Current.MainWindow));
    }

    /// <summary>Opens What's new again (it opens by itself once per newer content).</summary>
    public ICommand OpenWhatsNewCommand { get; }

    /// <summary>Saves the language for every KOS app of this user; this window keeps its language until it is reopened.</summary>
    internal static void SaveLanguage(bool portuguese)
    {
        try { UiLanguage.Save(portuguese); Toasts.Show(Txt.LanguageSaved, ToastKind.Success); }
        catch (Exception ex) { Log.Warn($"Language not saved: {ex.Message}"); Toasts.Show(Txt.LanguageNotSaved(ex.Message), ToastKind.Error); }
    }

    /// <summary>Opens the first-boot assistant again (it opens by itself only once).</summary>
    public ICommand OpenFirstBootCommand { get; }

    /// <summary>The Logs and saved states row: where each folder is, as the tooltip of its button.</summary>
    public string UserLogsTip => string.Format(Txt.LogsUserFormat, Logs.UserDirectory);
    public string ElevatedLogsTip => string.Format(Txt.LogsElevatedFormat, Logs.ElevatedDirectory);

    public const string GitHubUrl = "https://github.com/vzsxytsxs";
    /// <summary>KOS updates: the status line and <i>Check now</i> (the switch is the first preference).</summary>
    public UpdateViewModel Update => UpdateViewModel.Shared;
    const int Shown = 40;
    IReadOnlyList<HistoryRowViewModel> _history = Array.Empty<HistoryRowViewModel>();
    string? _historyMore;

    /// <summary>The latest changes, newest first.</summary>
    public IReadOnlyList<HistoryRowViewModel> History { get => _history; private set { Set(ref _history, value); Raise(nameof(HistoryIsEmpty)); } }
    public bool HistoryIsEmpty => _history.Count == 0;
    public string? HistoryMore { get => _historyMore; private set => Set(ref _historyMore, value); }

    public override async Task RefreshAsync()
    {
        BootGuard.Refresh();
        var all = await Task.Run(TweakEngine.Instance.History.Load);
        History = all.AsEnumerable().Reverse().Take(Shown).Select(e => new HistoryRowViewModel(e, ChangeHistory.IsLatest(all, e), UndoAsync)).ToList();
        HistoryMore = all.Count > Shown ? Txt.HistoryMore(all.Count - Shown) : null;
    }

    async Task UndoAsync(HistoryEntry entry)
    {
        // Checked before queueing: a change still running could leave other values than the ones undo compares.
        if (TweakEngine.Instance.IsBusy) { Toasts.Show(Txt.ChangeInProgress, ToastKind.Warning); return; }
        if (KosCatalog.Find(entry.TweakId) is not { } tweak) { Toasts.Show(Txt.HistoryNotInCatalog, ToastKind.Error); return; }
        var r = await UndoConfirmedAsync(TweakEngine.Instance, tweak, entry, new DialogRiskConfirmer());
        if (r is null) return; // declined: nothing changed
        Toasts.Show($"{tweak.Name}: {r.Message}", r.Success ? ToastKind.Success : ToastKind.Error);
        if (r.Success && TweakViewModel.WarningFor(tweak, entry.Before.Option) is { } note) Toasts.Show($"{tweak.Name}: {note}", ToastKind.Warning);
        await RefreshAsync();
    }

    /// <summary>Undoes a change after asking, when the state it puts back is a risky one. Null when the user declined (nothing was changed).</summary>
    internal static async Task<OperationResult?> UndoConfirmedAsync(TweakEngine engine, Tweak tweak, HistoryEntry entry, IRiskConfirmer confirmer)
    {
        if (TweakEngine.ConfirmationFor(tweak, entry) is { } consequence
            && !confirmer.Confirm(Txt.RiskTitle(tweak.Name), Txt.RiskMessage(consequence), Txt.RiskApply)) return null;
        return await engine.UndoAsync(tweak, entry, confirmed: true);
    }

    public IReadOnlyList<PreferenceViewModel> Preferences { get; }
    /// <summary>Boot safety net: what waits for a good start, the confirm time and the recovery command.</summary>
    public BootGuardViewModel BootGuard => BootGuardViewModel.Shared;
    /// <summary>Export / import a .kosprofile.</summary>
    public ProfilesViewModel Profiles { get; } = new();
    public LogStatusViewModel Logs { get; }
    public string Version => Txt.VersionText(typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3));
    public string DataText => Txt.DataFolderDetail(AppPaths.DataRoot);
    public string ScriptsText => Txt.ScriptsFolder(ScriptRef.Root);
    /// <summary>KOS version and the post-install (moved out of Home).</summary>
    public IReadOnlyList<InfoRow> KosInfo => SystemSummary.KosRows();
    public bool ShowLocationWarning => !Elevation.InProtectedFolder;
    public bool CanRestartAsAdmin => !Elevation.IsAdmin;
    public ICommand OpenDataCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    public ICommand OpenGitHubCommand { get; }

    internal static void RestartAsAdmin()
    {
        if (TweakEngine.Instance.IsBusy) { Toasts.Show(Txt.ChangeInProgress, ToastKind.Warning); return; }
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Views.SingleInstance.Release(); // the new copy may start before this one has closed
            System.Windows.Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* UAC cancelled: stays as it is */ }
    }
}

/// <summary>Settings › History: the change history with Undo, as a tab of Settings over the same view model.</summary>
public sealed class SettingsHistoryViewModel(SettingsViewModel settings) : PageViewModel("history", Txt.PageHistory, "", Txt.HistoryDetail)
{
    public SettingsViewModel Settings => settings;
    public override Task RefreshAsync() => settings.RefreshAsync();
}

/// <summary>Settings › About: the version, the KOS rows and the link, as a tab of Settings over the same view model.</summary>
public sealed class SettingsAboutViewModel(SettingsViewModel settings) : PageViewModel("about", Txt.SectionAbout, "", "")
{
    public SettingsViewModel Settings => settings;
}
