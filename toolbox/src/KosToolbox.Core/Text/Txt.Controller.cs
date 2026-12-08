using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Controller (sticks, triggers, buttons and report rate of a game controller).</summary>
public static partial class Txt
{
    public static string PadNote => L("Tests a game controller, reading only: nothing is sent to it. Rest measures the sticks left alone for 3 seconds (drift, and the dead zone that hides it). Test records until you stop it: turn each stick slowly round its edge a few times, press each trigger all the way and let it go, press every button, and keep a stick moving for the report rate (Xbox and most other pads only send a report when something changes). Xbox controllers are read through XInput, which keeps one processor core busy while it records.", "Tests a game controller, reading only: nothing is sent to it. Rest measures the sticks left alone for 3 seconds (drift, and the dead zone that hides it). Test records until you stop it: turn each stick slowly round its edge a few times, press each trigger all the way and let it go, press every button, and keep a stick moving for the report rate (Xbox and most other pads only send a report when something changes). Xbox controllers are read through XInput, which keeps one processor core busy while it records.");
    public static string PadDeviceLabel => L("Controller", "Controller");
    public static string PadRefresh => L("Refresh", "Refresh");
    public static string PadRest => L("Rest (3 s)", "Rest (3 s)");
    public static string PadTest => L("Test", "Test");
    public static string PadStop => L("Stop", "Stop");
    public static string PadRestTitle => L("Sticks at rest", "Sticks at rest");
    public static string PadTestTitle => L("Results", "Results");
    public static string PadPathTitle => L("Stick paths (left and right)", "Stick paths (left and right)");
    public static string PadNone => L("No controller found. Connect one (USB or Bluetooth) and press Refresh.", "No controller found. Connect one (USB or Bluetooth) and press Refresh.");
    public static string PadIdle => L("Choose Rest or Test.", "Choose Rest or Test.");
    public static string PadResting => L("Leave the controller alone: measuring the sticks at rest…", "Leave the controller alone: measuring the sticks at rest…");
    public static string PadTesting => L("Recording: turn both sticks round their edge, press the triggers all the way and every button, then press Stop.", "Recording: turn both sticks round their edge, press the triggers all the way and every button, then press Stop.");
    public static string PadNothing => L("Nothing arrived from the controller. Is it still connected? Some Bluetooth pads only report after a button is pressed.", "Nothing arrived from the controller. Is it still connected? Some Bluetooth pads only report after a button is pressed.");
    public static string PadLeftStick => L("Left stick", "Left stick");
    public static string PadRightStick => L("Right stick", "Right stick");
    public static string PadLeftTrigger => L("Left trigger", "Left trigger");
    public static string PadRightTrigger => L("Right trigger", "Right trigger");
    public static string PadButtonsLabel => L("Buttons pressed", "Buttons pressed");
    public static string PadNoButtons => L("None", "None");
    public static string PadRate => L("Report rate", "Report rate");
    public static string PadStable => L("Stable intervals", "Stable intervals");
    public static string PadWorst => L("Shortest / longest interval", "Shortest / longest interval");
    public static string PadNoRate => L("Too few reports: keep a stick moving while it records.", "Too few reports: keep a stick moving while it records.");
    public static string PadFailed(string error) => L($"The controller stopped answering: {error}", $"The controller stopped answering: {error}");
    public static string PadLive(PadSample s) => L($"Left {s.Lx,6:+0.00;-0.00} {s.Ly,6:+0.00;-0.00} · Right {s.Rx,6:+0.00;-0.00} {s.Ry,6:+0.00;-0.00} · Triggers {s.L2 * 100,3:0} % {s.R2 * 100,3:0} %", $"Left {s.Lx,6:+0.00;-0.00} {s.Ly,6:+0.00;-0.00} · Right {s.Rx,6:+0.00;-0.00} {s.Ry,6:+0.00;-0.00} · Triggers {s.L2 * 100,3:0} % {s.R2 * 100,3:0} %");
    public static string PadRestValue(StickRest r) => r.Drifts
        ? $"Drifts: up to {r.MaxRadius * 100:0.0} % off centre (average {r.MeanX * 100:+0.0;-0.0} / {r.MeanY * 100:+0.0;-0.0} %). A dead zone of {r.SuggestedDeadZone * 100:0} % hides it."
        : $"Steady: up to {r.MaxRadius * 100:0.0} % off centre. A dead zone of {r.SuggestedDeadZone * 100:0} % is enough.";
    public static string PadCircleValue(StickCircle c) => c.SectorsReached == 0 ? "Not turned round its edge."
        : c.Complete ? $"{c.AverageErrorPercent:0.0} % off a circle on average (edge {c.MinEdge * 100:0}–{c.MaxEdge * 100:0} %)."
        : $"Only {c.CoveragePercent:0} % of the directions reached: turn it all the way round, slowly.";
    public static string PadTriggerValue(TriggerRange? t) => t is null ? "–"
        : t.FullTravel ? $"Full travel ({t.Min * 100:0}–{t.Max * 100:0} %)."
        : $"{t.Min * 100:0}–{t.Max * 100:0} %: {(t.Max < 0.98 ? "never reached the end" : "never came back to 0")}.";
    public static string PadRateValue(double hz, double medianMs) => L($"{hz:N0} Hz (a report every {medianMs:0.000} ms)", $"{hz:N0} Hz (a report every {medianMs:0.000} ms)");
    public static string PadStableValue(double percent) => L($"{percent:0.0} % within 10 % of the typical interval", $"{percent:0.0} % within 10 % of the typical interval");
    public static string PadDone(int count) => L($"{count:N0} reports recorded.", $"{count:N0} reports recorded.");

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
