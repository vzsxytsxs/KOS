namespace KosToolbox.Core.Text;

/// <summary>One gamemode option as people read it: its group, name, one-line description and full explanation.</summary>
/// <param name="Key">The phone protocol's key (docs/phone-api.md); never changes with the text.</param>
public sealed record GamemodeOptionText(string Key, string Group, string Name, string Short, string Help);

public static partial class Txt
{
    // ---------- KOS Governor › Gamemode options ----------
    // The same name and explanation on KOS Governor's Gamemode page and in the phone app (the engine sends them: PhoneOptions), so the two
    // never say different things. The phone app keeps only a fallback copy for an older PC.
    public const string GmGroupCpu = "CPU", GmGroupWindows = "Windows", GmGroupMemory = "Memory", GmGroupNetworkAudio = "Network and audio",
        GmGroupBackground = "Background programs", GmGroupTurningOn = "Turning on";

    public const string GmAutoName = "Turn on when a game starts",
        GmAutoShort = "When a listed game opens.",
        GmAutoHelp = "Gamemode turns on by itself when a listed game opens, and off after the last one closes. Turned on by hand stays on until you turn it off; turned off by hand while a game runs stays off until that game closes.";
    public const string GmDirectorName = "Thread director",
        GmDirectorShort = "The game's busiest threads get a core of their own.",
        GmDirectorHelp = "The game's busiest threads (by CPU cycles) get a core of their own that the rest of the game stays off; worker and pool threads, threads the game pinned and threads with a rule are left alone. Undone when the game closes.";
    public const string GmHeavyName = "Threads with their own core",
        GmHeavyShort = "How many of the busiest threads (1 to 4).",
        GmHeavyHelp = "How many of the game's busiest threads (1 to 4) get a core of their own.";
    public const string GmMoveName = "Move other programs off the game's cores",
        GmMoveShort = "Other programs leave the game's cores.",
        GmMoveHelp = "While the thread director runs, other programs leave the cores the game uses.";
    public const string GmNormalizeName = "Lower other programs' Realtime and time-critical threads",
        GmNormalizeShort = "Realtime drops to High.",
        GmNormalizeHelp = "While the thread director runs, other programs' Realtime priority drops to High and their time-critical threads to Highest, so none can push the game's threads aside.";
    public const string GmInterruptsName = "Avoid the cores with the most interrupt work",
        GmInterruptsShort = "Off the cores busiest with driver work.",
        GmInterruptsHelp = "The game's busiest threads stay off the cores busiest with driver work (DPC/ISR). A short trace once a minute outside gamemode finds them.";
    public const string GmCStatesName = "Disable processor idle states",
        GmCStatesShort = "Lower latency; more power and heat, even idle.",
        GmCStatesHelp = "On the active power plan. Lower latency; higher power use and temperature, even when idle.";
    public const string GmEfficiencyName = "Efficiency mode for background programs",
        GmEfficiencyShort = "Programs behind the game run in EcoQoS.",
        GmEfficiencyHelp = "Programs behind the game run in efficiency mode (EcoQoS), back to automatic when gamemode turns off. Left alone: games, the program in front, Windows' own, voice and capture programs (Discord, OBS, Voicemeeter) and programs with a rule: add a rule to keep one out.";
    public const string GmRestrainName = "Lower busy background programs",
        GmRestrainShort = "Over 15 % CPU for 6 s drops to Below normal.",
        GmRestrainHelp = "A background program that keeps using more than 15 % of the CPU for 6 s drops to Below normal priority until it has been quiet for 15 s. The same programs are left alone as for efficiency mode.";
    public const string GmUpdateName = "Stop Windows Update",
        GmUpdateShort = "Update, Orchestrator and Delivery Optimization.",
        GmUpdateHelp = "Stops Windows Update, Update Orchestrator and Delivery Optimization (startup type unchanged); stopped again if Windows restarts them.";
    public const string GmSearchName = "Stop Windows Search indexing",
        GmSearchShort = "Search still works, without the index.",
        GmSearchHelp = "Stops the indexer (WSearch); searching files still works, without the index.";
    public const string GmCleanName = "Clean memory when gamemode turns on",
        GmCleanShort = "Trims open programs and purges the standby list.",
        GmCleanHelp = "Once, after the wait you choose: trims the memory of open programs and purges the standby list. Left alone: Windows processes like Explorer, the games, what they opened, their launcher and anti-cheats.";
    public const string GmDwmName = "Desktop compositor in MMCSS",
        GmDwmShort = "DWM runs in the multimedia scheduling class.",
        GmDwmHelp = "DWM (the desktop compositor) runs in the multimedia scheduling class while gamemode is on, for steadier frame pacing in windowed and borderless games.";
    public const string GmTransparencyName = "Turn off transparency effects",
        GmTransparencyShort = "Same as Personalization › Colors.",
        GmTransparencyHelp = "Windows' transparency effects are off while gamemode is on. Same as Personalization › Colors › Transparency effects.";
    public const string GmAwakeName = "Keep the PC and the screen awake",
        GmAwakeShort = "For controller play and long loading screens.",
        GmAwakeHelp = "For controller play and long loading screens, where nothing resets the idle timer: the PC and the screen don't sleep while gamemode is on.";
    public const string GmAudioName = "Low-latency audio",
        GmAudioShort = "Smallest driver buffer instead of 10 ms.",
        GmAudioHelp = "The default playback device runs at the driver's smallest buffer instead of 10 ms. Only if the driver supports it; can crackle under heavy CPU load.";
    public const string GmWifiName = "Wi-Fi without background scans",
        GmWifiShort = "No scans for other networks (ping spikes).",
        GmWifiHelp = "Connected Wi-Fi adapters stop scanning for other networks (ping spikes) and use the driver's streaming mode. No effect on wired connections.";

