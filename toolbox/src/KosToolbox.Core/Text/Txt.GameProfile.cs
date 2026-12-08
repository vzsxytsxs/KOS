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

    // ---------- .kosprofile: per-game settings, KOS Start, Stream Deck, equalizer ----------
    public static string ProfileItemBad(string section) => $"An entry of the \"{section}\" section isn't in the expected form: left out.";
    public const string ProfileGamesHeader = "KOS Governor per-game settings", ProfileStartHeader = "KOS Start", ProfileDeckHeader = "Stream Deck buttons",
        ProfileEqHeader = "KOS Equalizer profiles";
    public static string ProfileGameRow(string program, string what) => $"{program}: {what}";
    public static string ProfileGameReplaces(string program) => $"{program}: replaces this PC's settings for it";
    public static string ProfileGameNoProfile(string profile) => $"its profile \"{profile}\" is neither in the file nor on this PC";
    public const string ProfileGamesNeedAdmin = "KOS Governor per-game settings: restart KOS Toolbox as administrator to import them.";
    public const string ProfileStartLayoutName = "layout", ProfileStartUnknown = "not a value KOS Start knows: left as it is";
    public static string ProfileStartLayout(string from, string to) => $"Layout: {from} → {to}";
    public static string ProfileStartQuick(IReadOnlyList<string> ids) => ids.Count == 0 ? "Quick buttons: none" : $"Quick buttons: {string.Join(", ", ids)}";
    public static string ProfileStartPins(int count) => $"Pinned: {count} app{(count == 1 ? "" : "s")} (apps this PC doesn't have aren't shown)";
    public static string ProfileStartFolders(IReadOnlyList<string> folders) => folders.Count == 0 ? "Folders: none" : $"Folders: {string.Join(", ", folders)}";
    public static string ProfileStartDropped(string value) => $"\"{(value.Length > 60 ? value[..60] + "…" : value)}\" isn't one KOS Start takes: left out";
    public const string ProfileStartNotRead = "KOS Start's file doesn't read back as the profile";
    public static string ProfileStartTooMany(int max) => $"more than {max}: the rest left out";
    public static string ProfileDeckRow(string name, string program) => $"{name}: {program} · waits for you to confirm it (Phone page › Edit › Save) before the phone sees or runs it";
    public const string ProfileDeckAlready = "this PC's Stream Deck already has a button for that program";
    public static string ProfileDeckFull(int max) => $"the Stream Deck holds at most {max} buttons";
    public const string ProfileDeckNeedsAdmin = "Stream Deck buttons: restart KOS Toolbox as administrator to import them.";
    public static string ProfileEqRow(string name, int devices) => $"{name}: added to {devices} device{(devices == 1 ? "" : "s")} (not played until you pick it)";
    public static string ProfileEqBadName(int max) => $"a profile name must have 1 to {max} characters";
    public const string ProfileEqNoDevice = "KOS Equalizer isn't set up for any device on this PC yet";
    public const string ProfileEqAlready = "every device already has a profile by that name";
    public const string ProfileEqNeedsAdmin = "KOS Equalizer profiles: restart KOS Toolbox as administrator to import them.";
    public const string DeckUnconfirmed = "Imported, not confirmed: Edit and Save to use it ·";

    // ---------- Steam suggestions ----------
    public const string SteamSuggest = "Steam games";
    public const string SteamNotFound = "Steam isn't installed for this user (no SteamPath under HKCU\\Software\\Valve\\Steam).";
    public static string SteamFound(int installed, int inList, int known) =>
        $"Steam: {installed} installed game{(installed == 1 ? "" : "s")}, {inList} already turn gamemode on, {known - inList} known by name but not a game now, {installed - known} the list doesn't know (right-click to add with its program name).";
    public const string SteamStatusInList = "Steam · game", SteamStatusKnown = "Steam · not a game", SteamStatusUnknown = "Steam · not in the list";
    public const string SteamAddAs = "Add as a game…";
    public static string SteamAskProgram(string game) => $"The program name of {game} (Steam's files don't say which one it is), like game.exe.";
}
