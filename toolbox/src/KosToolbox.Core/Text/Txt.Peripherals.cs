using System.Text;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Peripherals page (mice, keyboards and other HID devices).</summary>
public static partial class Txt
{
    public static string PagePeripherals => L("Peripherals", "Peripherals");
    public static string PagePeripheralsSubtitle => L("Mice, keyboards and other HID devices, over plain HID without vendor software.", "Mice, keyboards and other HID devices, over plain HID without vendor software.");
    public static string PeripheralsNotSupportedHeader => L("NOT SUPPORTED", "NOT SUPPORTED");
    public static string PeripheralNotSupported => L("Not supported", "Not supported");
    public static string PeripheralNotSupportedNote => L("The toolbox has no driver for this device yet, so it shows only what Windows reports about it; nothing is sent to the device. Copy device report puts its HID collections on the clipboard for a support request.", "The toolbox has no driver for this device yet, so it shows only what Windows reports about it; nothing is sent to the device. Copy device report puts its HID collections on the clipboard for a support request.");
    public static string PeripheralsNone => L("No HID device found.", "No HID device found.");
    public static string PeripheralInfo => L("Info", "Info");
    public static string PeripheralCollections => L("HID collections", "HID collections");
    public static string CopyDeviceReport => L("Copy device report", "Copy device report");
    public static string DeviceReportCopied => L("Device report copied to the clipboard.", "Device report copied to the clipboard.");
    public static string ClipboardBusy => L("The clipboard is busy; try again.", "The clipboard is busy; try again.");
    public static string HidInterfaceHeader => L("Interface", "Interface");
    public static string HidUsageHeader => L("Usage", "Usage");
    public static string HidInputHeader => L("Input", "Input");
    public static string HidOutputHeader => L("Output", "Output");
    public static string HidFeatureHeader => L("Feature", "Feature");
    public static string HidLengthsNote => L("Report lengths in bytes, report id included.", "Report lengths in bytes, report id included.");
    public static string PeripheralVidPid => L("VID:PID", "VID:PID");
    public static string PeripheralProduct => L("Product string", "Product string");
    public static string PeripheralConnection => L("Connection", "Connection");
    public static string PeripheralRevision => L("Revision", "Revision");
    public static string PeripheralKindLabel => L("Kind (guessed)", "Kind (guessed)");
    public static string Bluetooth => L("Bluetooth", "Bluetooth");

    public static string PeripheralsSupportedHeader => L("DEVICES", "DEVICES");
    public static string PeripheralUntested => L("Untested model", "Untested model");
    public static string PeripheralUntestedNote => L("This model hasn't been checked on hardware yet. Every change is read back from the device, but check it behaves as expected.", "This model hasn't been checked on hardware yet. Every change is read back from the device, but check it behaves as expected.");
    public static string PeripheralBatteryOnlyNote => L("The toolbox reads this device's battery only; it has no settings here.", "The toolbox reads this device's battery only; it has no settings here.");
    public static string PeripheralLightBarNote => L("The controller can't report its light bar, so the color shown is the last one sent from here. It goes back to the default when the controller disconnects, and Steam or DS4Windows, while running, set it themselves. The polling rate is counted from its reports: the controller asks USB for it, and changing it takes a USB filter driver.", "The controller can't report its light bar, so the color shown is the last one sent from here. It goes back to the default when the controller disconnects, and Steam or DS4Windows, while running, set it themselves. The polling rate is counted from its reports: the controller asks USB for it, and changing it takes a USB filter driver.");
    public static string PeripheralPerformance => L("Performance", "Performance");
    public static string PeripheralPower => L("Power", "Power");
    public static string PeripheralLighting => L("Lighting", "Lighting");
    public static string PeripheralDpi => L("DPI", "DPI");
    public static string PeripheralDpiStages => L("DPI stages", "DPI stages");
    public static string PeripheralPolling => L("Polling rate", "Polling rate");
    public static string PeripheralBatteryLabel => L("Battery", "Battery");
    public static string PeripheralCharging => L("Charging", "Charging");
    public static string PeripheralSleep => L("Sleep after (minutes)", "Sleep after (minutes)");
    public static string PeripheralLowBattery => L("Low-battery warning (%)", "Low-battery warning (%)");
    public static string PeripheralBrightness => L("Brightness (%)", "Brightness (%)");
    public static string PeripheralFirmware => L("Firmware", "Firmware");
    public static string PeripheralSerial => L("Serial number", "Serial number");
    public static string PeripheralFamily => L("Protocol", "Protocol");
    public static string PeripheralLayers => L("Layers", "Layers");
    public static string PeripheralReading => L("Reading the device…", "Reading the device…");
    public static string PeripheralAsleep => L("Asleep", "Asleep");
    public static string PeripheralAsleepNote => L("The receiver answered but the device didn't: it may be asleep, off or out of range. Move it and press Refresh.", "The receiver answered but the device didn't: it may be asleep, off or out of range. Move it and press Refresh.");
    public static string PeripheralOnboardNote => L("The mouse runs its onboard profile, so its live DPI and report rate come from that profile. Host mode lets the toolbox set them until the mouse is unplugged or another program switches it back; the profile itself isn't changed.", "The mouse runs its onboard profile, so its live DPI and report rate come from that profile. Host mode lets the toolbox set them until the mouse is unplugged or another program switches it back; the profile itself isn't changed.");
    public static string PeripheralUseHostMode => L("Use host mode", "Use host mode");
    public static string PeripheralChargingSuffix => L(", charging", ", charging");
    public static string PeripheralWireless => L("Wireless receiver", "Wireless receiver");
    public static string PeripheralWired => L("Cable", "Cable");

