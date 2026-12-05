namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- first-boot assistant ----------
    public const string FirstBootTitle = "Welcome to KOS";
    public const string FirstBootBack = "Back", FirstBootNext = "Next", FirstBootApply = "Apply", FirstBootSkip = "Skip setup", FirstBootClose = "Close",
        FirstBootCancel = "Stop after this step", FirstBootOpenToolbox = "Open KOS Toolbox";
    public const string FirstBootWelcomeHeading = "Let's finish setting up this PC";
    public const string FirstBootWelcomeText = "A few choices, one per page. Nothing changes until you press Apply on the summary, and you can open this assistant again from KOS Toolbox › Settings.";
    public static string FirstBootProfile(string? profile) => profile is null ? "Security profile: couldn't be read." : $"Security profile: {profile}.";
    public static string FirstBootAntiCheat(bool on) => on
        ? "Anticheat compatibility mode is on: KOS leaves out what could conflict with game anti-cheats."
        : "Anticheat compatibility mode is off. Turn it on in KOS Toolbox › Windows if you play games with a kernel anti-cheat.";
    public const string FirstBootProfileBasic = "Basic", FirstBootProfileAdvanced = "Advanced";

    public const string FirstBootRuntimesHeading = "Game runtimes";
    public const string FirstBootRuntimesText = "Most games need some of Microsoft's Visual C++ runtimes and the older DirectX files. KOS no longer ships them in the image; they come from Microsoft and install silently. Every one that is missing is checked: games usually don't say which one they need.";
    public const string FirstBootInstalled = "installed";

    public const string FirstBootBrowserHeading = "Browser";
    public const string FirstBootBrowserText = "Pick a browser to install, or none. Each one is its vendor's own installer, checked before it runs.";
    public const string FirstBootNoBrowser = "None";

    public const string FirstBootGpuHeading = "Graphics driver";
    public static string FirstBootGpuFound(string name) => $"Graphics card: {name}.";
    public const string FirstBootGpuNone = "No NVIDIA, AMD or Intel graphics card was found, so there is no driver to offer here.";
    public const string FirstBootNvidiaOption = "Download and install NVIDIA's newest Game Ready driver (only the driver and its control panel)";
    public static string FirstBootVendorPageOption(string vendor) => $"Open {vendor}'s official driver page when the setup ends";

    public const string FirstBootStartHeading = "Start menu";
    public const string FirstBootStartText = "KOS Start is the Start menu: the Windows key and the Start button open it, and Windows' own menu opens whenever it can't. Choose how it looks; KOS Toolbox changes it later (Windows › Visuals › KOS Start layout), and the menu itself changes its pins and quick buttons (right-click).";
    public const string FirstBootLayoutB5c = "B5c: compact. Pins above a search box that holds the quick buttons (recommended)";
    public const string FirstBootLayoutB1 = "B1: wide. Pins, quick buttons and your folders";
    public const string FirstBootLayoutB3 = "B3: round quick buttons, pins and your recent files";
    public const string FirstBootLayoutRecentOff = "Windows keeps no recent files now (the KOS image turns that off), so B3's recent files stay hidden until you turn them on: the menu shows a button for it.";
    public static string FirstBootSummaryLayout(string layout) => $"KOS Start layout: {layout}";

    public const string FirstBootUpdatesHeading = "KOS updates";
    public const string FirstBootUpdatesOption = "Check for KOS updates when KOS Toolbox opens";

    public const string FirstBootSummaryHeading = "Summary";
    public const string FirstBootSummaryEmpty = "Nothing to apply.";
    public static string FirstBootSummaryInstall(string name) => $"Install {name}";
    public const string FirstBootSummaryNoBrowser = "No browser";
    public const string FirstBootSummaryUpdatesOn = "KOS update checks: on", FirstBootSummaryUpdatesOff = "KOS update checks: off";

    public const string FirstBootProgressHeading = "Applying";
    public const string FirstBootDoneHeading = "Done";
    public const string FirstBootDoneAll = "Everything was applied and checked.";
    public const string FirstBootDoneSome = "Some steps didn't finish. What happened to each one is below; you can do them later from KOS Toolbox.";
    public const string FirstBootStepWaiting = "Waiting", FirstBootStepRunning = "Working…", FirstBootStepDone = "Done", FirstBootStepSkipped = "Not done: stopped before this step";
    public const string FirstBootStepNotInstalled = "Not installed: Programs and Features doesn't list it";
    public const string FirstBootStepInstalled = "Installed";
    public static string FirstBootStepFailed(string why) => $"Failed: {why}";
    public const string FirstBootPrograms = "Programs";
    public const string FirstBootUpdatesSaved = "Saved";
    public const string FirstBootPageOpened = "Opened in the browser";
    public static string FirstBootNvidiaStep(string version) => $"NVIDIA driver {version}";
    public const string FirstBootNvidiaName = "NVIDIA driver";
    public const string FirstBootSettingsTitle = "First-boot assistant", FirstBootSettingsDetail = "Runtimes, a browser, the graphics driver, KOS updates and the Start menu's layout, one choice per page. It opened once by itself after KOS was installed.", FirstBootSettingsOpen = "Open";
    public const string FirstBootCloseWhileBusy = "A step is still running. It finishes on its own and the steps after it won't run; this window then shows what was done.";
    public const string FirstBootSettingNotKept = "the setting didn't keep the value";
    public const string FirstBootNoNvidiaDriver = "NVIDIA lists no driver for this card.";
}
