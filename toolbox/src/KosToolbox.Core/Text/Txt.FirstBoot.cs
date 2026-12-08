namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- first-boot assistant ----------
    public static string FirstBootTitle => L("Welcome to KOS", "Welcome to KOS");
    public static string FirstBootBack => L("Back", "Back");
    public static string FirstBootNext => L("Next", "Next");
    public static string FirstBootApply => L("Apply", "Apply");
    public static string FirstBootSkip => L("Skip setup", "Skip setup");
    public static string FirstBootClose => L("Close", "Close");
    public static string FirstBootCancel => L("Stop after this step", "Stop after this step");
    public static string FirstBootOpenToolbox => L("Open KOS Toolbox", "Open KOS Toolbox");
    public static string FirstBootWelcomeHeading => L("Let's finish setting up this PC", "Let's finish setting up this PC");
    public static string FirstBootWelcomeText => L("A few choices, one per page. Nothing changes until you press Apply on the summary, and you can open this assistant again from KOS Toolbox › Settings.", "A few choices, one per page. Nothing changes until you press Apply on the summary, and you can open this assistant again from KOS Toolbox › Settings.");
    public static string FirstBootProfile(string? profile) => profile is null ? "Security profile: couldn't be read." : $"Security profile: {profile}.";
    public static string FirstBootAntiCheat(bool on) => on
        ? "Anticheat compatibility mode is on: KOS leaves out what could conflict with game anti-cheats."
        : "Anticheat compatibility mode is off. Turn it on in KOS Toolbox › Windows if you play games with a kernel anti-cheat.";
    public static string FirstBootProfileBasic => L("Basic", "Basic");
    public static string FirstBootProfileAdvanced => L("Advanced", "Advanced");

    public static string FirstBootRuntimesHeading => L("Game runtimes", "Game runtimes");
    public static string FirstBootRuntimesText => L("Most games need some of Microsoft's Visual C++ runtimes and the older DirectX files. KOS no longer ships them in the image; they come from Microsoft and install silently. Every one that is missing is checked: games usually don't say which one they need.", "Most games need some of Microsoft's Visual C++ runtimes and the older DirectX files. KOS no longer ships them in the image; they come from Microsoft and install silently. Every one that is missing is checked: games usually don't say which one they need.");
    public static string FirstBootInstalled => L("installed", "installed");

    public static string FirstBootBrowserHeading => L("Browser", "Browser");
    public static string FirstBootBrowserText => L("Pick a browser to install, or none. Each one is its vendor's own installer, checked before it runs.", "Pick a browser to install, or none. Each one is its vendor's own installer, checked before it runs.");
    public static string FirstBootNoBrowser => L("None", "None");

    public static string FirstBootGpuHeading => L("Graphics driver", "Graphics driver");
    public static string FirstBootGpuFound(string name) => L($"Graphics card: {name}.", $"Graphics card: {name}.");
    public static string FirstBootGpuNone => L("No NVIDIA, AMD or Intel graphics card was found, so there is no driver to offer here.", "No NVIDIA, AMD or Intel graphics card was found, so there is no driver to offer here.");
    public static string FirstBootNvidiaOption => L("Download and install NVIDIA's newest Game Ready driver (only the driver and its control panel)", "Download and install NVIDIA's newest Game Ready driver (only the driver and its control panel)");
    public static string FirstBootVendorPageOption(string vendor) => L($"Open {vendor}'s official driver page when the setup ends", $"Open {vendor}'s official driver page when the setup ends");

    public static string FirstBootStartHeading => L("Start menu", "Start menu");
    public static string FirstBootStartText => L("KOS Start is the Start menu: the Windows key and the Start button open it (Windows' own menu is off). Choose how it looks; KOS Toolbox changes it later (Windows › Visuals › KOS Start layout), and the menu itself changes its pins, folders and quick buttons (right-click).", "KOS Start is the Start menu: the Windows key and the Start button open it (Windows' own menu is off). Choose how it looks; KOS Toolbox changes it later (Windows › Visuals › KOS Start layout), and the menu itself changes its pins, folders and quick buttons (right-click).");
    public static string FirstBootLayoutB5c => L("B5c: compact. Pins above a search box that holds the quick buttons (recommended)", "B5c: compact. Pins above a search box that holds the quick buttons (recommended)");
    public static string FirstBootLayoutB1 => L("B1: wide. Pins, quick buttons and your folders", "B1: wide. Pins, quick buttons and your folders");
    public static string FirstBootLayoutB3 => L("B3: round quick buttons, pins and your recent files", "B3: round quick buttons, pins and your recent files");
    public static string FirstBootLayoutRecentOff => L("Windows keeps no recent files now (the KOS image turns that off), so B3's recent files stay hidden until you turn them on: the menu shows a button for it.", "Windows keeps no recent files now (the KOS image turns that off), so B3's recent files stay hidden until you turn them on: the menu shows a button for it.");
    public static string FirstBootSummaryLayout(string layout) => L($"KOS Start layout: {layout}", $"KOS Start layout: {layout}");

    public static string FirstBootUpdatesHeading => L("KOS updates", "KOS updates");
    public static string FirstBootUpdatesOption => L("Check for KOS updates when KOS Toolbox opens", "Check for KOS updates when KOS Toolbox opens");

    public static string FirstBootSummaryHeading => L("Summary", "Summary");
    public static string FirstBootSummaryEmpty => L("Nothing to apply.", "Nothing to apply.");
    public static string FirstBootSummaryInstall(string name) => L($"Install {name}", $"Install {name}");
    public static string FirstBootSummaryNoBrowser => L("No browser", "No browser");
    public static string FirstBootSummaryUpdatesOn => L("KOS update checks: on", "KOS update checks: on");
    public static string FirstBootSummaryUpdatesOff => L("KOS update checks: off", "KOS update checks: off");

    public static string FirstBootProgressHeading => L("Applying", "Applying");
    public static string FirstBootDoneHeading => L("Done", "Done");
    public static string FirstBootDoneAll => L("Everything was applied and checked.", "Everything was applied and checked.");
    public static string FirstBootDoneSome => L("Some steps didn't finish. What happened to each one is below; you can do them later from KOS Toolbox.", "Some steps didn't finish. What happened to each one is below; you can do them later from KOS Toolbox.");
    public static string FirstBootStepWaiting => L("Waiting", "Waiting");
    public static string FirstBootStepRunning => L("Working…", "Working…");
    public static string FirstBootStepDone => L("Done", "Done");
    public static string FirstBootStepSkipped => L("Not done: stopped before this step", "Not done: stopped before this step");
    public static string FirstBootStepNotInstalled => L("Not installed: Programs and Features doesn't list it", "Not installed: Programs and Features doesn't list it");
    public static string FirstBootStepInstalled => L("Installed", "Installed");
    public static string FirstBootStepFailed(string why) => L($"Failed: {why}", $"Failed: {why}");
    public static string FirstBootPrograms => L("Programs", "Programs");
    public static string FirstBootUpdatesSaved => L("Saved", "Saved");
    public static string FirstBootPageOpened => L("Opened in the browser", "Opened in the browser");
    public static string FirstBootNvidiaStep(string version) => L($"NVIDIA driver {version}", $"NVIDIA driver {version}");
    public static string FirstBootNvidiaName => L("NVIDIA driver", "NVIDIA driver");
    public static string FirstBootSettingsTitle => L("First-boot assistant", "First-boot assistant");
    public static string FirstBootSettingsDetail => L("Runtimes, a browser, the graphics driver, KOS updates and the Start menu's layout, one choice per page. It opened once by itself after KOS was installed.", "Runtimes, a browser, the graphics driver, KOS updates and the Start menu's layout, one choice per page. It opened once by itself after KOS was installed.");
    public static string FirstBootSettingsOpen => L("Open", "Open");
    public static string FirstBootCloseWhileBusy => L("A step is still running. It finishes on its own and the steps after it won't run; this window then shows what was done.", "A step is still running. It finishes on its own and the steps after it won't run; this window then shows what was done.");
    public static string FirstBootSettingNotKept => L("the setting didn't keep the value", "the setting didn't keep the value");
    public static string FirstBootNoNvidiaDriver => L("NVIDIA lists no driver for this card.", "NVIDIA lists no driver for this card.");
}
