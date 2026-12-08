using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.Text;

/// <summary>
/// All the text the toolbox displays, in English and in one place (core and UI; the XAML uses
/// {x:Static t:Txt.Name}). The UI doesn't depend on the Windows language. Proper names, paths, commands,
/// GUIDs and raw system messages are shown as they come, always accompanied by an explanation from here.
/// </summary>
public static partial class Txt
{
    /// <summary>A text in English and in Portuguese (Brazil), the one of <see cref="UiLanguage"/>. Both always written, with the same parameters (TxtLanguageTests).</summary>
    static string L(string en, string pt) => UiLanguage.Pick(en, pt);

    // ---------- standard terms ----------
    public static string Enabled => L("Enabled", "Enabled");
    public static string Disabled => L("Disabled", "Disabled");
    public static string Partial => L("Partial", "Partial");
    public static string NotConfigured => L("Not configured", "Not configured");
    public static string NotConfiguredOption => L("Not configured", "Not configured");
    public static string Unknown => L("Unknown", "Unknown");
    public static string Unavailable => L("Unavailable", "Unavailable");
    public static string ReadError => L("Read error", "Read error");
    public static string RestartRequired => L("Restart required", "Restart required");
    public static string Active => L("Active", "Active");
    public static string Running => L("Running", "Running");
    public static string Stopped => L("Stopped", "Stopped");
    public static string Apply => L("Apply", "Apply");
    public static string Discard => L("Discard", "Discard");
    public static string Restore => L("Restore", "Restore");
    public static string Refresh => L("Refresh", "Refresh");
    public static string Open => L("Open", "Open");
    public static string OpenFolder => L("Open folder", "Open folder");
    public static string Cancel => L("Cancel", "Cancel");
    public static string Ok => L("OK", "OK");
    public static string Close => L("Close", "Close");
    public static string Run => L("Run", "Run");
    public static string Restart => L("Restart", "Restart");
    public static string Standard => L("Standard", "Standard");
    public static string Advanced => L("Advanced", "Advanced");
    public static string Enable => L("Enable", "Enable");
    public static string Disable => L("Disable", "Disable");
    public static string CreateSnapshot => L("Create snapshot", "Create snapshot");
    public static string Details => L("Details", "Details");
    public static string ViewDetails => L("View details", "View details");
    public static string NotFound => L("Not found", "Not found");
    public static string ReadErrorWith(string message) => L($"Read error: {message}", $"Read error: {message}");

    // ---------- tweak state ----------
    public static string NoComponentsPresent => L("None of the components this setting uses exist on this installation.", "None of the components this setting uses exist on this installation.");
    public static string NotConfiguredDetail => L("None of the values this setting uses are present, and no option is defined by their absence. Windows uses its built-in behavior.", "None of the values this setting uses are present, and no option is defined by their absence. Windows uses its built-in behavior.");
    public static string UnknownDetail => L("Values are present, but they don't match any option.", "Values are present, but they don't match any option.");
    public static string ReadFailed(string display, string message) => L($"Couldn't read {display}: {message}", $"Couldn't read {display}: {message}");
    public static string PartialDetail(int hits, int total, string label) => L($"{hits} of {total} values match \"{label}\"; the others are missing or different.", $"{hits} of {total} values match \"{label}\"; the others are missing or different.");

    /// <summary>Short name of the state; <paramref name="label"/> is the option when there is a match.</summary>
    public static string StatusName(TweakStatus status, string? label) => status switch
    {
        TweakStatus.Matched => label ?? Unknown,
        TweakStatus.Partial => Partial,
        TweakStatus.NotConfigured => NotConfigured,
        TweakStatus.Unavailable => Unavailable,
        TweakStatus.ReadError => ReadError,
        _ => Unknown,
    };

