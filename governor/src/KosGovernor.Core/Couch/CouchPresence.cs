namespace KosGovernor.Core;

/// <summary>
/// Couch mode on "only with a controller connected" (<see cref="CouchSettings.PadOnly"/>): whether KosCouch.exe runs. It is needed
/// while a controller is connected or couch mode is open, and it stays for <see cref="LingerMs"/> after the last moment it was needed:
/// a controller that drops out (its battery, its own sleep, out of reach) and comes back finds couch mode as it left it. A tap of the
/// logo button seen while the app is closed or still starting is kept for <see cref="TapMs"/>, for when the app is ready: the
/// controller just picked up opens couch mode with that press. The Start menu shortcut's request, which also starts the app, is kept
/// the same way. Pure; time comes only from the caller's <c>nowMs</c>.
/// </summary>
public sealed class CouchPresence
{
    public const int LingerMs = 10 * 60_000, TapMs = 5_000;

    long? _neededAt, _tapAt;
    bool _tapByButton;

    /// <summary>The rule both of the round's questions share. True: the app runs, needed now or within the time after it was.</summary>
    public bool Wanted(long nowMs, bool needed)
    {
        if (needed) _neededAt = nowMs;
        return _neededAt is { } at && nowMs - at < LingerMs;
    }

    /// <summary>The round's question with no app running (closed, or one that ended by itself): true starts it. For a controller
    /// connected or the Start menu shortcut's request, and for neither while it is still kept.</summary>
    public bool Starts(long nowMs, bool connected, bool asked) => Wanted(nowMs, connected || asked);

    /// <summary>The round's question with the app running and ready: false closes it. It stays while a controller is connected or
    /// couch mode is open (it is used with the keyboard and the mouse too), and for the time it is kept after the last of them.</summary>
    public bool Stays(long nowMs, bool connected, bool couchOpen) => Wanted(nowMs, connected || couchOpen);

    /// <summary>For the log, when the app isn't wanted. True: it was needed and the time after that ran out. False: nothing has
    /// needed it since the switch was moved to this choice.</summary>
    public bool Waited => _neededAt is not null;

    /// <summary>The logo button was tapped with no app ready to be told; or, not <paramref name="byButton"/>, the Start menu shortcut
    /// asked for couch mode with the app closed.</summary>
    public void Tapped(long nowMs, bool byButton = true) => (_tapAt, _tapByButton) = (nowMs, byButton);

    /// <summary>The app is ready: true once, when a tap was kept and is recent enough to still be meant.</summary>
    public bool TakeTap(long nowMs, out bool byButton)
    {
        var kept = _tapAt is { } at && nowMs - at <= TapMs;
        byButton = _tapByButton;
        _tapAt = null;
        return kept;
    }

    /// <summary>The switch was moved to or from this choice: nothing of before carries over.</summary>
    public void Reset() => (_neededAt, _tapAt) = (null, null);
}
