namespace KosToolbox.ViewModels;

/// <summary>An option of a segmented control or a list.</summary>
public sealed class OptionItem(string key, string label) : ObservableObject
{
    bool _isSelected;
    public string Key { get; } = key;
    public string Label { get; } = label;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    // Lists without an item template show ToString(); the class name must never appear.
    public override string ToString() => Label;
}
