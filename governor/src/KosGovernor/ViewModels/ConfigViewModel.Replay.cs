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
        AutoClipGames = [new(() => _config, Mutate, cs2: true), new(() => _config, Mutate, cs2: false)];
        ChangeReplaySaveHotkeyCommand = new RelayCommand(() => Capture("replay-save"));
        ChangeReplayToggleHotkeyCommand = new RelayCommand(() => Capture("replay-toggle"));
        ChooseReplayFolderCommand = new RelayCommand(ChooseReplayFolder);
        DefaultReplayFolderCommand = new RelayCommand(() => Mutate(c => c.Replay.Folder = null, Txt.GcClipsGoTo(Txt.GcReplayDefaultFolder)));
        AddReplayAppCommand = new RelayCommand(AddReplayApp);
        ClearReplayAppsCommand = new RelayCommand(() => Mutate(c => c.Replay.Apps.Clear(), Txt.GcNoProgramsChosenDone));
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
            _probe = t.IsCompletedSuccessfully ? t.Result : new ReplayProbe([], [], [], Txt.GcCheckFailed);
            _probing = false;
            RaiseReplay();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public bool ReplayAvailable => _probe is { Unavailable: null };
    public string ReplayEncoderText => _probing || _probe is null ? Txt.GcCheckingEncoder
        : _probe.Unavailable is { } why ? Txt.GcUnavailable(why)
        : Txt.GcEncoder(string.Join(", ", _probe.Encoders.Select(e => e.Name)));

    public bool ReplayOn
    {
        get => R.Enabled;
        set
        {
            if (value == R.Enabled) return;
            if (value && !ReplayAvailable) { _main.Report(_probe?.Unavailable ?? Txt.GcEncoderChecking, true); RaiseReplay(); return; }
            Mutate(c => c.Replay.Enabled = value, value ? R.When == ReplayWhen.Gamemode ? Txt.GcReplayOnGamemode : Txt.GcReplayOnNow : Txt.GcReplayOff);
        }
    }

    public bool ReplayWhenGamemode { get => R.When == ReplayWhen.Gamemode; set { if (value) Mutate(c => c.Replay.When = ReplayWhen.Gamemode, Txt.GcReplayWhenGamemode); } }
    public bool ReplayWhenAlways { get => R.When == ReplayWhen.Always; set { if (value) Mutate(c => c.Replay.When = ReplayWhen.Always, Txt.GcReplayWhenAlways); } }

    public static IReadOnlyList<string> ReplayResolutions => [Txt.NativePill, "1080p", "720p"];
    public string ReplayResolution
    {
        get => R.Height switch { 0 => Txt.NativePill, 720 => "720p", _ => "1080p" };
        set
        {
            var h = value == Txt.NativePill ? 0 : value == "720p" ? 720 : 1080;
            if (h != R.Height) Mutate(c => c.Replay.Height = h, Txt.GcClipsRecordedAt(value));
        }
    }

    public static IReadOnlyList<int> ReplayFrameRates => ReplaySettings.FrameRates;
    public int ReplayFps { get => R.Fps; set { if (value != R.Fps) Mutate(c => c.Replay.Fps = value, Txt.GcClipsFps(value)); } }

    /// <summary>Only the codecs this GPU's hardware encoder has (H.264 always shown while checking).</summary>
    public IReadOnlyList<string> ReplayCodecs => _probe is { Encoders.Count: > 0 } p ? p.Encoders.Select(e => CodecName(e.Codec)).ToList() : [CodecName(R.Codec)];
    public string ReplayCodec
    {
        get => CodecName(R.Codec);
        set
        {
            var id = value switch { "HEVC" => "hevc", "AV1" => "av1", _ => "h264" };
            if (id != R.Codec) Mutate(c => c.Replay.Codec = id, Txt.GcClipsEncodedAs(value));
        }
    }
    static string CodecName(string id) => id switch { "hevc" => "HEVC", "av1" => "AV1", _ => "H.264" };

    /// <summary>In the order of <see cref="Core.ReplayQuality"/> (Low, Medium, High, Custom).</summary>
    public static IReadOnlyList<string> ReplayQualities => [Txt.GcQualityLow, Txt.GcQualityMedium, Txt.GcQualityHigh, Txt.GcQualityCustom];
    public string ReplayQuality
    {
        get => ReplayQualities[(int)R.Quality];
        set
        {
            var i = ReplayQualities.ToList().IndexOf(value);
            var q = i < 0 ? Core.ReplayQuality.High : (Core.ReplayQuality)i;
            if (q != R.Quality) Mutate(c => c.Replay.Quality = q, Txt.GcReplayQuality(value));
        }
    }
    public bool ReplayCustomBitrate => R.Quality == Core.ReplayQuality.Custom;
    public string ReplayKbps
    {
        get => (R.Kbps / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
        set
        {
            if (!double.TryParse(value?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var mbps)) { _main.Report(Txt.GcEnterBitrate, true); RaiseReplay(); return; }
            var kbps = (int)Math.Round(mbps * 1000);
            if (kbps != R.Kbps) Mutate(c => c.Replay.Kbps = kbps, Txt.GcReplayBitrate($"{mbps:0.#}"));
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
            return Txt.GcReplayBitrateText($"{kbps / 1000.0:0.#}", mb, SecondsText(R.Seconds));
        }
    }

    public int ReplaySeconds { get => R.Seconds; set { var s = Math.Clamp(value / 15 * 15, ReplaySettings.MinSeconds, ReplaySettings.MaxSeconds); if (s != R.Seconds) Mutate(c => c.Replay.Seconds = s); } }
    public string ReplaySecondsText => Txt.GcClipLength(SecondsText(R.Seconds));
    static string SecondsText(int s) => s % 60 == 0 ? $"{s / 60} min" : s > 60 ? $"{s / 60} min {s % 60} s" : $"{s} s";

    public bool ReplayOnlyGame { get => R.OnlyGame; set { if (value != R.OnlyGame) Mutate(c => c.Replay.OnlyGame = value, Txt.GcOnlyGame(value)); } }

    public bool ReplayAudioNone { get => R.Audio == ReplayAudio.None; set { if (value) Mutate(c => c.Replay.Audio = ReplayAudio.None, Txt.GcNoSound); } }
    public bool ReplayAudioSystem { get => R.Audio == ReplayAudio.System; set { if (value) Mutate(c => c.Replay.Audio = ReplayAudio.System, Txt.GcSystemSound); } }
    public bool ReplayAudioApps
    {
        get => R.Audio == ReplayAudio.Apps;
        set
        {
            if (!value || R.Audio == ReplayAudio.Apps) return;
            if (R.Apps.Count == 0) { _main.Report(Txt.GcAddProgramFirst, true); RaiseReplay(); return; }
            Mutate(c => c.Replay.Audio = ReplayAudio.Apps, Txt.GcAppsSound);
        }
    }
    public string ReplayAppsText => R.Apps.Count == 0 ? Txt.GcNoProgramsChosen : string.Join(", ", R.Apps);
    /// <summary>Programs playing sound now (from the probe), to pick from; a name can also be typed.</summary>
    public IReadOnlyList<string> ReplaySoundApps => _probe?.Apps ?? [];
    string _newApp = "";
    public string ReplayNewApp { get => _newApp; set => Set(ref _newApp, value?.Trim() ?? ""); }

    void AddReplayApp()
    {
        var name = _newApp.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || _newApp.Length == 0 ? _newApp : _newApp + ".exe";
        if (ReplaySettings.AppProblem(name) is { } problem) { _main.Report(problem, true); return; }
        if (R.Apps.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        if (Mutate(c => c.Replay.Apps.Add(name), Txt.GcAppSoundAdded(name))) ReplayNewApp = "";
    }

    public sealed record MicChoice(string? Id, string Name);
    public IReadOnlyList<MicChoice> ReplayMics =>
        new[] { new MicChoice(null, Txt.Off), new MicChoice("default", Txt.GcDefaultMic) }
            .Concat((_probe?.Mics ?? []).Select(m => new MicChoice(m.Id, m.Name)))
            .Concat(R.Mic is { } id && id != "default" && _probe?.Mics.All(m => m.Id != id) != false ? [new MicChoice(id, Txt.GcChosenMicGone)] : []).ToList();
    public MicChoice? ReplayMic
    {
        get => ReplayMics.FirstOrDefault(m => m.Id == R.Mic);
        set { if (value is not null && value.Id != R.Mic) Mutate(c => c.Replay.Mic = value.Id, value.Id is null ? Txt.GcMicOff : Txt.GcMicOn(value.Name)); }
    }
    public bool ReplayMicOn => R.Mic is not null;

    public int ReplayOutVolume { get => R.OutVolume; set { if (value != R.OutVolume) Mutate(c => c.Replay.OutVolume = Math.Clamp(value, 0, ReplaySettings.MaxVolume)); } }
    public int ReplayMicVolume { get => R.MicVolume; set { if (value != R.MicVolume) Mutate(c => c.Replay.MicVolume = Math.Clamp(value, 0, ReplaySettings.MaxVolume)); } }
    public bool ReplaySeparateTracks { get => R.SeparateTracks; set { if (value != R.SeparateTracks) Mutate(c => c.Replay.SeparateTracks = value, Txt.GcSeparateTracks(value)); } }

    public string ReplayFolderText => R.Folder ?? Txt.GcReplayDefaultFolder;
    void ChooseReplayFolder()
    {
        var pick = new OpenFolderDialog { Title = Txt.GcClipFolder };
        if (pick.ShowDialog() != true) return;
        if (ScreenshotSettings.FolderProblem(pick.FolderName) is not null) { _main.Report(Txt.GcClipFolderFull, true); return; }
        Mutate(c => c.Replay.Folder = pick.FolderName, Txt.GcClipsGoTo(pick.FolderName));
    }
    public string ReplayLimitGb
    {
        get => R.FolderLimitGb.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var gb)) { _main.Report(Txt.GcEnterLimit, true); RaiseReplay(); return; }
            if (gb != R.FolderLimitGb) Mutate(c => c.Replay.FolderLimitGb = gb, Txt.GcClipsKept(gb));
        }
    }

    public string ReplaySaveHotkeyText => _capturing && _captureFor == "replay-save" ? PressKeys : KeyText(R.SaveHotkey);
    public string ReplayToggleHotkeyText => _capturing && _captureFor == "replay-toggle" ? PressKeys : KeyText(R.ToggleHotkey);

    // ---------- automatic clips ----------
    public IReadOnlyList<AutoClipRow> AutoClipGames { get; private set; } = [];
    public bool AutoClipNotices { get => R.AutoClips.Notice; set { if (value != R.AutoClips.Notice) Mutate(c => c.Replay.AutoClips.Notice = value); } }
    /// <summary>Whether the engine receives each game's data now (while the page is shown, at every refresh).</summary>
    public void FollowAutoClips()
    {
        var (engine, status) = (Names.EngineRunning, AutoClipStatus.Read());
        foreach (var g in AutoClipGames) g.Follow(engine, status);
    }

    static readonly string[] ReplayNames =
    [
        nameof(ReplayAvailable), nameof(ReplayEncoderText), nameof(ReplayOn), nameof(ReplayWhenGamemode), nameof(ReplayWhenAlways), nameof(ReplayResolution),
        nameof(ReplayFps), nameof(ReplayCodecs), nameof(ReplayCodec), nameof(ReplayQuality), nameof(ReplayCustomBitrate), nameof(ReplayKbps), nameof(ReplayBitrateText),
        nameof(ReplaySeconds), nameof(ReplaySecondsText), nameof(ReplayOnlyGame), nameof(ReplayAudioNone), nameof(ReplayAudioSystem), nameof(ReplayAudioApps),
        nameof(ReplayAppsText), nameof(ReplaySoundApps), nameof(ReplayMics), nameof(ReplayMic), nameof(ReplayMicOn), nameof(ReplayOutVolume), nameof(ReplayMicVolume),
        nameof(ReplaySeparateTracks), nameof(ReplayFolderText), nameof(ReplayLimitGb), nameof(ReplaySaveHotkeyText), nameof(ReplayToggleHotkeyText), nameof(AutoClipNotices),
    ];

    void RaiseReplay()
    {
        foreach (var n in ReplayNames) Raise(n);
        foreach (var g in AutoClipGames) g.Refresh();
        FollowAutoClips();
    }
}
