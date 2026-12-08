using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the anti-cheat compatibility check and its switch (Windows › Security, Home).</summary>
public static partial class Txt
{
    public static string AntiCheatTitle => L("Anti-cheat compatibility", "Anti-cheat compatibility");
    public static string AntiCheatCheckAgain => L("Check again", "Check again");
    public static string AntiCheatFixLabel => L("What to do", "What to do");
    public static string AntiCheatAppliesLabel => L("Applies to", "Applies to");
    public static string AntiCheatSwitchHeading => L("Compatibility switch", "Compatibility switch");
    public static string AntiCheatNote => L("A read-only check of what this PC shows that an anti-cheat may object to. It does not know which games or anti-cheats you play and never says an anti-cheat will accept this PC; it says one refuses it only where that anti-cheat's official pages require what this PC fails.", "A read-only check of what this PC shows that an anti-cheat may object to. It does not know which games or anti-cheats you play and never says an anti-cheat will accept this PC; it says one refuses it only where that anti-cheat's official pages require what this PC fails.");
    public static string AntiCheatSwitchOnDefaultBasic => L("On (the Basic profile's default)", "On (the Basic profile's default)");
    public static string AntiCheatSwitchOffDefaultAdvanced => L("Off (the Advanced profile's default)", "Off (the Advanced profile's default)");
    public static string AntiCheatSwitchOnSet => L("On", "On");
    public static string AntiCheatSwitchOffSet => L("Off", "Off");
    public static string AntiCheatSwitchOnUnknown => L("On (the profile or the value couldn't be read, so KOS stays on the cautious side)", "On (the profile or the value couldn't be read, so KOS stays on the cautious side)");
    public static string AntiCheatAnyKernel => L("any kernel anti-cheat", "any kernel anti-cheat");
    public static string AntiCheatGenericTag => L("General caution, not tied to a named anti-cheat: nothing in this project's own text says which ones care.", "General caution, not tied to a named anti-cheat: nothing in this project's own text says which ones care.");

    // ---------- the switch (catalog entry anticheat-compat) ----------
    public static string AntiCheatToggleName => L("Anti-cheat compatibility", "Anti-cheat compatibility");
    public static string AntiCheatToggleDescription => L("While on, KOS skips what could conflict with an anti-cheat: KOS Governor's RTSS control (starting RTSS, the on-screen display and its frame limits), the thread director " +
        "(cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' priorities), gamemode's memory clean, and the RW driver option " +
        "(USB interrupt moderation off). Rules you set for a game's own priority and CPU sets stay as you configured them. Nothing is removed: turn it off and they work again. " +
        "This shows the state KOS acts on: with the value absent it follows the security profile (on in Basic, off in Advanced), a DWORD 0 is off and any other value that is present is on. " +
        "It does not guarantee that any anti-cheat accepts this PC. KOS Governor reads it when gamemode turns on.", "While on, KOS skips what could conflict with an anti-cheat: KOS Governor's RTSS control (starting RTSS, the on-screen display and its frame limits), the thread director " +
        "(cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' priorities), gamemode's memory clean, and the RW driver option " +
        "(USB interrupt moderation off). Rules you set for a game's own priority and CPU sets stay as you configured them. Nothing is removed: turn it off and they work again. " +
        "This shows the state KOS acts on: with the value absent it follows the security profile (on in Basic, off in Advanced), a DWORD 0 is off and any other value that is present is on. " +
        "It does not guarantee that any anti-cheat accepts this PC. KOS Governor reads it when gamemode turns on.");

    public static string AntiCheatToggleSource => L("HKLM\\SOFTWARE\\TheKOS\\AntiCheatCompat (KOS; absent = the security profile's default, Basic on, Advanced off)", "HKLM\\SOFTWARE\\TheKOS\\AntiCheatCompat (KOS; absent = the security profile's default, Basic on, Advanced off)");

