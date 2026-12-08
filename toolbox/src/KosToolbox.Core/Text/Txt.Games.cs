namespace KosToolbox.Core.Text;

/// <summary>Texts for the Games page: the library KOS Engine reads from the launchers, and each game's panel (its gamemode settings).</summary>
public static partial class Txt
{
    public static string PageGames => L("Games", "Games");
    public static string PageGamesSubtitle => L("Every game your launchers installed, with what gamemode does for each one.", "Every game your launchers installed, with what gamemode does for each one.");
    public static string GamesSearch => L("Search games", "Search games");
    public static string GamesSortLastPlayed => L("Last played", "Last played");
    public static string GamesSortName => L("Name", "Name");
    public static string GamesSortLauncher => L("Launcher", "Launcher");
    public static string GamesAdd => L("Add a game…", "Add a game…");
    public static string GamesAddTitle => L("A game's program", "A game's program");
    public static string GamesRefresh => L("Read the launchers again", "Read the launchers again");
    public static string GamesEmpty => L("No games found. KOS reads Steam, Epic, GOG, EA app, Ubisoft Connect and Riot from their own files; add any other game with Add a game.", "No games found. KOS reads Steam, Epic, GOG, EA app, Ubisoft Connect and Riot from their own files; add any other game with Add a game.");
    public static string GamesNoEngine => L("KOS Engine hasn't listed the games yet: it reads the launchers when it starts. Is it running?", "KOS Engine hasn't listed the games yet: it reads the launchers when it starts. Is it running?");
    public static string GamesNotRead => L("Battle.net and Xbox app games aren't read (their lists aren't in a format KOS can check): add them with Add a game.", "Battle.net and Xbox app games aren't read (their lists aren't in a format KOS can check): add them with Add a game.");

    // the panel
    public static string GamePlay => L("Play", "Play");
    public static string GameOpenFolder => L("Open folder", "Open folder");
    public static string GameStorage => L("Storage", "Storage");
    public static string GameCompress => L("Compress folder", "Compress folder");
    public static string GameUncompress => L("Uncompress", "Uncompress");
    public static string GameSave => L("Save", "Save");
    public static string GameReset => L("Remove this game's settings", "Remove this game's settings");
    public static string GameRemoveAdded => L("Remove from the library", "Remove from the library");
    public static string GameAutoTitle => L("Turns gamemode on", "Turns gamemode on");
    public static string GameAutoHelp => L("Gamemode turns on by itself while this game runs. Off: the game is left out of automatic gamemode.", "Gamemode turns on by itself while this game runs. Off: the game is left out of automatic gamemode.");
    public static string GameChooseProgram => L("Choose its program…", "Choose its program…");
    public static string GamePanelSettingsTitle => L("When this game turns gamemode on", "When this game turns gamemode on");
    public static string GamePanelSettingsHelp => L("Applied when the game opens and put back when gamemode ends, only where it is still as gamemode left it. KOS Governor's game list shows the same settings.", "Applied when the game opens and put back when gamemode ends, only where it is still as gamemode left it. KOS Governor's game list shows the same settings.");
    public static string GameProfileLabel => L("Governor profile", "Governor profile");
    public static string GameGpuLabel => L("GPU overclock profile", "GPU overclock profile");
    public static string GameVibranceLabel => L("Digital vibrance", "Digital vibrance");
    public static string GameHdrLabel => L("HDR", "HDR");
    public static string GameDpiLabel => L("Mouse DPI", "Mouse DPI");
    public static string GamePollingLabel => L("Polling rate", "Polling rate");
    public static string GameLightingLabel => L("Lighting", "Lighting");
    public static string GameColorLabel => L("Color (hex)", "Color (hex)");
    public static string GameEqLabel => L("Equalizer", "Equalizer");
    public static string GameFpsLabel => L("FPS limit", "FPS limit");
    public static string GameModeLabel => L("Resolution and refresh rate", "Resolution and refresh rate");
    public static string GameUnchanged => L("Unchanged", "Unchanged");
    public static string GamePanelActiveProfile => L("The active profile", "The active profile");
    public static string GameHdrOn => L("On", "On");
    public static string GameHdrOff => L("Off", "Off");
    public static string GameReplayLabel => L("Instant replay", "Instant replay");
    public static string GameReplayAsSet => L("As KOS Governor's replay settings say", "As KOS Governor's replay settings say");
    public static string GameReplayOff => L("Off for this game", "Off for this game");
    public static string GameReplayOn => L("On for this game (also with the replay off)", "On for this game (also with the replay off)");
    public static string GameReplayHelp => L("Whether KOS Engine's instant replay records while this game has gamemode on (KOS Governor › Instant replay has the rest of its settings).", "Whether KOS Engine's instant replay records while this game has gamemode on (KOS Governor › Instant replay has the rest of its settings).");
    public static string GameHistoryTitle => L("History", "History");
    public static string GameHistoryNone => L("No session recorded yet: the history starts the next time this game turns gamemode on.", "No session recorded yet: the history starts the next time this game turns gamemode on.");

