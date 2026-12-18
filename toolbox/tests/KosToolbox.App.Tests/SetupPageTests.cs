using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Install page without the network: nothing is downloaded or installed, the Updates tab is never selected (selecting it starts its
/// check) and no app with versions is ticked (that opens its dialog).
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, AppPaths): one class at a time
public sealed class SetupPageTests
{
    static IEnumerable<SetupAppViewModel> Apps(SetupPageViewModel page) => page.Categories.SelectMany(c => c.Apps);

    [Fact]
    public void DownloadsIsTheFifthTab_ATabSaysHowManyItHas_TheBarBelongsToItsTab()
    {
        var page = new SetupPageViewModel();
        Assert.Equal(new[] { Txt.TabSetupApps, Txt.TabSetupUpdates, Txt.TabSetupStore, Txt.TabSetupWinget, Txt.TabSetupDownloads }, page.Tabs.Select(t => t.Title));
        Assert.Null(page.HeaderCommand);                          // the downloads were an icon in the page's header
        Assert.Same(page.Tabs[0], page.SelectedTab);
        var bar = page.PendingBar!;
        Assert.Same(bar, page.BarFor("apps"));
        Assert.NotNull(page.BarFor("updates"));
        Assert.NotSame(bar, page.BarFor("updates"));
        Assert.Null(page.BarFor("store"));                        // the Store tab and the downloads act at once
        Assert.Null(page.BarFor("downloads"));
        Assert.Null(page.BarFor("winget"));

        page.SelectedTab = page.Tabs[4];
        Assert.True(page.ShowDownloads);
        Assert.False(page.ShowApps);
        Assert.Null(page.PendingBar);
        page.SelectedTab = page.Tabs[2];
        Assert.True(page.ShowStore);
        Assert.False(page.ShowDownloads);
        Assert.Null(page.PendingBar);
        page.SelectTab("apps");                                   // what a link or the probe uses
        Assert.Same(page.Tabs[0], page.SelectedTab);
        Assert.Same(bar, page.PendingBar);

        var row = new DownloadViewModel(Apps(page).First());      // a row in the list is running until its download ends
        page.Downloads.Add(row);
        Assert.Equal(Txt.TabSetupDownloads + " 1", page.Tabs[4].Title);
        page.Downloads.Remove(row);
        Assert.Equal(Txt.TabSetupDownloads, page.Tabs[4].Title);

        var tab = new CountTab("updates", "Updates");
        var raised = new List<string?>();
        tab.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.Equal("Updates", tab.Title);
        tab.Count = 2;
        Assert.Equal("Updates 2", tab.Title);
        Assert.Equal("Updates 2", tab.ToString());                // what UI Automation reads for the tab
        Assert.Contains(nameof(CountTab.Title), raised);
    }

    [Fact]
    public void TheBarCountsTheCheckedApps_ClearSelectionEmptiesIt_ATileShowsOnlyWhatItCanDo()
    {
        var page = new SetupPageViewModel();
        var bar = page.PendingBar!;
        Assert.False(bar.IsVisible);
        Assert.Equal(Txt.SetupSignatureNote, bar.Note);
        Assert.Equal((Txt.SetupClearSelection, Txt.SetupInstallSelected), (bar.DiscardText, bar.ApplyText));

        var two = Apps(page).Where(a => a.CanSelect && !a.HasVariants).Take(2).ToList();
        Assert.Equal(2, two.Count);
        two[0].IsChecked = true;
        Assert.Equal(1, bar.Count);
        Assert.Equal(Txt.SetupAppsSelected(1), bar.Text);
        two[1].IsChecked = true;
        Assert.Equal(Txt.SetupAppsSelected(2), bar.Text);
        two[0].IsChecked = false;
        Assert.Equal(1, bar.Count);
        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.All(Apps(page), a => Assert.False(a.IsChecked));

        foreach (var a in Apps(page))
        {
            Assert.Equal(a.App.StoreUrl is null && a.Unavailable is null, a.CanSelect);
            Assert.Equal(a.Unavailable is not null, a.IsUnavailable);
            if (a.IsUnavailable) Assert.False(a.HasAction);       // dimmed: nothing to click, its status line says why
            else if (a.App.StoreUrl is not null) Assert.Equal((true, Txt.SetupOpenStore), (a.HasAction, a.TileAction));
        }
        var dimmed = Apps(page).First(a => a.IsUnavailable);      // (a download the manifest hasn't pinned)
        dimmed.ExistingFile = @"C:\x\tool.exe";                  // even with a file of it on disk
        Assert.False(dimmed.HasAction);
        dimmed.ExistingFile = null;
        var app = two[0];                                         // a portable already downloaded: the link opens it
        Assert.False(app.HasAction);
        app.ExistingFile = @"C:\x\tool.exe";
        Assert.Equal((true, Txt.Open), (app.HasAction, app.TileAction));
        app.ExistingFile = null;
        Assert.False(app.HasAction);
    }

