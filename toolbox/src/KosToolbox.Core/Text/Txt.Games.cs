namespace KosToolbox.Core.Text;

/// <summary>Texts for the Games page: the library KOS Engine reads from the launchers, and each game's panel (its gamemode settings).</summary>
public static partial class Txt
{
    public const string PageGames = "Games",
        PageGamesSubtitle = "Every game your launchers installed, with what gamemode does for each one.";
    public const string GamesSearch = "Search games", GamesSortLastPlayed = "Last played", GamesSortName = "Name", GamesSortLauncher = "Launcher",
        GamesAdd = "Add a game…", GamesAddTitle = "A game's program", GamesRefresh = "Read the launchers again",
        GamesEmpty = "No games found. KOS reads Steam, Epic, GOG, EA app, Ubisoft Connect and Riot from their own files; add any other game with Add a game.",
        GamesNoEngine = "KOS Engine hasn't listed the games yet: it reads the launchers when it starts. Is it running?",
        GamesNotRead = "Battle.net and Xbox app games aren't read (their lists aren't in a format KOS can check): add them with Add a game.";

    // the panel
    public const string GamePlay = "Play", GameOpenFolder = "Open folder", GameStorage = "Storage", GameCompress = "Compress folder", GameUncompress = "Uncompress",
        GameSave = "Save", GameReset = "Remove this game's settings", GameRemoveAdded = "Remove from the library",
        GameAutoTitle = "Turns gamemode on", GameAutoHelp = "Gamemode turns on by itself while this game runs. Off: the game is left out of automatic gamemode.",
        GameChooseProgram = "Choose its program…",
        GamePanelSettingsTitle = "When this game turns gamemode on",
        GamePanelSettingsHelp = "Applied when the game opens and put back when gamemode ends, only where it is still as gamemode left it. KOS Governor's game list shows the same settings.",
        GameProfileLabel = "Governor profile", GameGpuLabel = "GPU overclock profile", GameVibranceLabel = "Digital vibrance", GameHdrLabel = "HDR",
        GameDpiLabel = "Mouse DPI", GamePollingLabel = "Polling rate", GameLightingLabel = "Lighting", GameColorLabel = "Color (hex)",
        GameEqLabel = "Equalizer", GameFpsLabel = "FPS limit", GameModeLabel = "Resolution and refresh rate",
        GameUnchanged = "Unchanged", GamePanelActiveProfile = "The active profile", GameHdrOn = "On", GameHdrOff = "Off",
        GameReplayLabel = "Instant replay", GameReplayAsSet = "As KOS Governor's replay settings say", GameReplayOff = "Off for this game",
        GameReplayOn = "On for this game (also with the replay off)",
        GameReplayHelp = "Whether KOS Engine's instant replay records while this game has gamemode on (KOS Governor › Instant replay has the rest of its settings).",
        GameHistoryTitle = "History", GameHistoryNone = "No session recorded yet: the history starts the next time this game turns gamemode on.";

    public static string GameProgramUnknown(string launcher) =>
        $"KOS doesn't know this game's program yet: it learns it the first time the game runs, or choose it. {launcher}'s files don't name it.";
    public static string GameProgram(string program) => $"Program: {program}.exe";
    public static string GameHelperProgram(string program) => $"{program}.exe looks like a helper (installer, crash reporter), not the game.";
    public static string GameLastPlayed(DateTime? utc) => utc is { } t ? $"Last played {t.ToLocalTime():d}" : "Never played (as far as the launcher knows)";
    public static string GameCount(int shown, int all) => shown == all ? Count(all, "game") : $"{shown} of {Count(all, "game")}";
    public static string GamePanelSaved(string name) => $"{name}: settings saved. They apply the next time it turns gamemode on.";
    public static string GamePanelCleared(string name) => $"{name}: its own settings removed.";
    public static string GameStarted(string name) => $"{name}: started through its launcher.";
    public static string GameNotStarted(string name, string why) => $"{name} wasn't started: {why}";
    public static string GameAutoOff(string name) => $"{name} no longer turns gamemode on by itself.";
    public static string GameAutoOn(string name) => $"{name} turns gamemode on by itself again.";
    public static string GameAdded(string name) => $"{name} added to the library. KOS Engine lists it in a few seconds.";
    public static string GameBadNumber(string field) => $"{field} must be a whole number.";
    public static string GameNeedsProgram => "Save needs the game's program: run the game once, or choose its program.";

    // why an option is unavailable (shown instead of the control)
    public const string GameVibranceNone = "Unavailable: NVIDIA's driver doesn't report digital vibrance for the main screen (KOS sets it only through NVIDIA's driver).",
        GameHdrNone = "Unavailable: the main screen can't do HDR (or Windows doesn't report it).",
        GameGpuNoCard = "Unavailable: GPU profiles are for NVIDIA cards, and none was found.",
        GameGpuNoProfile = "There is no GPU profile \"{0}\".",
        GameGpuNoProfiles = "No GPU profile saved yet: make one on GPU › Overclock.",
        GameLightingHelp = "On each device whose gamemode profile on the Peripherals page sets lighting.",
        GamePanelDpiHelp = "On each device whose gamemode profile on the Peripherals page sets DPI or polling rate.";

    // history (item 3)
    public static string GameHistoryLine(DateTime start, int minutes, double? fps, double? low, int? cpuTemp, int? gpuTemp) =>
        $"{start.ToLocalTime():g} · {minutes} min" + (fps is { } f ? $" · {f:0} FPS" : "") + (low is { } l ? $" · 1 % low {l:0}" : "")
        + (cpuTemp is { } c ? $" · CPU {c} °C" : "") + (gpuTemp is { } g ? $" · GPU {g} °C" : "");
    public static string GameHistoryChange(string what, string from, string to) => $"{what} changed: {from} → {to}";
    public static string GameHistoryDrop(string what, string version, double before, double after) =>
        $"Average FPS fell from {before:0} to {after:0} after {what} {version}.";
    public const string GameHistoryDriver = "GPU driver", GameHistoryWindows = "Windows build",
        GameHistoryFpsNote = "FPS and 1 % low come from RTSS while it measured the game; sessions without RTSS show none.";
}
