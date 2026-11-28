using System.Diagnostics;
using System.Text.Json;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Firewall;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

/// <summary>Reads the anti-cheat check's inputs from this PC: registry values, services, the boot configuration, files, processes and KOS Governor's config. Read only; no WMI, COM or reflection (the engine reaches this).</summary>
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
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array || profiles.GetArrayLength() == 0)
            return new GovernorUse(false, false, false);
        var index = doc.RootElement.TryGetProperty("ActiveProfile", out var active) && active.TryGetInt32(out var i) ? Math.Clamp(i, 0, profiles.GetArrayLength() - 1) : 0;
        if (!profiles[index].TryGetProperty("System", out var s) || s.ValueKind != JsonValueKind.Object) return new GovernorUse(false, false, false);
        bool Flag(string name) => s.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var limit = s.TryGetProperty("RtssFrameLimit", out var l) && l.TryGetInt32(out var fps) && fps > 0;
        var games = s.TryGetProperty("RtssGameLimits", out var g) && g.ValueKind == JsonValueKind.Array && g.GetArrayLength() > 0;
        // RtssLimiterMode is written as its name ("Own" = RTSS's own setting); a number is read too.
        var mode = s.TryGetProperty("RtssLimiterMode", out var m)
            && (m.ValueKind == JsonValueKind.String ? !string.Equals(m.GetString(), "Own", StringComparison.OrdinalIgnoreCase) : m.TryGetInt32(out var n) && n != 0);
        return new GovernorUse(Flag("RtssKeepRunning") || Flag("RtssOsd") || limit || games || mode, Flag("ThreadDirector"), Flag("CleanMemory"));
    }
}
