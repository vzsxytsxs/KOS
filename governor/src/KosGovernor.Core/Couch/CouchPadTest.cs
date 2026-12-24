using System.Globalization;
using KosToolbox.Core.Latency;
using Sample = KosToolbox.Core.Latency.PadButtons;

namespace KosGovernor.Core;

/// <summary>
/// The controller test of couch mode (phase 26d), on the controller in use: the toolbox's own test (<see cref="ControllerTest"/>:
/// the same samples, the same resting-stick measure) with the engine reading and the app drawing. For the first
/// <see cref="ControllerTest.RestMs"/> the sticks are left alone and their rest is measured (where they sit, how far they wander,
/// the dead zone that would cover it); from then on, as before, the app is told where the sticks and triggers are and which buttons
/// are down, <see cref="LiveMs"/> apart. Every button is under test, so none of them leaves it but B held for <see cref="LeaveMs"/> and
/// the logo button pressed twice: its first press only shows as tested.
/// </summary>
public sealed class CouchPadTest
{
    public const int LiveMs = 50, LeaveMs = 1500;

    readonly List<(double X, double Y)> _left = [], _right = [];
    long _since = -1, _liveAt, _held = -1;
    bool _rested, _logo;
    int _logoPresses;
    Sample _down; // every button seen down since the last live line: a short press still lights up

    /// <summary>One reading of the controller: the lines for the app. <paramref name="done"/>: the test is over (B held long enough, or the
    /// logo button let go a second time).</summary>
    public List<string> Step(PadSample s, long nowMs, out bool done)
    {
        var lines = new List<string>();
        if (_since < 0) _since = nowMs;
        if (!_rested)
        {
            _left.Add((s.Lx, s.Ly));
            _right.Add((s.Rx, s.Ry));
            if (nowMs - _since >= ControllerTest.RestMs)
            {
                _rested = true;
                lines.Add(Rest(ControllerTest.Rest(_left), ControllerTest.Rest(_right)));
            }
        }
        _down |= s.Buttons;
        if (nowMs >= _liveAt)
        {
            _liveAt = nowMs + LiveMs;
            lines.Add(Live(s with { Buttons = _down }));
            _down = Sample.None;
        }
        // counted on the release, so the test is still open when the engine sees the tap and drops it
        var logo = (s.Buttons & Sample.Home) != 0;
        if (_logo && !logo) _logoPresses++;
        _logo = logo;
        _held = (s.Buttons & Sample.B) == 0 ? -1 : _held < 0 ? nowMs : _held;
        done = _held >= 0 && nowMs - _held >= LeaveMs || _logoPresses >= 2;
        return lines;
    }

    /// <summary>Where the sticks and the triggers are, in thousandths (sticks -1000 to 1000, up and right positive; triggers 0 to
    /// 1000), and the buttons that are down (the toolbox's <see cref="Sample"/> bits).</summary>
    public static string Live(PadSample s) => string.Join('\t', "padtest", Mille(s.Lx), Mille(s.Ly), Mille(s.Rx), Mille(s.Ry), Mille(s.L2), Mille(s.R2),
        ((uint)s.Buttons).ToString(CultureInfo.InvariantCulture));

    /// <summary>Each stick at rest, in thousandths: where it sits (x, y), the farthest it went from the centre, the suggested dead zone.</summary>
    public static string Rest(StickRest left, StickRest right) => string.Join('\t', "padrest",
        Mille(left.MeanX), Mille(left.MeanY), Mille(left.MaxRadius), Mille(left.SuggestedDeadZone),
        Mille(right.MeanX), Mille(right.MeanY), Mille(right.MaxRadius), Mille(right.SuggestedDeadZone));

    static string Mille(double v) => ((int)Math.Round(Math.Clamp(double.IsNaN(v) ? 0 : v, -1, 1) * 1000)).ToString(CultureInfo.InvariantCulture);
}
