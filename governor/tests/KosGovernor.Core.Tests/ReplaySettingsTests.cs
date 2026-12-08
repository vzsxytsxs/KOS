using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The instant replay's settings, when KosReplay.exe runs, its lines and the probe (governor/README.md, Instant replay).</summary>
public sealed class ReplaySettingsTests
{
    static GovernorConfig With(Action<ReplaySettings> change)
    {
        var c = new GovernorConfig();
        change(c.Replay);
        return c;
    }

    static List<string> Problems(Action<ReplaySettings> change) => ReplaySettings.Problems(With(change)).Concat(Hotkeys.Problems(With(change))).ToList();

    [Fact]
    public void TheDefaultsAreOffWithoutAMicrophoneAndValid()
    {
        var d = new ReplaySettings();
        Assert.False(d.Enabled);
        Assert.Null(d.Mic);
        Assert.Equal((ReplayWhen.Gamemode, 1080, 60, "h264", 60), (d.When, d.Height, d.Fps, d.Codec, d.Seconds));
        Assert.Empty(ReplaySettings.Problems(new GovernorConfig()));
        Assert.Empty(Hotkeys.Problems(new GovernorConfig()));
        Assert.Empty(Validation.Problems(new GovernorConfig(), CpuTopology.Current));
    }

    [Fact]
    public void TheResolvedFolderIsNotSavedInTheConfiguration()
    {
        // FolderPath is the folder in use (Videos\KOS Replays when none is chosen); only the user's own choice, Folder, is saved.
        var json = System.Text.Json.JsonSerializer.Serialize(With(r => r.Folder = @"D:\Clips"), GovernorJson.Default.GovernorConfig);
        Assert.Contains("\"Folder\"", json);
        Assert.DoesNotContain("FolderPath", json);
    }

    [Theory]
    [InlineData("height", "resolution")]
    [InlineData("fps", "frame rate")]
    [InlineData("codec", "codec")]
    [InlineData("short", "clip length")]
    [InlineData("long", "clip length")]
    [InlineData("kbps", "bitrate")]
    [InlineData("memory", "too much memory")]
    [InlineData("volume", "volumes")]
    [InlineData("mic", "microphone")]
    [InlineData("app", "programs")]
    [InlineData("noapps", "Choose the programs")]
    [InlineData("folder", "clip folder")]
    [InlineData("limit", "limit")]
    [InlineData("savekey", "save clip hotkey")]
    [InlineData("samekey", "same as the gamemode hotkey")]
    [InlineData("when", "Unknown")]
    public void EachSettingOutsideItsLimitsIsSaid(string what, string says)
    {
        var problems = Problems(r =>
        {
            switch (what)
            {
                case "height": r.Height = 900; break;
                case "fps": r.Fps = 144; break;
                case "codec": r.Codec = "vp9"; break;
                case "short": r.Seconds = 14; break;
                case "long": r.Seconds = 301; break;
                case "kbps": (r.Quality, r.Kbps) = (ReplayQuality.Custom, 999); break;
                case "memory": (r.Quality, r.Kbps, r.Seconds) = (ReplayQuality.Custom, 50_000, 300); break;
                case "volume": r.MicVolume = 201; break;
                case "mic": r.Mic = "x\\y"; break;
                case "app": r.Apps = ["..\\game.exe"]; break;
                case "noapps": r.Audio = ReplayAudio.Apps; break;
                case "folder": r.Folder = "\\\\server\\clips"; break;
                case "limit": r.FolderLimitGb = -1; break;
                case "savekey": r.SaveHotkey = new Hotkey { Modifiers = 0, Key = 0x52 }; break; // a plain R in every program
                case "samekey": r.SaveHotkey = new Hotkey(); break; // Ctrl+Alt+G
                case "when": r.When = (ReplayWhen)7; break;
            }
        });
        Assert.Contains(problems, p => p.Contains(says, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void APresetsBitrateFollowsThePictureAndNeverPassesTheMemoryBudget()
    {
        Assert.Equal(14_930, ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 1080, 60, "h264", 60));
        Assert.Equal(9_953, ReplaySettings.EffectiveKbps(ReplayQuality.Medium, 0, 1080, 60, "h264", 60));
        Assert.Equal(9_704, ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 1080, 60, "hevc", 60)); // about two thirds
        Assert.Equal(1_000, ReplaySettings.EffectiveKbps(ReplayQuality.Low, 0, 144, 30, "h264", 60));    // never under the floor
        // 4K 120 FPS for 5 minutes would need ~120 Mbit/s: held to what 1.5 GB of memory holds for 300 s.
        Assert.Equal(ReplaySettings.BudgetKbps(300), ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 2160, 120, "h264", 300));
        Assert.True((long)ReplaySettings.BudgetKbps(300) * 1000 / 8 * 300 <= ReplaySettings.MaxVideoBytes);
        Assert.Equal(42_000, ReplaySettings.EffectiveKbps(ReplayQuality.Custom, 42_000, 1080, 60, "h264", 60)); // custom: the user's own
    }

