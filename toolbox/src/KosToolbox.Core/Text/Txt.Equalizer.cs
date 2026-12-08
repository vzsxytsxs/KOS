using System.Globalization;
using KosToolbox.Core.Audio;

namespace KosToolbox.Core.Text;

/// <summary>Texts for KOS Equalizer (its window shows one page; the per-device audio settings are the Audio page's).</summary>
public static partial class Txt
{
    const string OtherEq = EqRegistration.OtherEqualizerName;

    public static string PageEqualizer => L("Equalizer", "Equalizer");
    public static string PageEqualizerSubtitle => L("A parametric or graphic equalizer for each playback device and microphone, with a profile for gamemode.", "A parametric or graphic equalizer for each playback device and microphone, with a profile for gamemode.");
    public static string EqNone => L("No audio device found.", "No audio device found.");
    public static string EqNotConnected => L("Not connected", "Not connected");
    // Hearing the microphone through the equalizer.
    public static string EqMonitorTitle => L("Hear this microphone", "Hear this microphone");
    public static string EqListen => L("Listen to myself", "Listen to myself");
    public static string EqListenStop => L("Stop listening", "Stop listening");
    public static string EqRecord => L("Record 5 s and play back", "Record 5 s and play back");
    public static string EqRecordStop => L("Stop", "Stop");
    public static string EqMonitoringLive => L("Listening: what the microphone hears plays on the default playback device. Change the equalizer and the sound changes with it.", "Listening: what the microphone hears plays on the default playback device. Change the equalizer and the sound changes with it.");
    public static string EqMonitorNote => L("Use headphones: through speakers the microphone picks the sound up again and it howls. Plays on the default playback device; nothing is saved.", "Use headphones: through speakers the microphone picks the sound up again and it howls. Plays on the default playback device; nothing is saved.");
    public static string EqRecordingNow => L("Recording... speak now", "Recording... speak now");
    public static string EqPlayingBack => L("Playing your recording", "Playing your recording");
    public static string EqMonitorFailed(string why) => L($"Couldn't open the microphone: {why}", $"Couldn't open the microphone: {why}");

    // ---------- KOS Equalizer on this device ----------
    public static string EqCardTitle => L("KOS Equalizer on this device", "KOS Equalizer on this device");
    public static string EqStateOn => L("On", "On");
    public static string EqStateOff => L("Off", "Off");
    public static string EqStateOther => L("Off · " + OtherEq + " is on this device", "Off · " + OtherEq + " is on this device");
    public static string EqStateChanged => L("Changed since it was turned on", "Changed since it was turned on");
    public static string EqStateUnsupported => L("Not available on this device", "Not available on this device");
    public static string EqTurnOn => L("Turn on", "Turn on");
    public static string EqTurnOff => L("Turn off", "Turn off");
    public static string EqBusy => L("Working… Windows Audio restarts, so sound stops for a moment.", "Working… Windows Audio restarts, so sound stops for a moment.");
    public static string EqRestartNote => L("Turning it on or off restarts Windows Audio: sound stops for a moment.", "Turning it on or off restarts Windows Audio: sound stops for a moment.");
    public static string EqOtherNote => L(OtherEq + " is on this device. Turning KOS Equalizer on replaces it; turning KOS Equalizer off puts it back.", OtherEq + " is on this device. Turning KOS Equalizer on replaces it; turning KOS Equalizer off puts it back.");
    public static string EqReplacedNote => L("Replaced " + OtherEq + " on this device; turning KOS Equalizer off puts it back.", "Replaced " + OtherEq + " on this device; turning KOS Equalizer off puts it back.");
    public static string EqEffectNone => L("The effect hasn't reported yet: it starts with the next sound on this device.", "The effect hasn't reported yet: it starts with the next sound on this device.");
    public static string EqNotConnectedNote => L("This device isn't connected, but KOS Equalizer is still on for it: turn it off here, so its registration goes away.", "This device isn't connected, but KOS Equalizer is still on for it: turn it off here, so its registration goes away.");
    public static string EqOffHint => L("KOS Equalizer is off for this device: its profiles are saved and play once it's on.", "KOS Equalizer is off for this device: its profiles are saved and play once it's on.");
    public static string EqClosingAfterChange => L("KOS Equalizer closes once the change in progress finishes.", "KOS Equalizer closes once the change in progress finishes.");
    public static string EqEffect(string line, DateTime? time) => time is { } t ? $"Effect: {line} ({t:g})" : $"Effect: {line}";
    public static string EqStatusFailed(string error) => L($"The state couldn't be read: {error}", $"The state couldn't be read: {error}");
    public static string EqJournalFailed(string error) => L($"KOS Equalizer's registration record couldn't be read: {error}", $"KOS Equalizer's registration record couldn't be read: {error}");

