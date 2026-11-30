using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;

namespace KosEqualizerApp;

/// <summary>A filter of the parametric editor: its numbers as typed (a dot or a comma), written into the profile's band once they parse.</summary>
public sealed class EqBandRow : ObservableObject
{
    readonly EqBand _band;
    readonly Action _changed;
    string _frequency, _gain, _q;

    public EqBandRow(EqBand band, int number, Action changed, Action<EqBand> remove)
    {
        (_band, _changed, Number) = (band, changed, number);
        (_frequency, _gain, _q) = (Txt.EqNumber(band.Frequency), Txt.EqNumber(band.Gain), Txt.EqNumber(band.Q));
        RemoveCommand = new RelayCommand(() => remove(band));
    }

    public static IReadOnlyList<OptionItem> Types { get; } = Enum.GetValues<EqFilterType>().Select(t => new OptionItem(t.ToString(), Txt.EqFilterName(t))).ToList();

    /// <summary>From 1, as <see cref="Equalizer.Problem"/> numbers the bands.</summary>
    public int Number { get; }
    public bool Enabled { get => _band.Enabled; set { if (_band.Enabled == value) return; _band.Enabled = value; Raise(); _changed(); } }
    public OptionItem Type
    {
        get => Types.First(t => t.Key == _band.Type.ToString());
        set
        {
            if (value is null || value.Key == _band.Type.ToString()) return; // null: the list being rebuilt
            _band.Type = Enum.Parse<EqFilterType>(value.Key);
            Raise();
            Raise(nameof(HasGain));
            Raise(nameof(TextProblem));
            _changed();
        }
    }
    /// <summary>The pass, notch and band-pass filters have no gain.</summary>
    public bool HasGain => _band.Type is EqFilterType.Peak or EqFilterType.LowShelf or EqFilterType.HighShelf;
    public string Frequency { get => _frequency; set => Edit(ref _frequency, value, v => _band.Frequency = v); }
    public string Gain { get => _gain; set => Edit(ref _gain, value, v => _band.Gain = v); }
    public string Q { get => _q; set => Edit(ref _q, value, v => _band.Q = v); }
    public ICommand RemoveCommand { get; }

    /// <summary>A field that isn't a number (the band keeps its last number until it is one).</summary>
    public string? TextProblem =>
        Parse(_frequency) is null ? Txt.EqNotANumber(Number, Txt.EqFrequency)
        : HasGain && Parse(_gain) is null ? Txt.EqNotANumber(Number, Txt.EqGain)
        : Parse(_q) is null ? Txt.EqNotANumber(Number, Txt.EqQ) : null;

    void Edit(ref string field, string? value, Action<double> apply, [CallerMemberName] string? name = null)
    {
        if (!Set(ref field, value ?? "", name)) return;
        if (Parse(field) is { } v) apply(v);
        Raise(nameof(TextProblem));
        _changed();
    }

    static double? Parse(string s) =>
        double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}

/// <summary>A slider of the graphic editor: a peak band at a fixed frequency.</summary>
public sealed class EqGraphicRow(EqBand band, Action changed) : ObservableObject
{
    /// <summary>The sliders' range in dB; an imported band beyond it shows at the end and keeps its gain until moved.</summary>
    public const double Range = 15;

    public string Label { get; } = Txt.EqHz(band.Frequency);
    public string Tooltip => Txt.EqGraphicTip(band.Frequency, band.Gain);
    public string GainText => Txt.EqDbShort(band.Gain);
    public double Gain
    {
        get => band.Gain;
        set
        {
            if (value == Math.Clamp(band.Gain, -Range, Range)) return; // the slider's own limit coming back: not an edit
            band.Gain = Math.Round(value * 2) / 2;
            Raise();
            Raise(nameof(GainText));
            Raise(nameof(Tooltip));
            changed();
        }
    }
}
