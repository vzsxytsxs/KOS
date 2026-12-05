namespace KosToolbox.Core.Text;

/// <summary>Texts for the anti-cheat compatibility check and its switch (Windows › Security, Home).</summary>
public static partial class Txt
{
    public const string AntiCheatTitle = "Anti-cheat compatibility",
        AntiCheatCheckAgain = "Check again",
        AntiCheatFixLabel = "What to do",
        AntiCheatAppliesLabel = "Applies to",
        AntiCheatSwitchHeading = "Compatibility switch",
        AntiCheatNote = "A read-only check of what this PC shows that an anti-cheat may object to. It does not know which games or anti-cheats you play: it never says an anti-cheat will accept or refuse this PC.",
        AntiCheatSwitchOnDefaultBasic = "On (the Basic profile's default)",
        AntiCheatSwitchOffDefaultAdvanced = "Off (the Advanced profile's default)",
        AntiCheatSwitchOnSet = "On",
        AntiCheatSwitchOffSet = "Off",
        AntiCheatSwitchOnUnknown = "On (the profile or the value couldn't be read, so KOS stays on the cautious side)",
        AntiCheatAnyKernel = "any kernel anti-cheat",
        AntiCheatGenericTag = "General caution, not tied to a named anti-cheat: nothing in this project's own text says which ones care.";

    // ---------- the switch (catalog entry anticheat-compat) ----------
    public const string AntiCheatToggleName = "Anti-cheat compatibility",
        AntiCheatToggleDescription = "While on, KOS skips what could conflict with an anti-cheat: KOS Governor's RTSS control (starting RTSS, the on-screen display and its frame limits), the thread director " +
            "(cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' priorities), gamemode's memory clean, and the RW driver option " +
            "(USB interrupt moderation off). Rules you set for a game's own priority and CPU sets stay as you configured them. Nothing is removed: turn it off and they work again. " +
            "This shows the state KOS acts on: with the value absent it follows the security profile (on in Basic, off in Advanced), a DWORD 0 is off and any other value that is present is on. " +
            "It does not guarantee that any anti-cheat accepts this PC. KOS Governor reads it when gamemode turns on.";

    public const string AntiCheatToggleSource = "HKLM\\SOFTWARE\\TheKOS\\AntiCheatCompat (KOS; absent = the security profile's default, Basic on, Advanced off)";

    // ---------- findings ----------
    public const string AntiCheatNoneInstalled = "No anti-cheat that KOS knows is installed. KOS looks for Riot Vanguard and FACEIT only, so any other anti-cheat is not seen; what follows is information.";
    public static string AntiCheatInstalledList(IEnumerable<string> names) => $"Installed anti-cheat: {string.Join(", ", names)}.";

    public const string AntiCheatVbsOff = "Virtualization-based security (VBS) isn't running.",
        AntiCheatHvciOff = "Memory integrity (HVCI) isn't running.",
        AntiCheatVbsFix = "Turn on Virtualization-based security under Windows › Security (a restart applies it).",
        AntiCheatHvciFix = "Turn on Memory integrity (HVCI) under Windows › Security (a restart applies it).";

    public const string AntiCheatBlocklistOff = "The vulnerable driver blocklist is off, so Windows can load drivers Microsoft lists as vulnerable. Kernel anti-cheats may refuse a PC like that.",
        AntiCheatBlocklistFix = "Turn the Vulnerable driver blocklist on under Windows › Security (a restart applies it).";

    public const string AntiCheatSigningOn = "Windows is set to load unsigned drivers (test signing or integrity checks off in the boot configuration). Kernel anti-cheats may refuse a PC like that.",
        AntiCheatSigningFix = "Run bcdedit /set testsigning off from an administrator prompt (and remove nointegritychecks if set), then restart. KOS has no switch for it.";
    public static string AntiCheatSigningUnknown(string why) => $"The boot configuration couldn't be read ({why}), so test signing wasn't checked. Run the Toolbox as administrator to check it.";

    public const string AntiCheatRwInstalled = "RW (the pinned Rw.exe and its driver, which Microsoft lists as vulnerable) is installed by the USB interrupt moderation option or is set to load at sign-in. Kernel anti-cheats may refuse a vulnerable driver.",
        AntiCheatRwFix = "Turn USB interrupt moderation off (XHCI IMOD) off under Windows › Performance: it removes RW. The switch below only stops KOS from installing it.";

    public const string AntiCheatRtssGovernor = "KOS Governor is set to start RTSS, draw its on-screen display or set its frame limits while gamemode is on. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.",
        AntiCheatRtssGovernorSkipped = "KOS Governor is set to use RTSS, but the compatibility switch is on, so it is skipped: RTSS is not started and nothing is written to it.",
        AntiCheatRtssRunning = "RTSS is running. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.",
        AntiCheatRtssFix = "Turn the compatibility switch on, or turn off the RTSS options in KOS Governor.",
        AntiCheatRtssRunningFix = "Close RTSS before the game. The switch only stops KOS from starting it; it doesn't close a copy you started.";

