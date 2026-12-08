namespace KosToolbox.Core.Text;

/// <summary>Texts for the Display page (EDID and custom resolutions).</summary>
public static partial class Txt
{
    public static string PageDisplay => L("Display", "Display");
    public static string PageDisplaySubtitle => L("Monitor EDID: custom resolutions, refresh range (VRR) and HDMI audio.", "Monitor EDID: custom resolutions, refresh range (VRR) and HDMI audio.");

    // ---------- monitor controls (DDC/CI) ----------
    public static string DdcTitle => L("Monitor controls (DDC/CI)", "Monitor controls (DDC/CI)");
    public static string DdcBrightness => L("Brightness", "Brightness");
    public static string DdcContrast => L("Contrast", "Contrast");
    public static string DdcInput => L("Input source", "Input source");
    public static string DdcRestore => L("Restore factory settings", "Restore factory settings");
    public static string DdcRestoreRow => L("Monitor's own menu", "Monitor's own menu");
    public static string DdcRestoreTip => L("Puts every setting of the monitor's own menu back to the factory defaults (brightness, contrast, color, overdrive…).", "Puts every setting of the monitor's own menu back to the factory defaults (brightness, contrast, color, overdrive…).");
    public static string DdcInputTip => L("Switches the monitor to another input: if nothing is connected there, this screen goes dark until you switch back with the monitor's buttons.", "Switches the monitor to another input: if nothing is connected there, this screen goes dark until you switch back with the monitor's buttons.");
    public static string DdcReading => L("Reading the monitor over DDC/CI…", "Reading the monitor over DDC/CI…");
    public static string DdcNotAvailable => L("This monitor doesn't answer DDC/CI. Turn DDC/CI on in the monitor's own menu; laptop panels and some adapters and docks don't pass it through.", "This monitor doesn't answer DDC/CI. Turn DDC/CI on in the monitor's own menu; laptop panels and some adapters and docks don't pass it through.");
    public static string DdcNothingListed => L("The monitor answers DDC/CI but lists none of brightness, contrast, input source or factory reset.", "The monitor answers DDC/CI but lists none of brightness, contrast, input source or factory reset.");
    public static string DdcRestored => L("The monitor's settings were put back to the factory defaults.", "The monitor's settings were put back to the factory defaults.");
    public static string DdcNotConfirmed => L("The monitor took the change but didn't report the new value back; check it on screen.", "The monitor took the change but didn't report the new value back; check it on screen.");
    public static string DdcInputNotConfirmed => L("The monitor reports another input than the one chosen.", "The monitor reports another input than the one chosen.");
    public static string DdcWriteFailed(string message) => L($"The monitor didn't take the change: {message}", $"The monitor didn't take the change: {message}");
    public static string DisplayNote => L("Like CRU: the changes are saved as an EDID override in the registry and only take effect after the display driver restarts or Windows restarts. A timing the monitor can't show leaves the screen black: wait 15 seconds without touching anything, or start Windows in Safe Mode and use Restore monitor EDID.", "Like CRU: the changes are saved as an EDID override in the registry and only take effect after the display driver restarts or Windows restarts. A timing the monitor can't show leaves the screen black: wait 15 seconds without touching anything, or start Windows in Safe Mode and use Restore monitor EDID.");

    // ---------- core ----------
    public static string EdidInvalid => L("This isn't a valid EDID.", "This isn't a valid EDID.");
    public static string EdidNoCta => L("This EDID has no CTA-861 extension block, where extra resolutions and HDMI audio are stored.", "This EDID has no CTA-861 extension block, where extra resolutions and HDMI audio are stored.");
    public static string EdidNoSpace => L("There's no free space left in the extension block. Remove a resolution first.", "There's no free space left in the extension block. Remove a resolution first.");
    public static string EdidBaseTimingFixed => L("The native resolution in the base block can't be removed.", "The native resolution in the base block can't be removed.");
    public static string EdidRangeInvalid => L("Enter a minimum and maximum refresh from 1 to 510 Hz, minimum not above maximum.", "Enter a minimum and maximum refresh from 1 to 510 Hz, minimum not above maximum.");
    public static string EdidNoRange => L("This EDID has no range limits descriptor to edit.", "This EDID has no range limits descriptor to edit.");
    public static string EdidNoBaseSlot => L("The base block has no free descriptor. Delete one (or add the resolution to an extension block).", "The base block has no free descriptor. Delete one (or add the resolution to an extension block).");
    public static string EdidCtaFull => L("There's no room left in this extension block. Remove a resolution or a data block first.", "There's no room left in this extension block. Remove a resolution or a data block first.");
    public static string EdidMaxBlocks(int max) => L($"An EDID override holds at most {max} extension blocks.", $"An EDID override holds at most {max} extension blocks.");
    /// <summary>"1 resolution", "3 resolutions".</summary>
    public static string Count(int n, string noun) => L($"{n} {noun}{(n == 1 ? "" : "s")}", $"{n} {noun}{(n == 1 ? "" : "s")}");