    public static string PeripheralBatteryText(Peripherals.PeripheralBattery? b) => b switch
    {
        null => "",
        { Asleep: true } => PeripheralAsleep,
        { Percent: { } p } => $"{p} %",
        { Level: { } l } => l,
        _ => "",
    };

    public static string PeripheralConnectionName(Peripherals.PeripheralConnection c) => c switch
    {
        Peripherals.PeripheralConnection.Receiver => PeripheralWireless, Peripherals.PeripheralConnection.Bluetooth => Bluetooth, _ => PeripheralWired,
    };

    public static string PeripheralGamemode => L("Gamemode profile", "Gamemode profile");
    public static string PeripheralUseInGamemode => L("Save", "Save");
    public static string PeripheralGamemodeClear => L("Remove", "Remove");
    public static string PeripheralGamemodeNote => L("When gamemode turns on, KOS Engine sets what is chosen here and puts back what the device had when it turns off. On a mouse or the dock these are live values only: nothing is stored in the device.", "When gamemode turns on, KOS Engine sets what is chosen here and puts back what the device had when it turns off. On a mouse or the dock these are live values only: nothing is stored in the device.");
    public static string PeripheralGamemodeSaved => L("Gamemode profile saved: KOS Engine applies it when gamemode turns on.", "Gamemode profile saved: KOS Engine applies it when gamemode turns on.");
    public static string PeripheralGamemodeRemoved => L("Gamemode profile removed.", "Gamemode profile removed.");
    public static string PeripheralGamemodeSetDpi => L("Set the DPI", "Set the DPI");
    public static string PeripheralGamemodeKeep => L("Keep", "Keep");
    public static string PeripheralGamemodeNone => L("No profile saved.", "No profile saved.");
    public static string PeripheralGamemodeSavedLabel => L("Saved", "Saved");
    public static string PeripheralGamemodeNothing => L("choose at least one thing for gamemode to change.", "choose at least one thing for gamemode to change.");
    public static string PeripheralLightOff => L("Light off", "Light off");
    public static string PeripheralLightOn => L("Light on", "Light on");
    public static string PeripheralLivePreview => L("Shows the values above before Apply.", "Shows the values above before Apply.");

    public static string PeripheralGamemodeDpiInvalid(int min, int max) => L($"the gamemode DPI goes from {min} to {max}.", $"the gamemode DPI goes from {min} to {max}.");

    public static string PeripheralEffect => L("Effect", "Effect");
    public static string PeripheralColor => L("Color (#RRGGBB)", "Color (#RRGGBB)");
    public static string PeripheralColorInvalid => L("enter the color as #RRGGBB.", "enter the color as #RRGGBB.");
    public static string PeripheralDockBattery => L("Mouse battery on the ring", "Mouse battery on the ring");
    public static string PeripheralDockBatteryOn => L("On", "On");
    public static string PeripheralDockBatteryOff => L("Off", "Off");
    public static string PeripheralTurnOn => L("Turn on", "Turn on");
    public static string PeripheralTurnOff => L("Turn off", "Turn off");
    public static string PeripheralDockBatteryNote => L("KOS Engine colors the ring by the Razer mouse's battery: red when low, then yellow, green when full, breathing while charging. It checks every minute and stores nothing in the dock; Turn off puts back the effect saved in the dock.", "KOS Engine colors the ring by the Razer mouse's battery: red when low, then yellow, green when full, breathing while charging. It checks every minute and stores nothing in the dock; Turn off puts back the effect saved in the dock.");
    public static string PeripheralDockBatterySaved => L("The ring shows the mouse battery: KOS Engine sets it in a few seconds.", "The ring shows the mouse battery: KOS Engine sets it in a few seconds.");
    public static string PeripheralDockBatteryRemoved => L("The ring no longer shows the mouse battery.", "The ring no longer shows the mouse battery.");
    public static string PeripheralDockBatteryDark => L("The ring's brightness is 0, so the battery colors won't show: raise Brightness.", "The ring's brightness is 0, so the battery colors won't show: raise Brightness.");

