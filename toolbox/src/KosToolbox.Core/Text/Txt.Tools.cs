namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string ToolMissing(string path) => L($"The program no longer exists: {path}", $"The program no longer exists: {path}");
    public static string ScriptChanged(string path, string hash) => L($"The script {path} changed since the version reviewed for the toolbox (SHA-256 {hash}…), so it won't run. Run KOS Setup (with the KOS scripts for one in Setup): it puts the reviewed version back over an older KOS version. A file it doesn't recognise as a KOS version is kept (someone may have edited it): delete it first.", $"The script {path} changed since the version reviewed for the toolbox (SHA-256 {hash}…), so it won't run. Run KOS Setup (with the KOS scripts for one in Setup): it puts the reviewed version back over an older KOS version. A file it doesn't recognise as a KOS version is kept (someone may have edited it): delete it first.");
    public static string WritableByOthers(string sid) => L($"{sid} can write in it, so it is not trusted to hold a program that runs elevated.", $"{sid} can write in it, so it is not trusted to hold a program that runs elevated.");
    public static string ToolOwnerProblem(string path, string? owner) => L($"{path} is owned by {owner ?? "an unknown account"}, not by SYSTEM, Administrators or TrustedInstaller. A standard user could have replaced it, and it would open with the toolbox's administrator rights.", $"{path} is owned by {owner ?? "an unknown account"}, not by SYSTEM, Administrators or TrustedInstaller. A standard user could have replaced it, and it would open with the toolbox's administrator rights.");
    public static string LinkUnknown(string path, string message) => L($"Couldn't check whether {path} is a link, so it isn't used: {message}", $"Couldn't check whether {path} is a link, so it isn't used: {message}");
    public static string LogFileIsLink(string path) => L($"{path} is a link; the log isn't written through links.", $"{path} is a link; the log isn't written through links.");
    public static string FolderIsLink(string path) => L($"{path} is a link to another folder; for safety KOS doesn't save or load anything there.", $"{path} is a link to another folder; for safety KOS doesn't save or load anything there.");
    public static string ToolOwnerUnknown(string path, string message) => L($"Couldn't check who owns {path}: {message}", $"Couldn't check who owns {path}: {message}");

    // ---------- Tools › Get tools ----------
    public static string TabGetTools => L("Get tools", "Get tools");
    public static string GetToolsIntro => L("KOS doesn't ship these programs. A pinned one is downloaded from its vendor and checked (SHA-256 and the vendor's signature) before it goes into the tools folder; for the others, the button opens the official page and you download it yourself.", "KOS doesn't ship these programs. A pinned one is downloaded from its vendor and checked (SHA-256 and the vendor's signature) before it goes into the tools folder; for the others, the button opens the official page and you download it yourself.");
    public static string ToolDownload => L("Download", "Download");
    public static string ToolOfficialPage => L("Official page", "Official page");
    public static string ToolInstalledBadge => L("In the tools folder", "In the tools folder");
    public static string ToolLinkOnly(string name) => L($"{name} isn't pinned by KOS: get it from its official page.", $"{name} isn't pinned by KOS: get it from its official page.");
    public static string ToolAlreadyThere(string name, string folder) => L($"{name} is already in {folder}. Delete that folder first to download it again.", $"{name} is already in {folder}. Delete that folder first to download it again.");
    public static string ToolProgramMissing(string name, string exe) => L($"{name}: the download doesn't contain {exe}; nothing was installed.", $"{name}: the download doesn't contain {exe}; nothing was installed.");
    public static string ToolWrongSigner(string name, string publisher, string? signer) => L($"{name}: {(signer is null ? "the program isn't signed" : $"the program is signed by {signer}")}, not {publisher}; nothing was installed.", $"{name}: {(signer is null ? "the program isn't signed" : $"the program is signed by {signer}")}, not {publisher}; nothing was installed.");
    public static string ToolDownloaded(string name) => L($"{name} is in the tools folder.", $"{name} is in the tools folder.");

    // ---------- fixes ----------
    public static string CommandFailed(string command, int code, string output) => L($"{command} failed (exit code {code}): {output}", $"{command} failed (exit code {code}): {output}");
    public static string RestartingToFirmware => L("Restarting into the UEFI firmware settings.", "Restarting into the UEFI firmware settings.");
    public static string NetworkResetDone(int values) => L($"Network reset: {values} adapter power and wake overrides removed, Winsock and TCP/IP reset, DNS and ARP caches flushed. Restart to finish.", $"Network reset: {values} adapter power and wake overrides removed, Winsock and TCP/IP reset, DNS and ARP caches flushed. Restart to finish.");
    public static string TimeSynced(string servers) => L($"Windows Time registered again and synced with {servers}.", $"Windows Time registered again and synced with {servers}.");
    public static string TimeServiceFixedNoSync(string servers) => L($"Windows Time registered again with {servers}, but the sync didn't answer yet. Check the internet connection; Windows retries on its own.", $"Windows Time registered again with {servers}, but the sync didn't answer yet. Check the internet connection; Windows retries on its own.");
    public static string BootExecuteAlreadyThere => L("BootExecute is already there, so partition tools can schedule their restart job: nothing changed.", "BootExecute is already there, so partition tools can schedule their restart job: nothing changed.");
    public static string BootExecuteFixed => L("BootExecute is back (empty, so Windows still skips its disk check at boot). Partition tools such as MiniTool Partition Wizard can schedule their restart job again.", "BootExecute is back (empty, so Windows still skips its disk check at boot). Partition tools such as MiniTool Partition Wizard can schedule their restart job again.");
    public static string BootExecuteNotWritten => L("BootExecute couldn't be written: reading it back didn't give an empty multi-string.", "BootExecute couldn't be written: reading it back didn't give an empty multi-string.");
    public static string SecConfigMissing => L("SecConfig.efi isn't in System32, so the UEFI lock can't be cleared on this installation.", "SecConfig.efi isn't in System32, so the UEFI lock can't be cleared on this installation.");
    public static string VbsNotLocked => L("VBS isn't kept on by a UEFI lock: either it's off, or the registry still turns it on. Turn VBS off and restart first; use this only if it still runs after that.", "VBS isn't kept on by a UEFI lock: either it's off, or the registry still turns it on. Turn VBS off and restart first; use this only if it still runs after that.");
    public static string NoFreeDriveLetter => L("No free drive letter to mount the EFI partition.", "No free drive letter to mount the EFI partition.");
    public static string VbsUnlockScheduled => L("Scheduled for the next restart: confirm at boot when SecConfig asks (press the key it shows), and the VBS UEFI lock is cleared.", "Scheduled for the next restart: confirm at boot when SecConfig asks (press the key it shows), and the VBS UEFI lock is cleared.");
}