    public static string EqTurnedOn(string device) => L($"KOS Equalizer is on for {device}.", $"KOS Equalizer is on for {device}.");
    public static string EqReplacedToast(string device) => L($"{device}: KOS Equalizer replaced {OtherEq}; turning KOS Equalizer off puts it back.", $"{device}: KOS Equalizer replaced {OtherEq}; turning KOS Equalizer off puts it back.");
    public static string EqOnWithError(string device, string error) => L($"KOS Equalizer is on for {device}, but: {error}", $"KOS Equalizer is on for {device}, but: {error}");
    public static string EqTurnOnFailed(string device, string error) => L($"Turning KOS Equalizer on for {device} failed: {error}", $"Turning KOS Equalizer on for {device} failed: {error}");
    public static string EqTurnedOff(string device, bool otherBack) =>
        $"KOS Equalizer is off for {device}." + (otherBack ? $" {OtherEq} is on it again." : "");
    public static string EqTurnedOffLeft(string device, IEnumerable<string> left) => L($"KOS Equalizer is off for {device}. Changed since it was turned on, so left as found: {string.Join(", ", left)}.", $"KOS Equalizer is off for {device}. Changed since it was turned on, so left as found: {string.Join(", ", left)}.");
    public static string EqOffWithError(string device, string error) => L($"KOS Equalizer is off for {device}, but: {error}", $"KOS Equalizer is off for {device}, but: {error}");
    public static string EqTurnOffFailed(string device, string error) => L($"Turning KOS Equalizer off for {device} failed: {error}", $"Turning KOS Equalizer off for {device} failed: {error}");
    public static string EqNotConfirmed(string device, string state) => L($"{device}: the change didn't take; it reads back {state}.", $"{device}: the change didn't take; it reads back {state}.");

