using System.Net;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Firewall;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Phone;

/// <summary>
/// The phone API's way in: a KOS Firewall rule (inbound TCP on the API's port, from this PC's local networks only, to KOS Engine),
/// added when the API is turned on and removed when it is turned off. With Windows Firewall on (KOS Firewall off), the same opening
/// as a Windows Firewall rule limited to "localsubnet", made and removed with netsh.
/// Shortcut: the KOS rule names the networks of the moment; moving the PC to another network needs the API turned off and on (or a new QR code).
/// </summary>
public static class PhoneFirewall
{
    public const string RuleId = "kos-phone-api", RuleName = "KOS Phone API";

    /// <summary>The installed KOS Engine (a rule names it only when it is there and owned by SYSTEM or Administrators).</summary>
    public static string? EnginePath => KosFirewall.KosPrograms().FirstOrDefault(p => p.EndsWith("KosEngine.exe", StringComparison.OrdinalIgnoreCase)) is { } p
        && File.Exists(p) && Tools.ToolDiscovery.OwnerProblem(p) is null ? p : null;

    public static FirewallRule Rule(int port, IEnumerable<(IPAddress Network, int Prefix, IPAddress Address)> subnets, string? engine) => new()
    {
        Id = RuleId, Kind = FirewallRuleKind.Custom, Name = RuleName, Direction = FirewallDirection.In, Protocol = Wfp.ProtocolTcp,
        LocalPorts = port.ToString(System.Globalization.CultureInfo.InvariantCulture), Path = engine,
        RemoteAddresses = string.Join(", ", subnets.Select(s => $"{s.Network}/{s.Prefix}").Distinct()),
    };

    /// <summary>Puts the rule in KOS Firewall (replacing an older one); with no local network there is nothing to allow and the rule is only removed.</summary>
    public static void Add(int port, IReadOnlyList<(IPAddress Network, int Prefix, IPAddress Address)> subnets)
    {
        var rule = Rule(port, subnets, EnginePath);
        KosFirewall.Change(c =>
        {
            c.Rules.RemoveAll(r => r.Id == RuleId);
            if (subnets.Count > 0) c.Rules.Add(rule);
        });
        Windows(port);
    }

    public static void Remove()
    {
        KosFirewall.Change(c => c.Rules.RemoveAll(r => r.Id == RuleId));
        Windows(null);
    }

    /// <summary>The rule as saved in KOS Firewall's config; null when there is none.</summary>
    public static FirewallRule? Saved() => KosFirewall.Load().Rules.FirstOrDefault(r => r.Id == RuleId);

    /// <summary>Whether KOS Firewall's filter engine holds the rule's filters now (only while KOS Firewall is on).</summary>
    public static bool InFilters() => KosFirewall.FilterNames().Any(n => n.Contains(RuleName, StringComparison.Ordinal));

    /// <summary>Windows Firewall's rule of the same name: removed, then added for <paramref name="port"/> when its service runs.</summary>
    static void Windows(int? port)
    {
        var netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
        ProcessRunner.Run(netsh, $"advfirewall firewall delete rule name=\"{RuleName}\"", TimeSpan.FromSeconds(30)); // exit 1 when there is none
        if (port is not { } p || !WindowsFirewall.ServiceRunning) return;
        var program = EnginePath is { } engine ? $" program=\"{engine}\"" : "";
        var r = ProcessRunner.Run(netsh, $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={p} remoteip=localsubnet{program} enable=yes",
            TimeSpan.FromSeconds(30));
        if (r.ExitCode != 0) Log.Warn($"netsh couldn't add Windows Firewall's {RuleName} rule ({r.ExitCode}): {r.Output.Trim()}");
    }

    /// <summary>Whether Windows Firewall has the rule (netsh's "show rule" finds it).</summary>
    public static bool InWindowsFirewall() =>
        ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"), $"advfirewall firewall show rule name=\"{RuleName}\"", TimeSpan.FromSeconds(30)).ExitCode == 0;
}
