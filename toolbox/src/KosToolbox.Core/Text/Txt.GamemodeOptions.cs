namespace KosToolbox.Core.Text;

/// <summary>One gamemode option as people read it: its group, name, one-line description and full explanation.</summary>
/// <param name="Key">The phone protocol's key (docs/phone-api.md); never changes with the text.</param>
public sealed record GamemodeOptionText(string Key, string Group, string Name, string Short, string Help);

public static partial class Txt
{
    // ---------- KOS Governor › Gamemode options ----------
    // The same name and explanation on KOS Governor's Gamemode page and in the phone app (the engine sends them: PhoneOptions), so the two
    // never say different things. The phone app keeps only a fallback copy for an older PC.
    public static string GmGroupCpu => L("CPU", "CPU");
    public static string GmGroupWindows => L("Windows", "Windows");
    public static string GmGroupMemory => L("Memory", "Memory");
    public static string GmGroupNetworkAudio => L("Network and audio", "Network and audio");
    public static string GmGroupBackground => L("Background programs", "Background programs");
    public static string GmGroupTurningOn => L("Turning on", "Turning on");

    public static string GmAutoName => L("Turn on when a game starts", "Turn on when a game starts");
    public static string GmAutoShort => L("When a listed game opens.", "When a listed game opens.");
    public static string GmAutoHelp => L("Gamemode turns on by itself when a listed game opens, and off after the last one closes. Turned on by hand stays on until you turn it off; turned off by hand while a game runs stays off until that game closes.", "Gamemode turns on by itself when a listed game opens, and off after the last one closes. Turned on by hand stays on until you turn it off; turned off by hand while a game runs stays off until that game closes.");
    public static string GmDirectorName => L("Thread director", "Thread director");
    public static string GmDirectorShort => L("The game's busiest threads get a core of their own.", "The game's busiest threads get a core of their own.");
    public static string GmDirectorHelp => L("The game's busiest threads (by CPU cycles) get a core of their own that the rest of the game stays off; worker and pool threads, threads the game pinned and threads with a rule are left alone. Undone when the game closes.", "The game's busiest threads (by CPU cycles) get a core of their own that the rest of the game stays off; worker and pool threads, threads the game pinned and threads with a rule are left alone. Undone when the game closes.");
    public static string GmHeavyName => L("Threads with their own core", "Threads with their own core");
    public static string GmHeavyShort => L("How many of the busiest threads (1 to 4).", "How many of the busiest threads (1 to 4).");
    public static string GmHeavyHelp => L("How many of the game's busiest threads (1 to 4) get a core of their own.", "How many of the game's busiest threads (1 to 4) get a core of their own.");
    public static string GmMoveName => L("Move other programs off the game's cores", "Move other programs off the game's cores");
    public static string GmMoveShort => L("Other programs leave the game's cores.", "Other programs leave the game's cores.");
    public static string GmMoveHelp => L("While the thread director runs, other programs leave the cores the game uses.", "While the thread director runs, other programs leave the cores the game uses.");
    public static string GmNormalizeName => L("Lower other programs' Realtime and time-critical threads", "Lower other programs' Realtime and time-critical threads");
    public static string GmNormalizeShort => L("Realtime drops to High.", "Realtime drops to High.");
    public static string GmNormalizeHelp => L("While the thread director runs, other programs' Realtime priority drops to High and their time-critical threads to Highest, so none can push the game's threads aside.", "While the thread director runs, other programs' Realtime priority drops to High and their time-critical threads to Highest, so none can push the game's threads aside.");
    public static string GmInterruptsName => L("Avoid the cores with the most interrupt work", "Avoid the cores with the most interrupt work");
    public static string GmInterruptsShort => L("Off the cores busiest with driver work.", "Off the cores busiest with driver work.");
    public static string GmInterruptsHelp => L("The game's busiest threads stay off the cores busiest with driver work (DPC/ISR). A short trace once a minute outside gamemode finds them.", "The game's busiest threads stay off the cores busiest with driver work (DPC/ISR). A short trace once a minute outside gamemode finds them.");
    public static string GmCStatesName => L("Disable processor idle states", "Disable processor idle states");
    public static string GmCStatesShort => L("Lower latency; more power and heat, even idle.", "Lower latency; more power and heat, even idle.");
    public static string GmCStatesHelp => L("On the active power plan. Lower latency; higher power use and temperature, even when idle.", "On the active power plan. Lower latency; higher power use and temperature, even when idle.");
    public static string GmEfficiencyName => L("Efficiency mode for background programs", "Efficiency mode for background programs");
    public static string GmEfficiencyShort => L("Programs behind the game run in EcoQoS.", "Programs behind the game run in EcoQoS.");
    public static string GmEfficiencyHelp => L("Programs behind the game run in efficiency mode (EcoQoS), back to automatic when gamemode turns off. Left alone: games, the program in front, Windows' own, voice and capture programs (Discord, OBS, Voicemeeter) and programs with a rule: add a rule to keep one out.", "Programs behind the game run in efficiency mode (EcoQoS), back to automatic when gamemode turns off. Left alone: games, the program in front, Windows' own, voice and capture programs (Discord, OBS, Voicemeeter) and programs with a rule: add a rule to keep one out.");
    public static string GmRestrainName => L("Lower busy background programs", "Lower busy background programs");
    public static string GmRestrainShort => L("Over 15 % CPU for 6 s drops to Below normal.", "Over 15 % CPU for 6 s drops to Below normal.");
    public static string GmRestrainHelp => L("A background program that keeps using more than 15 % of the CPU for 6 s drops to Below normal priority until it has been quiet for 15 s. The same programs are left alone as for efficiency mode.", "A background program that keeps using more than 15 % of the CPU for 6 s drops to Below normal priority until it has been quiet for 15 s. The same programs are left alone as for efficiency mode.");
    public static string GmUpdateName => L("Stop Windows Update", "Stop Windows Update");
    public static string GmUpdateShort => L("Update, Orchestrator and Delivery Optimization.", "Update, Orchestrator and Delivery Optimization.");
    public static string GmUpdateHelp => L("Stops Windows Update, Update Orchestrator and Delivery Optimization (startup type unchanged); stopped again if Windows restarts them.", "Stops Windows Update, Update Orchestrator and Delivery Optimization (startup type unchanged); stopped again if Windows restarts them.");
    public static string GmSearchName => L("Stop Windows Search indexing", "Stop Windows Search indexing");
    public static string GmSearchShort => L("Search still works, without the index.", "Search still works, without the index.");
    public static string GmSearchHelp => L("Stops the indexer (WSearch); searching files still works, without the index.", "Stops the indexer (WSearch); searching files still works, without the index.");
    public static string GmCleanName => L("Clean memory when gamemode turns on", "Clean memory when gamemode turns on");
    public static string GmCleanShort => L("Trims open programs and purges the standby list.", "Trims open programs and purges the standby list.");
    public static string GmCleanHelp => L("Once, after the wait you choose: trims the memory of open programs and purges the standby list. Left alone: Windows processes like Explorer, the games, what they opened, their launcher and anti-cheats.", "Once, after the wait you choose: trims the memory of open programs and purges the standby list. Left alone: Windows processes like Explorer, the games, what they opened, their launcher and anti-cheats.");
    public static string GmDwmName => L("Desktop compositor in MMCSS", "Desktop compositor in MMCSS");
    public static string GmDwmShort => L("DWM runs in the multimedia scheduling class.", "DWM runs in the multimedia scheduling class.");
    public static string GmDwmHelp => L("DWM (the desktop compositor) runs in the multimedia scheduling class while gamemode is on, for steadier frame pacing in windowed and borderless games.", "DWM (the desktop compositor) runs in the multimedia scheduling class while gamemode is on, for steadier frame pacing in windowed and borderless games.");
    public static string GmTransparencyName => L("Turn off transparency effects", "Turn off transparency effects");
    public static string GmTransparencyShort => L("Same as Personalization › Colors.", "Same as Personalization › Colors.");
    public static string GmTransparencyHelp => L("Windows' transparency effects are off while gamemode is on. Same as Personalization › Colors › Transparency effects.", "Windows' transparency effects are off while gamemode is on. Same as Personalization › Colors › Transparency effects.");
    public static string GmAwakeName => L("Keep the PC and the screen awake", "Keep the PC and the screen awake");
    public static string GmAwakeShort => L("For controller play and long loading screens.", "For controller play and long loading screens.");
    public static string GmAwakeHelp => L("For controller play and long loading screens, where nothing resets the idle timer: the PC and the screen don't sleep while gamemode is on.", "For controller play and long loading screens, where nothing resets the idle timer: the PC and the screen don't sleep while gamemode is on.");
    public static string GmAudioName => L("Low-latency audio", "Low-latency audio");
    public static string GmAudioShort => L("Smallest driver buffer instead of 10 ms.", "Smallest driver buffer instead of 10 ms.");
    public static string GmAudioHelp => L("The default playback device runs at the driver's smallest buffer instead of 10 ms. Only if the driver supports it; can crackle under heavy CPU load.", "The default playback device runs at the driver's smallest buffer instead of 10 ms. Only if the driver supports it; can crackle under heavy CPU load.");
    public static string GmWifiName => L("Wi-Fi without background scans", "Wi-Fi without background scans");
    public static string GmWifiShort => L("No scans for other networks (ping spikes).", "No scans for other networks (ping spikes).");
    public static string GmWifiHelp => L("Connected Wi-Fi adapters stop scanning for other networks (ping spikes) and use the driver's streaming mode. No effect on wired connections.", "Connected Wi-Fi adapters stop scanning for other networks (ping spikes) and use the driver's streaming mode. No effect on wired connections.");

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
