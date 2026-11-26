using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>How the image treats Microsoft Defender (HKLM\SOFTWARE\TheKOS\DefenderMode).</summary>
public enum DefenderModeKind
{
    /// <summary>Defender is installed and off by default; the Toolbox can turn it on and off (Defender Enable-Disable.cmd).</summary>
    Disabled,
    /// <summary>Defender was removed from the image (its services are gone): irreversible, the Toolbox control is unavailable.</summary>
    Removed,
}

/// <summary>
/// Reads the Defender mode and Tamper Protection from the registry. An image from before the marker existed is <see cref="DefenderModeKind.Removed"/>
/// when its WinDefend service key is gone, and <see cref="DefenderModeKind.Disabled"/> otherwise. Anything else in the marker counts as Disabled
/// only when the service is there (a marker that says something unknown never makes a removed Defender look installed).
/// </summary>
public static class DefenderMode
{
    public const string MarkerKey = @"SOFTWARE\TheKOS", MarkerValue = "DefenderMode";

    /// <summary>Test seams: the raw reads (null = absent). Nothing in the product replaces them.</summary>
    internal static Func<string?> ReadMarker { get; set; } = () => Read(Registry.LocalMachine, MarkerKey, MarkerValue) as string;
    internal static Func<bool> WinDefendServiceExists { get; set; } = () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDefend");
        return key is not null;
    };
    internal static Func<object?> ReadTamperProtection { get; set; } = () => Read(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection");

    static object? Read(RegistryKey hive, string path, string name)
    {
        using var key = hive.OpenSubKey(path);
        return key?.GetValue(name);
    }

    public static DefenderModeKind Current()
    {
        try
        {
            var marker = ReadMarker();
            if (marker is not null && marker.Equals("Removed", StringComparison.OrdinalIgnoreCase)) return DefenderModeKind.Removed;
            if (marker is not null && marker.Equals("Disabled", StringComparison.OrdinalIgnoreCase)) return DefenderModeKind.Disabled;
            return WinDefendServiceExists() ? DefenderModeKind.Disabled : DefenderModeKind.Removed;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Defender mode couldn't be read: {ex.Message}");
            return DefenderModeKind.Removed; // unreadable: nothing is changed
        }
    }

    /// <summary>Tamper Protection is on (HKLM\SOFTWARE\Microsoft\Windows Defender\Features\TamperProtection = 5): Windows reverts changes to Defender's settings.</summary>
    public static bool TamperProtectionOn()
    {
        try { return ReadTamperProtection() is int v && v == 5; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Tamper Protection couldn't be read: {ex.Message}");
            return true; // unreadable: counts as on, so nothing is turned off blind
        }
    }

    /// <summary>Why the Defender control is unavailable, or null when it works (the mode is Disabled).</summary>
    public static string? Unavailable() => Current() == DefenderModeKind.Removed ? Txt.DefenderRemoved : null;

    /// <summary>Why turning Defender off is refused right now, or null.</summary>
    public static string? RefuseOff() => TamperProtectionOn() ? Txt.DefenderTamperProtection : null;
}
