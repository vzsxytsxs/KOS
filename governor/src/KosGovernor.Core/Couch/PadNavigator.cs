namespace KosGovernor.Core;

public enum PadKey { Up, Down, Left, Right, A, B, X, Y, LB, RB }

/// <summary>
/// A controller's buttons and directions as the couch app's navigation keys: the face and shoulder buttons once on the down edge; a
/// direction (D-pad, else the left stick with hysteresis, no diagonals) at once, again after <see cref="FirstRepeatMs"/>, then every
/// <see cref="RepeatMs"/>. Whatever is already held when it starts listening is ignored until released (the app may come to the front
/// under a held button).
/// </summary>
public sealed class PadNavigator
{
    public const int FirstRepeatMs = 400, RepeatMs = 110;
    public const short StickOn = 16000, StickOff = 11000;

    static readonly (PadButtons Button, PadKey Key)[] Edges =
        [(PadButtons.A, PadKey.A), (PadButtons.B, PadKey.B), (PadButtons.X, PadKey.X), (PadButtons.Y, PadKey.Y), (PadButtons.LB, PadKey.LB), (PadButtons.RB, PadKey.RB)];

    bool _started, _ignoreDir;
    PadButtons _prev, _ignored;
    PadKey? _stick, _dir;
    long _next;

    /// <summary>Appends this poll's keys: the direction first, then the buttons in <see cref="PadKey"/> order.</summary>
    public void Update(long nowMs, PadState state, List<PadKey> keys)
    {
        _stick = Stick(state.LX, state.LY, _stick);
        var dir = DPad(state.Buttons, _dir) ?? _stick;
        if (!_started) (_started, _ignored, _ignoreDir, _prev) = (true, state.Buttons, dir is not null, state.Buttons);

        if (_ignoreDir) _ignoreDir = dir is not null;
        else if (dir != _dir) { if (dir is { } d) { keys.Add(d); _next = nowMs + FirstRepeatMs; } }
        else if (dir is { } d && nowMs >= _next)
        {
            keys.Add(d);
            _next += RepeatMs;
            if (_next <= nowMs) _next = nowMs + RepeatMs; // a late poll gives one key, never a burst
        }
        _dir = _ignoreDir ? null : dir;

        _ignored &= state.Buttons;
        var down = state.Buttons & ~_prev & ~_ignored;
        foreach (var (button, key) in Edges) if ((down & button) != 0) keys.Add(key);
        _prev = state.Buttons;
    }

    public void Reset() => (_started, _ignoreDir, _prev, _ignored, _stick, _dir, _next) = (false, false, PadButtons.None, PadButtons.None, null, null, 0);

    /// <summary>The D-pad's direction; opposite bits cancel. On a diagonal the direction already held stays, else the vertical one.</summary>
    internal static PadKey? DPad(PadButtons b, PadKey? current)
    {
        PadKey? v = (b & (PadButtons.Up | PadButtons.Down)) switch { PadButtons.Up => PadKey.Up, PadButtons.Down => PadKey.Down, _ => null };
        PadKey? h = (b & (PadButtons.Left | PadButtons.Right)) switch { PadButtons.Left => PadKey.Left, PadButtons.Right => PadKey.Right, _ => null };
        return v is not null && h is not null ? (current == h ? h : v) : v ?? h;
    }

    /// <summary>The stick's direction: on past <see cref="StickOn"/>, off under <see cref="StickOff"/>, the larger axis only (LY up).</summary>
    internal static PadKey? Stick(short lx, short ly, PadKey? current)
    {
        int ax = Math.Abs((int)lx), ay = Math.Abs((int)ly); // widened: |short.MinValue| doesn't fit a short
        if (Math.Max(ax, ay) < (current is null ? StickOn + 1 : StickOff)) return null;
        var vertical = ay > ax || (ay == ax && current is not (PadKey.Left or PadKey.Right));
        return vertical ? (ly > 0 ? PadKey.Up : PadKey.Down) : (lx > 0 ? PadKey.Right : PadKey.Left);
    }
}