    // ---------- profiles ----------
    public static string EqProfilesTitle => L("Profiles", "Profiles");
    public static string EqActiveLabel => L("Active profile", "Active profile");
    public static string EqFlat => L("Flat (no profile)", "Flat (no profile)");
    public static string EqNew => L("New", "New");
    public static string EqDuplicate => L("Duplicate", "Duplicate");
    public static string EqDelete => L("Delete", "Delete");
    public static string EqRename => L("Rename", "Rename");
    public static string EqNameLabel => L("Name", "Name");
    public static string EqGamemodeLabel => L("Gamemode profile", "Gamemode profile");
    public static string EqGamemodeNone => L("None (the active profile stays)", "None (the active profile stays)");
    public static string EqGamemodeHint => L("KOS Engine switches this device to the gamemode profile while gamemode is on, and back afterwards.", "KOS Engine switches this device to the gamemode profile while gamemode is on, and back afterwards.");
    public static string EqGamemodeNowOn => L("Gamemode is on now: the device plays its gamemode profile.", "Gamemode is on now: the device plays its gamemode profile.");
    public static string EqMasterOn => L("KOS Equalizer on", "KOS Equalizer on");
    public static string EqMasterOff => L("KOS Equalizer off", "KOS Equalizer off");
    public static string EqMasterTip => L("Off: every device plays flat at once (no audio restart); the profiles stay. On: each plays its profile again.", "Off: every device plays flat at once (no audio restart); the profiles stay. On: each plays its profile again.");
    public static string EqBypassedNote => L("KOS Equalizer is off (the switch at the top): every device plays flat; the profiles stay as they are.", "KOS Equalizer is off (the switch at the top): every device plays flat; the profiles stay as they are.");
    public static string EqMasterTurnedOff => L("KOS Equalizer is off: every device plays flat.", "KOS Equalizer is off: every device plays flat.");
    public static string EqMasterTurnedOn => L("KOS Equalizer is on: each device plays its profile again.", "KOS Equalizer is on: each device plays its profile again.");
    public static string EqNewName => L("Profile", "Profile");
    public static string EqImportedName => L("Imported", "Imported");
    public static string EqPresetFootsteps => L("Footsteps (FPS)", "Footsteps (FPS)");
    public static string EqNameLength => L("A name has 1 to 64 characters.", "A name has 1 to 64 characters.");
    public static string EqNameTaken => L("Another profile has this name.", "Another profile has this name.");
    // ---------- volume leveler ----------
    public static string EqLevelerTitle => L("Volume leveler", "Volume leveler");
    public static string EqLevelerToggle => L("Level the volume", "Level the volume");
    public static string EqLevelerTargetLabel => L("Target level", "Target level");
    public static string EqLevelerQuiet => L("Quieter (-24 dB)", "Quieter (-24 dB)");
    public static string EqLevelerNormal => L("Normal (-20 dB)", "Normal (-20 dB)");
    public static string EqLevelerLoud => L("Louder (-16 dB)", "Louder (-16 dB)");
    public static string EqLevelerHint => L("Evens out quiet and loud sound after the equalizer: raises quiet parts by up to 12 dB, lowers loud ones, and never lets a peak past -1 dB. Silence and background hiss aren't raised. Applies whatever profile plays; off when KOS Equalizer is switched off.", "Evens out quiet and loud sound after the equalizer: raises quiet parts by up to 12 dB, lowers loud ones, and never lets a peak past -1 dB. Silence and background hiss aren't raised. Applies whatever profile plays; off when KOS Equalizer is switched off.");
    public static string EqLevelerSet(bool on, string target) => on ? $"Volume leveler on: {target}." : "Volume leveler off.";
    public static string EqCopyName(string name) => L($"{name} copy", $"{name} copy");
    public static string EqConfigFailed(string error) => L($"The profiles couldn't be read, so nothing is saved over them: {error}", $"The profiles couldn't be read, so nothing is saved over them: {error}");
    public static string EqActiveSet(string? profile) => L($"Active profile: {profile ?? "flat"}.", $"Active profile: {profile ?? "flat"}.");
    public static string EqGamemodeSet(string? profile) => L($"Gamemode profile: {profile ?? "none"}.", $"Gamemode profile: {profile ?? "none"}.");
    public static string EqCreated(string profile) => L($"Created {profile}.", $"Created {profile}.");
    public static string EqDeleted(string profile) => L($"Deleted {profile}.", $"Deleted {profile}.");
    public static string EqRenamed(string from, string to) => L($"Renamed {from} to {to}.", $"Renamed {from} to {to}.");
    /// <summary>After a save: what the device plays now (the settings file was written and read back), or that it plays once on.</summary>
    public static string EqPlays(string device, bool on, string? profile) =>
        on ? $"{device} plays {profile ?? "flat"}." : $"Saved; it plays once KOS Equalizer is on for {device}.";
    public static string EqApplyFailed(string device, string error) => L($"{device}: saving or playing the profile failed: {error}", $"{device}: saving or playing the profile failed: {error}");
    public static string EqMasterFailed(string error) => L($"The switch didn't take: {error}", $"The switch didn't take: {error}");
    public static string EqMasterNotAll(bool off, IEnumerable<string> devices) => L($"KOS Equalizer is {(off ? "off" : "on")}, but these devices don't play {(off ? "flat" : "their profile")} (details in the log): {string.Join(", ", devices)}", $"KOS Equalizer is {(off ? "off" : "on")}, but these devices don't play {(off ? "flat" : "their profile")} (details in the log): {string.Join(", ", devices)}");