    public static string CantApplyReadError(string? detail) => $"The current state couldn't be read, so nothing was changed. {detail}".TrimEnd();
    public static string AlreadySet(string label) => L($"Already set to \"{label}\".", $"Already set to \"{label}\".");
    public static string AppliedRestart(string label) => L($"Set to \"{label}\" and verified. Restart required.", $"Set to \"{label}\" and verified. Restart required.");
    public static string AppliedVerified(string label) => L($"Set to \"{label}\" and verified.", $"Set to \"{label}\" and verified.");
    public static string NotConfirmed(string state) => L($"The change wasn't confirmed when the system was read again. Current state: {state}. Details are in the log.", $"The change wasn't confirmed when the system was read again. Current state: {state}. Details are in the log.");
    public static string NoSavedState => L("There is no saved state to restore.", "There is no saved state to restore.");
    public static string CustomStateScriptRestore => L("The saved state doesn't match any option, and this setting is applied by a script. Choose an option instead.", "The saved state doesn't match any option, and this setting is applied by a script. Choose an option instead.");
    public static string CustomStateNeedsAdmin => L("Restoring custom values needs the toolbox to run as administrator (Settings › Restart as administrator).", "Restoring custom values needs the toolbox to run as administrator (Settings › Restart as administrator).");
    public static string ValuesRestored => L("Values restored and verified.", "Values restored and verified.");
    public static string SomeValuesNotRestored(string list) => L($"Some values weren't restored: {list}", $"Some values weren't restored: {list}");
    public static string ActionNotImplemented => L("This action has no implementation.", "This action has no implementation.");
    public static string Done => L("Done.", "Done.");
    public static string DoneRestart => L("Done. Restart required.", "Done. Restart required.");
    public static string ScriptNonZero => L("The script returned a nonzero exit code; see the log.", "The script returned a nonzero exit code; see the log.");
    // ---------- anti-cheats (after turning VBS or memory integrity off) ----------
    public static string AntiCheatVanguard => L("Riot Vanguard is installed: Riot can ask for memory integrity, which needs VBS (error VAN: RESTRICTION: 5).", "Riot Vanguard is installed: Riot can ask for memory integrity, which needs VBS (error VAN: RESTRICTION: 5).");
    public static string AntiCheatFaceitVbs => L("FACEIT is installed: FACEIT requires VBS and IOMMU on some accounts.", "FACEIT is installed: FACEIT requires VBS and IOMMU on some accounts.");
    public static string AntiCheatFaceitHvci => L("FACEIT is installed: it asks for memory integrity only on some accounts, and tells you when it does.", "FACEIT is installed: it asks for memory integrity only on some accounts, and tells you when it does.");

    public static string DefenderRemoved => L("Microsoft Defender was removed from this image (its services are gone): that cannot be undone from the Toolbox. A build that keeps Defender installed (off by default) has this control.", "Microsoft Defender was removed from this image (its services are gone): that cannot be undone from the Toolbox. A build that keeps Defender installed (off by default) has this control.");
    public static string DefenderTamperProtection => L("Tamper Protection is on, or its state can't be read: Windows reverts changes to Defender's settings while it is on. Turn it off in Windows Security › Virus & threat protection › Manage settings first, then try again.", "Tamper Protection is on, or its state can't be read: Windows reverts changes to Defender's settings while it is on. Turn it off in Windows Security › Virus & threat protection › Manage settings first, then try again.");
    public static string DefenderRisk => L("Turning Microsoft Defender and SmartScreen off leaves this PC without real-time protection: malware and unsafe downloads are no longer blocked or reported. A restart finishes it. Windows or a Defender update can turn it on again; KOS turns it off again at the next sign-in while you leave it off, and you can turn it on here at any time.", "Turning Microsoft Defender and SmartScreen off leaves this PC without real-time protection: malware and unsafe downloads are no longer blocked or reported. A restart finishes it. Windows or a Defender update can turn it on again; KOS turns it off again at the next sign-in while you leave it off, and you can turn it on here at any time.");
    public static string DefenderSecurityNote => L("Defender and SmartScreen are off: files and downloads are no longer scanned.", "Defender and SmartScreen are off: files and downloads are no longer scanned.");

    public static string IntelOnly => L("Available only on Intel processors.", "Available only on Intel processors.");
    public static string AmdOnly => L("Available only on AMD processors.", "Available only on AMD processors.");
    /// <summary>Why Windows refuses the RW driver (RwDrv.sys); null when it can load.</summary>
    public static string RwBlocked(string reason) => L($"Windows blocks the RW driver this needs: {reason}. {RwHow(reason)}", $"Windows blocks the RW driver this needs: {reason}. {RwHow(reason)}");

