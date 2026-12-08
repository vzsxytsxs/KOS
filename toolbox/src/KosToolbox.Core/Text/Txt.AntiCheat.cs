using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the anti-cheat compatibility check and its switch (Windows › Security, Home).</summary>
public static partial class Txt
{
    public const string AntiCheatTitle = "Anti-cheat compatibility",
        AntiCheatCheckAgain = "Check again",
        AntiCheatFixLabel = "What to do",
        AntiCheatAppliesLabel = "Applies to",
        AntiCheatSwitchHeading = "Compatibility switch",
        AntiCheatNote = "A read-only check of what this PC shows that an anti-cheat may object to. It does not know which games or anti-cheats you play and never says an anti-cheat will accept this PC; it says one refuses it only where that anti-cheat's official pages require what this PC fails.",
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
    public const string AntiCheatReplay = "KOS Engine's instant replay is on: KosReplay.exe records the screen through Windows' own capture and the GPU's video encoder. Information only: nothing is put into a game.";
    public const string AntiCheatKosStart = "KOS Start (injected into Explorer) is the Start menu: KosShell.dll is in Explorer for the Start button and KosStart.exe watches the Windows key. Information only: it stays on in anticheat mode, and it is never in a game.";

    public const string AntiCheatFirewall = "KOS Firewall is on. It blocks everything its own rules do not allow, so an anti-cheat's programs and services can lose network access until you allow them.",
        AntiCheatFirewallFix = "Allow the anti-cheat's programs and services on the Firewall page, or use the Windows firewall.";

    public const string AntiCheatSecureBootOff = "Secure Boot is off or not available on this PC. The anti-cheat requirements below say which anti-cheats ask for it.";

    // ---------- the requirements checklist (AntiCheatRequirements) ----------
    public const string AcReqHeading = "Anti-cheat requirements",
        AcReqThisPc = "This PC",
        AcReqIntro = "What each anti-cheat's official support pages say it requires, against what this PC shows. Only what those pages state is listed; nothing is guessed. A pass doesn't mean the anti-cheat accepts this PC.",
        AcReqPass = "Pass", AcReqFail = "Fail", AcReqUnknownResult = "Unknown",
        AcReqRequired = "required", AcReqRequiredForSome = "required for some players or modes",
        AcReqInstalled = "installed", AcReqNotInstalled = "not installed", AcReqNotDetected = "KOS doesn't detect whether it's installed",
        AcReqNotStatedLabel = "Its official pages say nothing about",
        AcReqNothingStated = "Its official pages that KOS could read state none of these requirements.",
        AcReqYes = "yes", AcReqNo = "no",
        AcReqNoStatement = "No official statement found (checked 2026-12-07).",
        AcReqTpm20 = "TPM 2.0, seen by Windows",
        AcReqTpmNone = "Windows sees no TPM (absent, or off in the BIOS)",
        AcReqSecureBootOn = "On",
        AcReqSecureBootOff = "Off (the PC boots in UEFI mode)",
        AcReqSecureBootNone = "Not available (legacy BIOS boot, or Windows doesn't report it)",
        AcReqRunning = "Running", AcReqNotRunning = "Not running";

    public const string AcReqRicochet = "Ricochet (Call of Duty)", AcReqJavelin = "EA Javelin (Battlefield 6)", AcReqBattlEye = "BattlEye", AcReqEac = "Easy Anti-Cheat",
        AcReqEsea = "ESEA", AcReqGameGuard = "nProtect GameGuard";

    public const string AcReqVanguardNote = "Riot says Kernel DMA protection is not a Vanguard requirement (IOMMU on in the BIOS is what it checks), and VAN:RESTRICTION also asks for Windows build 19045 or 26100 and later.",
        AcReqFaceitNote = "FACEIT requires IOMMU for a share of players (everyone above 3,000 Elo since August 2025) and VBS with it. Its Secure Boot page speaks of \"the required 2023 Microsoft certificates\" that modern BIOS updates bring.",
        AcReqRicochetNote = "Black Ops 7: without them some modes, Ranked included, are closed; the page also says other security measures may be enforced.",
        AcReqBattlEyeNote = "BattlEye's FAQ says Kernel-mode Hardware-enforced Stack Protection (under Core isolation) stops its driver from loading, and test signing mode isn't supported.",
        AcReqEacNote = "No official Easy Anti-Cheat page could be read; requirements vary by game.",
        AcReqEseaNote = "ESEA's support now sends to FACEIT's help center; no ESEA statement found.";

    public static string AcReqItem(PlatformItem item) => item switch
    {
        PlatformItem.Tpm2 => "TPM 2.0",
        PlatformItem.SecureBoot => "Secure Boot",
        PlatformItem.Ca2023 => "Secure Boot 2023 certificate (Windows UEFI CA 2023)",
        PlatformItem.Vbs => "Virtualization-based security (VBS)",
        PlatformItem.Hvci => "Memory integrity (HVCI)",
        _ => "IOMMU (Intel VT-d / AMD-Vi)",
    };

    public static string AcReqFix(PlatformItem item) => item switch
    {
        PlatformItem.Tpm2 => "In the BIOS, turn on the firmware TPM (Intel PTT or AMD fTPM) or the TPM chip; tpm.msc shows what Windows sees. A BIOS update may be needed.",
        PlatformItem.SecureBoot => "In the BIOS, boot in UEFI mode with CSM (legacy boot) off, then turn Secure Boot on. The system disk must be GPT.",
        PlatformItem.Ca2023 => "Install the latest Windows updates and the PC maker's latest BIOS: Windows adds the 2023 certificates to the Secure Boot database (it can take several restarts).",
        PlatformItem.Vbs => "Turn virtualization (Intel VT-x / AMD SVM) on in the BIOS, then Virtualization-based security on under Windows › Security (a restart applies it).",
        PlatformItem.Hvci => AntiCheatHvciFix,
        _ => "In the BIOS, turn on VT-d (Intel) or IOMMU / AMD-Vi (AMD).",
    };

    public static string AcReqNotRead(string why) => $"Couldn't be read ({why})";
    public static string AcReqTpmOther(int version) => version == 1 ? "TPM 1.2 (not 2.0)" : $"TPM of an unknown version ({version})";
    public static string AcReqCertsFromDb(string windows, string uefi, string optionRom, string kek) =>
        $"Secure Boot database: Windows UEFI CA 2023 {windows}, Microsoft UEFI CA 2023 {uefi}, Microsoft Option ROM UEFI CA 2023 {optionRom}; KEK 2K CA 2023 in KEK: {kek}";
    public static string AcReqCertsFromRegistry(int? capable, string? status, string why) =>
        $"From Windows' servicing values (the database itself needs administrator{(why.Length > 0 ? ": " + why : "")}): WindowsUEFICA2023Capable {(capable?.ToString() ?? "absent")}, UEFICA2023Status {status ?? "absent"}";
    public static string AcReqIommu(string? table, bool? kernelDma) =>
        (table switch { "DMAR" => "The firmware publishes the IOMMU table (DMAR, Intel VT-d)", "IVRS" => "The firmware publishes the IOMMU table (IVRS, AMD-Vi)", _ => "The firmware publishes no IOMMU table (DMAR or IVRS)" })
        + "; Kernel DMA protection " + (kernelDma switch { true => "on", false => "off", _ => "not reported" });
    public static string AcReqFailed(string name, IEnumerable<string> items) =>
        $"{name} requires, per its official support pages, what this PC fails: {string.Join(", ", items)}.";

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