    // ---------- editor ----------
    public static string EqEditorTitle => L("Editor", "Editor");
    public static string EqParametric => L("Parametric", "Parametric");
    public static string EqPreamp => L("Preamp", "Preamp");
    public static string EqSuggestedTip => L("A preamp that keeps the curve at or below 0 dB, so loud passages don't clip.", "A preamp that keeps the curve at or below 0 dB, so loud passages don't clip.");
    public static string EqFlatEditor => L("Flat: the device plays unchanged. Choose a profile above or create one.", "Flat: the device plays unchanged. Choose a profile above or create one.");
    public static string EqAddBand => L("Add band", "Add band");
    public static string EqRemoveBand => L("Remove band", "Remove band");
    public static string EqBandOn => L("On", "On");
    public static string EqType => L("Type", "Type");
    public static string EqFrequencyHeader => L("Frequency (Hz)", "Frequency (Hz)");
    public static string EqGainHeader => L("Gain (dB)", "Gain (dB)");
    public static string EqFrequency => L("frequency", "frequency");
    public static string EqGain => L("gain", "gain");
    public static string EqQ => L("Q", "Q");
    public static string EqNoBands => L("No bands yet: Add band puts a peak filter at 1 kHz.", "No bands yet: Add band puts a peak filter at 1 kHz.");
    public static string EqResponse => L("Frequency response", "Frequency response");
    public static string EqGraphicBands(int bands) => L($"{bands} bands", $"{bands} bands");
    public static string EqSuggested(double preamp) => L($"Suggested ({EqDb(preamp)})", $"Suggested ({EqDb(preamp)})");
    public static string EqNotANumber(int band, string field) => L($"Band {band}: the {field} isn't a number.", $"Band {band}: the {field} isn't a number.");
    public static string EqFilterName(EqFilterType type) => type switch
    {
        EqFilterType.LowShelf => "Low shelf", EqFilterType.HighShelf => "High shelf", EqFilterType.LowPass => "Low pass",
        EqFilterType.HighPass => "High pass", EqFilterType.Notch => "Notch", EqFilterType.BandPass => "Band pass", _ => "Peak",
    };
    public static string EqDb(double db) => L($"{EqDbShort(db)} dB", $"{EqDbShort(db)} dB");
    public static string EqDbShort(double db) => db.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture);
    /// <summary>"31.5", "1k", "1.25k", "12.5k".</summary>
    public static string EqHz(double hz) => hz >= 1000 ? (hz / 1000).ToString("0.##", CultureInfo.InvariantCulture) + "k" : hz.ToString("0.#", CultureInfo.InvariantCulture);
    /// <summary>A band's number as the editor shows it (a dot for decimals, like the import format).</summary>
    public static string EqNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    public static string EqGraphicTip(double hz, double db) => L($"{EqHz(hz)} Hz: {EqDb(db)}", $"{EqHz(hz)} Hz: {EqDb(db)}");

    // ---------- import and export ----------
    public static string EqImportTitle => L("Import and export", "Import and export");
    public static string EqImportFile => L("Import a file…", "Import a file…");
    public static string EqExport => L("Export…", "Export…");
    public static string EqPasteLabel => L("Or paste Equalizer APO or AutoEQ text (Preamp, Filter and GraphicEQ lines):", "Or paste Equalizer APO or AutoEQ text (Preamp, Filter and GraphicEQ lines):");
    public static string EqImportPaste => L("Import text", "Import text");
    public static string EqExportHint => L("Export writes the active profile as Equalizer APO text.", "Export writes the active profile as Equalizer APO text.");
    public static string EqFileFilter => L("Equalizer text (*.txt)|*.txt|All files (*.*)|*.*", "Equalizer text (*.txt)|*.txt|All files (*.*)|*.*");
    public static string EqImportDialogTitle => L("Import an equalizer profile", "Import an equalizer profile");
    public static string EqExportDialogTitle => L("Export the profile", "Export the profile");
    public static string EqImportTooBig => L("The file is larger than 1 MB: not an equalizer profile.", "The file is larger than 1 MB: not an equalizer profile.");
    public static string EqImportNothing => L("Nothing to import: no Preamp, Filter or GraphicEQ line was understood.", "Nothing to import: no Preamp, Filter or GraphicEQ line was understood.");
    public static string EqImported(string profile) => L($"Imported {profile}.", $"Imported {profile}.");
    public static string EqImportFailed(string error) => L($"Importing failed: {error}", $"Importing failed: {error}");
    public static string EqImportIgnored(IReadOnlyList<string> lines) =>
        "Left out of the import: " + string.Join("; ", lines.Take(5)) + (lines.Count > 5 ? $"; and {lines.Count - 5} more." : ".");
    public static string EqExported(string profile, string path) => L($"Exported {profile} to {path}.", $"Exported {profile} to {path}.");
    public static string EqExportFailed(string error) => L($"Exporting failed: {error}", $"Exporting failed: {error}");

    // ---------- device settings and the list ----------
    public static string EqDeviceSettings => L("Windows audio settings", "Windows audio settings");
    public static string EqRowOn => L("KOS Equalizer on", "KOS Equalizer on");
    public static string EqRowOff => L("Off", "Off");
    public static string EqRowOther => L(OtherEq, OtherEq);
    public static string EqRowChanged => L("Changed since", "Changed since");
    public static string EqRowUnsupported => L("Not available", "Not available");
    /// <summary>The list's second line: default, not connected, KOS Equalizer's state and the active profile.</summary>
    public static string EqRowText(bool isDefault, bool connected, string? state, string? profile) => string.Join(" · ", new[]
    {
        isDefault ? AudioDefaultBadge : null, connected ? null : EqNotConnected, state, profile,
    }.Where(s => !string.IsNullOrEmpty(s)));
}
