namespace KosGovernor.Core;

/// <summary>
/// Couch mode on "only with a controller connected" (<see cref="CouchSettings.PadOnly"/>): whether KosCouch.exe runs. It is needed
/// while a controller is connected or couch mode is open, and it stays for <see cref="LingerMs"/> after the last moment it was needed:
/// a controller that drops out (its battery, its own sleep, out of reach) and comes back finds couch mode as it left it. A tap of the
/// logo button seen while the app is closed or still starting is kept for <see cref="TapMs"/>, for when the app is ready: the
/// controller just picked up opens couch mode with that press. Pure; time comes only from the caller's <c>nowMs</c>.
/// </summary>
public sealed class CouchPresence
{
    public const int LingerMs = 10 * 60_000, TapMs = 5_000;

    long? _neededAt, _tapAt;

    /// <summary>True: the app runs. <paramref name="needed"/>: a controller is connected, or couch mode is open.</summary>
    public bool Wanted(long nowMs, bool needed)
    {
        if (needed) _neededAt = nowMs;
        return _neededAt is { } at && nowMs - at < LingerMs;
    }

    /// <summary>The logo button was tapped with no app ready to be told.</summary>
    public void Tapped(long nowMs) => _tapAt = nowMs;

    /// <summary>The app is ready: true once, when a tap was kept and is recent enough to still be meant.</summary>
    public bool TakeTap(long nowMs)
    {
        var kept = _tapAt is { } at && nowMs - at <= TapMs;
        _tapAt = null;
        return kept;
    }

    /// <summary>The switch was moved to or from this choice: nothing of before carries over.</summary>
    public void Reset() => (_neededAt, _tapAt) = (null, null);
}