    // ---------- findings ----------
    public static string AntiCheatNoneInstalled => L("No anti-cheat that KOS knows is installed. KOS looks for Riot Vanguard and FACEIT only, so any other anti-cheat is not seen; what follows is information.", "No anti-cheat that KOS knows is installed. KOS looks for Riot Vanguard and FACEIT only, so any other anti-cheat is not seen; what follows is information.");
    public static string AntiCheatInstalledList(IEnumerable<string> names) => L($"Installed anti-cheat: {string.Join(", ", names)}.", $"Installed anti-cheat: {string.Join(", ", names)}.");

    public static string AntiCheatVbsOff => L("Virtualization-based security (VBS) isn't running.", "Virtualization-based security (VBS) isn't running.");
    public static string AntiCheatHvciOff => L("Memory integrity (HVCI) isn't running.", "Memory integrity (HVCI) isn't running.");
    public static string AntiCheatVbsFix => L("Turn on Virtualization-based security under Windows › Security (a restart applies it).", "Turn on Virtualization-based security under Windows › Security (a restart applies it).");
    public static string AntiCheatHvciFix => L("Turn on Memory integrity (HVCI) under Windows › Security (a restart applies it).", "Turn on Memory integrity (HVCI) under Windows › Security (a restart applies it).");

    public static string AntiCheatBlocklistOff => L("The vulnerable driver blocklist is off, so Windows can load drivers Microsoft lists as vulnerable. Kernel anti-cheats may refuse a PC like that.", "The vulnerable driver blocklist is off, so Windows can load drivers Microsoft lists as vulnerable. Kernel anti-cheats may refuse a PC like that.");
    public static string AntiCheatBlocklistFix => L("Turn the Vulnerable driver blocklist on under Windows › Security (a restart applies it).", "Turn the Vulnerable driver blocklist on under Windows › Security (a restart applies it).");

    public static string AntiCheatSigningOn => L("Windows is set to load unsigned drivers (test signing or integrity checks off in the boot configuration). Kernel anti-cheats may refuse a PC like that.", "Windows is set to load unsigned drivers (test signing or integrity checks off in the boot configuration). Kernel anti-cheats may refuse a PC like that.");
    public static string AntiCheatSigningFix => L("Run bcdedit /set testsigning off from an administrator prompt (and remove nointegritychecks if set), then restart. KOS has no switch for it.", "Run bcdedit /set testsigning off from an administrator prompt (and remove nointegritychecks if set), then restart. KOS has no switch for it.");
    public static string AntiCheatSigningUnknown(string why) => L($"The boot configuration couldn't be read ({why}), so test signing wasn't checked. Run the Toolbox as administrator to check it.", $"The boot configuration couldn't be read ({why}), so test signing wasn't checked. Run the Toolbox as administrator to check it.");

    public static string AntiCheatRwInstalled => L("RW (the pinned Rw.exe and its driver, which Microsoft lists as vulnerable) is installed by the USB interrupt moderation option or is set to load at sign-in. Kernel anti-cheats may refuse a vulnerable driver.", "RW (the pinned Rw.exe and its driver, which Microsoft lists as vulnerable) is installed by the USB interrupt moderation option or is set to load at sign-in. Kernel anti-cheats may refuse a vulnerable driver.");
    public static string AntiCheatRwFix => L("Turn USB interrupt moderation off (XHCI IMOD) off under Windows › Performance: it removes RW. The switch below only stops KOS from installing it.", "Turn USB interrupt moderation off (XHCI IMOD) off under Windows › Performance: it removes RW. The switch below only stops KOS from installing it.");