    // ---------- page ----------
    public static string Monitor => L("Monitor", "Monitor");
    public static string ActiveMonitor => L("active", "active");
    public static string OverridePill => L("Override saved", "Override saved");
    public static string NoMonitors => L("No monitor EDID found in the registry.", "No monitor EDID found in the registry.");
    public static string EdidSourceMonitor => L("Showing the monitor's own EDID.", "Showing the monitor's own EDID.");
    public static string EdidSourceOverride => L("Showing the saved EDID override (not the monitor's own EDID).", "Showing the saved EDID override (not the monitor's own EDID).");
    public static string Resolutions => L("Resolutions", "Resolutions");
    public static string NativePill => L("Native", "Native");
    public static string AddResolution => L("Add resolution", "Add resolution");
    public static string ColWidth => L("Width", "Width");
    public static string ColHeight => L("Height", "Height");
    public static string ColRefresh => L("Refresh (Hz)", "Refresh (Hz)");
    public static string TimingMode => L("Timing", "Timing");
    public static string TimingSameAsNative => L("Native timing, new refresh rate", "Native timing, new refresh rate");
    public static string TimingCvtRb => L("CVT reduced blanking", "CVT reduced blanking");
    public static string RefreshRange => L("Refresh range (VRR)", "Refresh range (VRR)");
    public static string SetRange => L("Set range", "Set range");
    public static string MinHz => L("Minimum Hz", "Minimum Hz");
    public static string MaxHz => L("Maximum Hz", "Maximum Hz");
    public static string NoRangeDescriptor => L("No range limits descriptor.", "No range limits descriptor.");
    public static string HdmiAudio => L("HDMI audio", "HDMI audio");
    public static string EnableHdmiAudio => L("Enable HDMI audio", "Enable HDMI audio");
    public static string AudioOn => L("Basic audio is on.", "Basic audio is on.");
    public static string AudioOff => L("Basic audio is off.", "Basic audio is off.");
    public static string SaveOverride => L("Save override", "Save override");
    public static string RestoreMonitorEdid => L("Restore monitor EDID", "Restore monitor EDID");
    public static string RestartDisplayDriver => L("Restart display driver", "Restart display driver");
    public static string EdidInfo(string manufacturer, int product, string version, int year, int widthCm, int heightCm, int extensions) => L($"{manufacturer} {product:X4} · EDID {version} · {year} · {widthCm} × {heightCm} cm · {extensions} extension block{(extensions == 1 ? "" : "s")}", $"{manufacturer} {product:X4} · EDID {version} · {year} · {widthCm} × {heightCm} cm · {extensions} extension block{(extensions == 1 ? "" : "s")}");
    public static string TimingText(DetailedTimingInfo t) => L($"{t.Width} × {t.Height} @ {t.Refresh:0.###} Hz · {t.PixelClockMhz:0.00} MHz · total {t.HTotal} × {t.VTotal}", $"{t.Width} × {t.Height} @ {t.Refresh:0.###} Hz · {t.PixelClockMhz:0.00} MHz · total {t.HTotal} × {t.VTotal}");
    public static string RangeText(int minV, int maxV, int maxPclk) => L($"{minV}–{maxV} Hz vertical · up to {maxPclk} MHz", $"{minV}–{maxV} Hz vertical · up to {maxPclk} MHz");
    public static string EdidPending(int changes) => changes == 1 ? "1 change not saved." : $"{changes} changes not saved.";
    public static string EnterWholeNumber => L("Enter whole numbers.", "Enter whole numbers.");
    public static string EnterRefresh => L("Enter a refresh rate, for example 75 or 143.856.", "Enter a refresh rate, for example 75 or 143.856.");
    public static string EdidNoNative => L("This EDID has no native timing to copy; use CVT reduced blanking.", "This EDID has no native timing to copy; use CVT reduced blanking.");
    public static string EdidChangeAdded(string timing) => L($"Add {timing}", $"Add {timing}");
    public static string EdidChangeRemoved(string timing) => L($"Remove {timing}", $"Remove {timing}");
    public static string EdidChangeRange(int min, int max) => L($"Refresh range {min}–{max} Hz", $"Refresh range {min}–{max} Hz");
    public static string TimingTooFast(double mhz) => L($"That needs a {mhz:0.##} MHz pixel clock; an EDID timing can hold at most 655.35 MHz.", $"That needs a {mhz:0.##} MHz pixel clock; an EDID timing can hold at most 655.35 MHz.");

    public static string OverrideSaved => L("Override saved and verified. Restart the display driver (or Windows) to use it.", "Override saved and verified. Restart the display driver (or Windows) to use it.");
    public static string OverrideRemoved => L("Override removed and verified. Restart the display driver (or Windows) to use the monitor's EDID.", "Override removed and verified. Restart the display driver (or Windows) to use the monitor's EDID.");
    public static string DisplayRestarted(bool reboot) => reboot ? "Windows needs a restart to finish restarting the display driver." : "Display driver restarted.";
    public static string DisplayReadFailed(string message) => L($"The monitors couldn't be read: {message}", $"The monitors couldn't be read: {message}");
}

/// <summary>Values of a timing for the texts (Txt doesn't reference the Display core).</summary>
public sealed record DetailedTimingInfo(int Width, int Height, double Refresh, double PixelClockMhz, int HTotal, int VTotal);