    public static string LightingEffectName(LightingEffect e) => e switch
    {
        LightingEffect.Off => "Off", LightingEffect.Static => "Static", LightingEffect.Breathing => "Breathing", LightingEffect.Spectrum => "Spectrum", _ => "Other",
    };

    public static string PeripheralGamemodeValues(Peripherals.GamemodePeripheralEntry g, bool dock) =>
        string.Join(" · ", new[]
        {
            g.Dpi is { } d ? $"{d} DPI" : null, g.PollingHz is { } h ? $"{h} Hz" : null, g.Brightness == 0 ? (dock ? "ring off" : "light off") : null,
            g.Effect is { } fx ? LightingEffectName(fx).ToLowerInvariant() + (g.Color is { } c ? $" #{c:X6}" : "") : null,
            g.DockBattery switch { true => "battery on the ring", false => "no battery on the ring", _ => null },
            g.RapidTrigger switch { true => $"rapid trigger {g.RapidTriggerMm ?? 0.1:0.##} mm", false => "rapid trigger off", _ => null },
            g.LightBar switch { 0 => "light bar off", { } bar => $"light bar #{bar:X6}", _ => null },
            g.AngleSnap switch { true => "angle snap on", false => "angle snap off", _ => null },
            g.Ripple switch { true => "ripple control on", false => "ripple control off", _ => null },
            g.DebounceMs is { } db ? $"key response {db} ms" : null,
            g.WinLock switch { true => "Windows key locked", false => "Windows key unlocked", _ => null },
        }.OfType<string>()) is { Length: > 0 } s ? s : "—";

    public static string PeripheralGamemodeWinLock => L("Windows key", "Windows key");
    public static string PeripheralGamemodeWinLocked => L("Locked", "Locked");
    public static string PeripheralGamemodeWinUnlocked => L("Unlocked", "Unlocked");
    public static string PeripheralGamemodeExperimental => L("Experimental: gamemode on this device is covered by recorded or synthetic tests only, not checked on the device itself.", "Experimental: gamemode on this device is covered by recorded or synthetic tests only, not checked on the device itself.");

    public static string PeripheralGamemodeLightBarNote => L("When gamemode turns off, the light bar goes back to the color it has on this page (the controller can't report its own, so set it here first).", "When gamemode turns off, the light bar goes back to the color it has on this page (the controller can't report its own, so set it here first).");
    public static string PeripheralGamemodeLightBarUnknown => L("set the light bar on this page first: the controller can't report it, and gamemode needs it to put it back.", "set the light bar on this page first: the controller can't report it, and gamemode needs it to put it back.");

    public static string PeripheralGamemodeRtInvalid(double max) => L($"the rapid-trigger step goes from 0.01 to {max} mm.", $"the rapid-trigger step goes from 0.01 to {max} mm.");

    public static string PeripheralGamemodeLight => L("Light", "Light");
    public static string PeripheralGamemodeRt => L("Rapid trigger", "Rapid trigger");
    public static string PeripheralGamemodeRtStep => L("Rapid-trigger step (mm)", "Rapid-trigger step (mm)");
    public static string PeripheralGamemodeStoredNote => L("This device keeps every setting in its memory: gamemode writes it when it turns on and again when it turns off.", "This device keeps every setting in its memory: gamemode writes it when it turns on and again when it turns off.");
    public static string PeripheralSync => L("Lighting sync", "Lighting sync");
    public static string PeripheralSyncNote => L("The checked devices get this effect and color; a keyboard's brightness goes to 100 % if it was 0.", "The checked devices get this effect and color; a keyboard's brightness goes to 100 % if it was 0.");
    public static string PeripheralSyncApply => L("Apply to all", "Apply to all");
    public static string PeripheralSyncGamemode => L("Use in gamemode", "Use in gamemode");
    public static string PeripheralSyncGamemodeSaved => L("Saved in each checked device's gamemode profile.", "Saved in each checked device's gamemode profile.");
    public static string PeripheralSyncNone => L("Check at least one device.", "Check at least one device.");
    public static string PeripheralShowInTray => L("Show in the tray", "Show in the tray");
    public static string PeripheralShowInTrayNote => L("KOS Engine shows this battery as its own icon in the taskbar tray (a ring that empties as it drops).", "KOS Engine shows this battery as its own icon in the taskbar tray (a ring that empties as it drops).");
    public static string PeripheralTrayShown => L("KOS Engine shows this battery in the tray.", "KOS Engine shows this battery in the tray.");
    public static string PeripheralTrayHidden => L("KOS Engine no longer shows this battery in the tray.", "KOS Engine no longer shows this battery in the tray.");

