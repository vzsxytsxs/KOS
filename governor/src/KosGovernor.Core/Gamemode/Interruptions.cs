using KosToolbox.Core.Peripherals;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>One processor going from a thread to another (ms of the performance counter). <paramref name="Preempted"/>: the old one still had work.
/// With <paramref name="Cpu"/> -1 it is no switch: <paramref name="New"/> woke up and has work from then on.</summary>
internal readonly record struct Switch(double At, int Cpu, int New, int Old, bool Preempted)
{
    public static Switch Woke(double at, int thread) => new(at, -1, thread, 0, false);
}

/// <summary>
/// Who takes the processor from a game, from a few seconds of context switches: only the game's busiest threads count, and only from the moment
/// one has work (it was put aside with some left, or it woke up) until it runs. What ran meanwhile on the processor it then got is what it waited
/// for. Nothing of the game is opened: its threads are known from the process list.
/// </summary>
internal static class Interruptions
{
    internal const int Heavy = 4;
    /// <summary>A thread that runs and waits less than this share of the time isn't one the game waits for.</summary>
    internal const double HeavyShare = 0.05;

    /// <param name="owner">Thread → process.</param>
    /// <returns>Per process: how long it ran while a heavy thread of the game waited for that processor, and in how many of those waits. Seconds is 0 when nothing can be said: no switches, or the game did nothing in them.</returns>
    public static (Dictionary<int, (double Ms, int Times)> By, double Seconds) Count(IReadOnlyList<Switch> switches, IReadOnlyDictionary<int, int> owner, int game)
    {
        var by = new Dictionary<int, (double Ms, int Times)>();
        if (switches.Count < 2) return (by, 0);
        var length = switches[^1].At - switches[0].At;
        var ran = new Dictionary<int, List<(double From, double To, int Thread)>>(); // per processor, in order
        var since = new Dictionary<int, double>();                                   // processor → since when its thread runs
        var ready = new Dictionary<int, double>();                                   // the game's threads with work and no processor
        var last = new Dictionary<int, int>();                                       // the processor each of them last ran on
        var wants = new Dictionary<int, double>();                                   // how long each ran or waited
        var waits = new List<(int Thread, int Cpu, double From, double To, int Next)>();
        bool Games(int thread) => thread != 0 && owner.TryGetValue(thread, out var pid) && pid == game;
        List<(double From, double To, int Thread)> On(int cpu) => ran.TryGetValue(cpu, out var l) ? l : ran[cpu] = new();
        void Waited(int thread, int cpu, double from, double to)
        {
            wants[thread] = wants.GetValueOrDefault(thread) + to - from;
            waits.Add((thread, cpu, from, to, On(cpu).Count));
        }
        foreach (var s in switches)
        {
            if (s.Cpu < 0) { if (Games(s.New)) ready.TryAdd(s.New, s.At); continue; }
            if (since.TryGetValue(s.Cpu, out var from))
            {
                On(s.Cpu).Add((from, s.At, s.Old));
                if (Games(s.Old)) wants[s.Old] = wants.GetValueOrDefault(s.Old) + s.At - from;
            }
            since[s.Cpu] = s.At;
            if (Games(s.Old)) last[s.Old] = s.Cpu;
            if (s.Preempted && Games(s.Old)) ready[s.Old] = s.At;
            if (ready.Remove(s.New, out var start)) Waited(s.New, s.Cpu, start, s.At);
        }
        // Still waiting at the end: for the processor it had before.
        foreach (var (thread, start) in ready) if (last.TryGetValue(thread, out var cpu)) Waited(thread, cpu, start, switches[^1].At);

        var heavy = wants.Where(w => w.Value >= length * HeavyShare).OrderByDescending(w => w.Value).Take(Heavy).Select(w => w.Key).ToHashSet();
        if (heavy.Count == 0) return (by, 0); // the game never ran in it (frozen, or closing): "nobody" would be wrong
        var once = new HashSet<int>();
        foreach (var w in waits)
        {
            if (!heavy.Contains(w.Thread)) continue;
            once.Clear();
            var there = On(w.Cpu);
            for (var i = w.Next - 1; i >= 0 && there[i].To > w.From; i--)
            {
                if (there[i].Thread == 0 || !owner.TryGetValue(there[i].Thread, out var pid) || pid == game) continue;
                var (ms, times) = by.GetValueOrDefault(pid);
                by[pid] = (ms + Math.Min(there[i].To, w.To) - Math.Max(there[i].From, w.From), times + (once.Add(pid) ? 1 : 0));
            }
        }
        return (by, length / 1000);
    }

