namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- sources ----------
    public static string SourceRunKeys => L("Run and RunOnce registry keys", "Run and RunOnce registry keys");
    public static string SourcePolicyRun => L("Policy Run keys", "Policy Run keys");
    public static string SourceStartupFolders => L("Startup folders", "Startup folders");
    public static string SourceScheduledTasks => L("Scheduled tasks (startup and logon triggers)", "Scheduled tasks (startup and logon triggers)");
    public static string SourceServices => L("Services", "Services");
    public static string SourceDrivers => L("Drivers", "Drivers");
    public static string SourceRunHkcu => L("Run (HKCU)", "Run (HKCU)");
    public static string SourceRunOnceHkcu => L("RunOnce (HKCU)", "RunOnce (HKCU)");
    public static string SourceRunHklm => L("Run (HKLM)", "Run (HKLM)");
    public static string SourceRunHklm32 => L("Run (HKLM 32-bit)", "Run (HKLM 32-bit)");
    public static string SourceRunOnceHklm => L("RunOnce (HKLM)", "RunOnce (HKLM)");
    public static string SourceRunOnceHklm32 => L("RunOnce (HKLM 32-bit)", "RunOnce (HKLM 32-bit)");
    public static string SourcePolicyHkcu => L("Policy Run (HKCU)", "Policy Run (HKCU)");
    public static string SourcePolicyHklm => L("Policy Run (HKLM)", "Policy Run (HKLM)");
    public static string SourceStartupFolderUser => L("Startup folder (user)", "Startup folder (user)");
    public static string SourceStartupFolderAll => L("Startup folder (all users)", "Startup folder (all users)");
    public static string SourceTask => L("Scheduled task", "Scheduled task");
    public static string SourceService => L("Service", "Service");
    public static string SourceDriver => L("Driver", "Driver");
    public static string GroupLogon => L("Logon", "Logon");
    public static string GroupTasks => L("Scheduled tasks", "Scheduled tasks");
    public static string GroupServices => L("Services", "Services");
    public static string GroupDrivers => L("Drivers", "Drivers");
    public static string GroupHooks => L("System hooks", "System hooks");
    public static string SourceHooks => L("System hooks (AppInit DLLs, image hijacks, boot execute, LSA, print monitors, known DLLs, Winsock)", "System hooks (AppInit DLLs, image hijacks, boot execute, LSA, print monitors, known DLLs, Winsock)");
    public static string SourceWmi => L("WMI subscriptions", "WMI subscriptions");
    public static string SourceAppInit => L("AppInit DLLs", "AppInit DLLs");
    public static string SourceIfeo => L("Image hijack (IFEO)", "Image hijack (IFEO)");
    public static string SourceBootExecute => L("Boot execute", "Boot execute");
    public static string SourceLsa => L("LSA package", "LSA package");
    public static string SourcePrintMonitors => L("Print monitor", "Print monitor");
    public static string SourceKnownDlls => L("Known DLL", "Known DLL");
    public static string SourceWinsock => L("Winsock provider", "Winsock provider");
    public static string TypeAppInit => L("Loaded into every program", "Loaded into every program");
    public static string TypeIfeo => L("Runs in place of the program", "Runs in place of the program");
    public static string TypeBootExecute => L("Before Windows starts", "Before Windows starts");
    public static string TypeLsa => L("Loaded by LSA at boot", "Loaded by LSA at boot");
    public static string TypePrintMonitor => L("Loaded by the print spooler", "Loaded by the print spooler");
    public static string TypeKnownDll => L("Loaded from System32 for every program", "Loaded from System32 for every program");
    public static string TypeWinsock => L("Loaded by programs that use the network", "Loaded by programs that use the network");
    public static string TypeWmiCommand => L("WMI event: runs a command", "WMI event: runs a command");
    public static string TypeWmiScript => L("WMI event: runs a script", "WMI event: runs a script");
    public static string AppInitOn => L("LoadAppInit_DLLs is 1: Windows loads it into every program that uses user32 (unless Secure Boot is on).", "LoadAppInit_DLLs is 1: Windows loads it into every program that uses user32 (unless Secure Boot is on).");
    public static string AppInitOff => L("LoadAppInit_DLLs isn't 1: Windows doesn't load it.", "LoadAppInit_DLLs isn't 1: Windows doesn't load it.");
    public static string IfeoDetail(string exe) => L($"Starting {exe} runs this command instead, with {exe} as its argument.", $"Starting {exe} runs this command instead, with {exe} as its argument.");
    public static string IfeoKos(string exe) => L($"Set by KOS: {exe} doesn't start (Windows runs systray.exe, which exits). The toolbox setting that turns the feature back on removes it.", $"Set by KOS: {exe} doesn't start (Windows runs systray.exe, which exits). The toolbox setting that turns the feature back on removes it.");
    public static string BootExecuteDetail => L("Run by the session manager before Windows starts (autocheck autochk * is Windows' own disk check).", "Run by the session manager before Windows starts (autocheck autochk * is Windows' own disk check).");
    public static string LsaDetail(string value) => L($"Listed in {value}: lsass loads it at boot.", $"Listed in {value}: lsass loads it at boot.");
    public static string PrintMonitorDetail => L("The print spooler loads it when it starts.", "The print spooler loads it when it starts.");
    public static string KnownDllDetail => L("Windows always loads this name from System32, never from a program's folder.", "Windows always loads this name from System32, never from a program's folder.");
    public static string WinsockDetail => L("A Winsock transport or name-space provider: loaded into every program that uses the network.", "A Winsock transport or name-space provider: loaded into every program that uses the network.");
    public static string WmiDetail => L("A permanent WMI event consumer: it runs when its event filter fires, with no Run entry or task.", "A permanent WMI event consumer: it runs when its event filter fires, with no Run entry or task.");
    public static string HooksReadOnly => L("Shown for reference: these belong to Windows or to the program that added them, and a wrong change can stop Windows from starting or signing in.", "Shown for reference: these belong to Windows or to the program that added them, and a wrong change can stop Windows from starting or signing in.");
    public static string WordService => L("service", "service");
    public static string WordDriver => L("driver", "driver");

    // ---------- startup types ----------
    public static string TypeLogon => L("At logon", "At logon");
    public static string TypeRunOnce => L("Once, at next logon", "Once, at next logon");
    public static string TypeAtStartup => L("At startup", "At startup");
    public static string TypeAtLogon => L("At logon", "At logon");
    public static string TriggerDisabled(string trigger) => L($"{trigger} (trigger disabled)", $"{trigger} (trigger disabled)");

    /// <summary>Start value of services and drivers (0–4).</summary>
    public static string StartName(int start, bool delayed, bool trigger)
    {
        var name = start switch
        {
            0 => "Boot",
            1 => "System",
            2 => delayed ? "Automatic (delayed start)" : "Automatic",
            3 => "Manual",
            4 => "Disabled",
            _ => $"Unknown ({start})",
        };
        return trigger && start is 2 or 3 ? name + ", trigger start" : name;
    }

    public static string StartDetail(int start) => start == 4
        ? "Startup type is Disabled (Start = 4), so Windows won't start it."
        : $"Startup type allows it to start (Start = {start}). Whether it's running now is shown separately.";
    public static string StartMissing => L("The Start value is missing or invalid, so the startup type is unknown.", "The Start value is missing or invalid, so the startup type is unknown.");

    public static string RunStateName(uint state) => state switch
    {
        1 => "Stopped",
        2 => "Start pending",
        3 => "Stop pending",
        4 => "Running",
        5 => "Continue pending",
        6 => "Pause pending",
        7 => "Paused",
        _ => $"Unknown ({state})",
    };

    public static string ErrorControlName(int value) => value switch
    {
        0 => "Ignore (0)",
        1 => "Normal (1)",
        2 => "Severe (2)",
        3 => "Critical (3)",
        _ => value.ToString(),
    };

    public static string TaskState(int state) => state switch
    {
        1 => "Disabled",
        2 => "Queued",
        3 => "Ready",
        4 => "Running",
        _ => "Unknown",
    };

    // ---------- state and details ----------
    public static string ApprovedAbsent => L("No StartupApproved flag, so it's enabled (Windows default).", "No StartupApproved flag, so it's enabled (Windows default).");
    public static string ApprovedFlag(byte flag, bool enabled) => L($"StartupApproved flag 0x{flag:X2}: {(enabled ? "enabled" : "disabled")} (the same flag Task Manager uses).", $"StartupApproved flag 0x{flag:X2}: {(enabled ? "enabled" : "disabled")} (the same flag Task Manager uses).");
    public static string ApprovedUnexpected => L("The StartupApproved value has an unexpected type, so the state is unknown.", "The StartupApproved value has an unexpected type, so the state is unknown.");
    public static string ApprovedReadError(string message) => L($"Couldn't read StartupApproved: {message}", $"Couldn't read StartupApproved: {message}");
    public static string RunValueNotText => L("The value isn't text, so Windows can't run it as a command. State unknown.", "The value isn't text, so Windows can't run it as a command. State unknown.");
    public static string RunOnceDetail => L("RunOnce entries run once at the next logon and are then removed by Windows.", "RunOnce entries run once at the next logon and are then removed by Windows.");
    public static string RunOnceReadOnly => L("RunOnce entries have no enable/disable flag; Windows removes them after they run.", "RunOnce entries have no enable/disable flag; Windows removes them after they run.");
    public static string SourceActiveSetup => L("Active Setup", "Active Setup");
    public static string SourceActiveSetup32 => L("Active Setup (32-bit)", "Active Setup (32-bit)");
    public static string SourceWinlogon => L("Winlogon", "Winlogon");
    public static string TypeActiveSetup => L("Once per user, at sign-in", "Once per user, at sign-in");
    public static string TypeWinlogon => L("Every sign-in", "Every sign-in");
    public static string TypeOnDemand => L("On demand only", "On demand only");
    public static string ActiveSetupDetail(bool installed) => installed
        ? "IsInstalled isn't 0: it runs for each user who hasn't run this version yet."
        : "IsInstalled is 0: Windows skips it.";
    public static string ActiveSetupReadOnly => L("Shown for reference: Active Setup entries belong to the programs that installed them and aren't switched here.", "Shown for reference: Active Setup entries belong to the programs that installed them and aren't switched here.");
    public static string WinlogonDetail => L("Started by Winlogon at every sign-in.", "Started by Winlogon at every sign-in.");
    public static string WinlogonReadOnly => L("Shown for reference: a wrong Winlogon value can stop Windows from signing in, so it isn't changed here.", "Shown for reference: a wrong Winlogon value can stop Windows from signing in, so it isn't changed here.");
    public static string TriggerKind(int type) => type switch
    {
        0 => "On an event", 1 => "At a set time", 2 => "Daily", 3 => "Weekly", 4 => "Monthly", 5 => "Monthly (day of the week)",
        6 => "When idle", 7 => "When created or changed", 11 => "On lock, unlock or connection", 12 => "Custom trigger",
        _ => $"Trigger type {type}",
    };
    public static string PolicyDetail => L("Set by policy; runs at every logon. Policy entries have no enable/disable flag.", "Set by policy; runs at every logon. Policy entries have no enable/disable flag.");
    public static string PolicyReadOnly => L("Managed by policy. Change it in Group Policy or remove the value from the policy key.", "Managed by policy. Change it in Group Policy or remove the value from the policy key.");
    public static string DefaultValueName => L("(Default)", "(Default)");
    public static string ShortcutBroken => L("The shortcut's target doesn't exist.", "The shortcut's target doesn't exist.");
    public static string ShortcutNoTarget => L("The shortcut has no file target.", "The shortcut has no file target.");
    public static string ShortcutBrokenTarget(string target) => L($"Broken shortcut: {target} doesn't exist.", $"Broken shortcut: {target} doesn't exist.");
    public static string ShortcutUnreadable(string message) => L($"Couldn't read the shortcut: {message}", $"Couldn't read the shortcut: {message}");
    public static string TaskSchedulerMissing => L("The Task Scheduler service isn't available.", "The Task Scheduler service isn't available.");
    public static string TaskComHandler(string classId) => L($"COM handler {classId}", $"COM handler {classId}");
    public static string TaskOtherAction(int type) => L($"Action type {type}", $"Action type {type}");
    public static string TaskEnabledDetail(bool enabled) => enabled
        ? "The task is enabled in Task Scheduler."
        : "The task is disabled in Task Scheduler; its triggers and actions are kept.";
    public static string TasksSkipped(int count) => L($"{count} scheduled tasks couldn't be read. Run the toolbox as administrator to include them.", $"{count} scheduled tasks couldn't be read. Run the toolbox as administrator to include them.");
    public static string SourceFailed(string source, string message) => L($"{source} couldn't be read: {message}", $"{source} couldn't be read: {message}");
    public static string ServiceKeyMissing => L("The service's registry key wasn't found.", "The service's registry key wasn't found.");
    public static string ServiceKeyUnreadable(string message) => L($"Couldn't read the service's registry key: {message}", $"Couldn't read the service's registry key: {message}");
    public static string DriverDefaultImage => L(@"(no ImagePath; Windows loads System32\drivers\<name>.sys)", @"(no ImagePath; Windows loads System32\drivers\<name>.sys)");
    public static string CriticalBootStart => L("Loaded during boot (Boot or System start). Disabling it can stop Windows from starting.", "Loaded during boot (Boot or System start). Disabling it can stop Windows from starting.");
    public static string CriticalErrorControl => L("Windows treats a failure to start it as severe or critical (ErrorControl 2 or 3). Disabling it can stop Windows from starting or force the last known good configuration.", "Windows treats a failure to start it as severe or critical (ErrorControl 2 or 3). Disabling it can stop Windows from starting or force the last known good configuration.");
    public static string ChangeNotConfirmed => L("The change wasn't confirmed when the system was read again.", "The change wasn't confirmed when the system was read again.");
    public static string StateUnknownCantChange => L("The current state is unknown, so it can't be changed safely.", "The current state is unknown, so it can't be changed safely.");

    public static string DetailRegistryValue => L("Registry value", "Registry value");
    public static string DetailRegistryKey => L("Registry key", "Registry key");
    public static string DetailFile => L("File", "File");
    public static string DetailShortcutTarget => L("Shortcut target", "Shortcut target");
    public static string DetailArguments => L("Arguments", "Arguments");
    public static string DetailWorkingDirectory => L("Start in", "Start in");
    public static string DetailTaskPath => L("Task path", "Task path");
    public static string DetailServiceName => L("Service name", "Service name");
    public static string DetailDisplayName => L("Display name (from Windows)", "Display name (from Windows)");
    public static string DetailServiceDll => L("Service DLL", "Service DLL");
    public static string DetailErrorControl => L("Error control", "Error control");
    public static string DetailPreviousStart => L("Startup type saved by the toolbox", "Startup type saved by the toolbox");

    // ---------- warnings after disabling ----------
    public static string CriticalWarning(string kind, string reason) => L($"This {kind} is critical. {reason}", $"This {kind} is critical. {reason}");
    public static string WindowsComponentWarning(string kind) => L($"This {kind} is part of Windows. Disabling it can break Windows features that depend on it.", $"This {kind} is part of Windows. Disabling it can break Windows features that depend on it.");
}
