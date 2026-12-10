using KosToolbox.Core.Apps;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Drivers;
using KosToolbox.Core.Storage;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Cleanup page without touching the PC: the rows are given, nothing is read from the registry, the driver store or the devices,
/// and no bar's Apply is run (it would clean, delete, remove or uninstall).
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class CleanupPageTests
{
    sealed class FakePage(string key) : PageViewModel(key, key, "", "")
    {
        public int Reads;
        public void Bar(PendingBar? bar) => PendingBar = bar;
        public override Task RefreshAsync() { Reads++; return Task.CompletedTask; }
    }

    static InstalledProgram Program(string name) => new("HKCU-" + name, name, "Maker", "1.0", 2048, null, null, "u.exe", null, "HKCU", null);

    [Fact]
    public void TheWindowShowsTheOpenTabsBarAndDrawer_ClosingTheDrawerTellsTheTab_ATabThatIsNotShownPutsNothing()
    {
        var apps = new FakePage("apps");
        var storage = new FakePage("storage");
        var bar = new PendingBar(n => $"{n}", "discard", "apply", () => Task.CompletedTask, () => { });
        storage.Bar(bar);
        var page = new CleanupPageViewModel(new() { ["apps"] = apps, ["storage"] = storage, ["drivers"] = new FakePage("drivers"), ["ghosts"] = new FakePage("ghosts") });
        Assert.Null(page.PendingBar);                             // the Apps tab has none yet
        Assert.Null(page.Drawer);

        apps.Drawer = "a row";                                    // a row of the open tab opens the drawer
        Assert.Equal("a row", page.Drawer);
        page.Drawer = null;                                       // what the window's Esc does
        Assert.Null(apps.Drawer);
        apps.Bar(bar);
        Assert.Same(bar, page.PendingBar);
        apps.Bar(null);
        Assert.Null(page.PendingBar);

        storage.Drawer = "elsewhere";                             // a tab that isn't the one shown
        Assert.Null(page.Drawer);
        page.SelectTabCommand.Execute("storage");
        Assert.Same(storage, page.Current);
        Assert.Equal(1, storage.Reads);                           // real state on every visit
        Assert.Same(bar, page.PendingBar);
        Assert.Equal("elsewhere", page.Drawer);
        apps.Drawer = "late";                                     // a change in the tab that was left shows nothing
        Assert.Equal("elsewhere", page.Drawer);
        storage.Drawer = "another row";                           // a change in the tab now open is followed
        Assert.Equal("another row", page.Drawer);
        page.Drawer = null;
        Assert.Null(storage.Drawer);
        Assert.Equal("late", apps.Drawer);                        // and is not told about another tab's drawer

        page.SelectTabCommand.Execute("apps");
        Assert.Equal("late", page.Drawer);
        Assert.Null(page.PendingBar);
    }

    [Fact]
    public void TheBarsMainButtonIsGreyedOutWhileThePageCantDoIt()
    {
        var can = false;
        var bar = new PendingBar(n => $"{n}", "discard", "apply", () => Task.CompletedTask, () => { }, () => can);
        Assert.False(bar.ApplyCommand.CanExecute(null));
        can = true;
        Assert.True(bar.ApplyCommand.CanExecute(null));
        Assert.True(new PendingBar(n => $"{n}", "discard", "apply", () => Task.CompletedTask, () => { }).ApplyCommand.CanExecute(null)); // a page that says nothing can always apply

        // the four bars of Cleanup give their command's answer (busy and reading can't be reached here without acting on the PC)
        foreach (var (file, command) in new[] { ("StoragePage.cs", "CleanCommand!"), ("DriversPage.cs", "DeleteCommand"), ("DevicesPage.cs", "RemoveCommand"), ("AppsPage.cs", "UninstallCheckedCommand!") })
            Assert.Contains($", () => {command}.CanExecute(null))", AntiCheatViewModelTests.Source("ViewModels", file));
    }

    [Fact]
    public void Storage_TheCleanupHalfIsFirst_ItsBarCountsTheCheckedKinds_TheStateIsWhatTheCheckedOnesMeasured()
    {
        var page = new StoragePageViewModel();
        Assert.True(page.ShowCleanup);
        Assert.False(page.ShowDisk);
        var bar = page.PendingBar!;
        var on = page.Junk.Count(r => r.IsChecked);
        Assert.InRange(on, 1, page.Junk.Count - 1);               // some kinds come checked, some don't
        Assert.Equal((on, Txt.CleanupKindsChecked(on)), (bar.Count, bar.Text));
        Assert.Equal((Txt.UncheckAll, Txt.CleanSelected, Txt.CleanupNoRecycleBin), (bar.DiscardText, bar.ApplyText, bar.Note));
        Assert.NotEqual(Txt.CleanupKindsChecked(1), Txt.CleanupKindsChecked(2));

        Assert.Equal(Txt.SizeNotMeasured, page.FreeText);         // nothing is claimed before a measurement
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var picked = page.Junk.First(r => r.IsChecked);
        var other = page.Junk.First(r => !r.IsChecked);
        picked.Measure = new JunkMeasure(3000, 2, true);
        other.Measure = new JunkMeasure(500000, 9, true);
        Assert.Equal(Txt.CleanupCanFree(Txt.Size(3000)), page.FreeText); // the unchecked kind is not in the sum
        Assert.Contains(nameof(StoragePageViewModel.FreeText), raised);
        other.IsChecked = true;
        Assert.Equal(Txt.CleanupCanFree(Txt.Size(503000)), page.FreeText);
        Assert.Equal(on + 1, bar.Count);

        page.SelectTabCommand.Execute("disk");                    // the bar belongs to the Cleanup half
        Assert.True(page.ShowDisk);
        Assert.Null(page.PendingBar);
        page.SelectTabCommand.Execute("cleanup");
        Assert.Same(bar, page.PendingBar);

        bar.DiscardCommand.Execute(null);                         // Uncheck all
        Assert.All(page.Junk, r => Assert.False(r.IsChecked));
        Assert.False(bar.IsVisible);
        Assert.Equal(Txt.CleanupCanFree(Txt.Size(0)), page.FreeText);
    }

    [Fact]
    public void Apps_ASelectedRowOpensTheDrawerOfItsTab_TheBarCountsTheCheckedPrograms_OnTheProgramsTabOnly()
    {
        var page = new AppsPageViewModel();
        var bar = page.PendingBar!;
        Assert.Equal((Txt.UncheckAll, Txt.UninstallChecked, Txt.AppsUninstallCheckedNote), (bar.DiscardText, bar.ApplyText, bar.Note));
        Assert.False(bar.IsVisible);
        page.Show([Program("One"), Program("Two"), Program("Three")]);
        Assert.False(bar.ApplyCommand.CanExecute(null));          // greyed out with its command (nothing checked)
        Assert.Equal(3, page.Programs.Count);
        Assert.Equal("One", page.Programs[0].ToString());         // what UI Automation reads for the row
        Assert.Null(page.Drawer);

        page.SelectedProgram = page.Programs[1];
        var drawer = Assert.IsType<AppsDrawer>(page.Drawer);
        Assert.Same(page, drawer.Page);
        page.Drawer = null;                                       // Esc: the row is no longer the selected one
        Assert.Null(page.SelectedProgram);
        page.SelectedProgram = page.Programs[1];
        Assert.NotNull(page.Drawer);

        page.Programs[0].IsChecked = true;                        // boxes don't need a selected row, and don't select one
        page.Programs[2].IsChecked = true;
        Assert.Equal((2, Txt.AppsChecked(2)), (bar.Count, bar.Text));
        Assert.True(bar.ApplyCommand.CanExecute(null));

        // a leftovers review is open: nothing else starts (from the bar or from the drawer) until it is finished or closed
        page.Leftovers = new LeftoversViewModel(new ProgramTrace { Name = "One" }, false, [], () => { });
        Assert.False(bar.ApplyCommand.CanExecute(null));
        Assert.False(page.UninstallCommand.CanExecute(null));
        Assert.False(page.ForceRemoveCommand.CanExecute(null));
        Assert.False(page.UninstallCheckedCommand.CanExecute(null));
        page.SelectedApp = new StoreAppRowViewModel(new StoreApp("Full", "Family", "App", "Maker", "1.0", StoreAppKind.App, null, null));
        Assert.False(page.RemoveAppCommand.CanExecute(null));
        // the two of a Windows feature are read from the source: selecting a feature here would ask Windows about it
        foreach (var command in new[] { "UninstallCommand", "UninstallCheckedCommand", "ForceRemoveCommand", "RemoveAppCommand", "TurnOnCommand", "TurnOffCommand" })
            Assert.Matches(command + @" = new AsyncCommand\([^;]*, \(\) => Idle && ", AntiCheatViewModelTests.Source("ViewModels", "AppsPage.cs"));
        page.Leftovers = null;
        Assert.True(page.UninstallCheckedCommand.CanExecute(null));
        Assert.True(page.RemoveAppCommand.CanExecute(null));
        page.SelectedApp = null;
        Assert.True(bar.ApplyCommand.CanExecute(null));
        Assert.True(page.UninstallCommand.CanExecute(null));
        Assert.True(page.ForceRemoveCommand.CanExecute(null));
        Assert.NotEqual(Txt.AppsChecked(1), Txt.AppsChecked(2));
        Assert.Same(page.Programs[1], page.SelectedProgram);

        page.SelectTabCommand.Execute("store");                   // nothing selected there: no drawer; the bar is the Programs tab's
        Assert.Null(page.Drawer);
        Assert.Null(page.PendingBar);
        Assert.NotNull(page.SelectedProgram);                     // the other tab's selection is kept
        page.SelectTabCommand.Execute("programs");
        Assert.NotNull(page.Drawer);
        Assert.Same(bar, page.PendingBar);
        Assert.Equal(2, bar.Count);

        bar.DiscardCommand.Execute(null);
        Assert.All(page.Programs, r => Assert.False(r.IsChecked));
        Assert.False(bar.IsVisible);

        page.Programs[0].IsChecked = true;
        page.Show([Program("One")]);                              // a new read: new rows, none checked
        Assert.False(bar.IsVisible);
    }

    [Fact]
    public void Drivers_TheBarCountsTheCheckedPackages_FilteredOutOrNot_AndANewReadStartsAtNone()
    {
        static DriverPackage Package(string name) => new(name + ".inf", name, "Maker", "Net", null, null, 10, []);
        var page = new DriversPageViewModel();
        var bar = page.PendingBar!;
        Assert.Equal((Txt.UncheckAll, Txt.DeleteChecked), (bar.DiscardText, bar.ApplyText));
        Assert.Null(bar.Note);                                    // the bar says which of the two options under the list are on
        page.ForceDelete = true;
        Assert.Equal(Txt.DriversBarForce, bar.Note);
        page.UninstallFromDevices = true;
        Assert.Equal($"{Txt.DriversBarUninstall} {Txt.DriversBarForce}", bar.Note);
        page.ForceDelete = false;
        Assert.Equal(Txt.DriversBarUninstall, bar.Note);
        page.UninstallFromDevices = false;
        Assert.Null(bar.Note);
        page.Show([Package("alpha"), Package("beta"), Package("gamma")]);
        Assert.False(bar.IsVisible);
        Assert.Equal("alpha", page.Rows[0].ToString());

        page.Rows[0].IsChecked = true;
        page.Rows[2].IsChecked = true;
        Assert.Equal((2, Txt.DriversChecked(2)), (bar.Count, bar.Text));
        Assert.NotEqual(Txt.DriversChecked(1), Txt.DriversChecked(2));
        page.SearchText = "beta";                                 // Delete acts on every checked package, shown or not: so does the count
        Assert.Single(page.Rows);
        Assert.Equal(2, bar.Count);
        page.SearchText = "";

        bar.DiscardCommand.Execute(null);
        Assert.All(page.Rows, r => Assert.False(r.IsChecked));
        Assert.False(bar.IsVisible);

        page.Rows[1].IsChecked = true;
        Assert.Equal(1, bar.Count);
        page.Show([Package("alpha")]);
        Assert.False(bar.IsVisible);
    }

    [Fact]
    public void GhostDevices_TheBarCountsTheCheckedDevices_FilteredOutOrNot_TheDevicesPageHasNoSuchBar()
    {
        static GhostRowViewModel Ghost(string name) => new(new PnpDevice("USB-" + name, name, "Mouse", false));
        Assert.Null(new DevicesPageViewModel().PendingBar);       // Hardware > Devices applies from its drawer

        var page = new DevicesPageViewModel(ghostsOnly: true);
        var bar = page.PendingBar!;
        Assert.Equal((Txt.UncheckAll, Txt.RemoveChecked), (bar.DiscardText, bar.ApplyText));
        var rows = new List<GhostRowViewModel> { Ghost("old mouse"), Ghost("old pad"), Ghost("old dock") };
        page.ShowGhostRows(rows);
        Assert.False(bar.IsVisible);
        Assert.Equal("old mouse", rows[0].ToString());

        rows[0].IsChecked = true;
        rows[1].IsChecked = true;
        Assert.Equal((2, Txt.GhostChecked(2)), (bar.Count, bar.Text));
        Assert.NotEqual(Txt.GhostChecked(1), Txt.GhostChecked(2));
        page.SearchText = "dock";                                 // Remove acts on every checked device, shown or not
        Assert.Equal(2, bar.Count);
        rows[2].IsChecked = true;                                 // a box ticked while the other two are filtered out
        Assert.Equal(3, bar.Count);
        page.SearchText = "";

        bar.DiscardCommand.Execute(null);
        Assert.All(rows, r => Assert.False(r.IsChecked));
        Assert.False(bar.IsVisible);

        rows[2].IsChecked = true;
        page.ShowGhostRows([Ghost("another")]);
        Assert.False(bar.IsVisible);
    }

    [Fact]
    public void TheButtonsThatActedOnWhatIsCheckedAreTheWindowsBar_TheRowsActionsAreInTheDrawer_TheNotesOpenWithAClick()
    {
        var apps = AntiCheatViewModelTests.Source("Views", "AppsTemplates.xaml");
        Assert.Contains("<DataTemplate DataType=\"{x:Type vm:AppsDrawer}\">", apps);
        foreach (var command in new[] { "UninstallCommand", "OpenLocationCommand", "ForceRemoveCommand", "RemoveAppCommand", "SearchStoreCommand", "TurnOnCommand", "TurnOffCommand" })
            Assert.Equal(1, apps.Split($"Command=\"{{Binding {command}}}\"").Length - 1);
        Assert.DoesNotContain("UninstallCheckedCommand", apps);   // the bar's
        foreach (var note in new[] { "ProgramsNote", "StoreAppsNote", "FeaturesNote" })
            Assert.Equal(1, apps.Split($"t:Txt.{note}}}").Length - 1); // each once, in the drawer
        Assert.True(apps.IndexOf("t:Txt.ProgramsNote}", StringComparison.Ordinal) > apps.IndexOf("vm:AppsDrawer", StringComparison.Ordinal));
        Assert.Contains("Text=\"{x:Static t:Txt.FeaturesNeedAdmin}\"", apps); // a state, not a note: it stays on the page
        Assert.Contains("ToolTip=\"{x:Static t:Txt.AppsUninstallCheckedTip}\"", apps);

        var storage = AntiCheatViewModelTests.Source("Views", "StorageTemplates.xaml");
        Assert.DoesNotContain("CleanCommand", storage);
        Assert.Contains("Command=\"{Binding AnalyzeCommand}\"", storage);
        Assert.Contains("Text=\"{Binding FreeText}\"", storage);
        Assert.Contains("Text=\"{x:Static t:Txt.CleanupStateNote}\" ToolTip=\"{x:Static t:Txt.CleanupNote}\"", storage);
        // a kind is a line that opens where its files are; only its box picks it
        Assert.Contains("<Expander Style=\"{StaticResource SettingItem}\" Content=\"{Binding}\" ContentTemplate=\"{StaticResource JunkMore}\"", storage);
        Assert.Contains("<CheckBox DockPanel.Dock=\"Left\" IsChecked=\"{Binding IsChecked}\" VerticalAlignment=\"Center\" Margin=\"0,0,12,0\" AutomationProperties.Name=\"{Binding Name}\" />", storage);
        Assert.DoesNotContain("IsExpanded=\"{Binding IsChecked", storage);

        var drivers = AntiCheatViewModelTests.Source("Views", "DriversTemplates.xaml");
        Assert.DoesNotContain("DeleteCommand", drivers);
        Assert.DoesNotContain("UncheckAllCommand", drivers);
        Assert.Contains("Text=\"{Binding CountText}\" ToolTip=\"{x:Static t:Txt.DriversNote}\"", drivers);
        Assert.Contains("IsChecked=\"{Binding UninstallFromDevices}\"", drivers); // what Delete checked also does stays on the page
        Assert.Contains("IsChecked=\"{Binding ForceDelete}\"", drivers);
        Assert.Contains("Command=\"{Binding ExportCommand}\"", drivers);

        var pages = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        Assert.DoesNotContain("t:Txt.RemoveChecked}", pages);     // the ghost devices' button (another page has a RemoveCommand of its own)
        Assert.Contains("Text=\"{x:Static t:Txt.GhostNote}\" ToolTip=\"{x:Static t:Txt.GhostNote}\"", pages);
        Assert.Contains("Command=\"{Binding CheckAllCommand}\"", pages);
    }
}
