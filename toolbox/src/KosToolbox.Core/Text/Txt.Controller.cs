using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Controller (sticks, triggers, buttons and report rate of a game controller).</summary>
public static partial class Txt
{
    public const string PadNote = "Tests a game controller, reading only: nothing is sent to it. Rest measures the sticks left alone for 3 seconds (drift, and the dead zone that hides it). Test records until you stop it: turn each stick slowly round its edge a few times, press each trigger all the way and let it go, press every button, and keep a stick moving for the report rate (Xbox and most other pads only send a report when something changes). Xbox controllers are read through XInput, which keeps one processor core busy while it records.",
        PadDeviceLabel = "Controller", PadRefresh = "Refresh", PadRest = "Rest (3 s)", PadTest = "Test", PadStop = "Stop",
        PadRestTitle = "Sticks at rest", PadTestTitle = "Results", PadPathTitle = "Stick paths (left and right)",
        PadNone = "No controller found. Connect one (USB or Bluetooth) and press Refresh.",
        PadIdle = "Choose Rest or Test.",
        PadResting = "Leave the controller alone: measuring the sticks at rest…",
        PadTesting = "Recording: turn both sticks round their edge, press the triggers all the way and every button, then press Stop.",
        PadNothing = "Nothing arrived from the controller. Is it still connected? Some Bluetooth pads only report after a button is pressed.";
    public const string PadLeftStick = "Left stick", PadRightStick = "Right stick", PadLeftTrigger = "Left trigger", PadRightTrigger = "Right trigger",
        PadButtonsLabel = "Buttons pressed", PadNoButtons = "None", PadRate = "Report rate", PadStable = "Stable intervals", PadWorst = "Shortest / longest interval",
        PadNoRate = "Too few reports: keep a stick moving while it records.";
    public static string PadFailed(string error) => $"The controller stopped answering: {error}";
    public static string PadLive(PadSample s) =>
        $"Left {s.Lx,6:+0.00;-0.00} {s.Ly,6:+0.00;-0.00} · Right {s.Rx,6:+0.00;-0.00} {s.Ry,6:+0.00;-0.00} · Triggers {s.L2 * 100,3:0} % {s.R2 * 100,3:0} %";
    public static string PadRestValue(StickRest r) => r.Drifts
        ? $"Drifts: up to {r.MaxRadius * 100:0.0} % off centre (average {r.MeanX * 100:+0.0;-0.0} / {r.MeanY * 100:+0.0;-0.0} %). A dead zone of {r.SuggestedDeadZone * 100:0} % hides it."
        : $"Steady: up to {r.MaxRadius * 100:0.0} % off centre. A dead zone of {r.SuggestedDeadZone * 100:0} % is enough.";
    public static string PadCircleValue(StickCircle c) => c.SectorsReached == 0 ? "Not turned round its edge."
        : c.Complete ? $"{c.AverageErrorPercent:0.0} % off a circle on average (edge {c.MinEdge * 100:0}–{c.MaxEdge * 100:0} %)."
        : $"Only {c.CoveragePercent:0} % of the directions reached: turn it all the way round, slowly.";
    public static string PadTriggerValue(TriggerRange? t) => t is null ? "–"
        : t.FullTravel ? $"Full travel ({t.Min * 100:0}–{t.Max * 100:0} %)."
        : $"{t.Min * 100:0}–{t.Max * 100:0} %: {(t.Max < 0.98 ? "never reached the end" : "never came back to 0")}.";
    public static string PadRateValue(double hz, double medianMs) => $"{hz:N0} Hz (a report every {medianMs:0.000} ms)";
    public static string PadStableValue(double percent) => $"{percent:0.0} % within 10 % of the typical interval";
    public static string PadDone(int count) => $"{count:N0} reports recorded.";

    /// <summary>A button's name as printed on that kind of pad.</summary>
    public static string PadButtonName(PadButtons b, bool playStation) => b switch
    {
        PadButtons.Up => "Up", PadButtons.Down => "Down", PadButtons.Left => "Left", PadButtons.Right => "Right",
        PadButtons.A => playStation ? "Cross" : "A", PadButtons.B => playStation ? "Circle" : "B",
        PadButtons.X => playStation ? "Square" : "X", PadButtons.Y => playStation ? "Triangle" : "Y",
        PadButtons.LeftShoulder => playStation ? "L1" : "LB", PadButtons.RightShoulder => playStation ? "R1" : "RB",
        PadButtons.View => playStation ? "Share" : "View", PadButtons.Menu => playStation ? "Options" : "Menu",
        PadButtons.LeftStick => playStation ? "L3" : "Left stick", PadButtons.RightStick => playStation ? "R3" : "Right stick",
        PadButtons.Home => playStation ? "PS" : "Home", PadButtons.Touchpad => "Touchpad", PadButtons.Mute => "Mute",
        _ when (uint)b >= (uint)PadButtons.Extra => $"Button {System.Numerics.BitOperations.Log2((uint)b) - System.Numerics.BitOperations.Log2((uint)PadButtons.Extra) + 1}",
        _ => b.ToString(),
    };
}
