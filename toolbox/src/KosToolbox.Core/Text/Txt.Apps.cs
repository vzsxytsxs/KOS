namespace KosToolbox.Core.Text;

/// <summary>Texts for the Apps page (installed programs and Store apps).</summary>
public static partial class Txt
{
    public static string PageApps => L("Apps", "Apps");
    public static string PageAppsSubtitle => L("Installed programs and Microsoft Store apps.", "Installed programs and Microsoft Store apps.");
    public static string TabStoreApps => L("Store apps", "Store apps");
    public static string Opened => L("Opened.", "Opened.");
    public static string ColPublisher => L("Publisher", "Publisher");
    public static string ColVersion => L("Version", "Version");
    public static string ColInstalled => L("Installed", "Installed");
    public static string ColKind => L("Type", "Type");
    public static string AppsReadFailed(string message) => L($"The list couldn't be read: {message}", $"The list couldn't be read: {message}");

    // ---------- programs ----------
    public static string ProgramsNote => L("The same entries as Settings › Apps (Uninstall registry keys). Uninstall runs the program's own uninstaller; when it closes, the list is read again.", "The same entries as Settings › Apps (Uninstall registry keys). Uninstall runs the program's own uninstaller; when it closes, the list is read again.");
    public static string Uninstall => L("Uninstall", "Uninstall");
    public static string OpenLocation => L("Open install location", "Open install location");
    public static string WaitingForUninstaller => L("Waiting for the uninstaller to finish…", "Waiting for the uninstaller to finish…");
    public static string UninstallerMissing(string? command) => L($"The uninstaller wasn't found: {command}", $"The uninstaller wasn't found: {command}");
    public static string Uninstalled(string name) => L($"{name} was removed.", $"{name} was removed.");
    public static string StillListed(string name) => L($"The uninstaller closed, but {name} is still listed. If it's still open or was cancelled, finish it and press Refresh (F5).", $"The uninstaller closed, but {name} is still listed. If it's still open or was cancelled, finish it and press Refresh (F5).");

