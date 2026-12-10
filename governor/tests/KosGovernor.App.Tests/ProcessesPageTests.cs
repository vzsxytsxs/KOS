using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using KosGovernor.ViewModels;
using KosGovernor.Views;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Processes (Phase 18 item 4): the details of the selected processes are a drawer at the right of the table, each table has a
/// Columns button (the check boxes left Settings), and a process's threads are a page inside Processes (it was a window).
/// The window is read from its source: building it would read this PC's processes and the real config.
/// </summary>
public sealed class ProcessesPageTests
{
    internal static string View(string name) => File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Views", name));
    internal static string Model(string name) => File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "ViewModels", name));

    internal static string Between(string text, string from, string to)
    {
        var a = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, from);
        var b = text.IndexOf(to, a, StringComparison.Ordinal);
        Assert.True(b > a, to);
        return text[a..b];
    }

    static string Drawer() => Between(View("MainWindow.xaml"), "Style=\"{StaticResource Drawer}\"", "</ContentControl>");

    [Fact]
    public void The_details_are_a_drawer_at_the_right_of_the_table_and_hold_all_the_panel_had()
    {
        var page = Between(View("MainWindow.xaml"), "<!-- ===== Processes ===== -->", "<!-- ===== Rules, Gamemode");
        Assert.Contains("<ContentControl DockPanel.Dock=\"Right\" Style=\"{StaticResource Drawer}\"", page);
        Assert.Contains("DataContext=\"{Binding Panel}\" Visibility=\"Collapsed\" w:Motion.RevealWhen=\"{Binding IsOpen}\"", page);
        Assert.DoesNotContain("DockPanel.Dock=\"Bottom\"", page);                      // the panel under the table is gone
        Assert.True(page.IndexOf("Style=\"{StaticResource Drawer}\"", StringComparison.Ordinal) < page.IndexOf("<ListView x:Name=\"List\"", StringComparison.Ordinal)); // docked first: the table takes what is left

        var drawer = Drawer();
        foreach (var path in new[]
                 {
                     "Icon", "Title", "Subtitle", "CpuNow", "MemoryNow", "GpuNow", "ThreadsNow", "PathText", "IsDirectedGame", "DirectorText",
                     "CpuPriorities", "IoPriorities", "MemoryPriorities", "Modes", "Cpus", "ProcessorsText",
                     "RuleOn", "RuleLabel", "ToggleRuleCommand", "CanGamemode", "GamemodeOnly", "ToggleGamemodeOnlyCommand", "RuleNote", "SeeRulesCommand",
                     "ThreadsText", "CanOpenThreads", "OpenLocationCommand",
                 })
            Assert.True(Regex.IsMatch(drawer, @"\{Binding " + path + @"\b"), path);
        foreach (var handler in new[] { "OnClosePanel", "OnPanelThreads", "OnPanelMore", "OnPanelSuspend", "OnPanelEnd" })
            Assert.Single(Regex.Matches(drawer, "Click=\"" + handler + "\""));
        // The switches show what was read back; a click runs the command (they never write the value themselves).
        Assert.Contains("IsChecked=\"{Binding RuleOn, Mode=OneWay}\" Command=\"{Binding ToggleRuleCommand}\"", drawer);
        Assert.Contains("IsChecked=\"{Binding GamemodeOnly, Mode=OneWay}\" Command=\"{Binding ToggleGamemodeOnlyCommand}\"", drawer);
    }

    [Fact]
    public void More_opens_the_right_click_menu_and_Suspend_and_End_are_its_Apply_now_which_asks_first()
    {
        var code = View("MainWindow.xaml.cs");
        var more = Between(code, "void OnPanelMore(", "void OnPanelSuspend(");
        Assert.Contains("var menu = Menus.ForProcesses(_vm, rows, OpenThreads);", more);
        Assert.Contains("menu.IsOpen = true;", more);
        Assert.Contains("void OnMenu(object sender, ContextMenuEventArgs e)", code);       // the right click on the table stays
        Assert.Contains("List.ContextMenu = Menus.ForProcesses(_vm, rows, OpenThreads);", code);

        Assert.Contains("void OnPanelSuspend(object sender, RoutedEventArgs e) => _vm.ApplyNow(Menus.Owners(Selected), r => r.Action = RuleAction.Suspend);", code);
        Assert.Contains("void OnPanelEnd(object sender, RoutedEventArgs e) => _vm.ApplyNow(Menus.Owners(Selected), r => r.Action = RuleAction.Terminate);", code);
        // The menu's own entries make the same call ...
        var menus = View("Menus.cs");
        Assert.Contains("var owners = Owners(rows);", menus);                               // the same processes as the drawer's buttons
        Assert.Contains("vm.ApplyNow(owners, r => r.Action = RuleAction.Suspend)", menus);
        Assert.Contains("vm.ApplyNow(owners, r => r.Action = RuleAction.Terminate)", menus);
        // ... and that call asks before it suspends or ends a process.
        Assert.Contains("if (rule.Action is RuleAction.Terminate or RuleAction.Suspend && !Confirm(rule.Action, r)) continue;", Model("MainViewModel.cs"));
    }

    [Fact]
    public void Each_table_has_its_Columns_button_and_Settings_no_longer_lists_the_columns()
    {
        var window = View("MainWindow.xaml");
        Assert.Single(Regex.Matches(window, "<Button x:Name=\"ColumnsButton\"[^>]*Content=\"\\{x:Static t:Txt\\.GvColumns\\}\"[^>]*Click=\"OnColumns\""));
        Assert.Contains("void OnColumns(object sender, RoutedEventArgs e) => Menus.OpenColumns(ColumnsButton, _vm.Config.ProcessColumnOptions);", View("MainWindow.xaml.cs"));
        Assert.Single(Regex.Matches(View("ThreadsView.xaml"), "<Button x:Name=\"ColumnsButton\"[^>]*Content=\"\\{x:Static t:Txt\\.GvColumns\\}\"[^>]*Click=\"OnColumns\""));
        Assert.Contains("void OnColumns(object sender, RoutedEventArgs e) => Menus.OpenColumns(ColumnsButton, _main.Config.ThreadColumnOptions);", View("ThreadsView.xaml.cs"));
        Assert.DoesNotContain("ColumnOptions", window);
        // The saved names of the columns are the ones they had (the config file's hidden lists keep working).
        var config = Model("ConfigViewModel.cs");
        Assert.Contains("ProcessColumns = { \"Icon\", \"PID\", \"CPU %\", \"Memory\", \"GPU %\", \"VRAM\", \"CPU Priority\", \"I/O Priority\", \"Memory Priority\", \"Threads\", \"Status\", \"Boost\", \"Eco\", \"Affinity\", \"CPU Sets\" };", config);
        Assert.Contains("ThreadColumns = { \"Description\", \"Priority\", \"Base\", \"I/O\", \"Memory\", \"Ideal CPU\", \"Status\", \"Boost\", \"Module\" };", config);
    }

    [Fact]
    public void The_Columns_menu_ticks_what_shows_and_a_tick_changes_that_column_only() => NavTests.OnSta(() =>
    {
        var changes = new List<string>();
        var columns = new[] { "PID", "Memory", "Eco" }.Select(k => new ColumnOption(k, k != "Eco", (key, visible) => changes.Add($"{key}={visible}"), k + "!")).ToList();

        var menu = Menus.ForColumns(columns);
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal(new[] { "PID!", "Memory!", "Eco!" }, items.Select(i => (string)i.Header));
        Assert.Equal(new[] { true, true, false }, items.Select(i => i.IsChecked));
        Assert.All(items, i => { Assert.True(i.IsCheckable); Assert.True(i.StaysOpenOnClick); });

        void Click(MenuItem item) { item.IsChecked = !item.IsChecked; item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); } // what a click does to a checkable entry
        Click(items[1]);
        Click(items[2]);
        Assert.Equal(new[] { "Memory=False", "Eco=True" }, changes);
        Assert.Equal(new[] { true, false, true }, columns.Select(c => c.IsVisible));
    });

    [Fact]
    public void The_threads_are_a_page_inside_Processes_with_the_table_the_searches_and_the_menu_the_window_had()
    {
        var xaml = View("ThreadsView.xaml");
        Assert.StartsWith("<UserControl x:Class=\"KosGovernor.Views.ThreadsView\"", xaml);
        Assert.Contains("<TextBox x:Name=\"DescriptionSearch\"", xaml);
        Assert.Contains("<TextBox x:Name=\"ModuleSearch\"", xaml);
        Assert.Equal(2, Regex.Matches(xaml, "TextChanged=\"OnSearch\"").Count);
        Assert.Contains("<ListView x:Name=\"List\" Style=\"{StaticResource GridList}\" SelectionMode=\"Extended\" ContextMenuOpening=\"OnMenu\"", xaml);
        Assert.Contains("Content=\"{x:Static t:Txt.GcSecProcesses}\" Click=\"OnBack\"", xaml);
        Assert.Contains("<TextBlock x:Name=\"Status\"", xaml);

        var code = View("ThreadsView.xaml.cs");
        Assert.Contains("public partial class ThreadsView : UserControl", code);
        Assert.Equal(new[] { "TID", "Description", "Priority", "Base", "I/O", "Memory", "Ideal CPU", "Status", "Boost", "Module" },
            Regex.Matches(Between(code, "static readonly ColumnDef[] Defs =", "};"), "new\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value));
        Assert.Contains("List.ContextMenu = Menus.ForThreads(this, rows);", code);
        Assert.Contains("void OnBack(object sender, RoutedEventArgs e) => _back();", code);

        var files = Directory.GetFiles(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Views")).Select(Path.GetFileName).ToList();
        Assert.DoesNotContain("ThreadsWindow.xaml", files);
        Assert.DoesNotContain("ThreadsWindow", ViewsBaselineTests.Sources(".cs"));
    }

    [Fact]
    public void The_threads_page_reads_only_while_it_shows()
    {
        var code = View("ThreadsView.xaml.cs");
        // One timer, at the window's interval, as the window had: nothing was added.
        Assert.Contains("readonly DispatcherTimer _timer = new();", code);
        Assert.Single(Regex.Matches(code, "Timer\\b"));
        Assert.Contains("_timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(Config.General.GuiIntervalMs, Validation.MinGuiMs, Validation.MaxGuiMs));", code);
        var close = Between(code, "public void Close()", "public void Pause(");
        Assert.Contains("_ended = true;", close);
        Assert.Contains("_timer.Stop();", close);
        Assert.Contains("_main.Config.ColumnsChanged -= ShowColumns;", close);
        var pause = Between(code, "public void Pause(bool paused)", "public void FocusSearch()");
        Assert.Contains("if (_ended) return;", pause);                                    // a closed page, or an ended process, never starts again
        Assert.Contains("if (paused) _timer.Stop(); else { _timer.Start(); _ = RefreshAsync(); }", pause);
        Assert.Contains("if (_refreshing || _ended) return;", code);

        var window = View("MainWindow.xaml.cs");
        var open = Between(window, "void OpenThreads(ProcessRow row)", "void CloseThreads()");
        Assert.Contains("CloseThreads();", open);                                         // one page: opening another process's threads closes the first
        Assert.Contains("ThreadsHost.Content = _threads = new ThreadsView(_vm, row, CloseThreads);", open);
        Assert.Contains("ProcessesBody.Visibility = Header.Visibility = Visibility.Collapsed;", open);
        var closeThreads = Between(window, "void CloseThreads()", "    // The details panel follows");
        foreach (var line in new[] { "_threads.Close();", "_threads = null;", "ThreadsHost.Content = null;", "ThreadsHost.Visibility = Visibility.Collapsed;", "ProcessesBody.Visibility = Visibility.Visible;", "Header.ClearValue(VisibilityProperty);" })
            Assert.Contains(line, closeThreads);
        // Leaving Processes, closing the window and minimizing it.
        Assert.Contains("_vm.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page) && _vm.ShowConfig) CloseThreads(); };", window);
        Assert.Contains("Closed += (_, _) => CloseThreads();", window);
        Assert.Contains("_threads?.Pause(!visible);", window);
        // The page's host and the table share the section's place.
        var page = Between(View("MainWindow.xaml"), "<!-- ===== Processes ===== -->", "<!-- ===== Rules, Gamemode");
        Assert.Contains("<ContentControl x:Name=\"ThreadsHost\" Focusable=\"False\" Visibility=\"Collapsed\" />", page);
        Assert.Contains("<DockPanel x:Name=\"ProcessesBody\">", page);
        Assert.Contains("<Grid x:Name=\"Header\" DockPanel.Dock=\"Top\"", View("MainWindow.xaml"));
    }

    /// <summary>The style is read from the theme's source and put on a real table that scrolls both ways (as Processes does beside the drawer).</summary>
    [Fact]
    public void A_table_that_scrolls_both_ways_keeps_its_header_and_bars_and_paints_no_corner() => NavTests.OnSta(() =>
    {
        var theme = File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Themes", "Styles.xaml"));
        var source = Between(theme, "<Style x:Key=\"{x:Static GridView.GridViewScrollViewerStyleKey}\"", "<Style x:Key=\"GridList\"").TrimEnd();
        var context = new System.Windows.Markup.ParserContext();
        context.XmlnsDictionary.Add("", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        context.XmlnsDictionary.Add("x", "http://schemas.microsoft.com/winfx/2006/xaml");
        var style = (Style)System.Windows.Markup.XamlReader.Parse(source, context);

        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = "Name", Width = 300, DisplayMemberBinding = new System.Windows.Data.Binding(".") });
        view.Columns.Add(new GridViewColumn { Header = "PID", Width = 300, DisplayMemberBinding = new System.Windows.Data.Binding("Length") });
        var list = new ListView { View = view, ItemsSource = Enumerable.Range(0, 200).Select(i => "row " + i).ToArray() };
        list.Resources.Add(GridView.GridViewScrollViewerStyleKey, style);
        var window = new Window { Content = list, Left = -20000, Top = -20000, Width = 300, Height = 300, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        window.Show();
        try
        {
            void Settle() => list.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Settle();
            var scroll = Descendants(list).OfType<ScrollViewer>().First();
            Assert.Same(style, scroll.Style);
            Assert.Equal(Visibility.Visible, scroll.ComputedHorizontalScrollBarVisibility);
            Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
            Assert.Equal(new[] { "Name", "PID" }, Descendants(scroll).OfType<GridViewColumnHeader>().Where(h => h.Column is not null).Select(h => (string)h.Content).Order()); // the tree holds them last first
            Assert.True(Descendants(scroll).OfType<ListViewItem>().Any());                // the rows are drawn
            Assert.Equal(2, Descendants(scroll).OfType<System.Windows.Controls.Primitives.ScrollBar>().Count(b => b.IsVisible && b.Name.StartsWith("PART_")));
            // Nothing white: WPF's own style paints the corner between the two bars with white lines over the system's light grey.
            Assert.DoesNotContain(Descendants(scroll).OfType<System.Windows.Shapes.Shape>(), r => r.Fill is System.Windows.Media.SolidColorBrush { Color: var c } && c == System.Windows.Media.Colors.White);
            // The header row goes sideways with the rows.
            var header = Descendants(scroll).OfType<ScrollViewer>().Single(v => Descendants(v).OfType<GridViewHeaderRowPresenter>().Any());
            Assert.Equal(0, header.HorizontalOffset);
            scroll.ScrollToHorizontalOffset(120);
            Settle();
            Assert.Equal(120, scroll.HorizontalOffset);
            Assert.Equal(120, header.HorizontalOffset);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void A_service_s_row_stands_for_the_process_that_hosts_it_once()
    {
        ProcessRow Process(int pid) => new(new KosGovernor.Core.ProcessEntry(pid, 0, "svchost.exe", 1, 8, 0, 0, 0, []), _ => { });
        var (host, other) = (Process(100), Process(200));
        var (first, second) = (new ProcessRow(host, new KosGovernor.Core.HostedService("Dnscache", "DNS Client")), new ProcessRow(host, new KosGovernor.Core.HostedService("Dhcp", "DHCP Client")));
        Assert.Equal(new[] { host, other }, Menus.Owners([first, other, second, host]));
        Assert.Equal(new[] { other }, Menus.Owners([other]));
    }

    [Fact]
    public void A_row_is_named_by_what_it_shows()
    {
        // UI Automation names a list's row by its ToString: a class's own is its type name ("KosGovernor.ViewModels.ProcessRow", read in the real window).
        Assert.Equal("svchost.exe", new ProcessRow(new KosGovernor.Core.ProcessEntry(100, 0, "svchost.exe", 1, 8, 0, 0, 0, []), _ => { }).ToString());
        Assert.Equal("game.exe", new RuleRow { Title = "game.exe", Summary = "CPU High" }.ToString());
        Assert.Equal("Volume", new ConfigViewModel.PanelPartOption(null!, "volume", "Volume", "help").ToString());   // the owner is only asked for the switch's state
    }

    static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    [Fact]
    public void The_drawer_s_CPU_priorities_are_two_a_row_and_the_More_line_wraps()
    {
        var drawer = Drawer();
        // Three a row cut "Abaixo do normal" at 330 px.
        Assert.Contains("<ItemsControl ItemsSource=\"{Binding CpuPriorities}\" ItemTemplate=\"{StaticResource Option}\" Focusable=\"False\">\r\n                                            <ItemsControl.ItemsPanel><ItemsPanelTemplate><UniformGrid Columns=\"2\" />", drawer);
        Assert.Matches("<TextBlock Text=\"\\{x:Static t:Txt\\.GvMoreHint\\}\"[^>]*TextWrapping=\"Wrap\"", drawer);
    }
}
