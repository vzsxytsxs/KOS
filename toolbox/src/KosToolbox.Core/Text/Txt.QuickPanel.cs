namespace KosToolbox.Core.Text;

/// <summary>Texts of KOS Engine's quick panel (governor/src/KosGovernor.Core/Panel): its rows, values, notices and the full-screen refusal.</summary>
public static partial class Txt
{
    public static string PanelHeader => L("KOS", "KOS");
    public static string PanelEscHint => L("Esc", "Esc");
    public static string PanelGamemodeOnTitle => L("Gamemode on", "Gamemode on");
    public static string PanelNoticeTitle => L("Quick panel", "Quick panel");
    public static string PanelGamemode => L("Gamemode", "Gamemode");
    public static string PanelProfile => L("Profile", "Profile");
    public static string PanelFpsLimit => L("FPS limit", "FPS limit");
    public static string PanelVolume => L("Volume", "Volume");
    public static string PanelOutput => L("Output", "Output");
    public static string PanelSaveClip => L("Save clip", "Save clip");
    public static string PanelScreenshot => L("Screenshot", "Screenshot");
    public static string PanelGpuProfile => L("GPU profile", "GPU profile");
    public static string PanelOn => L("On", "On");
    public static string PanelOff => L("Off", "Off");
    public static string PanelNone => L("—", "—");
    public static string PanelMuted => L("Muted", "Muted");
    public static string PanelNoRtss => L("RTSS isn't installed", "RTSS isn't installed");
    public static string PanelGpuNone => L("None chosen", "None chosen");
    public static string PanelGpuBefore => L("As before gamemode", "As before gamemode");
    public static string PanelNoReadings => L("No readings", "No readings");
    public static string PanelFpsHeld => L("Held off (anti-cheat mode)", "Held off (anti-cheat mode)");
    public static string PanelScreenshotSaved => L("Screenshot saved", "Screenshot saved");
    public static string PanelScreenshotFailed => L("Screenshot failed", "Screenshot failed");
    public static string PanelSeeLog => L("See the engine's log.", "See the engine's log.");
    public static string PanelNoReplay => L("Instant replay isn't running in this engine.", "Instant replay isn't running in this engine.");
    public static string PanelDeckGone => L("That Stream Deck button is gone (KOS Toolbox › Phone).", "That Stream Deck button is gone (KOS Toolbox › Phone).");
    public static string PanelSoundGone => L("That program or output isn't playing any more.", "That program or output isn't playing any more.");
    public static string PanelSoundRefused => L("Windows refused the sound change (see the engine's log).", "Windows refused the sound change (see the engine's log).");

    public static string PanelFps(int fps) => L($"{fps} FPS", $"{fps} FPS");
    public static string PanelGameFps(int fps) => L($"{fps} FPS (this game's own)", $"{fps} FPS (this game's own)");
    public static string PanelPercent(int level) => L($"{level} %", $"{level} %");
    public static string PanelDeckFailed(string button, string error) => L($"The button \"{button}\" didn't work ({error}).", $"The button \"{button}\" didn't work ({error}).");
    public static string PanelFailed(string message) => L($"That didn't work: {message}", $"That didn't work: {message}");

    /// <summary>Why the panel didn't open over a game in exclusive full screen, and what to do (<paramref name="game"/> empty: unknown).</summary>
    public static string PanelExclusiveFullScreen(string game, bool fullscreenOptimizationsOff)
    {
        var name = game.Length == 0 ? "The game in front" : game;
        return fullscreenOptimizationsOff
            ? $"{name} runs in exclusive full screen because fullscreen optimizations are off for it (KOS's per-game setting), so the panel can't open over it without taking it out of full screen. To use the panel, untick \"Fullscreen opt. off\" for it in KOS Governor › Gamemode › Windows settings and restart the game, or play it borderless."
            : $"{name} runs in exclusive full screen, so the panel can't open over it without taking it out of full screen. Play it borderless or windowed (its own video settings) to use the panel.";
    }
}
