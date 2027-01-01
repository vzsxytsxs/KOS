using System.Globalization;
using System.Windows.Input;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// A sidebar category: its name, a button that closes or opens it, and its pages. Each category marks the current page only when it
/// holds it: a ListBox given an item from another list keeps its old selection marked, so sharing one selected page would leave two
/// rows lit. The closed categories' keys live in the preferences (AppSettings.NavClosedGroups), saved on every change.
/// </summary>
public sealed class NavListViewModel(Action<PageViewModel> select, AppSettings settings, string key, string title, params PageViewModel[] pages) : ObservableObject
{
    PageViewModel? _selected;
    bool _iconsOnly;

    public string Key { get; } = key;
    /// <summary>Empty for the list at the sidebar's foot (Settings), which has no name to close it by.</summary>
    public string Title { get; } = title;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Title;
    public string Header { get; } = title.ToUpperInvariant();
    public IReadOnlyList<PageViewModel> Pages { get; } = pages;
    public PageViewModel? Selected { get => _selected; set { if (value is not null) select(value); } }

    /// <summary>The category shows its pages; kept across runs.</summary>
    public bool IsOpen
    {
        get => !settings.NavClosedGroups.Contains(Key);
        set
        {
            if (value == IsOpen) return;
            if (value) settings.NavClosedGroups.Remove(Key); else settings.NavClosedGroups.Add(Key);
            settings.Save();
            Raise(nameof(IsOpen));
            Raise(nameof(ShowsPages));
        }
    }
    /// <summary>The sidebar collapsed to icons has no names to open a category by: every page's icon shows.</summary>
    public bool IconsOnly { get => _iconsOnly; set { if (Set(ref _iconsOnly, value)) Raise(nameof(ShowsPages)); } }
    public bool ShowsPages => IsOpen || _iconsOnly;

    public void Show(PageViewModel current) => Set(ref _selected, Pages.Contains(current) ? current : null, nameof(Selected));

    /// <summary>The page now shown, reached by a link, the search or the command line: marked, and its category opened so the mark is seen.</summary>
    public void Reveal(PageViewModel current)
    {
        Show(current);
        if (_selected is not null) IsOpen = true;
    }
}

public sealed class MainViewModel : ObservableObject
{
    /// <summary>The sidebar: each category's entries, by page key, in order. A page not here is a tab of an entry (Tabbed) or at the foot.</summary>
    internal static readonly (string Key, string[] Pages)[] Layout =
    [
        ("overview", ["home", "games", "kos"]),
        ("windows", ["windows", "power", "network", "services", "startup", "windows-update"]),
        ("hardware", ["gpu", "peripherals", "audio", "devices", "bios", "partitions"]),
        ("apps", ["install", "debloat", "cleanup", "tools"]),
        ("diagnose", ["latency", "slow", "stability"]),
    ];
    /// <summary>The entries at the sidebar's foot, under the other KOS apps.</summary>
    internal static readonly string[] FootPages = ["settings"];
    /// <summary>Entries that hold more than one page, as tabs: the entry's own page first. A page that had its own sidebar row
    /// (KOS state, Phone) keeps its key, so "--page kos-state" and every link to it open the tab.</summary>
    internal static readonly string[][] Tabbed = [["home", "home-hardware", "kos-state"], ["settings", "phone", "history", "about"]];

    static string CategoryTitle(string key) => key switch
    {
        "overview" => Txt.NavOverview,
        "windows" => Txt.NavWindows,
        "hardware" => Txt.NavHardware,
        "apps" => Txt.NavApps,
        _ => Txt.NavDiagnose,
    };