    public static string AntiCheatRtssGovernor => L("KOS Governor is set to start RTSS, draw its on-screen display or set its frame limits while gamemode is on. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.", "KOS Governor is set to start RTSS, draw its on-screen display or set its frame limits while gamemode is on. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.");
    public static string AntiCheatRtssGovernorSkipped => L("KOS Governor is set to use RTSS, but the compatibility switch is on, so it is skipped: RTSS is not started and nothing is written to it.", "KOS Governor is set to use RTSS, but the compatibility switch is on, so it is skipped: RTSS is not started and nothing is written to it.");
    public static string AntiCheatRtssRunning => L("RTSS is running. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.", "RTSS is running. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.");
    public static string AntiCheatRtssFix => L("Turn the compatibility switch on, or turn off the RTSS options in KOS Governor.", "Turn the compatibility switch on, or turn off the RTSS options in KOS Governor.");
    public static string AntiCheatRtssRunningFix => L("Close RTSS before the game. The switch only stops KOS from starting it; it doesn't close a copy you started.", "Close RTSS before the game. The switch only stops KOS from starting it; it doesn't close a copy you started.");

    public static string AntiCheatDirector => L("KOS Governor's thread director is on: it gives the game's busiest threads cores of their own, can move other programs off the game's cores and lowers other programs' priorities while gamemode is on. An anti-cheat may protect the game's threads, and changes to other programs near it are a general caution.", "KOS Governor's thread director is on: it gives the game's busiest threads cores of their own, can move other programs off the game's cores and lowers other programs' priorities while gamemode is on. An anti-cheat may protect the game's threads, and changes to other programs near it are a general caution.");
    public static string AntiCheatDirectorSkipped => L("KOS Governor's thread director is on in the profile, but the compatibility switch is on, so it is skipped.", "KOS Governor's thread director is on in the profile, but the compatibility switch is on, so it is skipped.");
    public static string AntiCheatDirectorFix => L("Turn the compatibility switch on, or turn the thread director off in KOS Governor.", "Turn the compatibility switch on, or turn the thread director off in KOS Governor.");

    public static string AntiCheatMemory => L("KOS Governor's gamemode memory clean is on: it empties the working set of other open programs once after gamemode turns on. Anti-cheats are left alone by it, but trimming other programs' memory around a running anti-cheat is a general caution.", "KOS Governor's gamemode memory clean is on: it empties the working set of other open programs once after gamemode turns on. Anti-cheats are left alone by it, but trimming other programs' memory around a running anti-cheat is a general caution.");
    public static string AntiCheatMemorySkipped => L("KOS Governor's gamemode memory clean is on in the profile, but the compatibility switch is on, so it is skipped.", "KOS Governor's gamemode memory clean is on in the profile, but the compatibility switch is on, so it is skipped.");
    public static string AntiCheatMemoryFix => L("Turn the compatibility switch on, or turn Clean memory off in KOS Governor.", "Turn the compatibility switch on, or turn Clean memory off in KOS Governor.");

    public static string AntiCheatShell => L("KOS Shell is on (taskbar style, dark mode for classic Windows tools, the folder fix or menu icons). It loads KosShell.dll into Explorer and a few Windows programs, never into games.", "KOS Shell is on (taskbar style, dark mode for classic Windows tools, the folder fix or menu icons). It loads KosShell.dll into Explorer and a few Windows programs, never into games.");
    public static string AntiCheatShellFix => L("To turn it off, set the taskbar style to Windows and turn off the dark mode, folder and menu icon switches under Windows › Visuals.", "To turn it off, set the taskbar style to Windows and turn off the dark mode, folder and menu icon switches under Windows › Visuals.");
    public static string AntiCheatReplay => L("KOS Engine's instant replay is on: KosReplay.exe records the screen through Windows' own capture and the GPU's video encoder. Information only: nothing is put into a game.", "KOS Engine's instant replay is on: KosReplay.exe records the screen through Windows' own capture and the GPU's video encoder. Information only: nothing is put into a game.");
    public static string AntiCheatKosStart => L("KOS Start (injected into Explorer) is the Start menu: KosShell.dll is in Explorer for the Start button and KosStart.exe watches the Windows key. Information only: it stays on in anticheat mode, and it is never in a game.", "KOS Start (injected into Explorer) is the Start menu: KosShell.dll is in Explorer for the Start button and KosStart.exe watches the Windows key. Information only: it stays on in anticheat mode, and it is never in a game.");

