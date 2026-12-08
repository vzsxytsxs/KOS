namespace KosToolbox.Core.Text;

// KOS Builder (builder\): the app that builds the KOS ISO by running the image engine (image\building).
public static partial class Txt
{
    public static string AppBuilder => L("KOS Builder", "KOS Builder");
    public static string PageBuilder => L("Builder", "Builder");
    public static string PageBuilderSubtitle => L("Builds the KOS ISO from a Windows ISO folder: checks first, then the build.", "Builds the KOS ISO from a Windows ISO folder: checks first, then the build.");

    // Paths
    public static string BuilderIsoDir => L("Base ISO folder", "Base ISO folder");
    public static string BuilderIsoDirTip => L("The folder with the extracted Windows ISO (sources\\install.wim, sources\\boot.wim).", "The folder with the extracted Windows ISO (sources\\install.wim, sources\\boot.wim).");
    public static string BuilderMountDir => L("Mount folder", "Mount folder");
    public static string BuilderMountDirTip => L("Where install.wim is mounted while the build runs (about 25 GB).", "Where install.wim is mounted while the build runs (about 25 GB).");
    public static string BuilderOutIso => L("ISO to create", "ISO to create");
    public static string BuilderOutIsoTip => L("The KOS ISO the build writes.", "The KOS ISO the build writes.");

    // Preflight
    public static string BuilderPreflight => L("Checks", "Checks");
    public static string BuilderRunPreflight => L("Check", "Check");
    public static string BuilderRunPreflightTip => L("Reads the PC and the base folder; changes nothing.", "Reads the PC and the base folder; changes nothing.");
    public static string BuilderPreflightRunning => L("Checking…", "Checking…");
    public static string BuilderCheckAgain => L("These checks were for before the build: check again before another one.", "These checks were for before the build: check again before another one.");
    public static string BuilderPreflightOk => L("Everything a build needs is here.", "Everything a build needs is here.");
    public static string BuilderPreflightFailed => L("A build can't start until the failed checks are fixed.", "A build can't start until the failed checks are fixed.");
    public static string BuilderPreflightTimedOut => L("The checks did not finish in 10 minutes.", "The checks did not finish in 10 minutes.");
    public static string BuilderNoEngine => L("The image engine (image\\building with build.ps1 and preflight.ps1) was not found. KOS Builder builds from a KOS checkout: run the KosBuilder.exe published in its builder folder.", "The image engine (image\\building with build.ps1 and preflight.ps1) was not found. KOS Builder builds from a KOS checkout: run the KosBuilder.exe published in its builder folder.");
    public static string BuilderCheckAdmin => L("Administrator", "Administrator");
    public static string BuilderCheckDism => L("DISM", "DISM");
    public static string BuilderCheckOscdimg => L("oscdimg (Windows ADK)", "oscdimg (Windows ADK)");
    public static string BuilderCheckBase => L("Base ISO folder", "Base ISO folder");
    public static string BuilderCheckMount => L("Mount folder free", "Mount folder free");
    public static string BuilderCheckBoot2023 => L("2023 boot files in boot.wim", "2023 boot files in boot.wim");
    public static string BuilderCheckImage => L("Windows image", "Windows image");
    public static string BuilderCheckWindows => L("Verified Windows build", "Verified Windows build");
    public static string BuilderCheckPreflight => L("Checks", "Checks");
    public static string BuilderCheckPaths => L("Folders", "Folders");
    public static string BuilderCheckApps => L("KOS apps published", "KOS apps published");

    public static string BuilderPathEmpty(string label) => L($"{label} is empty.", $"{label} is empty.");
    public static string BuilderPathInvalid(string label, string value) => L($"{label} must be a full path without \" * ? or control characters: {value}", $"{label} must be a full path without \" * ? or control characters: {value}");
    public static string BuilderPathNotIso(string value) => L($"The ISO to create must end in .iso: {value}", $"The ISO to create must end in .iso: {value}");