    /// <summary>
    /// Puts the pages in their places: the categories, the foot, and every page in sidebar order (an entry's tabs right after it).
    /// Throws when a place has no page or a page has no place, so a key that changes on one side only fails at the first start.
    /// </summary>
    internal static (IReadOnlyList<NavListViewModel> Groups, NavListViewModel Foot, IReadOnlyList<PageViewModel> Pages) Arrange(
        IReadOnlyCollection<PageViewModel> pages, Action<PageViewModel> select, AppSettings settings, bool iconsOnly = false)
    {
        PageViewModel Page(string key) => pages.FirstOrDefault(p => p.Key == key) ?? throw new InvalidOperationException($"The sidebar has a place for \"{key}\" but no page has that key.");
        NavListViewModel Group(string key, string title, string[] keys) =>
            new(select, settings, key, title, keys.Select(Page).ToArray()) { IconsOnly = iconsOnly };
        foreach (var tabs in Tabbed)
            _ = new PageTabsViewModel(select, tabs.Select((key, i) => new PageTab(i > 0 ? Page(key).Title : key == "home" ? Txt.NavOverview : Txt.TabGeneral, Page(key))).ToList());
        var groups = Layout.Select(g => Group(g.Key, CategoryTitle(g.Key), g.Pages)).ToList();
        var foot = Group("", "", FootPages);
        var ordered = groups.Append(foot).SelectMany(g => g.Pages).SelectMany(p => p.PageTabs?.Tabs.Select(t => t.Page) ?? [p]).ToList();
        if (pages.Except(ordered).Select(p => p.Key).ToList() is { Count: > 0 } lost)
            throw new InvalidOperationException($"No place in the sidebar for: {string.Join(", ", lost)}.");
        // collapsed, the icon is all a row shows
        if (groups.Append(foot).SelectMany(g => g.Pages).Where(p => string.IsNullOrWhiteSpace(p.Glyph) && p.IconPath is null).Select(p => p.Key).ToList() is { Count: > 0 } bare)
            throw new InvalidOperationException($"No icon for the sidebar's row of: {string.Join(", ", bare)}.");
        return (groups, foot, ordered);
    }

    /// <summary>The page now shown: its sidebar entry marked (with its category opened, so the mark is seen) and, when the entry has tabs, its tab.</summary>
    internal static void Reveal(IEnumerable<NavListViewModel> groups, PageViewModel page)
    {
        foreach (var group in groups) group.Reveal(page.NavPage);
        page.PageTabs?.Show(page);
    }

    readonly IReadOnlyList<ICatalogItem> _all;
    PageViewModel _selected;
    PageViewModel _current;
    string _search = "";
    bool _navCollapsed = AppSettings.Current.NavCollapsed;

