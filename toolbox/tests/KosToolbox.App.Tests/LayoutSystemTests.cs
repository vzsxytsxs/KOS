using System.Windows;
using System.Windows.Controls;
using KosToolbox.ViewModels;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The layout system of the UI phase: how many card columns fit, where each card goes, the group header's count.</summary>
public sealed class LayoutSystemTests
{
    [Theory]
    [InlineData(1000, 1)]    // a normal window's content (1280 minus the sidebar and margins): one column
    [InlineData(1131, 1)]    // one pixel short of two columns
    [InlineData(1132, 2)]    // two 560 px columns and the 12 px gap
    [InlineData(1630, 2)]    // a maximized 1920 window: two columns, not three narrow ones
    [InlineData(1716, 3)]
    [InlineData(5000, 4)]    // never more than MaxColumns
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(100, 1)]     // narrower than one column: still one
    public void ColumnsFitAtTheMinimumWidth(double width, int columns) =>
        Assert.Equal(columns, AutoColumns.ColumnsFor(width, 560, 12, 4));

    [Fact]
    public void EachCardGoesToTheShortestColumnSoFar()
    {
        // a tall first card: the next two go to the second column until it is taller, then the first column gets one again
        var (col, h) = AutoColumns.Place([500, 100, 150, 300, 80], 2, 10);
        Assert.Equal([0, 1, 1, 1, 0], col);
        Assert.Equal([600, 580], h);
        // a collapsed card (height 0) takes no space and no gap
        var (_, h2) = AutoColumns.Place([100, 0, 100], 1, 10);
        Assert.Equal([220], h2);
    }

    [Fact]
    public void ThePanelArrangesCardsSideBySideOnlyWhenTwoFit() => OnSta(() =>
    {
        var panel = new AutoColumns { MinColumnWidth = 560, Spacing = 12 };
        for (var i = 0; i < 3; i++) panel.Children.Add(new Border { Height = 100 + i * 50 });
        panel.Measure(new Size(1200, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1200, panel.DesiredSize.Height));
        var b = panel.Children.Cast<Border>().Select(c => c.TranslatePoint(new Point(), panel)).ToList();
        Assert.Equal(0, b[0].X); Assert.Equal(606, b[1].X);      // two columns of 594 and the gap
        Assert.Equal(112, b[2].Y); Assert.Equal(0, b[2].X);      // the third card under the first (the shorter column)
        Assert.Equal(312, panel.DesiredSize.Height);             // column 1: 100 + 12 + 200; column 2: 150; the taller, without the last gap

        panel.Measure(new Size(900, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 900, panel.DesiredSize.Height));
        Assert.All(panel.Children.Cast<Border>(), c => Assert.Equal(0, c.TranslatePoint(new Point(), panel).X));   // one column
    });

    internal static void OnSta(Action a)
    {
        Exception? error = null;
        var t = new Thread(() => { try { a(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void AGroupHeaderCountsItsSettings()
    {
        Assert.Equal("1 setting", new GroupViewModel("A", [new FakeItem()]).CountText);
        Assert.Equal("3 settings", new GroupViewModel("A", [new FakeItem(), new FakeItem(), new FakeItem()]).CountText);
    }

    sealed class FakeItem : ICatalogItem
    {
        public string Page => "p";
        public string? Tab => null;
        public string? Group => null;
        public string SearchText => "x";
        public Task RefreshAsync() => Task.CompletedTask;
        public Task EnsureLoadedAsync() => Task.CompletedTask;
    }
}
