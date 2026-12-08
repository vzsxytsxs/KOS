namespace KosToolbox.Core.Text;

/// <summary>Texts of KOS Engine's quick panel (governor/src/KosGovernor.Core/Panel): its rows, values, notices and the full-screen refusal.</summary>
public static partial class Txt
{
    public const string PanelHeader = "KOS", PanelEscHint = "Esc", PanelGamemodeOnTitle = "Gamemode on", PanelNoticeTitle = "Quick panel",
        PanelGamemode = "Gamemode", PanelProfile = "Profile", PanelFpsLimit = "FPS limit", PanelVolume = "Volume", PanelOutput = "Output",
        PanelSaveClip = "Save clip", PanelScreenshot = "Screenshot", PanelGpuProfile = "GPU profile",
        PanelOn = "On", PanelOff = "Off", PanelNone = "—", PanelMuted = "Muted", PanelNoRtss = "RTSS isn't installed",
        PanelGpuNone = "None chosen", PanelGpuBefore = "As before gamemode", PanelNoReadings = "No readings",
        PanelFpsHeld = "Held off (anti-cheat mode)",
        PanelScreenshotSaved = "Screenshot saved", PanelScreenshotFailed = "Screenshot failed", PanelSeeLog = "See the engine's log.",
        PanelNoReplay = "Instant replay isn't running in this engine.",
        PanelDeckGone = "That Stream Deck button is gone (KOS Toolbox › Phone).",
        PanelSoundGone = "That program or output isn't playing any more.",
        PanelSoundRefused = "Windows refused the sound change (see the engine's log).";

    public static string PanelFps(int fps) => $"{fps} FPS";
    public static string PanelGameFps(int fps) => $"{fps} FPS (this game's own)";
    public static string PanelPercent(int level) => $"{level} %";
    public static string PanelDeckFailed(string button, string error) => $"The button \"{button}\" didn't work ({error}).";
    public static string PanelFailed(string message) => $"That didn't work: {message}";

    /// <summary>Why the panel didn't open over a game in exclusive full screen, and what to do (<paramref name="game"/> empty: unknown).</summary>
    public static string PanelExclusiveFullScreen(string game, bool fullscreenOptimizationsOff)
    {
        var name = game.Length == 0 ? "The game in front" : game;
        return fullscreenOptimizationsOff
            ? $"{name} runs in exclusive full screen because fullscreen optimizations are off for it (KOS's per-game setting), so the panel can't open over it without taking it out of full screen. To use the panel, untick \"Fullscreen opt. off\" for it in KOS Governor › Gamemode › Windows settings and restart the game, or play it borderless."
            : $"{name} runs in exclusive full screen, so the panel can't open over it without taking it out of full screen. Play it borderless or windowed (its own video settings) to use the panel.";
    }
}
