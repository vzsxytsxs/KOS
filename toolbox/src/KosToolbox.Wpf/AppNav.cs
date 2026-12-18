using System.ComponentModel;

namespace KosToolbox.ViewModels;

/// <summary>An entry of a KOS app's side bar (<see cref="Views.AppWindow"/>): the row's name and icon, and the page it shows.</summary>
public sealed class AppNavEntry(string key, string title, string glyph, PageViewModel page) : ObservableObject
{
    string? _count;

    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    /// <summary>Two entries may show the same page (KOS Firewall's six are one page that knows which is open).</summary>
    public PageViewModel Page { get; } = page;
    /// <summary>A number at the row's right (how many rules it lists); null = none.</summary>
    public string? Count { get => _count; set => Set(ref _count, value); }
}

/// <summary>
/// A KOS app whose window has more than one side bar entry (KOS Firewall's six, KOS Builder's two): implemented by the page the app
/// starts with. A page without it is the window's only entry.
/// </summary>
public interface IAppNav : INotifyPropertyChanged
{
    IReadOnlyList<AppNavEntry> Entries { get; }
    /// <summary>The entry that is open; a change is raised as a property change, whoever made it.</summary>
    AppNavEntry Selected { get; set; }
}

/// <summary>A step of a line of steps (KOS Builder's four, the first-boot assistant's pages): behind, the one in hand, or ahead.</summary>
public sealed class StepItem(string title) : ObservableObject
{
    bool _done, _current;

    public string Title { get; } = title;
    public override string ToString() => Title;   // what UI Automation reads for the step
    public bool IsDone { get => _done; private set => Set(ref _done, value); }
    public bool IsCurrent { get => _current; private set => Set(ref _current, value); }

    /// <summary>Marks a line of steps for the step in hand (an index outside the line: before it none is done, after it all are).</summary>
    public static void Mark(IReadOnlyList<StepItem> steps, int current)
    {
        for (var i = 0; i < steps.Count; i++) (steps[i].IsDone, steps[i].IsCurrent) = (i < current, i == current);
    }
}
