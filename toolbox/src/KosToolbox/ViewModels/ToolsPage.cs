using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tools;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

public sealed class ToolProgramViewModel(ToolProgram program) : ObservableObject
{
    ImageSource? _icon;
    bool _iconRequested;

    public ToolProgram Program { get; } = program;
    public string Name => Program.Name;
    public string? Description => Program.Description;
    public string? Problem => Program.Problem;
    public bool HasProblem => Program.Problem is not null;
    public string Path => Program.Path;
    public string SearchText => $"{Name} {Description} {System.IO.Path.GetFileName(Path)}";
    /// <summary>The tile's second line: why it can't be opened, else what it is.</summary>
    public string? Status => Problem ?? Description;
    public override string ToString() => Name; // what UI Automation reads for the tile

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
        _icon = await IconCache.GetAsync(Program.IconPath, large: true);
        if (_icon is not null) Raise(nameof(Icon));
    }
}

/// <summary>A program of the Tools page catalog: downloaded through the elevated process when it is pinned, otherwise its official page opens.</summary>
public sealed class ToolOfferViewModel(DownloadEntry entry) : ObservableObject
{
    bool _present, _busy, _clicked, _removable;
    public DownloadEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public string? Description => Entry.Note;
    public string? Version => Entry.Version;
    public bool CanDownload => ToolCatalog.Unavailable(Entry) is null;
    public string ActionText => !CanDownload ? Txt.ToolOfficialPage : IsPresent ? Txt.ToolRemove : Txt.ToolDownload;
    /// <summary>Downloaded by KOS Toolbox: a folder that was already there has no action.</summary>
    public bool IsRemovable { get => _removable; set { if (Set(ref _removable, value)) Raise(nameof(ShowAction)); } }
    public bool ShowAction => !(IsPresent && CanDownload && !IsRemovable);
    public bool IsPresent { get => _present; set { if (Set(ref _present, value)) { Raise(nameof(ActionText)); Raise(nameof(Status)); Raise(nameof(ShowAction)); } } }
    /// <summary>Set on a download click: a program its developer didn't sign says so on its tile.</summary>
    public void Clicked() { _clicked = true; Raise(nameof(Status)); }
    /// <summary>The tile's second line: that it isn't signed (after a click), that it is already in the tools folder, else what it is.</summary>
    public string? Status => _clicked && Entry.Publisher is null && CanDownload ? Txt.ToolNotSigned : IsPresent ? Txt.ToolInstalledBadge : Description;
    public override string ToString() => Name;
    public bool IsBusy { get => _busy; set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); } }
}

/// <summary>
/// Tools page: the programs in the KOS tools folder (they only open on a user click) and the catalog maintenance tab.
/// </summary>
public sealed class ToolsPageViewModel : PageViewModel
{
    const string ProgramsTab = "programs", GetTab = "get", MaintenanceTab = "maintenance";
    List<ToolProgramViewModel> _all = new();
    IReadOnlyList<ToolProgramViewModel> _programs = Array.Empty<ToolProgramViewModel>();
    string _search = "";
    string? _error;
    bool _loading, _loaded;
    CountTab _tab;

    public ToolsPageViewModel(IEnumerable<ICatalogItem> maintenance) : base("tools", Txt.PageTools, "", Txt.PageToolsSubtitle)
    {
        // System and Fixes first and open; the others closed. A group says how many actions it has.
        Maintenance = maintenance.GroupBy(i => i.Group ?? "").OrderBy(g => OpenGroups.Contains(g.Key) ? 0 : 1)
            .Select(g => new GroupViewModel(g.Key, g.ToList()) { Summary = Txt.ActionsCount(g.Count()), IsExpanded = OpenGroups.Contains(g.Key) }).ToList();
        Tabs = [new(ProgramsTab, Txt.TabPrograms), new(GetTab, Txt.TabGetTools), new(MaintenanceTab, Txt.TabMaintenance)];
        _tab = Tabs[0];
        Offers = ToolCatalog.Offers.Select(e => new ToolOfferViewModel(e)).OrderByDescending(o => o.CanDownload).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
        OfferCommand = new AsyncCommand(p => OfferAsync((ToolOfferViewModel)p!), p => p is ToolOfferViewModel { IsBusy: false });
        SelectTabCommand = new RelayCommand(p =>
        {
            _tab = Tabs.First(t => t.Key == (string)p!);
            Raise(nameof(ShowPrograms));
            Raise(nameof(ShowGet));
            Raise(nameof(ShowMaintenance));
            Raise(nameof(SelectedTab));
        });
        OpenCommand = new RelayCommand(p => Open((ToolProgramViewModel)p!), p => p is ToolProgramViewModel { HasProblem: false });
        RescanCommand = new AsyncCommand(ScanAsync, () => !_loading);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        OpenSetupCommand = new RelayCommand(() => OpenSetup?.Invoke());
    }

    /// <summary>Opens Setup, where the tools KOS doesn't ship (frame-time capture and others) are downloaded and installed.</summary>
    public static Action? OpenSetup { get; set; }
    public ICommand OpenSetupCommand { get; }

    static readonly string[] OpenGroups = ["System", "Fixes"];
    public IReadOnlyList<CountTab> Tabs { get; }
    /// <summary>The tab list's selection (the tabs are drawn as Install's).</summary>
    public CountTab SelectedTab { get => _tab; set { if (value is not null && !ReferenceEquals(value, _tab)) SelectTabCommand.Execute(value.Key); } }
    public IReadOnlyList<GroupViewModel> Maintenance { get; }
    public bool ShowPrograms => _tab.Key == ProgramsTab;
    public bool ShowGet => _tab.Key == GetTab;
    public bool ShowMaintenance => _tab.Key == MaintenanceTab;
    public IReadOnlyList<ToolOfferViewModel> Offers { get; }
    public ICommand OfferCommand { get; }
    public ICommand SelectTabCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand RescanCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ClearSearchCommand { get; }

