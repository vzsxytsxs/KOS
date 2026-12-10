using System.Windows;
using System.Windows.Controls;

namespace KosToolbox.Wpf;

/// <summary>
/// Children side by side in one row. Every child gets <see cref="MinItemWidth"/>; what is left of the width is shared by each
/// child's <see cref="WeightProperty"/> (a disk's partitions by size: a 100 MB one stays readable beside a 2 TB one). With no room
/// for the minimum, the children share the width equally.
/// </summary>
public sealed class WeightedRow : Panel
{
    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(double), typeof(WeightedRow),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
    public static double GetWeight(UIElement element) => (double)element.GetValue(WeightProperty);
    public static void SetWeight(UIElement element, double value) => element.SetValue(WeightProperty, value);

    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(WeightedRow),
        new FrameworkPropertyMetadata(72.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }

    /// <summary>The width of each child. Without a finite width to share (measured inside a scroller) each one gets the minimum.</summary>
    public static double[] Widths(IReadOnlyList<double> weights, double available, double min)
    {
        var n = weights.Count;
        if (n == 0) return [];
        if (double.IsInfinity(available) || double.IsNaN(available)) return weights.Select(_ => min).ToArray();
        var spare = available - n * min;
        if (spare <= 0) return weights.Select(_ => Math.Max(available, 0) / n).ToArray();
        var sum = weights.Sum(w => Math.Max(w, 0));
        return weights.Select(w => min + (sum > 0 ? spare * Math.Max(w, 0) / sum : spare / n)).ToArray();
    }

    double[] Widths(double available) => Widths(InternalChildren.Cast<UIElement>().Select(GetWeight).ToList(), available, MinItemWidth);

    protected override Size MeasureOverride(Size availableSize)
    {
        var widths = Widths(availableSize.Width);
        var height = 0.0;
        for (var i = 0; i < widths.Length; i++)
        {
            InternalChildren[i].Measure(new Size(widths[i], availableSize.Height));
            height = Math.Max(height, InternalChildren[i].DesiredSize.Height);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? widths.Sum() : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var widths = Widths(finalSize.Width);
        var x = 0.0;
        for (var i = 0; i < widths.Length; i++)
        {
            InternalChildren[i].Arrange(new Rect(x, 0, widths[i], finalSize.Height));
            x += widths[i];
        }
        return finalSize;
    }
}
