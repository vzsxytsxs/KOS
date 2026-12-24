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
    public void XbarAndSysShowWhenTheCardReportsThemAndNotOtherwise()
    {
        var rows = GpuPageViewModel.Format(new GpuSensors { GraphicsMhz = 300, Xbar = new GpuAuxClock(540, 292), Sys = new GpuAuxClock(585, null) });
        Assert.Equal(Txt.GpuClockEffective(540, 292), rows.Single(r => r.Label == Txt.GpuXbarClock).Value);
        Assert.Equal("585 MHz", rows.Single(r => r.Label == Txt.GpuSysClock).Value);
        var none = GpuPageViewModel.Format(new GpuSensors { GraphicsMhz = 300 });
        Assert.DoesNotContain(none, r => r.Label == Txt.GpuXbarClock || r.Label == Txt.GpuSysClock);
    }

    [Fact]
    public void XbarAndSysOffsetsWait_WarnPast300WithoutBlocking_RefuseWhatOverflows_AndResetToZero()
    {
        var page = new GpuPageViewModel([]);
        page.ShowState(new GpuState { BusId = "test", XbarOffsetKhz = 0, SysOffsetKhz = 0 });
        page.SelectTab("overclock");
        var bar = page.PendingBar!;
        Assert.True(page.AuxEnabled);
        Assert.Null(page.AuxProblem);
        Assert.Equal(("0", "0", 0), (page.XbarText, page.SysText, bar.Count));

        page.XbarText = "15";
        Assert.Equal(1, bar.Count);
        Assert.False(page.XbarHigh);
        page.SysText = "-301";                                    // past 300: a warning, still applied
        Assert.True(page.SysHigh);
        Assert.Null(page.SysError);
        Assert.Equal(2, bar.Count);
        page.SysText = "-300";
        Assert.False(page.SysHigh);

        page.XbarText = "1.5";                                    // MHz only, whole numbers
        Assert.Equal(Txt.GpuEnterMhz, page.XbarError);
        page.XbarText = "2147484";                                // 2 147 484 000 kHz doesn't fit the driver's field
        Assert.Equal(Txt.GpuAuxOffsetTooLarge(2147483), page.XbarError);
        page.XbarText = "-99999999999999999999";
        Assert.Equal(Txt.GpuEnterMhz, page.XbarError);
        page.XbarText = long.MinValue.ToString();                 // parses as a long, then must not throw
        Assert.Equal(Txt.GpuAuxOffsetTooLarge(2147483), page.XbarError);
        page.XbarText = "−2147483";                               // the typographic minus too; the largest that fits
        Assert.Null(page.XbarError);
        Assert.True(page.XbarHigh);

        page.UndoCommand.Execute(null);                           // edits go through the profile snapshot (Capture/Restore)
        Assert.NotEqual("−2147483", page.XbarText);
        page.ResetCommand.Execute(null);
        Assert.Equal(("0", "0"), (page.XbarText, page.SysText));
        Assert.Equal(0, bar.Count);                               // the card already holds 0
        page.ShowState(new GpuState { BusId = "test", XbarOffsetKhz = 15000, SysOffsetKhz = -30000 });
        Assert.Equal(("15", "-30"), (page.XbarText, page.SysText));
        page.ResetCommand.Execute(null);                          // a card holding offsets: Reset stages 0 for both
        Assert.Equal(("0", "0", 2), (page.XbarText, page.SysText, page.PendingCount));

        Assert.Equal("+15 MHz", GpuPageViewModel.AuxRead(15000));
        Assert.Equal("—", GpuPageViewModel.AuxRead(null));
    }

    [Fact]
    public void AGamemodeOrGameProfilePast300MhzWarnsWithoutBlocking()
    {
        var card = new GpuState { BusId = "00000000:01:00.0", XbarOffsetKhz = 0, SysOffsetKhz = 0 };
        var built = GpuPageViewModel.Build(new GpuProfile { Name = "Far", Xbar = "0", Sys = "-301" }, card);
        Assert.Equal((0, -301), (built.Tuning.XbarOffsetMhz, built.Tuning.SysOffsetMhz));
        Assert.Contains(("Far: " + Txt.GpuAuxOffsetHigh, ToastKind.Warning), _toasts);
        _toasts.Clear();
        GpuPageViewModel.Build(new GpuProfile { Name = "Near", Xbar = "300", Sys = "-300" }, card);
        Assert.Empty(_toasts);
    }

    [Fact]
    public void XbarAndSysAreOffWithTheReasonWhenTheCardDoesNotOfferThem()
    {
        var page = new GpuPageViewModel([]);
        page.ShowState(new GpuState { BusId = "test", AuxOffsetProblem = "no clock control" });
        Assert.False(page.AuxEnabled);
        Assert.Equal("no clock control", page.AuxProblem);
        page.XbarText = "abc";                                    // a disabled field never errors or counts
        Assert.Null(page.XbarError);
        Assert.Equal(0, page.PendingCount);
        page.ShowState(new GpuState { BusId = "test" });
        Assert.Equal(Txt.GpuAuxOffsetUnavailable, page.AuxProblem);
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

    [Fact]
    public void TheCurveShiftShowsItsTotal_PlusThenMinusLeavesNothingPending_AnyOtherEditOrResetStartsOver()
    {
        // A point every 6.25 mV, clocks in 15 MHz steps (as the driver reports them on a GTX 1650 SUPER).
        var points = Enumerable.Range(0, 8).Select(i => new GpuVfPoint(i, 700_000 + i * 6_250, 1_365_000 + Math.Min(i, 5) * 30_000, 0)).ToList();
        var page = new GpuPageViewModel([]);
        page.ShowState(new GpuState { BusId = "test", Core = new GpuRange(0, -1000, 1000, true), Curve = new GpuVfCurve(points, -1_000_000, 1_000_000) });
        page.SelectTab("overclock");
        Assert.False(page.VfActive);
        Assert.False(page.VfVoltShiftCommand.CanExecute("5"));     // only on a custom curve
        page.VfActive = true;
        Assert.Equal("0", page.VfVoltShiftText);
        Assert.Contains("6.25", page.VfShiftHint);                 // what the card has: point spacing and clock step
        Assert.Contains("15", page.VfShiftHint);

        page.VfVoltShiftCommand.Execute("-5");
        Assert.Equal("-5", page.VfVoltShiftText);
        Assert.True(page.PendingCount > 0);
        Assert.Equal(1_425_000, page.VfPoints[1].FrequencyKhz);    // 80 % of the way to point 2's 1425, on the 15 MHz grid
        page.VfVoltShiftCommand.Execute("-5");
        Assert.Equal("-10", page.VfVoltShiftText);
        page.VfVoltShiftCommand.Execute("5");
        page.VfVoltShiftCommand.Execute("5");
        Assert.Equal("0", page.VfVoltShiftText);
        Assert.Equal(0, page.PendingCount);                        // back to the curve as it was, nothing left to apply

        page.VfVoltShiftText = "-25";                              // typed total, Enter
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.Equal("-25", page.VfVoltShiftText);
        Assert.Null(page.VfError);
        Assert.All(page.VfPoints.Skip(1), p => Assert.Equal(0, p.FrequencyKhz % 15_000));
        page.VfVoltShiftText = "abc";
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.Equal(Txt.VfEnterShift(43), page.VfError);          // the curve spans 43.75 mV
        page.VfVoltShiftText = "-50";
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.NotNull(page.VfError);
        page.VfVoltShiftText = "79228162514264337593543950335";      // too big for µV: an error, not an exception
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.Equal(Txt.VfEnterShift(43), page.VfError);
        page.VfVoltShiftText = "-6.255";                              // three decimals: the message says two
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.Equal(Txt.VfEnterShift(43), page.VfError);
        page.VfVoltShiftText = "-6,25";                               // comma decimal, one point's spacing
        page.VfVoltShiftTypedCommand.Execute(null);
        Assert.Null(page.VfError);
        Assert.Equal("-6.25", page.VfVoltShiftText);

        page.VfVoltShiftText = "-25";
        page.VfVoltShiftTypedCommand.Execute(null);
        page.VfNudgeCommand.Execute("1");                          // another edit: the shift starts over from that curve
        Assert.Equal("0", page.VfVoltShiftText);
        Assert.True(page.PendingCount > 0);

        page.VfVoltShiftCommand.Execute("-5");
        page.ResetCommand.Execute(null);                           // Reset puts the stock curve back and the shift at 0
        Assert.Equal("0", page.VfVoltShiftText);
        Assert.Equal(0, page.PendingCount);
    }
}
