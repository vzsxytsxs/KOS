namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageInstall => L("Install", "Install");
    public static string PageInstallSubtitle => L("Download and install browsers, launchers, tools and peripheral software from the official sources.", "Download and install browsers, launchers, tools and peripheral software from the official sources.");
    public static string TabSetupApps => L("Apps", "Apps");
    public static string TabSetupDownloads => L("Downloads", "Downloads");
    public static string TabSetupUpdates => L("Updates", "Updates");
    public static string TabSetupStore => L("Microsoft Store", "Microsoft Store");
    public static string SetupInstall => L("Install", "Install");
    public static string SetupReinstall => L("Reinstall", "Reinstall");
    public static string SetupDownload => L("Download", "Download");
    public static string SetupOpenStore => L("Install", "Install");
    public static string SetupInstallSelected => L("Install selected", "Install selected");
    public static string SetupClearSelection => L("Clear selection", "Clear selection");
    public static string SetupRun => L("Run", "Run");
    public static string SetupRetry => L("Retry", "Retry");
    public static string SetupRemove => L("Remove", "Remove");
    public static string SetupClearFinished => L("Clear finished", "Clear finished");
    public static string SetupNotInstalled => L("Not installed", "Not installed");
    public static string SetupPortable => L("Portable (no installer)", "Portable (no installer)");
    public static string SetupStoreOnly => L("Microsoft Store app (installs through Install › Microsoft Store)", "Microsoft Store app (installs through Install › Microsoft Store)");
    public static string SetupChoose => L("Install…", "Install…");
    public static string SetupSelect => L("Select", "Select");
    public static string SetupChooseTitle(string name) => L($"Install {name}", $"Install {name}");
    public static string SetupSelectedVariants(string list) => L($"Selected: {list}", $"Selected: {list}");
    public static string SetupInstalled(string? version) => string.IsNullOrWhiteSpace(version) ? "Installed" : $"Installed · {version}";
    public static string SetupSelectedCount(int n) => n == 0 ? "" : n == 1 ? "1 selected" : $"{n} selected";
    public static string SetupActiveCount(int n) => n == 0 ? "" : n == 1 ? "1 in progress" : $"{n} in progress";
    public static string SetupNoDownloads => L("Nothing downloaded yet. Pick apps in the Apps tab.", "Nothing downloaded yet. Pick apps in the Apps tab.");
    public static string SetupFolder(string folder, string portable) => L($"Installers are downloaded to {folder} and deleted after installing; portable programs go to {portable}.", $"Installers are downloaded to {folder} and deleted after installing; portable programs go to {portable}.");
    public static string SetupPortableDownloaded(string file) => L($"Downloaded · {file}", $"Downloaded · {file}");
    public static string SetupAria2(string? path) => path is null
        ? @"Built-in downloader. To download with aria2 (8 connections), put aria2c.exe in C:\ProgramData\TheKOS\tools."
        : $"Downloading with aria2: {path}";

    // ---------- states of a download ----------
    public static string SetupQueued => L("Waiting for a free download slot…", "Waiting for a free download slot…");
    public static string SetupResolving => L("Finding the latest version…", "Finding the latest version…");
    public static string SetupDownloading => L("Downloading…", "Downloading…");
    public static string SetupVerifying => L("Checking the signature…", "Checking the signature…");
    public static string SetupWaitingInstaller => L("Waiting for the previous installer to close…", "Waiting for the previous installer to close…");
    public static string SetupInstalling => L("Installer open…", "Installer open…");
    public static string SetupOpened => L("Opened", "Opened");
    public static string SetupInstalledDone => L("Installed. The installer was deleted.", "Installed. The installer was deleted.");
    public static string SetupInstallerClosed => L("Installer closed", "Installer closed");
    public static string SetupCancelled => L("Cancelled", "Cancelled");
    public static string SetupInstallerCancelled => L("The installer was cancelled at the administrator prompt.", "The installer was cancelled at the administrator prompt.");
    public static string SetupInstallerExit(int code) => L($"Installer closed with code {code}", $"Installer closed with code {code}");
    public static string SetupFailed(string message) => L($"Failed: {message}", $"Failed: {message}");
    public static string SetupSignedBy(string signer) => L($"Signed by {signer}", $"Signed by {signer}");
    public static string SetupUnsigned => L("Not signed, or the signature doesn't match. It wasn't opened.", "Not signed, or the signature doesn't match. It wasn't opened.");
    public static string SetupUnsignedByDeveloper => L("Downloaded. The developer doesn't sign this installer, so it doesn't open by itself: click Run.", "Downloaded. The developer doesn't sign this installer, so it doesn't open by itself: click Run.");
    public static string SetupInstalledKept(string error) => L($"Installed. The installer couldn't be deleted ({error}); Remove deletes it.", $"Installed. The installer couldn't be deleted ({error}); Remove deletes it.");
    public static string SetupDeleteFailed(string list) => L($"Couldn't delete (probably still in use):\n{list}", $"Couldn't delete (probably still in use):\n{list}");
    // ---------- Chocolatey ----------
    public static string ChocoInstalling => L("Installing Chocolatey (first time only)…", "Installing Chocolatey (first time only)…");
    public static string ChocoNotStarted => L("Chocolatey couldn't be started.", "Chocolatey couldn't be started.");
    public static string ChocoDoneNotDetected => L("Chocolatey finished, but the program isn't in Programs and Features yet.", "Chocolatey finished, but the program isn't in Programs and Features yet.");
    public static string ChocoInstallingPackage(string id) => L($"Installing with Chocolatey ({id})…", $"Installing with Chocolatey ({id})…");
    public static string ChocoFailed(int code) => L($"Chocolatey failed (exit code {code}). Details are in the log.", $"Chocolatey failed (exit code {code}). Details are in the log.");
    public static string ChocoUnsigned(string? signer) => signer is null
        ? "The Chocolatey installer isn't signed, so it wasn't run."
        : $"The Chocolatey installer is signed by {signer}, not by Chocolatey, so it wasn't run.";
    public static string ChocoNotInstalled(int? code) => L($"Chocolatey isn't installed after its installer closed (code {code?.ToString() ?? "none"}).", $"Chocolatey isn't installed after its installer closed (code {code?.ToString() ?? "none"}).");
    // ---------- the download manifest (manifests/downloads.json): what is not pinned is not offered ----------
    public static string DownloadNotPinned(string name) => L($"{name} isn't available: KOS has not pinned this download (the download manifest has no link, SHA-256 and publisher for it), so it can't be checked; a program whose installer has no signature to check can't be pinned at all. See docs/network.md.", $"{name} isn't available: KOS has not pinned this download (the download manifest has no link, SHA-256 and publisher for it), so it can't be checked; a program whose installer has no signature to check can't be pinned at all. See docs/network.md.");
    public static string DownloadNotHttps(string name) => L($"{name} isn't available: its link in the download manifest isn't https.", $"{name} isn't available: its link in the download manifest isn't https.");
    public static string DownloadMovingLink(string name) => L($"{name} isn't available: its link in the download manifest moves (a branch, latest or nightly), so no fixed file can be pinned.", $"{name} isn't available: its link in the download manifest moves (a branch, latest or nightly), so no fixed file can be pinned.");
    public static string DownloadBadHash(string name) => L($"{name} isn't available: its SHA-256 in the download manifest isn't 64 hexadecimal digits.", $"{name} isn't available: its SHA-256 in the download manifest isn't 64 hexadecimal digits.");
    public static string DownloadNotInManifest(string id) => L($"{id} isn't in the download manifest, so it isn't downloaded.", $"{id} isn't in the download manifest, so it isn't downloaded.");
    public static string DownloadHashMismatch(string name, string expected, string actual) => L($"{name}: the downloaded file does not match the SHA-256 KOS pinned (expected {expected}, got {actual}). It was deleted and nothing was run.", $"{name}: the downloaded file does not match the SHA-256 KOS pinned (expected {expected}, got {actual}). It was deleted and nothing was run.");
    public static string DownloadSizeMismatch(string name, long expected, long actual) => L($"{name}: the downloaded file is {actual:N0} bytes, not the {expected:N0} KOS pinned. It was deleted and nothing was run.", $"{name}: the downloaded file is {actual:N0} bytes, not the {expected:N0} KOS pinned. It was deleted and nothing was run.");
    public static string DownloadWrongPublisher(string name, string expected, string? actual) => L($"{name}: the file is signed by {actual ?? "nobody"}, not by {expected}. Nothing was run.", $"{name}: the file is signed by {actual ?? "nobody"}, not by {expected}. Nothing was run.");
    public static string SetupUnavailable => L("Unavailable", "Unavailable");
    // ---------- KOS updates (the signed release manifest) ----------
    public static string UpdateNotInstalledBySetup => L("This KOS wasn't installed by KOS Setup, so there is no release to compare with.", "This KOS wasn't installed by KOS Setup, so there is no release to compare with.");
    public static string UpdateSourceNotHttps => L("The update source isn't https.", "The update source isn't https.");
    public static string UpdateCouldNotRead(string why) => L($"The KOS release couldn't be read: {why}", $"The KOS release couldn't be read: {why}");
    public static string UpdateExpired(string date) => L($"its signed manifest expired on {date}: a newer one should be published, or this PC's date is wrong", $"its signed manifest expired on {date}: a newer one should be published, or this PC's date is wrong");
    public static string UpdateRejected(string why) => L($"The KOS release was refused ({why}). Nothing was used from it.", $"The KOS release was refused ({why}). Nothing was used from it.");
    public static string UpdateAvailable(string version, string installed) => L($"KOS {version} is available (installed: {installed}).", $"KOS {version} is available (installed: {installed}).");
    public static string UpdateUpToDate(string installed) => L($"KOS is up to date ({installed}).", $"KOS is up to date ({installed}).");
    public static string UpdateVersionChanged(string shown, string now) => L($"The release changed from {shown} to {now} since it was shown: check again.", $"The release changed from {shown} to {now} since it was shown: check again.");
    public static string UpdateAskTitle => L("Check for KOS updates?", "Check for KOS updates?");
    public static string UpdateAskText => L("KOS can look for a newer release when you open the Toolbox. It downloads only a small signed manifest from github.com/vzsxytsxs/KOS (GitHub sees your address, as for any download); nothing is sent about your PC, and nothing is installed without your click. You can change this in Settings.", "KOS can look for a newer release when you open the Toolbox. It downloads only a small signed manifest from github.com/vzsxytsxs/KOS (GitHub sees your address, as for any download); nothing is sent about your PC, and nothing is installed without your click. You can change this in Settings.");
    public static string UpdateTurnOn => L("Turn on", "Turn on");
    public static string UpdateNotNow => L("Not now", "Not now");
    public static string UpdateChecking => L("Checking for a KOS update…", "Checking for a KOS update…");
    public static string UpdateOpening => L("Opening KOS Setup…", "Opening KOS Setup…");
    public static string UpdateSetupOpened => L("KOS Setup is open: finish the update there. KOS apps are closed by it.", "KOS Setup is open: finish the update there. KOS apps are closed by it.");
    public static string UpdateHomeTitle => L("KOS update", "KOS update");
    public static string UpdateWhatsNew => L("What's new", "What's new");
    public static string UpdateInstallButton => L("Update", "Update");
    public static string UpdateCheckAgain => L("Check again", "Check again");
    public static string UpdateNote => L("Updating asks for administrator rights and opens KOS Setup, which shows what it will install and waits for you to click Install.", "Updating asks for administrator rights and opens KOS Setup, which shows what it will install and waits for you to click Install.");
    public static string PrefUpdates => L("Check for KOS updates", "Check for KOS updates");
    public static string PrefUpdatesDetail => L("Looks for a newer KOS release when the Toolbox opens, at most twice a day: only a small signed manifest is downloaded from github.com/vzsxytsxs/KOS. Nothing is installed without your click. Off until you turn it on.", "Looks for a newer KOS release when the Toolbox opens, at most twice a day: only a small signed manifest is downloaded from github.com/vzsxytsxs/KOS. Nothing is installed without your click. Off until you turn it on.");
    public static string UpdateCheckNow => L("Check now", "Check now");
    public static string ChocoCommunityPackages => L("Installs through Chocolatey, whose community packages KOS cannot verify (no pinned hash and publisher), so it isn't offered. See docs/network.md.", "Installs through Chocolatey, whose community packages KOS cannot verify (no pinned hash and publisher), so it isn't offered. See docs/network.md.");
    public static string SetupVersionsUnavailable => L("None of its versions can be downloaded: KOS has not pinned them yet. See docs/network.md.", "None of its versions can be downloaded: KOS has not pinned them yet. See docs/network.md.");
    public static string SetupProgress(long received, long? total, double speed, bool aria2) =>
        (total is > 0 ? $"{Size(received)} of {Size(total.Value)}" : Size(received)) + (speed > 0 ? $" · {Size((long)speed)}/s" : "") + (aria2 ? " · aria2" : "");
}