    public static string PeripheralGamemodeRing => L("Ring", "Ring");
    public static string PeripheralGamemodeRingOffShort => L("Off", "Off");
    public static string PeripheralGamemodeBattery => L("Battery", "Battery");
    public static string PeripheralGamemodeNoBattery => L("No battery", "No battery");
    public static string PeripheralGamemodeRingNote => L("Off turns the ring off. Battery shows the mouse battery on it during gamemode, No battery stops it; when gamemode ends, the ring goes back to Mouse battery on the ring as set above.", "Off turns the ring off. Battery shows the mouse battery on it during gamemode, No battery stops it; when gamemode ends, the ring goes back to Mouse battery on the ring as set above.");

    public static string PeripheralVendorApp(string app) => L($"{app} is running and may overwrite these settings.", $"{app} is running and may overwrite these settings.");
    public static string PeripheralReadFailed(string message) => L($"The device couldn't be read: {message}", $"The device couldn't be read: {message}");
    public static string PeripheralWriteFailed(string message) => L($"Not changed: {message}", $"Not changed: {message}");
    public static string PeripheralApplied(string what) => L($"{what} changed and read back from the device.", $"{what} changed and read back from the device.");

    // Corsair (SABRE v2 PRO, K65 RGB Mini, Virtuoso): the card of what the shared rows don't have
    public static string CorsairHeader => L("Corsair", "Corsair");
    public static string CorsairMotionSync => L("Motion sync", "Motion sync");
    public static string CorsairAngleSnap => L("Angle snapping", "Angle snapping");
    public static string CorsairRipple => L("Ripple control", "Ripple control");
    public static string CorsairMotionSyncNote => L("Syncs the sensor with the USB polling.", "Syncs the sensor with the USB polling.");
    public static string CorsairAngleSnapNote => L("Straightens nearly straight movements.", "Straightens nearly straight movements.");
    public static string CorsairRippleNote => L("Smooths the sensor's jitter at high DPI; adds a little delay.", "Smooths the sensor's jitter at high DPI; adds a little delay.");
    public static string CorsairLiftOff => L("Lift-off distance", "Lift-off distance");
    public static string CorsairLiftLow => L("Low", "Low");
    public static string CorsairLiftMedium => L("Medium", "Medium");
    public static string CorsairLiftHigh => L("High", "High");
    public static string CorsairLiftOffLocked => L("The lift-off distance follows the surface calibration while that is on, so it can't be changed here.", "The lift-off distance follows the surface calibration while that is on, so it can't be changed here.");
    public static string CorsairButtonsHeader => L("Buttons", "Buttons");
    public static string CorsairButtonsNote => L("Stored in the mouse. A left click always stays on one button.", "Stored in the mouse. A left click always stays on one button.");
    public static string CorsairButton1 => L("1 · Left", "1 · Left");
    public static string CorsairButton2 => L("2 · Right", "2 · Right");
    public static string CorsairButton3 => L("3 · Middle (wheel)", "3 · Middle (wheel)");
    public static string CorsairButton4 => L("4 · Back", "4 · Back");
    public static string CorsairButton5 => L("5 · Forward", "5 · Forward");
    public static string CorsairFnLeft => L("Left click", "Left click");
    public static string CorsairFnRight => L("Right click", "Right click");
    public static string CorsairFnMiddle => L("Middle click", "Middle click");
    public static string CorsairFnBack => L("Back", "Back");
    public static string CorsairFnForward => L("Forward", "Forward");
    public static string CorsairFnDpiCycle => L("DPI cycle", "DPI cycle");
    public static string CorsairFnDpiUp => L("DPI up", "DPI up");
    public static string CorsairFnDpiDown => L("DPI down", "DPI down");
    public static string CorsairFnOff => L("Off", "Off");
    public static string CorsairFnCustom => L("Other (set in iCUE)", "Other (set in iCUE)");
    public static string CorsairButtonInvalid => L("choose one of the functions in the list; Other is a function set in iCUE.", "choose one of the functions in the list; Other is a function set in iCUE.");
    public static string CorsairWinLock => L("Win Lock", "Win Lock");
    public static string CorsairWinLockNote => L("Blocks the Windows key while it is on.", "Blocks the Windows key while it is on.");

