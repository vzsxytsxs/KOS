using System.Diagnostics;
using KosToolbox.Core.Drivers;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Interop;
using KosToolbox.Core.Text;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using static KosToolbox.Core.Settings.Hive;
using static KosToolbox.Core.Tweaks.Tweak;

namespace KosToolbox.Core.Catalog;

public static class Pages
{
    public const string Windows = "windows", Power = "power", Tools = "tools", Gpu = "gpu", Services = "services", Kos = "kos";
    public const string Performance = "Performance", Gaming = "Gaming", Visuals = "Visuals", SystemTab = "System", Peripherals = "Peripherals", Security = "Security", Connectivity = "Connectivity";
    /// <summary>Order of the categories on the Windows page.</summary>
    public static readonly string[] WindowsTabs = { Performance, Gaming, Visuals, SystemTab, Peripherals, Security, Connectivity };
    /// <summary>Order of the KOS page's tabs; one nothing is in is not shown.</summary>
    public static readonly string[] KosTabs = { "Theme", "Start menu", "Search", "Taskbar", "Panels", "Dark mode", "Explorer", "Shortcuts", "Couch mode", "KOS apps" };
    /// <summary>Order of the groups inside each Windows tab (a group not listed goes last, in catalog order).</summary>
    public static readonly string[] WindowsGroups =
    {
        "CPU and scheduling", "MMCSS", "Timers", "Interrupts and DPC", "Memory and storage",
        "Game Bar and Xbox", "Graphics", "Game servers",
        "Interface", "Start menu", "File Explorer",
        "Updates", "Apps", "Search and notifications", "Sign-in and input", "Diagnostics", "Date and time",
        "Clipboard and capture", "Devices", "Audio", "Mouse and keyboard",
        "Exploit mitigations", "Windows protections", "Firewall", "Virtualization",
        "Network tuning", "Network services", "Wireless", "Remote access", "Privacy",
    };
}

/// <summary>
/// Every tweak and action of the toolbox (UI text in English). Each item cites the KOS project files its values came from,
/// or the documented key/policy they come from; no value was made up. To add a tweak, create an entry here: the UI, search,
/// backup and verification use this definition.
/// </summary>
public static partial class KosCatalog
{
    /// <summary>The firewall choice's KOS Firewall option.</summary>
    public const string KosFirewallOption = "kos";
    const string Bats = @"Setup\4-Tweaking\Bats\";
    const string Fixes = @"Setup\3-Support\Troubleshooting - Fixes\";
    const string Mm = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    const string Kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
    const string Ifeo = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";

    static Target S(string v) => Target.Set(v);
    static readonly Target Del = Target.Delete, Any = Target.Any;
    static RegistrySetting R(Hive h, string path, string name, RegistryValueKind kind = RegistryValueKind.DWord) => new(h, path, name, kind);
    static RegistrySetting Sz(Hive h, string path, string name) => new(h, path, name, RegistryValueKind.String);

