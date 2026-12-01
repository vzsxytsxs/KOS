namespace KosToolbox.Core.Text;

// KOS Builder (builder\): the app that builds the KOS ISO by running the image engine (image\building).
public static partial class Txt
{
    public const string AppBuilder = "KOS Builder",
        PageBuilder = "Builder",
        PageBuilderSubtitle = "Builds the KOS ISO from a Windows ISO folder: checks first, then the build.";

    // Paths
    public const string BuilderIsoDir = "Base ISO folder", BuilderIsoDirTip = "The folder with the extracted Windows ISO (sources\\install.wim, sources\\boot.wim).",
        BuilderMountDir = "Mount folder", BuilderMountDirTip = "Where install.wim is mounted while the build runs (about 25 GB).",
        BuilderOutIso = "ISO to create", BuilderOutIsoTip = "The KOS ISO the build writes.";

    // Preflight
    public const string BuilderPreflight = "Checks", BuilderRunPreflight = "Check", BuilderRunPreflightTip = "Reads the PC and the base folder; changes nothing.",
        BuilderPreflightRunning = "Checking…", BuilderCheckAgain = "These checks were for before the build: check again before another one.", BuilderPreflightOk = "Everything a build needs is here.",
        BuilderPreflightFailed = "A build can't start until the failed checks are fixed.",
        BuilderPreflightTimedOut = "The checks did not finish in 10 minutes.",
        BuilderNoEngine = "The image engine (image\\building with build.ps1 and preflight.ps1) was not found next to KOS Builder.",
        BuilderCheckAdmin = "Administrator", BuilderCheckDism = "DISM", BuilderCheckOscdimg = "oscdimg (Windows ADK)",
        BuilderCheckBase = "Base ISO folder", BuilderCheckMount = "Mount folder free", BuilderCheckBoot2023 = "2023 boot files in boot.wim", BuilderCheckImage = "Windows image",
        BuilderCheckWindows = "Verified Windows build", BuilderCheckPreflight = "Checks", BuilderCheckPaths = "Folders";

    public static string BuilderPathEmpty(string label) => $"{label} is empty.";
    public static string BuilderPathInvalid(string label, string value) => $"{label} must be a full path without \" * ? or control characters: {value}";
    public static string BuilderPathNotIso(string value) => $"The ISO to create must end in .iso: {value}";

    // Build
    public const string BuilderBuild = "Build", BuilderStartTest = "Build", BuilderStartTestTip = "Mounts install.wim, runs every step and the chosen extras, and writes the ISO.",
        BuilderResume = "Resume", BuilderResumeTip = "Goes on with the build that stopped, from the stage that didn't finish.",
        BuilderBuildIdle = "Run the checks first: the build starts only when none failed.",
        BuilderBuildRunning = "Building…", BuilderBuildDone = "The ISO is written.",
        BuilderBuildTimedOut = "KOS Builder: the build did not finish in 8 hours and was stopped.";

    // Build options (item 4)
    public const string BuilderOptions = "Options", BuilderOptionProfile = "Security profile", BuilderOptionAntiCheat = "Anticheat compatibility",
        BuilderProfileAsk = "Ask at the first sign-in", BuilderProfileBasic = "Basic", BuilderProfileAdvanced = "Advanced",
        BuilderAntiCheatDefault = "The profile's default", BuilderAntiCheatOn = "On", BuilderAntiCheatOff = "Off",
        BuilderOptionProfileTip = "Written into the image: the first sign-in uses it instead of asking. Basic keeps UAC and the firewall on; Advanced turns them off (docs/security-profiles.md).",
        BuilderOptionAntiCheatTip = "Written into the image (AntiCheatCompat): on skips what anticheats block; the default follows the profile (Basic on, Advanced off).",
        BuilderOptionDefender = "Defender and SmartScreen in the image", BuilderOptionUtilman = "Utilman at the sign-in screen",
        BuilderDefenderRemoved = "Removed (KOS's default, irreversible)", BuilderDefenderDisabled = "Installed and off",
        BuilderUtilmanOff = "Normal (Ease of access)", BuilderUtilmanOn = "cmd (High risk)",
        BuilderOptionDefenderTip = "Removed: deleted from the image, cannot be turned back on (the Toolbox control says so). Installed and off: kept and turned off at the first sign-in, " +
            "but a fresh install has Tamper Protection on, so Defender stays on until you turn Tamper Protection off in Windows Security (then KOS turns Defender off at the next sign-in).",
        BuilderOptionUtilmanTip = "cmd replaces the accessibility button at the sign-in screen: whoever sits at the PC gets a SYSTEM prompt without signing in. The Toolbox can turn it back.",
        BuilderExtras = "Extras", BuilderExtraEsd = "install.esd instead of install.wim: a much smaller ISO (about an hour more; DISM can't mount install.esd to edit it again).",
        BuilderUtilmanRisk = "Utilman at the sign-in screen becomes cmd: anyone who can reach this PC's sign-in screen gets a SYSTEM command prompt without a password, " +
            "until it is turned back in the Toolbox.",
        BuilderBuildAnyway = "Build anyway", BuilderNotConfirmed = "Not started: the High-risk option wasn't confirmed.";

