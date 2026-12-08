using KosToolbox.Core.Audio;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Audio page and the per-device audio settings (KOS Equalizer shows the same panel).</summary>
public static partial class Txt
{
    public static string PageAudio => L("Audio", "Audio");
    public static string PageAudioSubtitle => L("Playback and recording devices: default device, volume, format, exclusive mode and enhancements.", "Playback and recording devices: default device, volume, format, exclusive mode and enhancements.");
    public static string AudioPlaybackHeader => L("PLAYBACK", "PLAYBACK");
    public static string AudioRecordingHeader => L("RECORDING", "RECORDING");
    public static string AudioNone => L("No active audio device found.", "No active audio device found.");
    public static string AudioPlaybackDevice => L("Playback device", "Playback device");
    public static string AudioRecordingDevice => L("Recording device", "Recording device");
    public static string AudioDefaultBadge => L("Default", "Default");
    public static string AudioCommunicationsBadge => L("Communications", "Communications");
    public static string AudioMutedBadge => L("Muted", "Muted");
    public static string AudioDefaultTitle => L("Default device", "Default device");
    public static string AudioMakeDefault => L("Make default", "Make default");
    public static string AudioMakeCommunications => L("Default for communications", "Default for communications");
    public static string AudioVolumeTitle => L("Volume", "Volume");
    public static string AudioMute => L("Mute", "Mute");
    public static string AudioFormatTitle => L("Format", "Format");
    public static string AudioFormatNote => L("The sample rate and bit depth Windows mixes this device at in shared mode (the Sound control panel's Default Format).", "The sample rate and bit depth Windows mixes this device at in shared mode (the Sound control panel's Default Format).");
    public static string AudioFormatOnly => L("The device reports no other format at its channel count.", "The device reports no other format at its channel count.");
    public static string AudioExclusiveTitle => L("Exclusive mode", "Exclusive mode");
    public static string AudioExclusiveAllow => L("Allow apps to take exclusive control of this device", "Allow apps to take exclusive control of this device");
    public static string AudioExclusivePriority => L("Give exclusive mode apps priority", "Give exclusive mode apps priority");
    public static string AudioExclusiveNone => L("Windows doesn't report exclusive mode settings for this device.", "Windows doesn't report exclusive mode settings for this device.");
    public static string AudioExclusiveNote => L("Apps in exclusive mode, and those using ASIO or kernel streaming, send their audio straight to the device: Windows' audio effects, enhancements and equalizers don't apply to them.", "Apps in exclusive mode, and those using ASIO or kernel streaming, send their audio straight to the device: Windows' audio effects, enhancements and equalizers don't apply to them.");
    public static string AudioEnhancementsTitle => L("Audio enhancements", "Audio enhancements");
    public static string AudioEnhancementsOff => L("Turn audio enhancements off", "Turn audio enhancements off");
    public static string AudioNoEnhancements => L("This device has no audio enhancements to turn off.", "This device has no audio enhancements to turn off.");
    public static string AudioGone => L("The device isn't connected anymore.", "The device isn't connected anymore.");

    public static string AudioReadFailed(string error) => L($"Reading the audio devices failed: {error}", $"Reading the audio devices failed: {error}");
    public static string AudioApplied(string device, string state) => L($"{device}: {state}.", $"{device}: {state}.");
    public static string AudioNotConfirmed(string device, string setting, string state) => L($"{device}: {setting} didn't take; the device reads back {state}.", $"{device}: {setting} didn't take; the device reads back {state}.");
    public static string AudioFailed(string device, string setting, string error) => L($"{device}: {setting} failed: {error}", $"{device}: {setting} failed: {error}");

    public static string AudioFormatText(AudioFormat? f) => f?.ToString() ?? "—";
    public static string AudioVolumeText(int percent) => L($"{percent} %", $"{percent} %");
    public static string AudioVolumeState(int percent) => L($"volume {percent} %", $"volume {percent} %");
    public static string AudioMuteState(bool muted) => muted ? "muted" : "not muted";
    public static string AudioEnhancementsState(bool? off) => off == true ? "audio enhancements off" : "audio enhancements on";
    public static string AudioExclusiveState(bool? allow, bool? priority) =>
        allow != true ? "exclusive mode not allowed" : priority == true ? "exclusive mode allowed, with priority" : "exclusive mode allowed, without priority";
    public static string AudioDefaultState(bool main, bool communications) => (main, communications) switch
    {
        (true, true) => "the default device, for communications too",
        (true, false) => "the default device; another one handles communications",
        (false, true) => "the default communications device",
        _ => "not a default device",
    };
    public static string AudioDefaultLine(bool main, bool communications) => L($"This is {AudioDefaultState(main, communications)}.", $"This is {AudioDefaultState(main, communications)}.");

    /// <summary>The list's second line: the default markers, muted, and the format.</summary>
    public static string AudioRowText(AudioDevice d) => string.Join(" · ", new[]
    {
        d.Default ? AudioDefaultBadge : null, d.DefaultCommunications ? AudioCommunicationsBadge : null, d.Muted ? AudioMutedBadge : null,
        d.Format?.ToString(),
    }.Where(s => s is not null));
}
