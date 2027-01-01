using KosToolbox.Core.Catalog;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The sidebar regrouped in Phase 18: every page of before has one place, KOS state and Phone are tabs of Home and of Settings under
/// their old keys, and what the command line names (KOS Start's buttons, KOS Engine's tray, KOS Governor's links) still opens the
/// right entry and tab. The pages here are stand-ins with the real keys: the window's view model itself reads this PC.
/// </summary>
public sealed class NavLayoutTests
{
    /// <summary>The page keys of the Toolbox before the regroup (main 75e1143), in that sidebar's order, and the pages added since:
    /// Home's hardware details, a tab of their own, and the change history and About, tabs of Settings after Phone (item 3); and the KOS page, after Games.</summary>
    static readonly string[] Before =
    [
        "home", "home-hardware", "kos-state", "games", "kos", "windows", "power", "gpu", "network", "peripherals", "audio", "startup", "services", "devices",
        "partitions", "bios", "phone", "install", "windows-update", "debloat", "tools", "cleanup", "latency", "slow", "stability", "settings", "history", "about",
    ];

    static Task<OperationResult> NoApply(Tweak t, string option, CancellationToken ct, Action? started, bool confirmed) =>
        throw new InvalidOperationException("nothing is applied here");

    /// <summary>KOS Start's "--item" buttons name these settings; the stand-in for the catalog page holds them.</summary>
    static readonly string[] StartItems = ["bluetooth", "recent-files", "windows-search"];

    static PageViewModel StandIn(string key) => key == "windows"
        ? new CatalogPageViewModel(key, "Tweaks", "i", "", StartItems.Select(id => new TweakViewModel(KosCatalog.Tweaks.Single(t => t.Id == id), null, NoApply)))
        : new CatalogPageViewModel(key, "Title of " + key, "i", "", []);

    sealed class Sidebar
    {
        public Sidebar(IEnumerable<string>? keys = null, bool iconsOnly = false) =>
            (Groups, Foot, Pages) = MainViewModel.Arrange((keys ?? Before).Select(StandIn).ToList(), p => Asked = p, new AppSettings(), iconsOnly);

        public IReadOnlyList<NavListViewModel> Groups { get; }
        public NavListViewModel Foot { get; }
        public IReadOnlyList<PageViewModel> Pages { get; }
        public PageViewModel? Asked { get; private set; }
        public PageViewModel this[string key] => Pages.Single(p => p.Key == key);
        public void Open(PageViewModel page) => MainViewModel.Reveal(Groups.Append(Foot), page);
        /// <summary>"category/entry" of the row marked, the foot's category being empty; one row at most is marked.</summary>
        public string Marked => string.Join(" ", Groups.Append(Foot).Where(g => g.Selected is not null).Select(g => $"{g.Key}/{g.Selected!.Key}"));
    }

    [Fact]
    public void EveryPageOfBeforeHasOnePlace_InTheNewCategories()
    {
        var bar = new Sidebar();
        string Entries(NavListViewModel g) => string.Join(" ", g.Pages.Select(p => p.Key));
        Assert.Equal(
        [
            "overview: home games kos",
            "windows: windows power network services startup windows-update",
            "hardware: gpu peripherals audio devices bios partitions",
            "apps: install debloat cleanup tools",
            "diagnose: latency slow stability",
        ], bar.Groups.Select(g => $"{g.Key}: {Entries(g)}"));
        Assert.Equal([Txt.NavOverview, "Windows", "Hardware", "Apps", Txt.NavDiagnose], bar.Groups.Select(g => g.Title));
        Assert.Equal("settings", Entries(bar.Foot));
        Assert.Equal("", bar.Foot.Title); // no name to close it by

        // nothing lost, nothing twice: the same 24 keys, Home's hardware tab, the two tabs Settings gained and KOS, an entry's tabs right after it (Home first: the page the window opens on)
        Assert.Equal(28, Before.Length);
        Assert.Equal(Before.Order(), bar.Pages.Select(p => p.Key).Order());
        Assert.Equal(["home", "home-hardware", "kos-state", "games"], bar.Pages.Take(4).Select(p => p.Key));
        Assert.Equal(["settings", "phone", "history", "about"], bar.Pages.TakeLast(4).Select(p => p.Key));

        // collapsed to icons from the start: every category shows its pages
        Assert.All(new Sidebar(iconsOnly: true).Groups, g => Assert.True(g.IconsOnly));
        Assert.All(bar.Groups, g => Assert.False(g.IconsOnly));
    }

