using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The base every KOS app's screens are built on (Phase 18): one dictionary of colours, sizes, base controls and molds
/// (KosToolbox.Wpf, Themes/Base.xaml), the radius rule, the pending bar, the row that opens its explanation and the sidebar's
/// categories that stay closed.
/// </summary>
[Collection("AppPaths.DataRoot")] // the preferences file and Motion's switch are statics
public sealed class UiBaseTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));
    readonly Func<bool> _animations = Motion.Enabled;

    public UiBaseTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
    }

    public void Dispose()
    {
        Motion.Enabled = _animations;
        AppPaths.DataRoot = TestSandbox.DataRoot;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    // ----- the XAML of every app, as text -----

    static readonly string Repo = FindRepo();
    const string BasePath = "toolbox/src/KosToolbox.Wpf/Themes/Base.xaml";
    static readonly string[] AppFolders = ["toolbox/src/KosToolbox", "toolbox/src/KosFirewall", "builder/src/KosBuilder", "governor/src/KosGovernor"];

    static string FindRepo()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, BasePath))) return dir.FullName;
        throw new FileNotFoundException(BasePath + " was not found above " + AppContext.BaseDirectory);
    }

    static IEnumerable<(string File, string Text)> AppXaml() => AppFolders
        .SelectMany(f => Directory.EnumerateFiles(Path.Combine(Repo, f), "*.xaml", SearchOption.AllDirectories))
        .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]"))
        .Select(f => (Path.GetRelativePath(Repo, f), File.ReadAllText(f)));

    static string BaseXaml => File.ReadAllText(Path.Combine(Repo, BasePath));

    internal static IEnumerable<string> KeysOf(string xaml) => Regex.Matches(xaml, "x:Key=\"([^\"{]+)\"").Select(m => m.Groups[1].Value);

    [Fact]
    public void TheDataListSelectsTheRowThatWasClicked()
    {
        // Every table of the apps is a DataList: the rule is on the mold, not on each page.
        var list = Regex.Match(BaseXaml, @"<Style x:Key=""DataList"" TargetType=""ListBox"">[\s\S]*?<Setter Property=""Template"">").Value;
        Assert.Contains(@"<Setter Property=""w:ListClick.NoDrag"" Value=""True"" />", list);
    }

    [Fact]
    public void NoAppDefinesAgainAKeyTheSharedBaseOwns()
    {
        var owned = KeysOf(BaseXaml).ToHashSet();
        Assert.Contains("CardBrush", owned);
        Assert.Contains("Switch", owned);
        Assert.True(owned.Count > 60, "Base.xaml lost its keys");
        var again = AppXaml().SelectMany(x => KeysOf(x.Text).Where(owned.Contains).Select(k => $"{x.File}: {k}")).ToList();
        Assert.True(again.Count == 0, "defined again outside Base.xaml: " + string.Join("; ", again));
        // and each app's theme takes the base in
        foreach (var theme in new[] { "toolbox/src/KosToolbox/Themes/Theme.xaml", "governor/src/KosGovernor/Themes/Theme.xaml" })
            Assert.Contains("/KosToolbox.Wpf;component/Themes/Base.xaml", File.ReadAllText(Path.Combine(Repo, theme)));
    }

    [Fact]
    public void TheWindowsSharedDictionaryIsMergedByEachAppRightAfterTheBase()
    {
        // AppShell.xaml's styles are based on Base.xaml's keys, and those resolve only at the application's level: merged inside
        // another dictionary (next to Base.xaml in Theme.xaml) its InfoIcon can't find Icon and a page using it fails to open.
        const string Shell = "/KosToolbox.Wpf;component/Themes/AppShell.xaml";
        foreach (var (app, before) in new[] { ("toolbox/src/KosToolbox/App.xaml", "Themes/Theme.xaml"), ("toolbox/src/KosFirewall/App.xaml", "/KosToolbox.Wpf;component/Themes/Base.xaml"),
                                              ("builder/src/KosBuilder/App.xaml", "/KosToolbox;component/Themes/Theme.xaml") })
        {
            var text = File.ReadAllText(Path.Combine(Repo, app));
            Assert.True(text.IndexOf(before, StringComparison.Ordinal) is >= 0 and var b && text.IndexOf(Shell, StringComparison.Ordinal) > b, $"{app}: AppShell.xaml right after {before}");
        }
        Assert.Equal(["builder/src/KosBuilder/App.xaml", "toolbox/src/KosFirewall/App.xaml", "toolbox/src/KosToolbox/App.xaml"],
            AppXaml().Where(x => x.Text.Contains(Shell, StringComparison.Ordinal)).Select(x => x.File.Replace('\\', '/')).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void KosFirewallReferencesOnlyTheSharedLibraries()
    {
        // KOS Firewall runs as administrator: it carries the shared window (KosToolbox.Wpf) and the logic (KosToolbox.Core), never the
        // toolbox's exe, which would bring KosGovernor.Core and the rest of the toolbox into its process.
        var project = File.ReadAllText(Path.Combine(Repo, "toolbox/src/KosFirewall/KosFirewall.csproj"));
        Assert.Equal(["..\\KosToolbox.Core\\KosToolbox.Core.csproj", "..\\KosToolbox.Wpf\\KosToolbox.Wpf.csproj"],
            Regex.Matches(project, "<ProjectReference Include=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal));
    }

    /// <summary>The corner tokens: what a literal may not say, a token does.</summary>
    static readonly Dictionary<string, string> Radii = new()
    {
        ["InnerRadius"] = "6", ["ChipRadius"] = "7", ["ControlRadius"] = "8",     // controls: buttons, filters, selectors, fields, tags
        ["CardRadius"] = "12", ["SheetRadius"] = "14", ["SheetFootRadius"] = "0,0,13,13", // cards and the sheet (its foot, inside the border)
    };

    /// <summary>The radius problems of one XAML text: a literal corner above 8 px anywhere but a switch's track, or a token that isn't one of the six.</summary>
    internal static List<string> RadiusProblems(string xaml)
    {
        var problems = new List<string>();
        foreach (var line in xaml.Split('\n'))
        {
            foreach (Match m in Regex.Matches(line, "(?:CornerRadius(?:\" Value)?|RadiusX|RadiusY)=\"([^\"]*)\""))
            {
                var value = m.Groups[1].Value;
                if (Regex.Match(value, @"^\{StaticResource (\w+)\}$") is { Success: true } token)
                {
                    if (!Radii.ContainsKey(token.Groups[1].Value)) problems.Add(line.Trim());
                }
                else if (Regex.IsMatch(value, @"^[\d., ]+$"))
                {
                    var largest = value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Max(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                    // only the switch (and the slider's thumb, an Ellipse) is round; a shape placed on a Canvas is a drawing (a device's picture), not a control
                    if (largest > 8 && !line.Contains("x:Name=\"Track") && !line.Contains("Canvas.Left=")) problems.Add(line.Trim());
                }
                // a TemplateBinding or a Binding takes its value from one of the above
            }
        }
        return problems;
    }

    [Fact]
    public void ControlsHaveCornersOfAtMost8_CardsAndTheSheetUseTheirTokens_OnlyTheSwitchIsRound()
    {
        var baseXaml = BaseXaml;
        foreach (var (key, value) in Radii) Assert.Contains($"<CornerRadius x:Key=\"{key}\">{value}</CornerRadius>", baseXaml);
        Assert.Equal(Radii.Count, Regex.Matches(baseXaml, "<CornerRadius x:Key=").Count);
        Assert.All(AppXaml(), x => Assert.DoesNotContain("<CornerRadius x:Key=", x.Text)); // no token of an app's own
        var problems = AppXaml().Append((File: BasePath, Text: baseXaml)).SelectMany(x => RadiusProblems(x.Text).Select(p => $"{x.File}: {p}")).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));

        // the rule itself: what it lets through and what it catches
        Assert.Empty(RadiusProblems("<Border CornerRadius=\"8\" /><Border CornerRadius=\"{StaticResource CardRadius}\" /><Border x:Name=\"Track\" CornerRadius=\"10\" />"));
        Assert.Empty(RadiusProblems("<Border CornerRadius=\"{TemplateBinding Border.CornerRadius}\" /><Setter Property=\"CornerRadius\" Value=\"3,0,0,3\" />"));
        Assert.Single(RadiusProblems("<Border CornerRadius=\"9\" />"));
        Assert.Single(RadiusProblems("<Border CornerRadius=\"10,0,0,0\" />"));
        Assert.Single(RadiusProblems("<Setter Property=\"CornerRadius\" Value=\"20\" />"));
        Assert.Single(RadiusProblems("<Rectangle RadiusX=\"13\" RadiusY=\"4\" />"));
        Assert.Empty(RadiusProblems("<Rectangle Canvas.Left=\"20\" Width=\"56\" RadiusX=\"26\" RadiusY=\"26\" />"));
        Assert.Single(RadiusProblems("<Border CornerRadius=\"{StaticResource PillRadius}\" />"));
    }

    // ----- the base, loaded -----

    static ResourceDictionary LoadBase() => (ResourceDictionary)Application.LoadComponent(new Uri("/KosToolbox.Wpf;component/Themes/Base.xaml", UriKind.Relative));

    static T Shown<T>(ResourceDictionary theme, T element) where T : FrameworkElement
    {
        element.Resources.MergedDictionaries.Add(theme);
        element.Measure(new Size(900, 600));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
        return element;
    }

    static IEnumerable<T> Inside<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    [Fact]
    public void EveryStyleAndMoldOfTheBaseBuilds() => LayoutSystemTests.OnSta(() =>
    {
        Motion.Enabled = () => false;
        var theme = LoadBase();
        var built = 0;
        foreach (var key in theme.Keys.Cast<object>().ToList())
        {
            if (theme[key] is not Style { TargetType: { } type } style || type.IsAbstract || !typeof(FrameworkElement).IsAssignableFrom(type)) continue;
            var element = (FrameworkElement)Activator.CreateInstance(type)!;
            element.Style = style;
            if (element is ItemsControl list) { list.Items.Add("one"); list.Items.Add("two"); }
            else if (element is ContentControl content) content.Content = "text";
            Shown(theme, element); // a wrong resource, property or template of the style throws here
            built++;
        }
        Assert.True(built > 40, $"only {built} styles were built");
        // the colours and sizes of the approved design
        Assert.Equal(Color.FromRgb(0x08, 0x08, 0x0A), ((SolidColorBrush)theme["BgBrush"]).Color);
        Assert.Equal(Color.FromRgb(0x0E, 0x0E, 0x11), ((SolidColorBrush)theme["SheetBrush"]).Color);
        Assert.Equal(Color.FromRgb(0x14, 0x14, 0x18), ((SolidColorBrush)theme["CardBrush"]).Color);
        Assert.Equal(new CornerRadius(8), theme["ControlRadius"]);
        Assert.Equal(new CornerRadius(12), theme["CardRadius"]);
        Assert.Equal(new CornerRadius(14), theme["SheetRadius"]);
        Assert.Equal(330.0, Shown(theme, new ContentControl { Style = (Style)theme["Drawer"], Content = "x" }).ActualWidth);
    });

    [Fact]
    public void ASettingRowOpensItsExplanationOnAClick_AndClosesOnTheNext() => LayoutSystemTests.OnSta(() =>
    {
        Motion.Enabled = () => false; // the fade's end is the state checked here
        var theme = LoadBase();
        var row = Shown(theme, new Expander { Style = (Style)theme["SettingItem"], Header = "Power Throttling", Content = "What it does." });
        var line = Assert.Single(Inside<ToggleButton>(row));
        var more = Inside<ContentPresenter>(row).Single(p => ReferenceEquals(p.TemplatedParent, row));
        Assert.False(row.IsExpanded);
        Assert.Equal(Visibility.Collapsed, more.Visibility); // nothing open by default
        Assert.True(line.ActualHeight >= 42);

        line.IsChecked = true; // what a click on the line (or Enter, Space on it) does
        row.UpdateLayout();
        Assert.True(row.IsExpanded);
        Assert.Equal(Visibility.Visible, more.Visibility);
        Assert.Equal("What it does.", Assert.Single(Inside<TextBlock>(more)).Text);

        line.IsChecked = false;
        row.UpdateLayout();
        Assert.False(row.IsExpanded);
        Assert.Equal(Visibility.Collapsed, more.Visibility);

        row.IsExpanded = true; // opened by the view model: the line shows it
        Assert.True(line.IsChecked);
    });

    // ----- the pending bar -----

    [Fact]
    public async Task ThePendingBarCountsWhatWaits_AppliesOrDiscardsIt_AndGoesAwayWithNothingPending()
    {
        int applied = 0, discarded = 0;
        var page = new SamplePage("p");
        Assert.Null(page.PendingBar); // a page that applies at once has none
        var bar = page.Use(() => { applied++; return Task.CompletedTask; }, () => discarded++);
        Assert.Same(bar, page.PendingBar);
        var raised = new List<string?>();
        bar.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.False(bar.IsVisible); // only while there is a change
        bar.Count = 1;
        Assert.True(bar.IsVisible);
        Assert.Equal("1 change not applied", bar.Text);
        bar.Count = 3;
        Assert.Equal("3 changes not applied", bar.Text);
        Assert.Equal(2, raised.Count(n => n == nameof(PendingBar.Text)));
        Assert.Contains(nameof(PendingBar.IsVisible), raised);
        Assert.Equal((Txt.Discard, Txt.Apply), (bar.DiscardText, bar.ApplyText));

        bar.DiscardCommand.Execute(null);
        Assert.Equal((0, 1), (applied, discarded));
        bar.ApplyCommand.Execute(null);
        await Task.Yield();
        Assert.Equal((1, 1), (applied, discarded));

        bar.Count = 0; // the page counted again after applying or discarding
        Assert.False(bar.IsVisible);
        bar.Count = -2;
        Assert.Equal(0, bar.Count);
        Assert.False(bar.IsVisible);
    }

    [Fact]
    public void ThePendingBarSaysTheCountInBothLanguages()
    {
        Assert.Equal("4 changes not applied", Txt.ChangesNotApplied(4));
        using var portuguese = UiLanguage.Use(true); // this test alone: the others keep reading English
        Assert.Equal("1 alteração não aplicada", Txt.ChangesNotApplied(1));
        Assert.Equal("4 alterações não aplicadas", Txt.ChangesNotApplied(4));
    }

    // ----- the sidebar's categories -----

    sealed class SamplePage(string key) : PageViewModel(key, key, "", "")
    {
        public PendingBar Use(Func<Task> apply, Action discard) => UsePending(apply, discard);
    }

    [Fact]
    public void AClosedCategoryStaysClosedAcrossRuns_AndOpensForAPageReachedFromElsewhere()
    {
        PageViewModel? selected = null;
        SamplePage power = new("power"), startup = new("startup");
        var settings = new AppSettings();
        NavListViewModel Tune(AppSettings s) => new(p => selected = p, s, "tune", "Tune", power);
        var tune = Tune(settings);
        var system = new NavListViewModel(p => selected = p, settings, "system", "System", startup);
        Assert.Equal("TUNE", tune.Header);
        Assert.True(tune.IsOpen); // every category shows its pages until it is closed
        Assert.True(tune.ShowsPages);

        var raised = new List<string?>();
        tune.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        tune.IsOpen = false; // a click on its name
        Assert.False(tune.ShowsPages);
        Assert.Equal([nameof(NavListViewModel.IsOpen), nameof(NavListViewModel.ShowsPages)], raised);
        Assert.True(system.IsOpen); // the others stay as they were

        // the next run: the preferences file has it
        var next = JsonFile.Load<AppSettings>(AppPaths.Settings);
        Assert.Equal(["tune"], next.NavClosedGroups);
        Assert.False(Tune(next).IsOpen);
        Assert.StartsWith(_dir, AppPaths.Settings);

        // collapsed to icons there are no names to open a category by: its pages show, and the choice is kept for the open sidebar
        tune.IconsOnly = true;
        Assert.True(tune.ShowsPages);
        Assert.False(tune.IsOpen);
        tune.IconsOnly = false;
        Assert.False(tune.ShowsPages);

        // marking the page shown doesn't open a category the user closed (the start on Home)...
        tune.Show(power);
        Assert.Same(power, tune.Selected);
        Assert.False(tune.IsOpen);
        // ...a page reached by a link, the search or the command line does, and that is kept too
        system.Reveal(power);
        tune.Reveal(power);
        Assert.Null(system.Selected);
        Assert.True(tune.IsOpen);
        Assert.Empty(JsonFile.Load<AppSettings>(AppPaths.Settings).NavClosedGroups);

        tune.Selected = power; // a click on a page asks the window for it
        Assert.Same(power, selected);
    }

    [Fact]
    public void TheWindowsSourceWiresTheCategoriesTheSearchThePendingBarAndTheDrawer()
    {
        // only what the source says (building the window's view model reads this PC); what these members do is in the tests above
        var vm = File.ReadAllText(Path.Combine(Repo, "toolbox/src/KosToolbox/ViewModels/MainViewModel.cs"));
        Assert.Contains("], select, AppSettings.Current, _navCollapsed);", vm);                     // the places are Arrange's (NavLayoutTests)
        Assert.Contains("Reveal(NavGroups.Append(Foot), value);", vm);
        Assert.Contains("foreach (var group in NavGroups) group.IconsOnly = value;", vm);
        Assert.Contains("(NavGroups, Foot, Pages) = Arrange(", vm);
        Assert.Contains("public IReadOnlyList<AppLinkViewModel> AppLinks { get; } = SidebarApps(KosAppLinks());", vm);
        var window = File.ReadAllText(Path.Combine(Repo, "toolbox/src/KosToolbox/Views/MainWindow.xaml"));
        Assert.Contains("IsChecked=\"{Binding IsOpen, Mode=TwoWay}\"", window);              // the category's name closes and opens it
        Assert.Contains("w:Motion.RevealWhen=\"{Binding ShowsPages}\"", window);
        Assert.Contains("ItemsSource=\"{Binding AppLinks}\"", window);                         // the other apps
        Assert.Contains("Content=\"{Binding Current.PendingBar}\"", window);                   // the page's pending bar at the sheet's foot
        Assert.Contains("Content=\"{Binding Current.Drawer}\"", window);                       // and its drawer
        Assert.Contains("Text=\"{Binding Current.NavPage.Title}\"", window);                   // a tab of Home or Settings keeps the entry's title
        Assert.Contains("DataContext=\"{Binding Current.PageTabs}\" ItemsSource=\"{Binding Tabs}\" SelectedItem=\"{Binding Selected, Mode=TwoWay}\"", window);
        var tools = File.ReadAllText(Path.Combine(Repo, "toolbox/src/KosToolbox/Views/PageTemplates.xaml"));
        Assert.Contains("<ItemsControl ItemsSource=\"{Binding Cards}\"", tools);                 // Tools › Programs: KOS Builder first, then the folder's programs
        Assert.Contains("x:Name=\"Search\" Text=\"{Binding SearchText, UpdateSourceTrigger=PropertyChanged, Delay=200}\"", window);
        // Tab walks the sidebar as it is seen: the search, the categories, then the foot (seen in the real window, 2026-12-09)
        Assert.Contains("<StackPanel DockPanel.Dock=\"Top\" KeyboardNavigation.TabNavigation=\"Local\" KeyboardNavigation.TabIndex=\"0\">", window);
        Assert.Contains("KeyboardNavigation.TabNavigation=\"Local\" KeyboardNavigation.TabIndex=\"1\">\r\n                    <ItemsControl ItemsSource=\"{Binding NavGroups}\"", window.ReplaceLineEndings("\r\n"));
        Assert.Contains("<StackPanel DockPanel.Dock=\"Bottom\" KeyboardNavigation.TabNavigation=\"Local\" KeyboardNavigation.TabIndex=\"2\">", window);
        var code = File.ReadAllText(Path.Combine(Repo, "toolbox/src/KosToolbox/Views/MainWindow.xaml.cs"));
        Assert.Contains("e.Key is Key.K or Key.F && Keyboard.Modifiers == ModifierKeys.Control", code); // Ctrl+K, and Ctrl+F as before
    }
}
