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
        BuilderPreflightRunning = "Checking…", BuilderPreflightOk = "Everything a build needs is here.",
        BuilderPreflightFailed = "A build can't start until the failed checks are fixed.",
        BuilderPreflightTimedOut = "The checks did not finish in 10 minutes.",
        BuilderNoEngine = "The image engine (image\\building with build.ps1 and preflight.ps1) was not found next to KOS Builder.",
        BuilderCheckAdmin = "Administrator", BuilderCheckDism = "DISM", BuilderCheckOscdimg = "oscdimg (Windows ADK)",
        BuilderCheckBase = "Base ISO folder", BuilderCheckMount = "Mount folder free", BuilderCheckBoot2023 = "2023 boot files in boot.wim", BuilderCheckImage = "Windows image",
        BuilderCheckWindows = "Verified Windows build", BuilderCheckPreflight = "Checks", BuilderCheckPaths = "Folders";

    public static string BuilderPathEmpty(string label) => $"{label} is empty.";
    public static string BuilderPathInvalid(string label, string value) => $"{label} must be a full path without \" * ? or control characters: {value}";
    public static string BuilderPathNotIso(string value) => $"The ISO to create must end in .iso: {value}";

    public static string BuilderCheckSpace(string drive) => $"Free space on {drive}";
    public static string BuilderPreflightNoResult(int exitCode, string output) => $"The checks wrote no result (exit code {exitCode}). {output}".Trim();
    public static string BuilderPreflightUnreadable(string why) => $"The checks' result could not be read: {why}";
    public static string BuilderWindowsVerified(string build, string name, string date) => $"{build}: {name}, verified {date}.";
    public static string BuilderWindowsNotVerified(string build) =>
        $"{build} is not a build KOS was verified on: building it asks for a typed confirmation.";
}