    /// <summary>Every option the phone may change, in the order and groups the phone shows them.</summary>
    public static readonly IReadOnlyList<GamemodeOptionText> GamemodeOptions =
    [
        new("autoGamemode", GmGroupTurningOn, GmAutoName, GmAutoShort, GmAutoHelp),
        new("threadDirector", GmGroupCpu, GmDirectorName, GmDirectorShort, GmDirectorHelp),
        new("heavyThreads", GmGroupCpu, GmHeavyName, GmHeavyShort, GmHeavyHelp),
        new("moveBackground", GmGroupCpu, GmMoveName, GmMoveShort, GmMoveHelp),
        new("normalizePriorities", GmGroupCpu, GmNormalizeName, GmNormalizeShort, GmNormalizeHelp),
        new("avoidInterrupts", GmGroupCpu, GmInterruptsName, GmInterruptsShort, GmInterruptsHelp),
        new("cStatesOff", GmGroupCpu, GmCStatesName, GmCStatesShort, GmCStatesHelp),
        new("stopWindowsUpdate", GmGroupWindows, GmUpdateName, GmUpdateShort, GmUpdateHelp),
        new("stopSearch", GmGroupWindows, GmSearchName, GmSearchShort, GmSearchHelp),
        new("transparencyOff", GmGroupWindows, GmTransparencyName, GmTransparencyShort, GmTransparencyHelp),
        new("keepAwake", GmGroupWindows, GmAwakeName, GmAwakeShort, GmAwakeHelp),
        new("dwmMmcss", GmGroupWindows, GmDwmName, GmDwmShort, GmDwmHelp),
        new("cleanMemory", GmGroupMemory, GmCleanName, GmCleanShort, GmCleanHelp),
        new("wifiLowLatency", GmGroupNetworkAudio, GmWifiName, GmWifiShort, GmWifiHelp),
        new("lowLatencyAudio", GmGroupNetworkAudio, GmAudioName, GmAudioShort, GmAudioHelp),
        new("backgroundEfficiency", GmGroupBackground, GmEfficiencyName, GmEfficiencyShort, GmEfficiencyHelp),
        new("restrainBackground", GmGroupBackground, GmRestrainName, GmRestrainShort, GmRestrainHelp),
    ];
}