    static string? IntelOnly() => CpuVendor() == "GenuineIntel" ? null : Txt.IntelOnly;
    static string? AmdOnly() => CpuVendor() == "AuthenticAMD" ? null : Txt.AmdOnly;
    static string? CpuVendor()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return k?.GetValue("VendorIdentifier") as string;
    }

    public static IReadOnlyList<Tweak> Tweaks { get; } = BuildAllTweaks();
    public static IReadOnlyList<ActionItem> Actions { get; } = BuildAllActions();
    /// <summary>Every tweak, built now from the catalog and from the GPUs read now (<see cref="NvidiaAdapterSource"/>, <see cref="AmdGpus.ClassKeys"/>): the golden test builds it with fixed adapters.</summary>
    internal static List<Tweak> BuildAllTweaks()
    {
        var all = InCatalogOrder(GeneratedMainTweaks()).Concat(NvidiaTweaks()).Concat(AmdTweaks()).Concat(ServicesTweaks()).ToList();
        var start = all.First(t => t.Id == "start-menu");
        (start.Ask, start.AskTexts) = (option => option == "openshell" ? OpenShellPackage.Question() : null, (Txt.OpenShellAskTitle, Txt.OpenShellAskApply));
        var dialogs = all.First(t => t.Id == DarkMode.FileDialogsId);
        (dialogs.Ask, dialogs.AskTexts) = (option => DarkMode.Question(option, SystemInfo.AntiCheatCompat.IsOn()), (Txt.DarkFileDialogsAskTitle, Txt.DarkFileDialogsAskApply));
        var dark = all.First(t => t.Id == DarkMode.WindowsId);
        (dark.Ask, dark.AskTexts) = (option => DarkMode.MainQuestion(option, SystemInfo.AntiCheatCompat.IsOn(), DarkMode.Read), dialogs.AskTexts);
        dialogs.Refuse = DarkMode.RefuseFileDialogs;
        return all;
    }
    internal static List<ActionItem> BuildAllActions() => BuildActions().Concat(NvidiaActions()).Concat(AmdActions()).ToList();
    /// <summary>The main list (every tweak of data/tweaks that is not a service choice) in the order of <c>data\tweaks\order.json</c>: the UI lists a group's entries in this order. An entry that is not in the order, or listed twice, is an error.</summary>
    static IEnumerable<Tweak> InCatalogOrder(IEnumerable<Tweak> tweaks)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in CatalogOrder()) index.Add(id, index.Count);
        return tweaks.OrderBy(t => index.TryGetValue(t.Id, out var i) ? i : throw new InvalidOperationException($"{t.Id} is not in data/tweaks/order.json"));
    }

    public static Tweak? Find(string id) => Tweaks.FirstOrDefault(t => t.Id == id);

    static List<ActionItem> BuildActions() => new()
    {
        new() { Id = "bluetooth-driver", Name = Txt.BluetoothDriverName, Description = Txt.BluetoothDriverDescription, Page = Pages.Windows, Tab = Pages.Connectivity, Group = "Wireless",
            ButtonText = Txt.BluetoothDriverButton, Run = BluetoothDriver.FixAsync, Source = "Microsoft Update Catalog (the adapter's own driver by hardware id), pnputil /add-driver /install" },
        new() { Id = "restart-explorer", Name = Txt.CatRestartExplorerName, Description = Txt.CatRestartExplorerDescription,
            Page = Pages.Tools, Group = "System", ButtonText = Txt.Restart, Run = RestartExplorerAsync, Source = "Alt-Tab-Settings.bat (taskkill explorer)" },
        new() { Id = "reboot-uefi", Name = Txt.CatRebootUefiName, Description = Txt.CatRebootUefiDescription,
            Page = Pages.Tools, Group = "System", ButtonText = Txt.Restart, Run = SystemFixes.RestartToFirmwareAsync, RunElevated = true, Source = "shutdown /r /fw /t 0" },
        new() { Id = "cleanup", Name = Txt.CatCleanupName, Description = Txt.CatCleanupDescription,
            Page = Pages.Tools, Group = "Maintenance", ButtonText = Txt.CatCleanupButton,
            Script = new ScriptRef(@"Setup\5-Cleanup\TheKOS Cleanup Script.cmd", "50EFFEDA6F6927603A9F7580D5D8B58A9D36AFA2C773E6B3446A693D605E2717") { Timeout = TimeSpan.FromMinutes(10) },
            Source = @"Setup\5-Cleanup\TheKOS Cleanup Script.cmd" },
        new() { Id = "clear-eventlogs", Name = Txt.CatClearEventLogsName, Description = Txt.CatClearEventLogsDescription,
            Page = Pages.Tools, Group = "Maintenance", ButtonText = Txt.CatClearButton,
            Run = EventLogs.ClearAllAsync, RunElevated = true,
            Source = @"Setup\5-Cleanup\Clear EventLogs.ps1 (converted to C#: ClearEventLog for each log under Services\EventLog)" },
        new() { Id = "fix-vhd", Name = Txt.CatFixVhdName, Description = Txt.CatFixVhdDescription,
            Page = Pages.Tools, Group = "Fixes", ButtonText = Txt.CatFixButton, RequiresReboot = true,
            Script = new ScriptRef(Fixes + "Fix VHD-Disk Management.bat", "EAF857AFE3043EEF7D1A4C8DC9ED6C510C663B89BB02C73F9EBA4D7EF06E2075"),
            Source = Fixes + "Fix VHD-Disk Management.bat" },
        new() { Id = "fix-cdrom", Name = Txt.CatFixCdromName, Description = Txt.CatFixCdromDescription,
            Page = Pages.Tools, Group = "Fixes", ButtonText = Txt.CatFixButton, RequiresReboot = true,
            Script = new ScriptRef(Fixes + "Fix CD-Disk.bat", "03944E8D8397AB07DEDD5CDFB518502D2F98FFE713FA8E593458F0730B5B2DA5"),
            Source = Fixes + "Fix CD-Disk.bat" },
        new() { Id = "network-reset", Name = Txt.CatNetworkResetName, Description = Txt.CatNetworkResetDescription,
            Page = Pages.Tools, Group = "Fixes", ButtonText = Txt.CatResetButton, RequiresReboot = true,
            Run = SystemFixes.ResetNetworkAsync, RunElevated = true, Source = "netsh winsock reset, netsh int ip reset, ipconfig /release /renew /flushdns, arp -d" },
        new() { Id = "fix-time-sync", Name = Txt.CatFixTimeSyncName, Description = Txt.CatFixTimeSyncDescription,
            Page = Pages.Tools, Group = "Fixes", ButtonText = Txt.CatFixButton,
            Run = SystemFixes.FixTimeSyncAsync, RunElevated = true, Source = "w32tm /unregister, /register, /config /manualpeerlist, /resync" },
        new() { Id = "fix-partition-tools", Name = Txt.CatFixPartitionToolsName,
            Description = Txt.CatFixPartitionToolsDescription,
            Page = Pages.Tools, Group = "Fixes", ButtonText = Txt.CatFixButton,
            Run = SystemFixes.FixPartitionToolsAsync, RunElevated = true, Source = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\BootExecute (empty REG_MULTI_SZ)" },
        new() { Id = "vbs-uefi-unlock", Name = Txt.CatVbsUnlockName,
            Description = Txt.CatVbsUnlockDescription,
            Page = Pages.Windows, Tab = Pages.Security, Group = "Virtualization", ButtonText = Txt.CatScheduleButton, RequiresReboot = true,
            Run = SystemFixes.ScheduleVbsUnlockAsync, RunElevated = true, Source = "SecConfig.efi with DISABLE-LSA-ISO,DISABLE-VBS (Microsoft's steps for VBS with UEFI lock)" },
        new() { Id = "volume-mixer", Name = Txt.CatVolumeMixerName, Description = Txt.CatVolumeMixerDescription,
            Page = Pages.Tools, Group = "Sound", ButtonText = Txt.Open, Run = _ => OpenShell("ms-settings:apps-volume"), Source = "ms-settings:apps-volume" },
        new() { Id = "sound-control-panel", Name = Txt.CatSoundPanelName, Description = Txt.CatSoundPanelDescription,
            Page = Pages.Tools, Group = "Sound", ButtonText = Txt.Open, Run = _ => OpenShell(Path.Combine(Environment.SystemDirectory, "control.exe"), "mmsys.cpl"), Source = "mmsys.cpl" },
        new() { Id = "open-setup", Name = Txt.CatSetupScriptsName, Description = Txt.CatSetupScriptsDescription,
            Page = Pages.Tools, Group = "Folders", ButtonText = Txt.Open, Run = _ => OpenFolder(@"%ProgramData%\TheKOS\Setup"), Source = @"ProgramData\TheKOS\Setup" },
        new() { Id = "open-postsetup-logs", Name = Txt.CatPostSetupLogsName, Description = Txt.CatPostSetupLogsDescription,
            Page = Pages.Tools, Group = "Folders", ButtonText = Txt.Open, Run = _ => OpenFolder(@"%ProgramData%\TheKOS\Logs\PostSetup"), Source = "RunOnce.cmd" },
    };

    static Task<string> OpenShell(string target, string args = "")
    {
        Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true })?.Dispose();
        return Task.FromResult(Txt.Opened);
    }

    static Task<string> OpenFolder(string path)
    {
        var full = Environment.ExpandEnvironmentVariables(path);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(Txt.FolderNotFound(full));
        Process.Start(new ProcessStartInfo("explorer.exe", ProcessRunner.Quote(full)) { UseShellExecute = true });
        return Task.FromResult(Txt.FolderOpened);
    }

    /// <summary>Closes the session's Explorer; Windows restarts it (AutoRestartShell). Only start it manually if it does not come back.</summary>
    static async Task<string> RestartExplorerAsync(CancellationToken ct)
    {
        var session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcessesByName("explorer").Where(p => p.SessionId == session))
            using (p) { try { p.Kill(); } catch (Exception ex) { Persistence.Log.Warn($"explorer: {ex.Message}"); } }
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(500, ct);
            if (Process.GetProcessesByName("explorer").Any(p => p.SessionId == session)) return Txt.ExplorerRestarted;
        }
        if (Elevation.IsAdmin) return Txt.ExplorerNotBack;
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true });
        return Txt.ExplorerRestarted;
    }

    // ---------- fluent helpers ----------
    static Tweak With(this Tweak t, Action<Tweak> configure) { configure(t); return t; }

}