    public static string GameProgramUnknown(string launcher) => L($"KOS doesn't know this game's program yet: it learns it the first time the game runs, or choose it. {launcher}'s files don't name it.", $"KOS doesn't know this game's program yet: it learns it the first time the game runs, or choose it. {launcher}'s files don't name it.");
    public static string GameProgram(string program) => L($"Program: {program}.exe", $"Program: {program}.exe");
    public static string GameHelperProgram(string program) => L($"{program}.exe looks like a helper (installer, crash reporter), not the game.", $"{program}.exe looks like a helper (installer, crash reporter), not the game.");
    public static string GameLastPlayed(DateTime? utc) => utc is { } t ? $"Last played {t.ToLocalTime():d}" : "Never played (as far as the launcher knows)";
    public static string GameCount(int shown, int all) => shown == all ? Count(all, "game") : $"{shown} of {Count(all, "game")}";
    public static string GamePanelSaved(string name) => L($"{name}: settings saved. They apply the next time it turns gamemode on.", $"{name}: settings saved. They apply the next time it turns gamemode on.");
    public static string GamePanelCleared(string name) => L($"{name}: its own settings removed.", $"{name}: its own settings removed.");
    public static string GameStarted(string name) => L($"{name}: started through its launcher.", $"{name}: started through its launcher.");
    public static string GameNotStarted(string name, string why) => L($"{name} wasn't started: {why}", $"{name} wasn't started: {why}");
    public static string GameAutoOff(string name) => L($"{name} no longer turns gamemode on by itself.", $"{name} no longer turns gamemode on by itself.");
    public static string GameAutoOn(string name) => L($"{name} turns gamemode on by itself again.", $"{name} turns gamemode on by itself again.");
    public static string GameAdded(string name) => L($"{name} added to the library. KOS Engine lists it in a few seconds.", $"{name} added to the library. KOS Engine lists it in a few seconds.");
    public static string GameBadNumber(string field) => L($"{field} must be a whole number.", $"{field} must be a whole number.");
    public static string GameNeedsProgram => "Save needs the game's program: run the game once, or choose its program.";

    // why an option is unavailable (shown instead of the control)
    public static string GameVibranceNone => L("Unavailable: NVIDIA's driver doesn't report digital vibrance for the main screen (KOS sets it only through NVIDIA's driver).", "Unavailable: NVIDIA's driver doesn't report digital vibrance for the main screen (KOS sets it only through NVIDIA's driver).");
    public static string GameHdrNone => L("Unavailable: the main screen can't do HDR (or Windows doesn't report it).", "Unavailable: the main screen can't do HDR (or Windows doesn't report it).");
    public static string GameGpuNoCard => L("Unavailable: GPU profiles are for NVIDIA cards, and none was found.", "Unavailable: GPU profiles are for NVIDIA cards, and none was found.");
    public static string GameGpuNoProfile => L("There is no GPU profile \"{0}\".", "There is no GPU profile \"{0}\".");
    public static string GameGpuNoProfiles => L("No GPU profile saved yet: make one on GPU › Overclock.", "No GPU profile saved yet: make one on GPU › Overclock.");
    public static string GameLightingHelp => L("On each device whose gamemode profile on the Peripherals page sets lighting.", "On each device whose gamemode profile on the Peripherals page sets lighting.");
    public static string GamePanelDpiHelp => L("On each device whose gamemode profile on the Peripherals page sets DPI or polling rate.", "On each device whose gamemode profile on the Peripherals page sets DPI or polling rate.");

    // history (item 3)
    public static string GameHistoryLine(DateTime start, int minutes, double? fps, double? low, int? cpuTemp, int? gpuTemp) =>
        $"{start.ToLocalTime():g} · {minutes} min" + (fps is { } f ? $" · {f:0} FPS" : "") + (low is { } l ? $" · 1 % low {l:0}" : "")
        + (cpuTemp is { } c ? $" · CPU {c} °C" : "") + (gpuTemp is { } g ? $" · GPU {g} °C" : "");
    public static string GameHistoryChange(string what, string from, string to) => L($"{what} changed: {from} → {to}", $"{what} changed: {from} → {to}");
    public static string GameHistoryDrop(string what, string version, double before, double after) => L($"Average FPS fell from {before:0} to {after:0} after {what} {version}.", $"Average FPS fell from {before:0} to {after:0} after {what} {version}.");
    public static string GameHistoryDriver => L("GPU driver", "GPU driver");
    public static string GameHistoryWindows => L("Windows build", "Windows build");
    public static string GameHistoryFpsNote => L("FPS and 1 % low come from RTSS while it measured the game; sessions without RTSS show none.", "FPS and 1 % low come from RTSS while it measured the game; sessions without RTSS show none.");
}