    public MainViewModel()
    {
        // One view model per item, shared between the page and the search (so the state stays consistent).
        _all = KosCatalog.Tweaks.Select(t => (ICatalogItem)new TweakViewModel(t))
            .Concat(KosCatalog.Actions.Select(a => new ActionViewModel(a))).ToList();

        Action<PageViewModel> select = p => SelectedPage = p;
        var gpu = new GpuPageViewModel(ItemsOf(Core.Catalog.Pages.Gpu), _all.OfType<TweakViewModel>().FirstOrDefault(t => t.Tweak.Id == "wu-drivers"));
        DriversPageViewModel.OpenGpuDriver = () => { gpu.SelectTab("driver"); SelectedPage = gpu; };
        var diagnostics = _all.OfType<TweakViewModel>().FirstOrDefault(t => t.Tweak.Id == "diagnostics-services");
        var kosState = new KosStatePageViewModel(_all.OfType<TweakViewModel>());
        KosStatePageViewModel.Open = () => SelectedPage = kosState;
        var setup = new SetupPageViewModel();
        ToolsPageViewModel.OpenSetup = () => SelectedPage = setup;
        var latency = new LatencyPageViewModel();
        var stability = new StabilityPageViewModel();
        SlowPageViewModel.OpenLatency = () => SelectedPage = latency;
        SlowPageViewModel.OpenStability = () => SelectedPage = stability;
        var audio = new AudioPageViewModel();
        PeripheralRowViewModel.OpenAudio = () => SelectedPage = audio;
        var games = new GamesPageViewModel();
        GamesPageViewModel.OpenEveryGame = tab => { SelectedPage = games; Fire(games.OpenEveryGameAsync(tab)); };
        var settings = new SettingsViewModel();
        var phone = new PhonePageViewModel(); // KOS Engine's phone API: on/off, pairing QR code, paired phones
        var kos = new KosPageViewModel(ItemsOf(Core.Catalog.Pages.Kos), KosApps(KosAppLinks(), () => OpenEqualizer(), () => SelectedPage = phone));
        var home = new HomeViewModel { GamesSource = () => games.HomeAsync(), OpenGames = () => SelectedPage = games };
        var hardware = new HomeHardwareViewModel(home); // Home's second tab: the devices' details, over Home's own sampler
        home.OpenHardware = () => SelectedPage = hardware;
        home.OpenGame = id => { SelectedPage = games; Fire(games.OpenGameAsync(id)); };
        // Where each one sits in the sidebar is Layout's (and Tabbed's) business, by key.
        (NavGroups, Foot, Pages) = Arrange(
        [
            home,
            hardware,
            kosState, // what Windows Update, sfc or DISM put back
            kos, // what only KOS has: Start menu, taskbar, panels, dark mode, couch mode, apps
            games, // the launchers' games (KOS Engine's library), what gamemode changes for every game and for each one
            new CatalogPageViewModel(Core.Catalog.Pages.Windows, Txt.PageWindows, "", Txt.PageWindowsSubtitle, ItemsOf(Core.Catalog.Pages.Windows)),
            new PowerPageViewModel(ItemsOf(Core.Catalog.Pages.Power)),
            gpu, // includes the former Display page as a tab, the NVIDIA tool tweaks and the Driver tab
            new NetworkPageViewModel(),
            new PeripheralsPageViewModel(), // HID mice, keyboards and other devices: the list and each one's collections
            audio, // playback and recording devices: default, volume, format, exclusive mode, enhancements
            new StartupPageViewModel(),
            new ServicesPageViewModel(ItemsOf(Core.Catalog.Pages.Services).Concat(diagnostics is null ? [] : [diagnostics])), // the diagnostic services are also here, shared with What's slow
            new DevicesPageViewModel(),
            new PartitionsPageViewModel(), // partitioner v1 and Windows install (DISM apply, USB stick)
            new BiosPageViewModel(), // BIOS settings through SCEWIN, with a backup on every write
            phone,
            setup,
            new WindowsUpdatePageViewModel(), // search, install and hide updates while Windows Update stays off
            new DebloatPageViewModel(),
            new ToolsPageViewModel(ItemsOf(Core.Catalog.Pages.Tools)),
            new CleanupPageViewModel(), // Apps, Storage, Drivers and Ghost devices, as tabs
            latency, // DPC/ISR per driver, mouse report rate and Sleep(1) precision
            new SlowPageViewModel(diagnostics), // what's frozen, slow or full now, recent hangs and when the sign-in programs started
            stability, // crashes, driver resets and hardware errors from the System log
            settings,
            new SettingsHistoryViewModel(settings), // tabs of Settings, after Phone
            new SettingsAboutViewModel(settings),
        ], select, AppSettings.Current, _navCollapsed);
        _selected = _current = Pages[0]; // always opens on Home (system dashboard)
        NavGroups[0].Show(_selected);
        RefreshCommand = new AsyncCommand(() => Current.RefreshAsync());
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        ToggleNavCommand = new RelayCommand(() => NavCollapsed = !NavCollapsed);
        _current.OnShown(true);
        Fire(_current.RefreshAsync());
    }

    IEnumerable<ICatalogItem> ItemsOf(string page) => _all.Where(i => i.Page == page);

    /// <summary>Every page, in sidebar order (an entry's tabs right after it); the sidebar itself shows them through the lists below.</summary>
    public IReadOnlyList<PageViewModel> Pages { get; }
    /// <summary>The other KOS apps: each entry opens the app (or brings it to the front); the page that's open stays. KOS Governor and
    /// KOS Firewall are at the sidebar's foot (AppLinks), KOS Builder is the first card of Tools › Programs.</summary>
    public static AppLinkViewModel[] KosAppLinks() =>
    [
        new("app-governor", Txt.AppGovernorLink, "", Txt.AppGovernorSubtitle, "governor", "KosGovernor.exe",
            "M2,9 V14 M5,5 V14 M8,7 V14 M11,2 V14 M14,6 V14"), // its logo's bars
        new("app-firewall", Txt.AppFirewallLink, "", Txt.AppFirewallSubtitle, "firewall", "KosFirewall.exe"),
        new("app-builder", Txt.AppBuilderLink, "", Txt.AppBuilderSubtitle, "builder", "KosBuilder.exe"),
    ];

