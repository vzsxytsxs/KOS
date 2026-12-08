using System.Globalization;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the GPU page.</summary>
public static partial class Txt
{
    public static string PageGpu => L("GPU", "GPU");
    public static string PageGpuSubtitle => L("NVIDIA monitoring, overclocking, thermal target, V/F curve and fan control.", "NVIDIA monitoring, overclocking, thermal target, V/F curve and fan control.");
    public static string NvmlMissing => L("NVIDIA's management library (nvml.dll) wasn't found. It's installed with the NVIDIA driver.", "NVIDIA's management library (nvml.dll) wasn't found. It's installed with the NVIDIA driver.");
    public static string GpuInitFailed(string reason, int code) => L($"NVIDIA's management library couldn't start: {reason} ({code}). Use Refresh to try again.", $"NVIDIA's management library couldn't start: {reason} ({code}). Use Refresh to try again.");
    public static string GpuNoNvidia => L("No NVIDIA GPU was found.", "No NVIDIA GPU was found.");
    public static string GpuOtherAdapters(IEnumerable<string> names) => L($"Not supported yet (only NVIDIA cards are supported for now): {string.Join(", ", names)}.", $"Not supported yet (only NVIDIA cards are supported for now): {string.Join(", ", names)}.");
    public static string GpuNotExported(string function) => L($"This driver doesn't provide {function}. Updating the NVIDIA driver may enable it.", $"This driver doesn't provide {function}. Updating the NVIDIA driver may enable it.");
    public static string GpuUnnamed => L("NVIDIA GPU", "NVIDIA GPU");
    public static string GpuInvalidDevice(string id) => L($"No NVIDIA GPU has the PCI bus id {id}.", $"No NVIDIA GPU has the PCI bus id {id}.");
    public static string GpuDriver(string? version) => version is null ? "" : $"Driver {version}";
    public static string GpuReadFailed(string message) => L($"The GPU couldn't be read: {message}", $"The GPU couldn't be read: {message}");
    public static string GpuDriverReset => L("The display driver restarted: readings are back. Its clocks, limits and fans went back to defaults; apply your settings again (or turn on Apply at sign-in to have them reapplied by themselves).", "The display driver restarted: readings are back. Its clocks, limits and fans went back to defaults; apply your settings again (or turn on Apply at sign-in to have them reapplied by themselves).");
    public static string GpuDriverResetReapplied => L("The display driver restarted: readings are back and the settings saved for sign-in were applied again.", "The display driver restarted: readings are back and the settings saved for sign-in were applied again.");
    public static string GpuDriverResetGovernor => L("The display driver restarted: readings are back; KOS Engine is applying the settings saved for sign-in again.", "The display driver restarted: readings are back; KOS Engine is applying the settings saved for sign-in again.");

