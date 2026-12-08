using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Firewall;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

/// <summary>Reads the anti-cheat check's inputs from this PC: registry values, services, the boot configuration, files, processes, KOS Governor's config, the TPM (TPM Base Services), the firmware's ACPI tables and UEFI variables. Read only; no WMI, COM or reflection (the engine reaches this).</summary>
public sealed class SystemReader : ISystemReader
{
    public static SystemReader Instance { get; } = new();

    static int? Dword(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }

    public int? MachineDword(string path, string name) => Dword(Registry.LocalMachine, path, name);
    public object? MachineRaw(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key?.GetValue(name);
    }

    public int? UserDword(string path, string name) => Dword(Registry.CurrentUser, path, name);

    public bool ServiceExists(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
        return key is not null;
    }

    public string? Bcd(string element) => new BcdSetting(element).Read();
    public bool FileExists(string path) => File.Exists(path);

    public bool ProcessRunning(string name)
    {
        var found = Process.GetProcessesByName(name);
        try { return found.Length > 0; }
        finally { foreach (var p in found) p.Dispose(); }
    }

    public byte? IsolationFlags() => RwDriver.IsolationFlags();
    public bool KosFirewallOn() => KosFirewall.Load().Enabled;
    public KosProfile? Profile() => KosProfiles.Current;

    public int TpmVersion()
    {
        var rc = Tbsi_GetDeviceInfo(16, out var info);
        return rc == 0 ? (int)info.TpmVersion : rc == 0x8028400F ? 0 : throw new InvalidOperationException($"TPM Base Services error 0x{rc:X8}"); // TBS_E_TPM_NOT_FOUND
    }

    public IReadOnlyList<string> AcpiTables()
    {
        const uint Acpi = 0x41435049; // 'ACPI'
        var size = EnumSystemFirmwareTables(Acpi, null, 0);
        if (size == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        var data = new byte[size];
        EnumSystemFirmwareTables(Acpi, data, size);
        return Enumerable.Range(0, data.Length / 4).Select(i => Encoding.ASCII.GetString(data, i * 4, 4)).ToList();
    }

    public bool? KernelDmaProtection()
    {
        var buffer = new byte[1]; // SYSTEM_DMA_GUARD_POLICY_INFORMATION is one BOOLEAN; any other size fails with STATUS_INFO_LENGTH_MISMATCH
        return NtQuerySystemInformation(202, buffer, buffer.Length, out _) == 0 ? buffer[0] != 0 : null; // SystemDmaGuardPolicyInformation
    }

    public byte[]? UefiVariable(string name, string guid)
    {
        const string Privilege = "SeSystemEnvironmentPrivilege";
        var previous = SetPrivilege(Privilege, 2); // SE_PRIVILEGE_ENABLED: an administrator holds it disabled; a standard user doesn't, and the read fails
        try
        {
            var buffer = new byte[256 * 1024];
            var size = GetFirmwareEnvironmentVariableEx(name, guid, buffer, (uint)buffer.Length, out _);
            if (size == 0)
            {
                var error = Marshal.GetLastWin32Error();
                return error == 203 ? null : throw new Win32Exception(error); // ERROR_ENVVAR_NOT_FOUND
            }
            return buffer[..(int)size];
        }
        finally { if (previous is { } p) SetPrivilege(Privilege, p); } // back to disabled
    }

    /// <summary>Sets a privilege's attributes in this process's token; returns the ones it had when this changed them, else null.</summary>
    static int? SetPrivilege(string name, int attributes)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out var token)) return null; // ADJUST_PRIVILEGES | QUERY
        using (token)
        {
            if (!LookupPrivilegeValue(null, name, out var luid)) return null;
            var tp = new TokenPrivilege { Count = 1, Luid = luid, Attributes = attributes };
            // PreviousState lists only the privileges this call changed (none when it was already as asked, or not held: ERROR_NOT_ALL_ASSIGNED)
            if (!AdjustTokenPrivileges(token, false, ref tp, Marshal.SizeOf<TokenPrivilege>(), out var previous, out _)) return null;
            return previous.Count == 1 ? previous.Attributes : null;
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct TpmDeviceInfo { public uint StructVersion, TpmVersion, TpmInterfaceType, TpmImpRevision; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TokenPrivilege { public int Count; public long Luid; public int Attributes; }
    [DllImport("tbs.dll")] static extern uint Tbsi_GetDeviceInfo(uint size, out TpmDeviceInfo info);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint EnumSystemFirmwareTables(uint provider, byte[]? buffer, uint size);
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int infoClass, byte[] buffer, int size, out int returned);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetFirmwareEnvironmentVariableEx(string name, string guid, byte[] buffer, uint size, out uint attributes);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, bool disableAll, ref TokenPrivilege state, int length, out TokenPrivilege previous, out int returned);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

    public GovernorUse? Governor()
    {
        var file = Path.Combine(GovernorFanCurve.Directory, "config.json");
        if (!File.Exists(file)) return null;
        // The same trust rule the fan curve file follows: not a link, owned by SYSTEM or Administrators. Only read, never obeyed.
        if (GovernorFanCurve.Problem(file) is { } problem) throw new InvalidOperationException(problem);
        return ParseGovernor(File.ReadAllText(file));
    }

    /// <summary>The active profile's System settings out of config.json (the names are the Governor's own property names); anything missing is off.</summary>
    public static GovernorUse ParseGovernor(string json)
    {
        using var doc = JsonDocument.Parse(json);
        // KOS Engine's instant replay (Replay.Enabled at the top level, not per profile), or a game's own "on" (AutoGamemode.PerGame[].Replay).
        var replay = doc.RootElement.ValueKind == JsonValueKind.Object && (doc.RootElement.TryGetProperty("Replay", out var r) && r.ValueKind == JsonValueKind.Object
            && r.TryGetProperty("Enabled", out var re) && re.ValueKind == JsonValueKind.True
            || doc.RootElement.TryGetProperty("AutoGamemode", out var auto) && auto.ValueKind == JsonValueKind.Object && auto.TryGetProperty("PerGame", out var perGame)
               && perGame.ValueKind == JsonValueKind.Array && perGame.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.Object && p.TryGetProperty("Replay", out var own) && own.ValueKind == JsonValueKind.True));
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array || profiles.GetArrayLength() == 0)
            return new GovernorUse(false, false, false, replay);
        var index = doc.RootElement.TryGetProperty("ActiveProfile", out var active) && active.TryGetInt32(out var i) ? Math.Clamp(i, 0, profiles.GetArrayLength() - 1) : 0;
        if (!profiles[index].TryGetProperty("System", out var s) || s.ValueKind != JsonValueKind.Object) return new GovernorUse(false, false, false, replay);
        bool Flag(string name) => s.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var limit = s.TryGetProperty("RtssFrameLimit", out var l) && l.TryGetInt32(out var fps) && fps > 0;
        var games = s.TryGetProperty("RtssGameLimits", out var g) && g.ValueKind == JsonValueKind.Array && g.GetArrayLength() > 0;
        // RtssLimiterMode is written as its name ("Own" = RTSS's own setting); a number is read too.
        var mode = s.TryGetProperty("RtssLimiterMode", out var m)
            && (m.ValueKind == JsonValueKind.String ? !string.Equals(m.GetString(), "Own", StringComparison.OrdinalIgnoreCase) : m.TryGetInt32(out var n) && n != 0);
        return new GovernorUse(Flag("RtssKeepRunning") || Flag("RtssOsd") || limit || games || mode, Flag("ThreadDirector"), Flag("CleanMemory"), replay);
    }
}