    public const string AntiCheatDirector = "KOS Governor's thread director is on: it gives the game's busiest threads cores of their own, can move other programs off the game's cores and lowers other programs' priorities while gamemode is on. An anti-cheat may protect the game's threads, and changes to other programs near it are a general caution.",
        AntiCheatDirectorSkipped = "KOS Governor's thread director is on in the profile, but the compatibility switch is on, so it is skipped.",
        AntiCheatDirectorFix = "Turn the compatibility switch on, or turn the thread director off in KOS Governor.";

    public const string AntiCheatMemory = "KOS Governor's gamemode memory clean is on: it empties the working set of other open programs once after gamemode turns on. Anti-cheats are left alone by it, but trimming other programs' memory around a running anti-cheat is a general caution.",
        AntiCheatMemorySkipped = "KOS Governor's gamemode memory clean is on in the profile, but the compatibility switch is on, so it is skipped.",
        AntiCheatMemoryFix = "Turn the compatibility switch on, or turn Clean memory off in KOS Governor.";

    public const string AntiCheatShell = "KOS Shell is on (taskbar style, dark mode for classic Windows tools, the folder fix or menu icons). It loads KosShell.dll into Explorer and a few Windows programs, never into games.",
        AntiCheatShellFix = "To turn it off, set the taskbar style to Windows and turn off the dark mode, folder and menu icon switches under Windows › Visuals.";
    public const string AntiCheatKosStart = "KOS Start (injected into Explorer) is the Start menu: KosShell.dll is in Explorer for the Start button and KosStart.exe watches the Windows key. Information only: it stays on in anticheat mode, and it is never in a game.";

    public const string AntiCheatFirewall = "KOS Firewall is on. It blocks everything its own rules do not allow, so an anti-cheat's programs and services can lose network access until you allow them.",
        AntiCheatFirewallFix = "Allow the anti-cheat's programs and services on the Firewall page, or use the Windows firewall.";

    public const string AntiCheatSecureBootOff = "Secure Boot is off or not available on this PC. KOS knows of no anti-cheat requirement for it and can't tell which anti-cheats ask.";

    public static string AntiCheatUnknown(string what, string why) => $"{what} couldn't be read ({why}).";
    public const string AntiCheatIsolationUnknown = "The state of VBS and memory integrity couldn't be read (Windows tells only an administrator when VBS is off). Run the Toolbox as administrator to check it.";

    // ---------- what the check was reading when a read fails ----------
    public const string AntiCheatSrcNotRead = "not read",
        AntiCheatWhatInstalled = "The installed anti-cheats", AntiCheatWhatSwitch = "The compatibility switch", AntiCheatWhatVbs = "The state of VBS and memory integrity",
        AntiCheatWhatBlocklist = "The vulnerable driver blocklist", AntiCheatWhatSigning = "Test signing", AntiCheatWhatRw = "RW", AntiCheatWhatRtss = "Whether RTSS is running",
        AntiCheatWhatGovernor = "KOS Governor's settings", AntiCheatWhatShell = "KOS Shell's switches", AntiCheatWhatKosStart = "the Start menu choice", AntiCheatWhatFirewall = "KOS Firewall's state", AntiCheatWhatSecureBoot = "Secure Boot";

    // ---------- RW gate ----------
    public const string RwAntiCheatCompat = "Anti-cheat compatibility is on, so KOS does not install RW: its driver is on Microsoft's vulnerable driver blocklist and kernel anti-cheats may refuse a vulnerable driver. " +
        "An RW that is already installed keeps loading at sign-in until USB interrupt moderation off is turned off. " +
        "Turn Anti-cheat compatibility off under Windows › Security to use this option.";

    // ---------- Home row ----------
    public const string AntiCheatChecking = "Checking…",
        AntiCheatSevBlocks = "Blocks", AntiCheatSevMayBlock = "May block", AntiCheatSevInfo = "Info";
    public static string AntiCheatCheckFailed(string why) => $"The check couldn't run: {why}";
    /// <summary>The row's second line: what was found, and whether the compatibility switch is on.</summary>
    public static string AntiCheatRowSub(int blocks, int mayBlock, bool installedAny, bool switchOn) =>
        (blocks > 0 ? $"{blocks} blocking · {mayBlock} may block" : mayBlock > 0 ? $"{mayBlock} may block" : installedAny ? "Nothing found" : "No anti-cheat installed")
        + (switchOn ? " · switch on" : " · switch off");
}
