using System.Windows.Controls;
using System.Windows.Data;
using KosToolbox.Core.Apps;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Phase 18 item 6: what a page says when a list has nothing to show, when a read is still running, and when the search or the
/// filter hides every row. Each state says what to do next.
/// </summary>
public class PageStatesTests
{
    static string Wpf(params string[] path) => AntiCheatViewModelTests.Source(["..", "KosToolbox.Wpf", .. path]);
    static string Views(string file) => AntiCheatViewModelTests.Source("Views", file);

    [Fact]
    public void AFilteredListSaysNothingMatches_OnlyWhileItHasRowsAndNonePasses() => LayoutSystemTests.OnSta(() =>
    {
        var list = new ListBox();
        NoMatch.SetText(list, "none");
        Assert.False(NoMatch.GetShowing(list));                    // nothing to list yet (still being read): not "nothing matches"
        var view = new ListCollectionView(new List<string> { "alpha", "beta" });
        list.ItemsSource = view;
        Assert.False(NoMatch.GetShowing(list));
        view.Filter = o => ((string)o).Contains('z');
        Assert.True(NoMatch.GetShowing(list));
        view.Filter = o => ((string)o).Contains('b');
        Assert.False(NoMatch.GetShowing(list));
        list.ItemsSource = new ListCollectionView(new List<string>()) { Filter = _ => false };
        Assert.False(NoMatch.GetShowing(list));                    // a list with no row at all keeps its page's own words

        // A page that hands the list its rows already filtered says "there are rows, none passes" itself.
        list.ItemsSource = new List<string>();
        Assert.False(NoMatch.GetShowing(list));
        NoMatch.SetWhen(list, true);
        Assert.True(NoMatch.GetShowing(list));
        list.ItemsSource = new List<string> { "x" };
        Assert.False(NoMatch.GetShowing(list));
    });

