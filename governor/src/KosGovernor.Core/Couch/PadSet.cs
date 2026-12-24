namespace KosGovernor.Core;

/// <summary>
/// Every controller couch mode listens to, as one: the PlayStation ones (read by HID) in slots 0 to 3 and XInput's in 4 to 7. Each has
/// its own logo button and navigation keys (<see cref="GuideButton"/>, <see cref="PadNavigator"/>); the one whose key was taken last
/// is the controller in use, whose icons and battery the app shows.
///
/// A program that shows a PlayStation controller to games as an Xbox one (Steam does) makes one controller appear twice, here and in
/// XInput, and every press would count twice. So a key another controller gave within <see cref="SameMs"/> is taken as the same press
/// seen again: it is dropped, and doesn't make its controller the one in use. The PlayStation slots are read first, so of the two
/// the real controller is the one that counts.
/// shortcut: told by time alone, so two people pressing the same button on two controllers within SameMs count once, and a copy that
/// lags longer counts twice; upgrade when there is a documented way to tell which device an XInput slot is.
/// </summary>
public sealed class PadSet(IPadSource playStation, IPadSource xinput)
{
    public const int PlayStationSlots = 4, Slots = 8, SameMs = 150;
    /// <summary>The logo button's tap and its hold, each deduplicated like a key: their places after <see cref="PadKey"/>'s.</summary>
    static readonly int Logo = Enum.GetValues<PadKey>().Length, Held = Logo + 1;

    readonly GuideButton?[] _guide = new GuideButton?[Slots];
    readonly PadNavigator[] _nav = [.. Enumerable.Range(0, Slots).Select(_ => new PadNavigator())];
    readonly bool[] _connected = new bool[Slots];
    readonly List<PadKey> _one = [];
    readonly long[] _keyAt = new long[Held + 1];
    readonly int[] _keyPad = [.. Enumerable.Repeat(-1, Held + 1)];
    int _last = -1;

    /// <summary>The logo button's hold time and the fallback combination; no logo button is listened to before this. With
    /// <paramref name="capture"/> the PlayStation controllers' capture button is listened to too, with the same hold time.</summary>
    public void Configure(int holdMs, CouchCombo combo, bool capture = false)
    {
        for (var slot = 0; slot < Slots; slot++) _guide[slot] = new GuideButton(holdMs, combo);
        for (var slot = 0; slot < PlayStationSlots; slot++) _capture[slot] = capture ? new CaptureButton(holdMs) : null;
    }

    readonly CaptureButton?[] _capture = new CaptureButton?[PlayStationSlots];

    /// <summary>What a capture button did in the last <see cref="Poll"/>: tapped (a screenshot), or held (the replay's clip). Heard
    /// in front of anything, like the logo button.</summary>
    public GuideEvent Captured { get; private set; }

    /// <summary>One is connected, as the last <see cref="Poll"/> found.</summary>
    public bool Any { get; private set; }

    /// <summary>The controller in use: the one whose key was taken last while it stays connected, else the first connected (a
    /// PlayStation one first); -1: none.</summary>
    public int InUse => _last >= 0 && _connected[_last] ? _last : Array.IndexOf(_connected, true);

    public bool PlayStation => InUse is >= 0 and < PlayStationSlots;

    /// <summary>XInput's level of the controller in use (<see cref="IPadSource.Battery"/>).</summary>
    public int Battery => InUse is >= 0 and var slot ? Source(slot).Battery(slot % PlayStationSlots) : -1;

    /// <summary>The percentage of the controller in use, when it says one (<see cref="IPadSource.Percent"/>).</summary>
    public int Percent => InUse is >= 0 and var slot ? Source(slot).Percent(slot % PlayStationSlots) : -1;

    /// <summary>The controller test is open: every button is under test, so no key is handed on, and the logo and capture buttons
    /// do nothing.</summary>
    public bool Testing { get; set; }

    /// <summary>The whole last reading of the controller in use (<see cref="IPadSource.Sample"/>).</summary>
    public KosToolbox.Core.Latency.PadSample? Sample => InUse is >= 0 and var slot ? Source(slot).Sample(slot % PlayStationSlots) : null;

    IPadSource Source(int slot) => slot < PlayStationSlots ? playStation : xinput;

    /// <summary>
    /// Reads the connected controllers, and every slot when <paramref name="rescan"/> (the slow look, every two seconds). Appends the
    /// keys to hand on, only while <paramref name="forward"/> (the app's window in front, or the overlay open). Returns what the logo
    /// button did: tapped, or held for its time.
    /// </summary>
    public GuideEvent Poll(long nowMs, bool rescan, bool forward, List<PadKey> keys)
    {
        if (rescan)
        {
            playStation.Scan();
            xinput.Scan();
        }
        var logo = GuideEvent.None;
        Captured = GuideEvent.None;
        Any = false;
        for (var slot = 0; slot < Slots; slot++)
        {
            if (!_connected[slot] && !rescan) continue;
            if (!Source(slot).Read(slot % PlayStationSlots, out var state))
            {
                if (_connected[slot]) { _connected[slot] = false; _guide[slot]?.Reset(); _nav[slot].Reset(); if (slot < PlayStationSlots) _capture[slot]?.Reset(); }
                continue;
            }
            (_connected[slot], Any) = (true, true);
            if (_guide[slot]?.Update(nowMs, state.Buttons) is { } did and not GuideEvent.None && Take(nowMs, slot, did == GuideEvent.Tap ? Logo : Held)) logo = did;
            if (slot < PlayStationSlots && _capture[slot]?.Update(nowMs, state.Buttons) is { } shot and not GuideEvent.None) Captured = shot;
            if (!forward || Testing) { _nav[slot].Reset(); continue; } // what is held when the app or the overlay comes to the front is not a press
            _one.Clear();
            _nav[slot].Update(nowMs, state, _one);
            foreach (var key in _one) if (Take(nowMs, slot, (int)key)) keys.Add(key);
        }
        if (Testing) (logo, Captured) = (GuideEvent.None, GuideEvent.None); // the test's own: it shows the buttons and leaves by them
        return logo;
    }

    /// <summary>False: another controller gave this key within <see cref="SameMs"/> (the same press, seen twice).</summary>
    bool Take(long nowMs, int slot, int key)
    {
        if (_keyPad[key] >= 0 && _keyPad[key] != slot && nowMs - _keyAt[key] <= SameMs) return false;
        (_keyAt[key], _keyPad[key], _last) = (nowMs, slot, slot);
        return true;
    }

    /// <summary>A logo or capture press that is down now counts for nothing: it began while the buttons were under test.</summary>
    public void IgnoreHeld()
    {
        foreach (var guide in _guide) guide?.Reset();
        foreach (var capture in _capture) capture?.Reset();
    }

    /// <summary>What is held now is no press for the app that comes next.</summary>
    public void Release()
    {
        foreach (var nav in _nav) nav.Reset();
    }
}
