namespace KosToolbox.Core.Latency;

/// <summary>The buttons a controller test names, one bit each, the same for every kind of pad (Xbox names; PlayStation in brackets).</summary>
[Flags]
public enum PadButtons : uint
{
    None = 0,
    Up = 1 << 0, Down = 1 << 1, Left = 1 << 2, Right = 1 << 3,
    A = 1 << 4, B = 1 << 5, X = 1 << 6, Y = 1 << 7,           // cross, circle, square, triangle
    LeftShoulder = 1 << 8, RightShoulder = 1 << 9,            // L1, R1
    View = 1 << 10, Menu = 1 << 11,                           // share/create, options
    LeftStick = 1 << 12, RightStick = 1 << 13,                // L3, R3
    Home = 1 << 14, Touchpad = 1 << 15, Mute = 1 << 16,
    /// <summary>A generic pad's buttons by number: button 1 of the HID button page is this bit, button 2 the next, up to button 15.</summary>
    Extra = 1 << 17,
}

/// <summary>
/// One input report as the test reads it: when it arrived (ms from the start), the sticks from −1 to 1 (right and up are positive),
/// the triggers from 0 to 1 and the buttons held.
/// </summary>
public readonly record struct PadSample(double Ms, double Lx, double Ly, double Rx, double Ry, double L2, double R2, PadButtons Buttons);

public enum PadKind { XInput, DualShock4, DualSense, Generic }

/// <summary>The off-centre reading of a stick left alone: its average (a bias) and its furthest point, and the dead zone that hides both.</summary>
public sealed record StickRest(double MeanX, double MeanY, double MaxRadius, double SuggestedDeadZone)
{
    /// <summary>From 5 % of the travel a stick at rest moves a camera or a character: drift.</summary>
    public const double DriftRadius = 0.05;
    public bool Drifts => MaxRadius >= DriftRadius;
}

/// <summary>
/// The outer edge a stick reached in each of <see cref="ControllerTest.Sectors"/> directions: how much of the circle was covered and
/// how far the edge is from a perfect circle on average (0 % = round; a square gate reads about 16 %).
/// </summary>
public sealed record StickCircle(int SectorsReached, double CoveragePercent, double AverageErrorPercent, double MinEdge, double MaxEdge)
{
    /// <summary>Under 90 % of the directions reached, the error says little: the stick wasn't turned all the way round.</summary>
    public bool Complete => CoveragePercent >= 90;
}

/// <summary>The lowest and highest a trigger read: a worn trigger never reaches 100 % or never comes back to 0.</summary>
public sealed record TriggerRange(double Min, double Max)
{
    public bool FullTravel => Min <= 0.02 && Max >= 0.98;
}

/// <summary>
/// Controller test, read only: the sticks at rest (drift and the dead zone it needs), the sticks turned round their edge (circularity),
/// the triggers' travel, the buttons pressed and how often reports arrive (rate and its stability, the same figures as the mouse test).
/// The parsers turn the reports of the pads read byte by byte (DualShock 4, DualSense, Xbox through XInput) into <see cref="PadSample"/>.
/// </summary>
public static class ControllerTest
{
    public const int Sectors = 36;
    /// <summary>Points closer to the centre than this are the stick on its way out, not its edge.</summary>
    const double EdgeFrom = 0.5;

    /// <summary>How long the resting sticks are measured, in the toolbox's test and in couch mode's.</summary>
    public const int RestMs = 3000;

