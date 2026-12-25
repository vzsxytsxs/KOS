namespace KosGovernor.Core;

public enum ReplayWhen { Gamemode, Always }
public enum ReplayQuality { Low, Medium, High, Custom }
public enum ReplayAudio { None, System, Apps }

/// <summary>
/// KOS Engine's instant replay (governor/README.md, Instant replay): KosReplay.exe keeps the last seconds in memory while it runs, and a hotkey saves them
/// as an MP4. Off by default. Only the GPU's hardware encoder; nothing leaves the PC. The microphone is off until a device is chosen.
/// </summary>
public sealed class ReplaySettings
{
    public const int MinSeconds = 15, MaxSeconds = 300, MinKbps = 1_000, MaxKbps = 150_000, MaxVolume = 200, MaxApps = 16, MaxFolderLimitGb = 16_384;
    /// <summary>What KosReplay.exe may hold of video in memory (its own limit: shell\replay\ReplayCore.h, MaxVideoBytes).</summary>
    public const long MaxVideoBytes = 1_536L * 1024 * 1024;
    public static readonly int[] Heights = [0, 1080, 720];
    public static readonly int[] FrameRates = [30, 60, 120];
    public static readonly string[] Codecs = ["h264", "hevc", "av1"];

    public bool Enabled { get; set; }
    public ReplayWhen When { get; set; } = ReplayWhen.Gamemode;
    /// <summary>Output height: 0 = the screen's own, 1080 or 720 (never larger than the source).</summary>
    public int Height { get; set; } = 1080;
    public int Fps { get; set; } = 60;
    public string Codec { get; set; } = "h264";
    public ReplayQuality Quality { get; set; } = ReplayQuality.High;
    /// <summary>The bitrate for <see cref="ReplayQuality.Custom"/>, in kbit/s.</summary>
    public int Kbps { get; set; } = 15_000;
    public int Seconds { get; set; } = 60;
    /// <summary>Only the game's window instead of the whole monitor (the monitor when no game window is in front).</summary>
    public bool OnlyGame { get; set; }
    public ReplayAudio Audio { get; set; } = ReplayAudio.System;
    /// <summary>Program names (game.exe) whose sound is recorded with <see cref="ReplayAudio.Apps"/>.</summary>
    public List<string> Apps { get; set; } = new();
    /// <summary>Microphone: null = off (the default), "default" or a sound device id.</summary>
    public string? Mic { get; set; }
    public int OutVolume { get; set; } = 100;
    public int MicVolume { get; set; } = 100;
    /// <summary>The sound in separate tracks too (the output alone, the microphone alone), after the mixed one.</summary>
    public bool SeparateTracks { get; set; }
    /// <summary>Null: the user's Videos\KOS Replays.</summary>
    public string? Folder { get; set; }
    /// <summary>Space the clips may take in the folder, in GB; the oldest go first. 0 = no limit.</summary>
    public int FolderLimitGb { get; set; } = 10;
    /// <summary>Clips saved by themselves from what a game reports (CS2, LoL); off by default.</summary>
    public AutoClipSettings AutoClips { get; set; } = new();
    // Ctrl+Shift and an F key: no Ctrl+Alt (that is AltGr, a character on many layouts) and no Win (gaming keyboards often turn it off).
    public Hotkey SaveHotkey { get; set; } = new() { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 };   // Ctrl+Shift+F10
    public Hotkey ToggleHotkey { get; set; } = new() { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x78 }; // Ctrl+Shift+F9

    /// <summary>The folder clips go to.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string FolderPath => Folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "KOS Replays");

    /// <summary>The highest bitrate whose video still fits <see cref="MaxVideoBytes"/> for that length.</summary>
    public static int BudgetKbps(int seconds) => (int)Math.Min(MaxKbps, MaxVideoBytes * 8 / 1000 / Math.Max(seconds, 1));

