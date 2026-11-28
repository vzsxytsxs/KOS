using System.Runtime.InteropServices;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Devices;

/// <summary>
/// RW (RwDrv.sys) is on Microsoft's vulnerable driver blocklist: Windows refuses to load it while the blocklist is on (value absent =
/// on), while Smart App Control is on, and while VBS or memory integrity runs. <see cref="Blocked"/> is the one place that decides it:
/// the catalog entry, the installer of Rw.exe and the elevated process all ask it. bin\3\XHCI-IMOD-Interval.ps1 (the sign-in script) repeats Windows' rules
/// (<c>Get-RwBlockReason</c>; a test compares the two over every combination), not KOS's own anti-cheat compatibility refusal below: that one stops turning
/// the option on, while an RW that is already installed is still loaded by the sign-in script until the option is turned off. Anything that couldn't be read counts as blocked.
/// </summary>
public static class RwDriver
{
    /// <summary>Tests replace the answer (null = ask Windows); nothing in the product sets it.</summary>
    internal static Func<string?>? BlockedOverride { get; set; }

    /// <summary>Why the driver can't load now; null when it can.</summary>
    public static string? Blocked()
    {
        if (BlockedOverride is { } forced) return forced();
        // Anti-cheat compatibility: KOS doesn't install a driver Microsoft lists as vulnerable. Not part of Reason(): that mirrors Windows' own rules (and the sign-in
        // script's), this is KOS's. It stops turning the option on only: an RW that is already installed keeps loading from the pinned sign-in script until the option is
        // turned off (the check reports it as rw-installed).
        if (SystemInfo.AntiCheatCompat.IsOn()) return Txt.RwAntiCheatCompat;
        int? blocklist, smartAppControl;
        try
        {
            using var ci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Config");
            using var policy = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Policy");
            blocklist = ci?.GetValue("VulnerableDriverBlocklistEnable") as int?;
            smartAppControl = Dword(policy?.GetValue("VerifiedAndReputablePolicyState"), whenNotDword: 1);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"RW: the blocklist state couldn't be read: {ex.Message}");
            return Reason(null, null, null, readFailed: true);
        }
        return Reason(blocklist, smartAppControl, IsolationFlags());
    }

    /// <summary>A registry value as a DWORD: null when absent; <paramref name="whenNotDword"/> when something else is there (the script blocks on any non-zero value).</summary>
    internal static int? Dword(object? raw, int whenNotDword) => raw is int i ? i : raw is null ? null : whenNotDword;

    /// <summary>
    /// <paramref name="blocklist"/>: VulnerableDriverBlocklistEnable (only a DWORD 0 turns it off); <paramref name="smartAppControl"/>:
    /// VerifiedAndReputablePolicyState, which (and S mode) forces the blocklist on; <paramref name="isolation"/>: first byte of
    /// SYSTEM_ISOLATED_USER_MODE_INFORMATION (bit 0 secure kernel running = VBS, bit 1 HVCI), null when it couldn't be read, which counts
    /// as blocked; <paramref name="readFailed"/>: the registry couldn't be read at all.
    /// </summary>
    internal static string? Reason(int? blocklist, int? smartAppControl, byte? isolation, bool readFailed = false) =>
        readFailed ? Txt.RwBlocked(Txt.RwUnreadable)
        : blocklist != 0 || smartAppControl is not (null or 0) ? Txt.RwBlocked(Txt.RwBlocklistOn)
        : isolation is not { } f ? Txt.RwBlocked(Txt.RwVbsRunning)
        : (f & 2) != 0 ? Txt.RwBlocked(Txt.RwHvciRunning)
        : (f & 1) != 0 ? Txt.RwBlocked(Txt.RwVbsRunning)
        : null;

    const int SystemIsolatedUserModeInformation = 165;

    internal static byte? IsolationFlags()
    {
        var buffer = new byte[16];
        return NtQuerySystemInformation(SystemIsolatedUserModeInformation, buffer, buffer.Length, out _) == 0 ? buffer[0] : null;
    }

    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int infoClass, byte[] buffer, int size, out int returned);
}
