using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Royuan;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>One key of the keyboard picture: where it sits (in pixels of <see cref="Unit"/> per key), what it does, its actuation, and
/// how far it is pressed while the live travel runs.</summary>
public sealed class KeyCapViewModel(RoyuanKeyPosition position, string label, string? actuation) : ObservableObject
{
    public const double Unit = 40, MaxTravelMm = 4;
    bool _selected;
    double _liveMm;
    public int Slot => position.Slot;
    public string Label => label;
    public string? Actuation => actuation;
    public double Left => position.X * Unit;
    public double Top => position.Row * Unit;
    public double Width => position.Width * Unit - 4;
    public double Height => Unit - 4;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    int _paint;
    /// <summary>The key's color in the page's per-key picture (0xRRGGBB).</summary>
    public int Paint { get => _paint; set { if (Set(ref _paint, value)) Raise(nameof(PaintBrush)); } }
    public System.Windows.Media.Brush PaintBrush => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(_paint >> 16), (byte)(_paint >> 8), (byte)_paint));
    /// <summary>The live travel in mm (0 when released or the stream is off); the cap fills from the bottom with it.</summary>
    public double LiveMm { get => _liveMm; set { if (Set(ref _liveMm, value)) Raise(nameof(LiveHeight)); } }
    public double LiveHeight => Math.Clamp(_liveMm / MaxTravelMm, 0, 1) * Height;
}

/// <summary>A key code the key-mode editor offers.</summary>
public sealed record UsageOption(byte Code, string Label)
{
    public RoyuanKey Key => Code == 0 ? default : new RoyuanKey(0, 0, Code, 0);
    public override string ToString() => Label;
}

/// <summary>One dynamic-keystroke row: a key (sub-layer <see cref="Layer"/>) and what it does at each of the four events.</summary>
public sealed class DksRowViewModel(int layer) : ObservableObject
{
    UsageOption? _key;
    readonly int[] _cells = new int[4];
    public int Layer => layer;
    public UsageOption? Key { get => _key; set => Set(ref _key, value); }
    public IReadOnlyList<string> CellChoices => Txt.PeripheralDksCells;
    public int Cell0 { get => _cells[0]; set => SetCell(0, value); }
    public int Cell1 { get => _cells[1]; set => SetCell(1, value); }
    public int Cell2 { get => _cells[2]; set => SetCell(2, value); }
    public int Cell3 { get => _cells[3]; set => SetCell(3, value); }
    /// <summary>The action byte: event A in bits 0..1, then B, C, D; byte n is sub-layer n (pressed on an R82HE, 2026-11-18).</summary>
    public byte Actions => (byte)(_cells[0] | _cells[1] << 2 | _cells[2] << 4 | _cells[3] << 6);

    void SetCell(int i, int v) { if (_cells[i] == v) return; _cells[i] = Math.Clamp(v, 0, 3); Raise($"Cell{i}"); }

    public void Load(UsageOption? key, byte actions)
    {
        Key = key;
        for (var i = 0; i < 4; i++) SetCell(i, actions >> 2 * i & 3);
    }
}
