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
    public const string Windows = "windows", Power = "power", Tools = "tools", Gpu = "gpu", Services = "services";
    public const string Performance = "Performance", Gaming = "Gaming", Visuals = "Visuals", SystemTab = "System", Peripherals = "Peripherals", Security = "Security", Connectivity = "Connectivity";
    /// <summary>Order of the categories on the Windows page.</summary>
    public static readonly string[] WindowsTabs = { Performance, Gaming, Visuals, SystemTab, Peripherals, Security, Connectivity };
    /// <summary>Order of the groups inside each Windows tab (a group not listed goes last, in catalog order).</summary>
    public static readonly string[] WindowsGroups =
    {
        "CPU and scheduling", "MMCSS", "Timers", "Interrupts and DPC", "Memory and storage",
        "Game Bar and Xbox", "Graphics", "Game servers",
        "Interface", "Taskbar", "Dark mode", "Start menu", "File Explorer",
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
    internal static List<Tweak> BuildAllTweaks() => InCatalogOrder(GeneratedMainTweaks()).Concat(NvidiaTweaks()).Concat(AmdTweaks()).Concat(ServicesTweaks()).ToList();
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
        new() { Id = "restart-explorer", Name = "Restart Explorer", Description = "Applies interface settings that depend on Explorer.",
            Page = Pages.Tools, Group = "System", ButtonText = Txt.Restart, Run = RestartExplorerAsync, Source = "Alt-Tab-Settings.bat (taskkill explorer)" },
        new() { Id = "reboot-uefi", Name = "Restart to UEFI settings", Description = "Restarts the computer now, straight into the UEFI (BIOS) setup. Save your work first. Needs a UEFI system.",
            Page = Pages.Tools, Group = "System", ButtonText = Txt.Restart, Run = SystemFixes.RestartToFirmwareAsync, RunElevated = true, Source = "shutdown /r /fw /t 0" },
        new() { Id = "cleanup", Name = "KOS cleanup", Description = "Removes devices missing for 7 days, Windows and user logs and temporary files, and the Windows Update download cache.",
            Page = Pages.Tools, Group = "Maintenance", ButtonText = "Clean up",
            Script = new ScriptRef(@"Setup\5-Cleanup\TheKOS Cleanup Script.cmd", "50EFFEDA6F6927603A9F7580D5D8B58A9D36AFA2C773E6B3446A693D605E2717") { Timeout = TimeSpan.FromMinutes(10) },
            Source = @"Setup\5-Cleanup\TheKOS Cleanup Script.cmd" },
        new() { Id = "clear-eventlogs", Name = "Clear event logs", Description = "Clears every classic Event Viewer log; what they recorded can't be used for troubleshooting afterwards.",
            Page = Pages.Tools, Group = "Maintenance", ButtonText = "Clear",
            Run = EventLogs.ClearAllAsync, RunElevated = true,
            Source = @"Setup\5-Cleanup\Clear EventLogs.ps1 (converted to C#: ClearEventLog for each log under Services\EventLog)" },
        new() { Id = "fix-vhd", Name = "Fix Disk Management/VHD", Description = "Turns vds, defragsvc, vdrvroot and the virtual drive enumerator back on.",
            Page = Pages.Tools, Group = "Fixes", ButtonText = "Fix", RequiresReboot = true,
            Script = new ScriptRef(Fixes + "Fix VHD-Disk Management.bat", "7B2590F545D49A44BA5E4F2DB8405D35DFD9CC638683B1A43C6B1BC2A2B9C1F1"),
            Source = Fixes + "Fix VHD-Disk Management.bat" },
        new() { Id = "fix-cdrom", Name = "Fix CD/DVD drive", Description = "Turns the cdrom driver back on.",
            Page = Pages.Tools, Group = "Fixes", ButtonText = "Fix", RequiresReboot = true,
            Script = new ScriptRef(Fixes + "Fix CD-Disk.bat", "CB9DCA9679DCBF8A688496888726A964BD21F8CC3DE1D9B61D346CB230ABCB87"),
            Source = Fixes + "Fix CD-Disk.bat" },
        new() { Id = "network-reset", Name = "Reset network", Description = "For slow or broken internet after network tweaks: removes the power-saving and wake overrides from every network adapter (each driver goes back to its default, undoing the Network page's changes) and the network power policies, resets Winsock and TCP/IP, renews the IP address and flushes the DNS and ARP caches. The connection drops for a moment. Firewall rules and Nagle's setting stay.",
            Page = Pages.Tools, Group = "Fixes", ButtonText = "Reset", RequiresReboot = true,
            Run = SystemFixes.ResetNetworkAsync, RunElevated = true, Source = "netsh winsock reset, netsh int ip reset, ipconfig /release /renew /flushdns, arp -d" },
        new() { Id = "fix-time-sync", Name = "Fix time sync", Description = "Registers the Windows Time service again, keeps the server chosen in Time server (NTP) and syncs the clock now.",
            Page = Pages.Tools, Group = "Fixes", ButtonText = "Fix",
            Run = SystemFixes.FixTimeSyncAsync, RunElevated = true, Source = "w32tm /unregister, /register, /config /manualpeerlist, /resync" },
        new() { Id = "fix-partition-tools", Name = "Fix partition tools (MiniTool)",
            Description = "For MiniTool Partition Wizard and similar tools that stop with \"Failed to modify registry\" when you move or resize the system drive and choose Restart Now: they add their job to the session manager's BootExecute list, which KOS deleted. This creates it again, empty, so Windows still skips its disk check at boot. A value that already exists stays as it is.",
            Page = Pages.Tools, Group = "Fixes", ButtonText = "Fix",
            Run = SystemFixes.FixPartitionToolsAsync, RunElevated = true, Source = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\BootExecute (empty REG_MULTI_SZ)" },
        new() { Id = "vbs-uefi-unlock", Name = "Clear the VBS UEFI lock",
            Description = "When VBS or Credential Guard was turned on \"with UEFI lock\", the setting is also stored in the firmware and Windows keeps it on even after the registry turns it off. " +
                "This schedules Microsoft's SecConfig.efi for the next restart: at boot it asks you to confirm (press the key it shows), then clears the lock. Turn VBS off and restart first; use this only if VBS still runs.",
            Page = Pages.Windows, Tab = Pages.Security, Group = "Virtualization", ButtonText = "Schedule", RequiresReboot = true,
            Run = SystemFixes.ScheduleVbsUnlockAsync, RunElevated = true, Source = "SecConfig.efi with DISABLE-LSA-ISO,DISABLE-VBS (Microsoft's steps for VBS with UEFI lock)" },
        new() { Id = "volume-mixer", Name = "Volume mixer", Description = "Per-app volume and output device (Settings › System › Sound › Volume mixer).",
            Page = Pages.Tools, Group = "Sound", ButtonText = Txt.Open, Run = _ => OpenShell("ms-settings:apps-volume"), Source = "ms-settings:apps-volume" },
        new() { Id = "sound-control-panel", Name = "Sound control panel", Description = "Playback and recording devices, default device, format, enhancements and exclusive mode.",
            Page = Pages.Tools, Group = "Sound", ButtonText = Txt.Open, Run = _ => OpenShell(Path.Combine(Environment.SystemDirectory, "control.exe"), "mmsys.cpl"), Source = "mmsys.cpl" },
        new() { Id = "open-setup", Name = "KOS setup scripts", Description = "Opens the Setup folder with the original scripts.",
            Page = Pages.Tools, Group = "Folders", ButtonText = Txt.Open, Run = _ => OpenFolder(@"%ProgramData%\TheKOS\Setup"), Source = @"ProgramData\TheKOS\Setup" },
        new() { Id = "open-postsetup-logs", Name = "Post-setup logs", Description = "Opens the logs written by the KOS RunOnce.",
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
