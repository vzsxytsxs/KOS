using System.Windows;
using System.Windows.Controls;
using KosToolbox.Core.KosState;
using KosToolbox.Core.SystemInfo;
using KosToolbox.ViewModels;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>Item 2 of the UI phase: the summary tiles, the folded history and the KOS state groups, from synthetic data (nothing is read from Windows).</summary>
[Collection("AppPaths.DataRoot")]
public sealed class DiagnosticPagesTests
{
    [Fact]
    public void SlowTilesShowEachDiskAndMemoryWithSlowOnesAsWarnings()
    {
        var sample = new SlowSample([], [new DiskSample("Disk 0 (C:)", 0.3, 0, 3, 96), new DiskSample("Disk 1", 0, 0, 0, 0), new DiskSample("Disk 2 (D:)", 80, 4, 99, 50)],
            null, new MemorySample(95, 300, 16000));
        var tiles = SlowPageViewModel.TilesOf(sample);
        Assert.Equal(["Disk 0 (C:)", "Disk 1", "Disk 2 (D:)", "Memory"], tiles.Select(t => t.Key));
        Assert.Equal("0.3 ms", tiles[0].Value);
        Assert.False(tiles[0].Warning);
        Assert.Equal("idle", tiles[1].Value);
        Assert.True(tiles[1].Muted);                // an idle disk is shown muted
        Assert.True(tiles[2].Warning);              // 80 ms per request: slow
        Assert.Equal("95 %", tiles[3].Value);
        Assert.True(tiles[3].Warning);              // memory under pressure
        Assert.Contains("ms per request", tiles[0].ToolTip);   // the full line stays in the tooltip
    }

    [Fact]
    public void StabilityFoldsEventsWithTheSameTitleAndKeepsEveryEventsDetail()
    {
        // the titles Stability.cs really writes: restarts with different causes and blue screens with different bug checks share a title
        var d = new DateTime(2026, 11, 16, 10, 0, 0);
        var events = new[]
        {
            new StabilityEvent(d, StabilityKind.UnexpectedRestart, "Restarted without shutting down cleanly", "The power button was held.", true),
            new StabilityEvent(d.AddDays(11), StabilityKind.UnexpectedRestart, "Restarted without shutting down cleanly", "No crash code.", true),
            new StabilityEvent(d.AddDays(5), StabilityKind.BlueScreen, "Blue screen", "IRQL_NOT_LESS_OR_EQUAL · dump a.dmp", true),
            new StabilityEvent(d.AddDays(6), StabilityKind.BlueScreen, "Blue screen", "WHEA_UNCORRECTABLE_ERROR · dump b.dmp", true),
            new StabilityEvent(d.AddDays(16), StabilityKind.DumpFailed, "No crash dump written", "page file off", false),
        };
        var h = StabilityPageViewModel.Fold(events);
        Assert.Equal(["No crash dump written", "Restarted without shutting down cleanly", "Blue screen"], h.Select(g => g.Title));   // newest group first
        Assert.Equal("2×", h[1].Count);
        Assert.Equal("Nov 16 → Nov 27", h[1].Range);
        Assert.True(h[1].Severe);
        // every folded event is still there, newest first, with its own cause or bug check
        Assert.Contains("No crash code.", h[1].Detail);
        Assert.Contains("The power button was held.", h[1].Detail);
        Assert.True(h[1].Detail.IndexOf("No crash code.", StringComparison.Ordinal) < h[1].Detail.IndexOf("power button", StringComparison.Ordinal));
        Assert.Contains("IRQL_NOT_LESS_OR_EQUAL", h[2].Detail);
        Assert.Contains("WHEA_UNCORRECTABLE_ERROR", h[2].Detail);
        Assert.Equal("1×", h[0].Count);
        Assert.StartsWith("Dec 2, ", h[0].Range);               // one day: the date and the time, not "Dec 2, P"
    }

    [Fact]
    public void DoctorRepairsExactlyWhatItsPreviewShows_NotTheCheckedRows()
    {
        var page = new KosStatePageViewModel([]);
        KosItem I(string id, KosSection s, string? notFixable = null) => new(id, s, KosArea.Settings, "T" + id, "p", "kos", "now", "") { NotFixable = notFixable };
        var report = new KosReport([I("a", KosSection.Outside), I("b", KosSection.Outside), I("c", KosSection.Other), I("d", KosSection.Toolbox), I("e", KosSection.Outside, "in use")],
            50, 0, null, null, new KosSnapshot(), new KosSnapshot());
        IReadOnlyList<KosItem>? applied = null;
        page.Applier = items => { applied = items; return Task.CompletedTask; };
        page.Show(report);
        Assert.Equal("3 items checked", page.CheckedText);           // a, b and the "other" c are checked in the list by default

        page.ShowDoctorPlan(report);
        Assert.True(page.ShowDoctor);
        Assert.Equal(new[] { "Ta: now → kos", "Tb: now → kos" }, page.DoctorGroups[0].Rows);
        Assert.Equal("Te: in use", Assert.Single(page.DoctorGroups[1].Rows));
        Assert.Contains("1 changed in the toolbox", page.DoctorNote);
        page.DoctorRepairCommand.Execute(null);
        Assert.Equal(new[] { "a", "b" }, applied!.Select(i => i.Id)); // not c (only checked in the list), never d, not e
        Assert.False(page.ShowDoctor);

        page.ShowDoctorPlan(report);
        page.Show(report);                                            // a new check clears a preview made from the old one
        Assert.False(page.ShowDoctor);
        page.ApplyCommand.Execute(null);                              // the list's own Apply still applies the checked rows
        Assert.Equal(new[] { "a", "b", "c" }, applied!.Select(i => i.Id).Order());
    }

