using KosToolbox.Core.Catalog;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tools;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Tools page without opening, downloading or running anything: its tabs, the order and state of the Maintenance groups, what
/// a tile says, and where the templates put things. No command of a tile or of an action is executed here.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class ToolsPageTests
{
    static ActionViewModel Action(string id, string group, bool reboot = false) =>
        new(new ActionItem { Id = id, Name = id, Description = $"what {id} does", Page = Pages.Tools, Group = group, RequiresReboot = reboot });

    static string ToolsXaml()
    {
        var all = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        var from = all.IndexOf("<!-- ===================== Tools", StringComparison.Ordinal);
        return all[from..all.IndexOf("<!-- ===================== Devices", from, StringComparison.Ordinal)];
    }

    static int Count(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public void ATabChosenInTheListOrByItsCommandIsTheOneShown()
    {
        var page = new ToolsPageViewModel([]);
        Assert.Equal(["programs", "get", "maintenance"], page.Tabs.Select(t => t.Key));
        Assert.Equal([Txt.TabPrograms, Txt.TabGetTools, Txt.TabMaintenance], page.Tabs.Select(t => t.Title)); // the tab mold shows Title
        Assert.Same(page.Tabs[0], page.SelectedTab);
        Assert.True(page is { ShowPrograms: true, ShowGet: false, ShowMaintenance: false });

        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        page.SelectedTab = page.Tabs[2]; // a click on the tab
        Assert.True(page is { ShowMaintenance: true, ShowPrograms: false, ShowGet: false });
        Assert.Contains(nameof(page.ShowMaintenance), raised);
        Assert.Contains(nameof(page.ShowPrograms), raised);

        raised.Clear();
        page.SelectTabCommand.Execute("get"); // the command moves the list's selection too
        Assert.Same(page.Tabs[1], page.SelectedTab);
        Assert.Contains(nameof(page.SelectedTab), raised);
        Assert.Contains(nameof(page.ShowGet), raised);
        Assert.True(page is { ShowGet: true, ShowMaintenance: false, ShowPrograms: false });

        raised.Clear();
        page.SelectedTab = page.Tabs[1]; // the list writing back what it shows changes nothing
        page.SelectedTab = null!; // a list with nothing selected keeps the tab
        Assert.Empty(raised);
        Assert.True(page.ShowGet);

        var xaml = ToolsXaml();
        Assert.Contains("<ListBox Style=\"{StaticResource TabList}\" ItemsSource=\"{Binding Tabs}\" SelectedItem=\"{Binding SelectedTab, Mode=TwoWay}\"", xaml);
        Assert.DoesNotContain("StaticResource Segmented", xaml);
        foreach (var shown in new[] { "ShowPrograms", "ShowGet", "ShowMaintenance" })
            Assert.Contains($"Visibility=\"{{Binding {shown}, Converter={{StaticResource BoolToVis}}}}\"", xaml);
    }

    [Fact]
    public void Maintenance_SystemAndFixesComeFirstAndOpen_TheOthersClosed_EachGroupSaysHowManyActions()
    {
        var page = new ToolsPageViewModel([Action("a", "Sound"), Action("b", "System"), Action("c", "Folders"), Action("d", "Fixes"), Action("e", "System")]);
        Assert.Equal(new[] { "System", "Fixes", "Sound", "Folders" }.Select(Txt.CatalogHeading), page.Maintenance.Select(g => g.Title));
        Assert.Equal([true, true, false, false], page.Maintenance.Select(g => g.IsExpanded));
        Assert.Equal([Txt.ActionsCount(2), Txt.ActionsCount(1), Txt.ActionsCount(1), Txt.ActionsCount(1)], page.Maintenance.Select(g => g.CountText));
        Assert.NotEqual(Txt.ActionsCount(1), Txt.ActionsCount(2));
        Assert.Equal(["b", "e"], page.Maintenance[0].Items.Select(i => i.ToString()));

        // the catalog's own page: the same two groups first, in that order, and nothing else open
        var real = new ToolsPageViewModel(KosCatalog.Actions.Where(a => a.Page == Pages.Tools).Select(a => new ActionViewModel(a)));
        Assert.Equal([Txt.CatalogHeading("System"), Txt.CatalogHeading("Fixes")], real.Maintenance.Take(2).Select(g => g.Title));
        Assert.Equal(2, real.Maintenance.Count(g => g.IsExpanded));
        Assert.True(real.Maintenance.Count > 2);
    }

    [Fact]
    public void AnActionThatRestartsSaysSoOnItsLine_TheOneThatRestartsAtOnceSaysThat()
    {
        Assert.Null(Action("x", "System").RestartTag);
        Assert.Equal(Txt.NeedsRestartTag, Action("x", "Fixes", reboot: true).RestartTag);
        Assert.Equal(Txt.RestartsNow, Action("reboot-uefi", "System").RestartTag);
        Assert.Equal(Txt.RestartsNow, Action("reboot-uefi", "System", reboot: true).RestartTag);
        Assert.NotEqual(Txt.RestartsNow, Txt.NeedsRestartTag);

        // the tag is decided by the action's id: the catalog still has it, on this page
        Assert.Equal(Pages.Tools, KosCatalog.Actions.Single(a => a.Id == "reboot-uefi").Page);
        // an action of the catalog that needs a restart afterwards has the other tag
        Assert.Contains(KosCatalog.Actions.Where(a => a.Page == Pages.Tools), a => a.RequiresReboot && new ActionViewModel(a).RestartTag == Txt.NeedsRestartTag);

        var rows = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        Assert.Equal(1, Count(rows, "Visibility=\"{Binding RestartTag, Converter={StaticResource NotEmptyToVis}}\""));
        Assert.Equal(1, Count(rows, "<TextBlock Text=\"{Binding RestartTag}\""));
    }

    [Fact]
    public void ATileSaysWhatTheProgramIsOrWhyItCantOpen_AnOfferSaysWhatItIsUntilItIsInTheFolder()
    {
        var fine = new ToolProgramViewModel(new ToolProgram("CPU-Z", "Processor details", "C:/tools/cpuz.exe", false, null, null, null, null));
        var broken = new ToolProgramViewModel(new ToolProgram("Old", "A tool", "C:/tools/old.lnk", true, null, null, null, "Its target is gone"));
        var bare = new ToolProgramViewModel(new ToolProgram("Bare", null, "C:/tools/bare.exe", false, null, null, null, null));
        Assert.Equal(("Processor details", "CPU-Z"), (fine.Status, fine.ToString()));
        Assert.Equal("Its target is gone", broken.Status); // why it can't open, in place of what it is
        Assert.Null(bare.Status);

        var page = new ToolsPageViewModel([]);
        Assert.True(page.OpenCommand.CanExecute(fine));
        Assert.False(page.OpenCommand.CanExecute(broken));

        var offer = new ToolOfferViewModel(new DownloadEntry("x", "X tool", null, "1.0", null, null, null, null, "Measures things"));
        Assert.Equal(("Measures things", "X tool"), (offer.Status, offer.ToString()));
        Assert.False(offer.CanDownload); // not pinned: its link opens the official page, and stays when the tool is there
        Assert.Equal(Txt.ToolOfficialPage, offer.ActionText);
        var raised = new List<string?>();
        offer.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        offer.IsPresent = true;
        Assert.Equal(Txt.ToolInstalledBadge, offer.Status);
        Assert.Contains(nameof(offer.Status), raised);
        Assert.Equal(Txt.ToolOfficialPage, offer.ActionText); // nothing of ours to remove
        // a downloaded pinned tool offers Remove; one its developer didn't sign says so once clicked
        var pinned = new ToolOfferViewModel(new DownloadEntry("y", "Y tool", "https://example.com/y-1.zip", "1", new string('0', 64), null, null, null, "Draws things")
            { Tool = new ToolSpec("Y", "https://example.com/", "Y.exe") { Unsigned = true } });
        Assert.Equal((Txt.ToolDownload, "Draws things"), (pinned.ActionText, pinned.Status));
        pinned.Clicked();
        Assert.Equal(Txt.ToolNotSigned, pinned.Status);
        pinned.IsPresent = true;
        Assert.Equal(Txt.ToolRemove, pinned.ActionText);
        Assert.False(pinned.ShowAction); // a folder KOS Toolbox didn't download is not offered for removal
        pinned.IsRemovable = true;
        Assert.True(pinned.ShowAction);
        Assert.True(page.OfferCommand.CanExecute(offer));
        offer.IsBusy = true;
        Assert.False(page.OfferCommand.CanExecute(offer));
    }

    [Fact]
    public void TheTemplates_TilesWithOneLink_NotesAsTooltips_StatesStillOnThePage()
    {
        var xaml = ToolsXaml();
        // three tiles (a program, KOS Builder, an offer), each with one link and no other button
        Assert.Equal(2, Count(xaml, "<Border Style=\"{StaticResource Card}\" Width=\"238\""));
        Assert.Equal(1, Count(xaml, "<Border Style=\"{StaticResource Card}\" Width=\"320\""));
        Assert.Equal(3, Count(xaml, "Style=\"{StaticResource LinkButton}\""));
        Assert.Equal(1, Count(xaml, "Command=\"{Binding DataContext.OpenCommand, RelativeSource={RelativeSource AncestorType=ItemsControl}}\" CommandParameter=\"{Binding}\""));
        Assert.Equal(1, Count(xaml, "Command=\"{Binding DataContext.OfferCommand, RelativeSource={RelativeSource AncestorType=ItemsControl}}\" CommandParameter=\"{Binding}\""));
        Assert.Equal(1, Count(xaml, "Command=\"{Binding OpenCommand}\"")); // KOS Builder's own
        Assert.Contains("Content=\"{Binding ActionText}\"", xaml);
        Assert.Contains("Visibility=\"{Binding ShowAction, Converter={StaticResource BoolToVis}}\"", xaml);
        Assert.Equal(2, Count(xaml, "Text=\"{Binding Status}\""));
        Assert.Contains("Text=\"{Binding Name}\" TextTrimming=\"CharacterEllipsis\" TextWrapping=\"NoWrap\" ToolTip=\"{Binding Name}\"", xaml); // a cut name is read whole

        // the page's buttons, once each
        foreach (var command in new[] { "RescanCommand", "OpenFolderCommand", "OpenSetupCommand" })
            Assert.Equal(1, Count(xaml, $"Command=\"{{Binding {command}}}\""));
        // notes are tooltips now, none was deleted
        Assert.Equal(2, Count(xaml, "ToolTip=\"{Binding Folder, StringFormat={x:Static t:Txt.ToolsFolderFormat}}\""));
        Assert.Contains("Text=\"{x:Static t:Txt.GetToolsIntro}\" ToolTip=\"{x:Static t:Txt.GetToolsIntro}\"", xaml);
        Assert.Contains("t:Txt.ToolsMoreIn}", xaml);
        // states stay on the page
        Assert.Contains("Text=\"{x:Static t:Txt.ToolsElevatedNote}\"", xaml);
        foreach (var state in new[] { "ShowElevatedNote", "IsLoading", "HasError", "IsEmpty" })
            Assert.Equal(1, Count(xaml, $"Visibility=\"{{Binding {state}, Converter={{StaticResource BoolToVis}}}}\""));
        Assert.Contains("Text=\"{Binding Error}\"", xaml);
        Assert.Contains("Text=\"{Binding EmptyText}\"", xaml);
        // the three lists
        foreach (var list in new[] { "Cards", "Offers", "Maintenance" })
            Assert.Equal(1, Count(xaml, $"ItemsSource=\"{{Binding {list}}}\""));
    }
}
