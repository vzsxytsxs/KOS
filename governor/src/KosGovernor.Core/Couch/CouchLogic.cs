namespace KosGovernor.Core;

/// <summary>What the engine does with the logo button. <see cref="Forward"/> hands it to the app, which decides (for a tap: a notice,
/// back to the game, or close; for a hold: it says what a hold is for). <see cref="Overlay"/>: the quick panel opens over the game in
/// front; <see cref="CloseOverlay"/>: it closes.</summary>
public enum CouchAction { None, Open, Front, Forward, Overlay, CloseOverlay }

/// <summary>The couch as the engine sees it at the press: switched on, its window open, that window in front; a game's window in front;
/// the quick panel open.</summary>
public readonly record struct CouchScene(bool Enabled, bool Shown, bool InFront, bool GameInFront = false, bool Overlay = false);

/// <summary>The logo button's meaning (pure; the host acts on it).</summary>
public static class CouchLogic
{
    /// <summary>The quick panel open: it closes. Otherwise, closed: open (over a game too; the game stays open behind). Behind another
    /// window: to the front. In front: the app's.</summary>
    public static CouchAction OnTap(CouchScene s) =>
        !s.Enabled ? CouchAction.None
        : s.Overlay ? CouchAction.CloseOverlay
        : !s.Shown ? CouchAction.Open
        : s.InFront ? CouchAction.Forward
        : CouchAction.Front;

    /// <summary>The quick panel open: it closes, as with a tap. Couch mode in front: the app's (it says a hold is for a game). A game in
    /// front: the quick panel opens over it as the overlay. Anything else in front: nothing.</summary>
    public static CouchAction OnHold(CouchScene s) =>
        !s.Enabled ? CouchAction.None
        : s.Overlay ? CouchAction.CloseOverlay
        : s.InFront ? CouchAction.Forward
        : s.GameInFront ? CouchAction.Overlay
        : CouchAction.None;

    /// <summary>Windows' Game Bar answers the same button: the notice about it shows once per opening by the button, when the Game Bar
    /// is showing right after.</summary>
    public static bool GameBarNotice(bool openedByButton, bool gameBarShowing, bool shownThisOpening) =>
        openedByButton && gameBarShowing && !shownThisOpening;
}
