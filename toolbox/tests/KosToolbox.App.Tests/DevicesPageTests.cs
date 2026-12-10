using System.IO;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Devices page against made-up devices (<see cref="DevicesPageViewModel.Show"/>): no device is read and nothing is written; no
/// command that writes is pressed. The saved originals are looked for in a temp folder.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (AppPaths): one class at a time
public sealed class DevicesPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-devices-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot;

    public DevicesPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
    }

    public void Dispose()
    {
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    static IrqRowViewModel Row(string name, string @class, uint? support, uint? msi, bool signaled) =>
        new(new PnpDevice($@"PCI\{name}", name, @class, true) { InterruptSupport = support }, new InterruptConfig { InstanceId = $@"PCI\{name}", Msi = msi },
            new IrqState(1, signaled, signaled ? [] : [16u], Cpus.AllMask), input: false);

    /// <summary>A card on MSI, a sound card that supports MSI but runs on a line, a sound card told to use MSI that still runs on a line, a bridge without MSI.</summary>
    static List<IrqRowViewModel> Rows() =>
    [
        Row("Card", "Display", 3, 1, signaled: true), Row("Sound", "MEDIA", 3, null, signaled: false),
        Row("Sound 2", "MEDIA", 3, 1, signaled: false), Row("Bridge", "System", null, null, signaled: true),
    ];

    static string[] Shown(DevicesPageViewModel page) => page.IrqView.Cast<IrqRowViewModel>().Select(r => r.Name).ToArray();

    [Fact]
    public void TheCardCountsWhatCouldBeBetter_TheChipsCountWhatEachShows_AndFilterTheList()
    {
        var page = new DevicesPageViewModel();
        Assert.Equal(("", "none"), (page.Headline, page.HeadlineState));     // nothing read: no sentence, no dot
        page.Show(Rows());
        Assert.Equal(3, page.Advice.Count);                                  // two on a line, and the two share it
        Assert.Equal((Txt.DevicesAdviceCount(3), "warn"), (page.Headline, page.HeadlineState));
        Assert.Equal(new[] { "msi", "all" }, page.Chips.Select(c => c.Key));
        Assert.Equal(new[] { 3, 4 }, page.Chips.Select(c => c.Count));
        Assert.Same(page.Chips[0], page.SelectedChip);                       // the list opens on what supports MSI
        Assert.Equal(new[] { "Card", "Sound", "Sound 2" }, Shown(page));
        Assert.Equal("Card", Rows()[0].ToString());                          // what UI Automation reads for the list's row

        page.SelectedChip = page.Chips[1];
        Assert.False(page.MsiOnly);
        Assert.Equal(4, Shown(page).Length);
        page.MsiOnly = true;                                                 // the chip follows the filter
        Assert.Same(page.Chips[0], page.SelectedChip);

        page.Show([Rows()[0], Rows()[3]]);                                   // nothing to point out
        Assert.Empty(page.Advice);
        Assert.Equal((Txt.AdviceNone, "good"), (page.Headline, page.HeadlineState));
        Assert.Equal(new[] { 1, 2 }, page.Chips.Select(c => c.Count));
    }

    [Fact]
    public void ARowOpensItsEditorInTheDrawer_WithWhatIsInEffect_ClosingTheDrawerLetsGoOfTheRow_ANewReadKeepsIt() => LayoutSystemTests.OnSta(() =>
    {
        var page = new DevicesPageViewModel();
        var rows = Rows();
        page.Show(rows);
        Assert.Null(page.Drawer);

        page.Selected = rows[2];                                             // told to use MSI, still on a line: a restart is owed
        var drawer = Assert.IsType<DevicesDrawer>(page.Drawer);
        Assert.Same(page, drawer.Page);
        Assert.Equal("Sound 2", page.SelectedName);
        Assert.True(page.SelectedPending);
        Assert.Equal($"{Txt.ColInEffect}: {rows[2].InEffect}", page.SelectedInEffect);
        Assert.Equal("1", page.EditMsi.Key);                                 // the editor holds the device's own values
        page.Selected = rows[0];
        Assert.False(page.SelectedPending);
        Assert.Same(drawer, page.Drawer);

        page.Selected = null;                                                // no row: no drawer
        Assert.Null(page.Drawer);
        page.Selected = rows[0];
        var read = Rows();
        var closed = 0;
        page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(page.Drawer) && page.Drawer is null) closed++; };
        var list = new System.Windows.Controls.ListBox();                    // the page's list as its template binds it
        list.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(page.IrqView)) { Source = page });
        list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            new System.Windows.Data.Binding(nameof(page.Selected)) { Source = page, Mode = System.Windows.Data.BindingMode.TwoWay });
        Assert.Same(rows[0], list.SelectedItem);
        page.Show(read);                                                     // a new read: the list lets go of its row, the drawer stays...
        page.Selected = read[0];                                             // ...and the caller selects the device's new row
        Assert.Equal(0, closed);
        Assert.Same(drawer, page.Drawer);
        Assert.Same(read[0], list.SelectedItem);
        Assert.Equal(0, list.SelectedIndex);

        page.Drawer = null;                                                  // Esc on the window
        Assert.Null(page.Selected);
        Assert.False(page.HasSelection);
        Assert.Equal(-1, list.SelectedIndex);
    });
}
