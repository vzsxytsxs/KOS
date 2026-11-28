using KosToolbox.Core.Audio;

namespace KosToolbox.ViewModels;

/// <summary>
/// What the Audio page and a device's settings read and change in Windows' audio devices. <see cref="RealAudioService"/> is the one in the
/// app (each member is one call to <see cref="AudioDevices"/>); tests give the view models a fake. The pure helpers of
/// <see cref="AudioSettings"/> are still called directly.
/// </summary>
internal interface IAudioService
{
    List<AudioDevice> List();
    AudioDevice? Read(string id);
    List<AudioFormat> SupportedFormats(string id);
    void SetDefault(string id, bool communications);
    void SetVolume(string id, float level);
    void SetMute(string id, bool mute);
    void SetFormat(string id, AudioFormat format);
    void SetExclusive(string id, bool allow, bool priority);
    void SetEnhancementsOff(string id, bool off);
}

/// <summary>Straight to <see cref="AudioDevices"/> (the Core audio endpoints, COM).</summary>
internal sealed class RealAudioService : IAudioService
{
    public List<AudioDevice> List() => AudioDevices.List();
    public AudioDevice? Read(string id) => AudioDevices.Read(id);
    public List<AudioFormat> SupportedFormats(string id) => AudioDevices.SupportedFormats(id);
    public void SetDefault(string id, bool communications) => AudioDevices.SetDefault(id, communications);
    public void SetVolume(string id, float level) => AudioDevices.SetVolume(id, level);
    public void SetMute(string id, bool mute) => AudioDevices.SetMute(id, mute);
    public void SetFormat(string id, AudioFormat format) => AudioDevices.SetFormat(id, format);
    public void SetExclusive(string id, bool allow, bool priority) => AudioDevices.SetExclusive(id, allow, priority);
    public void SetEnhancementsOff(string id, bool off) => AudioDevices.SetEnhancementsOff(id, off);
}
