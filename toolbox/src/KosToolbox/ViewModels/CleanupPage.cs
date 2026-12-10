using System.Windows.Input;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// Cleanup page: everything that removes things from the system, in tabs — programs and Store apps, disk usage and junk files,
/// driver packages and devices that are no longer connected. Each tab is the page that already existed.
/// </summary>
public sealed class CleanupPageViewModel : PageViewModel
{
    readonly Dictionary<string, PageViewModel> _pages;
    PageViewModel _current;

    public CleanupPageViewModel() : this(new()
    {
        ["apps"] = new AppsPageViewModel(),
        ["storage"] = new StoragePageViewModel(),
        ["drivers"] = new DriversPageViewModel(),
        ["ghosts"] = new DevicesPageViewModel(ghostsOnly: true),
    }) { }

    /// <summary>With the four tabs' pages given (a test gives ones that read nothing).</summary>
    internal CleanupPageViewModel(Dictionary<string, PageViewModel> pages) : base("cleanup", Txt.TabCleanup, "", Txt.CleanupSubtitle)
    {
        _pages = pages;
        Tabs = new[]
        {
            new GpuTab("apps", Txt.PageApps, "") { IsSelected = true }, new GpuTab("storage", Txt.PageStorage, ""),
            new GpuTab("drivers", Txt.PageDrivers, ""), new GpuTab("ghosts", Txt.TabGhostDevices, ""),
        };
        _current = _pages["apps"];
        SelectTabCommand = new RelayCommand(p => SelectTab((string)p!));
        foreach (var page in _pages.Values) page.PropertyChanged += Mirror;
        Sync();
        // The window closes the drawer on this page (Esc, its X): the tab that opened it is told.
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Drawer) && Drawer is null && _current.Drawer is not null) _current.Drawer = null; };
    }

    // The window shows the bar and the drawer of the page it displays, which is this one: they are the open tab's (whichever tab
    // changes, what is copied is the open one's).
    void Mirror(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(PendingBar) or nameof(Drawer)) Sync(); }
    void Sync() { PendingBar = _current.PendingBar; Drawer = _current.Drawer; }

    public IReadOnlyList<GpuTab> Tabs { get; }
    public ICommand SelectTabCommand { get; }
    /// <summary>The open tab (the corresponding former page).</summary>
    public PageViewModel Current { get => _current; private set => Set(ref _current, value); }
    // All tabs have their own lists that scroll by themselves.
    public override bool ScrollsItself => true;

    void SelectTab(string key)
    {
        if (!_pages.TryGetValue(key, out var page) || page == _current) return;
        foreach (var t in Tabs) t.IsSelected = t.Key == key;
        _current.OnShown(false);
        Current = page;
        Sync();
        page.OnShown(true);
        MainViewModel.Fire(page.RefreshAsync()); // real state on every visit, as the pages used to do
    }

    public override Task RefreshAsync() => _current.RefreshAsync();
    public override void OnShown(bool shown) => _current.OnShown(shown);
}