    [Fact]
    public void TheUpdatesTabCountsWhatItsCheckFound_ItsBarTheCheckedOnes_ClearSelectionUnchecksThem()
    {
        var page = new SetupPageViewModel();
        var bar = page.BarFor("updates")!;
        Assert.Equal(Txt.TabSetupUpdates, page.Tabs[1].Title);    // nothing is asked of the network to count: no number before its check
        page.Updates.Show(Apps(page).Take(2).Select(a => new AppUpdateRowViewModel(new AppUpdate(a.App, "1.0", "2.0", "test"), a)).ToList());
        Assert.Equal(Txt.TabSetupUpdates + " 2", page.Tabs[1].Title);
        Assert.Equal(Txt.SetupUpdatesSelected(2), bar.Text);       // what a check finds comes checked, as before
        page.Updates.Rows[0].IsChecked = false;
        Assert.Equal(1, bar.Count);
        Assert.Equal(Txt.SetupUpdatesSelected(1), bar.Text);
        Assert.Equal(Txt.SetupUpdateSelected, bar.ApplyText);
        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.All(page.Updates.Rows, r => Assert.False(r.IsChecked));

        page.Updates.Rows[1].IsChecked = true;
        page.Updates.Show([]);                                    // a new check found nothing: the old rows' ticks are gone with them
        Assert.Equal(Txt.TabSetupUpdates, page.Tabs[1].Title);
        Assert.False(bar.IsVisible);
    }

    [Fact]
    public void ATileHasItsBoxAndNoInstallButton_TheLinkIsOnlyForWhatABoxCantDo_TheSelectionIsActedOnFromTheBar()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "SetupTemplates.xaml");
        Assert.DoesNotContain("ActionText", xaml);
        Assert.Contains("IsChecked=\"{Binding IsChecked}\" VerticalAlignment=\"Center\" Margin=\"8,0,0,0\" AutomationProperties.Name=\"{Binding Name}\"", xaml);
        Assert.Contains("Visibility=\"{Binding CanSelect, Converter={StaticResource BoolToVis}}\"", xaml);
        Assert.Contains("Content=\"{Binding TileAction}\"", xaml);
        Assert.Contains("Visibility=\"{Binding HasAction, Converter={StaticResource BoolToVis}}\"", xaml);
        Assert.Contains("<DataTrigger Binding=\"{Binding IsUnavailable}\" Value=\"True\"><Setter Property=\"Opacity\"", xaml);
        // a dimmed tile has no button to say why any more: its one line does, whole in its tooltip
        Assert.Contains("Text=\"{Binding Status}\" TextTrimming=\"CharacterEllipsis\" TextWrapping=\"NoWrap\" Margin=\"0,2,0,0\" ToolTip=\"{Binding Status}\"", xaml);
        Assert.Contains("Style=\"{StaticResource TabList}\" ItemsSource=\"{Binding Tabs}\" SelectedItem=\"{Binding SelectedTab, Mode=TwoWay}\"", xaml);
        Assert.DoesNotContain("SetupInstallSelected", xaml);      // Install selected, Update selected and Clear selection are the window's bar
        Assert.DoesNotContain("SetupUpdateSelected", xaml);
        Assert.DoesNotContain("SetupClearSelection", xaml);
    }
}
