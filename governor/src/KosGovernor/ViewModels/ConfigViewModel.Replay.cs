using System.Globalization;
using System.Windows.Input;
using KosGovernor.Core;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>KOS Engine's instant replay (its own tab): on or off, when, the picture, the sound, the folder and the two keys. What this
/// GPU's encoder can do comes from "KosReplay.exe --probe", read once when the tab opens.</summary>
public sealed partial class ConfigViewModel
{
    public ICommand ChangeReplaySaveHotkeyCommand { get; private set; } = null!;
    public ICommand ChangeReplayToggleHotkeyCommand { get; private set; } = null!;
    public ICommand ChooseReplayFolderCommand { get; private set; } = null!;
    public ICommand DefaultReplayFolderCommand { get; private set; } = null!;
    public ICommand AddReplayAppCommand { get; private set; } = null!;
    public ICommand ClearReplayAppsCommand { get; private set; } = null!;

    ReplayProbe? _probe;
    bool _probing;

    void InitReplay()
    {
        ChangeReplaySaveHotkeyCommand = new RelayCommand(() => Capture("replay-save"));
        ChangeReplayToggleHotkeyCommand = new RelayCommand(() => Capture("replay-toggle"));
        ChooseReplayFolderCommand = new RelayCommand(ChooseReplayFolder);
        DefaultReplayFolderCommand = new RelayCommand(() => Mutate(c => c.Replay.Folder = null, "Clips go to Videos\\KOS Replays."));
        AddReplayAppCommand = new RelayCommand(AddReplayApp);
        ClearReplayAppsCommand = new RelayCommand(() => Mutate(c => c.Replay.Apps.Clear(), "No programs chosen."));
    }

    ReplaySettings R => _config.Replay;

