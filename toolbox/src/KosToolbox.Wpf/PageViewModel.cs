using System.Globalization;
using System.Windows.Input;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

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

    /// <summary>Background reads: an unexpected failure goes to the log instead of vanishing.</summary>
    public static async void Fire(Task task)
    {
        try { await task; }
        catch (Exception ex) { Log.Error("Page refresh failed", ex); }
    }

    // Ignores case and accents.
    public static bool Matches(string text, string query) => CultureInfo.InvariantCulture.CompareInfo
        .IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}

/// <summary>One tab of a sidebar entry that holds more than one page: the tab's name and the page it shows.</summary>
public sealed record PageTab(string Title, PageViewModel Page);

/// <summary>
/// A sidebar entry's pages as tabs under the window's title (Home: Overview, KOS state; Settings: General, Phone), and the one shown.
/// One object for all of the entry's pages, so the mark stays while the window goes from one of them to another.
/// </summary>
public sealed class PageTabsViewModel : ObservableObject
{
    readonly Action<PageViewModel> _select;
    PageTab _selected;

    public PageTabsViewModel(Action<PageViewModel> select, IReadOnlyList<PageTab> tabs)
    {
        (_select, Tabs, _selected) = (select, tabs, tabs[0]);
        foreach (var tab in tabs) tab.Page.PageTabs = this;
    }

    public IReadOnlyList<PageTab> Tabs { get; }
    public PageTab Selected { get => _selected; set { if (value is not null) _select(value.Page); } }
    public void Show(PageViewModel current) => Set(ref _selected, Tabs.FirstOrDefault(t => t.Page == current) ?? _selected, nameof(Selected));
}
