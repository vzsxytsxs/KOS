using System.Windows.Input;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>One area of What's new as the window shows it: its screenshot (shipped in Assets/WhatsNew) and texts.</summary>
public sealed class WhatsNewAreaViewModel(WhatsNew.Area area)
{
    public string Title => area.Title;
    public string Glyph => area.Glyph;
    public string Text => area.Text;
    public IReadOnlyList<string> Items => area.Items;
    public string Image => $"pack://application:,,,/KosToolbox;component/Assets/WhatsNew/{area.Key}.png";
    public string ImageName => Txt.WhatsNewImageName(area.Title);
}

/// <summary>
/// What's new: a list of areas on the left, the chosen one's screenshot and changes on the right, Previous/Next through them. It opens by itself once
/// per newer content (<see cref="Due"/>) and again from Settings › About.
/// </summary>
public sealed class WhatsNewViewModel : ObservableObject
{
    WhatsNewAreaViewModel _selected;

    public WhatsNewViewModel()
    {
        Areas = WhatsNew.Areas.Select(a => new WhatsNewAreaViewModel(a)).ToList();
        _selected = Areas[0];
        PreviousCommand = new RelayCommand(() => Move(-1), () => Index > 0);
    }

    /// <summary>
    /// Whether this start of KOS Toolbox shows What's new by itself, marking it seen (the caller saves the settings) before it shows, so a second start
    /// or a crash never shows it twice. A fresh install (the first-boot assistant's own start) only marks it: that user never had the older KOS.
    /// </summary>
    public static bool Due(AppSettings settings, bool freshInstall)
    {
        if (!WhatsNew.IsNewFor(settings.WhatsNewSeen)) return false;
        settings.WhatsNewSeen = WhatsNew.Release;
        return !freshInstall;
    }

    /// <summary>
    /// The start's decision (App): the first-boot assistant's start only marks it (a fresh install); a start with arguments (KOS Start's --page/--item,
    /// the engine's --equalizer) neither shows nor marks it, so it waits for a plain start; a plain start shows it when it is <see cref="Due"/>.
    /// </summary>
    public static bool AtStart(string[] args, AppSettings settings, bool firstBoot) =>
        firstBoot ? Due(settings, freshInstall: true) : args.Length == 0 && Due(settings, freshInstall: false);

    public string Title => Txt.WhatsNewTitle;
    public string Subtitle => Txt.WhatsNewSubtitle;
    public string PreviousText => Txt.WhatsNewPrevious;
    public List<WhatsNewAreaViewModel> Areas { get; }

    public WhatsNewAreaViewModel Selected
    {
        get => _selected;
        set
        {
            if (value is null || !Set(ref _selected, value)) return;
            Raise(nameof(Index)); Raise(nameof(Position)); Raise(nameof(IsLast)); Raise(nameof(NextText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public int Index => Areas.IndexOf(_selected) is var i and >= 0 ? i : 0;
    public string Position => Txt.WhatsNewPosition(Index + 1, Areas.Count);
    public bool IsLast => Index == Areas.Count - 1;
    /// <summary>Next, or Done on the last area (the window closes then).</summary>
    public string NextText => IsLast ? Txt.WhatsNewDone : Txt.WhatsNewNext;
    public ICommand PreviousCommand { get; }

    /// <summary>The next area; false on the last one (nothing moves: the window closes).</summary>
    public bool Next()
    {
        if (IsLast) return false;
        Move(1);
        return true;
    }

    public void Move(int by) => Selected = Areas[Math.Clamp(Index + by, 0, Areas.Count - 1)];
}
