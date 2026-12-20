namespace KosGovernor.Core;

/// <summary>What the engine does with a logo-button tap; <see cref="Forward"/> hands it to the app, which decides (a notice, back to
/// the game, or close).</summary>
public enum CouchAction { None, Open, Front, Forward }

/// <summary>The couch as the engine sees it at the tap: switched on, its window open, that window in front.</summary>
public readonly record struct CouchScene(bool Enabled, bool Shown, bool InFront);

/// <summary>The logo button's meaning (pure; the host acts on it).</summary>
public static class CouchLogic
{
    /// <summary>Closed: open (over a game too; the game stays open behind). Behind another window: to the front. In front: the app's.</summary>
    public static CouchAction OnTap(CouchScene s) =>
        !s.Enabled ? CouchAction.None
        : !s.Shown ? CouchAction.Open
        : s.InFront ? CouchAction.Forward
        : CouchAction.Front;

    /// <summary>Phase 26a: the hold does nothing yet (it becomes the overlay later).</summary>
    public static CouchAction OnHold(CouchScene s) => CouchAction.None;

    /// <summary>Windows' Game Bar answers the same button: the notice about it shows once per opening by the button, when the Game Bar
    /// is showing right after.</summary>
    public static bool GameBarNotice(bool openedByButton, bool gameBarShowing, bool shownThisOpening) =>
        openedByButton && gameBarShowing && !shownThisOpening;
}