    /// <summary>
    /// The bitrate a quality preset gives for a 16:9 picture of that height and frame rate (bits per pixel: 0.05 / 0.08 / 0.12; HEVC and
    /// AV1 need about two thirds), never more than the memory budget for the length. Custom: the user's own.
    /// </summary>
    public static int EffectiveKbps(ReplayQuality quality, int customKbps, int height, int fps, string codec, int seconds)
    {
        if (quality == ReplayQuality.Custom) return customKbps;
        var bpp = quality switch { ReplayQuality.Low => 0.05, ReplayQuality.Medium => 0.08, _ => 0.12 } * (codec == "h264" ? 1.0 : 0.65);
        var kbps = (int)Math.Round(height * 16.0 / 9 * height * fps * bpp / 1000);
        return Math.Clamp(kbps, MinKbps, BudgetKbps(seconds));
    }

    /// <summary>What is wrong with the replay settings of <paramref name="c"/>, if anything.</summary>
    public static IEnumerable<string> Problems(GovernorConfig c)
    {
        var r = c.Replay;
        if (r is null) { yield return KosToolbox.Core.Text.Txt.EngRsMissing; yield break; }
        if (!Enum.IsDefined(r.When) || !Enum.IsDefined(r.Quality) || !Enum.IsDefined(r.Audio)) yield return KosToolbox.Core.Text.Txt.EngRsUnknown;
        if (Array.IndexOf(Heights, r.Height) < 0) yield return KosToolbox.Core.Text.Txt.EngRsResolution;
        if (Array.IndexOf(FrameRates, r.Fps) < 0) yield return KosToolbox.Core.Text.Txt.EngRsFrameRate;
        if (r.Codec is null || Array.IndexOf(Codecs, r.Codec) < 0) yield return KosToolbox.Core.Text.Txt.EngRsCodec;
        if (r.Seconds is < MinSeconds or > MaxSeconds) yield return KosToolbox.Core.Text.Txt.EngRsLength(MinSeconds, MaxSeconds / 60);
        if (r.Quality == ReplayQuality.Custom)
        {
            if (r.Kbps is < MinKbps or > MaxKbps) yield return KosToolbox.Core.Text.Txt.EngRsBitrate(MinKbps / 1000, MaxKbps / 1000);
            else if (r.Kbps > BudgetKbps(r.Seconds))
                yield return KosToolbox.Core.Text.Txt.EngRsTooMuchMemory(r.Kbps / 1000.0, r.Seconds, BudgetKbps(r.Seconds) / 1000.0);
        }
        if (r.OutVolume is < 0 or > MaxVolume || r.MicVolume is < 0 or > MaxVolume) yield return KosToolbox.Core.Text.Txt.EngRsVolumes(MaxVolume);
        if (r.Apps is null || r.Apps.Count > MaxApps || r.Apps.Any(a => AppProblem(a) is not null)) yield return KosToolbox.Core.Text.Txt.EngRsApps(MaxApps);
        else if (r.Audio == ReplayAudio.Apps && r.Apps.Count == 0) yield return KosToolbox.Core.Text.Txt.EngRsChooseApps;
        if (r.Mic is not null && MicProblem(r.Mic) is { } mic) yield return mic;
        if (r.Folder is not null && ScreenshotSettings.FolderProblem(r.Folder) is not null) yield return KosToolbox.Core.Text.Txt.EngRsFolder;
        if (r.FolderLimitGb is < 0 or > MaxFolderLimitGb) yield return KosToolbox.Core.Text.Txt.EngRsFolderLimit;
        foreach (var e in AutoClipSettings.Problems(r)) yield return e;
        foreach (var (key, name) in new[] { (r.SaveHotkey, KosToolbox.Core.Text.Txt.EngKeySaveClip), (r.ToggleHotkey, KosToolbox.Core.Text.Txt.EngKeyReplayToggle) })
            if (ScreenshotSettings.HotkeyProblem(key) is { } e) yield return KosToolbox.Core.Text.Txt.EngHotkeyProblem(name, e);
    }

    /// <summary>A program name the replay may record: a file name ending in .exe, no path.</summary>
    public static string? AppProblem(string? name) =>
        name is { Length: >= 5 and <= 64 } && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.Trim() == name
            ? null : KosToolbox.Core.Text.Txt.EngRsAppName;