    [Fact]
    public void APageWithoutAPlace_OrAPlaceWithoutAPage_StopsTheStart()
    {
        var lost = Assert.Throws<InvalidOperationException>(() => new Sidebar(Before.Append("new-page")));
        Assert.Contains("new-page", lost.Message);
        var missing = Assert.Throws<InvalidOperationException>(() => new Sidebar(Before.Where(k => k != "bios")));
        Assert.Contains("\"bios\"", missing.Message);
        var tab = Assert.Throws<InvalidOperationException>(() => new Sidebar(Before.Where(k => k != "phone")));
        Assert.Contains("\"phone\"", tab.Message);
    }

    [Fact]
    public void ASidebarRowWithoutAnIcon_StopsTheStart()
    {
        // a page that took Power's place with no icon: collapsed, its row would be empty
        var pages = Before.Select(k => k == "power" ? new CatalogPageViewModel("power", "Power", " ", "", []) : StandIn(k)).ToList();
        var bare = Assert.Throws<InvalidOperationException>(() => MainViewModel.Arrange(pages, _ => { }, new AppSettings()));
        Assert.Contains("power", bare.Message);
    }

    [Fact]
    public void KosStateAndPhone_AreTabsOfHomeAndOfSettings_UnderTheirOldKeys()
    {
        var bar = new Sidebar();
        PageViewModel home = bar["home"], hardware = bar["home-hardware"], state = bar["kos-state"], settings = bar["settings"], phone = bar["phone"], history = bar["history"], about = bar["about"], games = bar["games"];

        Assert.Same(home.PageTabs, state.PageTabs);
        Assert.Equal([(Txt.NavOverview, home), (hardware.Title, hardware), (state.Title, state)], home.PageTabs!.Tabs.Select(t => (t.Title, t.Page)));
        Assert.Same(home, hardware.NavPage);
        Assert.Equal([(Txt.TabGeneral, settings), (phone.Title, phone), (history.Title, history), (about.Title, about)], settings.PageTabs!.Tabs.Select(t => (t.Title, t.Page)));
        Assert.Same(home, state.NavPage);      // the row marked and the title in the window's header
        Assert.Same(settings, phone.NavPage);
        Assert.Same(settings, history.NavPage);
        Assert.Same(settings, about.NavPage);
        Assert.Null(games.PageTabs);           // a page alone in its entry: no tabs, itself in the header
        Assert.Same(games, games.NavPage);
        Assert.Same(home, home.PageTabs.Selected.Page); // each entry starts on its first tab

        // the old "KOS state" row: Home stays marked, the tab moves
        var raised = new List<string?>();
        home.PageTabs.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        bar.Open(state);
        Assert.Equal("overview/home", bar.Marked);
        Assert.Same(state, home.PageTabs.Selected.Page);
        Assert.Equal([nameof(PageTabsViewModel.Selected)], raised);

        // the old "Phone" row: Settings at the foot, on its Phone tab; Home's tab stays where it was for the way back
        bar.Open(phone);
        Assert.Equal("/settings", bar.Marked);
        Assert.Same(phone, settings.PageTabs.Selected.Page);
        Assert.Same(state, home.PageTabs.Selected.Page);

        bar.Open(home);
        Assert.Equal("overview/home", bar.Marked);
        Assert.Same(home, home.PageTabs.Selected.Page);
        bar.Open(games);
        Assert.Equal("overview/games", bar.Marked);
        Assert.Same(home, home.PageTabs.Selected.Page); // another entry's page doesn't move the tab

        // a click on a tab asks the window for its page; the mark moves only when the window shows it
        home.PageTabs.Selected = home.PageTabs.Tabs[2];
        Assert.Same(state, bar.Asked);
        home.PageTabs.Selected = home.PageTabs.Tabs[1];
        Assert.Same(hardware, bar.Asked);
        Assert.Same(home, home.PageTabs.Selected.Page);
    }