    /// <summary>The cards of KOS › KOS apps: the apps with a window of their own, and the two that are pages here.</summary>
    internal static IReadOnlyList<KosApp> KosApps(AppLinkViewModel[] links, Action openEqualizer, Action openPhone)
    {
        KosApp Link(string key, string title, string text, string glyph) => new(title, text, glyph, links.Single(l => l.Key == key).OpenCommand);
        KosApp App(string title, string text, string glyph, string folder, string exe) => new(title, text, glyph, new AppLinkViewModel(folder, title, glyph, text, folder, exe).OpenCommand);
        return
        [
            Link("app-governor", "KOS Governor", Txt.KosAppGovernor, "\uE9D9"),
            Link("app-firewall", Txt.AppFirewall, Txt.KosAppFirewall, "\uEA18"),
            App("KOS Tasks", Txt.KosAppTasks, "\uE9F5", "tasks", "KosTasks.exe"),
            new("KOS Equalizer", Txt.KosAppEqualizer, "\uE9E9", new RelayCommand(openEqualizer)),
            App(Txt.WhatsNewPhotosTitle, Txt.KosAppPhotos, "\uE91B", "photos", "KosPhotos.exe"),
            App(Txt.WhatsNewVideoTitle, Txt.KosAppVideo, "\uE714", "video", "KosVideo.exe"),
            new(Txt.KosAppPhoneName, Txt.KosAppPhone, "\uE8EA", new RelayCommand(openPhone)),
            Link("app-builder", "KOS Builder", Txt.KosAppBuilder, "\uE7B8"),
        ];
    }

    /// <summary>The categories, each with its pages.</summary>
    public IReadOnlyList<NavListViewModel> NavGroups { get; }
    public IReadOnlyList<AppLinkViewModel> AppLinks { get; } = SidebarApps(KosAppLinks());
    internal static AppLinkViewModel[] SidebarApps(AppLinkViewModel[] links) => links.Where(l => l.Key != "app-builder").ToArray();
    /// <summary>The pages at the sidebar's foot, under the other apps (Settings).</summary>
    public NavListViewModel Foot { get; }
    public string Title => Elevation.IsAdmin ? Txt.WindowTitleAdmin : Txt.WindowTitle;
    public ICommand RefreshCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand ToggleNavCommand { get; }

    /// <summary>Icons only, with the names in tooltips; the choice is kept across runs.</summary>
    public bool NavCollapsed
    {
        get => _navCollapsed;
        private set
        {
            if (!Set(ref _navCollapsed, value)) return;
            Raise(nameof(NavWidth));
            Raise(nameof(NavToggleTooltip));
            foreach (var group in NavGroups) group.IconsOnly = value;
            AppSettings.Current.NavCollapsed = value;
            AppSettings.Current.Save();
        }
    }
    public double NavWidth => _navCollapsed ? 54 : 214;
    public string NavToggleTooltip => _navCollapsed ? Txt.NavExpandTooltip : Txt.NavCollapseTooltip;

    /// <summary>
    /// What the command line asks to open (KOS Start's buttons and KOS Engine's session notice start the toolbox with these; with one open already, it gets them): "--page &lt;key&gt;" selects that page,
    /// "--item &lt;catalog id&gt;" the page and tab that holds that setting, "--equalizer" Audio › Equalizer (KOS Engine's tray), "--every-game &lt;tab&gt;" Games › Every game on that tab (the
    /// equalizer's link) and "--game &lt;program or library id&gt;" that game's page (KOS Governor's links). Anything else, or a key no page
    /// has, opens Home as usual.
    /// </summary>
    public bool OpenFromArguments(IReadOnlyList<string> args)
    {
        if (args is ["--equalizer"]) return OpenEqualizer();
        SearchText = ""; // its results would stay over the page
        if (Pages.OfType<GamesPageViewModel>().FirstOrDefault() is { } games && GamesTarget(games, args) is { } open)
        {
            SelectedPage = games;
            Fire(open);
            return true;
        }
        var (page, tab) = Target(Pages, args);
        if (page is null) return false;
        Show(page, SelectedPage, p => SelectedPage = p, Fire);
        if (tab is not null && page is CatalogPageViewModel catalog) catalog.SelectedTab = tab;
        return true;
    }

