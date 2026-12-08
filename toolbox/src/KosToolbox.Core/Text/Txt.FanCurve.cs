namespace KosToolbox.Core.Text;

/// <summary>Texts for the GPU page's fan curve.</summary>
public static partial class Txt
{
    public static string FanCurveTitle => L("Fan curve", "Fan curve");
    public static string FanCurveNote => L("The fan follows the GPU temperature using the points below, instead of a fixed speed or the card's own automatic curve. You set it up here; KOS Engine (in the tray) runs it, so the toolbox can be closed. It checks the temperature every second; turning it off, exiting KOS Engine or any read error puts the fan back to automatic. If the engine is ended abnormally (for example from Task Manager), the fan keeps its last speed until the driver restarts. Close MSI Afterburner's fan control first, or the two fight over the fan.", "The fan follows the GPU temperature using the points below, instead of a fixed speed or the card's own automatic curve. You set it up here; KOS Engine (in the tray) runs it, so the toolbox can be closed. It checks the temperature every second; turning it off, exiting KOS Engine or any read error puts the fan back to automatic. If the engine is ended abnormally (for example from Task Manager), the fan keeps its last speed until the driver restarts. Close MSI Afterburner's fan control first, or the two fight over the fan.");
    public static string FanCurveTemp => L("Temperature (°C)", "Temperature (°C)");
    public static string FanCurvePercent => L("Fan (%)", "Fan (%)");
    public static string FanCurveHysteresis => L("Hysteresis (°C)", "Hysteresis (°C)");
    public static string FanCurveHysteresisHint => L("The speed only drops after the temperature falls this much below where it rose.", "The speed only drops after the temperature falls this much below where it rose.");
    public static string AddPoint => L("Add point", "Add point");
    public static string FanCurveStopped => L("The curve isn't running.", "The curve isn't running.");
    public static string FanCurveStarting => L("Sent to KOS Engine; starting…", "Sent to KOS Engine; starting…");
    public static string FanCurveWaitingGovernor => L("KOS Engine isn't running: open it (it stays in the tray) and the curve starts by itself.", "KOS Engine isn't running: open it (it stays in the tray) and the curve starts by itself.");
    public static string FanCurveGovernorNotice => L("The fan curve is applied by KOS Engine, which runs in the tray. You can close the toolbox, but KOS Engine has to stay open: exiting it from the tray puts the fan back to automatic.\n\nTo keep the curve after restarting Windows, turn on Start with Windows in KOS Governor › Settings.", "The fan curve is applied by KOS Engine, which runs in the tray. You can close the toolbox, but KOS Engine has to stay open: exiting it from the tray puts the fan back to automatic.\n\nTo keep the curve after restarting Windows, turn on Start with Windows in KOS Governor › Settings.");
    public static string FanCurveRunning(int? temp, int? percent) => L($"Running in KOS Engine · {temp?.ToString() ?? "…"} °C → {percent?.ToString() ?? "…"} %", $"Running in KOS Engine · {temp?.ToString() ?? "…"} °C → {percent?.ToString() ?? "…"} %");
    public static string FanCurveStoppedWithError(string error) => L($"The curve stopped and the fan went back to automatic: {error}", $"The curve stopped and the fan went back to automatic: {error}");
    public static string FanCurveNeedsAdmin => L("The fan curve needs the toolbox running as administrator (Settings › Restart as administrator).", "The fan curve needs the toolbox running as administrator (Settings › Restart as administrator).");
    public static string FanCurveNoTemperature => L("The GPU temperature couldn't be read.", "The GPU temperature couldn't be read.");
    public static string FanCurveTempRange => L("Temperatures go from 0 to 110 °C.", "Temperatures go from 0 to 110 °C.");
    public static string FanCurveTempOrder => L("Each point needs a higher temperature than the one before.", "Each point needs a higher temperature than the one before.");
    public static string FanCurvePercentOrder => L("The fan speed can't go down as the temperature goes up.", "The fan speed can't go down as the temperature goes up.");
    public static string FanCurveHysteresisRange => L("Hysteresis goes from 0 to 15 °C.", "Hysteresis goes from 0 to 15 °C.");
    public static string FanCurveEnterNumbers => L("Enter whole numbers for temperature and fan speed.", "Enter whole numbers for temperature and fan speed.");
    public static string FanCurvePointCount(int max) => L($"Use from 2 to {max} points.", $"Use from 2 to {max} points.");
    public static string FanCurvePercentRange(uint min, uint max) => L($"Fan speeds go from {min} to {max} % on this card.", $"Fan speeds go from {min} to {max} % on this card.");
    public static string FanCurveUnsafe(int percent, int temp) => L($"For safety, the curve must reach at least {percent} % at or below {temp} °C.", $"For safety, the curve must reach at least {percent} % at or below {temp} °C.");
}