    // Build
    public static string BuilderBuild => L("Build", "Build");
    public static string BuilderStartTest => L("Build", "Build");
    public static string BuilderStartTestTip => L("Mounts install.wim, runs every step and the chosen extras, and writes the ISO.", "Mounts install.wim, runs every step and the chosen extras, and writes the ISO.");
    public static string BuilderResume => L("Resume", "Resume");
    public static string BuilderResumeTip => L("Goes on with the build that stopped, from the stage that didn't finish.", "Goes on with the build that stopped, from the stage that didn't finish.");
    public static string BuilderBuildIdle => L("Run the checks first: the build starts only when none failed.", "Run the checks first: the build starts only when none failed.");
    public static string BuilderBuildRunning => L("Building…", "Building…");
    public static string BuilderBuildDone => L("The ISO is written.", "The ISO is written.");
    public static string BuilderBuildTimedOut => L("KOS Builder: the build did not finish in 8 hours and was stopped.", "KOS Builder: the build did not finish in 8 hours and was stopped.");

    // Build options (item 4)
    public static string BuilderOptions => L("Options", "Options");
    public static string BuilderOptionProfile => L("Security profile", "Security profile");
    public static string BuilderOptionAntiCheat => L("Anticheat compatibility", "Anticheat compatibility");
    public static string BuilderProfileAsk => L("Ask at the first sign-in", "Ask at the first sign-in");
    public static string BuilderProfileBasic => L("Basic", "Basic");
    public static string BuilderProfileAdvanced => L("Advanced", "Advanced");
    public static string BuilderAntiCheatDefault => L("The profile's default", "The profile's default");
    public static string BuilderAntiCheatOn => L("On", "On");
    public static string BuilderAntiCheatOff => L("Off", "Off");
    public static string BuilderOptionProfileTip => L("Written into the image: the first sign-in uses it instead of asking. Basic keeps UAC and the firewall on; Advanced turns them off (docs/security-profiles.md).", "Written into the image: the first sign-in uses it instead of asking. Basic keeps UAC and the firewall on; Advanced turns them off (docs/security-profiles.md).");
    public static string BuilderOptionAntiCheatTip => L("Written into the image (AntiCheatCompat): on skips what anticheats block; the default follows the profile (Basic on, Advanced off).", "Written into the image (AntiCheatCompat): on skips what anticheats block; the default follows the profile (Basic on, Advanced off).");
    public static string BuilderOptionUtilman => L("Utilman at the sign-in screen", "Utilman at the sign-in screen");
    public static string BuilderUtilmanOff => L("Normal (Ease of access)", "Normal (Ease of access)");
    public static string BuilderUtilmanOn => L("cmd (High risk)", "cmd (High risk)");
    public static string BuilderOptionUtilmanTip => L("cmd replaces the accessibility button at the sign-in screen: whoever sits at the PC gets a SYSTEM prompt without signing in. The Toolbox can turn it back.", "cmd replaces the accessibility button at the sign-in screen: whoever sits at the PC gets a SYSTEM prompt without signing in. The Toolbox can turn it back.");
    public static string BuilderExtras => L("Extras", "Extras");
    public static string BuilderExtraEsd => L("install.esd instead of install.wim: a much smaller ISO (about an hour more; DISM can't mount install.esd to edit it again).", "install.esd instead of install.wim: a much smaller ISO (about an hour more; DISM can't mount install.esd to edit it again).");
    public static string BuilderUtilmanRisk => L("Utilman at the sign-in screen becomes cmd: anyone who can reach this PC's sign-in screen gets a SYSTEM command prompt without a password, " +
        "until it is turned back in the Toolbox.", "Utilman at the sign-in screen becomes cmd: anyone who can reach this PC's sign-in screen gets a SYSTEM command prompt without a password, " +
        "until it is turned back in the Toolbox.");
    public static string BuilderBuildAnyway => L("Build anyway", "Build anyway");
    public static string BuilderNotConfirmed => L("Not started: the High-risk option wasn't confirmed.", "Not started: the High-risk option wasn't confirmed.");

    public static string BuilderBuildFailed(int code) => L($"The build stopped (exit code {code}). Its log is below; fix the cause and resume it.", $"The build stopped (exit code {code}). Its log is below; fix the cause and resume it.");
    public static string BuilderBuildCouldNotStart(string why) => L($"The build could not start: {why}", $"The build could not start: {why}");

