using KosToolbox.Core.Firewall;

namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageFirewall => L("Firewall", "Firewall");
    public static string PageFirewallSubtitle => L("KOS Firewall (an allow-list in the Windows filter engine), the Windows Firewall and the hosts file.", "KOS Firewall (an allow-list in the Windows filter engine), the Windows Firewall and the hosts file.");

    public static string FirewallToggleRefused => L("KOS Firewall is on, and its filters need the Base Filtering Engine: turn KOS Firewall off on the Firewall page first.", "KOS Firewall is on, and its filters need the Base Filtering Engine: turn KOS Firewall off on the Firewall page first.");

    // Header
    public static string FwNeedsAdmin => L("KOS Firewall's filters and settings need administrator.", "KOS Firewall's filters and settings need administrator.");
    public static string FwKosSwitch => L("KOS Firewall", "KOS Firewall");
    public static string FwPopupsSwitch => L("Ask about new programs", "Ask about new programs");
    public static string FwPopupsTip => L("KOS Engine asks Allow or Block when a program without a rule is blocked.", "KOS Engine asks Allow or Block when a program without a rule is blocked.");
    public static string FwMasterOn => L("KOS Firewall on", "KOS Firewall on");
    public static string FwMasterOff => L("KOS Firewall off", "KOS Firewall off");
    public static string FwMasterTip => L("Turns KOS Firewall on or off: its filters first, then Windows Firewall off (and the reverse).", "Turns KOS Firewall on or off: its filters first, then Windows Firewall off (and the reverse).");
    public static string FwKillswitchLan => L("Killswitch cuts the local network too", "Killswitch cuts the local network too");
    public static string FwKillswitchLanTip => L("KOS Engine's killswitch (Ctrl+Alt+K by default, set in KOS Governor) cuts the internet until pressed again, " +
        "with or without KOS Firewall on, and what this PC forwards (WSL, Hyper-V, a hotspot). Off, the local network stays " +
        "except DNS (the router would pass it on). On: printers, NAS and other PCs here are cut too. Loopback always stays.", "KOS Engine's killswitch (Ctrl+Alt+K by default, set in KOS Governor) cuts the internet until pressed again, " +
        "with or without KOS Firewall on, and what this PC forwards (WSL, Hyper-V, a hotspot). Off, the local network stays " +
        "except DNS (the router would pass it on). On: printers, NAS and other PCs here are cut too. Loopback always stays.");
    public static string FwNote => L("An allow-list: everything not allowed is blocked. Loopback, DHCP, DNS, ICMPv6 and the KOS programs are always allowed. " +
        "Its filters stay in the filter engine and hold from boot, with no KOS program running. " +
        "While it's on, Windows Security reports the firewall as off: KOS Firewall isn't a registered firewall product.", "An allow-list: everything not allowed is blocked. Loopback, DHCP, DNS, ICMPv6 and the KOS programs are always allowed. " +
        "Its filters stay in the filter engine and hold from boot, with no KOS program running. " +
        "While it's on, Windows Security reports the firewall as off: KOS Firewall isn't a registered firewall product.");
    public static string FwStatusOff => L("Off", "Off");
    public static string FwStatusOnUnread => L("On", "On");
    public static string FwStatusOnNoFilters => L("On, but the filter engine holds no KOS filters: turn it off and on again.", "On, but the filter engine holds no KOS filters: turn it off and on again.");
    public static string FwEngineNotRunning => L("KOS Engine isn't running: programs without a rule are blocked without asking.", "KOS Engine isn't running: programs without a rule are blocked without asking.");
    public static string FwWindowsServiceStopped => L("off (its service isn't running)", "off (its service isn't running)");
    public static string FwWindowsOn => L("Turn Windows Firewall on", "Turn Windows Firewall on");
    public static string FwWindowsOnTip => L("Turns every Windows Firewall profile on; KOS Firewall then turns itself off.", "Turns every Windows Firewall profile on; KOS Firewall then turns itself off.");
    public static string FwStatusOn(int filters) => L($"On · {filters} filters", $"On · {filters} filters");
    public static string FwStatusOffLeftover(int filters) => L($"Off, but the filter engine still holds {filters} KOS filters: turn it on and off again.", $"Off, but the filter engine still holds {filters} KOS filters: turn it on and off again.");
    public static string FwStatusUnread(string message) => L($"The filters couldn't be read: {message}", $"The filters couldn't be read: {message}");
    public static string FwWindows(string state) => L($"Windows Firewall: {state}", $"Windows Firewall: {state}");
    public static string FwProfile(string profile, bool on, bool policy) => L($"{profile} {(on ? "on" : "off")}{(policy ? " (group policy)" : "")}", $"{profile} {(on ? "on" : "off")}{(policy ? " (group policy)" : "")}");

    // Results
    public static string FwTurnedOn(string status) => L($"KOS Firewall: {status}.", $"KOS Firewall: {status}.");
    public static string FwTurnedOff(string windows) => L($"KOS Firewall is off. {windows}.", $"KOS Firewall is off. {windows}.");
    public static string FwWindowsTurnedOn(string windows, bool kosOn) => $"{windows}." + (kosOn ? "" : " KOS Firewall is off.");
    public static string FwSkipped(IEnumerable<string> rules) => "Rules left out: " + string.Join("; ", rules);
    public static string FwPopups(bool on) => on ? "KOS Engine asks about newly blocked programs." : "Newly blocked programs stay blocked without asking.";
    public static string FwKillswitchLanSet(bool on) =>
        (on ? "The killswitch cuts the local network too" : "The killswitch cuts the internet only; the local network stays") + ", from the next time it's turned on.";
    public static string FwSaved(string? status) => status is null ? "Saved. KOS Firewall is off: the rules apply when it's turned on." : $"Saved. {status}.";

    // Tabs
    public static string FwTabApps => L("Apps", "Apps");
    public static string FwTabServices => L("Services", "Services");
    public static string FwTabStore => L("Store apps", "Store apps");
    public static string FwTabRules => L("Rules", "Rules");
    public static string FwTabLog => L("Log", "Log");
    public static string FwTabHosts => L("Hosts", "Hosts");

    // Rules and rows
    public static string FwAllow => L("Allow", "Allow");
    public static string FwBlock => L("Block", "Block");
    public static string FwNone => L("None", "None");
    public static string FwRemove => L("Remove rule", "Remove rule");
    public static string FwEnabledTip => L("Rule on (unchecked: kept, not applied)", "Rule on (unchecked: kept, not applied)");
    public static string FwOut => L("Out", "Out");
    public static string FwIn => L("In", "In");
    public static string FwBoth => L("In and out", "In and out");
    public static string FwAny => L("Any", "Any");
    public static string FwMissingProgram => L("the program doesn't exist.", "the program doesn't exist.");
    public static string FwAddProgram => L("Add program…", "Add program…");
    public static string FwAddProgramTitle => L("Allow a program", "Allow a program");
    public static string FwExeFilter => L("Programs (*.exe)|*.exe", "Programs (*.exe)|*.exe");
    public static string FwAppsHint => L("Programs allowed or blocked, by path. A program added here is allowed out.", "Programs allowed or blocked, by path. A program added here is allowed out.");
    public static string FwAppsEmpty => L("No program rules yet. Add a program, or allow one from the Log.", "No program rules yet. Add a program, or allow one from the Log.");
    public static string FwServicesHint => L("Each service's outbound traffic, matched by its service SID (services inside svchost too).", "Each service's outbound traffic, matched by its service SID (services inside svchost too).");
    public static string FwStoreHint => L("Each Store app's traffic, matched by its package SID.", "Each Store app's traffic, matched by its package SID.");
    public static string FwLoading => L("Reading…", "Reading…");
    public static string FwLeftOut(string reason) => L($"Left out: {reason}", $"Left out: {reason}");
    public static string FwNoServiceSid(string service) => L($"{service} has no service SID, so it can't have a rule.", $"{service} has no service SID, so it can't have a rule.");
    public static string FwRuleSet(string name, bool? allow) => allow switch { true => $"{name}: allowed.", false => $"{name}: blocked.", _ => $"{name}: rule removed." };
    // layout system: the Apps table and its details panel (maximized window)
    public static string FwColProgram => L("Program", "Program");
    public static string FwColAction => L("Action", "Action");
    public static string FwColDir => L("Dir", "Dir");
    public static string FwColPath => L("Path", "Path");
    public static string FwDetailPath => L("Path", "Path");
    public static string FwDetailAdded => L("Added", "Added");
    public static string FwDetailRule => L("Rule", "Rule");
    public static string FwOpenFolder => L("Open folder", "Open folder");
    public static string FwPickRow => L("Click a program to see its details.", "Click a program to see its details.");
    public static string FwStateShort => L("Windows Firewall", "Windows Firewall");
    public static string FwAddedText(DateTime local) => local.ToString("MMM d, yyyy");
    public static string FwRuleState(bool allow, string direction, bool enabled) => L($"{(allow ? "Allowed" : "Blocked")} · {direction}{(enabled ? "" : " · off")}", $"{(allow ? "Allowed" : "Blocked")} · {direction}{(enabled ? "" : " · off")}");

    public static string FwUntilRestart => L("Until restart", "Until restart");
    public static string FwUntilRestartTip => L("Allowed until Windows restarts. Then the program's other rule applies again, or KOS Engine asks again.", "Allowed until Windows restarts. Then the program's other rule applies again, or KOS Engine asks again.");
    public static string FwAllowedUntilRestart(string name) => L($"{name}: allowed until Windows restarts.", $"{name}: allowed until Windows restarts.");

    // Custom rules
    public static string FwRuleName => L("Name", "Name");
    public static string FwRuleProgram => L("Program (optional)", "Program (optional)");
    public static string FwBrowse => L("Browse…", "Browse…");
    public static string FwRuleDirection => L("Direction", "Direction");
    public static string FwRuleProtocol => L("Protocol", "Protocol");
    public static string FwRuleRemotePorts => L("Remote ports", "Remote ports");
    public static string FwRuleLocalPorts => L("Local ports", "Local ports");
    public static string FwRuleAddresses => L("Remote addresses", "Remote addresses");
    public static string FwPortsExample => L("Any (e.g. 80, 443, 27000-27050)", "Any (e.g. 80, 443, 27000-27050)");
    public static string FwAddressesExample => L("Any (e.g. 1.1.1.1, 10.0.0.0/8, fe80::/10)", "Any (e.g. 1.1.1.1, 10.0.0.0/8, fe80::/10)");
    public static string FwAddRule => L("Add rule", "Add rule");
    public static string FwNewRule => L("New rule", "New rule");
    public static string FwCustomRules => L("Custom rules", "Custom rules");
    public static string FwRuleNeedsName => L("Give the rule a name.", "Give the rule a name.");
    public static string FwCustomEmpty => L("No custom rules yet.", "No custom rules yet.");
    public static string FwPresets => L("Presets", "Presets");
    public static string FwPresetNtp => L("NTP", "NTP");
    public static string FwPresetWindowsUpdate => L("Windows Update", "Windows Update");
    public static string FwPresetDiscovery => L("Network discovery", "Network discovery");
    public static string FwPresetNtpTip => L("Time sync: UDP out to remote port 123.", "Time sync: UDP out to remote port 123.");
    public static string FwPresetWindowsUpdateTip => L("Allows the wuauserv, BITS, DoSvc and UsoSvc services out.", "Allows the wuauserv, BITS, DoSvc and UsoSvc services out.");
    public static string FwPresetDiscoveryTip => L("Inbound on local ports UDP 137, 138, 1900, 3702, 5353, 5355 and TCP 139, 445, 2869, 5357, 5358.", "Inbound on local ports UDP 137, 138, 1900, 3702, 5353, 5355 and TCP 139, 445, 2869, 5357, 5358.");
    public static string FwPresetNtpRule => L("NTP (time sync)", "NTP (time sync)");
    public static string FwPresetDiscoveryUdp => L("Network discovery (UDP)", "Network discovery (UDP)");
    public static string FwPresetDiscoveryTcp => L("Network discovery (TCP)", "Network discovery (TCP)");
    public static string FwRuleProblem(string problem) => L($"Can't add it: {problem}", $"Can't add it: {problem}");
    public static string FwRuleAdded(string name) => L($"Rule added: {name}.", $"Rule added: {name}.");
    public static string FwPresetAdded(int added) => added == 0 ? "Those rules are already there." : $"{added} rule(s) added.";
    public static string FwPresetServices(IEnumerable<string> allowed, IReadOnlyCollection<string> missing) =>
        $"Allowed out: {string.Join(", ", allowed)}." + (missing.Count > 0 ? $" Not on this PC: {string.Join(", ", missing)}." : "");

    // Log
    public static string FwLogHint => L("Recent drops by KOS Firewall from the filter engine's own log (about the last hundred; a restart empties it), newest first.", "Recent drops by KOS Firewall from the filter engine's own log (about the last hundred; a restart empties it), newest first.");
    public static string FwLogEmpty => L("No drops by KOS Firewall in the filter engine's log.", "No drops by KOS Firewall in the filter engine's log.");
    public static string FwLogOff => L("The filter engine isn't keeping its event log (a system-wide option), so there's nothing to show.", "The filter engine isn't keeping its event log (a system-wide option), so there's nothing to show.");
    public static string FwSystem => L("System", "System");
    public static string FwRefreshLog => L("Refresh", "Refresh");

    // Hosts
    public static string FwHostsHint => $"{HostsFile.DefaultPath}: names Windows resolves before asking DNS. Saving keeps a backup of the previous file.";
    public static string FwSave => L("Save", "Save");
    public static string FwReload => L("Reload", "Reload");
    public static string FwHostsUnsaved => L("Unsaved changes", "Unsaved changes");
    public static string FwHostsValid => L("No problems.", "No problems.");
    public static string FwHostsSavedNoBackup => L("Hosts file saved and read back.", "Hosts file saved and read back.");
    public static string FwHostsSaved(string backup) => L($"Hosts file saved and read back. The previous file is in {backup}.", $"Hosts file saved and read back. The previous file is in {backup}.");
    public static string FwHostsLine(int line, string message) => L($"Line {line}: {message}", $"Line {line}: {message}");
}
