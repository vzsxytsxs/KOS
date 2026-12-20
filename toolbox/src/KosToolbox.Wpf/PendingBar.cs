using System.Windows.Input;

namespace KosToolbox.Wpf;

/// <summary>
/// The bar at the foot of a page while changes wait to be applied: "N changes not applied", Discard, Apply (Themes/Base.xaml draws it,
/// the window shows the current page's). The page owns it, sets <see cref="Count"/> whenever its pending set changes and gives what
/// Apply and Discard do; with nothing pending the bar is not there. The words come from the app (its Txt). canApply greys Apply out
/// while the page can't do it (it is busy, or reading); canDiscard does the same for Discard (while Apply runs, say).
/// </summary>
public sealed class PendingBar(Func<int, string> text, string discardText, string applyText, Func<Task> apply, Action discard, Func<bool>? canApply = null,
    Func<bool>? canDiscard = null) : ObservableObject
{
    int _count;
    string? _note;

    /// <summary>How many changes wait; 0 hides the bar.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (!Set(ref _count, Math.Max(0, value))) return;
            Raise(nameof(Text));
            Raise(nameof(IsVisible));
        }
    }
    public bool IsVisible => _count > 0;
    public string Text => text(_count);
    /// <summary>What applying costs, beside the count ("The connection drops for a few seconds"); null = nothing.</summary>
    public string? Note { get => _note; set => Set(ref _note, value); }
    public string DiscardText => discardText;
    public string ApplyText => applyText;
    public ICommand ApplyCommand { get; } = new AsyncCommand(apply, canApply);
    public ICommand DiscardCommand { get; } = new RelayCommand(discard, canDiscard);
    /// <summary>A third button before Discard, for a page that has one more thing to do with what waits (Undo the last change); null = none.</summary>
    public string? ExtraText { get; init; }
    public ICommand? ExtraCommand { get; init; }
}