    [Theory]
    [InlineData(false, ReplayWhen.Always, true, null, false)]  // off: never
    [InlineData(true, ReplayWhen.Gamemode, false, null, false)] // waits for gamemode
    [InlineData(true, ReplayWhen.Gamemode, true, null, true)]
    [InlineData(true, ReplayWhen.Always, false, null, true)]
    [InlineData(true, ReplayWhen.Gamemode, true, false, false)] // this game is left out
    [InlineData(true, ReplayWhen.Always, true, false, false)]
    [InlineData(true, ReplayWhen.Always, false, false, true)]   // the left-out game only counts while it holds gamemode
    [InlineData(true, ReplayWhen.Gamemode, true, true, true)]
    [InlineData(false, ReplayWhen.Gamemode, true, true, true)]  // this game's own "on": also with the replay off
    [InlineData(false, ReplayWhen.Always, false, true, false)]  // ... only while it holds gamemode
    public void ItRunsOnlyWhenWanted(bool enabled, ReplayWhen when, bool gamemode, bool? game, bool wanted) =>
        Assert.Equal(wanted, ReplayHost.Wanted(new ReplaySettings { Enabled = enabled, When = when }, gamemode, game is null ? null : new PerGameSettings { Name = "cs2", Replay = game }));

    [Fact]
    public void AnOlderConfigGetsTheReplayAndItsKeysMoveAsideFromTakenOnes()
    {
        var c = new GovernorConfig { Replay = null!, Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x52 } }; // gamemode on Ctrl+Alt+R
        ReplaySettings.Migrate(c);
        Assert.NotNull(c.Replay);
        Assert.False(c.Replay.Enabled);
        Assert.False(ScreenshotSettings.Same(c.Replay.SaveHotkey, c.Hotkey)); // the gamemode key stays the user's
        Assert.Empty(Hotkeys.Problems(c));
        Assert.Empty(ReplaySettings.Problems(c));
        // A file that left out parts (hand-edited).
        var partial = new GovernorConfig();
        partial.Replay.Apps = null!;
        partial.Replay.SaveHotkey = null!;
        ReplaySettings.Migrate(partial);
        Assert.NotNull(partial.Replay.Apps);
        Assert.True(ScreenshotSettings.Same(new ReplaySettings().SaveHotkey, partial.Replay.SaveHotkey));
    }

    [Fact]
    public void ThePerGameChoiceIsKeptWhenKosGovernorsDialogSavesTheGame()
    {
        var panel = new PerGameSettings { Name = "cs2", Replay = false };
        var dialog = new PerGameSettings { Name = "cs2", Profile = "Competitive" };
        dialog.KeepPanelSettings(panel);
        Assert.False(dialog.Replay);
        Assert.False(new PerGameSettings { Name = "cs2", Replay = false }.IsEmpty); // a replay-only entry is kept
    }

    [Theory]
    [InlineData("ready h264 1920x1080 60\tNVIDIA H.264 Encoder MFT", "ready", "h264 1920x1080 60", "NVIDIA H.264 Encoder MFT")]
    [InlineData("saved 60.0\tD:\\Clips\\KOS Replay 2026-12-08 07-04-05.mp4", "saved", "60.0", "D:\\Clips\\KOS Replay 2026-12-08 07-04-05.mp4")]
    [InlineData("unavailable no-encoder\tThis GPU has no hardware video encoder.", "unavailable", "no-encoder", "This GPU has no hardware video encoder.")]
    [InlineData("end", "end", "", "")]
    [InlineData("app My Game.exe", "app", "My Game.exe", "")]
    public void KosReplaysLinesAreRead(string line, string kind, string code, string text) => Assert.Equal((kind, code, text), ReplayHost.ParseLine(line));

    [Fact]
    public void TheProbeListsOnlyWhatItCanUse()
    {
        var p = ReplayProbe.Parse([
            "encoder h264\tNVIDIA H.264 Encoder MFT", "encoder hevc\tNVIDIA HEVC Encoder MFT", "encoder vp9\tSomething", "encoder h264\tA second one",
            "mic {0.0.1.00000000}.{3680b14f-8e2a-4488-a630-68efc715f3fe}\tMicrophone (USB Audio CODEC )", "mic bad id\tX",
            "app game.exe", "app GAME.exe", "app ..\\x.exe", "noise", "end"]);
        Assert.Equal([("h264", "NVIDIA H.264 Encoder MFT"), ("hevc", "NVIDIA HEVC Encoder MFT")], p.Encoders);
        Assert.Single(p.Mics);
        Assert.Equal(["game.exe"], p.Apps);
        Assert.Null(p.Unavailable);
        // No hardware encoder: unavailable, and says why (never a CPU encoder).
        var none = ReplayProbe.Parse(["mic {0.0.1.00000000}.{x}\tMic", "end"]);
        Assert.Contains("no hardware video encoder", none.Unavailable);
        Assert.Contains("never encodes on the CPU", none.Unavailable);
        Assert.Equal("the GPU failed", ReplayProbe.Parse(["error gpu\tthe GPU failed", "end"]).Unavailable);
        Assert.Contains("isn't installed", ReplayProbe.Run(null).Unavailable);
    }
}