    // ---------- monitoring ----------
    public static string GpuMonitor => L("Live readings", "Live readings");
    public static string GpuMonitorNote => L("Updated every second while this page is open.", "Updated every second while this page is open.");
    public static string GpuTemperature => L("Temperature", "Temperature");
    public static string GpuCoreClock => L("Core clock", "Core clock");
    public static string GpuMemoryClock => L("Memory clock", "Memory clock");
    public static string GpuSmClock => L("SM clock", "SM clock");
    public static string GpuLoad => L("GPU load", "GPU load");
    public static string GpuMemoryControllerLoad => L("Memory controller load", "Memory controller load");
    public static string GpuPowerDraw => L("Power draw", "Power draw");
    public static string GpuVram => L("VRAM", "VRAM");
    public static string GpuPcie => L("PCIe link", "PCIe link");
    public static string GpuPState => L("Dynamic P-state", "Dynamic P-state");
    public static string GpuFanSpeed => L("Fan speed", "Fan speed");
    public static string GpuThermalSlowdown => L("Thermal slowdown", "Thermal slowdown");
    public static string GpuHotspot => L("Hotspot temperature", "Hotspot temperature");
    public static string GpuMemoryJunction => L("Memory junction", "Memory junction");
    public static string GpuVoltage => L("GPU voltage", "GPU voltage");
    public static string GpuBandwidth => L("PCIe bandwidth", "PCIe bandwidth");
    public static string GpuFanN(int index) => L($"Fan {index + 1}", $"Fan {index + 1}");
    public static string GpuPcieLink(uint? gen, uint? width, uint? genMax, uint? widthMax) => L($"Gen {N(gen)} x{N(width)} (max Gen {N(genMax)} x{N(widthMax)})", $"Gen {N(gen)} x{N(width)} (max Gen {N(genMax)} x{N(widthMax)})");
    public static string GpuVramUsage(ulong used, ulong total) => FormattableString.Invariant($"{used / 1048576:N0} / {total / 1048576:N0} MB");
    public static string GpuPowerDrawText(uint mw, uint? limitMw) => limitMw is { } l ? $"{W1(mw)} / {W(l)} W" : $"{W1(mw)} W";
    static string W1(uint mw) => (mw / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
    static string N(uint? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "?";

    // ---------- gamemode (KOS Governor) ----------
    public static string GpuGamemodeTitle => L("Gamemode", "Gamemode");
    public static string GpuGamemodeNote => L("KOS Engine writes these profiles when its gamemode turns on and off (by hand or automatically with a game). Before writing the gamemode profile it saves what the card has, and \"Back to how it was\" puts that back when gamemode turns off. A profile with a fan curve runs that curve while it is on. The profile's values are copied when you choose it; saving the profile here updates them.", "KOS Engine writes these profiles when its gamemode turns on and off (by hand or automatically with a game). Before writing the gamemode profile it saves what the card has, and \"Back to how it was\" puts that back when gamemode turns off. A profile with a fan curve runs that curve while it is on. The profile's values are copied when you choose it; saving the profile here updates them.");
    public static string GpuGamemodeOn => L("When gamemode turns on", "When gamemode turns on");
    public static string GpuGamemodeOff => L("When gamemode turns off", "When gamemode turns off");
    public static string GpuGamemodeNone => L("Don't change the card", "Don't change the card");
    public static string GpuGamemodeBack => L("Back to how it was", "Back to how it was");
    public static string GpuGamemodeNeedsAdmin => L("Choosing gamemode profiles needs the toolbox running as administrator (Settings › Restart as administrator).", "Choosing gamemode profiles needs the toolbox running as administrator (Settings › Restart as administrator).");
    public static string GpuGamemodeSaved(string on, string off, string? onValues, string? offValues) => L($"KOS Governor gamemode: on → {on}{(onValues is null ? "" : $" ({onValues})")}; off → {off}{(offValues is null ? "" : $" ({offValues})")}.", $"KOS Governor gamemode: on → {on}{(onValues is null ? "" : $" ({onValues})")}; off → {off}{(offValues is null ? "" : $" ({offValues})")}.");
    public static string GpuGamemodeInvalid(string profile, string problem) => L($"Profile \"{profile}\" can't be used for gamemode on this card: {problem}", $"Profile \"{profile}\" can't be used for gamemode on this card: {problem}");
    public static string GpuGamemodeSuspended(string profile) => L($"Profile \"{profile}\" is paused: KOS Engine started writing it and never finished (the PC may have crashed). Choose it again to turn it back on.", $"Profile \"{profile}\" is paused: KOS Engine started writing it and never finished (the PC may have crashed). Choose it again to turn it back on.");

    // ---------- tuning ----------
    public static string GpuTuningTitle => L("Tuning", "Tuning");
    public static string GpuTuningNote => L("Overclocking can make games, apps or the driver crash, and a wrong fan speed can overheat the card. Changes reset when the driver or Windows restarts; \"Apply at sign-in\" writes them again at every sign-in, and opening the toolbox applies the chosen profile. Changing these values needs administrator rights.", "Overclocking can make games, apps or the driver crash, and a wrong fan speed can overheat the card. Changes reset when the driver or Windows restarts; \"Apply at sign-in\" writes them again at every sign-in, and opening the toolbox applies the chosen profile. Changing these values needs administrator rights.");
    public static string GpuPowerLimit => L("Power limit (W)", "Power limit (W)");
    public static string GpuCoreOffset => L("Core clock offset (MHz)", "Core clock offset (MHz)");
    public static string GpuMemOffset => L("Memory clock offset (MHz)", "Memory clock offset (MHz)");
    public static string GpuFan => L("Fan speed (%)", "Fan speed (%)");
    public static string GpuThermalLimit => L("Temperature target (°C)", "Temperature target (°C)");
    public static string GpuVfCurve => L("V/F curve", "V/F curve");
    public static string GpuVfLock => L("V/F point lock", "V/F point lock");
    public static string GpuClockLock => L("Clock lock", "Clock lock");
    /// <summary>The line under the V/F editor: the red dot (the clock and voltage now) and, where the driver keeps clock samples, their mean since the last reading (a second ago).</summary>
    public static string GpuVfLive(long mhz, double mv, uint? effectiveMhz) =>
        $"Red: the card now, {mhz} MHz at {mv:0.#} mV" + (effectiveMhz is { } eff ? $"; effective {eff} MHz over the last second." : ".");
    public static string GpuMinClock => L("Minimum clock (MHz)", "Minimum clock (MHz)");
    public static string GpuMinClockUnavailable => L("The card's highest graphics clock couldn't be read.", "The card's highest graphics clock couldn't be read.");
    public static string GpuMinClockConflict => L("The minimum clock and the clock lock can't both be on: the driver has one lock. Turn the clock lock off (V/F curve) first.", "The minimum clock and the clock lock can't both be on: the driver has one lock. Turn the clock lock off (V/F curve) first.");
    public static string GpuMinClockHint(int max) => L($"0 = off, or 100 to {max}. The card's clock never goes below it (it doesn't idle at low clocks, which can stop long DPC times on the display driver); the highest clock stays free. Costs idle power and heat. A restart releases it; \"Apply at sign-in\" sets it again.", $"0 = off, or 100 to {max}. The card's clock never goes below it (it doesn't idle at low clocks, which can stop long DPC times on the display driver); the highest clock stays free. Costs idle power and heat. A restart releases it; \"Apply at sign-in\" sets it again.");
    public static string GpuMinClockOutOfRange(int max) => L($"Enter 0 (off) or a clock from 100 to {max} MHz.", $"Enter 0 (off) or a clock from 100 to {max} MHz.");
    public static string GpuClockLockOutOfRange => L("The clock lock must be between 100 and 5000 MHz.", "The clock lock must be between 100 and 5000 MHz.");
    public static string GpuThermalNote => L("The temperature target changes the driver's target, not the card's shutdown threshold.", "The temperature target changes the driver's target, not the card's shutdown threshold.");
    public static string GpuThermalSlowdownWarning => L("Not recommended. Off stops the driver from lowering the clocks when the card gets too hot, so it can run past its temperature target. Leave it on.", "Not recommended. Off stops the driver from lowering the clocks when the card gets too hot, so it can run past its temperature target. Leave it on.");
    public static string GpuThermalSlowdownUnavailable => L("The driver does not expose thermal slowdown control for this card.", "The driver does not expose thermal slowdown control for this card.");
    public static string GpuStartSlowdownKept(string profile) => L($"Profile \"{profile}\" turns thermal slowdown off. Opening the toolbox leaves it on: to turn it off, press Apply on the GPU page.", $"Profile \"{profile}\" turns thermal slowdown off. Opening the toolbox leaves it on: to turn it off, press Apply on the GPU page.");
    public static string GpuCurveNote => L("Choose a voltage point and stage its clock. Apply writes only the selected point deltas; the voltage anchors are fixed by the driver.", "Choose a voltage point and stage its clock. Apply writes only the selected point deltas; the voltage anchors are fixed by the driver.");
    public static string GpuCurveUnavailable => L("The driver does not expose an editable V/F curve for this card.", "The driver does not expose an editable V/F curve for this card.");
    public static string GpuLockUnavailable => L("The driver does not expose V/F point locking for this card.", "The driver does not expose V/F point locking for this card.");
    public static string GpuThermalUnavailable => L("The driver does not expose an adjustable temperature target for this card.", "The driver does not expose an adjustable temperature target for this card.");
    public static string GpuCurveInvalid => L("A V/F point no longer matches the driver or exceeds its clock range. Refresh the page.", "A V/F point no longer matches the driver or exceeds its clock range. Refresh the page.");
    public static string GpuThermalOutOfRange(int min, int max) => L($"The temperature target must be from {min} to {max} °C.", $"The temperature target must be from {min} to {max} °C.");
    public static string GpuThermalRange(int min, int max, int def) => L($"{min}–{max} °C · default {def} °C", $"{min}–{max} °C · default {def} °C");
    public static string GpuCurveRange(int min, int max) => L($"Per-point offset: {min:+0;-0;0} to {max:+0;-0;0} MHz", $"Per-point offset: {min:+0;-0;0} to {max:+0;-0;0} MHz");
    public static string GpuFanFixed => L("Fixed speed", "Fixed speed");
    public static string GpuMemOffsetNote => L("In the units NVML uses for the memory clock domain. Some tools (for example MSI Afterburner) show a different scale, so the same number may not mean the same change.", "In the units NVML uses for the memory clock domain. Some tools (for example MSI Afterburner) show a different scale, so the same number may not mean the same change.");
    public static string GpuFanFixedNote => L("A fixed speed stays until you choose Automatic again or the driver restarts; the card doesn't speed the fan up when it gets hot.", "A fixed speed stays until you choose Automatic again or the driver restarts; the card doesn't speed the fan up when it gets hot.");
    public static string GpuWattsRange(uint minMw, uint maxMw, uint defMw) => L($"{W(minMw)}–{W(maxMw)} W · default {W(defMw)} W", $"{W(minMw)}–{W(maxMw)} W · default {W(defMw)} W");
    public static string GpuMhzRange(int min, int max) => L($"{min:+0;-0;0} to {max:+0;-0;0} MHz", $"{min:+0;-0;0} to {max:+0;-0;0} MHz");
    public static string GpuPercentRange(uint min, uint max) => L($"{min}–{max} % (applied to every fan)", $"{min}–{max} % (applied to every fan)");
    public static string W(uint mw) => (mw / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
    public static string GpuResetDefaults => L("Reset to defaults", "Reset to defaults");
    public static string GpuResetDefaultsTooltip => L("Stages default power and temperature targets, zero offsets, a stock V/F curve and automatic fan control", "Stages default power and temperature targets, zero offsets, a stock V/F curve and automatic fan control");
    public static string GpuEnterWatts => L("Enter the power limit in watts, for example 100 or 92.5.", "Enter the power limit in watts, for example 100 or 92.5.");
    public static string GpuEnterTemperature => L("Enter a whole temperature in °C.", "Enter a whole temperature in °C.");
    public static string GpuEnterMhz => L("Enter a whole number of MHz, for example 100 or -50.", "Enter a whole number of MHz, for example 100 or -50.");
    public static string GpuEnterVfMhz => L("Enter a positive clock in MHz (up to three decimal places).", "Enter a positive clock in MHz (up to three decimal places).");
    public static string GpuEnterPercent => L("Enter a whole percentage.", "Enter a whole percentage.");
    public static string GpuPending(int count) => count == 1 ? "1 change not applied" : $"{count} changes not applied";
    public static string GpuApplied(int count) => L($"{count} value{(count == 1 ? "" : "s")} applied and verified.", $"{count} value{(count == 1 ? "" : "s")} applied and verified.");
    public static string GpuNotConfirmed(IEnumerable<string> names) => L($"The GPU reports different values for: {string.Join(", ", names)}. Details are in the log.", $"The GPU reports different values for: {string.Join(", ", names)}. Details are in the log.");
    public static string GpuNoChanges => L("Nothing to apply: these are the current values.", "Nothing to apply: these are the current values.");

    // ---------- validation ----------
    public static string GpuPowerFixed => L("This card doesn't allow changing its power limit.", "This card doesn't allow changing its power limit.");
    public static string GpuNoFans => L("This card has no fans the driver can control.", "This card has no fans the driver can control.");
    public static string GpuFanRangeInvalid(uint min, uint max) => L($"The driver reported an invalid fan range ({min}–{max} %).", $"The driver reported an invalid fan range ({min}–{max} %).");
    public static string GpuOffsetNotSupported => L("The driver reports that clock offsets aren't supported on this card through NVML (NVIDIA's public API). Tools like MSI Afterburner use other, private interfaces.", "The driver reports that clock offsets aren't supported on this card through NVML (NVIDIA's public API). Tools like MSI Afterburner use other, private interfaces.");
    public static string GpuOffsetFixed => L("The driver reports no adjustable range for this clock.", "The driver reports no adjustable range for this clock.");
    public static string GpuNoOffsetApi => L("This driver doesn't offer clock offsets through NVML (nvmlDeviceSetClockOffsets or the older VF offset functions).", "This driver doesn't offer clock offsets through NVML (nvmlDeviceSetClockOffsets or the older VF offset functions).");
    public static string GpuNothingToApply => L("The request has no values to apply.", "The request has no values to apply.");
    public static string GpuPowerOutOfRange(uint minMw, uint maxMw) => L($"The power limit must be from {W(minMw)} to {W(maxMw)} W.", $"The power limit must be from {W(minMw)} to {W(maxMw)} W.");
    public static string GpuOffsetOutOfRange(int min, int max) => L($"The offset must be from {min} to {max} MHz.", $"The offset must be from {min} to {max} MHz.");
    public static string GpuFanMixed => L("Choose either automatic fan control or a fixed speed.", "Choose either automatic fan control or a fixed speed.");
    public static string GpuFanOutOfRange(uint min, uint max) => L($"The fan speed must be from {min} to {max} %.", $"The fan speed must be from {min} to {max} %.");

    // ---------- apply at logon ----------
    public static string GpuSignIn => L("Apply at sign-in", "Apply at sign-in");
    public static string GpuSignInNote => L("Saves the current values (power, temperature, offsets, V/F points and fan) and applies them each time you sign in, through the scheduled task \"KOS Toolbox GPU tuning\". The values are checked against the card's limits every time.", "Saves the current values (power, temperature, offsets, V/F points and fan) and applies them each time you sign in, through the scheduled task \"KOS Toolbox GPU tuning\". The values are checked against the card's limits every time.");
    public static string GpuSignInNeedsProgramFiles => L("\"Apply at sign-in\" runs the toolbox as administrator at every sign-in, so it needs the toolbox installed in Program Files.", "\"Apply at sign-in\" runs the toolbox as administrator at every sign-in, so it needs the toolbox installed in Program Files.");
    public static string GpuPendingFirst => L("Apply or discard the pending changes first.", "Apply or discard the pending changes first.");
    public static string GpuSignInOn => L("Saved. These values are applied at every sign-in.", "Saved. These values are applied at every sign-in.");
    public static string GpuSignInOff => L("The sign-in task was removed.", "The sign-in task was removed.");
    public static string GpuSignInNotConfirmed => L("The scheduled task wasn't found after the change. Details are in the log.", "The scheduled task wasn't found after the change. Details are in the log.");
    public static string GpuSignInStillOn => L("The scheduled task still exists after the change. Details are in the log.", "The scheduled task still exists after the change. Details are in the log.");
    // ---------- profile applied when the toolbox opens ----------
    public static string GpuStartApplied(string profile) => L($"GPU profile \"{profile}\" applied.", $"GPU profile \"{profile}\" applied.");
    public static string GpuStartFailed(string profile, string? reason) => L($"GPU profile \"{profile}\" wasn't applied: {reason}", $"GPU profile \"{profile}\" wasn't applied: {reason}");
    public static string GpuStartInvalid(string profile) => L($"GPU profile \"{profile}\" has values this card doesn't accept, so it wasn't applied. Open GPU › Overclock to fix them.", $"GPU profile \"{profile}\" has values this card doesn't accept, so it wasn't applied. Open GPU › Overclock to fix them.");
    public static string GpuStartSkipped(string profile) => L($"GPU profile \"{profile}\" wasn't applied: the last time, Windows or the toolbox closed while it was being applied. Apply it on GPU › Overclock to turn this back on.", $"GPU profile \"{profile}\" wasn't applied: the last time, Windows or the toolbox closed while it was being applied. Apply it on GPU › Overclock to turn this back on.");

    // ---------- VRAM test (memtest_vulkan, downloaded on demand) ----------
    public static string VramTestTitle => L("VRAM test", "VRAM test");
    public static string VramTestStart => L("Test VRAM", "Test VRAM");
    public static string VramTestStop => L("Stop", "Stop");
    public static string VramTestDuration => L("Duration", "Duration");
    public static string VramTestNote => L("Writes and checks the card's video memory with memtest_vulkan (zlib license, by GpuZelenograd), to find memory errors after a memory overclock. The first test downloads it from its official GitHub release (0.5.0, about 600 KB); it runs only when its SHA-256 matches the pinned one. It tests the first GPU it finds (a discrete card first) and changes no clock, fan or limit. It loads the card fully: close games first. Leaving the page or closing the toolbox stops it.", "Writes and checks the card's video memory with memtest_vulkan (zlib license, by GpuZelenograd), to find memory errors after a memory overclock. The first test downloads it from its official GitHub release (0.5.0, about 600 KB); it runs only when its SHA-256 matches the pinned one. It tests the first GPU it finds (a discrete card first) and changes no clock, fan or limit. It loads the card fully: close games first. Leaving the page or closing the toolbox stops it.");
    public static string VramTestNeedsAdmin => L("The VRAM test needs the toolbox running as administrator (Settings › Restart as administrator).", "The VRAM test needs the toolbox running as administrator (Settings › Restart as administrator).");
    public static string VramTestDownloading => L("Downloading memtest_vulkan...", "Downloading memtest_vulkan...");
    public static string VramTestStarting => L("Starting...", "Starting...");
    public static string VramTestMinutes(int minutes) => minutes == 5 ? "5 minutes (its standard test)" : minutes < 60 ? $"{minutes} minutes" : $"{minutes / 60} hour{(minutes >= 120 ? "s" : "")}";
    public static string MemtestWrongFile(string what) => L($"The memtest_vulkan file doesn't match the pinned one ({what}); it was not run.", $"The memtest_vulkan file doesn't match the pinned one ({what}); it was not run.");
    public static string MemtestDownloadFailed(string why) => L($"memtest_vulkan couldn't be downloaded ({why}).", $"memtest_vulkan couldn't be downloaded ({why}).");
    static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    static string Speeds(double write, double check) => FormattableString.Invariant($"write {write:0.0} GB/s, check {check:0.0} GB/s");
    public static string VramTestRunning(TimeSpan elapsed, TimeSpan total, long iterations, double write, double check, long errors) =>
        $"Testing: {Clock(elapsed)} of {Clock(total)}" + (iterations > 0 ? $", {iterations:N0} passes, {Speeds(write, check)}" : "") + (errors > 0 ? $", {errors:N0} errors so far" : ", no errors so far");
    public static string VramTestErrors(long errors, TimeSpan elapsed) => L($"VRAM errors found ({errors:N0} after {Clock(elapsed)}). Lower the memory clock offset and test again.", $"VRAM errors found ({errors:N0} after {Clock(elapsed)}). Lower the memory clock offset and test again.");
    public static string VramTestPassed(TimeSpan elapsed, long iterations, double write, double check, bool standardPassed, bool stoppedEarly) =>
        $"No VRAM errors in {Clock(elapsed)} ({iterations:N0} passes, {Speeds(write, check)})" +
        (standardPassed ? ": its standard 5-minute test passed." : stoppedEarly ? ". Stopped before the chosen time." : ". Its standard test is 5 minutes; run longer for more confidence.");
    public static string VramTestFailed(string why) => L($"The VRAM test couldn't run: {why}", $"The VRAM test couldn't run: {why}");
    public static string VramTestDevice(string device) => L($"Tested: {device}", $"Tested: {device}");
}
