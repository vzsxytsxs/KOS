namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- KOS Governor: per-game gamemode settings (game list) ----------
    public const string GameColumnProfile = "Profile";
    public const string GameActiveProfile = "Active profile";
    public static string GameProfileCell(string? profile, bool extras) => (profile ?? (extras ? GameActiveProfile : "")) + (extras ? " +" : "");
    public const string GameSettingsMenu = "Settings for this game…";
    public const string GameSettingsClear = "Remove this game's settings";
    public static string GameSettingsTitle(string program) => $"Settings for {program}";
    public const string GameSettingsHelp = "When this game turns gamemode on by itself, gamemode uses this profile and these settings, and puts everything back when it turns off. Empty = the profile's own. With two games open, the one that opened first decides.";
    public const string GameFieldProfile = "Profile:", GameFieldDpi = "DPI:", GameFieldPolling = "Polling rate:", GameFieldEqualizer = "Equalizer profile:",
        GameFieldFps = "Frame limit (RTSS):", GameFieldScreen = "Screen mode:";
    public const string GameKeepProfile = "The profile's own";
    public const string GameDpiHelp = "For every device with a gamemode profile on KOS Toolbox's Peripherals page.";
    public const string GameEqualizerHelp = "A KOS Equalizer profile by name (each device's own, else a built-in preset such as Footsteps).";
    public const string GameNotANumber = "Enter a whole number, or leave it empty.";
    public static string GameSettingsSaved(string program) => $"{program}: settings saved.";
    public static string GameSettingsRemoved(string program) => $"{program}: settings removed.";

    // ---------- Steam suggestions ----------
    public const string SteamSuggest = "Steam games";
    public const string SteamNotFound = "Steam isn't installed for this user (no SteamPath under HKCU\\Software\\Valve\\Steam).";
    public static string SteamFound(int installed, int inList, int known) =>
        $"Steam: {installed} installed game{(installed == 1 ? "" : "s")}, {inList} already turn gamemode on, {known - inList} known by name but not a game now, {installed - known} the list doesn't know (right-click to add with its program name).";
    public const string SteamStatusInList = "Steam · game", SteamStatusKnown = "Steam · not a game", SteamStatusUnknown = "Steam · not in the list";
    public const string SteamAddAs = "Add as a game…";
    public static string SteamAskProgram(string game) => $"The program name of {game} (Steam's files don't say which one it is), like game.exe.";
}
