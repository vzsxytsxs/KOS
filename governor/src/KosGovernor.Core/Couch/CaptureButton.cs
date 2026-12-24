namespace KosGovernor.Core;

/// <summary>
/// A PlayStation controller's capture button (Share on a DualShock 4, Create on a DualSense; couch mode reads it as
/// <see cref="PadButtons.View"/>), polled like the logo button (<see cref="GuideButton"/>): a short tap fires when the finger leaves
/// (a screenshot), a hold fires when the logo button's hold time passes (the replay's clip), one never fires the other. Menu pressed
/// while it is down makes it the View + Menu combination instead: nothing fires for that press. A press that began before we were
/// listening is ignored until released. Time comes only from the caller's <c>nowMs</c>.
/// </summary>
public sealed class CaptureButton(int holdMs)
{
    bool _started, _ignore, _fired;
    long? _since;

    public GuideEvent Update(long nowMs, PadButtons buttons)
    {
        var down = (buttons & PadButtons.View) != 0;
        if (!_started) (_started, _ignore) = (true, down);
        if (_ignore) { _ignore = down; return GuideEvent.None; }
        if (down)
        {
            if ((buttons & PadButtons.Menu) != 0) { (_ignore, _since, _fired) = (true, null, false); return GuideEvent.None; } // the combination
            _since ??= nowMs;
            if (!_fired && nowMs >= _since + holdMs) { _fired = true; return GuideEvent.Hold; }
            return GuideEvent.None;
        }
        if (_since is null) return GuideEvent.None;
        var tap = !_fired;
        (_since, _fired) = (null, false);
        return tap ? GuideEvent.Tap : GuideEvent.None;
    }

    public void Reset() => (_started, _ignore, _fired, _since) = (false, false, false, null);
}
