namespace KosGovernor.Core;

/// <summary>
/// "Close the game" from the couch: it only asks the game to close. After <see cref="TimeoutMs"/> still alive, the app offers to force
/// it; only that offer, taken while the game is alive, ends the process, and never while Windows reports a program in exclusive full
/// screen (a game killed there once hung this PC's GPU). Pure; the caller posts the close message and ends the process.
/// </summary>
public sealed class GameClose
{
    public const int TimeoutMs = 10_000;

    public enum Step { None, Ask, Closed, TimedOut, Kill, RefusedFullScreen }

    enum Phase { Idle, Asked, Offer, Killed }

    Phase _phase;
    long _askedAt;

    /// <summary>The "force" offer is on.</summary>
    public bool TimedOutNow => _phase == Phase.Offer;

    /// <summary>Ask, or None when no game runs or a request is already under way (asked, offered or killed).</summary>
    public Step Request(long nowMs, bool gameRunning)
    {
        if (!gameRunning || _phase != Phase.Idle) return Step.None;
        (_phase, _askedAt) = (Phase.Asked, nowMs);
        return Step.Ask;
    }

    /// <summary>Closed once when the game ended after an Ask (after TimedOut or Kill too); TimedOut once after the wait; else None.
    /// After a Kill whose process stays alive nothing more comes: the caller calls <see cref="Reset"/>.</summary>
    public Step Tick(long nowMs, bool gameAlive)
    {
        if (_phase == Phase.Idle) return Step.None;
        if (!gameAlive) { _phase = Phase.Idle; return Step.Closed; }
        if (_phase == Phase.Asked && nowMs - _askedAt >= TimeoutMs) { _phase = Phase.Offer; return Step.TimedOut; }
        return Step.None;
    }

    /// <summary>Only while the offer is on and the game alive: RefusedFullScreen (the offer stays) or Kill; otherwise None.</summary>
    public Step Force(long nowMs, bool gameAlive, bool exclusiveFullScreen)
    {
        if (_phase != Phase.Offer || !gameAlive) return Step.None;
        if (exclusiveFullScreen) return Step.RefusedFullScreen;
        _phase = Phase.Killed;
        return Step.Kill;
    }

    public void Reset() => _phase = Phase.Idle;
}
