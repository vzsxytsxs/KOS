using System.Globalization;
using System.Windows.Media;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Text;
using KosToolbox.Wpf;

namespace KosToolbox.ViewModels;

/// <summary>
/// The color picker of a row: the hue and saturation square, the value bar, the swatch and three number boxes (red, green and blue, or
/// hue, saturation and value). It edits the row's color box and writes nothing itself: the row writes the box's color when a control is
/// let go, so the device gets exactly the RGB the swatch shows. HSV only places the marks; it is kept while it still gives the box's color,
/// so a grey or black doesn't lose its hue. With no color yet (nothing read, nothing typed) the numbers and the swatch are empty, as the
/// box is, and a release writes nothing.
/// </summary>
public sealed class ColorPicker : ObservableObject
{
    readonly Func<int?> _color;
    readonly Action<int> _set;
    readonly string?[] _fields = new string?[3];
    Hsv _hsv;
    bool _hsvMode, _typing;

    public ColorPicker(Func<int?> color, Action<int> set)
    {
        (_color, _set) = (color, set);
        _hsv = Hsv.FromRgb(color() ?? 0);
        Fill();
    }

    /// <summary>The box changed (typed, a swatch, a read): the marks move to its color unless they show it already.</summary>
    public void Sync()
    {
        if (_color() is { } c && _hsv.ToRgb() != c) _hsv = Hsv.FromRgb(c, _hsv);
        if (!_typing) Fill();
        RaiseAll();
    }

    public double Hue { get => _hsv.H; set => Move(_hsv with { H = Math.Clamp(value, 0, 360) }); }
    public double Saturation { get => _hsv.S; set => Move(_hsv with { S = Math.Clamp(value, 0, 1) }); }
    /// <summary>Value in percent (the bar).</summary>
    public double Value { get => _hsv.V * 100; set => Move(_hsv with { V = Math.Clamp(value, 0, 100) / 100 }); }

    public Brush? Swatch => _color() is { } c ? Solid(c) : null;
    /// <summary>The top of the value bar: the color at full value.</summary>
    public Brush Full => Solid((_hsv with { V = 1 }).ToRgb());

    public IReadOnlyList<string> Modes { get; } = [Txt.ColorModeRgb, Txt.ColorModeHsv];
    /// <summary>0 RGB, 1 HSV. Switching only shows the other numbers: it never changes the color.</summary>
    public int ModeIndex
    {
        get => _hsvMode ? 1 : 0;
        set { if (_hsvMode == (value == 1)) return; _hsvMode = value == 1; Fill(); RaiseAll(); }
    }
    public string Label1 => _hsvMode ? Txt.PeripheralHue : Txt.PeripheralRed;
    public string Label2 => _hsvMode ? Txt.PeripheralSaturation : Txt.PeripheralGreen;
    public string Label3 => _hsvMode ? Txt.PeripheralValue : Txt.PeripheralBlue;
    public string? Field1 { get => _fields[0]; set => Type(0, value); }
    public string? Field2 { get => _fields[1]; set => Type(1, value); }
    public string? Field3 { get => _fields[2]; set => Type(2, value); }

    /// <summary>A number box holds something that isn't a number in its range (red, green and blue 0-255, hue 0-360, saturation and value 0-100).</summary>
    public bool Invalid => _fields.Select((f, i) => Number(i, f)).Any(n => n is null) && !(_color() is null && _fields.All(string.IsNullOrEmpty));

    /// <summary>A control was let go with a wrong number in a box: the boxes go back to the color, and true says so (the row reports it).</summary>
    public bool TakeInvalid()
    {
        if (!Invalid) return false;
        Fill();
        RaiseAll();
        return true;
    }

    void Move(Hsv hsv)
    {
        _hsv = hsv;
        _set(hsv.ToRgb()); // the box (when it changed: Sync)
        Fill();
        RaiseAll();
    }

    /// <summary>A number typed: a valid one changes the color at once (the other boxes keep what they show), a wrong one changes nothing.</summary>
    void Type(int i, string? text)
    {
        _fields[i] = text;
        Raise(i switch { 0 => nameof(Field1), 1 => nameof(Field2), _ => nameof(Field3) });
        if (Number(i, text) is not { } n) return;
        var first = _color() is null; // the first number of a color: the other boxes fill in from it
        _typing = true;
        try
        {
            if (_hsvMode)
            {
                _hsv = i switch { 0 => _hsv with { H = n }, 1 => _hsv with { S = n / 100.0 }, _ => _hsv with { V = n / 100.0 } };
                _set(_hsv.ToRgb());
            }
            else
            {
                var shift = 16 - 8 * i;
                _set((_color() ?? 0) & ~(0xFF << shift) | n << shift);
            }
            if (first) { Fill(); _fields[i] = text; }
            RaiseAll();
        }
        finally { _typing = false; }
    }

    int? Number(int i, string? text) => int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
        && n <= (!_hsvMode ? 255 : i == 0 ? 360 : 100) ? n : null;

    void Fill()
    {
        if (_color() is not { } rgb) { Array.Fill(_fields, ""); return; }
        var values = _hsvMode
            ? new[] { (int)Math.Round(_hsv.H) % 360, (int)Math.Round(_hsv.S * 100), (int)Math.Round(_hsv.V * 100) }
            : new[] { rgb >> 16 & 0xFF, rgb >> 8 & 0xFF, rgb & 0xFF };
        for (var i = 0; i < 3; i++) _fields[i] = values[i].ToString(CultureInfo.InvariantCulture);
    }

    void RaiseAll()
    {
        foreach (var n in new[] { nameof(Hue), nameof(Saturation), nameof(Value), nameof(Swatch), nameof(Full), nameof(ModeIndex),
            nameof(Label1), nameof(Label2), nameof(Label3), nameof(Field1), nameof(Field2), nameof(Field3) }) Raise(n);
    }

    static Brush Solid(int rgb)
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        b.Freeze();
        return b;
    }
}