    public static StickRest Rest(IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count == 0) return new StickRest(0, 0, 0, 0);
        var max = points.Max(p => Math.Sqrt(p.X * p.X + p.Y * p.Y));
        // one percentage point past the furthest reading, rounded up to a whole percent: what games' dead zone settings take
        var deadZone = Math.Ceiling(Math.Round(max * 100, 6) + 1) / 100;
        return new StickRest(points.Average(p => p.X), points.Average(p => p.Y), max, Math.Min(deadZone, 1));
    }

    public static StickCircle Circle(IReadOnlyList<(double X, double Y)> points)
    {
        var edge = new double[Sectors];
        foreach (var (x, y) in points)
        {
            var r = Math.Sqrt(x * x + y * y);
            if (r < EdgeFrom) continue;
            var angle = Math.Atan2(y, x); // −π..π
            var sector = (int)Math.Floor((angle + Math.PI) / (2 * Math.PI) * Sectors) % Sectors;
            edge[sector] = Math.Max(edge[sector], r);
        }
        var reached = edge.Where(r => r > 0).ToList();
        if (reached.Count == 0) return new StickCircle(0, 0, double.NaN, double.NaN, double.NaN);
        return new StickCircle(reached.Count, 100.0 * reached.Count / Sectors, 100 * reached.Average(r => Math.Abs(r - 1)), reached.Min(), reached.Max());
    }

    public static TriggerRange? Trigger(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : new TriggerRange(list.Min(), list.Max());
    }

    /// <summary>Every button that was held at some point, with how many times it went down.</summary>
    public static IReadOnlyList<(PadButtons Button, int Presses)> Buttons(IReadOnlyList<PadSample> samples)
    {
        var presses = new Dictionary<PadButtons, int>();
        var held = PadButtons.None;
        foreach (var s in samples)
        {
            var down = s.Buttons & ~held;
            for (var i = 0; i < 32; i++)
                if (((uint)down & (1u << i)) != 0) presses[(PadButtons)(1u << i)] = presses.GetValueOrDefault((PadButtons)(1u << i)) + 1;
            held = s.Buttons;
        }
        return presses.OrderBy(p => (uint)p.Key).Select(p => (p.Key, p.Value)).ToList();
    }

    /// <summary>The intervals between reports, through the mouse test's statistics (median, stability within 10 %, worst).</summary>
    public static MouseStats? Rate(IReadOnlyList<PadSample> samples) =>
        MouseTest.Stats(samples.Select(s => new MouseSample(s.Ms, 0, 0)).ToList());

    // ---------- parsers ----------

    static double Stick(byte v) => Math.Clamp((v - 127.5) / 127.5, -1, 1);
    static double Axis(short v) => Math.Max(v / 32767.0, -1);

    /// <summary>The D-pad as a hat switch: 0 = up, clockwise to 7 = up-left, anything else = released.</summary>
    public static PadButtons Hat(int value) => value switch
    {
        0 => PadButtons.Up, 1 => PadButtons.Up | PadButtons.Right, 2 => PadButtons.Right, 3 => PadButtons.Down | PadButtons.Right,
        4 => PadButtons.Down, 5 => PadButtons.Down | PadButtons.Left, 6 => PadButtons.Left, 7 => PadButtons.Up | PadButtons.Left,
        _ => PadButtons.None,
    };

    /// <summary>
    /// A DualShock 4 or DualSense input report, its id at [0], or null when it isn't one of their input reports. DualShock 4: report 1
    /// (USB, and Bluetooth before the pad is switched to its full report) and 0x11 (Bluetooth, two more bytes before the data); DualSense:
    /// report 1 of 64 bytes (USB), 0x31 (Bluetooth, one more byte) and the short report 1 (Bluetooth simple mode, laid out like a DualShock 4).
    /// </summary>
    public static PadSample? ParsePlayStation(PadKind kind, ReadOnlySpan<byte> r, double ms)
    {
        if (r.Length < 10) return null;
        switch (kind, r[0])
        {
            case (PadKind.DualShock4, 0x01): return Ds4Layout(r[1..], ms);
            case (PadKind.DualShock4, 0x11) when r.Length >= 13: return Ds4Layout(r[3..], ms);
            case (PadKind.DualSense, 0x01) when r.Length >= 64: return DualSenseLayout(r[1..], ms);
            case (PadKind.DualSense, 0x01): return Ds4Layout(r[1..], ms);
            case (PadKind.DualSense, 0x31) when r.Length >= 13: return DualSenseLayout(r[2..], ms);
            default: return null;
        }
    }

    // sticks, then three bytes of hat/face/shoulder/system buttons (and a counter), then the triggers
    static PadSample Ds4Layout(ReadOnlySpan<byte> d, double ms) =>
        new(ms, Stick(d[0]), -Stick(d[1]), Stick(d[2]), -Stick(d[3]), d[7] / 255.0, d[8] / 255.0, PlayStationButtons(d[4], d[5], d[6]));

    // sticks, the triggers, a counter, then the same three button bytes
    static PadSample DualSenseLayout(ReadOnlySpan<byte> d, double ms) =>
        new(ms, Stick(d[0]), -Stick(d[1]), Stick(d[2]), -Stick(d[3]), d[4] / 255.0, d[5] / 255.0, PlayStationButtons(d[7], d[8], d[9]));

    static PadButtons PlayStationButtons(byte hatAndFace, byte shoulders, byte system)
    {
        var b = Hat(hatAndFace & 0x0F);
        if ((hatAndFace & 0x10) != 0) b |= PadButtons.X;     // square
        if ((hatAndFace & 0x20) != 0) b |= PadButtons.A;     // cross
        if ((hatAndFace & 0x40) != 0) b |= PadButtons.B;     // circle
        if ((hatAndFace & 0x80) != 0) b |= PadButtons.Y;     // triangle
        if ((shoulders & 0x01) != 0) b |= PadButtons.LeftShoulder;
        if ((shoulders & 0x02) != 0) b |= PadButtons.RightShoulder;
        // 0x04 and 0x08 are L2/R2 pressed past their click point: the analog values say more
        if ((shoulders & 0x10) != 0) b |= PadButtons.View;
        if ((shoulders & 0x20) != 0) b |= PadButtons.Menu;
        if ((shoulders & 0x40) != 0) b |= PadButtons.LeftStick;
        if ((shoulders & 0x80) != 0) b |= PadButtons.RightStick;
        if ((system & 0x01) != 0) b |= PadButtons.Home;
        if ((system & 0x02) != 0) b |= PadButtons.Touchpad;
        if ((system & 0x04) != 0) b |= PadButtons.Mute;      // DualSense only; a DualShock 4 keeps its counter in the upper bits
        return b;
    }

    /// <summary>XINPUT_GAMEPAD as XInputGetState returns it.</summary>
    public static PadSample FromXInput(ushort buttons, byte leftTrigger, byte rightTrigger, short lx, short ly, short rx, short ry, double ms)
    {
        var b = PadButtons.None;
        void Map(ushort flag, PadButtons to) { if ((buttons & flag) != 0) b |= to; }
        Map(0x0001, PadButtons.Up); Map(0x0002, PadButtons.Down); Map(0x0004, PadButtons.Left); Map(0x0008, PadButtons.Right);
        Map(0x0010, PadButtons.Menu); Map(0x0020, PadButtons.View); Map(0x0040, PadButtons.LeftStick); Map(0x0080, PadButtons.RightStick);
        Map(0x0100, PadButtons.LeftShoulder); Map(0x0200, PadButtons.RightShoulder);
        Map(0x1000, PadButtons.A); Map(0x2000, PadButtons.B); Map(0x4000, PadButtons.X); Map(0x8000, PadButtons.Y);
        Map(0x0400, PadButtons.Home); // the logo button: only KOS Engine's reading has it (XInputGetState never sets it)
        return new PadSample(ms, Axis(lx), Axis(ly), Axis(rx), Axis(ry), leftTrigger / 255.0, rightTrigger / 255.0, b);
    }

    /// <summary>A generic pad's axis from its logical range to −1..1 (<paramref name="flip"/> for Y axes, which grow downwards in HID).</summary>
    public static double Normalize(long value, long min, long max, bool flip = false)
    {
        if (max <= min) return 0;
        var v = Math.Clamp((value - min) / (double)(max - min) * 2 - 1, -1, 1);
        return flip ? -v : v;
    }

    /// <summary>A generic pad's trigger from its logical range to 0..1.</summary>
    public static double NormalizeTrigger(long value, long min, long max) => max <= min ? 0 : Math.Clamp((value - min) / (double)(max - min), 0, 1);

    /// <summary>Which pad the parsers read byte by byte, from the USB ids; null = generic (read through its HID descriptor).</summary>
    public static PadKind KindOf(ushort vendorId, ushort productId) => (vendorId, productId) switch
    {
        (0x054C, 0x05C4 or 0x09CC or 0x0BA0) => PadKind.DualShock4,   // DualShock 4 v1, v2, USB wireless adapter
        (0x054C, 0x0CE6 or 0x0DF2) => PadKind.DualSense,              // DualSense, DualSense Edge
        _ => PadKind.Generic,
    };
}