    /// <summary>"default" or a Windows sound device id ({0.0.1.00000000}.{guid}).</summary>
    public static string? MicProblem(string mic) =>
        mic == "default" || mic is { Length: > 0 and <= 160 } && mic.All(ch => char.IsAsciiLetterOrDigit(ch) || "{}.-#&_".Contains(ch))
            ? null : KosToolbox.Core.Text.Txt.EngRsMic;

    /// <summary>A configuration from before the replay, or edited by hand: missing parts get the defaults, and a replay key another
    /// feature already has moves aside (the others keep theirs).</summary>
    internal static void Migrate(GovernorConfig c)
    {
        var d = new ReplaySettings();
        c.Replay ??= d;
        var r = c.Replay;
        r.Apps ??= new();
        r.Codec ??= d.Codec;
        AutoClipSettings.Migrate(r);
        r.SaveHotkey ??= d.SaveHotkey;
        r.ToggleHotkey ??= d.ToggleHotkey;
        var save = new[] { d.SaveHotkey, new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x76 }, new Hotkey { Modifiers = Hotkey.Alt | Hotkey.Shift, Key = 0x79 } };     // F7, Alt+Shift+F10
        var toggle = new[] { d.ToggleHotkey, new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x75 }, new Hotkey { Modifiers = Hotkey.Alt | Hotkey.Shift, Key = 0x78 } }; // F6, Alt+Shift+F9
        if (Hotkeys.TakenElsewhere(c, r.SaveHotkey, "replay-save")) r.SaveHotkey = Hotkeys.FirstFree(c, save, "replay-save") ?? r.SaveHotkey;
        if (Hotkeys.TakenElsewhere(c, r.ToggleHotkey, "replay-toggle")) r.ToggleHotkey = Hotkeys.FirstFree(c, toggle, "replay-toggle") ?? r.ToggleHotkey;
    }
}

/// <summary>Every engine hotkey by an id, for "two features on one key" checks.</summary>
public static class Hotkeys
{
    public static IEnumerable<(string Id, string Name, Hotkey? Key)> All(GovernorConfig c)
    {
        yield return ("gamemode", KosToolbox.Core.Text.Txt.EngKeyGamemode, c.Hotkey);
        yield return ("killswitch", KosToolbox.Core.Text.Txt.EngKeyKillswitch, c.KillswitchHotkey);
        yield return ("shot-region", KosToolbox.Core.Text.Txt.EngKeyShotRegion, c.Screenshots?.RegionHotkey);
        yield return ("shot-full", KosToolbox.Core.Text.Txt.EngKeyShotFull, c.Screenshots?.FullHotkey);
        yield return ("replay-save", KosToolbox.Core.Text.Txt.EngKeySaveClip, c.Replay?.SaveHotkey);
        yield return ("replay-toggle", KosToolbox.Core.Text.Txt.EngKeyReplayToggle, c.Replay?.ToggleHotkey);
        yield return ("panel", KosToolbox.Core.Text.Txt.EngKeyQuickPanel, c.Panel?.Hotkey);
    }

    /// <summary>Whether another feature than <paramref name="id"/> has that key.</summary>
    public static bool TakenElsewhere(GovernorConfig c, Hotkey key, string id) =>
        All(c).Any(h => h.Id != id && h.Key is { } k && k.Modifiers == key.Modifiers && k.Key == key.Key);

    public static Hotkey? FirstFree(GovernorConfig c, IEnumerable<Hotkey> candidates, string id) => candidates.FirstOrDefault(k => !TakenElsewhere(c, k, id));

    /// <summary>"The save clip hotkey is the same as the gamemode hotkey." for every pair that collides (the earlier ones' own checks
    /// cover gamemode, killswitch and the screenshots among themselves).</summary>
    public static IEnumerable<string> Problems(GovernorConfig c)
    {
        var all = All(c).ToList();
        for (var i = 0; i < all.Count; i++)
            for (var j = 0; j < i; j++)
                if ((all[i].Id.StartsWith("replay", StringComparison.Ordinal) || all[i].Id == "panel") && all[i].Key is { } a && all[j].Key is { } b && a.Modifiers == b.Modifiers && a.Key == b.Key)
                    yield return KosToolbox.Core.Text.Txt.EngHotkeysSame(all[i].Name, all[j].Name);
    }
}
