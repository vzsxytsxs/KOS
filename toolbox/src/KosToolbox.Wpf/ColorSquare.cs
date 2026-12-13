using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace KosToolbox.Wpf;

/// <summary>
/// The hue (0-360, left to right) and saturation (0-1, full at the top, white at the bottom) square of a color picker, at full value: a
/// round mark is clicked or dragged on it, or moved with the arrow keys (Shift: ten steps). <see cref="OnRelease"/> runs its command on
/// mouse up and key up, as on a slider.
/// </summary>
public sealed class ColorSquare : FrameworkElement
{
    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(nameof(Hue), typeof(double), typeof(ColorSquare),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty SaturationProperty = DependencyProperty.Register(nameof(Saturation), typeof(double), typeof(ColorSquare),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public double Hue { get => (double)GetValue(HueProperty); set => SetValue(HueProperty, value); }
    public double Saturation { get => (double)GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }

    static readonly Brush Hues = Frozen(new LinearGradientBrush(new GradientStopCollection(
        new[] { 0xFF0000, 0xFFFF00, 0x00FF00, 0x00FFFF, 0x0000FF, 0xFF00FF, 0xFF0000 }
            .Select((c, i) => new GradientStop(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c), i / 6.0))), 0));
    // Over the hues, white from none at the top to all at the bottom: exactly HSV's saturation at full value.
    static readonly Brush Whites = Frozen(new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Colors.White, 90));
    static readonly Pen Outer = Frozen(new Pen(Brushes.White, 2)), Inner = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), 1));
    const double Radius = 6, Mark = 7;

    public ColorSquare()
    {
        Focusable = true;
        Cursor = Cursors.Cross;
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.35;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRoundedRectangle(Hues, null, area, Radius, Radius);
        dc.DrawRoundedRectangle(Whites, null, area, Radius, Radius);
        var at = Point(area);
        dc.DrawEllipse(null, Inner, at, Mark + 1.5, Mark + 1.5);
        dc.DrawEllipse(null, Outer, at, Mark, Mark);
    }

    /// <summary>The mark's center for the hue and saturation.</summary>
    public Point Point(Rect area) => new(area.Width * Math.Clamp(Hue, 0, 360) / 360, area.Height * (1 - Math.Clamp(Saturation, 0, 1)));

    /// <summary>The hue and saturation at a point (clamped to the square).</summary>
    public void MoveTo(Point p)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        SetCurrentValue(HueProperty, Math.Clamp(p.X / ActualWidth, 0, 1) * 360);
        SetCurrentValue(SaturationProperty, 1 - Math.Clamp(p.Y / ActualHeight, 0, 1));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        MoveTo(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) MoveTo(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        e.Handled = Nudge(e.Key, step);
    }

    /// <summary>An arrow key: left and right move the hue a degree a step, up and down the saturation a percent. False for another key.</summary>
    public bool Nudge(Key key, int step)
    {
        switch (key)
        {
            case Key.Left: SetCurrentValue(HueProperty, Math.Max(0, Hue - step)); return true;
            case Key.Right: SetCurrentValue(HueProperty, Math.Min(360, Hue + step)); return true;
            case Key.Up: SetCurrentValue(SaturationProperty, Math.Min(1, Saturation + step / 100.0)); return true;
            case Key.Down: SetCurrentValue(SaturationProperty, Math.Max(0, Saturation - step / 100.0)); return true;
            default: return false;
        }
    }

    static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
