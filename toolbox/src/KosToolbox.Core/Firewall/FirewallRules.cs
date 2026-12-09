using KosToolbox.Core.Text;

namespace KosToolbox.Core.Firewall;

/// <summary>The edits the Firewall page makes to the rule list, and its presets (pure: tested).</summary>
public static class FirewallRules
{
    /// <summary>Services Windows Update needs out: the update agent, background transfers, delivery optimization and the orchestrator.</summary>
    public static readonly string[] WindowsUpdateServices = ["wuauserv", "BITS", "DoSvc", "UsoSvc"];

    /// <summary>
    /// The same program, service or Store app in the same direction (custom rules are never the same: each is its own). The page
    /// keeps one such rule per target, so choosing again changes it instead of adding another.
    /// </summary>
    public static bool Same(FirewallRule a, FirewallRule b) =>
        a.Kind == b.Kind && a.Kind != FirewallRuleKind.Custom && a.Direction == b.Direction && a.UntilRestart == b.UntilRestart && a.Kind switch
        {
            FirewallRuleKind.App => string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase),
            FirewallRuleKind.Service => string.Equals(a.Service, b.Service, StringComparison.OrdinalIgnoreCase),
            _ => string.Equals(a.Sid, b.Sid, StringComparison.Ordinal),
        };

    /// <summary>The rule for <paramref name="target"/>: none (null) removes it; allow or block adds it or changes the one there (and turns it on).</summary>
    public static void Choose(FirewallConfig config, FirewallRule target, bool? allow)
    {
        if (allow is not { } a) { config.Rules.RemoveAll(r => Same(r, target)); return; }
        var existing = config.Rules.Where(r => Same(r, target)).ToList();
        foreach (var r in existing) (r.Allow, r.Enabled) = (a, true);
        if (existing.Count == 0) { target.Allow = a; target.Enabled = true; config.Rules.Add(target); }
    }

    /// <summary>
    /// Allows the target until Windows restarts: a rule of its own beside the permanent one (which applies again after the restart).
    /// Choosing it again keeps one such rule.
    /// </summary>
    public static void AllowUntilRestart(FirewallConfig config, FirewallRule target)
    {
        target.UntilRestart = true;
        Choose(config, target, true);
    }

    /// <summary>What the target's rule is now: allow, block, or null with none.</summary>
    public static bool? Current(FirewallConfig config, FirewallRule target) => config.Rules.FirstOrDefault(r => Same(r, target))?.Allow;

    /// <summary>
    /// Adds the custom rules that aren't there yet; returns how many were added. A preset's rule is there when a rule has its
    /// <see cref="FirewallRule.Preset"/> id, or (a rule an older KOS Firewall added, without the id) has its name in either language
    /// (the name is saved in the language of the day it was added) and exactly its direction, protocol, ports, addresses and program.
    /// A rule of the user's with a preset's name but anything else in it isn't the preset's. Any other custom rule: by name.
    /// </summary>
    public static int AddMissing(FirewallConfig config, IEnumerable<FirewallRule> rules)
    {
        var added = 0;
        foreach (var rule in rules)
        {
            if (config.Rules.Any(r => r.Kind == FirewallRuleKind.Custom && Is(r, rule))) continue;
            config.Rules.Add(rule);
            added++;
        }
        return added;
    }

    static bool Is(FirewallRule have, FirewallRule rule)
    {
        if (rule.Preset is not { } id) return string.Equals(have.Name, rule.Name, StringComparison.OrdinalIgnoreCase);
        if (have.Preset is not null) return have.Preset == id;
        string en, pt;
        using (UiLanguage.Use(false)) en = AllPresets().Single(p => p.Preset == id).Name;
        using (UiLanguage.Use(true)) pt = AllPresets().Single(p => p.Preset == id).Name;
        return (string.Equals(have.Name, en, StringComparison.OrdinalIgnoreCase) || string.Equals(have.Name, pt, StringComparison.OrdinalIgnoreCase))
            && have.Direction == rule.Direction && have.Protocol == rule.Protocol && have.LocalPorts == rule.LocalPorts && have.RemotePorts == rule.RemotePorts
            && string.IsNullOrEmpty(have.RemoteAddresses) && string.IsNullOrEmpty(have.Path) && have.Allow && !have.UntilRestart; // a block or a one-off isn't the preset's
    }

    /// <summary>Every custom rule a preset adds (FirewallRulesTests checks that no preset method is left out of this).</summary>
    internal static FirewallRule[] AllPresets() => [.. Ntp(), .. NetworkDiscovery()];

    /// <summary>Time sync: UDP out to port 123.</summary>
    public static FirewallRule[] Ntp() =>
        [new() { Kind = FirewallRuleKind.Custom, Preset = "kos-preset-ntp", Name = Txt.FwPresetNtpRule, Protocol = Wfp.ProtocolUdp, RemotePorts = "123" }];

    /// <summary>Finding and being found on the local network (NetBIOS, SSDP/UPnP, WS-Discovery, mDNS, LLMNR, file sharing): inbound, by local port.</summary>
    public static FirewallRule[] NetworkDiscovery() =>
    [
        new() { Kind = FirewallRuleKind.Custom, Preset = "kos-preset-discovery-udp", Name = Txt.FwPresetDiscoveryUdp, Direction = FirewallDirection.In, Protocol = Wfp.ProtocolUdp, LocalPorts = "137, 138, 1900, 3702, 5353, 5355" },
        new() { Kind = FirewallRuleKind.Custom, Preset = "kos-preset-discovery-tcp", Name = Txt.FwPresetDiscoveryTcp, Direction = FirewallDirection.In, Protocol = Wfp.ProtocolTcp, LocalPorts = "139, 445, 2869, 5357, 5358" },
    ];
}
