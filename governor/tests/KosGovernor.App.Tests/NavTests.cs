using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using KosGovernor.ViewModels;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>Where the window is (Phase 18 item 4): seven sections, the tabs of three of them, and the page each place shows.</summary>
public sealed class NavTests
{
    static readonly string[] Pages =
        ["Processes", "Rules", "Masks", "Gamemode", "GmPrograms", "GmGames", "Rtss", "GmOptions", "Director", "DirectorSettings", "Replay", "Panel", "Settings"];

    static List<string> Notices(Nav nav)
    {
        var seen = new List<string>();
        nav.PropertyChanged += (_, e) => seen.Add(e.PropertyName!);
        return seen;
    }

    [Fact]
    public void The_sidebar_has_seven_sections_and_three_of_them_have_tabs()
    {
        var nav = new Nav();
        Assert.Equal(new[] { "Processes", "Rules", "Gamemode", "Director", "Replay", "Panel", "Settings" }, nav.Sections.Select(s => s.Key));
        var tabs = nav.Sections.ToDictionary(s => s.Key, s => { nav.Section = s; return string.Join(",", nav.Tabs.Select(t => t.Key)); });
        Assert.Equal("Rules,Masks", tabs["Rules"]);
        Assert.Equal("Gamemode,GmPrograms,GmGames,Rtss,GmOptions", tabs["Gamemode"]);
        Assert.Equal("Director,DirectorSettings", tabs["Director"]);
        Assert.All(new[] { "Processes", "Replay", "Panel", "Settings" }, k => Assert.Equal("", tabs[k]));
        // Every place has a name to show: a tab with no title would be an empty tab.
        Assert.All(nav.Sections, s => { nav.Section = s; Assert.False(string.IsNullOrWhiteSpace(s.Title)); Assert.All(nav.Tabs, t => Assert.False(string.IsNullOrWhiteSpace(t.Title))); });
    }

    [Fact]
    public void It_opens_on_Processes_and_a_section_with_tabs_opens_on_its_first()
    {
        var nav = new Nav();
        Assert.Equal("Processes", nav.Page);
        Assert.False(nav.HasTabs);
        Assert.Null(nav.Tab);

        nav.Section = nav.Sections[2];
        Assert.True(nav.HasTabs);
        Assert.Equal("Gamemode", nav.Tab!.Key);
        Assert.Equal("Gamemode", nav.Page);
    }

    [Fact]
    public void Every_page_is_reached_by_its_key()
    {
        var nav = new Nav();
        foreach (var page in Pages)
        {
            nav.Show(page);
            Assert.Equal(page, nav.Page);
        }
        nav.Show("GmGames");
        Assert.Equal("Gamemode", nav.Section.Key);
        nav.Show("DirectorSettings");
        Assert.Equal("Director", nav.Section.Key);
        // The key of a section that has tabs is its first tab's: "Director" opens Now even after Settings was the tab left open.
        nav.Show("Director");
        Assert.Equal("Director", nav.Page);
    }

    [Fact]
    public void Coming_back_to_a_section_shows_the_tab_it_was_left_on()
    {
        var nav = new Nav();
        nav.Show("Masks");
        nav.Show("Rtss");
        nav.Section = nav.Sections[0];
        Assert.Equal("Processes", nav.Page);

        nav.Section = nav.Sections[1];
        Assert.Equal("Masks", nav.Page);
        nav.Section = nav.Sections[2];
        Assert.Equal("Rtss", nav.Page);
    }

    [Fact]
    public void What_is_not_a_place_changes_nothing()
    {
        var nav = new Nav();
        nav.Show("GmPrograms");
        var rules = new Nav();
        rules.Show("Masks");
        var seen = Notices(nav);

        nav.Section = null!;                                   // the list unselecting
        nav.Section = new SectionItem("Rules", "x", "x");      // not one of the sidebar's
        nav.Section = nav.Section;                             // the same
        nav.Tab = null;                                        // the tab list unselecting
        nav.Tab = rules.Tab;                                   // a tab of another section
        nav.Tab = nav.Tab;                                     // the same

        Assert.Equal("GmPrograms", nav.Page);
        Assert.Equal("Gamemode", nav.Section.Key);
        Assert.Empty(seen);
    }

