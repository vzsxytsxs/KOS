using System.Text.RegularExpressions;
using KosFirewallApp;
using KosToolbox.Core.Firewall;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// KOS Firewall's page in the shared window: its six side bar entries, the drawer of a program's rule and of New rule, and its view
/// read as source. Nothing here reads or changes the firewall: no command that saves is executed (the test run is elevated on the
/// build server, where they would work), and only the entries that load nothing (Apps, Rules) are opened.
/// </summary>
public sealed class FirewallPageTests
{
    static FirewallRuleRow Row(FirewallPageViewModel page, string id, string name) =>
        new(new FirewallRule { Id = id, Kind = FirewallRuleKind.App, Name = name, Path = @"C:\Nowhere\" + name + ".exe" }, page);

    [Fact]
    public void ARowAndAStepAreNamedByWhatTheyShow()
    {
        // UI Automation names a list's row by its ToString: a class's own is its type name ("KosFirewallApp.FirewallRuleRow" and
        // "KosToolbox.ViewModels.StepItem", read in the real windows of KOS Firewall and KOS Builder).
        var row = Row(new FirewallPageViewModel(), "a", "Program a");
        Assert.Equal("Program a", row.Name);
        Assert.Equal(row.Name, row.ToString());
        Assert.Equal("2. Checks", new KosToolbox.ViewModels.StepItem("2. Checks").ToString());
    }

    static FirewallPageViewModel PageWith(params string[] ids)
    {
        var page = new FirewallPageViewModel();
        page.AppRows = ids.Select(id => Row(page, id, "Program " + id)).ToList();
        return page;
    }

    [Fact]
    public void TheSideBarHasTheSixEntriesAllThisPageAndAppsOpen()
    {
        var page = new FirewallPageViewModel();

        Assert.Equal(["apps", "services", "store", "rules", "log", "hosts"], page.Entries.Select(e => e.Key));
        Assert.All(page.Entries, e => Assert.Same(page, e.Page));
        Assert.All(page.Entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Title) || string.IsNullOrWhiteSpace(e.Glyph)));
        Assert.Equal("apps", page.Selected.Key);
        Assert.True(page.IsAppsTab);
    }

    [Fact]
    public void AProgramsRowOpensItsRuleInTheDrawer()
    {
        var page = PageWith("a", "b");
        Assert.Null(page.Drawer);

        page.SelectedApp = page.AppRows[1];

        var drawer = Assert.IsType<FirewallAppDrawer>(page.Drawer);
        Assert.Same(page.AppRows[1], drawer.Row);

        // Another row: the same drawer shows it.
        page.SelectedApp = page.AppRows[0];
        Assert.Same(drawer, page.Drawer);
        Assert.Same(page.AppRows[0], drawer.Row);
    }

    [Fact]
    public void RowsReadBackAfterAChangeKeepTheDrawerOnTheSameProgram()
    {
        var page = PageWith("a", "b");
        page.SelectedApp = page.AppRows[1];
        var drawer = page.Drawer;

        page.AppRows = [Row(page, "a", "Program a"), Row(page, "b", "Program b")]; // what every change does: new rows of the same rules

        Assert.Same(drawer, page.Drawer);
        Assert.Same(page.AppRows[1], page.SelectedApp);
        Assert.Same(page.AppRows[1], ((FirewallAppDrawer)page.Drawer!).Row);
    }

    [Fact]
    public void ARemovedProgramClosesItsDrawer()
    {
        var page = PageWith("a", "b");
        page.SelectedApp = page.AppRows[1];

        page.AppRows = [Row(page, "a", "Program a")];

        Assert.Null(page.Drawer);
        Assert.Null(page.SelectedApp);
    }

    [Fact]
    public void ClosingTheDrawerUnselectsTheProgramSoAClickOnItsRowOpensItAgain()
    {
        var page = PageWith("a");
        page.SelectedApp = page.AppRows[0];

        ((FirewallAppDrawer)page.Drawer!).CloseCommand.Execute(null);
        Assert.Null(page.Drawer);
        Assert.Null(page.SelectedApp);

        page.SelectedApp = page.AppRows[0];
        page.Drawer = null; // Esc, in the window
        Assert.Null(page.SelectedApp);
    }

    [Fact]
    public void NewRuleOpensTheFormInTheDrawerAndCancelClosesItAddingNothing()
    {
        var page = PageWith("a");
        page.SelectedApp = page.AppRows[0];

        page.NewRuleCommand.Execute(null);

        var form = Assert.IsType<FirewallRuleForm>(page.Drawer);
        Assert.Same(page, form.Page);
        Assert.Null(page.SelectedApp);

        // Rows read back meanwhile don't take the drawer from the form.
        page.AppRows = [Row(page, "a", "Program a")];
        Assert.Same(form, page.Drawer);

        page.CloseDrawerCommand.Execute(null);
        Assert.Null(page.Drawer);
        Assert.Empty(page.CustomRows);
    }