    public IReadOnlyList<ToolProgramViewModel> Programs { get => _programs; private set { Set(ref _programs, value); Raise(nameof(Cards)); Raise(nameof(CountText)); Raise(nameof(IsEmpty)); } }
    /// <summary>KOS Builder's link (in the sidebar until Phase 18): opens the app, or brings it to the front.</summary>
    public AppLinkViewModel Builder { get; } = MainViewModel.KosAppLinks().Single(l => l.Key == "app-builder");
    /// <summary>What the Programs tab shows: KOS Builder first, then the tools folder's programs; the filter covers both. The count and
    /// the empty note stay about the folder.</summary>
    public IEnumerable<object> Cards => ProgramCards(Builder, _programs, _search);
    internal static IEnumerable<object> ProgramCards(AppLinkViewModel builder, IEnumerable<ToolProgramViewModel> programs, string search) =>
        (MainViewModel.Matches($"{Txt.AppBuilder} {builder.Subtitle}", search.Trim()) ? new object[] { builder } : []).Concat(programs);
    public string CountText => Txt.ProgramsCount(_programs.Count, _all.Count);
    public bool IsEmpty => _loaded && _error is null && _programs.Count == 0;
    public string EmptyText => _all.Count == 0 ? Txt.NoPrograms(ToolDiscovery.Root) : Txt.NoProgramsMatch;
    public string? Error { get => _error; private set { Set(ref _error, value); Raise(nameof(HasError)); } }
    public bool HasError => _error is not null;
    public bool IsLoading { get => _loading; private set { if (Set(ref _loading, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string Folder => ToolDiscovery.Root;
    public bool ShowElevatedNote => Elevation.IsAdmin;

    public string SearchText
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) Filter(); }
    }

    public override async Task RefreshAsync()
    {
        foreach (var item in Maintenance.SelectMany(g => g.Items)) await item.RefreshAsync();
        if (!_loaded) await ScanAsync();
    }

    /// <summary>Lists the folder (metadata and shortcuts), without running anything.</summary>
    async Task ScanAsync()
    {
        IsLoading = true;
        try
        {
            var list = await Task.Run(ToolDiscovery.Scan);
            _all = list.Select(p => new ToolProgramViewModel(p)).ToList();
            Error = null;
        }
        catch (Exception ex)
        {
            Log.Error("Listing the KOS tools failed", ex);
            _all = new();
            Error = Txt.ToolsScanFailed(ToolDiscovery.Root, ex.Message);
        }
        finally
        {
            _loaded = true;
            IsLoading = false;
        }
        Raise(nameof(EmptyText));
        foreach (var o in Offers) (o.IsPresent, o.IsRemovable) = (ToolCatalog.IsPresent(o.Entry), ToolCatalog.CanRemove(o.Entry));
        Filter();
    }

    /// <summary>Download (pinned: the elevated process gets the id only) or open the official page.</summary>
    async Task OfferAsync(ToolOfferViewModel o)
    {
        if (!o.CanDownload)
        {
            try { FirstBootServices.OpenAsUser(o.Entry.Tool!.Page); }
            catch (Exception ex) { Toasts.Show($"{o.Name}: {Txt.OpenFailed(ex.Message)}", ToastKind.Error); }
            return;
        }
        o.IsBusy = true;
        var remove = o.IsPresent;
        try
        {
            if (!remove) o.Clicked();
            await (remove ? new ElevatedJob { ToolRemove = o.Entry.Id } : new ElevatedJob { ToolInstall = o.Entry.Id }).RunElevatedAsync();
            await ScanAsync();
            if (o.IsPresent != remove) Toasts.Show(remove ? Txt.ToolRemoved(o.Name) : Txt.ToolDownloaded(o.Name), ToastKind.Success);
            else Toasts.Show(Txt.ElevatedFailed(ElevatedJob.ExitFailed, Log.ElevatedDirectory), ToastKind.Error);
        }
        catch (Exception ex)
        {
            Log.Error($"Tools: {(remove ? "removing" : "downloading")} {o.Entry.Id} failed", ex);
            Toasts.Show($"{o.Name}: {ex.Message}", ToastKind.Error);
        }
        finally { o.IsBusy = false; }
    }

    void Filter()
    {
        var q = _search.Trim();
        Programs = q.Length == 0 ? _all : _all.Where(p => MainViewModel.Matches(p.SearchText, q)).ToList();
    }

    static void Open(ToolProgramViewModel vm)
    {
        var p = vm.Program;
        // When elevated, the toolbox would open the program as administrator: a file (or shortcut target) that a standard user
        // may have swapped is not opened.
        if (Elevation.IsAdmin && (ToolDiscovery.OwnerProblem(p.Path) ?? (p.Target is { } t && System.IO.File.Exists(t) ? ToolDiscovery.OwnerProblem(t) : null)) is { } problem)
        {
            Toasts.Show(Txt.NotOpened(problem), ToastKind.Warning);
            return;
        }
        try { ToolDiscovery.Open(p); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* the program asked for UAC and the user cancelled */ }
        catch (Exception ex)
        {
            Log.Error($"Opening {p.Path} failed", ex);
            Toasts.Show($"{p.Name}: {Txt.OpenFailed(ex.Message)}", ToastKind.Error);
        }
    }

    static void OpenFolder()
    {
        try { ToolDiscovery.OpenFolder(); }
        catch (Exception ex) { Toasts.Show(ex.Message, ToastKind.Error); }
    }
}