    /// <summary>What to do about each reason, naming the catalog entry (Windows › Security) that turns it off; each of those asks first.</summary>
    static string RwHow(string reason) =>
        // the reason is one of the texts below, of this process's language (a switch needs constants)
        reason == RwBlocklistOn ? "Turn off “Vulnerable driver blocklist” under Windows › Security (it asks first, and a restart applies it). Smart App Control, if it is on, keeps the blocklist on and can only be turned off in Windows Security."
        : reason == RwHvciRunning ? "Turn off “Memory integrity (HVCI)” under Windows › Security (it asks first), then restart."
        // The same text covers "the secure kernel state couldn't be read": if VBS is not on in Windows, run the toolbox as administrator and try again.
        : reason == RwVbsRunning ? "Turn off “Virtualization-based security (VBS)” under Windows › Security (it asks first), then restart. If VBS is not on, Windows would not tell the toolbox its state: run the toolbox as administrator and try again."
        : "Run the toolbox as administrator and try again.";
    public static string RwBlocklistOn => L("the vulnerable driver blocklist is on", "the vulnerable driver blocklist is on");
    public static string RwVbsRunning => L("virtualization-based security (VBS) is running", "virtualization-based security (VBS) is running");
    public static string RwHvciRunning => L("memory integrity (HVCI) is running", "memory integrity (HVCI) is running");
    public static string RwUnreadable => L("the driver blocklist or Smart App Control state couldn't be read", "the driver blocklist or Smart App Control state couldn't be read");
    public static string RwNotInstalled(string dropFile) => L($"RW (Rw.exe) isn't installed. Put the file with SHA-256 {Devices.RwPackage.Sha256} at {dropFile} and try again.", $"RW (Rw.exe) isn't installed. Put the file with SHA-256 {Devices.RwPackage.Sha256} at {dropFile} and try again.");
    public static string RwWrongFile(string what) => L($"The Rw.exe offered doesn't match the pinned file ({what}); it was not installed.", $"The Rw.exe offered doesn't match the pinned file ({what}); it was not installed.");
    public static string RwRiskNote => L("This installs RW-Everything and, at every sign-in, loads its driver (RwDrv.sys) to write USB controller registers. That driver is on Microsoft's vulnerable driver blocklist: any program that can talk to it can read and write memory and hardware as the system. It only loads while the blocklist, Smart App Control, virtualization-based security and memory integrity are all off. You can turn this option off again here.", "This installs RW-Everything and, at every sign-in, loads its driver (RwDrv.sys) to write USB controller registers. That driver is on Microsoft's vulnerable driver blocklist: any program that can talk to it can read and write memory and hardware as the system. It only loads while the blocklist, Smart App Control, virtualization-based security and memory integrity are all off. You can turn this option off again here.");
    public static string RwSecurityNote => L("RW's driver (RwDrv.sys) is loaded at every sign-in while this is on.", "RW's driver (RwDrv.sys) is loaded at every sign-in while this is on.");

