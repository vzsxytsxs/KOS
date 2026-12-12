using System.ComponentModel;
using System.Windows.Input;

namespace KosToolbox.ViewModels;

/// <summary>
/// The window of a KOS app that is not the toolbox (KOS Firewall, KOS Builder): the toolbox's shell (<see cref="Views.AppWindow"/>),
/// with the app's entries in the side bar, the open entry's page on the sheet, and the app's toasts and theme. The app's first page
/// gives the entries (<see cref="IAppNav"/>); a page that doesn't is the only entry.
/// </summary>
public sealed class AppWindowViewModel : ObservableObject
{
    readonly IAppNav? _nav;
    AppNavEntry _selected;
    bool _shown;

    public AppWindowViewModel(string title, PageViewModel page)
    {
        Title = title;
        Root = page;
        _nav = page as IAppNav;
        Entries = _nav?.Entries ?? [new AppNavEntry(page.Key, page.Title, page.Glyph, page)];
        _selected = _nav?.Selected ?? Entries[0];
        // The page may change its own entry (the Firewall opens a tab by itself): the side bar follows.
        if (_nav is not null) _nav.PropertyChanged += OnNavChanged;
        RefreshCommand = new AsyncCommand(() => Current.RefreshAsync());
    }

    /// <summary>The app's name: the window's title and the top of the side bar.</summary>
    public string Title { get; }
    /// <summary>The page the app starts with: its master switch (if it has one) is at the side bar's foot, whatever entry is open.</summary>
    public PageViewModel Root { get; }
    public IReadOnlyList<AppNavEntry> Entries { get; }
    public PageViewModel Current => _selected.Page;
    public ICommand RefreshCommand { get; }

    /// <summary>The open entry. Another page than the one shown is read as it opens, as a page of the toolbox is.</summary>
    public AppNavEntry Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return; // a list never leaves the side bar without an entry
            var before = _selected.Page;
            _selected = value;
            if (_nav is not null && _nav.Selected != value) _nav.Selected = value;
            Raise(nameof(Selected));
            if (value.Page == before) return;
            before.Drawer = null;
            before.OnShown(false);
            Raise(nameof(Current));
            value.Page.OnShown(_shown);
            MainViewModel.Fire(value.Page.RefreshAsync());
        }
    }

    /// <summary>The window is shown, or minimized or hidden: only the open page's periodic reads go on.</summary>
    public void OnShown(bool shown)
    {
        _shown = shown;
        Current.OnShown(shown);
    }

    void OnNavChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IAppNav.Selected)) Selected = _nav!.Selected;
    }
}

/// <summary>
/// A sidebar entry (the KOS Apps group) that opens another KOS app instead of a page: a button, never selected, so the page
/// that's open stays open. An app that already runs comes to the front instead of starting again.
/// </summary>
public sealed class AppLinkViewModel(string key, string title, string glyph, string subtitle, string folder, string exe, string? iconPath = null)
    : PageViewModel(key, title, glyph, subtitle)
{
    RelayCommand? _open;

    public override string? IconPath => iconPath;
    /// <summary>The app's folder under Program Files\KOS and its exe.</summary>
    public string Folder => folder;
    public string Exe => exe;
    public ICommand OpenCommand => _open ??= new RelayCommand(Open);

    public void Open()
    {
        try { Core.Execution.KosApps.Start(folder, exe); }
        catch (Exception ex)
        {
            Core.Persistence.Log.Error($"Opening {exe} failed", ex);
            Toasts.Show(ex.Message, ToastKind.Error);
        }
    }
}