    [Fact]
    public void AnotherEntryClosesTheDrawerAndTheSideBarIsTold()
    {
        var page = PageWith("a");
        page.SelectedApp = page.AppRows[0];
        var raised = new List<string>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);

        page.Selected = page.Entries[3]; // Rules: loads nothing

        Assert.True(page.IsRulesTab);
        Assert.False(page.IsAppsTab);
        Assert.Equal("rules", page.Selected.Key);
        Assert.Null(page.Drawer);
        Assert.Null(page.SelectedApp);
        Assert.Contains(nameof(FirewallPageViewModel.Selected), raised);
    }

    [Fact]
    public void AnEntrySaysHowManyRulesItListsAndNothingWhileItHasNone()
    {
        var page = new FirewallPageViewModel();
        Assert.All(page.Entries, e => Assert.Null(e.Count));

        page.AppRows = [Row(page, "a", "A"), Row(page, "b", "B")];
        page.CustomRows = [Row(page, "c", "C")];
        Assert.Equal(["2", null, null, "1", null, null], page.Entries.Select(e => e.Count));

        page.AppRows = [];
        Assert.Null(page.Entries[0].Count);
    }

    [Fact]
    public void TheWindowsSideBarAndThePagesEntryAreTheSame()
    {
        var page = new FirewallPageViewModel();
        var window = new AppWindowViewModel("KOS Firewall", page);
        Assert.Same(page.Entries, window.Entries);
        Assert.Same(page, window.Root); // its switch is the side bar's foot

        window.Selected = window.Entries[3];
        Assert.True(page.IsRulesTab);
        Assert.Same(page, window.Current);

        page.SelectTabCommand.Execute("apps"); // the page opening an entry itself
        Assert.Equal("apps", window.Selected.Key);
    }

    // ---------- the views, read as source ----------

    static string View() => AppsBaselineTests.Read("toolbox/src/KosFirewall/FirewallTemplates.xaml");
    static string Shell() => AppsBaselineTests.Read("toolbox/src/KosToolbox/Views/AppWindow.xaml");

    [Theory]
    [InlineData("x:Static t:Txt.FwAppsHint")]
    [InlineData("x:Static t:Txt.FwServicesHint")]
    [InlineData("x:Static t:Txt.FwStoreHint")]
    [InlineData("x:Static t:Txt.FwLogHint")]
    [InlineData("x:Static t:Txt.FwNote")]
    [InlineData("Binding HostsHint")]
    public void AnExplanationIsBehindAnInfoIconWhichAlsoGivesItToAScreenReader(string text)
    {
        var view = View();
        var icon = new Regex(@"<TextBlock [^>]*Style=""\{StaticResource InfoIcon\}""[^>]*AutomationProperties\.HelpText=""\{" + Regex.Escape(text) + @"\}"">\s*"
            + @"<TextBlock\.ToolTip><ToolTip MaxWidth=""460""><TextBlock Text=""\{" + Regex.Escape(text) + @"\}"" TextWrapping=""Wrap"" />");
        Assert.Single(icon.Matches(view));
        Assert.Equal(2, Regex.Matches(view, Regex.Escape("{" + text + "}")).Count); // nowhere else: not open on the page
    }

    [Theory]
    [InlineData(@"Text=""{x:Static t:Txt.FwNeedsAdmin}""")]       // not an administrator, with the button that restarts as one
    [InlineData(@"Command=""{Binding RestartAsAdminCommand}""")]
    [InlineData(@"Text=""{Binding Status}""")]
    [InlineData(@"Text=""{Binding WindowsState}""")]              // Windows Firewall per profile
    [InlineData(@"Command=""{Binding WindowsOnCommand}""")]
    [InlineData(@"ItemsSource=""{Binding Notes}""")]              // what is in the way
    [InlineData(@"Text=""{Binding Problem}""")]                   // a rule that is left out
    [InlineData(@"Text=""{x:Static t:Txt.FwAppsEmpty}""")]
    [InlineData(@"Text=""{x:Static t:Txt.FwCustomEmpty}""")]
    [InlineData(@"Text=""{Binding ListNote}""")]                  // reading, or why a list couldn't be read
    [InlineData(@"Text=""{Binding LogNote}""")]
    [InlineData(@"ItemsSource=""{Binding HostsProblems}""")]
    [InlineData(@"Text=""{x:Static t:Txt.FwHostsUnsaved}""")]
    [InlineData(@"Text=""{Binding RuleProblem}""")]               // why the rule can't be added yet
    public void AStateStaysInSight(string shown)
    {
        var view = View();
        Assert.Contains(shown, view);
        foreach (Match tip in Regex.Matches(view, @"<ToolTip\b[\s\S]*?</ToolTip>")) Assert.DoesNotContain(shown, tip.Value);
    }

    [Fact]
    public void ASwitchShowsWhatWasReadBackAndItsClickIsACommand()
    {
        var switches = Regex.Matches(View(), @"<CheckBox [^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(5, switches.Count); // the two options, a rule's switch on its row (Apps, Rules) and in the program's drawer
        Assert.All(switches, s =>
        {
            Assert.Contains(@"Style=""{StaticResource Switch}""", s);
            Assert.Matches(@"IsChecked=""\{Binding [A-Za-z]+, Mode=OneWay\}""", s); // a refused change never leaves it showing what isn't so
            Assert.Matches(@"Command=""\{Binding [A-Za-z]+Command\}""", s);
            Assert.Contains("AutomationProperties.Name=", s);
        });
    }

    [Fact]
    public void ATablesTitlesHaveTheirRowsColumnsAndANameKeepsItsRoomBesideTheDrawer()
    {
        var groups = Regex.Matches(View(), @"<Grid\.ColumnDefinitions>([\s\S]*?)</Grid\.ColumnDefinitions>")
            .Select(m => string.Join("|", Regex.Matches(m.Groups[1].Value, @"<ColumnDefinition ([^/]*?)\s*/>").Select(c => c.Groups[1].Value))).ToList();
        // Apps and Rules, the row and the titles over it: the name's column has a floor, so the open drawer of a 1000 px window cuts the row's end, not its name.
        Assert.Equal(2, groups.Count(g => g == @"Width=""*"" MinWidth=""120""|Width=""170""|Width=""110""|Width=""52"""));
        Assert.Equal(2, groups.Count(g => g == @"Width=""1*"" MinWidth=""120""|Width=""1.6*""|Width=""110""|Width=""170""|Width=""52""|Width=""38"""));
        // A title over a column with no room is cut: wrapped, it made the titles' line as tall as its letters.
        Assert.Matches(@"x:Key=""FwHead""[\s\S]{0,200}""TextWrapping"" Value=""NoWrap""", View());
    }

    [Fact]
    public void TheViewUsesTheSharedMoldsAndNoTabStripOrPill()
    {
        var view = View();
        foreach (var gone in new[] { "GpuTabButton", "GpuSwitch", "StaticResource Pill", "{Binding Tabs}", "FwWide", "FwAppDetails" }) Assert.DoesNotContain(gone, view);
        Assert.Contains(@"<DataTemplate DataType=""{x:Type vm:FirewallAppDrawer}"">", view);
        Assert.Contains(@"<DataTemplate DataType=""{x:Type vm:FirewallRuleForm}"">", view);
        Assert.Contains(@"SelectedItem=""{Binding SelectedApp, Mode=TwoWay}""", view);
        Assert.Contains(@"Command=""{Binding NewRuleCommand}""", view);
        // The form's Cancel and the drawers' close button only close.
        Assert.Equal(2, Regex.Matches(view, @"Command=""\{Binding CloseDrawerCommand\}""").Count);
        Assert.Single(Regex.Matches(view, @"Command=""\{Binding CloseCommand\}"""));
    }

    [Fact]
    public void TheWindowHasTheEntriesTheAppsSwitchAtTheFootAndTheDrawer()
    {
        var shell = Shell();
        Assert.Contains(@"ItemsSource=""{Binding Entries}"" SelectedItem=""{Binding Selected, Mode=TwoWay}""", shell);
        // The foot is the first page's switch, whatever entry is open; a button that asks, with a switch that only shows.
        var foot = Regex.Match(shell, @"<StackPanel x:Name=""Foot""[\s\S]*?</StackPanel>").Value;
        Assert.Contains(@"DataContext=""{Binding Root}""", foot);
        Assert.Contains(@"Visibility=""{Binding MasterCommand, Converter={StaticResource NotEmptyToVis}}""", foot);
        Assert.Contains(@"Command=""{Binding MasterCommand}"" ToolTip=""{Binding MasterTooltip}"" AutomationProperties.Name=""{Binding MasterText}""", foot);
        Assert.Contains(@"IsChecked=""{Binding MasterOn, Mode=OneWay}"" IsHitTestVisible=""False"" Focusable=""False""", foot);
        // Tab: the entries, then the foot.
        Assert.Contains(@"KeyboardNavigation.TabIndex=""1""", foot);
        Assert.Matches(@"<ListBox Style=""\{StaticResource NavList\}""[^>]*KeyboardNavigation\.TabIndex=""0""", shell);
        Assert.Contains(@"Content=""{Binding Current.Drawer}""", shell);
        Assert.Contains(@"Content=""{Binding Current.PendingBar}""", shell);
        Assert.Contains(@"<KeyBinding Key=""F5"" Command=""{Binding RefreshCommand}"" />", shell);
        // Esc closes the open page's drawer.
        Assert.Matches(@"e\.Key == Key\.Escape[\s\S]{0,200}vm\.Current\.Drawer = null", AppsBaselineTests.Read("toolbox/src/KosToolbox/Views/AppWindow.xaml.cs"));
    }
}
