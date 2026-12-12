using System.ComponentModel;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The window KOS Firewall and KOS Builder share (<see cref="AppWindowViewModel"/>), with fake pages: which page is shown, read and
/// told it is in sight as the side bar's entry changes. No window is opened.
/// </summary>
public sealed class AppWindowViewModelTests
{
    sealed class FakePage(string key) : PageViewModel(key, "Title of " + key, "", "what " + key + " is for")
    {
        public List<string> Calls { get; } = new();
        public override void OnShown(bool shown) => Calls.Add("shown:" + shown);
        public override Task RefreshAsync() { Calls.Add("refresh"); return Task.CompletedTask; }
    }

    /// <summary>An app's first page with three entries: two are itself (as KOS Firewall's six are one page), the third another page.</summary>
    sealed class FakeApp : PageViewModel, IAppNav
    {
        AppNavEntry _selected;

        public FakeApp(PageViewModel other) : base("root", "Root", "", "")
        {
            Entries = [new("a", "A", "", this), new("b", "B", "", this), new("c", "C", "", other)];
            _selected = Entries[0];
        }

        public List<string> Calls { get; } = new();
        public IReadOnlyList<AppNavEntry> Entries { get; }
        public AppNavEntry Selected { get => _selected; set => Set(ref _selected, value); }
        public override void OnShown(bool shown) => Calls.Add("shown:" + shown);
        public override Task RefreshAsync() { Calls.Add("refresh"); return Task.CompletedTask; }
    }

    static List<string> Raised(INotifyPropertyChanged source)
    {
        var names = new List<string>();
        source.PropertyChanged += (_, e) => names.Add(e.PropertyName!);
        return names;
    }

    [Fact]
    public void APageAloneIsTheWindowsOnlyEntry()
    {
        var page = new FakePage("only");
        var window = new AppWindowViewModel("KOS App", page);

        var entry = Assert.Single(window.Entries);
        Assert.Equal(("only", "Title of only", page), (entry.Key, entry.Title, entry.Page));
        Assert.Same(entry, window.Selected);
        Assert.Same(page, window.Current);
        Assert.Same(page, window.Root);
        Assert.Equal("KOS App", window.Title);
    }

    [Fact]
    public void AnotherEntrysPageIsShownAndReadAsItOpensAndTheOldOnesDrawerCloses()
    {
        var other = new FakePage("other");
        var root = new FakeApp(other);
        var window = new AppWindowViewModel("KOS App", root);
        window.OnShown(true);
        root.Drawer = new object();
        root.Calls.Clear();
        var raised = Raised(window);

        window.Selected = window.Entries[2];

        Assert.Same(other, window.Current);
        Assert.Same(root.Entries[2], root.Selected); // the app's page knows which entry is open
        Assert.Null(root.Drawer);
        Assert.Equal(["shown:False"], root.Calls);
        Assert.Equal(["shown:True", "refresh"], other.Calls);
        Assert.Equal([nameof(AppWindowViewModel.Selected), nameof(AppWindowViewModel.Current)], raised);
    }

    [Fact]
    public void TwoEntriesOfOnePageChangeTheEntryAndLeaveThePageAsItIs()
    {
        var root = new FakeApp(new FakePage("other"));
        var window = new AppWindowViewModel("KOS App", root);
        window.OnShown(true);
        var drawer = root.Drawer = new object();
        root.Calls.Clear();
        var raised = Raised(window);

        window.Selected = window.Entries[1];

        Assert.Same(root.Entries[1], root.Selected);
        Assert.Same(root, window.Current);
        Assert.Same(drawer, root.Drawer); // the page's own business (KOS Firewall closes it as its entry changes)
        Assert.Empty(root.Calls);         // not read again, not told it left the screen
        Assert.Equal([nameof(AppWindowViewModel.Selected)], raised);
    }

    [Fact]
    public void ThePageChangingItsOwnEntryMovesTheSideBar()
    {
        var other = new FakePage("other");
        var root = new FakeApp(other);
        var window = new AppWindowViewModel("KOS App", root);

        root.Selected = root.Entries[2];

        Assert.Same(root.Entries[2], window.Selected);
        Assert.Same(other, window.Current);
        Assert.Contains("refresh", other.Calls);
    }

    [Fact]
    public void TheSideBarIsNeverLeftWithoutAnEntry()
    {
        var root = new FakeApp(new FakePage("other"));
        var window = new AppWindowViewModel("KOS App", root);
        var raised = Raised(window);

        window.Selected = null!; // what a list does while its selection is cleared

        Assert.Same(root.Entries[0], window.Selected);
        Assert.Empty(raised);
    }

    [Fact]
    public void OnlyTheOpenPageIsToldTheWindowIsInSightOrNot()
    {
        var other = new FakePage("other");
        var root = new FakeApp(other);
        var window = new AppWindowViewModel("KOS App", root);

        window.OnShown(true);
        Assert.Equal(["shown:True"], root.Calls);
        Assert.Empty(other.Calls);

        window.Selected = window.Entries[2];
        other.Calls.Clear();
        root.Calls.Clear();
        window.OnShown(false); // minimized
        Assert.Equal(["shown:False"], other.Calls);
        Assert.Empty(root.Calls);

        // An entry opened while the window is minimized: its page is not told it is in sight.
        window.Selected = window.Entries[0];
        Assert.Equal("shown:False", root.Calls[0]);
    }

    [Fact]
    public void RefreshReadsTheOpenPage()
    {
        var other = new FakePage("other");
        var root = new FakeApp(other);
        var window = new AppWindowViewModel("KOS App", root);
        window.Selected = window.Entries[2];
        other.Calls.Clear();
        root.Calls.Clear();

        window.RefreshCommand.Execute(null);

        Assert.Equal(["refresh"], other.Calls);
        Assert.Empty(root.Calls);
    }

    [Fact]
    public void AStepLineMarksWhatIsBehindAndWhatIsInHand()
    {
        StepItem[] steps = [new("one"), new("two"), new("three")];

        StepItem.Mark(steps, 1);
        Assert.Equal([(true, false), (false, true), (false, false)], steps.Select(s => (s.IsDone, s.IsCurrent)));

        StepItem.Mark(steps, 3); // past the line: all done, none in hand
        Assert.Equal([(true, false), (true, false), (true, false)], steps.Select(s => (s.IsDone, s.IsCurrent)));

        StepItem.Mark(steps, -1); // before the line
        Assert.Equal([(false, false), (false, false), (false, false)], steps.Select(s => (s.IsDone, s.IsCurrent)));
    }
}
