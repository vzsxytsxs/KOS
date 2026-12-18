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

    /// <summary>The program Steam runs beside a game it started while its own overlay is on for that game (32- and 64-bit games).</summary>
    static readonly string[] SteamOverlayPrograms = ["gameoverlayui.exe", "gameoverlayui64.exe"];

    /// <summary>Steam's overlay is on for a game of this session: all that shows from outside the game is that its program runs there
    /// (the overlay itself is drawn inside the game, where KOS never looks).</summary>
    public static bool SteamOverlay(IEnumerable<ProcessEntry> processes, int session) =>
        processes.Any(p => p.SessionId == session && SteamOverlayPrograms.Contains(p.Name, StringComparer.OrdinalIgnoreCase));

    /// <summary>Steam answers the logo button too: said once ever, the first time the overlay opens while Steam's is on for a game.
    /// Once said, the look for Steam's overlay isn't made again.</summary>
    public static bool SteamNotice(bool saidBefore, Func<bool> steamOverlay) => !saidBefore && steamOverlay();

    /// <summary>Windows' Game Bar answers the same button: the notice about it shows once per opening by the button, when the Game Bar
    /// is showing right after.</summary>
    public static bool GameBarNotice(bool openedByButton, bool gameBarShowing, bool shownThisOpening) =>
        openedByButton && gameBarShowing && !shownThisOpening;
}
