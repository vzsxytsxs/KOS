using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Tweaks page's filters (Phase 18): a view over what the rows already read. The rows here are on/off entries whose registry
/// value doesn't exist, so each reads as "off" and nothing is written; what differs between them is the KOS default.
/// </summary>
[Collection("AppPaths.DataRoot")] // the data folder is a static: classes that point it at a temp folder run one at a time
public sealed class CatalogFilterTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));

    public CatalogFilterTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir; // backups and pending restarts are read from here, never from the user's data
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    static TweakViewModel Row(string name, string tab, string group, string? kosDefault)
    {
        var t = Tweak.Toggle("test-" + Guid.NewGuid().ToString("N"), name, "A test entry.", "Windows", tab, group)
            .Reg(Hive.CurrentUser, @"Software\KosAppTests\" + Guid.NewGuid().ToString("N"), "Value", RegistryValueKind.DWord, "1", null);
        t.KosDefault = kosDefault;
        return new TweakViewModel(t, null, (_, _, _, _, _) => throw new InvalidOperationException("nothing is applied here"));
    }

    static string[] Names(GroupViewModel g) => g.Shown.OfType<TweakViewModel>().Select(i => i.Name).ToArray();

    [Fact]
    public async Task TheFiltersCountWhatTheRowsRead_AndLeaveOnlyThoseRows_TabByTab()
    {
        var page = new CatalogPageViewModel("windows", "Tweaks", "i", "",
        [
            Row("a", "Performance", "CPU and scheduling", Tweak.Off), Row("b", "Performance", "CPU and scheduling", Tweak.On),
            Row("c", "Performance", "Timers", Tweak.On),
            Row("d", "Gaming", "Input", Tweak.Off), Row("e", "Gaming", "Input", null),
        ]);
        Assert.True(page.ShowFilters);
        Assert.Equal(["all", "changed", "restart"], page.Filters.Select(f => f.Key));
        Assert.Same(page.Filters[0], page.SelectedFilter);
        Assert.Equal([3, 0, 0], page.Filters.Select(f => f.Count));               // nothing read yet: no row is known to differ

        await page.RefreshAsync();

        // every row reads "off": b and c are not at their KOS value ("on")
        Assert.Equal([3, 2, 0], page.Filters.Select(f => f.Count));
        Assert.Equal(Txt.CatalogFilterNotKos(2), page.Filters[1].Text);
        var performance = page.SelectedTab!;
        Assert.Equal([Txt.SettingsNotKos(1), Txt.SettingsNotKos(1)], performance.Groups.Select(g => g.CountText));
        Assert.Equal(["a", "b"], Names(performance.Groups[0]));                    // All: every row

        page.SelectedFilter = page.Filters[1];
        Assert.Equal(["b"], Names(performance.Groups[0]));
        Assert.Equal(["c"], Names(performance.Groups[1]));
        Assert.False(page.NothingShown);

        // the other tab has its own counts; no row differs there, so the filter leaves nothing and the page says so
        page.SelectedTab = page.Tabs[1];
        Assert.Equal([2, 0, 0], page.Filters.Select(f => f.Count));
        Assert.All(page.Tabs[1].Groups, g => Assert.False(g.IsVisible));
        Assert.True(page.NothingShown);
        Assert.Equal(Txt.SettingsCount(2), page.Tabs[1].Groups[0].CountText);      // d is at its default, e has none: "2 settings"

        page.SelectedFilter = null!;                                               // the chip list clearing its selection is not a filter
        Assert.Same(page.Filters[1], page.SelectedFilter);
        page.SelectedFilter = page.Filters[0];
        Assert.False(page.NothingShown);
        Assert.Equal(["d", "e"], Names(page.Tabs[1].Groups[0]));
    }

    [Fact]
    public async Task AGroupsHeaderFollowsItsOwnRows_OnAnyPageThatShowsAGroup()
    {
        // GPU, Services and Power show groups without the catalog page: the group itself listens to its rows
        var row = Row("a", "Performance", "Timers", Tweak.On);
        var group = new GroupViewModel("Timers", [row, Row("b", "Performance", "Timers", null)]);
        var told = 0;
        group.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(GroupViewModel.CountText)) told++; };
        Assert.Equal(Txt.SettingsCount(2), group.CountText);

        await row.RefreshAsync();                                                  // reads "off"; its KOS value is "on"

        Assert.NotEqual(0, told);                                                  // told at least once (a read raises it more than once)
        Assert.Equal(Txt.SettingsNotKos(1), group.CountText);
    }

    [Fact]
    public void APageWithoutKosDefaultsOrOfOneTabHasNoFilters()
    {
        Assert.False(new CatalogPageViewModel("x", "X", "i", "", [Row("a", "Performance", "Timers", null)]).ShowFilters);
        Assert.False(new CatalogPageViewModel("search", "Search", "i", "", [Row("a", "Performance", "Timers", Tweak.On)], singleTab: true).ShowFilters);
    }

    // Seen in real use: UI Automation read "KosToolbox.ViewModels.CatalogFilter" for a chip (an item's container is named by ToString).
    [Fact]
    public void AChipAndARowAreReadByTheirText_NotByTheirClassName()
    {
        var chip = new CountChip("all", n => $"All {n}") { Count = 3 };
        Assert.Equal("All 3", chip.ToString());
        var update = new WuUpdateRowViewModel(new KosToolbox.Core.Updates.WuUpdate("1", "Update 1", null, 0, "", false, false, false));
        Assert.Equal("Update 1", update.ToString());
    }

    // Every kind of item a list, a chip row or the sidebar shows: without its own ToString the container reads as the class name.
    [Theory]
    [InlineData(typeof(PageViewModel)), InlineData(typeof(GroupViewModel)), InlineData(typeof(CountChip)), InlineData(typeof(TweakViewModel)), InlineData(typeof(ActionViewModel))]
    [InlineData(typeof(NetPropertyViewModel)), InlineData(typeof(NetGlobalViewModel)), InlineData(typeof(NetBindingViewModel)), InlineData(typeof(NetAdapterTab))]
    [InlineData(typeof(PowerSettingViewModel)), InlineData(typeof(PowerGroupViewModel)), InlineData(typeof(StartupRowViewModel)), InlineData(typeof(NavListViewModel))]
    [InlineData(typeof(WuUpdateRowViewModel)), InlineData(typeof(GameTile)), InlineData(typeof(MonitorCard)), InlineData(typeof(HomeSystemRow))]
    [InlineData(typeof(DrsRow)), InlineData(typeof(VicItem)), InlineData(typeof(BiosChoice)), InlineData(typeof(BiosDiffRow)), InlineData(typeof(PeripheralRowViewModel))]
    public void AnItemOfAListIsNamedByItsOwnText(Type item) =>
        Assert.Equal(item, item.GetMethod(nameof(ToString), Type.EmptyTypes)!.DeclaringType);

    [Fact]
    public void ASnapshotAGroupAndTheRowsOfPowerNetworkAndStartupAreReadByTheirNames()
    {
        Assert.Equal("Before", new KosToolbox.Core.Services.SnapshotInfo("Before", default, null, null, null, false, null).ToString());
        Assert.Equal("Group", new GroupViewModel("Group", []).ToString());
        Assert.Equal("Adapter", new NetAdapterTab("k", "Adapter", "Up").ToString());
        Assert.Equal("LLTD", new NetBindingViewModel(new KosToolbox.Core.Network.NetBinding("ms_lltdio", "LLTD", true), null, () => { }).ToString());
        Assert.Equal("CPU", new MonitorCard("cpu", "CPU", "").ToString());
    }

    // A record writes its own ToString ("GpuDevice { Name = ... }"): the theory above cannot tell, the text can.
    [Fact]
    public void TheItemsOfTheGpuTheDisplayAndTheBiosListsAreReadByTheirNames()
    {
        Assert.Equal("Card", new KosToolbox.Core.Gpu.GpuDevice("Card", "bus").ToString());
        Assert.Equal("1920x1080 @ 60 Hz", new DescriptorRow(new KosToolbox.Core.Display.EdidDescriptor(54, KosToolbox.Core.Display.DescriptorKind.Timing, null, ""), "1920x1080 @ 60 Hz").ToString());
        var standard = new StandardRow(0, new KosToolbox.Core.Display.StandardTiming(1280, 720, 60));
        Assert.Equal(standard.Text, standard.ToString());
        Assert.DoesNotContain("StandardRow", standard.ToString());
        Assert.Equal("CTA-861", new KosToolbox.Core.Display.ExtensionBlockInfo(1, 2, "CTA-861").ToString());
        Assert.Equal("1280x720 @ 60 Hz", new TimingRow(0, "1280x720 @ 60 Hz").ToString());
        Assert.Equal("Video", new DataBlockRow(0, "Video", "3 bytes", "").ToString());
        var vic = new VicItem(KosToolbox.Core.Display.CtaFormats.Vics[0], () => { });
        Assert.Equal(vic.Label, vic.ToString());
        Assert.Equal("Enabled", new BiosChoice("01", "Enabled").ToString());
        Assert.Equal("Before", new KosToolbox.Core.Bios.BiosBackupInfo("Before", default, null, [], null, null, false, null).ToString());
    }
}
