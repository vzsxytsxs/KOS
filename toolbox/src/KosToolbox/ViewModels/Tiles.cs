using System.Windows.Input;

namespace KosToolbox.ViewModels;

/// <summary>
/// A summary figure at the top of a diagnostic page (layout system): a key, a big value, one line under it. Warning colors the value;
/// ToolTip carries what doesn't fit; Command (optional) makes the tile a button (KOS state filters its list with it).
/// </summary>
public sealed record SummaryTile(string Key, string Value, string Detail, bool Warning = false, string? ToolTip = null)
{
    public ICommand? Command { get; init; }
    public object? Parameter { get; init; }
    public override string ToString() => $"{Key}: {Value}"; // what UI Automation reads for the tile
    public bool Muted { get; init; }
    public bool IsSelected { get; init; }
}
