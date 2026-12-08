namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- KOS Governor: per-game gamemode settings (game list) ----------
    public static string GameColumnProfile => L("Profile", "Profile");
    public static string GameActiveProfile => L("Active profile", "Active profile");
    public static string GameProfileCell(string? profile, bool extras) => (profile ?? (extras ? GameActiveProfile : "")) + (extras ? " +" : "");
    public static string GameSettingsMenu => L("Settings for this game…", "Settings for this game…");
    public static string GameSettingsClear => L("Remove this game's settings", "Remove this game's settings");
    public static string GameSettingsTitle(string program) => L($"Settings for {program}", $"Settings for {program}");
    public static string GameSettingsHelp => L("When this game turns gamemode on by itself, gamemode uses this profile and these settings, and puts everything back when it turns off. Empty = the profile's own. With two games open, the one that opened first decides.", "When this game turns gamemode on by itself, gamemode uses this profile and these settings, and puts everything back when it turns off. Empty = the profile's own. With two games open, the one that opened first decides.");
    public static string GameFieldProfile => L("Profile:", "Profile:");
    public static string GameFieldDpi => L("DPI:", "DPI:");
    public static string GameFieldPolling => L("Polling rate:", "Polling rate:");
    public static string GameFieldEqualizer => L("Equalizer profile:", "Equalizer profile:");
    public static string GameFieldFps => L("Frame limit (RTSS):", "Frame limit (RTSS):");
    public static string GameFieldScreen => L("Screen mode:", "Screen mode:");
    public static string GameKeepProfile => L("The profile's own", "The profile's own");
    public static string GameDpiHelp => L("For every device with a gamemode profile on KOS Toolbox's Peripherals page.", "For every device with a gamemode profile on KOS Toolbox's Peripherals page.");
    public static string GameEqualizerHelp => L("A KOS Equalizer profile by name (each device's own, else a built-in preset such as Footsteps).", "A KOS Equalizer profile by name (each device's own, else a built-in preset such as Footsteps).");
    public static string GameNotANumber => L("Enter a whole number, or leave it empty.", "Enter a whole number, or leave it empty.");
    public static string GameSettingsSaved(string program) => L($"{program}: settings saved.", $"{program}: settings saved.");
    public static string GameSettingsRemoved(string program) => L($"{program}: settings removed.", $"{program}: settings removed.");

    // ---------- .kosprofile: per-game settings, KOS Start, Stream Deck, equalizer ----------
    public static string ProfileItemBad(string section) => L($"An entry of the \"{section}\" section isn't in the expected form: left out.", $"An entry of the \"{section}\" section isn't in the expected form: left out.");
    public static string ProfileGamesHeader => L("KOS Governor per-game settings", "KOS Governor per-game settings");
    public static string ProfileStartHeader => L("KOS Start", "KOS Start");
    public static string ProfileDeckHeader => L("Stream Deck buttons", "Stream Deck buttons");
    public static string ProfileEqHeader => L("KOS Equalizer profiles", "KOS Equalizer profiles");
    public static string ProfileGameRow(string program, string what) => L($"{program}: {what}", $"{program}: {what}");
    public static string ProfileGameReplaces(string program) => L($"{program}: replaces this PC's settings for it", $"{program}: replaces this PC's settings for it");
    public static string ProfileGameNoProfile(string profile) => L($"its profile \"{profile}\" is neither in the file nor on this PC", $"its profile \"{profile}\" is neither in the file nor on this PC");
    public static string ProfileGamesNeedAdmin => L("KOS Governor per-game settings: restart KOS Toolbox as administrator to import them.", "KOS Governor per-game settings: restart KOS Toolbox as administrator to import them.");
    public static string ProfileStartLayoutName => L("layout", "layout");
    public static string ProfileStartUnknown => L("not a value KOS Start knows: left as it is", "not a value KOS Start knows: left as it is");
    public static string ProfileStartLayout(string from, string to) => L($"Layout: {from} → {to}", $"Layout: {from} → {to}");
    public static string ProfileStartQuick(IReadOnlyList<string> ids) => ids.Count == 0 ? "Quick buttons: none" : $"Quick buttons: {string.Join(", ", ids)}";
    public static string ProfileStartPins(int count) => L($"Pinned: {count} app{(count == 1 ? "" : "s")} (apps this PC doesn't have aren't shown)", $"Pinned: {count} app{(count == 1 ? "" : "s")} (apps this PC doesn't have aren't shown)");
    public static string ProfileStartFolders(IReadOnlyList<string> folders) => folders.Count == 0 ? "Folders: none" : $"Folders: {string.Join(", ", folders)}";
    public static string ProfileStartDropped(string value) => L($"\"{(value.Length > 60 ? value[..60] + "…" : value)}\" isn't one KOS Start takes: left out", $"\"{(value.Length > 60 ? value[..60] + "…" : value)}\" isn't one KOS Start takes: left out");
    public static string ProfileStartNotRead => L("KOS Start's file doesn't read back as the profile", "KOS Start's file doesn't read back as the profile");
    public static string ProfileStartTooMany(int max) => L($"more than {max}: the rest left out", $"more than {max}: the rest left out");
    public static string ProfileDeckRow(string name, string program) => L($"{name}: {program} · waits for you to confirm it (Phone page › Edit › Save) before the phone sees or runs it", $"{name}: {program} · waits for you to confirm it (Phone page › Edit › Save) before the phone sees or runs it");
    public static string ProfileDeckAlready => L("this PC's Stream Deck already has a button for that program", "this PC's Stream Deck already has a button for that program");
    public static string ProfileDeckFull(int max) => L($"the Stream Deck holds at most {max} buttons", $"the Stream Deck holds at most {max} buttons");
    public static string ProfileDeckNeedsAdmin => L("Stream Deck buttons: restart KOS Toolbox as administrator to import them.", "Stream Deck buttons: restart KOS Toolbox as administrator to import them.");
    public static string ProfileEqRow(string name, int devices) => L($"{name}: added to {devices} device{(devices == 1 ? "" : "s")} (not played until you pick it)", $"{name}: added to {devices} device{(devices == 1 ? "" : "s")} (not played until you pick it)");
    public static string ProfileEqBadName(int max) => L($"a profile name must have 1 to {max} characters", $"a profile name must have 1 to {max} characters");
    public static string ProfileEqNoDevice => L("KOS Equalizer isn't set up for any device on this PC yet", "KOS Equalizer isn't set up for any device on this PC yet");
    public static string ProfileEqAlready => L("every device already has a profile by that name", "every device already has a profile by that name");
    public static string ProfileEqNeedsAdmin => L("KOS Equalizer profiles: restart KOS Toolbox as administrator to import them.", "KOS Equalizer profiles: restart KOS Toolbox as administrator to import them.");
    public static string DeckUnconfirmed => L("Imported, not confirmed: Edit and Save to use it ·", "Imported, not confirmed: Edit and Save to use it ·");

    // ---------- Steam suggestions ----------
    public static string SteamSuggest => L("Steam games", "Steam games");
    public static string SteamNotFound => L("Steam isn't installed for this user (no SteamPath under HKCU\\Software\\Valve\\Steam).", "Steam isn't installed for this user (no SteamPath under HKCU\\Software\\Valve\\Steam).");
    public static string SteamFound(int installed, int inList, int known) => L($"Steam: {installed} installed game{(installed == 1 ? "" : "s")}, {inList} already turn gamemode on, {known - inList} known by name but not a game now, {installed - known} the list doesn't know (right-click to add with its program name).", $"Steam: {installed} installed game{(installed == 1 ? "" : "s")}, {inList} already turn gamemode on, {known - inList} known by name but not a game now, {installed - known} the list doesn't know (right-click to add with its program name).");
    public static string SteamStatusInList => L("Steam · game", "Steam · game");
    public static string SteamStatusKnown => L("Steam · not a game", "Steam · not a game");
    public static string SteamStatusUnknown => L("Steam · not in the list", "Steam · not in the list");
    public static string SteamAddAs => L("Add as a game…", "Add as a game…");
    public static string SteamAskProgram(string game) => L($"The program name of {game} (Steam's files don't say which one it is), like game.exe.", $"The program name of {game} (Steam's files don't say which one it is), like game.exe.");
}