    // Attack Shark X11 (its own card)
    public static string SharkHeader => L("Attack Shark X11", "Attack Shark X11");
    public static string SharkRipple => L("Ripple control", "Ripple control");
    public static string SharkAngleSnap => L("Angle snap", "Angle snap");
    public static string SharkRippleNote => L("Smooths the sensor's jitter at high DPI; adds a little delay.", "Smooths the sensor's jitter at high DPI; adds a little delay.");
    public static string SharkAngleSnapNote => L("Straightens nearly straight movements.", "Straightens nearly straight movements.");
    public static string SharkStagesHeader => L("DPI stages", "DPI stages");
    public static string SharkStagesNote => L("50 to 22000 DPI (steps of 50 up to 10000, 100 up to 20000, then 200); the colour shows when the stage is chosen.", "50 to 22000 DPI (steps of 50 up to 10000, 100 up to 20000, then 200); the colour shows when the stage is chosen.");
    public static string SharkDeepSleep => L("Deep sleep after (minutes, 1 to 60)", "Deep sleep after (minutes, 1 to 60)");
    public static string SharkDebounce => L("Key response (ms, 4 to 50, even)", "Key response (ms, 4 to 50, even)");
    public static string SharkButtonsHeader => L("Buttons", "Buttons");
    public static string SharkButtonsNote => L("A left click always stays on one button. A macro is set in the macro editor below.", "A left click always stays on one button. A macro is set in the macro editor below.");
    public static string SharkButtonLeft => L("1 · Left", "1 · Left");
    public static string SharkButtonRight => L("2 · Right", "2 · Right");
    public static string SharkButtonMiddle => L("3 · Middle (wheel)", "3 · Middle (wheel)");
    public static string SharkButtonFront => L("4 · Front side", "4 · Front side");
    public static string SharkButtonRear => L("5 · Rear side", "5 · Rear side");
    public static string SharkFnLeft => L("Left click", "Left click");
    public static string SharkFnRight => L("Right click", "Right click");
    public static string SharkFnMiddle => L("Middle click", "Middle click");
    public static string SharkFnForward => L("Forward", "Forward");
    public static string SharkFnBack => L("Back", "Back");
    public static string SharkFnDouble => L("Double click", "Double click");
    public static string SharkFnFire => L("Fire (rapid click)", "Fire (rapid click)");
    public static string SharkFnScrollUp => L("Scroll up", "Scroll up");
    public static string SharkFnScrollDown => L("Scroll down", "Scroll down");
    public static string SharkFnTiltLeft => L("Tilt left", "Tilt left");
    public static string SharkFnTiltRight => L("Tilt right", "Tilt right");
    public static string SharkFnDpiCycle => L("DPI cycle", "DPI cycle");
    public static string SharkFnDpiUp => L("DPI up", "DPI up");
    public static string SharkFnDpiDown => L("DPI down", "DPI down");
    public static string SharkFnPlayPause => L("Play / pause", "Play / pause");
    public static string SharkFnNext => L("Next track", "Next track");
    public static string SharkFnPrevious => L("Previous track", "Previous track");
    public static string SharkFnVolumeUp => L("Volume up", "Volume up");
    public static string SharkFnVolumeDown => L("Volume down", "Volume down");
    public static string SharkFnMute => L("Mute", "Mute");
    public static string SharkFnOff => L("Off", "Off");
    public static string SharkFnKey => L("Key", "Key");
    public static string SharkFnMacro => L("Macro", "Macro");
    public static string SharkButtonInvalid => L("choose a function (and a key for Key; a macro is set in the macro editor).", "choose a function (and a key for Key; a macro is set in the macro editor).");
    public static string SharkColorInvalid => L("the colour is #RRGGBB.", "the colour is #RRGGBB.");
    public static string SharkMacroHeader => L("Macro", "Macro");
    public static string SharkMacroButton => L("On button", "On button");
    public static string SharkMacroLoopsLabel => L("Times", "Times");
    public static string SharkMacroTimes => L("Run the number of times", "Run the number of times");
    public static string SharkMacroUntilPressed => L("Repeat until pressed again", "Repeat until pressed again");
    public static string SharkMacroWhileHeld => L("Repeat while held", "Repeat while held");
    public static string SharkMacroStepsNote => L("One step per line: key down|up and the delay before it in ms (0 to 1270), e.g. \"A down 10\". Mouse1..5 are the mouse buttons. Up to 50 steps.", "One step per line: key down|up and the delay before it in ms (0 to 1270), e.g. \"A down 10\". Mouse1..5 are the mouse buttons. Up to 50 steps.");
    public static string SharkMacroSave => L("Save to the button", "Save to the button");
    public static string SharkMacroLength => L("a macro takes 1 to 50 steps.", "a macro takes 1 to 50 steps.");
    public static string SharkMacroDelay => L("a step's delay goes from 0 to 1270 ms.", "a step's delay goes from 0 to 1270 ms.");
    public static string SharkMacroLoopsInvalid => L("the number of times goes from 1 to 255.", "the number of times goes from 1 to 255.");
    public static string SharkMacroNotAcknowledged => L("The mouse didn't confirm the macro, so the button wasn't changed. Try again with the mouse awake.", "The mouse didn't confirm the macro, so the button wasn't changed. Try again with the mouse awake.");
    public static string SharkGmDebounce => L("Key response in gamemode (ms; empty keeps it)", "Key response in gamemode (ms; empty keeps it)");
    public static string SharkGmDebounceInvalid => L("the key response goes from 4 to 50 ms, even.", "the key response goes from 4 to 50 ms, even.");
    public static string SharkMacroNote => L("The mouse can't report macros: the button runs this one now, but the steps themselves can't be read back.", "The mouse can't report macros: the button runs this one now, but the steps themselves can't be read back.");
    public static string SharkStage(int n) => L($"DPI stage {n}", $"DPI stage {n}");
    public static string SharkStageLabel(int n) => L($"Stage {n}", $"Stage {n}");
    public static string SharkButton(string label) => L($"Button {label}", $"Button {label}");
    public static string SharkMacro(string label) => L($"Macro on button {label}", $"Macro on button {label}");
    public static string PeripheralProfile => L("Onboard profile", "Onboard profile");
    public static string PeripheralSwitches => L("Switches", "Switches");
    public static string PeripheralActuation => L("Actuation (mm)", "Actuation (mm)");
    public static string PeripheralRapidTrigger => L("Rapid trigger", "Rapid trigger");
    public static string PeripheralRtPress => L("Press step (mm)", "Press step (mm)");
    public static string PeripheralRtRelease => L("Release step (mm)", "Release step (mm)");
    public static string PeripheralDeadZone => L("Bottom dead zone (mm)", "Bottom dead zone (mm)");
    public static string PeripheralSwitchesNote => L("Applies the same travel to every key of the active profile (the release point follows the actuation); each key keeps its mode (snap tap, dynamic keystroke…).", "Applies the same travel to every key of the active profile (the release point follows the actuation); each key keeps its mode (snap tap, dynamic keystroke…).");
    public static string PeripheralSwitchesMixed => L("The keys have different values now: Apply sets these on every key.", "The keys have different values now: Apply sets these on every key.");
    public static string PeripheralKeysMixed => L("The chosen keys have different values now: Apply sets these on each of them.", "The chosen keys have different values now: Apply sets these on each of them.");
    public static string PeripheralKeysAll => L("No key chosen: Apply sets every key. Click keys to set only those.", "No key chosen: Apply sets every key. Click keys to set only those.");
    public static string PeripheralKeysSelectAll => L("All keys", "All keys");
    public static string PeripheralKeysClear => L("Clear", "Clear");
    public static string PeripheralSwitchesInvalid => L("enter the travel in millimetres, like 1.5.", "enter the travel in millimetres, like 1.5.");
    public static string PeripheralTravel => L("Key travel", "Key travel");
    public static string PeripheralTravelStart => L("Show key travel", "Show key travel");
    public static string PeripheralTravelStop => L("Stop", "Stop");
    public static string PeripheralTravelHint => L("Press a key: how far it goes shows here live. Nothing is stored.", "Press a key: how far it goes shows here live. Nothing is stored.");
    public static string PeripheralTravelKey(int slot, double mm) => L($"Key slot {slot}: {mm:0.00} mm", $"Key slot {slot}: {mm:0.00} mm");
    public static string PeripheralTravelFailed(string problem) => L($"The key travel couldn't start: {problem}", $"The key travel couldn't start: {problem}");
    public static string PeripheralKeyMode => L("Key mode", "Key mode");
    public static string PeripheralModePlain => L("Normal", "Normal");
    public static string PeripheralModeSnap => L("Snap tap", "Snap tap");
    public static string PeripheralModeToggle => L("Toggle", "Toggle");
    public static string PeripheralModeModTap => L("Mod-tap", "Mod-tap");
    public static string PeripheralModeDks => L("Dynamic keystroke", "Dynamic keystroke");
    public static string PeripheralModeRepeat => L("Repeat while latched", "Repeat while latched");
    public static string PeripheralModeHoldKey => L("Hold", "Hold");
    public static string PeripheralModeTapKey => L("Tap", "Tap");
    public static string PeripheralModeHoldMs => L("Hold after (ms)", "Hold after (ms)");
    public static string PeripheralModeFirstPoint => L("First point (mm)", "First point (mm)");
    public static string PeripheralModeNone => L("—", "—");
    public static string PeripheralModeSnapNote => L("Snap tap pairs the two chosen keys: pressing one releases the other.", "Snap tap pairs the two chosen keys: pressing one releases the other.");
    public static string PeripheralModeSnapNeedsTwo => L("Choose exactly two keys for snap tap.", "Choose exactly two keys for snap tap.");
    public static string PeripheralModeOneKey => L("Choose one key to change its mode (two for snap tap).", "Choose one key to change its mode (two for snap tap).");
    public static string PeripheralModeToggleNote => L("A press latches the key down, the next press releases it.", "A press latches the key down, the next press releases it.");
    public static string PeripheralModeModTapNote => L("Tapped, the key sends Tap; held longer than the time, it sends Hold.", "Tapped, the key sends Tap; held longer than the time, it sends Hold.");
    public static string PeripheralModeDksNote => L("Up to four keys, each with an action at: press past the first point, press past actuation, release above actuation, release above the first point.", "Up to four keys, each with an action at: press past the first point, press past actuation, release above actuation, release above the first point.");
    public static string PeripheralModeInvalid => L("check the key mode's values.", "check the key mode's values.");
    public static readonly string[] PeripheralDksCells = { "—", "Tap", "Press", "Hold" };
    public static string PeripheralRemap => L("Remap", "Remap");
    public static string PeripheralRemapKey => L("Key", "Key");
    public static string PeripheralRemapFn => L("With Fn", "With Fn");
    public static string PeripheralRemapDefault => L("Restore default", "Restore default");
    public static string PeripheralRemapOther => L("(other)", "(other)");
    public static string PeripheralMacros => L("Macros", "Macros");
    public static string PeripheralMacroSlot => L("Macro", "Macro");
    public static string PeripheralMacroRepeat => L("Repeat", "Repeat");
    public static string PeripheralMacroSteps => L("Steps, one per line: key down|up delay-ms (Mouse1..Mouse5 for buttons). Example: A down 20", "Steps, one per line: key down|up delay-ms (Mouse1..Mouse5 for buttons). Example: A down 20");
    public static string PeripheralMacroLoad => L("Read", "Read");
    public static string PeripheralMacroSave => L("Save", "Save");
    public static string PeripheralMacroClear => L("Clear", "Clear");
    public static string PeripheralMacroBind => L("Run on the chosen key", "Run on the chosen key");
    public static string PeripheralMacroBindNote => L("Choose one key to run the macro on it.", "Choose one key to run the macro on it.");
    public static string PeripheralPicture => L("Per-key colors", "Per-key colors");
    public static string PeripheralPicturePaint => L("Paint chosen keys", "Paint chosen keys");
    public static string PeripheralPictureFill => L("Fill all", "Fill all");
    public static string PeripheralPictureSend => L("Send to keyboard", "Send to keyboard");
    public static string PeripheralPictureNote => L("The keyboard can't report its per-key colors, so this picture starts from one color and is kept on this page only. Send replaces the keyboard's picture and shows it; one send every 10 s.", "The keyboard can't report its per-key colors, so this picture starts from one color and is kept on this page only. Send replaces the keyboard's picture and shows it; one send every 10 s.");
    public static string PeripheralPictureSent => L("Per-key colors sent and the picture mode is on. The keyboard can't report its colors back, so they aren't confirmed: check the keys.", "Per-key colors sent and the picture mode is on. The keyboard can't report its colors back, so they aren't confirmed: check the keys.");
    public static readonly string[] PeripheralMacroModes = { "Repeat count", "Toggle", "While held" };
    public static string PeripheralMacroInvalid(int line) => L($"step {line} isn't \"key down|up ms\".", $"step {line} isn't \"key down|up ms\".");
    public static string PeripheralKeysChosen(int n) => n == 1 ? "1 key chosen: Apply sets only it." : $"{n} keys chosen: Apply sets only them.";
    public static string PeripheralSwitchesRange(double step) => L($"0.1 to 3.3 mm, steps of {step:0.###} mm", $"0.1 to 3.3 mm, steps of {step:0.###} mm");
    public static string PeripheralSwitchesStored(int? profile) => L($"The switch travel is stored in the keyboard's profile {profile?.ToString() ?? "(active)"}, not just for this session.", $"The switch travel is stored in the keyboard's profile {profile?.ToString() ?? "(active)"}, not just for this session.");
    public static string PeripheralProfileItem(int n) => L($"Profile {n}", $"Profile {n}");
    public static string PeripheralProfileApplied(int n) => L($"Profile {n} is active and read back; the settings shown are now that profile's.", $"Profile {n} is active and read back; the settings shown are now that profile's.");

