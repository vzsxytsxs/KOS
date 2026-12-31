using System.Windows.Input;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Ajazz;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>The AJAZZ AK820's light: effect, brightness and speed go to the keyboard together, and it can't report them back.</summary>
public sealed partial class PeripheralRowViewModel
{
    int _akMode = -1;
    ICommand? _akModeCommand, _akBrightnessCommand, _akSpeedCommand;

    Ak820Driver? Ak820 => Driver as Ak820Driver;
    Ak820Light? AkLight => Ak820?.Light;
    /// <summary>Only after the keyboard answered a read.</summary>
    public bool HasAk820 => Ak820 is not null && _state is not null;
    public bool AkNotSet => HasAk820 && AkLight is null;
    /// <summary>Brightness and speed go with an effect: none is known until KOS sets one.</summary>
    public bool CanAkBrightness => AkLight is not null;
    public bool CanAkSpeed => AkLight is { Mode: not Ak820Driver.StaticMode };
    public IReadOnlyList<string> AkModes { get; } = Ak820Driver.Modes.Select(Txt.Ak820Mode).ToList();
    /// <summary>The effect in <see cref="AkModes"/>; -1 while KOS set none.</summary>
    public int AkMode { get => _akMode; set => Set(ref _akMode, value); }
    public IReadOnlyList<OptionItem> AkBrightnesses => Levels(Ak820Driver.MaxBrightness, AkLight?.Brightness);
    public IReadOnlyList<OptionItem> AkSpeeds => Levels(Ak820Driver.MaxSpeed, AkLight?.Speed);
    static IReadOnlyList<OptionItem> Levels(int max, int? now) =>
        Enumerable.Range(1, max).Select(n => new OptionItem(n.ToString(), n.ToString()) { IsSelected = n == now }).ToList();

    public ICommand AkModeCommand => _akModeCommand ??= new AsyncCommand(() => Write(Txt.PeripheralEffect, () =>
    {
        if (Unchanged("akMode") || _akMode < 0) return null;
        var mode = Ak820Driver.Modes[_akMode];
        return d => ((Ak820Driver)d).SetLight((AkLight ?? new Ak820Light(mode, Ak820Driver.MaxBrightness, 3)) with { Mode = mode });
    }, Txt.Ak820Sent(Txt.PeripheralEffect), field: "akMode"));
    public ICommand AkBrightnessCommand => _akBrightnessCommand ??= new AsyncCommand(p => WriteLevel(p, Txt.Ak820Brightness, l => l.Brightness, (l, n) => l with { Brightness = n }));
    public ICommand AkSpeedCommand => _akSpeedCommand ??= new AsyncCommand(p => WriteLevel(p, Txt.Ak820Speed, l => l.Speed, (l, n) => l with { Speed = n }));

    Task WriteLevel(object? p, string what, Func<Ak820Light, int> now, Func<Ak820Light, int, Ak820Light> with) => Write(what, () =>
        p is string k && int.TryParse(k, out var n) && AkLight is { } light && now(light) != n ? d => ((Ak820Driver)d).SetLight(with(light, n)) : null, Txt.Ak820Sent(what));

    void LoadAk820() => AkMode = AkLight is { } l ? Ak820Driver.Modes.ToList().IndexOf(l.Mode) : -1;
}
