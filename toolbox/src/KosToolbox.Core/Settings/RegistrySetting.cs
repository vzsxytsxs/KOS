using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

public enum Hive { CurrentUser, LocalMachine }

/// <summary>A registry value. DWORD/QWORD are compared numerically.</summary>
public sealed class RegistrySetting : ISetting
{
    /// <summary>In a path: the SID of the user KOS runs as (HKLM keys Windows keeps per user, such as PolicyManager\current\SID).</summary>
    public const string UserSid = "{user-sid}";

    public Hive Hive { get; }
    public string Path { get; }
    /// <summary><see cref="Path"/> with <see cref="UserSid"/> filled in: what is read and written. The setting's key keeps the placeholder.</summary>
    internal string RealPath => Path.Contains(UserSid, StringComparison.Ordinal) ? Path.Replace(UserSid, CurrentSid()) : Path;
    public string Name { get; }
    public RegistryValueKind Kind { get; }

    /// <summary>When set, the setting is unavailable if this key doesn't exist (e.g. removed service).</summary>
    public string? RequiredKey { get; init; }
    public string? RequiredKeyMessage { get; init; }

    public RegistrySetting(Hive hive, string path, string name, RegistryValueKind kind)
    {
        Hive = hive; Path = path; Name = name; Kind = kind;
    }

    /// <summary>Start value of a service/driver, written the way the KOS scripts do (effective after a reboot).</summary>
    public static RegistrySetting ServiceStart(string service) =>
        new(Hive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{service}", "Start", RegistryValueKind.DWord)
        {
            RequiredKey = $@"SYSTEM\CurrentControlSet\Services\{service}",
            RequiredKeyMessage = Txt.SetNoService(service),
        };

    static string CurrentSid()
    {
        using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
        return id.User!.Value;
    }

    string HiveName => Hive == Hive.LocalMachine ? "HKLM" : "HKCU";
    public string Key => $"reg:{HiveName}\\{Path}\\{Name}";
    public string Display => $"{HiveName}\\{Path} → {(Name.Length == 0 ? "(Default)" : Name)}";
    public bool MachineWide => Hive == Hive.LocalMachine;

    RegistryKey Root => Hive == Hive.LocalMachine
        ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
        : RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);

    public string? Unavailable()
    {
        if (RequiredKey is null) return null;
        using var root = Root;
        using var key = root.OpenSubKey(RequiredKey);
        return key is null ? RequiredKeyMessage ?? Txt.SetKeyNotFound(RequiredKey) : null;
    }

    public string? Read()
    {
        using var root = Root;
        using var key = root.OpenSubKey(RealPath, writable: false);
        var raw = key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return raw switch
        {
            null => null,
            int i => unchecked((uint)i).ToString(),
            long l => unchecked((ulong)l).ToString(),
            string s => s,
            string[] arr => string.Join("\n", arr),
            byte[] b => Convert.ToHexString(b),
            _ => raw.ToString(),
        };
    }

    public void Write(string? value)
    {
        try { WriteDirect(value); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
                                   && Hive == Hive.LocalMachine && Execution.Elevation.IsAdmin)
        {
            // Protected keys (e.g. some services): KOS writes as TrustedInstaller through superUser (without it, the error says to run KOS Setup).
            TrustedInstaller.RegWrite(this, value);
        }
    }

    void WriteDirect(string? value)
    {
        using var root = Root;
        if (value is null)
        {
            using var existing = root.OpenSubKey(RealPath, writable: true);
            existing?.DeleteValue(Name, throwOnMissingValue: false);
            return;
        }
        using var key = root.CreateSubKey(RealPath, writable: true)
            ?? throw new InvalidOperationException($"Couldn't open {Display}");
        object data = Kind switch
        {
            RegistryValueKind.DWord => unchecked((int)uint.Parse(value)),
            RegistryValueKind.QWord => unchecked((long)ulong.Parse(value)),
            RegistryValueKind.Binary => Convert.FromHexString(value),
            RegistryValueKind.MultiString => value.Split('\n'),
            _ => value,
        };
        key.SetValue(Name, data, Kind);
    }

    /// <summary>
    /// Only absent (the value is deleted) or a number: a DWORD or QWORD cannot name a file or hold a command line. A string, an expandable string, a multi-string or a binary value comes back only
    /// when one of the tweak's own options writes it: the saved values live in a file that unelevated programs can edit, and a path (a service DLL, a debugger, an NTP server) written by an elevated
    /// restore would run as SYSTEM.
    /// </summary>
    public bool AcceptsSavedValue(string? value) => value is null || Kind switch
    {
        RegistryValueKind.DWord => uint.TryParse(value, out _),
        RegistryValueKind.QWord => ulong.TryParse(value, out _),
        _ => false,
    };

    public bool ValueEquals(string? a, string? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (Kind is RegistryValueKind.DWord or RegistryValueKind.QWord
            && ulong.TryParse(a, out var x) && ulong.TryParse(b, out var y))
            return x == y;
        return string.Equals(a, b, Kind == RegistryValueKind.Binary
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