    public static TheoryData<string, string, int> PageKeys()
    {
        var data = new TheoryData<string, string, int>();
        foreach (var key in Before)
            data.Add(key, key switch
            {
                "home" or "home-hardware" or "kos-state" or "games" or "kos" => "overview/" + (key is "games" or "kos" ? key : "home"),
                "windows" or "power" or "network" or "services" or "startup" or "windows-update" => "windows/" + key,
                "gpu" or "peripherals" or "audio" or "devices" or "bios" or "partitions" => "hardware/" + key,
                "install" or "debloat" or "cleanup" or "tools" => "apps/" + key,
                "latency" or "slow" or "stability" => "diagnose/" + key,
                _ => "/settings", // settings and its tabs: phone, history, about
            }, key is "about" ? 3 : key is "kos-state" or "history" ? 2 : key is "home-hardware" or "phone" ? 1 : key is "home" or "settings" ? 0 : -1);
        return data;
    }

    /// <summary>"--page &lt;key&gt;" for every key the Toolbox ever had (KOS Start: kos-state; KOS Governor: games; kos-perf and ui-shot: all).</summary>
    [Theory]
    [MemberData(nameof(PageKeys))]
    public void APageNamedOnTheCommandLine_OpensItsEntryAndItsTab(string key, string marked, int tab)
    {
        var bar = new Sidebar();
        var (page, _) = MainViewModel.Target(bar.Pages, ["--page", key]);
        Assert.NotNull(page);
        Assert.Equal(key, page!.Key);
        bar.Open(page);
        Assert.Equal(marked, bar.Marked);
        Assert.Equal(tab, page.PageTabs is { } tabs ? tabs.Tabs.ToList().IndexOf(tabs.Selected) : -1);
        if (tab >= 0) Assert.Same(page, page.PageTabs!.Selected.Page);
    }

    /// <summary>"--item &lt;setting&gt;" (KOS Start's Bluetooth, recent files and Windows Search buttons): Windows › Tweaks, on the tab that holds it.</summary>
    [Theory]
    [InlineData("bluetooth")]
    [InlineData("recent-files")]
    [InlineData("windows-search")]
    public void ASettingNamedOnTheCommandLine_OpensTweaksOnItsTab(string id)
    {
        Assert.Equal(Core.Catalog.Pages.Windows, KosCatalog.Tweaks.Single(t => t.Id == id).Page); // the real catalog keeps it on that page
        var bar = new Sidebar();
        var (page, tab) = MainViewModel.Target(bar.Pages, ["--item", id]);
        Assert.Same(bar["windows"], page);
        Assert.Contains(tab!.Groups, g => g.Items.OfType<TweakViewModel>().Any(i => i.Tweak.Id == id));
        bar.Open(page!);
        Assert.Equal("windows/windows", bar.Marked);
    }

    [Fact]
    public void GovernorAndFirewallStayAtTheSidebarsFoot_AndBuilderIsTheFirstCardOfToolsPrograms()
    {
        var links = MainViewModel.KosAppLinks();
        Assert.Equal(["app-governor", "app-firewall"], MainViewModel.SidebarApps(links).Select(l => l.Key));
        var builder = links.Single(l => l.Key == "app-builder");

        // no program in the tools folder: the card is there all the same, and the filter covers it (its name and what it does)
        Assert.Equal([builder], ToolsPageViewModel.ProgramCards(builder, [], ""));
        Assert.Equal([builder], ToolsPageViewModel.ProgramCards(builder, [], " builder "));
        Assert.Equal([builder], ToolsPageViewModel.ProgramCards(builder, [], "iso"));
        Assert.Empty(ToolsPageViewModel.ProgramCards(builder, [], "cpu-z"));
        // with programs: KOS Builder is the first card
        var program = new ToolProgramViewModel(new KosToolbox.Core.Tools.ToolProgram("CPU-Z", null, "C:/tools/cpuz.exe", false, null, null, null, null));
        Assert.Equal([builder, program], ToolsPageViewModel.ProgramCards(builder, [program], ""));
        Assert.Equal([program], ToolsPageViewModel.ProgramCards(builder, [program], "cpu-z")); // the page filters the programs itself
    }
}