    public static string AntiCheatFirewall => L("KOS Firewall is on. It blocks everything its own rules do not allow, so an anti-cheat's programs and services can lose network access until you allow them.", "KOS Firewall is on. It blocks everything its own rules do not allow, so an anti-cheat's programs and services can lose network access until you allow them.");
    public static string AntiCheatFirewallFix => L("Allow the anti-cheat's programs and services on the Firewall page, or use the Windows firewall.", "Allow the anti-cheat's programs and services on the Firewall page, or use the Windows firewall.");

    public static string AntiCheatSecureBootOff => L("Secure Boot is off or not available on this PC. The anti-cheat requirements below say which anti-cheats ask for it.", "Secure Boot is off or not available on this PC. The anti-cheat requirements below say which anti-cheats ask for it.");

    // ---------- the requirements checklist (AntiCheatRequirements) ----------
    public static string AcReqHeading => L("Anti-cheat requirements", "Anti-cheat requirements");
    public static string AcReqThisPc => L("This PC", "This PC");
    public static string AcReqIntro => L("What each anti-cheat's official support pages say it requires, against what this PC shows. Only what those pages state is listed; nothing is guessed. A pass doesn't mean the anti-cheat accepts this PC.", "What each anti-cheat's official support pages say it requires, against what this PC shows. Only what those pages state is listed; nothing is guessed. A pass doesn't mean the anti-cheat accepts this PC.");
    public static string AcReqPass => L("Pass", "Pass");
    public static string AcReqFail => L("Fail", "Fail");
    public static string AcReqUnknownResult => L("Unknown", "Unknown");
    public static string AcReqRequired => L("required", "required");
    public static string AcReqRequiredForSome => L("required for some players or modes", "required for some players or modes");
    public static string AcReqInstalled => L("installed", "installed");
    public static string AcReqNotInstalled => L("not installed", "not installed");
    public static string AcReqNotDetected => L("KOS doesn't detect whether it's installed", "KOS doesn't detect whether it's installed");
    public static string AcReqNotStatedLabel => L("Its official pages say nothing about", "Its official pages say nothing about");
    public static string AcReqNothingStated => L("Its official pages that KOS could read state none of these requirements.", "Its official pages that KOS could read state none of these requirements.");
    public static string AcReqYes => L("yes", "yes");
    public static string AcReqNo => L("no", "no");
    public static string AcReqNoStatement => L("No official statement found (checked 2026-12-07).", "No official statement found (checked 2026-12-07).");
    public static string AcReqTpm20 => L("TPM 2.0, seen by Windows", "TPM 2.0, seen by Windows");
    public static string AcReqTpmNone => L("Windows sees no TPM (absent, or off in the BIOS)", "Windows sees no TPM (absent, or off in the BIOS)");
    public static string AcReqSecureBootOn => L("On", "On");
    public static string AcReqSecureBootOff => L("Off (the PC boots in UEFI mode)", "Off (the PC boots in UEFI mode)");
    public static string AcReqSecureBootNone => L("Not available (legacy BIOS boot, or Windows doesn't report it)", "Not available (legacy BIOS boot, or Windows doesn't report it)");
    public static string AcReqRunning => L("Running", "Running");
    public static string AcReqNotRunning => L("Not running", "Not running");

    public static string AcReqRicochet => L("Ricochet (Call of Duty)", "Ricochet (Call of Duty)");
    public static string AcReqJavelin => L("EA Javelin (Battlefield 6)", "EA Javelin (Battlefield 6)");
    public static string AcReqBattlEye => L("BattlEye", "BattlEye");
    public static string AcReqEac => L("Easy Anti-Cheat", "Easy Anti-Cheat");
    public static string AcReqEsea => L("ESEA", "ESEA");
    public static string AcReqGameGuard => L("nProtect GameGuard", "nProtect GameGuard");

