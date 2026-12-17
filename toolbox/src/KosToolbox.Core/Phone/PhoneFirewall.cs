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

    /// <summary>One opening: the app's port, the web page's, or the profile's (open only while the toolbox offers it).</summary>
    public sealed record Opening(string Id, string Name);
    public static readonly Opening App = new(RuleId, RuleName), Web = new("kos-phone-web", "KOS Phone web page"), Profile = new("kos-phone-profile", "KOS Phone profile");

    /// <summary>The installed KOS Engine (a rule names it only when it is there and owned by SYSTEM or Administrators).</summary>
    public static string? EnginePath => KosFirewall.KosPrograms().FirstOrDefault(p => p.EndsWith("KosEngine.exe", StringComparison.OrdinalIgnoreCase)) is { } p
        && File.Exists(p) && Tools.ToolDiscovery.OwnerProblem(p) is null ? p : null;

    public static FirewallRule Rule(int port, IEnumerable<(IPAddress Network, int Prefix, IPAddress Address)> subnets, string engine, Opening? opening = null) => new()
    {
        Id = (opening ?? App).Id, Kind = FirewallRuleKind.Custom, Name = (opening ?? App).Name, Direction = FirewallDirection.In, Protocol = Wfp.ProtocolTcp,
        LocalPorts = port.ToString(System.Globalization.CultureInfo.InvariantCulture), Path = engine,
        RemoteAddresses = string.Join(", ", subnets.Select(s => $"{s.Network}/{s.Prefix}").Distinct()),
    };

    /// <summary>
    /// Puts the rule in KOS Firewall (replacing an older one) for <paramref name="engine"/> only, never for any program; with no local network
    /// there is nothing to allow and the rule is only removed.
    /// </summary>
    public static void Add(int port, IReadOnlyList<(IPAddress Network, int Prefix, IPAddress Address)> subnets, string engine, Opening? opening = null)
    {
        var o = opening ?? App;
        var rule = Rule(port, subnets, engine, o);
        KosFirewall.Change(c =>
        {
            c.Rules.RemoveAll(r => r.Id == o.Id);
            if (subnets.Count > 0) c.Rules.Add(rule);
        });
        Windows(port, engine, o);
    }

    /// <summary>Both rules go; Windows Firewall's even when KOS Firewall's config can't be changed.</summary>
    public static void Remove(Opening? opening = null)
    {
        var o = opening ?? App;
        try { KosFirewall.Change(c => c.Rules.RemoveAll(r => r.Id == o.Id)); }
        finally { Windows(null, null, o); }
    }

    /// <summary>
    /// netsh's arguments for Windows Firewall's rule: KOS Engine only, from the local subnet only, and only on Private and Domain networks
    /// (not on a Public one such as a café's Wi-Fi).
    /// </summary>
    public static string WindowsRuleArgs(int port, string engine, Opening? opening = null) =>
        $"advfirewall firewall add rule name=\"{(opening ?? App).Name}\" dir=in action=allow protocol=TCP localport={port} remoteip=localsubnet profile=private,domain program=\"{engine}\" enable=yes";

    /// <summary>The rule as saved in KOS Firewall's config; null when there is none.</summary>
    public static FirewallRule? Saved(Opening? opening = null) => KosFirewall.Load().Rules.FirstOrDefault(r => r.Id == (opening ?? App).Id);

    /// <summary>Whether KOS Firewall's filter engine holds the rule's filters now (only while KOS Firewall is on).</summary>
    public static bool InFilters(Opening? opening = null) => KosFirewall.FilterNames().Any(n => n.Contains((opening ?? App).Name, StringComparison.Ordinal));

    /// <summary>Windows Firewall's rule of the same name: removed, then added for <paramref name="port"/> when its service runs.</summary>
    static void Windows(int? port, string? engine, Opening o)
    {
        var netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
        ProcessRunner.Run(netsh, $"advfirewall firewall delete rule name=\"{o.Name}\"", TimeSpan.FromSeconds(30)); // exit 1 when there is none
        if (port is not { } p || engine is null || !WindowsFirewall.ServiceRunning) return;
        var r = ProcessRunner.Run(netsh, WindowsRuleArgs(p, engine, o), TimeSpan.FromSeconds(30));
        if (r.ExitCode != 0) Log.Warn($"netsh couldn't add Windows Firewall's {o.Name} rule ({r.ExitCode}): {r.Output.Trim()}");
    }

    /// <summary>Whether Windows Firewall has the rule (netsh's "show rule" finds it).</summary>
    public static bool InWindowsFirewall() =>
        ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"), $"advfirewall firewall show rule name=\"{RuleName}\"", TimeSpan.FromSeconds(30)).ExitCode == 0;
}