    // Beginnings of names without ".exe" ("$" at the end: the whole name). A program that isn't here and is one of these can still be chosen by the user: the text says what suspending does.
    static readonly string[] Launchers = ["steam", "epicgameslauncher", "epicwebhelper", "eosoverlay", "riotclient", "battle.net", "agent$", "eadesktop", "ealauncher", "eabackground", "origin$", "originwebhelper",
        "ubisoft", "upc$", "uplay", "galaxyclient", "gog galaxy", "goggalaxy", "rockstar", "launcher$", "launcherpatcher", "socialclub", "minecraftlauncher", "xboxpcapp", "xboxapp", "gamingservices", "amazon games", "itch$", "playnite", "heroic"];
    static readonly string[] Overlays = ["rtss", "encoderserver", "msiafterburner", "nvidia overlay", "nvidia share", "nvidia app", "nvcontainer", "nvsphelper", "gamebar", "overwolf", "capframex",
        "presentmon", "frameview", "fraps", "hwinfo", "radeonsoftware", "amdrsserv", "gameoverlay", "specialk", "lossless"];
    static readonly string[] Voice = ["obs$", "obs32$", "obs64$", "obs-", "streamlabs", "xsplit", "discord", "voicemeeter", "teamspeak", "ts3client", "mumble", "skype", "teams$", "ms-teams", "zoom$", "zoomit$", "slack$", "telegram", "whatsapp",
        "nvidia broadcast", "nvbroadcast", "voicemod", "krisp", "medal$", "medalencoder", "action$", "bandicam", "elgato", "wavelink", "streamdeck", "sonar", "equalizerapo", "peace$", "audiodg", "soundpad", "audacity", "ffmpeg", "sunshine", "moonlight", "parsec"];
    static readonly string[] Peripherals = ["razer", "rzs", "synapse", "lghub", "logi_", "logioptions", "logitech", "logibolt", "lcore", "icue", "corsair", "steelseries", "ggengine", "armoury", "asus", "lightingservice", "aura", "openrgb", "signalrgb",
        "nahimic", "wootility", "ds4windows", "rewasd", "joytokey", "xpadder", "antimicro", "vigem", "autohotkey", "powertoys", "xmousebutton", "dsx", "ditto", "copyq", "espanso", "beeftext", "sharex", "greenshot", "lightshot", "textexpander", "phraseexpress", "interception", "wacom", "tabletdriver", "tabtip", "tabletinput", "synaptics", "syntp", "etdctrl", "etdservice", "hyperx", "ngenuity", "roccat", "glorious"];

    static readonly string[] Own = ["kosengine$", "kostoolbox$", "kosgovernor$", "kosfirewall$", "kosbuilder$", "kosequalizer$", "kosstart$", "kosbar$", "kosreplay$", "koscouch$", "kostasks$", "kosphotos$", "kosvideo$", "kos-setup"];
    static readonly string[] Accessibility = ["nvda", "jfw", "jaws", "fusion$", "zoomtext", "narrator", "magnif", "osk$", "dragonbar", "dragon$", "natspeak", "talon$", "tobii", "eviacam"];
    static readonly string[] Security = ["avast", "avgui$", "avgsvc", "avgtools", "avp$", "avpui$", "avira", "bdagent", "bitdefender", "mbam", "malwarebytes", "eset", "egui$", "norton", "mcafee", "mcui", "sophos", "fsecure", "f-secure", "trendmicro", "uiseagnt",
        "wrsa", "webroot", "psanhost", "pandasec", "psua", "comodo", "cis$", "cistray", "zonealarm", "gdata", "vipre", "glasswire", "simplewall", "portmaster", "openvpn", "wireguard", "nordvpn", "protonvpn", "mullvad", "expressvpn", "surfshark", "cloudflare warp", "tailscale", "zerotier"];
    /// <summary>One program with many users (its window is another program's): a hold by name would stop them all.</summary>
    static readonly string[] Shared = ["msedgewebview2", "cefsharp", "qtwebengineprocess", "runtimebroker", "conhost", "openconsole"];

    /// <summary>What the program is. Anything that can't be told for sure (no path: a protected process) is <see cref="InterrupterKind.Unknown"/>, never an ordinary program.</summary>
    /// <param name="ofTheGame">The game's launcher, or something the game opened.</param>
    /// <param name="ownSession">It runs in the user's session; services and drivers' helpers don't.</param>
    /// <param name="uiAccess">Windows lets it drive other programs' windows, as a screen reader does.</param>
    public static InterrupterKind KindOf(string exe, string? path, bool ofTheGame, bool ownSession, bool uiAccess = false)
    {
        var name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;
        bool Any(string[] list) => list.Any(l => l[^1] == '$' ? name.Equals(l[..^1], StringComparison.OrdinalIgnoreCase) : name.StartsWith(l, StringComparison.OrdinalIgnoreCase));
        if (GamemodeSystem.IsAntiCheat(exe)) return InterrupterKind.AntiCheat;
        if (Any(Own) || path?.Contains(@"\KOS\", StringComparison.OrdinalIgnoreCase) == true) return InterrupterKind.Kos;
        if (uiAccess || Any(Accessibility)) return InterrupterKind.Accessibility;
        if (Any(Security)) return InterrupterKind.Security;
        if (Any(Shared)) return InterrupterKind.Shared;
        if (PeripheralRegistry.IsVendorApp(exe) || Any(Peripherals)) return InterrupterKind.Peripheral;
        if (GamemodeSystem.NeverThrottled(exe) || Any(Voice)) return InterrupterKind.VoiceOrRecording;
        if (ofTheGame || Any(Launchers)) return InterrupterKind.Launcher;
        if (Any(Overlays)) return InterrupterKind.Overlay;
        if (exe is "System" or "Registry" or "Memory Compression" or "Secure System") return InterrupterKind.Windows;
        var windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
        if (path?.StartsWith(windows, StringComparison.OrdinalIgnoreCase) == true) return InterrupterKind.Windows;
        if (!ownSession) return InterrupterKind.Service;
        return path is null ? InterrupterKind.Unknown : InterrupterKind.Program;
    }

    /// <summary>What the name alone rules out (a rule being saved or imported, with no process to look at); null = nothing.</summary>
    public static InterrupterKind? RuledOut(string exe) =>
        KindOf(exe, @"C:\x\" + exe, false, true) is var kind && kind != InterrupterKind.Program ? kind : null;
}