    public static string AcReqVanguardNote => L("Riot says Kernel DMA protection is not a Vanguard requirement (IOMMU on in the BIOS is what it checks), and VAN:RESTRICTION also asks for Windows build 19045 or 26100 and later.", "Riot says Kernel DMA protection is not a Vanguard requirement (IOMMU on in the BIOS is what it checks), and VAN:RESTRICTION also asks for Windows build 19045 or 26100 and later.");
    public static string AcReqFaceitNote => L("FACEIT requires IOMMU for a share of players (everyone above 3,000 Elo since August 2025) and VBS with it. Its Secure Boot page speaks of \"the required 2023 Microsoft certificates\" that modern BIOS updates bring.", "FACEIT requires IOMMU for a share of players (everyone above 3,000 Elo since August 2025) and VBS with it. Its Secure Boot page speaks of \"the required 2023 Microsoft certificates\" that modern BIOS updates bring.");
    public static string AcReqRicochetNote => L("Black Ops 7: without them some modes, Ranked included, are closed; the page also says other security measures may be enforced.", "Black Ops 7: without them some modes, Ranked included, are closed; the page also says other security measures may be enforced.");
    public static string AcReqBattlEyeNote => L("BattlEye's FAQ says Kernel-mode Hardware-enforced Stack Protection (under Core isolation) stops its driver from loading, and test signing mode isn't supported.", "BattlEye's FAQ says Kernel-mode Hardware-enforced Stack Protection (under Core isolation) stops its driver from loading, and test signing mode isn't supported.");
    public static string AcReqEacNote => L("No official Easy Anti-Cheat page could be read; requirements vary by game.", "No official Easy Anti-Cheat page could be read; requirements vary by game.");
    public static string AcReqEseaNote => L("ESEA's support now sends to FACEIT's help center; no ESEA statement found.", "ESEA's support now sends to FACEIT's help center; no ESEA statement found.");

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

    public static string AcReqNotRead(string why) => L($"Couldn't be read ({why})", $"Couldn't be read ({why})");
    public static string AcReqTpmOther(int version) => version == 1 ? "TPM 1.2 (not 2.0)" : $"TPM of an unknown version ({version})";
    public static string AcReqCertsFromDb(string windows, string uefi, string optionRom, string kek) => L($"Secure Boot database: Windows UEFI CA 2023 {windows}, Microsoft UEFI CA 2023 {uefi}, Microsoft Option ROM UEFI CA 2023 {optionRom}; KEK 2K CA 2023 in KEK: {kek}", $"Secure Boot database: Windows UEFI CA 2023 {windows}, Microsoft UEFI CA 2023 {uefi}, Microsoft Option ROM UEFI CA 2023 {optionRom}; KEK 2K CA 2023 in KEK: {kek}");
    public static string AcReqCertsFromRegistry(int? capable, string? status, string why) => L($"From Windows' servicing values (the database itself needs administrator{(why.Length > 0 ? ": " + why : "")}): WindowsUEFICA2023Capable {(capable?.ToString() ?? "absent")}, UEFICA2023Status {status ?? "absent"}", $"From Windows' servicing values (the database itself needs administrator{(why.Length > 0 ? ": " + why : "")}): WindowsUEFICA2023Capable {(capable?.ToString() ?? "absent")}, UEFICA2023Status {status ?? "absent"}");
    public static string AcReqIommu(string? table, bool? kernelDma) =>
        (table switch { "DMAR" => "The firmware publishes the IOMMU table (DMAR, Intel VT-d)", "IVRS" => "The firmware publishes the IOMMU table (IVRS, AMD-Vi)", _ => "The firmware publishes no IOMMU table (DMAR or IVRS)" })
        + "; Kernel DMA protection " + (kernelDma switch { true => "on", false => "off", _ => "not reported" });
    public static string AcReqFailed(string name, IEnumerable<string> items) => L($"{name} requires, per its official support pages, what this PC fails: {string.Join(", ", items)}.", $"{name} requires, per its official support pages, what this PC fails: {string.Join(", ", items)}.");

