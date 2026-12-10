using KosToolbox.Core.Audio;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Audio page and the per-device audio settings (its Equalizer tab shows the same panel).</summary>
public static partial class Txt
{
    public static string AudioPlaybackTab => L("Playback", "Reprodução");
    public static string AudioRecordingTab => L("Recording", "Gravação");
    public static string AudioEqualizerTab => L("Equalizer", "Equalizador");
    public static string PageAudio => L("Audio", "Áudio");
    public static string PageAudioSubtitle => L("Playback and recording devices: default device, volume, format, exclusive mode, enhancements and an equalizer for each.", "Dispositivos de reprodução e gravação: dispositivo padrão, volume, formato, modo exclusivo, aprimoramentos e um equalizador para cada um.");
    public static string AudioPlaybackHeader => L("PLAYBACK", "REPRODUÇÃO");
    public static string AudioRecordingHeader => L("RECORDING", "GRAVAÇÃO");
    public static string AudioNone => L("No active audio device found.", "Nenhum dispositivo de áudio ativo encontrado.");
    public static string AudioPlaybackDevice => L("Playback device", "Dispositivo de reprodução");
    public static string AudioRecordingDevice => L("Recording device", "Dispositivo de gravação");
    public static string AudioDefaultBadge => L("Default", "Padrão");
    public static string AudioCommunicationsBadge => L("Communications", "Comunicações");
    public static string AudioMutedBadge => L("Muted", "Mudo");
    public static string AudioDefaultTitle => L("Default device", "Dispositivo padrão");
    public static string AudioMakeDefault => L("Make default", "Definir como padrão");
    public static string AudioMakeCommunications => L("Default for communications", "Padrão para comunicações");
    public static string AudioVolumeTitle => "Volume";
    public static string AudioMute => L("Mute", "Silenciar");
    public static string AudioFormatTitle => L("Format", "Formato");
    public static string AudioFormatNote => L("The sample rate and bit depth Windows mixes this device at in shared mode (the Sound control panel's Default Format).", "A taxa de amostragem e a profundidade de bits em que o Windows mixa este dispositivo no modo compartilhado (o Formato Padrão do painel de controle Som).");
    public static string AudioFormatOnly => L("The device reports no other format at its channel count.", "O dispositivo não informa outro formato com o número de canais dele.");
    public static string AudioExclusiveTitle => L("Exclusive mode", "Modo exclusivo");
    public static string AudioExclusiveAllow => L("Allow apps to take exclusive control of this device", "Permitir que aplicativos assumam o controle exclusivo deste dispositivo");
    public static string AudioExclusivePriority => L("Give exclusive mode apps priority", "Dar prioridade aos aplicativos no modo exclusivo");
    public static string AudioExclusiveNone => L("Windows doesn't report exclusive mode settings for this device.", "O Windows não informa configurações de modo exclusivo para este dispositivo.");
    public static string AudioExclusiveNote => L("Apps in exclusive mode, and those using ASIO or kernel streaming, send their audio straight to the device: Windows' audio effects, enhancements and equalizers don't apply to them.", "Aplicativos no modo exclusivo, e os que usam ASIO ou kernel streaming, mandam o áudio direto para o dispositivo: os efeitos de áudio, aprimoramentos e equalizadores do Windows não se aplicam a eles.");
    public static string AudioEnhancementsTitle => L("Audio enhancements", "Aprimoramentos de áudio");
    public static string AudioEnhancementsOff => L("Turn audio enhancements off", "Desligar aprimoramentos de áudio");
    public static string AudioNoEnhancements => L("This device has no audio enhancements to turn off.", "Este dispositivo não tem aprimoramentos de áudio para desligar.");
    public static string AudioGone => L("The device isn't connected anymore.", "O dispositivo não está mais conectado.");

    public static string AudioReadFailed(string error) => L($"Reading the audio devices failed: {error}", $"A leitura dos dispositivos de áudio falhou: {error}");
    public static string AudioApplied(string device, string state) => $"{device}: {state}.";
    public static string AudioNotConfirmed(string device, string setting, string state) => L($"{device}: {setting} didn't take; the device reads back {state}.", $"{device}: {setting} não pegou; o dispositivo informa {state}.");
    public static string AudioFailed(string device, string setting, string error) => L($"{device}: {setting} failed: {error}", $"{device}: {setting} falhou: {error}");

    public static string AudioFormatText(AudioFormat? f) => f?.ToString() ?? "—";
    public static string AudioVolumeText(int percent) => $"{percent} %";
    public static string AudioVolumeState(int percent) => $"volume {percent} %";
    public static string AudioMuteState(bool muted) => muted ? L("muted", "sem som") : L("not muted", "com som");
    public static string AudioEnhancementsState(bool? off) => off == true ? L("audio enhancements off", "aprimoramentos de áudio desligados") : L("audio enhancements on", "aprimoramentos de áudio ligados");
    public static string AudioExclusiveState(bool? allow, bool? priority) =>
        allow != true ? L("exclusive mode not allowed", "modo exclusivo não permitido") : priority == true ? L("exclusive mode allowed, with priority", "modo exclusivo permitido, com prioridade") : L("exclusive mode allowed, without priority", "modo exclusivo permitido, sem prioridade");
    public static string AudioDefaultState(bool main, bool communications) => (main, communications) switch
    {
        (true, true) => L("the default device, for communications too", "o dispositivo padrão, também para comunicações"),
        (true, false) => L("the default device; another one handles communications", "o dispositivo padrão; outro cuida das comunicações"),
        (false, true) => L("the default communications device", "o dispositivo padrão de comunicações"),
        _ => L("not a default device", "não é um dispositivo padrão"),
    };
    /// <summary>The closed Advanced group's header: how exclusive mode and the enhancements stand (a device that has neither says nothing).</summary>
    public static string AudioAdvancedSummary(bool? exclusive, bool? enhancementsOff) => string.Join(", ", new[]
    {
        exclusive is not { } e ? null : e ? L("exclusive mode on", "modo exclusivo ligado") : L("exclusive mode off", "modo exclusivo desligado"),
        enhancementsOff is not { } off ? null : off ? L("enhancements off", "aprimoramentos desligados") : L("enhancements on", "aprimoramentos ligados"),
    }.Where(s => s is not null)) is { Length: > 0 } text ? char.ToUpper(text[0]) + text[1..] : "";
    public static string AudioDefaultLine(bool main, bool communications) => L($"This is {AudioDefaultState(main, communications)}.", $"Situação: {AudioDefaultState(main, communications)}.");

    /// <summary>The list's second line: the default markers, muted, and the format.</summary>
    public static string AudioRowText(AudioDevice d) => string.Join(" · ", new[]
    {
        d.Default ? AudioDefaultBadge : null, d.DefaultCommunications ? AudioCommunicationsBadge : null, d.Muted ? AudioMutedBadge : null,
        d.Format?.ToString(),
    }.Where(s => s is not null));
}