    [Fact]
    public void AGroupsBoxLeavesTheUsersOwnToolboxChoicesUnlessThatFilterIsOn()
    {
        var page = new KosStatePageViewModel([]);
        var outside = new KosItemRow(page, new KosItem("1", KosSection.Outside, KosArea.Settings, "CFG", "p", "x", "y", ""));
        var mine = new KosItemRow(page, new KosItem("2", KosSection.Toolbox, KosArea.Settings, "DEP", "p", "x", "y", ""));
        Assert.True(outside.IsChecked); Assert.False(mine.IsChecked);   // defaults: outside changes checked, the user's own not
        var group = new KosAreaGroup(page, KosArea.Settings, [outside, mine], true);
        group.IsChecked = true;
        Assert.False(mine.IsChecked);                                     // not put back by a group's box
        group.IsChecked = false;
        Assert.False(outside.IsChecked);
        page.FilterSection = KosSection.Toolbox;
        group.IsChecked = true;
        Assert.True(mine.IsChecked);                                      // with the toolbox filter on, deliberately
    }

    [Fact]
    public void StabilityTilesCountTheLast30DaysAndSayWhenNoDumpCanBeWritten()
    {
        var recent = new Dictionary<StabilityKind, int> { [StabilityKind.UnexpectedRestart] = 6 };
        var tiles = StabilityPageViewModel.TilesOf(recent, dumps: 0, dumpsOff: true, read: true);
        Assert.Equal(5, tiles.Count);
        Assert.Equal("6", tiles[0].Value);
        Assert.True(tiles[0].Warning);
        Assert.Equal("0", tiles[1].Value);
        Assert.False(tiles[1].Warning);
        Assert.Equal("Off", tiles[4].Value);
        Assert.True(tiles[4].Warning);
        Assert.Equal("2", StabilityPageViewModel.TilesOf(recent, dumps: 2, dumpsOff: true, read: true)[4].Value);   // dumps exist: their count
        Assert.Equal("?", StabilityPageViewModel.TilesOf(recent, 0, false, read: false)[0].Value);                // the log couldn't be read
    }

    [Fact]
    public void KosStateGroupsByKindFiltersBySectionAndTextLargestFirst()
    {
        var page = new KosStatePageViewModel([]);
        KosItemRow Row(string id, KosSection s, KosArea a, string title, string path = "p") =>
            new(page, new KosItem(id, s, a, title, path, "x", "y", ""));
        var rows = new[]
        {
            Row("1", KosSection.Outside, KosArea.Services, "VaultSvc"), Row("2", KosSection.Outside, KosArea.Services, "DsmSvc"), Row("5", KosSection.Other, KosArea.Services, "DPS"),
            Row("3", KosSection.Outside, KosArea.Settings, "CFG"), Row("4", KosSection.Toolbox, KosArea.Settings, "DEP", @"HKLM\DEP"),
        };
        var all = KosStatePageViewModel.GroupRows(rows, null, "");
        Assert.Equal([KosArea.Services, KosArea.Settings], all.Select(g => g.Area));   // the largest group first
        Assert.Equal(2, all[1].Rows.Count);
        var outside = KosStatePageViewModel.GroupRows(rows, KosSection.Outside, "");
        Assert.Equal(3, outside.Sum(g => g.Rows.Count));   // DPS (other) and DEP (toolbox) left out
        var text = KosStatePageViewModel.GroupRows(rows, null, "dep");
        Assert.Equal("DEP", Assert.Single(Assert.Single(text).Rows).Title);
        Assert.Single(KosStatePageViewModel.GroupRows(rows, null, @"hklm\dep"));      // the path matches too
        Assert.Equal("DPS", Assert.Single(Assert.Single(KosStatePageViewModel.GroupRows(rows, KosSection.Other, "")).Rows).Title);
    }

    [Fact]
    public void ANarrowFirstColumnTakesItsShareAndCardsGoRowByRow() => LayoutSystemTests.OnSta(() =>
    {
        var panel = new AutoColumns { MinColumnWidth = 500, Spacing = 10, MaxColumns = 2, FirstColumnShare = 0.3 };
        panel.Children.Add(new Border { Height = 100 });
        panel.Children.Add(new Border { Height = 300 });
        panel.Measure(new Size(1210, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1210, panel.DesiredSize.Height));
        var a = (Border)panel.Children[0]; var b = (Border)panel.Children[1];
        Assert.Equal(360, a.ActualWidth);           // (1210 - 10) * 0.3
        Assert.Equal(840, b.ActualWidth);
        Assert.Equal(370, b.TranslatePoint(new Point(), panel).X);
        Assert.Equal(300, panel.DesiredSize.Height);
    });
}