    // A base folder from an ISO file
    public static string BuilderFromIso => L("Windows ISO", "Windows ISO");
    public static string BuilderIsoFile => L("ISO file", "ISO file");
    public static string BuilderIsoFileTip => L("An official Windows 11 ISO (x64, Pro edition inside).", "An official Windows 11 ISO (x64, Pro edition inside).");
    public static string BuilderBaseDestination => L("New base folder", "New base folder");
    public static string BuilderBaseDestinationTip => L("A folder that doesn't exist yet: KOS Builder creates it admin-only, and an existing base is never overwritten.", "A folder that doesn't exist yet: KOS Builder creates it admin-only, and an existing base is never overwritten.");
    public static string BuilderPrepare => L("Extract", "Extract");
    public static string BuilderPrepareTip => L("Copies the ISO into the new folder and computes its SHA-256; nothing else is changed.", "Copies the ISO into the new folder and computes its SHA-256; nothing else is changed.");
    public static string BuilderPreparing => L("Extracting…", "Extracting…");
    public static string BuilderPrepareTimedOut => L("Extracting the ISO did not finish in an hour.", "Extracting the ISO did not finish in an hour.");
    public static string BuilderPresetGap => L("A base made straight from Microsoft's ISO hasn't been through the image preset step yet (docs/building.md): " +
        "until KOS Builder does that step itself, a build from it is not the same image as KOS's.", "A base made straight from Microsoft's ISO hasn't been through the image preset step yet (docs/building.md): " +
        "until KOS Builder does that step itself, a build from it is not the same image as KOS's.");
    public static string BuilderNotAnIso(string path) => L($"Not an .iso file: {path}", $"Not an .iso file: {path}");
    public static string BuilderBaseExists(string path) => L($"{path} already exists: choose a new folder (KOS Builder creates it admin-only; a base that builds changed is never overwritten).", $"{path} already exists: choose a new folder (KOS Builder creates it admin-only; a base that builds changed is never overwritten).");
    public static string BuilderPrepared(string sha256, int files) => L($"Extracted {files} files. SHA-256 {sha256}: compare it with the one the download page lists for this file.", $"Extracted {files} files. SHA-256 {sha256}: compare it with the one the download page lists for this file.");

