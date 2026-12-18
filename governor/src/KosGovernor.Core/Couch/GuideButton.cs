namespace KosGovernor.Core;

public enum GuideEvent { None, Tap, Hold }

/// <summary>
/// The logo button of one controller, polled: a short tap fires when the finger leaves, a hold fires when the time passes without waiting
/// for the release, and one never fires the other. The fallback combination (for when the logo button can't be read) does what the tap
/// does after <see cref="ComboMs"/> held. A press that began before we were listening is not ours: it is ignored until released once.
/// Time comes only from the caller's <c>nowMs</c>.
/// </summary>
public sealed class GuideButton(int holdMs, CouchCombo combo)
{
    public const int ComboMs = 1000;

    readonly PadButtons _mask = combo switch
    {
        CouchCombo.ViewMenu => PadButtons.View | PadButtons.Menu,
        CouchCombo.Sticks => PadButtons.LeftStick | PadButtons.RightStick,
        _ => PadButtons.None,
    };

    bool _started, _ignoreGuide, _ignoreCombo, _holdFired, _comboFired;
    long? _guideSince, _comboSince;

    public GuideEvent Update(long nowMs, PadButtons buttons)
    {
        var guide = (buttons & PadButtons.Guide) != 0;
        var all = _mask != PadButtons.None && (buttons & _mask) == _mask;
        if (!_started) (_started, _ignoreGuide, _ignoreCombo) = (true, guide, all);

        var ev = GuideEvent.None;
        if (_ignoreGuide) _ignoreGuide = guide;
        else if (guide)
        {
            _guideSince ??= nowMs;
            if (!_holdFired && nowMs >= _guideSince + holdMs) { _holdFired = true; ev = GuideEvent.Hold; }
        }
        else if (_guideSince is not null)
        {
            // The release after a hold gives nothing. A release first seen at or after t0 + holdMs with no Hold fired (a late poll) is
            // still a Tap: no poll ever saw the hold.
            if (!_holdFired) ev = GuideEvent.Tap;
            (_guideSince, _holdFired) = (null, false);
        }

        var comboEv = GuideEvent.None;
        if (_ignoreCombo) _ignoreCombo = all;
        else if (_comboFired) _comboFired = (buttons & _mask) != 0; // nothing more until all its buttons were released
        else if (all)
        {
            _comboSince ??= nowMs;
            if (nowMs >= _comboSince + ComboMs) { (_comboFired, _comboSince) = (true, null); comboEv = GuideEvent.Tap; }
        }
        else _comboSince = null;

        return ev != GuideEvent.None ? ev : comboEv; // the logo button wins; a combination firing in that same poll is consumed
    }

    public void Reset() => (_started, _ignoreGuide, _ignoreCombo, _holdFired, _comboFired, _guideSince, _comboSince) = (false, false, false, false, false, null, null);
}