    // ---------- Start menu ----------
    public static string StartSearchOpenShell => L("Open-Shell is the active Start menu and has its own search. To change this, set \"Start menu\" to Windows first.", "Open-Shell is the active Start menu and has its own search. To change this, set \"Start menu\" to Windows first.");
    public static string StartSearchNoWindowsMenu => L("The Windows Start menu is off (StartMenuExperienceHost.exe is renamed or missing), so its search isn't used.", "The Windows Start menu is off (StartMenuExperienceHost.exe is renamed or missing), so its search isn't used.");
    public static string StartMenuHostMissing => L("The Windows Start menu app (StartMenuExperienceHost) isn't on this installation.", "The Windows Start menu app (StartMenuExperienceHost) isn't on this installation.");
    public static string StartMenuHostBoth => L("Both StartMenuExperienceHost.exe and StartMenuExperienceHost.old exist, so it can't be told whether the Windows Start menu is on. Remove the extra file first.", "Both StartMenuExperienceHost.exe and StartMenuExperienceHost.old exist, so it can't be told whether the Windows Start menu is on. Remove the extra file first.");
    public static string OpenShellMissing => L("Open-Shell isn't installed.", "Open-Shell isn't installed.");
    public static string OpenShellDownloadFailed(string why) => L($"Open-Shell couldn't be downloaded ({why}); nothing was installed.", $"Open-Shell couldn't be downloaded ({why}); nothing was installed.");
    public static string OpenShellWrongFile(string what) => L($"The Open-Shell setup downloaded doesn't match the pinned file ({what}); it was not run.", $"The Open-Shell setup downloaded doesn't match the pinned file ({what}); it was not run.");
    public static string OpenShellInstallFailed(int exitCode) => L($"Open-Shell's setup ended (exit code {exitCode}) without installing it.", $"Open-Shell's setup ended (exit code {exitCode}) without installing it.");
    public static string KosStartNoPowerRun => L("KOS Start turns the Windows Start menu off, which needs PowerRun.exe in the Windows folder (it comes with the KOS image). It isn't there, so KOS Start isn't chosen.", "KOS Start turns the Windows Start menu off, which needs PowerRun.exe in the Windows folder (it comes with the KOS image). It isn't there, so KOS Start isn't chosen.");
    public static string KosStartNoSignIn => L("KOS Start turns the Windows Start menu off, and only KOS Engine starts KOS Start, but KOS Engine doesn't start with Windows here. Turn on \"Start with Windows\" in KOS Governor's Settings first.", "KOS Start turns the Windows Start menu off, and only KOS Engine starts KOS Start, but KOS Engine doesn't start with Windows here. Turn on \"Start with Windows\" in KOS Governor's Settings first.");
    public static string KosStartMissing => L("KOS Start isn't installed (KosStart.exe isn't in the KOS Engine folder). Reinstall KOS to get it.", "KOS Start isn't installed (KosStart.exe isn't in the KOS Engine folder). Reinstall KOS to get it.");

    // ---------- other settings ----------
    public static string FirewallRulesMissing => L("None of these firewall rules exist (the Advanced profile deletes every rule).", "None of these firewall rules exist (the Advanced profile deletes every rule).");
    public static string NoDisks => L("No internal disks were found.", "No internal disks were found.");
    public static string FileMissing(string path) => L($"{path} isn't on this installation.", $"{path} isn't on this installation.");
    public static string RenamedBoth(string path) => L($"Both {Path.GetFileName(path)} and its .old copy exist, so it can't be told whether it's on. Remove the extra file first.", $"Both {Path.GetFileName(path)} and its .old copy exist, so it can't be told whether it's on. Remove the extra file first.");

    // ---------- elevation ----------
    public static string ElevatedRefused(string logs) => L($"The elevated process refused the request. Details are in the log ({logs}).", $"The elevated process refused the request. Details are in the log ({logs}).");
    public static string ElevatedFailed(int code, string logs) => L($"The elevated task failed (exit code {code}). Details are in the log ({logs}).", $"The elevated task failed (exit code {code}). Details are in the log ({logs}).");

    // ---------- folders and actions ----------
    public static string FolderNotFound(string path) => L($"Folder not found: {path}", $"Folder not found: {path}");
    public static string FolderOpened => L("Folder opened.", "Folder opened.");
    public static string ExplorerRestarted => L("Explorer restarted.", "Explorer restarted.");
    public static string ExplorerNotBack => L("Explorer didn't come back on its own. Start it from Task Manager (the elevated toolbox shouldn't start it).", "Explorer didn't come back on its own. Start it from Task Manager (the elevated toolbox shouldn't start it).");
    public static string EventLogsCleared(int count) => L($"{count} event logs cleared.", $"{count} event logs cleared.");
    public static string EventLogsPartial(int ok, int total, IEnumerable<string> failed) => L($"{ok} of {total} event logs cleared. Not cleared: {string.Join("; ", failed)}", $"{ok} of {total} event logs cleared. Not cleared: {string.Join("; ", failed)}");

    // ---------- Home ----------
    public static string InfoKosVersion => L("KOS version", "KOS version");
    public static string InfoPostSetup => L("Post-setup", "Post-setup");
    public static string RebootComponentServicing => L("Windows component servicing", "Windows component servicing");
    public static string RebootWindowsUpdate => L("Windows Update", "Windows Update");
    public static string RebootPendingFiles => L("Files waiting to be replaced", "Files waiting to be replaced");
    public static string RebootCheckFailed(string message) => L($"Couldn't check ({message})", $"Couldn't check ({message})");
}
