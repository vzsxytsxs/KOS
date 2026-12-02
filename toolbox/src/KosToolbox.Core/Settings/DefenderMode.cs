using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>How the image treats Microsoft Defender (HKLM\SOFTWARE\TheKOS\DefenderMode).</summary>
public enum DefenderModeKind
{
    /// <summary>Defender is installed (a regular Windows; a KOS image always removes it): the Toolbox can turn it on and off (Defender Enable-Disable.cmd).</summary>
    Disabled,
    /// <summary>Defender was removed from the image: irreversible, the Toolbox control is unavailable.</summary>
    Removed,
}

/// <summary>
/// Reads the Defender mode and Tamper Protection from the registry. The marker counts only as a REG_SZ of exactly Disabled or Removed (the same
/// rule as Defender Enable-Disable.cmd). Without a usable marker (an image from before it) Defender counts as installed only when its WinDefend
/// service key AND its engine (MsMpEng.exe) are on disk: a leftover key without the files is a removed Defender.
/// </summary>
public static class DefenderMode
{
    public const string MarkerKey = @"SOFTWARE\TheKOS", MarkerValue = "DefenderMode";

    /// <summary>Test seams: the raw reads (null = absent). Nothing in the product replaces them.</summary>
    internal static Func<string?> ReadMarker { get; set; } = () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(MarkerKey);
        return MarkerIn(key);
    };

    /// <summary>The marker's text when it is a REG_SZ in this key; null when the key or the value is absent or of another type.</summary>
    internal static string? MarkerIn(RegistryKey? key) =>
        // GetValueKind throws for a value that isn't there (SOFTWARE\TheKOS exists on every KOS image, marker or not): absent means no marker.
        key is not null && key.GetValueNames().Contains(MarkerValue, StringComparer.OrdinalIgnoreCase) && key.GetValueKind(MarkerValue) == RegistryValueKind.String
            ? key.GetValue(MarkerValue) as string : null;
    internal static Func<bool> WinDefendServiceExists { get; set; } = () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDefend");
        return key is not null;
    };
    internal static Func<bool> EngineOnDisk { get; set; } = () =>
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (File.Exists(Path.Combine(programFiles, "Windows Defender", "MsMpEng.exe"))) return true;
        var platform = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");
        return Directory.Exists(platform) && Directory.EnumerateDirectories(platform).Any(d => File.Exists(Path.Combine(d, "MsMpEng.exe")));
    };
    internal static Func<object?> ReadTamperProtection { get; set; } = () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Features");
        return key?.GetValue("TamperProtection");
    };

    /// <summary>Defender's service family: the services of Defender and its security components, by key name.</summary>
    public static readonly string[] Services = ["WinDefend", "WdFilter", "WdBoot", "WdNisDrv", "WdNisSvc", "Sense", "wscsvc", "SecurityHealthService", "SgrmAgent",
        "SgrmBroker", "MsSecFlt", "MsSecCore", "MsSecWfp", "MDCoreSvc", "webthreatdefsvc", "webthreatdefusersvc", "WTDS"];

    static DefenderModeKind Read()
    {
        var marker = ReadMarker();
        if (marker is not null && marker.Equals("Removed", StringComparison.OrdinalIgnoreCase)) return DefenderModeKind.Removed;
        if (marker is not null && marker.Equals("Disabled", StringComparison.OrdinalIgnoreCase)) return DefenderModeKind.Disabled;
        return WinDefendServiceExists() && EngineOnDisk() ? DefenderModeKind.Disabled : DefenderModeKind.Removed;
    }

    /// <summary>The mode; unreadable counts as Removed, for the Defender control: nothing is changed.</summary>
    public static DefenderModeKind Current()
    {
        try { return Read(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Defender mode couldn't be read: {ex.Message}");
            return DefenderModeKind.Removed; // unreadable: nothing is changed
        }
    }

    /// <summary>
    /// Whether Defender's settings must be left to its own entry: it is installed, or the mode can't be read (the guards fail closed, the
    /// opposite of <see cref="Current"/>, whose Removed means "nothing to change").
    /// </summary>
    public static bool ProtectionApplies()
    {
        try { return Read() == DefenderModeKind.Disabled; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Defender mode couldn't be read, so Defender's settings are protected: {ex.Message}");
            return true;
        }
    }

    /// <summary>
    /// Why turning a Defender service off (Start = 4) is refused here, or null. Every page that changes a service's start type asks this, and
    /// the elevated side again: only the Defender entry (Tamper Protection check, confirmation) turns Defender off while it is installed.
    /// </summary>
    public static string? ServiceStartRefused(string service, int start) =>
        (start == 4 || (start == 3 && AutoStarted.Contains(service, StringComparer.OrdinalIgnoreCase)))
        && Services.Contains(service, StringComparer.OrdinalIgnoreCase) && ProtectionApplies() ? Txt.DefenderServiceRefused : null;

    /// <summary>The services Windows starts by itself (boot driver, ELAM, the engine): manual (3) stops them from loading just as disabled does.</summary>
    static readonly string[] AutoStarted = ["WinDefend", "WdFilter", "WdBoot"];

    /// <summary>
    /// True unless Tamper Protection is explicitly off (HKLM\SOFTWARE\Microsoft\Windows Defender\Features\TamperProtection = 4 or 0). On (5), absent,
    /// unreadable or any other value counts as on: Windows reverts changes to Defender's settings while it is, so nothing is turned off blind.
    /// Defender Enable-Disable.cmd uses the same rule.
    /// </summary>
    public static bool TamperProtectionOn()
    {
        try { return ReadTamperProtection() is not (int and (0 or 4)); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Tamper Protection couldn't be read: {ex.Message}");
            return true;
        }
    }

    /// <summary>Why the Defender control is unavailable, or null when it works (the mode is Disabled).</summary>
    public static string? Unavailable() => Current() == DefenderModeKind.Removed ? Txt.DefenderRemoved : null;

    /// <summary>Why turning Defender off is refused right now, or null.</summary>
    public static string? RefuseOff() => TamperProtectionOn() ? Txt.DefenderTamperProtection : null;
}