    public static string PeripheralPollingApplied(int hz) => L($"Polling rate set to {hz} Hz and read back. Check it in Latency › Mouse.", $"Polling rate set to {hz} Hz and read back. Check it in Latency › Mouse.");
    public static string PeripheralUntestedApplied(string what) => L($"{what} changed on an untested model: check the device behaves as expected.", $"{what} changed on an untested model: check the device behaves as expected.");
    public static string PeripheralStage(int n, DpiStage s) => s.X == s.Y ? $"{n}: {s.X}" : $"{n}: {s.X}×{s.Y}";
    public static string PeripheralDpiRange(PeripheralDpi d) => L($"{d.Min}–{d.Max}", $"{d.Min}–{d.Max}");

    public static string PeripheralsReadFailed(string message) => L($"The HID devices couldn't be read: {message}", $"The HID devices couldn't be read: {message}");
    public static string PeripheralUnnamed(ushort vendorId, ushort productId) => L($"HID device {HidIds(vendorId, productId)}", $"HID device {HidIds(vendorId, productId)}");
    public static string HidIds(ushort vendorId, ushort productId) => L($"{vendorId:X4}:{productId:X4}", $"{vendorId:X4}:{productId:X4}");
    public static string HidInterface(int number) => number < 0 ? "—" : $"MI_{number:X2}";
    public static string HidCollectionNumber(int number) => number < 0 ? "—" : $"COL{number:X2}";
    /// <summary>Interface and collection together (MI_01 COL02, MI_00, COL01), "—" when the path has neither.</summary>
    public static string HidLocation(int iface, int collection) =>
        string.Join(" ", new[] { iface < 0 ? null : HidInterface(iface), collection < 0 ? null : HidCollectionNumber(collection) }.OfType<string>()) is { Length: > 0 } s ? s : "—";
    /// <summary>bcdDevice as major.minor (0x0200 → 2.00).</summary>
    public static string HidRevision(ushort bcd) => L($"{bcd >> 8:X}.{bcd & 0xFF:X2}", $"{bcd >> 8:X}.{bcd & 0xFF:X2}");

