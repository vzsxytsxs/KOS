namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public const string PageInstall = "Install", PageInstallSubtitle = "Download and install browsers, launchers, tools and peripheral software from the official sources.";
    public const string TabSetupApps = "Apps", TabSetupDownloads = "Downloads", TabSetupUpdates = "Updates", TabSetupStore = "Microsoft Store";
    public const string SetupInstall = "Install", SetupReinstall = "Reinstall", SetupDownload = "Download", SetupOpenStore = "Install",
        SetupInstallSelected = "Install selected", SetupClearSelection = "Clear selection", SetupRun = "Run", SetupRetry = "Retry",
        SetupRemove = "Remove", SetupClearFinished = "Clear finished";
    public const string SetupNotInstalled = "Not installed", SetupPortable = "Portable (no installer)", SetupStoreOnly = "Microsoft Store app (installs through Install › Microsoft Store)";
    public const string SetupChoose = "Install…", SetupSelect = "Select";
    public static string SetupChooseTitle(string name) => $"Install {name}";
    public static string SetupSelectedVariants(string list) => $"Selected: {list}";
    public static string SetupInstalled(string? version) => string.IsNullOrWhiteSpace(version) ? "Installed" : $"Installed · {version}";
    public static string SetupSelectedCount(int n) => n == 0 ? "" : n == 1 ? "1 selected" : $"{n} selected";
    public static string SetupActiveCount(int n) => n == 0 ? "" : n == 1 ? "1 in progress" : $"{n} in progress";
    public const string SetupNoDownloads = "Nothing downloaded yet. Pick apps in the Apps tab.";
    public static string SetupFolder(string folder, string portable) => $"Installers are downloaded to {folder} and deleted after installing; portable programs go to {portable}.";
    public static string SetupPortableDownloaded(string file) => $"Downloaded · {file}";
    public static string SetupAria2(string? path) => path is null
        ? @"Built-in downloader. To download with aria2 (8 connections), put aria2c.exe in C:\ProgramData\TheKOS\tools."
        : $"Downloading with aria2: {path}";

    // ---------- states of a download ----------
    public const string SetupQueued = "Waiting for a free download slot…", SetupResolving = "Finding the latest version…", SetupDownloading = "Downloading…",
        SetupVerifying = "Checking the signature…", SetupWaitingInstaller = "Waiting for the previous installer to close…", SetupInstalling = "Installer open…",
        SetupOpened = "Opened", SetupInstalledDone = "Installed. The installer was deleted.", SetupInstallerClosed = "Installer closed", SetupCancelled = "Cancelled",
        SetupInstallerCancelled = "The installer was cancelled at the administrator prompt.";
    public static string SetupInstallerExit(int code) => $"Installer closed with code {code}";
    public static string SetupFailed(string message) => $"Failed: {message}";
    public static string SetupSignedBy(string signer) => $"Signed by {signer}";
    public const string SetupUnsigned = "Not signed, or the signature doesn't match. It wasn't opened.";
    public const string SetupUnsignedByDeveloper = "Downloaded. The developer doesn't sign this installer, so it doesn't open by itself: click Run.";
    public static string SetupInstalledKept(string error) => $"Installed. The installer couldn't be deleted ({error}); Remove deletes it.";
    public static string SetupDeleteFailed(string list) => $"Couldn't delete (probably still in use):\n{list}";
    // ---------- Chocolatey ----------
    public const string ChocoInstalling = "Installing Chocolatey (first time only)…", ChocoNotStarted = "Chocolatey couldn't be started.",
        ChocoDoneNotDetected = "Chocolatey finished, but the program isn't in Programs and Features yet.";
    public static string ChocoInstallingPackage(string id) => $"Installing with Chocolatey ({id})…";
    public static string ChocoFailed(int code) => $"Chocolatey failed (exit code {code}). Details are in the log.";
    public static string ChocoUnsigned(string? signer) => signer is null
        ? "The Chocolatey installer isn't signed, so it wasn't run."
        : $"The Chocolatey installer is signed by {signer}, not by Chocolatey, so it wasn't run.";
    public static string ChocoNotInstalled(int? code) => $"Chocolatey isn't installed after its installer closed (code {code?.ToString() ?? "none"}).";
    // ---------- the download manifest (manifests/downloads.json): what is not pinned is not offered ----------
    public static string DownloadNotPinned(string name) => $"{name} isn't available: KOS has not pinned this download (the download manifest has no link, SHA-256 and publisher for it), so it can't be checked; a program whose installer has no signature to check can't be pinned at all. See docs/network.md.";
    public static string DownloadNotHttps(string name) => $"{name} isn't available: its link in the download manifest isn't https.";
    public static string DownloadMovingLink(string name) => $"{name} isn't available: its link in the download manifest moves (a branch, latest or nightly), so no fixed file can be pinned.";
    public static string DownloadBadHash(string name) => $"{name} isn't available: its SHA-256 in the download manifest isn't 64 hexadecimal digits.";
    public static string DownloadNotInManifest(string id) => $"{id} isn't in the download manifest, so it isn't downloaded.";
    public static string DownloadHashMismatch(string name, string expected, string actual) => $"{name}: the downloaded file does not match the SHA-256 KOS pinned (expected {expected}, got {actual}). It was deleted and nothing was run.";
    public static string DownloadSizeMismatch(string name, long expected, long actual) => $"{name}: the downloaded file is {actual:N0} bytes, not the {expected:N0} KOS pinned. It was deleted and nothing was run.";
    public static string DownloadWrongPublisher(string name, string expected, string? actual) => $"{name}: the file is signed by {actual ?? "nobody"}, not by {expected}. Nothing was run.";
    public const string SetupUnavailable = "Unavailable";
    // ---------- KOS updates (the signed release manifest) ----------
    public const string UpdateNotInstalledBySetup = "This KOS wasn't installed by KOS Setup, so there is no release to compare with.";
    public const string UpdateSourceNotHttps = "The update source isn't https.";
    public static string UpdateCouldNotRead(string why) => $"The KOS release couldn't be read: {why}";
    public static string UpdateExpired(string date) => $"its signed manifest expired on {date}: a newer one should be published, or this PC's date is wrong";
    public static string UpdateRejected(string why) => $"The KOS release was refused ({why}). Nothing was used from it.";
    public static string UpdateAvailable(string version, string installed) => $"KOS {version} is available (installed: {installed}).";
    public static string UpdateUpToDate(string installed) => $"KOS is up to date ({installed}).";
    public static string UpdateVersionChanged(string shown, string now) => $"The release changed from {shown} to {now} since it was shown: check again.";
    public const string UpdateAskTitle = "Check for KOS updates?";
    public const string UpdateAskText = "KOS can look for a newer release when you open the Toolbox. It downloads only a small signed manifest from github.com/vzsxytsxs/KOS (GitHub sees your address, as for any download); nothing is sent about your PC, and nothing is installed without your click. You can change this in Settings.";
    public const string UpdateTurnOn = "Turn on", UpdateNotNow = "Not now";
    public const string UpdateChecking = "Checking for a KOS update…", UpdateOpening = "Opening KOS Setup…",
        UpdateSetupOpened = "KOS Setup is open: finish the update there. KOS apps are closed by it.";
    public const string UpdateHomeTitle = "KOS update", UpdateWhatsNew = "What's new", UpdateInstallButton = "Update", UpdateCheckAgain = "Check again",
        UpdateNote = "Updating asks for administrator rights and opens KOS Setup, which shows what it will install and waits for you to click Install.",
        PrefUpdates = "Check for KOS updates", PrefUpdatesDetail = "Looks for a newer KOS release when the Toolbox opens, at most twice a day: only a small signed manifest is downloaded from github.com/vzsxytsxs/KOS. Nothing is installed without your click. Off until you turn it on.",
        UpdateCheckNow = "Check now";
    public const string ChocoCommunityPackages = "Installs through Chocolatey, whose community packages KOS cannot verify (no pinned hash and publisher), so it isn't offered. See docs/network.md.";
    public const string SetupVersionsUnavailable = "None of its versions can be downloaded: KOS has not pinned them yet. See docs/network.md.";
    public static string SetupProgress(long received, long? total, double speed, bool aria2) =>
        (total is > 0 ? $"{Size(received)} of {Size(total.Value)}" : Size(received)) + (speed > 0 ? $" · {Size((long)speed)}/s" : "") + (aria2 ? " · aria2" : "");
}
