using System.Windows;
using System.Windows.Controls;

namespace KosToolbox.Wpf;

/// <summary>
/// Cards in as many columns as fit at <see cref="MinColumnWidth"/> (at most <see cref="MaxColumns"/>): one column in a normal window,
/// two or more when maximized, never a narrow column in the middle of a wide screen. Each child goes to the shortest column so far
/// (masonry); the columns share the width equally.
/// </summary>
public sealed class AutoColumns : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(AutoColumns),
        new FrameworkPropertyMetadata(560.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(AutoColumns),
        new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(AutoColumns),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinColumnWidth { get => (double)GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public int MaxColumns { get => (int)GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>How many columns fit in <paramref name="width"/>: at least one, at most <paramref name="max"/>.</summary>
    public static int ColumnsFor(double width, double minColumn, double spacing, int max)
    {
        if (double.IsInfinity(width) || double.IsNaN(width) || minColumn <= 0) return 1;
        var n = (int)Math.Floor((width + spacing) / (minColumn + spacing));
        return Math.Clamp(n, 1, Math.Max(1, max));
    }

    /// <summary>Column of each child (in order) and each column's height: every child goes to the shortest column so far.</summary>
    public static (int[] Column, double[] Heights) Place(IReadOnlyList<double> heights, int columns, double spacing)
    {
        var col = new int[heights.Count];
        var h = new double[columns];
        for (var i = 0; i < heights.Count; i++)
        {
            var c = 0;
            for (var k = 1; k < columns; k++) if (h[k] < h[c] - 0.5) c = k;
            col[i] = c;
            h[c] += heights[i] + (heights[i] > 0 ? spacing : 0);
        }
        return (col, h);
    }

    int _columns = 1;
    double _columnWidth;
    int[] _placement = [];

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        _columns = ColumnsFor(available.Width, MinColumnWidth, Spacing, Math.Min(MaxColumns, Math.Max(1, children.Count)));
        _columnWidth = double.IsInfinity(available.Width) ? double.PositiveInfinity : (available.Width - Spacing * (_columns - 1)) / _columns;
        foreach (var c in children) c.Measure(new Size(_columnWidth, double.PositiveInfinity));
        var (col, h) = Place(children.Select(c => c.Visibility == Visibility.Collapsed ? 0 : c.DesiredSize.Height).ToList(), _columns, Spacing);
        _placement = col;
        var width = double.IsInfinity(available.Width) ? children.Select(c => c.DesiredSize.Width).DefaultIfEmpty(0).Max() : available.Width;
        return new Size(width, Math.Max(0, h.DefaultIfEmpty(0).Max() - Spacing));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var width = (final.Width - Spacing * (_columns - 1)) / _columns;
        var y = new double[_columns];
        var children = InternalChildren.Cast<UIElement>().ToList();
        for (var i = 0; i < children.Count && i < _placement.Length; i++)
        {
            var c = children[i];
            if (c.Visibility == Visibility.Collapsed) { c.Arrange(new Rect()); continue; }
            var k = _placement[i];
            c.Arrange(new Rect(k * (width + Spacing), y[k], width, c.DesiredSize.Height));
            y[k] += c.DesiredSize.Height + Spacing;
        }
        return final;
    }
}