    /// <summary>Reads the GPU's encoders once, off the interface thread (the tab shows "Checking…" meanwhile).</summary>
    public void ProbeReplay()
    {
        if (_probe is not null || _probing) return;
        _probing = true;
        RaiseReplay();
        Task.Run(() => ReplayProbe.Run(EngineHost.ReplayPath)).ContinueWith(t =>
        {
            _probe = t.IsCompletedSuccessfully ? t.Result : new ReplayProbe([], [], [], "The check failed.");
            _probing = false;
            RaiseReplay();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public bool ReplayAvailable => _probe is { Unavailable: null };
    public string ReplayEncoderText => _probing || _probe is null ? "Checking this GPU's encoder…"
        : _probe.Unavailable is { } why ? $"Unavailable: {why}"
        : $"Encoder: {string.Join(", ", _probe.Encoders.Select(e => e.Name))}";

    public bool ReplayOn
    {
        get => R.Enabled;
        set
        {
            if (value == R.Enabled) return;
            if (value && !ReplayAvailable) { _main.Report(_probe?.Unavailable ?? "The GPU's encoder is still being checked.", true); RaiseReplay(); return; }
            Mutate(c => c.Replay.Enabled = value, value ? R.When == ReplayWhen.Gamemode ? "Instant replay on: it records while gamemode is on." : "Instant replay on: it records now." : "Instant replay off: KosReplay.exe isn't running.");
        }
    }

    public bool ReplayWhenGamemode { get => R.When == ReplayWhen.Gamemode; set { if (value) Mutate(c => c.Replay.When = ReplayWhen.Gamemode, "The replay records while gamemode is on."); } }
    public bool ReplayWhenAlways { get => R.When == ReplayWhen.Always; set { if (value) Mutate(c => c.Replay.When = ReplayWhen.Always, "The replay records all the time while it is on."); } }

    public static IReadOnlyList<string> ReplayResolutions { get; } = ["Native", "1080p", "720p"];
    public string ReplayResolution
    {
        get => R.Height switch { 0 => "Native", 720 => "720p", _ => "1080p" };
        set
        {
            var h = value switch { "Native" => 0, "720p" => 720, _ => 1080 };
            if (h != R.Height) Mutate(c => c.Replay.Height = h, $"Clips are recorded at {value}.");
        }
    }

    public static IReadOnlyList<int> ReplayFrameRates => ReplaySettings.FrameRates;
    public int ReplayFps { get => R.Fps; set { if (value != R.Fps) Mutate(c => c.Replay.Fps = value, $"Clips are recorded at {value} FPS."); } }

    /// <summary>Only the codecs this GPU's hardware encoder has (H.264 always shown while checking).</summary>
    public IReadOnlyList<string> ReplayCodecs => _probe is { Encoders.Count: > 0 } p ? p.Encoders.Select(e => CodecName(e.Codec)).ToList() : [CodecName(R.Codec)];
    public string ReplayCodec
    {
        get => CodecName(R.Codec);
        set
        {
            var id = value switch { "HEVC" => "hevc", "AV1" => "av1", _ => "h264" };
            if (id != R.Codec) Mutate(c => c.Replay.Codec = id, $"Clips are encoded as {value}.");
        }
    }
    static string CodecName(string id) => id switch { "hevc" => "HEVC", "av1" => "AV1", _ => "H.264" };

    public static IReadOnlyList<string> ReplayQualities { get; } = ["Low", "Medium", "High", "Custom bitrate"];
    public string ReplayQuality
    {
        get => R.Quality == Core.ReplayQuality.Custom ? "Custom bitrate" : R.Quality.ToString();
        set
        {
            var q = value == "Custom bitrate" ? Core.ReplayQuality.Custom : Enum.TryParse<Core.ReplayQuality>(value, out var v) ? v : Core.ReplayQuality.High;
            if (q != R.Quality) Mutate(c => c.Replay.Quality = q, $"Replay quality: {value}.");
        }
    }
    public bool ReplayCustomBitrate => R.Quality == Core.ReplayQuality.Custom;
    public string ReplayKbps
    {
        get => (R.Kbps / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
        set
        {
            if (!double.TryParse(value?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var mbps)) { _main.Report("Enter the bitrate in Mbit/s, like 20.", true); RaiseReplay(); return; }
            var kbps = (int)Math.Round(mbps * 1000);
            if (kbps != R.Kbps) Mutate(c => c.Replay.Kbps = kbps, $"Replay bitrate: {mbps:0.#} Mbit/s.");
        }
    }
    /// <summary>The bitrate the chosen quality gives (for "native", at this screen's height), and the memory the clip holds.</summary>
    public string ReplayBitrateText
    {
        get
        {
            var height = R.Height == 0 ? (int)System.Windows.SystemParameters.PrimaryScreenHeight : R.Height;
            var kbps = ReplaySettings.EffectiveKbps(R.Quality, R.Kbps, height, R.Fps, R.Codec, R.Seconds);
            var mb = (long)kbps * 1000 / 8 * R.Seconds / (1024 * 1024);
            return $"{kbps / 1000.0:0.#} Mbit/s · about {mb} MB of memory for {SecondsText(R.Seconds)}";
        }
    }

    public int ReplaySeconds { get => R.Seconds; set { var s = Math.Clamp(value / 15 * 15, ReplaySettings.MinSeconds, ReplaySettings.MaxSeconds); if (s != R.Seconds) Mutate(c => c.Replay.Seconds = s); } }
    public string ReplaySecondsText => $"Clip length: {SecondsText(R.Seconds)}";
    static string SecondsText(int s) => s % 60 == 0 ? $"{s / 60} min" : s > 60 ? $"{s / 60} min {s % 60} s" : $"{s} s";

    public bool ReplayOnlyGame { get => R.OnlyGame; set { if (value != R.OnlyGame) Mutate(c => c.Replay.OnlyGame = value, value ? "Only the game's window is recorded (the monitor when none is in front)." : "The whole monitor is recorded."); } }

    public bool ReplayAudioNone { get => R.Audio == ReplayAudio.None; set { if (value) Mutate(c => c.Replay.Audio = ReplayAudio.None, "No program sound is recorded."); } }
    public bool ReplayAudioSystem { get => R.Audio == ReplayAudio.System; set { if (value) Mutate(c => c.Replay.Audio = ReplayAudio.System, "The PC's whole sound is recorded."); } }
    public bool ReplayAudioApps
    {
        get => R.Audio == ReplayAudio.Apps;
        set
        {
            if (!value || R.Audio == ReplayAudio.Apps) return;
            if (R.Apps.Count == 0) { _main.Report("Add a program first: pick one playing sound, or type its name (game.exe).", true); RaiseReplay(); return; }
            Mutate(c => c.Replay.Audio = ReplayAudio.Apps, "Only the chosen programs' sound is recorded.");
        }
    }
    public string ReplayAppsText => R.Apps.Count == 0 ? "No programs chosen" : string.Join(", ", R.Apps);
    /// <summary>Programs playing sound now (from the probe), to pick from; a name can also be typed.</summary>
    public IReadOnlyList<string> ReplaySoundApps => _probe?.Apps ?? [];
    string _newApp = "";
    public string ReplayNewApp { get => _newApp; set => Set(ref _newApp, value?.Trim() ?? ""); }

    void AddReplayApp()
    {
        var name = _newApp.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || _newApp.Length == 0 ? _newApp : _newApp + ".exe";
        if (ReplaySettings.AppProblem(name) is { } problem) { _main.Report(problem, true); return; }
        if (R.Apps.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        if (Mutate(c => c.Replay.Apps.Add(name), $"{name}'s sound can be recorded.")) ReplayNewApp = "";
    }

    public sealed record MicChoice(string? Id, string Name);
    public IReadOnlyList<MicChoice> ReplayMics =>
        new[] { new MicChoice(null, "Off"), new MicChoice("default", "Windows' default microphone") }
            .Concat((_probe?.Mics ?? []).Select(m => new MicChoice(m.Id, m.Name)))
            .Concat(R.Mic is { } id && id != "default" && _probe?.Mics.All(m => m.Id != id) != false ? [new MicChoice(id, "The chosen microphone (not connected)")] : []).ToList();
    public MicChoice? ReplayMic
    {
        get => ReplayMics.FirstOrDefault(m => m.Id == R.Mic);
        set { if (value is not null && value.Id != R.Mic) Mutate(c => c.Replay.Mic = value.Id, value.Id is null ? "The microphone isn't recorded." : $"The replay records {value.Name}."); }
    }
    public bool ReplayMicOn => R.Mic is not null;

    public int ReplayOutVolume { get => R.OutVolume; set { if (value != R.OutVolume) Mutate(c => c.Replay.OutVolume = Math.Clamp(value, 0, ReplaySettings.MaxVolume)); } }
    public int ReplayMicVolume { get => R.MicVolume; set { if (value != R.MicVolume) Mutate(c => c.Replay.MicVolume = Math.Clamp(value, 0, ReplaySettings.MaxVolume)); } }
    public bool ReplaySeparateTracks { get => R.SeparateTracks; set { if (value != R.SeparateTracks) Mutate(c => c.Replay.SeparateTracks = value, value ? "Clips also get the sound in separate tracks." : "Clips get one mixed sound track."); } }

    public string ReplayFolderText => R.Folder ?? "Videos\\KOS Replays";
    void ChooseReplayFolder()
    {
        var pick = new OpenFolderDialog { Title = "Folder for clips" };
        if (pick.ShowDialog() != true) return;
        if (ScreenshotSettings.FolderProblem(pick.FolderName) is not null) { _main.Report("The clip folder must be a full local path, like D:\\Clips.", true); return; }
        Mutate(c => c.Replay.Folder = pick.FolderName, $"Clips go to {pick.FolderName}.");
    }
    public string ReplayLimitGb
    {
        get => R.FolderLimitGb.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var gb)) { _main.Report("Enter the limit in GB (0 for none).", true); RaiseReplay(); return; }
            if (gb != R.FolderLimitGb) Mutate(c => c.Replay.FolderLimitGb = gb, gb == 0 ? "Old clips are never deleted." : $"The oldest clips go when the folder's clips pass {gb} GB.");
        }
    }

    public string ReplaySaveHotkeyText => _capturing && _captureFor == "replay-save" ? PressKeys : KeyText(R.SaveHotkey);
    public string ReplayToggleHotkeyText => _capturing && _captureFor == "replay-toggle" ? PressKeys : KeyText(R.ToggleHotkey);

    static readonly string[] ReplayNames =
    [
        nameof(ReplayAvailable), nameof(ReplayEncoderText), nameof(ReplayOn), nameof(ReplayWhenGamemode), nameof(ReplayWhenAlways), nameof(ReplayResolution),
        nameof(ReplayFps), nameof(ReplayCodecs), nameof(ReplayCodec), nameof(ReplayQuality), nameof(ReplayCustomBitrate), nameof(ReplayKbps), nameof(ReplayBitrateText),
        nameof(ReplaySeconds), nameof(ReplaySecondsText), nameof(ReplayOnlyGame), nameof(ReplayAudioNone), nameof(ReplayAudioSystem), nameof(ReplayAudioApps),
        nameof(ReplayAppsText), nameof(ReplaySoundApps), nameof(ReplayMics), nameof(ReplayMic), nameof(ReplayMicOn), nameof(ReplayOutVolume), nameof(ReplayMicVolume),
        nameof(ReplaySeparateTracks), nameof(ReplayFolderText), nameof(ReplayLimitGb), nameof(ReplaySaveHotkeyText), nameof(ReplayToggleHotkeyText),
    ];

    void RaiseReplay() { foreach (var n in ReplayNames) Raise(n); }
}
