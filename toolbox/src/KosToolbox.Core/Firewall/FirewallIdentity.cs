using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Firewall;

/// <summary>
/// Names for what a rule matches: a service's SID (what ALE_USER_ID sees in its token), a Store app's package SID, and the
/// drive-letter path of the "\device\harddiskvolumeN\..." path a net event carries. Plain P/Invoke (KOS Engine uses it).
/// </summary>
public static class FirewallIdentity
{
    /// <summary>The S-1-5-80-... SID of a service (NT SERVICE\name, what <c>sc showsid</c> prints); null if there is no such service.</summary>
    public static string? ServiceSid(string service) => ServiceSid(service, ServiceExists);

    static bool ServiceExists(string service)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service);
        return key is not null;
    }

    /// <summary><paramref name="exists"/> says whether a service of that name is installed (the tests give their own answer).</summary>
    internal static string? ServiceSid(string service, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(service) || service.IndexOfAny(['\\', '/', '"']) >= 0) return null;
        // The name is upper-cased before it is hashed, and what upper case means for a letter outside ASCII is Windows' own table: not computed here.
        if (service.Any(c => c > 127)) return null;
        // The SID is computed, so a name that isn't a service has to be refused here (the account lookup used to answer null for it).
        if (!exists(service)) return null;
        return ComputeServiceSid(service);
    }

    /// <summary>
    /// The service SID Windows derives from the name alone: S-1-5-80- plus the SHA-1 of the upper-case name in UTF-16LE as five little-endian
    /// DWORDs. No account lookup, so the language of Windows (and the LSA) has no say in it.
    /// </summary>
    public static string ComputeServiceSid(string service)
    {
        var hash = SHA1.HashData(Encoding.Unicode.GetBytes(service.ToUpperInvariant()));
        var sid = new StringBuilder("S-1-5-80");
        for (var i = 0; i < 5; i++) sid.Append('-').Append(BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(i * 4)));
        return sid.ToString();
    }

    /// <summary>The S-1-15-2-... SID of a Store app, from its package family name; null if it can't be derived.</summary>
    public static string? PackageSid(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName) || DeriveAppContainerSidFromAppContainerName(familyName.ToLowerInvariant(), out var sid) != 0) return null;
        try { return SidString(sid) is { } s && FirewallPolicy.IsSid(s, "S-1-15-2-") ? s : null; }
        finally { FreeSid(sid); }
    }

    static string? SidString(IntPtr sid)
    {
        if (!ConvertSidToStringSidW(sid, out var text)) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { Wfp.LocalFree(text); }
    }

    static readonly object Gate = new();
    static Dictionary<string, string>? _drives;
    static DateTime _drivesRead;

    /// <summary>
    /// "\device\harddiskvolume5\users\x\a.exe" as "C:\users\x\a.exe" (the case of the device path is kept: Windows lowercases
    /// app ids). Null for anything that isn't on a lettered volume ("System", a network path, an unknown device).
    /// </summary>
    public static string? DosPath(string? devicePath)
    {
        if (devicePath is null || !devicePath.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase)) return null;
        lock (Gate)
        {
            if (_drives is null || DateTime.UtcNow - _drivesRead > TimeSpan.FromMinutes(1))
            {
                _drives = new(StringComparer.OrdinalIgnoreCase);
                var buffer = new char[1024];
                foreach (var drive in Environment.GetLogicalDrives())
                {
                    var letter = drive.TrimEnd('\\');
                    if (QueryDosDeviceW(letter, buffer, buffer.Length) > 0) _drives[new string(buffer, 0, Math.Max(0, Array.IndexOf(buffer, '\0')))] = letter;
                }
                _drivesRead = DateTime.UtcNow;
            }
            foreach (var (device, letter) in _drives)
                if (devicePath.Length > device.Length && devicePath[device.Length] == '\\' && devicePath.StartsWith(device, StringComparison.OrdinalIgnoreCase))
                    return letter + devicePath[device.Length..];
        }
        return null;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr text);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
    [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int QueryDosDeviceW(string device, [Out] char[] target, int max);
}