    [Fact]
    public void TheListMoldDrawsTheSentence_AndEveryFilteredListCarriesIt()
    {
        var mold = Wpf("Themes", "Base.xaml");
        Assert.Contains("<TextBlock x:Name=\"NoMatchText\" Style=\"{StaticResource Secondary}\" Text=\"{TemplateBinding w:NoMatch.Text}\"", mold);
        Assert.Contains("<Trigger Property=\"w:NoMatch.Showing\" Value=\"True\">", mold);

        const string says = " w:NoMatch.Text=\"{x:Static t:Txt.NothingMatches}\"";
        var pages = Views("PageTemplates.xaml");
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.PageStartup}\"" + says, pages);
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.TabInterrupts}\"" + says, pages);
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.TabGhostDevices}\"" + says, pages);
        var apps = Views("AppsTemplates.xaml");               // Cleanup > Apps hands its lists already filtered
        foreach (var tab in new[] { "TabPrograms", "TabStoreApps", "TabWindowsFeatures" })
            Assert.Contains($"AutomationProperties.Name=\"{{x:Static t:Txt.{tab}}}\"{says} w:NoMatch.When=\"{{Binding NoMatches}}\"", apps);
        var firewall = AntiCheatViewModelTests.Source("..", "KosFirewall", "FirewallTemplates.xaml");
        Assert.Contains("ItemsSource=\"{Binding ServicesView}\" AutomationProperties.Name=\"{x:Static t:Txt.FwTabServices}\"" + says, firewall);
        Assert.Contains("ItemsSource=\"{Binding StoreView}\" AutomationProperties.Name=\"{x:Static t:Txt.FwTabStore}\"" + says, firewall);

        // Lists of another mold draw their own line while their list says "showing".
        const string line = "Text=\"{x:Static t:Txt.NothingMatches}\" TextWrapping=\"Wrap\"";
        var gpu = Views("GpuTemplates.xaml");
        Assert.Contains("Visibility=\"{Binding (w:NoMatch.Showing), ElementName=DrsSettingsList, Converter={StaticResource BoolToVis}}\"", gpu);
        Assert.Contains("<ListBox x:Name=\"DrsSettingsList\"" + says + " ItemsSource=\"{Binding View}\"", gpu);
        var governor = AntiCheatViewModelTests.Source("..", "..", "..", "governor", "src", "KosGovernor", "Views", "MainWindow.xaml");
        Assert.Contains("Visibility=\"{Binding (w:NoMatch.Showing), ElementName=List, Converter={StaticResource BoolToVis}}\"", governor);
        Assert.Contains("<ListView x:Name=\"List\"" + says + " Style=\"{StaticResource GridList}\" ItemsSource=\"{Binding View}\"", governor);
        Assert.Contains(line, gpu);
        Assert.Contains(line, governor);
        Assert.Matches(@"Text=""\{x:Static t:Txt\.NothingMatches\}"" TextWrapping=""Wrap"" Margin=""0,0,0,12""\s+Visibility=""\{Binding NoMatches, Converter=\{StaticResource BoolToVis\}\}""",
            Views("GamesTemplates.xaml"));
    }

    [Fact]
    public void TheListMoldShowsTheSentenceOnScreen_OnlyWhileNoRowPasses() => LayoutSystemTests.OnSta(() =>
    {
        var theme = (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/KosToolbox.Wpf;component/Themes/Base.xaml", UriKind.Relative));
        var view = new ListCollectionView(new List<string> { "alpha", "beta" });
        var list = new ListBox { Style = (System.Windows.Style)theme["DataList"], ItemsSource = view };
        NoMatch.SetText(list, Txt.NothingMatches);
        var host = new Border { Child = list };
        host.Resources.MergedDictionaries.Add(theme);
        void Lay() { host.Measure(new System.Windows.Size(600, 300)); host.Arrange(new System.Windows.Rect(0, 0, 600, 300)); host.UpdateLayout(); }
        Lay();
        var sentence = (TextBlock)list.Template.FindName("NoMatchText", list);
        Assert.Equal(Txt.NothingMatches, sentence.Text);
        Assert.Equal(System.Windows.Visibility.Collapsed, sentence.Visibility);   // rows pass: no sentence
        view.Filter = _ => false;
        Lay();
        Assert.Equal(System.Windows.Visibility.Visible, sentence.Visibility);     // every row hidden: the sentence, drawn by the mold
        Assert.Equal(Txt.NothingMatches, System.Windows.Automation.AutomationProperties.GetHelpText(list)); // and said to a screen reader by the list
        view.Filter = null;
        Lay();
        Assert.Equal(System.Windows.Visibility.Collapsed, sentence.Visibility);
        Assert.Equal("", System.Windows.Automation.AutomationProperties.GetHelpText(list));
    });

    [Fact]
    public void CleanupApps_NothingMatchesIsSaidForTheTabThatShows_NotBeforeItsRowsAreRead()
    {
        static InstalledProgram Program(string name) => new("HKCU-" + name, name, "Maker", "1.0", 2048, null, null, "u.exe", null, "HKCU", null);
        var page = new AppsPageViewModel();
        Assert.False(page.NoMatches);                              // nothing read yet
        page.Show([Program("One"), Program("Two")]);
        Assert.False(page.NoMatches);
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        page.SearchText = "zzz";
        Assert.Empty(page.Programs);
        Assert.True(page.NoMatches);
        Assert.Contains(nameof(AppsPageViewModel.NoMatches), raised);
        page.SearchText = "two";
        Assert.False(page.NoMatches);
    }

    [Fact]
    public void GhostDevices_NoneIsSaidInWords_AfterTheRead()
    {
        Assert.Equal("No ghost device: nothing to remove.", Txt.GhostCount(0, 0));
        Assert.Equal("3 devices", Txt.GhostCount(3, 3));
        Assert.Equal("0 of 3 devices", Txt.GhostCount(0, 3));     // a filter that hides them all is the list's "nothing matches"
        var page = new DevicesPageViewModel(ghostsOnly: true);
        Assert.Equal(Txt.GhostCount(0, 0), page.GhostCount);
        page.ShowGhostRows([new(new PnpDevice("USB-1", "old mouse", "Mouse", false))]);
        Assert.Equal(Txt.GhostCount(1, 1), page.GhostCount);
        // While a read runs the count is not said (it would say "none" before knowing), and the line is told when the read starts and ends.
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        page.IsLoading = true;
        Assert.Equal("", page.GhostCount);
        Assert.Contains(nameof(DevicesPageViewModel.GhostCount), raised);
        raised.Clear();
        page.IsLoading = false;
        Assert.Equal(Txt.GhostCount(1, 1), page.GhostCount);
        Assert.Contains(nameof(DevicesPageViewModel.GhostCount), raised);
    }

    [Fact]
    public void AResultCardShowsOnceThereIsAResult_AndAReadSaysItIsReading()
    {
        var pages = Views("PageTemplates.xaml");
        foreach (var (list, rows) in new[] { ("PadRestList", "RestRows"), ("PadResultList", "Results"), ("TimerRunList", "Runs") })
        {
            Assert.Contains($"Visibility=\"{{Binding HasItems, ElementName={list}, Converter={{StaticResource BoolToVis}}}}\">", pages);
            Assert.Contains($"<ItemsControl x:Name=\"{list}\" ItemsSource=\"{{Binding {rows}}}\"", pages);
        }
        Assert.Contains("XTitle=\"{x:Static t:Txt.TimerAxisCall}\"", pages);
        Assert.DoesNotContain("XTitle=\"Call\"", pages);

        Assert.Contains("Text=\"{x:Static t:Txt.Reading}\" Visibility=\"{Binding IsReading, Converter={StaticResource BoolToVis}}\"", Views("SetupTemplates.xaml"));      // Debloat
        Assert.Contains("Text=\"{x:Static t:Txt.Reading}\" Visibility=\"{Binding IsLoading, Converter={StaticResource BoolToVis}}\"", Views("PeripheralTemplates.xaml"));
        Assert.Equal(Txt.Reading, new StabilityPageViewModel().Summary);                                        // until the System log is read
        Assert.Contains("if (Events.Count == 0) LogNote = Txt.FwLoading;", AntiCheatViewModelTests.Source("..", "KosFirewall", "FirewallPage.cs"));
    }

    [Fact]
    public void AnEmptyListSaysWhatToDoNext()
    {
        // The button or the place each sentence points to is named with the same text the button has.
        Assert.EndsWith($"{Txt.CreateSnapshot} saves how the services start now.", Txt.NoSnapshots);
        Assert.Contains(Txt.PhoneNewCode, Txt.PhoneNoDevices);
        Assert.Contains(Txt.DeckAdd, Txt.DeckEmpty);
        Assert.Contains(Txt.FwNewRule, Txt.FwCustomEmpty);
        Assert.Contains(Txt.TabGetTools, Txt.NoPrograms("C:\\Tools"));
        Assert.Contains(Txt.LatencyStart, Txt.LatencyNothingYet);
        foreach (var text in new[] { Txt.PowerNoMatches, Txt.BiosNoMatches, Txt.NoProgramsMatch, Txt.NothingMatches })
            Assert.Contains("Clear it to see every", text);
        foreach (var text in new[] { Txt.AudioNone, Txt.EqNone, Txt.NoAdapters, Txt.PeripheralsNone, Txt.StoreNothingFound("x") })
            Assert.True(text.Split(". ").Length > 1, text);       // the state, then the step
    }
}