    // ---------- leftovers and Force removal ----------
    public static string ForceRemoval => L("Force removal", "Force removal");
    public static string ScanningLeftovers => L("Looking for leftovers…", "Looking for leftovers…");
    public static string DeletingLeftovers => L("Deleting the checked items…", "Deleting the checked items…");
    public static string ForceRemovalTooltip => L("For a program whose uninstaller is broken or missing: finds its folder, its uninstall entry and its leftovers without running the uninstaller. Nothing is deleted before you check and confirm the list.", "For a program whose uninstaller is broken or missing: finds its folder, its uninstall entry and its leftovers without running the uninstaller. Nothing is deleted before you check and confirm the list.");
    public static string UninstalledLeftovers(string name, int count) => L($"{name} was removed. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.", $"{name} was removed. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.");
    public static string UninstalledClean(string name) => L($"{name} was removed. No leftovers were found.", $"{name} was removed. No leftovers were found.");
    public static string AppRemovedLeftovers(string name, int count) => L($"{name} was removed for your account. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.", $"{name} was removed for your account. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.");
    public static string ForceRemovalFound(string name, int count) => L($"{count} item{(count == 1 ? "" : "s")} of {name} found: check what to delete.", $"{count} item{(count == 1 ? "" : "s")} of {name} found: check what to delete.");
    public static string NothingFound(string name) => L($"Nothing of {name} was found to delete.", $"Nothing of {name} was found to delete.");
    public static string LeftoversTitle(string name) => L($"Leftovers of {name}", $"Leftovers of {name}");
    public static string ForceRemovalTitle(string name) => L($"Force removal: {name}", $"Force removal: {name}");
    public static string LeftoversNote => L("Found after the uninstaller closed: folders and shortcuts that point to the program or have its name, and its registry entries, services and scheduled tasks. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.", "Found after the uninstaller closed: folders and shortcuts that point to the program or have its name, and its registry entries, services and scheduled tasks. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.");
    public static string ForceRemovalNote => L("Everything of the program, without running its uninstaller: its folder, its uninstall entry and its leftovers. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.", "Everything of the program, without running its uninstaller: its folder, its uninstall entry and its leftovers. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.");
    public static string ColItem => L("Item", "Item");
    public static string ColReason => L("Why", "Why");
    public static string LeftoversStats(int total, int checkedCount, long size) => L($"{total} items · {checkedCount} checked · {Size(size)} in checked folders and files", $"{total} items · {checkedCount} checked · {Size(size)} in checked folders and files");
    public static string LeftoversRemoved(int removed, int kept, int failed, string? backup) =>
        $"{removed} item{(removed == 1 ? "" : "s")} deleted and confirmed." + (kept > 0 ? $" {kept} kept (not empty)." : "") + (failed > 0 ? $" {failed} not deleted." : "")
        + (backup is null ? "" : $" Registry, services and tasks backup: {backup}");
    public static string LeftoversFailed(IEnumerable<string> lines) => "Not deleted: " + string.Join("; ", lines);
    public static string LeftoversAllGone => L("Nothing else was found.", "Nothing else was found.");
    public static string LeftoverNeedsAdmin => L("Deleting this needs the toolbox running as administrator (Settings › Restart as administrator).", "Deleting this needs the toolbox running as administrator (Settings › Restart as administrator).");
    public static string LeftoverNotAllowed => L("For safety, the toolbox doesn't delete this location.", "For safety, the toolbox doesn't delete this location.");
    public static string LeftoverBackupFailed(string message) => L($"Not deleted: the backup failed ({message}).", $"Not deleted: the backup failed ({message}).");
    public static string LeftoverFolderPartly(string message) => L($"Some files couldn't be deleted (in use or protected): {message}", $"Some files couldn't be deleted (in use or protected): {message}");
    public static string KindFolder => L("Folder", "Folder");
    public static string KindFile => L("Shortcut", "Shortcut");
    public static string KindRegistryKey => L("Registry key", "Registry key");
    public static string KindRegistryValue => L("Registry value", "Registry value");
    public static string KindService => L("Service", "Service");
    public static string KindTask => L("Scheduled task", "Scheduled task");
    public static string GroupFiles => L("Files and folders", "Files and folders");
    public static string GroupShortcuts => L("Shortcuts", "Shortcuts");
    public static string GroupRegistry => L("Registry", "Registry");
    public static string GroupServicesTasks => L("Services and scheduled tasks", "Services and scheduled tasks");
    public static string LeftoverInstallFolder => L("Install folder", "Install folder");
    public static string LeftoverNamed => L("Has the program's name", "Has the program's name");
    public static string LeftoverVendor => L("Publisher folder or key (deleted only if empty)", "Publisher folder or key (deleted only if empty)");
    public static string LeftoverDotNetSettings => L("Settings of the program's .exe", "Settings of the program's .exe");
    public static string LeftoverShortcut => L("Shortcut to the program's folder", "Shortcut to the program's folder");
    public static string LeftoverStartMenu => L("Start menu folder with the program's name", "Start menu folder with the program's name");
    public static string LeftoverUninstallEntry => L("Uninstall entry", "Uninstall entry");
    public static string LeftoverMsi => L("Windows Installer registration", "Windows Installer registration");
    public static string LeftoverRun => L("Starts the program at sign-in", "Starts the program at sign-in");
    public static string LeftoverMuiCache => L("Program name remembered by Windows (MuiCache)", "Program name remembered by Windows (MuiCache)");
    public static string LeftoverCompat => L("Compatibility setting of the program", "Compatibility setting of the program");
    public static string LeftoverUsage => L("Usage record of the program (taskbar and Start)", "Usage record of the program (taskbar and Start)");
    public static string LeftoverAppPaths => L("App Paths entry of the program", "App Paths entry of the program");
    public static string LeftoverTrayIcon => L("Tray icon settings of the program", "Tray icon settings of the program");
    public static string LeftoverTracing => L("Network tracing settings created for the program's .exe", "Network tracing settings created for the program's .exe");
    public static string LeftoverService => L("Service that runs from the program's folder", "Service that runs from the program's folder");
    public static string LeftoverTask => L("Scheduled task that runs from the program's folder", "Scheduled task that runs from the program's folder");
    public static string LeftoverPackageData => L("App data folder", "App data folder");
    public static string LeftoverPackageSettings => L("App settings of your account", "App settings of your account");

