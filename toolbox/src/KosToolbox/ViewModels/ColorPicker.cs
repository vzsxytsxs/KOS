using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Text;
using KosToolbox.Wpf;

namespace KosToolbox.ViewModels;

/// <summary>
/// A color picker over a #RRGGBB box that some owner keeps (a device's light, a stage's color, a form's color): the presets, the hue and
/// saturation square, the value bar, the swatch, the box itself and three number boxes (red, green and blue, or hue, saturation and value).
/// It edits the box and writes nothing itself: when a control is let go it runs the owner's release command (none on a form, which saves
/// with its own button), so a device gets exactly the RGB the swatch shows. HSV only places the marks; it is kept while it still gives the
/// box's color, so a grey or black doesn't lose its hue. With no color (nothing read, nothing typed) the numbers and the swatch are empty.
/// A wrong number is said under the picker and taken back on release: to what the device has where there is one, else to the color the
/// box had before the number was typed.
/// </summary>
public sealed class ColorPicker : ObservableObject
{
    public static IReadOnlyList<string> Presets { get; } = ["#FF0000", "#FF6A00", "#FFD000", "#00FF40", "#00E5FF", "#0050FF", "#9000FF", "#FFFFFF"];

    readonly Func<string?> _text;
    readonly Action<string?> _setText;
    readonly Func<int?>? _had;
    readonly string?[] _fields = new string?[3];
    Hsv _hsv;
    bool _hsvMode, _typing;
    string? _error;
    int? _kept; // a form's color before a number was typed: 999 goes through 9 and 99, which change the box

    /// <param name="owner">Raises <paramref name="property"/> when the box changes (typed, a read): the picker follows it.</param>
    /// <param name="had">What the device has: shown while the box isn't a color, and where a wrong number goes back to. Null on a form.</param>
    /// <param name="release">Run when a control is let go (the owner writes the box). Null on a form.</param>
    public ColorPicker(INotifyPropertyChanged owner, string property, Func<string?> text, Action<string?> setText, Func<int?>? had = null, ICommand? release = null)
    {
        (_text, _setText, _had) = (text, setText, had);
        Release = release;
        owner.PropertyChanged += (_, e) => { if (e.PropertyName == property || string.IsNullOrEmpty(e.PropertyName)) Sync(); }; // "": all changed
        _hsv = Hsv.FromRgb(Color ?? 0);
        _kept = Hsv.ParseHex(_text());
        Fill();
        ReleaseCommand = new RelayCommand(_ => Released());
        PresetCommand = new RelayCommand(p => { if (p is string hex) { HexText = hex; Released(); } }); // a click is a release
    }

    int? Color => Hsv.ParseHex(_text()) ?? _had?.Invoke();

    /// <summary>The owner's release (null: the picker only edits the box).</summary>
    public ICommand? Release { get; }
    /// <summary>What every control of the picker runs when let go: a wrong number is taken back and said, else the owner's release.</summary>
    public ICommand ReleaseCommand { get; }
    public ICommand PresetCommand { get; }
    /// <summary>The box, as typed (a wrong hex stays for the owner to report).</summary>
    public string? HexText { get => _text(); set { Error = null; _setText(value); } }
    /// <summary>Why the last release took a number back; empty after the next change.</summary>
    public string? Error { get => _error; private set => Set(ref _error, value); }

    public double Hue { get => _hsv.H; set => Move(_hsv with { H = Math.Clamp(value, 0, 360) }); }
    public double Saturation { get => _hsv.S; set => Move(_hsv with { S = Math.Clamp(value, 0, 1) }); }
    /// <summary>Value in percent (the bar).</summary>
    public double Value { get => _hsv.V * 100; set => Move(_hsv with { V = Math.Clamp(value, 0, 100) / 100 }); }

    public Brush? Swatch => Color is { } c ? Solid(c) : null;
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
    public bool Invalid => _fields.Select((f, i) => Number(i, f)).Any(n => n is null) && !(Color is null && _fields.All(string.IsNullOrEmpty));

    /// <summary>The box changed (typed, a preset, a read): the marks move to its color unless they show it already.</summary>
    void Sync()
    {
        if (Color is { } c && _hsv.ToRgb() != c) _hsv = Hsv.FromRgb(c, _hsv);
        if (!_typing) { _kept = Hsv.ParseHex(_text()) ?? _kept; Fill(); }
        RaiseAll();
    }

    void Released()
    {
        if (Invalid)
        {
            if (_had is not null) _setText(_had() is { } had ? Hsv.Hex(had) : null); // typing 999 went through 9 and 99 first
            else if (_kept is { } kept) _setText(Hsv.Hex(kept));
            Fill();
            RaiseAll();
            Error = Txt.PeripheralWriteFailed(Txt.PeripheralColorNumberInvalid);
            return;
        }
        _kept = Hsv.ParseHex(_text()) ?? _kept;
        Release?.Execute(null);
    }

    void Move(Hsv hsv)
    {
        _hsv = hsv;
        Error = null;
        _setText(Hsv.Hex(hsv.ToRgb())); // the box (when it changed: Sync)
        Fill();
        RaiseAll();
    }

    /// <summary>A number typed: a valid one changes the color at once (the other boxes keep what they show), a wrong one changes nothing.</summary>
    void Type(int i, string? text)
    {
        _fields[i] = text;
        Raise(i switch { 0 => nameof(Field1), 1 => nameof(Field2), _ => nameof(Field3) });
        if (Number(i, text) is not { } n) return;
        Error = null;
        var first = Color is null; // the first number of a color: the other boxes fill in from it
        _typing = true;
        try
        {
            if (_hsvMode)
            {
                _hsv = i switch { 0 => _hsv with { H = n }, 1 => _hsv with { S = n / 100.0 }, _ => _hsv with { V = n / 100.0 } };
                _setText(Hsv.Hex(_hsv.ToRgb()));
            }
            else
            {
                var shift = 16 - 8 * i;
                _setText(Hsv.Hex((Color ?? 0) & ~(0xFF << shift) | n << shift));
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
        if (Color is not { } rgb) { Array.Fill(_fields, ""); return; }
        var values = _hsvMode
            ? new[] { (int)Math.Round(_hsv.H) % 360, (int)Math.Round(_hsv.S * 100), (int)Math.Round(_hsv.V * 100) }
            : new[] { rgb >> 16 & 0xFF, rgb >> 8 & 0xFF, rgb & 0xFF };
        for (var i = 0; i < 3; i++) _fields[i] = values[i].ToString(CultureInfo.InvariantCulture);
    }

    void RaiseAll()
    {
        foreach (var n in new[] { nameof(HexText), nameof(Hue), nameof(Saturation), nameof(Value), nameof(Swatch), nameof(Full), nameof(ModeIndex),
            nameof(Label1), nameof(Label2), nameof(Label3), nameof(Field1), nameof(Field2), nameof(Field3) }) Raise(n);
    }

    static Brush Solid(int rgb)
    {
        var b = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        b.Freeze();
        return b;
    }
}