    public static string BuilderBuildFailed(int code) => $"The build stopped (exit code {code}). Its log is below; fix the cause and resume it.";
    public static string BuilderBuildCouldNotStart(string why) => $"The build could not start: {why}";

    // A base folder from an ISO file
    public const string BuilderFromIso = "Windows ISO", BuilderIsoFile = "ISO file", BuilderIsoFileTip = "An official Windows 11 ISO (x64, Pro edition inside).",
        BuilderBaseDestination = "New base folder", BuilderBaseDestinationTip = "A folder that doesn't exist yet: KOS Builder creates it admin-only, and an existing base is never overwritten.",
        BuilderPrepare = "Extract", BuilderPrepareTip = "Copies the ISO into the new folder and computes its SHA-256; nothing else is changed.",
        BuilderPreparing = "Extracting…", BuilderPrepareTimedOut = "Extracting the ISO did not finish in an hour.",
        BuilderPresetGap = "A base made straight from Microsoft's ISO hasn't been through the image preset step yet (docs/building.md): " +
            "until KOS Builder does that step itself, a build from it is not the same image as KOS's.";
    public static string BuilderNotAnIso(string path) => $"Not an .iso file: {path}";
    public static string BuilderBaseExists(string path) => $"{path} already exists: choose a new folder (KOS Builder creates it admin-only; a base that builds changed is never overwritten).";
    public static string BuilderPrepared(string sha256, int files) =>
        $"Extracted {files} files. SHA-256 {sha256}: compare it with the one the download page lists for this file.";

    // Windows media from Microsoft's catalogs (decision 0010)
    public const string BuilderFromMicrosoft = "Download from Microsoft",
        BuilderFromMicrosoftTip = "Microsoft's own catalog (the one the Media Creation Tool reads): the Pro ESD for the language, checked against its SHA-256, made into a base folder with DISM.",
        BuilderReleaseLatest = "Latest (Windows Update catalog)", BuilderRelease25H2 = "25H2 (Download Center catalog)",
        BuilderLanguage = "Language", BuilderDownload = "Download", BuilderMediaReading = "Reading Microsoft's catalog…",
        BuilderMediaConverting = "Making the base folder with DISM…",
        BuilderMediaNoCatalog = "Microsoft's answer has no products catalog.", BuilderMediaNoHash = "Microsoft's catalog link has no SHA-256.",
        BuilderMediaTooBig = "Microsoft's catalog answer is larger than expected; nothing was used.",
        BuilderMediaNotFound = "The catalog lists no Pro x64 ESD with a SHA-256 for this language.",
        BuilderMedia25H2Changed = "Microsoft's 25H2 catalog isn't the file KOS Builder pinned (Microsoft changed it, or the answer came from elsewhere): nothing was used.";
    public const string BuilderResultNoHash = "the result has no SHA-256", BuilderResultNoFolder = "the result names no folder";
    public static string BuilderMediaWrongSize(string file) => $"{file} isn't the size in Microsoft's catalog; it was deleted.";
    public static string BuilderMediaDownloadingEsd(long received, long total) => $"Downloading Windows: {received / 1073741824.0:0.0} of {total / 1073741824.0:0.0} GB";
    public static string BuilderMediaBadHost(string host) => $"A link points to {host}, not to Microsoft's download servers; nothing was downloaded from it.";
    public static string BuilderMediaHashMismatch(string file) => $"{file} doesn't match the SHA-256 in Microsoft's catalog; it was deleted.";
    public static string BuilderMediaNotSigned(string file) => $"{file} isn't signed by Microsoft; it wasn't used.";
    public static string BuilderMediaFound(string file, string? build, long size) => $"{file} (build {build ?? "?"}, {size / 1073741824.0:0.0} GB)";
    public static string BuilderMediaDone(string build, string folder) => $"Build {build} is ready in {folder}.";

    // Gates (decision 10): Pro only; en-US or pt-BR; a build or language outside the list asks for its build number typed.
    public const string BuilderCheckEdition = "Edition", BuilderCheckLanguage = "Language", BuilderEditionPro = "Windows 11 Pro.",
        BuilderConfirmTip = "Type the build number exactly as shown to build it anyway.";
    public static string BuilderEditionNotPro(string edition) => $"{edition}: KOS is built from the Pro edition only.";
    public static string BuilderLanguageNotSupported(string languages) =>
        $"{languages}: KOS is built and tested in en-US and pt-BR. Building it asks for a typed confirmation.";
    public static string BuilderConfirmBuild(string build) => $"Not verified: type {build} to build it anyway.";
    public static string BuilderConfirmLanguage(string build) => $"Not in en-US or pt-BR: type {build} to build it anyway.";

    public static string BuilderCheckSpace(string drive) => $"Free space on {drive}";
    public static string BuilderPreflightNoResult(int exitCode, string output) => $"The checks wrote no result (exit code {exitCode}). {output}".Trim();
    public static string BuilderPreflightUnreadable(string why) => $"The checks' result could not be read: {why}";
    public static string BuilderWindowsVerified(string build, string name, string date) => $"{build}: {name}, verified {date}.";
    public static string BuilderWindowsNotVerified(string build) =>
        $"{build} is not a build KOS was verified on: building it asks for a typed confirmation.";
}
