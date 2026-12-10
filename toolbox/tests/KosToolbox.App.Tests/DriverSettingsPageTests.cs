using KosToolbox.Core.Gpu;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// GPU › DRS with made-up settings and no driver session: nothing is read from or written to the driver (Apply without a session
/// returns at once).
/// </summary>
public sealed class DriverSettingsPageTests
{
    static DrsMeta Meta(uint id, string name, bool hidden = false) =>
        new(id, name, "Sync and refresh", "", [new DrsOption(0, "Off"), new DrsOption(1, "On")], 0, true, hidden, false);

    static DriverSettingsViewModel Page(out DrsRow vsync, out DrsRow gsync)
    {
        var page = new DriverSettingsViewModel();
        vsync = new DrsRow(Meta(1, "Vertical sync"), page);
        gsync = new DrsRow(Meta(2, "G-SYNC"), page);
        foreach (var r in new[] { vsync, gsync, new DrsRow(Meta(3, "Internal", hidden: true), page) }) page.Rows.Add(r);
        // what the profile holds: G-SYNC changed by the user, the others at the driver's default
        gsync.Load(new DrsStored(2, DrsType.Dword, 0, false, false, 1, null, 0, null), null, onGlobal: true);
        page.PendingChanged();
        return page;
    }

    [Fact]
    public void TheChipsCountWhatEachFilterShows_AndChoosingOneFiltersTheList()
    {
        var page = Page(out var vsync, out _);
        Assert.Equal(new[] { Txt.CatalogFilterAll(2), Txt.DrsChipChanged(1), Txt.DrsChipPending(0), Txt.DrsChipHidden(1) }, page.Chips.Select(c => c.Text));
        Assert.Same(page.Chips[0], page.SelectedChip);
        Assert.Equal(new[] { "Vertical sync", "G-SYNC" }, page.View.Cast<DrsRow>().Select(r => r.Name));

        vsync.Choose(1, keepOpen: false);                          // a pending value counts as changed too
        Assert.Equal(new[] { Txt.CatalogFilterAll(2), Txt.DrsChipChanged(2), Txt.DrsChipPending(1), Txt.DrsChipHidden(1) }, page.Chips.Select(c => c.Text));

        page.SelectedChip = page.Chips[2];
        Assert.Equal(new[] { "Vertical sync" }, page.View.Cast<DrsRow>().Select(r => r.Name));
        page.SelectedChip = page.Chips[3];
        Assert.Equal(new[] { "Internal" }, page.View.Cast<DrsRow>().Select(r => r.Name));
    }

    [Fact]
    public void TheWindowsBarCountsThePendingValues_DiscardPutsEveryOneBack_ApplyWithoutADriverSessionWritesNothing()
    {
        var page = Page(out var vsync, out var gsync);
        var bar = page.Bar;
        Assert.False(bar.IsVisible);

        vsync.Choose(1, keepOpen: false);
        gsync.Choose(0, keepOpen: false);
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.GpuPending(2), bar.Text);
        Assert.Equal(("On", "Off"), (vsync.ValueText, gsync.ValueText));

        bar.ApplyCommand.Execute(null);                            // no session: nothing to write to, the values keep waiting
        Assert.Equal(2, bar.Count);

        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.False(vsync.IsPending || gsync.IsPending);
        Assert.Equal((Txt.DrsDriverDefault, "On"), (vsync.ValueText, gsync.ValueText));
    }
}