    // ---------- Store apps ----------
    public static string StoreAppsNote => L("Packages installed for your account: Microsoft Store apps and the apps that come with Windows. Removing affects only your account; apps can be installed again from the Microsoft Store.", "Packages installed for your account: Microsoft Store apps and the apps that come with Windows. Removing affects only your account; apps can be installed again from the Microsoft Store.");
    public static string StoreServiceDisabled => L("Store apps can't be listed or removed while the AppX Deployment Service (AppXSvc) is disabled. Turn on Windows › System › App installs and licenses and restart.", "Store apps can't be listed or removed while the AppX Deployment Service (AppXSvc) is disabled. Turn on Windows › System › App installs and licenses and restart.");
    public static string KindApps => L("Apps", "Apps");
    public static string KindSystem => L("System apps", "System apps");
    public static string KindFrameworks => L("Frameworks", "Frameworks");
    public static string KindAll => L("All packages", "All packages");
    public static string RemoveApp => L("Remove", "Remove");
    public static string SearchStore => L("Search in Microsoft Store", "Search in Microsoft Store");
    public static string Removing2 => L("Removing…", "Removing…");
    public static string AppRemoved(string name) => L($"{name} was removed for your account.", $"{name} was removed for your account.");
    public static string AppRemovedAllUsers(string name) => L($"{name} was removed for every user and for new accounts.", $"{name} was removed for every user and for new accounts.");
    public static string RemoveForAllUsers => L("Every user and new accounts (system apps too)", "Every user and new accounts (system apps too)");
    public static string RemoveForAllUsersTip => L("Removes the app for every account and deprovisions it, so new accounts and feature updates don't bring it back. System apps can be removed this way too: removing the wrong one can break parts of Windows such as Start, Settings or sign-in. Needs the toolbox running as administrator.", "Removes the app for every account and deprovisions it, so new accounts and feature updates don't bring it back. System apps can be removed this way too: removing the wrong one can break parts of Windows such as Start, Settings or sign-in. Needs the toolbox running as administrator.");
    public static string AllUsersNeedsAdmin => L("Removing an app for every user needs the toolbox running as administrator (Settings › Restart as administrator).", "Removing an app for every user needs the toolbox running as administrator (Settings › Restart as administrator).");
    public static string AppStillThere(string name) => L($"Windows reported success, but {name} is still installed.", $"Windows reported success, but {name} is still installed.");
    public static string PackagesCount(int shown, int total) => shown == total ? $"{total} packages" : $"{shown} of {total} packages";

    // ---------- Windows optional features ----------
    public static string TabWindowsFeatures => L("Windows features", "Windows features");
    public static string ColState => L("State", "State");
    public static string LoadingFeatures => L("Reading Windows features (DISM)…", "Reading Windows features (DISM)…");
    public static string FeaturesNote => L("The same list as \"Turn Windows features on or off\", read with the Windows DISM tool. Turning a feature on also turns on the features it depends on; some download files from Windows Update and can take several minutes.", "The same list as \"Turn Windows features on or off\", read with the Windows DISM tool. Turning a feature on also turns on the features it depends on; some download files from Windows Update and can take several minutes.");
    public static string FeaturesNeedAdmin => L("Listing and changing Windows features needs administrator rights. Use Settings › Restart as administrator.", "Listing and changing Windows features needs administrator rights. Use Settings › Restart as administrator.");
    public static string TurnOn => L("Turn on", "Turn on");
    public static string TurnOff => L("Turn off", "Turn off");
    public static string ChangingFeature => L("Changing the feature (DISM)… this can take several minutes.", "Changing the feature (DISM)… this can take several minutes.");
    public static string FeatureChanged(string name, bool enabled, bool reboot) =>
        $"{name} turned {(enabled ? "on" : "off")} and verified." + (reboot ? " Restart Windows to finish." : "");
    public static string FeatureNotConfirmed(string name, string state) => L($"DISM finished, but {name} now reads as \"{state}\".", $"DISM finished, but {name} now reads as \"{state}\".");
    public static string FeatureDetail(string displayName, string description, string restart) => L($"{displayName}\n{description}\nRestart required: {restart}", $"{displayName}\n{description}\nRestart required: {restart}");
    public static string FeaturesCount(int shown, int total) => shown == total ? $"{total} features" : $"{shown} of {total} features";
    public static string DismFailed(int code, string output) =>
        $"DISM failed (exit code {code}). " + (output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("Error", StringComparison.Ordinal) || l.Length > 0) ?? "");
}