    public static string AntiCheatUnknown(string what, string why) => L($"{what} couldn't be read ({why}).", $"{what} couldn't be read ({why}).");
    public static string AntiCheatIsolationUnknown => L("The state of VBS and memory integrity couldn't be read (Windows tells only an administrator when VBS is off). Run the Toolbox as administrator to check it.", "The state of VBS and memory integrity couldn't be read (Windows tells only an administrator when VBS is off). Run the Toolbox as administrator to check it.");

    // ---------- what the check was reading when a read fails ----------
    public static string AntiCheatSrcNotRead => L("not read", "not read");
    public static string AntiCheatWhatInstalled => L("The installed anti-cheats", "The installed anti-cheats");
    public static string AntiCheatWhatSwitch => L("The compatibility switch", "The compatibility switch");
    public static string AntiCheatWhatVbs => L("The state of VBS and memory integrity", "The state of VBS and memory integrity");
    public static string AntiCheatWhatBlocklist => L("The vulnerable driver blocklist", "The vulnerable driver blocklist");
    public static string AntiCheatWhatSigning => L("Test signing", "Test signing");
    public static string AntiCheatWhatRw => L("RW", "RW");
    public static string AntiCheatWhatRtss => L("Whether RTSS is running", "Whether RTSS is running");
    public static string AntiCheatWhatGovernor => L("KOS Governor's settings", "KOS Governor's settings");
    public static string AntiCheatWhatShell => L("KOS Shell's switches", "KOS Shell's switches");
    public static string AntiCheatWhatKosStart => L("the Start menu choice", "the Start menu choice");
    public static string AntiCheatWhatFirewall => L("KOS Firewall's state", "KOS Firewall's state");
    public static string AntiCheatWhatSecureBoot => L("Secure Boot", "Secure Boot");

    // ---------- RW gate ----------
    public static string RwAntiCheatCompat => L("Anti-cheat compatibility is on, so KOS does not install RW: its driver is on Microsoft's vulnerable driver blocklist and kernel anti-cheats may refuse a vulnerable driver. " +
        "An RW that is already installed keeps loading at sign-in until USB interrupt moderation off is turned off. " +
        "Turn Anti-cheat compatibility off under Windows › Security to use this option.", "Anti-cheat compatibility is on, so KOS does not install RW: its driver is on Microsoft's vulnerable driver blocklist and kernel anti-cheats may refuse a vulnerable driver. " +
        "An RW that is already installed keeps loading at sign-in until USB interrupt moderation off is turned off. " +
        "Turn Anti-cheat compatibility off under Windows › Security to use this option.");

    // ---------- Home row ----------
    public static string AntiCheatChecking => L("Checking…", "Checking…");
    public static string AntiCheatSevBlocks => L("Blocks", "Blocks");
    public static string AntiCheatSevMayBlock => L("May block", "May block");
    public static string AntiCheatSevInfo => L("Info", "Info");
    public static string AntiCheatCheckFailed(string why) => L($"The check couldn't run: {why}", $"The check couldn't run: {why}");
    /// <summary>The row's second line: what was found, and whether the compatibility switch is on.</summary>
    public static string AntiCheatRowSub(int blocks, int mayBlock, bool installedAny, bool switchOn) =>
        (blocks > 0 ? $"{blocks} blocking · {mayBlock} may block" : mayBlock > 0 ? $"{mayBlock} may block" : installedAny ? "Nothing found" : "No anti-cheat installed")
        + (switchOn ? " · switch on" : " · switch off");
}
