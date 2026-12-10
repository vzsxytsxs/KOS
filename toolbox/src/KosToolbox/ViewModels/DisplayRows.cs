using System.Globalization;
using System.Windows;
using System.Windows.Input;
using KosToolbox.Core.Display;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>A descriptor of the base block in CRU's "Detailed resolutions" list.</summary>
public sealed record DescriptorRow(EdidDescriptor Descriptor, string Text)
{
    public bool IsTiming => Descriptor.Kind == DescriptorKind.Timing;
    public override string ToString() => Text; // UI Automation names a list's item by this
}

public sealed record StandardRow(int Index, StandardTiming Timing)
{
    public string Text => Timing.ToString();
    public override string ToString() => Text;
}

/// <summary>Established resolutions of one size (CRU groups them: 640x480 (4:3) with 60/72/75 Hz...).</summary>
public sealed record EstablishedGroup(string Title, IReadOnlyList<BitItem> Items);

/// <summary>Monitor in the top list; the label gets "(unsaved)" when there are pending edits.</summary>
public sealed class MonitorChoice(string key, string label) : ObservableObject
{
    string _label = label;
    public string Key { get; } = key;
    public string BaseLabel { get; } = label;
    public string Label { get => _label; set => Set(ref _label, value); }
    public override string ToString() => Label;
}

/// <summary>Audio format (bitstream) of the EDID audio block.</summary>
public sealed class AudioFormatItem(int code, string label, DisplayPageViewModel owner) : ObservableObject
{
    bool _on;
    public int Code { get; } = code;
    public string Label { get; } = label;
    public bool IsOn
    {
        get => _on;
        set { if (_on != value) owner.SetAudioFormat(this, value); }
    }
    internal void Show(bool on) { _on = on; Raise(nameof(IsOn)); }
}

/// <summary>Rectangle of a monitor in the layout (drawing coordinates); draggable.</summary>
public sealed class ArrangeItem(WinDisplay display, DisplayPageViewModel owner) : ObservableObject, IChartPoint
{
    double _left, _top, _width, _height;
    bool _isSelected;
    Point? _grab;
    public WinDisplay Display { get; } = display;
    public string Number => Display.Number.ToString();
    public string Name => Display.Name + (Display.Primary ? Txt.DisplayPrimaryDash : "");
    public string Mode => $"{Display.Width} x {Display.Height} - {Display.Hz} Hz";
    public double Left { get => _left; set => Set(ref _left, value); }
    public double Top { get => _top; set => Set(ref _top, value); }
    public double Width { get => _width; set => Set(ref _width, value); }
    public double Height { get => _height; set => Set(ref _height, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public void DragStart() { _grab = null; owner.SelectedArrange = this; }
    public void DragTo(double x, double y)
    {
        _grab ??= new Point(x - Left, y - Top);
        Left = x - _grab.Value.X;
        Top = y - _grab.Value.Y;
    }
    public void DragEnd() { if (_grab is not null) owner.DropArrange(this); _grab = null; }
}