    /// <summary>"--equalizer" (KOS Engine's tray, also forwarded to a Toolbox already open): Audio on its Equalizer tab, read once.</summary>
    public bool OpenEqualizer()
    {
        SearchText = "";
        return OpenEqualizer(Pages, SelectedPage, p => SelectedPage = p, Fire);
    }

    /// <summary>
    /// The Audio page on its Equalizer tab: selected (its visit reads the tab), or, when it already is the page shown, read again here
    /// (selecting it again would read nothing). False without an Audio page.
    /// </summary>
    internal static bool OpenEqualizer(IEnumerable<PageViewModel> pages, PageViewModel? selected, Action<PageViewModel> select, Action<Task> run)
    {
        if (pages.OfType<AudioPageViewModel>().FirstOrDefault() is not { } audio) return false;
        audio.ShowEqualizer();
        Show(audio, selected, select, run);
        return true;
    }

    /// <summary>Selects a page, or, when it already is the one shown, reads it again (selecting it again would read nothing): a session just saved is there.</summary>
    internal static void Show(PageViewModel page, PageViewModel? selected, Action<PageViewModel> select, Action<Task> run)
    {
        if (ReferenceEquals(selected, page)) run(page.RefreshAsync());
        else select(page);
    }

    /// <summary>Opens what "--every-game &lt;tab&gt;" or "--game &lt;program or id&gt;" names on the Games page; null for other arguments. A game the
    /// library doesn't have leaves the grid, a tab no page has the first tab.</summary>
    internal static Task? GamesTarget(GamesPageViewModel games, IReadOnlyList<string> args) => args.Count != 2 ? null : args[0] switch
    {
        "--every-game" => games.OpenEveryGameAsync(args[1]),
        "--game" => games.OpenGameAsync(args[1]),
        _ => null,
    };

    /// <summary>The page (and the catalog tab) the arguments name; nulls when they name none.</summary>
    internal static (PageViewModel? Page, TabViewModel? Tab) Target(IReadOnlyList<PageViewModel> pages, IReadOnlyList<string> args)
    {
        if (args.Count != 2) return (null, null);
        if (args[0] == "--page") return (pages.FirstOrDefault(p => p.Key == args[1]), null);
        if (args[0] != "--item") return (null, null);
        foreach (var catalog in pages.OfType<CatalogPageViewModel>())
            if (catalog.Items.OfType<TweakViewModel>().FirstOrDefault(i => i.Tweak.Id == args[1]) is { } item)
                return (catalog, catalog.Tabs.FirstOrDefault(t => t.Groups.Any(g => g.Items.Contains(item))));
        return (null, null);
    }

    public PageViewModel SelectedPage
    {
        get => _selected;
        set
        {
            if (value is null || !Set(ref _selected, value)) return;
            Reveal(NavGroups.Append(Foot), value);
            if (_search.Length > 0) { _search = ""; Raise(nameof(SearchText)); }
            Current = value;
            Fire(value.RefreshAsync()); // real state on every visit; nothing is applied automatically
        }
    }

    public PageViewModel Current
    {
        get => _current;
        private set
        {
            var old = _current;
            if (!Set(ref _current, value)) return;
            old.OnShown(false);
            value.OnShown(true);
        }
    }

    public string SearchText
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? "")) return;
            var q = _search.Trim();
            if (q.Length < 2) { Current = _selected; return; }
            var results = new CatalogPageViewModel("search", Txt.SearchResults(q), "", Txt.SearchSubtitle,
                _all.Where(i => Matches(i.SearchText, q)), i => PageTitle(i.Page) + (i.Tab is null ? "" : " › " + Txt.CatalogHeading(i.Tab)), singleTab: true);
            Current = results;
            Fire(results.EnsureLoadedAsync());
        }
    }

    internal static void Fire(Task task) => PageViewModel.Fire(task);
    internal static bool Matches(string text, string query) => PageViewModel.Matches(text, query);

    string PageTitle(string key) => Pages.FirstOrDefault(p => p.Key == key)?.Title ?? key;
}