    public static string PeripheralKindName(PeripheralKind kind) => kind switch
    {
        PeripheralKind.Mouse => "Mouse", PeripheralKind.Keyboard => "Keyboard", PeripheralKind.Headset => "Headset",
        PeripheralKind.Controller => "Controller", _ => "Other HID device",
    };

    public static string HidUsage(ushort page, ushort usage) => $"{page:X4}:{usage:X4}" + (HidUsageName(page, usage) is { } name ? $" · {name}" : "");

    /// <summary>The name of the common top-level usages; null for the others.</summary>
    public static string? HidUsageName(ushort page, ushort usage) => (page, usage) switch
    {
        (0x01, 0x01) => "Pointer", (0x01, 0x02) => "Mouse", (0x01, 0x04) => "Joystick", (0x01, 0x05) => "Gamepad",
        (0x01, 0x06) => "Keyboard", (0x01, 0x07) => "Keypad", (0x01, 0x80) => "System control",
        (0x0B, 0x05) => "Headset", (0x0C, 0x01) => "Consumer control", (0x0D, _) => "Digitizer", (0x84 or 0x85, _) => "Power",
        ( >= 0xFF00, _) => "Vendor-defined",
        _ => null,
    };

    /// <summary>
    /// A device as text for a support request: ids, product string and every collection. Never the device path or instance id, which
    /// can carry a serial number or a Bluetooth address.
    /// </summary>
    public static string PeripheralReport(HidDevice device)
    {
        var s = new StringBuilder();
        s.AppendLine("KOS Toolbox device report");
        s.AppendLine($"{PeripheralProduct}: {device.Product ?? "(none)"}");
        s.AppendLine($"{PeripheralVidPid}: {HidIds(device.VendorId, device.ProductId)}");
        s.AppendLine($"{PeripheralRevision}: {HidRevision(device.Version)}");
        s.AppendLine($"{Bluetooth}: {(device.Bluetooth ? "yes" : "no")}");
        s.AppendLine($"{PeripheralKindLabel}: {PeripheralKindName(device.Kind)}");
        s.AppendLine($"{PeripheralCollections} ({device.Collections.Count}):");
        foreach (var c in device.Collections)
            s.AppendLine($"  {HidInterface(c.Interface),-6} {HidCollectionNumber(c.Collection),-6} {HidUsage(c.UsagePage, c.Usage),-28}"
                + $"  input {c.InputLength,3}  output {c.OutputLength,3}  feature {c.FeatureLength,3}");
        s.AppendLine(HidLengthsNote);
        return s.ToString();
    }
}