    // Windows media from Microsoft's catalogs (decision 0010)
    public static string BuilderFromMicrosoft => L("Download from Microsoft", "Download from Microsoft");
    public static string BuilderFromMicrosoftTip => L("Microsoft's own catalog (the one the Media Creation Tool reads): the Pro ESD for the language, checked against its SHA-256, made into a base folder with DISM.", "Microsoft's own catalog (the one the Media Creation Tool reads): the Pro ESD for the language, checked against its SHA-256, made into a base folder with DISM.");
    public static string BuilderReleaseLatest => L("Latest (Windows Update catalog)", "Latest (Windows Update catalog)");
    public static string BuilderRelease25H2 => L("25H2 (Download Center catalog)", "25H2 (Download Center catalog)");
    public static string BuilderLanguage => L("Language", "Language");
    public static string BuilderDownload => L("Download", "Download");
    public static string BuilderMediaReading => L("Reading Microsoft's catalog…", "Reading Microsoft's catalog…");
    public static string BuilderMediaConverting => L("Making the base folder with DISM…", "Making the base folder with DISM…");
    public static string BuilderMediaNoCatalog => L("Microsoft's answer has no products catalog.", "Microsoft's answer has no products catalog.");
    public static string BuilderMediaNoHash => L("Microsoft's catalog link has no SHA-256.", "Microsoft's catalog link has no SHA-256.");
    public static string BuilderMediaTooBig => L("Microsoft's catalog answer is larger than expected; nothing was used.", "Microsoft's catalog answer is larger than expected; nothing was used.");
    public static string BuilderMediaNotFound => L("The catalog lists no Pro x64 ESD with a SHA-256 for this language.", "The catalog lists no Pro x64 ESD with a SHA-256 for this language.");
    public static string BuilderMedia25H2Changed => L("Microsoft's 25H2 catalog isn't the file KOS Builder pinned (Microsoft changed it, or the answer came from elsewhere): nothing was used.", "Microsoft's 25H2 catalog isn't the file KOS Builder pinned (Microsoft changed it, or the answer came from elsewhere): nothing was used.");
    public static string BuilderResultNoHash => L("the result has no SHA-256", "the result has no SHA-256");
    public static string BuilderResultNoFolder => L("the result names no folder", "the result names no folder");
    public static string BuilderMediaWrongSize(string file) => L($"{file} isn't the size in Microsoft's catalog; it was deleted.", $"{file} isn't the size in Microsoft's catalog; it was deleted.");
    public static string BuilderMediaDownloadingEsd(long received, long total) => L($"Downloading Windows: {received / 1073741824.0:0.0} of {total / 1073741824.0:0.0} GB", $"Downloading Windows: {received / 1073741824.0:0.0} of {total / 1073741824.0:0.0} GB");
    public static string BuilderMediaBadHost(string host) => L($"A link points to {host}, not to Microsoft's download servers; nothing was downloaded from it.", $"A link points to {host}, not to Microsoft's download servers; nothing was downloaded from it.");
    public static string BuilderMediaHashMismatch(string file) => L($"{file} doesn't match the SHA-256 in Microsoft's catalog; it was deleted.", $"{file} doesn't match the SHA-256 in Microsoft's catalog; it was deleted.");
    public static string BuilderMediaNotSigned(string file) => L($"{file} isn't signed by Microsoft; it wasn't used.", $"{file} isn't signed by Microsoft; it wasn't used.");
    public static string BuilderMediaFound(string file, string? build, long size) => L($"{file} (build {build ?? "?"}, {size / 1073741824.0:0.0} GB)", $"{file} (build {build ?? "?"}, {size / 1073741824.0:0.0} GB)");
    public static string BuilderMediaDone(string build, string folder) => L($"Build {build} is ready in {folder}.", $"Build {build} is ready in {folder}.");

    // Gates (decision 10): Pro only; en-US or pt-BR; a build or language outside the list asks for its build number typed.
    public static string BuilderCheckEdition => L("Edition", "Edition");
    public static string BuilderCheckLanguage => L("Language", "Language");
    public static string BuilderEditionPro => L("Windows 11 Pro.", "Windows 11 Pro.");
    public static string BuilderConfirmTip => L("Type the build number exactly as shown to build it anyway.", "Type the build number exactly as shown to build it anyway.");
    public static string BuilderEditionNotPro(string edition) => L($"{edition}: KOS is built from the Pro edition only.", $"{edition}: KOS is built from the Pro edition only.");
    public static string BuilderLanguageNotSupported(string languages) => L($"{languages}: KOS is built and tested in en-US and pt-BR. Building it asks for a typed confirmation.", $"{languages}: KOS is built and tested in en-US and pt-BR. Building it asks for a typed confirmation.");
    public static string BuilderConfirmBuild(string build) => L($"Not verified: type {build} to build it anyway.", $"Not verified: type {build} to build it anyway.");
    public static string BuilderConfirmLanguage(string build) => L($"Not in en-US or pt-BR: type {build} to build it anyway.", $"Not in en-US or pt-BR: type {build} to build it anyway.");

    public static string BuilderCheckSpace(string drive) => L($"Free space on {drive}", $"Free space on {drive}");
    public static string BuilderPreflightNoResult(int exitCode, string output) => $"The checks wrote no result (exit code {exitCode}). {output}".Trim();
    public static string BuilderPreflightUnreadable(string why) => L($"The checks' result could not be read: {why}", $"The checks' result could not be read: {why}");
    public static string BuilderWindowsVerified(string build, string name, string date) => L($"{build}: {name}, verified {date}.", $"{build}: {name}, verified {date}.");
    public static string BuilderWindowsNotVerified(string build) => L($"{build} is not a build KOS was verified on: building it asks for a typed confirmation.", $"{build} is not a build KOS was verified on: building it asks for a typed confirmation.");
}