    [Fact]
    public void A_new_section_or_tab_tells_the_window_what_changed()
    {
        var nav = new Nav();
        var seen = Notices(nav);

        nav.Section = nav.Sections[1];
        Assert.Equal(new[] { "HasTabs", "Page", "Section", "Tab", "Tabs" }, seen.Distinct().OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("Page", seen[^1]); // the page is read when everything else is in place

        seen.Clear();
        nav.Tab = nav.Tabs[1];
        Assert.Equal(new[] { "Page", "Tab" }, seen.OrderBy(n => n, StringComparer.Ordinal));
    }

    /// <summary>From the source: each page of <see cref="Nav"/> is drawn by exactly one element, and nothing asks for a page that is not one.</summary>
    [Fact]
    public void The_window_draws_every_page_once_and_asks_for_no_other()
    {
        var xaml = ViewsBaselineTests.Sources(".xaml");
        var code = ViewsBaselineTests.Sources(".cs");
        // Processes is what shows while no other page does; every other page has the one element its key makes visible.
        Assert.Contains("public bool ShowConfig => Nav.Page != \"Processes\";", code);
        var drawn = Regex.Matches(xaml, @"Binding Nav\.Page, Converter=\{StaticResource IsPage\}, ConverterParameter=(\w+)\}").Select(m => m.Groups[1].Value);
        Assert.Equal(Pages.Where(p => p != "Processes").OrderBy(p => p, StringComparer.Ordinal), drawn.OrderBy(p => p, StringComparer.Ordinal));

        var asked = Regex.Matches(code, @"ShowSection\([^;]*").SelectMany(m => Regex.Matches(m.Value, @"""(\w+)""")).Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(xaml, @"CommandParameter=""(\w+)""\s+Command=""\{Binding DataContext\.OpenDirectorCommand").Select(m => m.Groups[1].Value))
            .Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Director", "DirectorSettings", "Gamemode", "GmPrograms", "Rules" }, asked);
        Assert.All(asked, k => Assert.Contains(k, Pages));
    }

    /// <summary>
    /// The window's tab list is one control for every section, bound as in MainWindow.xaml. A list whose selected item goes away
    /// with its items doesn't take the new section's tab by itself: this goes through a real ListBox.
    /// </summary>
    [Fact]
    public void The_tab_list_marks_the_tab_of_the_section_it_came_to() => OnSta(() =>
    {
        var nav = new Nav();
        var list = new ListBox { DataContext = nav };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(Nav.Tabs)));
        list.SetBinding(Selector.SelectedItemProperty, new Binding(nameof(Nav.Tab)) { Mode = BindingMode.TwoWay });
        // In a window (off screen), as in the app: the list has made a container for each tab when the section changes.
        var window = new System.Windows.Window { Content = list, Left = -20000, Top = -20000, Width = 900, Height = 120, ShowInTaskbar = false, ShowActivated = false, WindowStyle = System.Windows.WindowStyle.None };
        window.Show();
        try
        {
            string? Marked()
            {
                list.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); // layout has run
                var marked = nav.Tabs.Where(t => list.ItemContainerGenerator.ContainerFromItem(t) is ListBoxItem { IsSelected: true }).Select(t => t.Key).ToArray();
                Assert.Equal(marked.SingleOrDefault(), (list.SelectedItem as NavTab)?.Key);
                return marked.SingleOrDefault();
            }

            nav.Show("Masks");
            Assert.Equal("Masks", Marked());
            nav.Show("Gamemode");                       // from a tab that is not the first, to another section with tabs
            Assert.Equal("Gamemode", Marked());
            Assert.Equal(5, list.Items.Count);

            list.SelectedItem = nav.Tabs[2];            // a click on Games
            Assert.Equal("GmGames", nav.Page);
            nav.Section = nav.Sections[3];
            Assert.Equal("Director", Marked());
            nav.Section = nav.Sections[2];
            Assert.Equal("GmGames", Marked());
            Assert.Equal("GmGames", nav.Page);

            nav.Section = nav.Sections[0];              // no tabs: nothing marked, and the sections keep their tab
            Assert.Null(Marked());
            Assert.Equal("Processes", nav.Page);
            nav.Section = nav.Sections[1];
            Assert.Equal("Masks", Marked());
        }
        finally { window.Close(); }
    });

    [Fact]
    public void A_page_shows_only_under_its_own_key()
    {
        var shows = new KosGovernor.Views.IsPage();
        object Visible(object? page, object? key) => shows.Convert(page!, typeof(System.Windows.Visibility), key!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(System.Windows.Visibility.Visible, Visible("Rules", "Rules"));
        Assert.Equal(System.Windows.Visibility.Collapsed, Visible("Masks", "Rules"));
        Assert.Equal(System.Windows.Visibility.Collapsed, Visible("rules", "Rules"));
        Assert.Equal(System.Windows.Visibility.Collapsed, Visible(null, "Rules"));
        Assert.Equal(System.Windows.Visibility.Collapsed, Visible(null, null));
    }

    /// <summary>Gamemode's state and switch stay over every tab of the section (they follow the section, not the page), and the tabs show only where there are some.</summary>
    [Fact]
    public void Gamemode_s_header_follows_the_section_and_the_tab_list_shows_where_there_are_tabs()
    {
        var xaml = ViewsBaselineTests.Sources(".xaml");
        Assert.Single(Regex.Matches(xaml, @"Visibility=""\{Binding Nav\.Section\.Key, Converter=\{StaticResource IsPage\}, ConverterParameter=Gamemode\}"""));
        Assert.Single(Regex.Matches(xaml, @"ItemsSource=""\{Binding Nav\.Tabs\}"" SelectedItem=""\{Binding Nav\.Tab, Mode=TwoWay\}"""));
        Assert.Single(Regex.Matches(xaml, @"Visibility=""\{Binding Nav\.HasTabs, Converter=\{StaticResource BoolToVis\}\}"""));
        Assert.Single(Regex.Matches(xaml, @"ItemsSource=""\{Binding Nav\.Sections\}"" SelectedItem=""\{Binding Nav\.Section, Mode=TwoWay\}"""));
    }

    internal static void OnSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
