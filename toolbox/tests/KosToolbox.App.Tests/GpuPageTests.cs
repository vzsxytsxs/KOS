using System.IO;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The GPU page against a made-up card (<see cref="GpuPageViewModel.ShowState"/>): no card is read and nothing is written. Apply
/// is only pressed with a wrong entry, which never reaches the card. The profiles and the fan curve load from a temp folder.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (AppPaths, the toasts' observer): one class at a time
public sealed class GpuPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-gpu-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot;
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public GpuPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    static GpuPageViewModel Page()
    {
        var page = new GpuPageViewModel([]);
        page.ShowState(new GpuState
        {
            BusId = "test", PowerLimitMw = 100_000, PowerMinMw = 70_000, PowerMaxMw = 100_000, PowerDefaultMw = 100_000,
            Core = new GpuRange(0, -1000, 1000, true), Memory = new GpuRange(0, -2000, 6000, true),
        });
        return page;
    }

    [Fact]
    public void TheCardShowsSixReadingsInItsOwnOrder_AndTheLinkSaysHowManyThereAre()
    {
        var all = GpuPageViewModel.Format(new GpuSensors { TemperatureC = 41, GraphicsMhz = 210, PowerMw = 38_000, GpuLoad = 3, VramUsed = 1900UL * 1048576, Fans = [30] });
        var six = GpuPageViewModel.Pick(all);
        Assert.Equal(new[] { Txt.GpuTemperature, Txt.GpuLoad, Txt.GpuVram, Txt.GpuPowerDraw, Txt.GpuFanSpeed, Txt.GpuCoreClock }, six.Select(r => r.Label));
        Assert.Equal(("41 °C", "3 %", "30 %", "210 MHz"), (six[0].Value, six[1].Value, six[4].Value, six[5].Value));
        Assert.True(all.Count > six.Count);                       // the rest is behind the link

        var page = new GpuPageViewModel([]);
        Assert.False(page.HasReadings);                           // nothing read yet: no link
        Assert.False(page.AllReadings);
        Assert.Equal(Txt.GpuAllReadings(0), page.ReadingsLink);
        page.ToggleReadingsCommand.Execute(null);
        Assert.True(page.AllReadings);
        Assert.Equal(Txt.GpuFewerReadings, page.ReadingsLink);
    }

    [Fact]
    public void OverclocksBarShowsOnItsTabOnly_CountsWhatWaits_HoldsUndo_AWrongEntryStopsApplyAndWaitsToo_DiscardEmptiesIt()
    {
        var page = Page();
        Assert.Null(page.PendingBar);                             // Main applies at once: no bar
        page.SelectTab("overclock");
        var bar = page.PendingBar!;
        Assert.False(bar.IsVisible);
        Assert.Equal(Txt.GpuReadBackNote, bar.Note);
        Assert.Equal(Txt.GpuOcUndo, bar.ExtraText);
        Assert.Same(page.UndoCommand, bar.ExtraCommand);
        Assert.Same(page.Drs.Bar, page.BarFor("drs"));            // each tab that stages changes has its own bar...
        Assert.Same(page.Display.Bar, page.BarFor("display"));
        Assert.Null(page.BarFor("settings"));                     // ...and a tab that writes at once has none

        page.PowerText = "90";
        page.CoreText = "50";
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.GpuPending(2), bar.Text);

        page.SelectTab("main");                                   // what waits stays; the bar belongs to Overclock
        Assert.Null(page.PendingBar);
        page.SelectTab("overclock");
        Assert.Same(bar, page.PendingBar);
        Assert.Equal(2, bar.Count);

        page.PowerText = "abc";                                   // a wrong entry: Apply says so and starts nothing
        Assert.Equal(1, bar.Count);
        bar.ApplyCommand.Execute(null);
        lock (_toasts) Assert.Contains(_toasts, x => x.Message == Txt.FixValueFirst && x.Kind == ToastKind.Warning);
        Assert.False(page.IsBusy);
        Assert.Equal("50", page.CoreText);

        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.Equal("100", page.PowerText);
        Assert.Equal("0", page.CoreText);
        Assert.Null(page.PowerError);

        page.PowerText = "abc";                                   // a wrong entry alone waits too: the bar is where it is discarded
        Assert.Equal(1, bar.Count);
        Assert.True(bar.IsVisible);
        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.Null(page.PowerError);
    }
}
