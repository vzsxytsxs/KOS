using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Network;

/// <summary>
/// The adapter's own IPv4/IPv6 interface settings (MSFT_NetIPInterface; Set-NetIPInterface). Rows are <see cref="NetGlobal"/>s keyed
/// "ipv4:Name" / "ipv6:Name"; an option row's words are Set-NetIPInterface's, in the order of CIM's numbers. Each row has the Windows default,
/// read on a clean install. They apply at once, without restarting the adapter; writing needs administrator.
/// </summary>
public static class NetIpInterface
{
    static readonly string[] OffOn = { "Disabled", "Enabled" };

    /// <summary>
    /// CIM property, Set-NetIPInterface parameter, option words (empty = a number from Min to Max, in steps of Step), Windows default for IPv4 and IPv6
    /// (read on a clean install); V6Only = IPv4 refuses Advertising ("The parameter is incorrect"), and the default route is only advertised with it.
    /// </summary>
    internal readonly record struct Known(string Name, string Label, string SetParam, string[] Words, long Min, long Max, string Default4, string Default6,
        bool V6Only = false, long Step = 1);

    // Left out after a clean-install test: AutomaticMetric (turning it off is refused without a fixed metric in the same call), the DHCPv6
    // Managed/OtherStateful flags (IPv6 refuses them), NeighborDiscoverySupported (a property of the link: Set can't change it),
    // NeighborUnreachabilityDetection (refused on both families), ReachableTime (rerolled by Windows from BaseReachableTime).
    internal static readonly Known[] Rows =
    {
        new("Forwarding", "Forwarding", "Forwarding", OffOn, 0, 0, "Disabled", "Disabled"),
        new("Advertising", "Router Advertising", "Advertising", OffOn, 0, 0, "Disabled", "Disabled", V6Only: true),
        new("AdvertiseDefaultRoute", "Advertise Default Route", "AdvertiseDefaultRoute", OffOn, 0, 0, "Disabled", "Disabled", V6Only: true),
        new("ClampMss", "Clamp MSS", "ClampMss", OffOn, 0, 0, "Disabled", "Disabled"),
        new("EcnMarking", "ECN Marking", "EcnMarking", new[] { "Disabled", "UseEct1", "UseEct0", "AppDecide" }, 0, 0, "AppDecide", "AppDecide"),
        new("IgnoreDefaultRoutes", "Ignore Default Routes", "IgnoreDefaultRoutes", OffOn, 0, 0, "Disabled", "Disabled"),
        new("RouterDiscovery", "Router Discovery", "RouterDiscovery", new[] { "Disabled", "Enabled", "ControlledByDHCP" }, 0, 0, "ControlledByDHCP", "Enabled"),
        new("WeakHostReceive", "Weak Host Receive", "WeakHostReceive", OffOn, 0, 0, "Disabled", "Disabled"),
        new("WeakHostSend", "Weak Host Send", "WeakHostSend", OffOn, 0, 0, "Disabled", "Disabled"),
        new("DirectedMacWolPattern", "Wake On Directed MAC Packet", "DirectedMacWolPattern", OffOn, 0, 0, "Disabled", "Disabled"),
        new("ForceArpNdWolPattern", "Wake On ARP / ND Request", "ForceArpNdWolPattern", OffOn, 0, 0, "Disabled", "Disabled"),
        new("CurrentHopLimit", "Hop Limit (TTL)", "CurrentHopLimit", Array.Empty<string>(), 0, 255, "0", "0"),
        new("NlMtu", "MTU (bytes)", "NlMtuBytes", Array.Empty<string>(), 576, 9216, "1500", "1500"),
        new("BaseReachableTime", "Base Reachable Time (ms)", "BaseReachableTimeMs", Array.Empty<string>(), 1000, 3_600_000, "30000", "30000"),
        // Windows keeps these two in whole half-seconds (1001 reads back 1000, 750 reads 500): only multiples of 500 are offered.
        new("RetransmitTime", "Neighbor Retransmit Time (ms)", "RetransmitTimeMs", Array.Empty<string>(), 500, 60_000, "1000", "1000", Step: 500),
        new("DadTransmits", "Duplicate Address Probes", "DadTransmits", Array.Empty<string>(), 0, 10, "3", "1"),
        new("DadRetransmitTime", "Duplicate Address Probe Interval (ms)", "DadRetransmitTimeMs", Array.Empty<string>(), 500, 60_000, "1000", "1000", Step: 500),
    };

    const string Ns = "root/StandardCimv2";

    /// <summary>PowerShell that prints "IPIF=" + the JSON of the interface rows of the adapter in $a (an MSFT_NetAdapter), raw CIM numbers.</summary>
    internal static string ReadScript =>
        "if ($a) { $ip = @(foreach ($i in (Get-CimInstance -Namespace $ns -ClassName MSFT_NetIPInterface | Where-Object InterfaceIndex -eq $a.InterfaceIndex)) { " +
        "$h = @{ AddressFamily = $i.CimInstanceProperties['AddressFamily'].Value }; foreach ($n in " + string.Join(",", Rows.Select(r => $"'{r.Name}'")) +
        ") { $h[$n] = $i.CimInstanceProperties[$n].Value }; $h }); 'IPIF=' + (ConvertTo-Json -Compress -InputObject $ip) }; ";

    static string Family(int addressFamily) => addressFamily switch { 2 => "ipv4", 23 => "ipv6", _ => "" };

    /// <summary>The rows of the JSON <see cref="ReadScript"/> prints: IPv4 first, then IPv6; a value CIM didn't give is null (unreadable).</summary>
    public static List<NetGlobal> Parse(string json)
    {
        var rows = new List<NetGlobal>();
        try
        {
            using var doc = JsonDocument.Parse(json.Trim() is { Length: > 0 } t ? t.StartsWith('[') ? t : $"[{t}]" : "[]");
            foreach (var e in doc.RootElement.EnumerateArray().OrderBy(e => e.TryGetProperty("AddressFamily", out var f) && f.TryGetInt32(out var n) ? n : 0))
            {
                if (!e.TryGetProperty("AddressFamily", out var af) || !af.TryGetInt32(out var afn) || Family(afn) is not { Length: > 0 } family) continue;
                foreach (var r in Rows.Where(r => family == "ipv6" || !r.V6Only))
                {
                    long? raw = e.TryGetProperty(r.Name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;
                    rows.Add(new NetGlobal($"{family}:{r.Name}", family == "ipv6" ? $"{r.Label} · IPv6" : r.Label, family, r.Words, (int)r.Min, (int)r.Max, Word(r, raw))
                    {
                        Note = Txt.NetIpNote(r.Name),
                        Default = family == "ipv6" ? r.Default6 : r.Default4,
                    });
                }
            }
        }
        catch (JsonException ex) { Log.Warn($"Reading IP interface settings failed: {ex.Message}"); }
        return rows;
    }

    /// <summary>CIM's number as the row's word (or the number itself); null when it isn't one of the row's values.</summary>
    internal static string? Word(Known r, long? raw) =>
        raw is not { } n ? null
        : r.Words.Length == 0 ? n.ToString(CultureInfo.InvariantCulture)
        : n >= 0 && n < r.Words.Length ? r.Words[n] : null;

    public static bool IsKey(string key) => key.StartsWith("ipv4:", StringComparison.Ordinal) || key.StartsWith("ipv6:", StringComparison.Ordinal);

    static Known? Find(string key) => IsKey(key) && Rows.FirstOrDefault(r => r.Name == key[5..]) is { Name: not null } r ? r : null;

    /// <summary>Null if the value is accepted for the row; otherwise the reason.</summary>
    public static string? Problem(string key, string value)
    {
        if (Find(key) is not { } r || r.V6Only && key.StartsWith("ipv4:", StringComparison.Ordinal)) return Txt.NetGlobalUnknown(key);
        if (r.Words.Length > 0) return r.Words.Contains(value) ? null : Txt.NetGlobalNotOption;
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < r.Min || n > r.Max) return Txt.NetGlobalRange((int)r.Min, (int)r.Max);
        return n % r.Step == 0 ? null : Txt.NicStep(r.Step);
    }

    static string PsQuote(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>
    /// The PowerShell that sets each change on the adapter's interface and prints "OK|key|raw number read back" or "ERR|key|message".
    /// Only rows and values that pass <see cref="Problem"/> get here, so nothing typed reaches the script but the adapter's id, quoted.
    /// </summary>
    internal static string SetScript(string instanceId, IReadOnlyList<(string Key, string Value)> changes)
    {
        var steps = string.Join("; ", changes.Select(c =>
        {
            var r = Find(c.Key)!.Value;
            var af = c.Key.StartsWith("ipv6:", StringComparison.Ordinal) ? "IPv6" : "IPv4";
            var afn = af == "IPv6" ? 23 : 2;
            return $"try {{ Set-NetIPInterface -InterfaceIndex $a.InterfaceIndex -AddressFamily {af} -{r.SetParam} {c.Value} -ErrorAction Stop; " +
                   $"$i = Get-CimInstance -Namespace {Ns} -ClassName MSFT_NetIPInterface | Where-Object {{ $_.InterfaceIndex -eq $a.InterfaceIndex -and $_.CimInstanceProperties['AddressFamily'].Value -eq {afn} }} | Select-Object -First 1; " +
                   $"'OK|{c.Key}|' + $i.CimInstanceProperties['{r.Name}'].Value }} catch {{ 'ERR|{c.Key}|' + $_.Exception.Message }}";
        }));
        return $"$a = Get-CimInstance -Namespace {Ns} -ClassName MSFT_NetAdapter | Where-Object PnPDeviceID -eq {PsQuote(instanceId)} | Select-Object -First 1; " +
               $"if (-not $a) {{ 'ERR|*|Adapter not found'; exit 1 }}; {steps}";
    }

    /// <summary>
    /// Sets the changes in one PowerShell call and reads each back; returns one message per change that failed or still reads otherwise
    /// (empty = all set and confirmed).
    /// </summary>
    public static List<string> Set(string instanceId, IReadOnlyList<(string Key, string Value)> changes)
    {
        if (changes.Count == 0) return new();
        foreach (var (key, value) in changes)
            if (Problem(key, value) is { } problem) throw new ArgumentException($"{key}: {problem}");
        if (!Elevation.IsAdmin) throw new InvalidOperationException(Txt.NetGlobalNeedsAdmin);
        var r = ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -NonInteractive -Command \"{SetScript(instanceId, changes).Replace("\"", "\\\"")}\"", TimeSpan.FromSeconds(120));
        return Results(changes, r.Output, r.ExitCode);
    }

    /// <summary>What <see cref="SetScript"/> printed, as one message per change that isn't confirmed (a change with no line is not confirmed).</summary>
    internal static List<string> Results(IReadOnlyList<(string Key, string Value)> changes, string output, int exitCode)
    {
        var lines = output.Split('\n').Select(l => l.Trim().Split('|', 3)).Where(p => p.Length == 3).ToList();
        var errors = new List<string>();
        if (lines.FirstOrDefault(p => p[0] == "ERR" && p[1] == "*") is { } none) { errors.Add(none[2]); return errors; }
        foreach (var (key, value) in changes)
        {
            var label = Find(key)!.Value.Label + (key.StartsWith("ipv6:", StringComparison.Ordinal) ? " · IPv6" : "");
            var line = lines.FirstOrDefault(p => p[1] == key);
            if (line is null) errors.Add(Txt.NetGlobalNotConfirmed(label, value));
            else if (line[0] == "ERR") errors.Add($"{label}: {line[2]}");
            else if (Word(Find(key)!.Value, long.TryParse(line[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null) is not { } read)
                errors.Add(Txt.NetGlobalNotConfirmed(label, value));
            else if (read != value) errors.Add(Txt.NetGlobalStillReports(label, read, value));
            else Log.Info($"Set-NetIPInterface {key} = {value}");
        }
        if (errors.Count == 0 && exitCode != 0 && lines.Count == 0) errors.Add(output.Trim());
        return errors;
    }
}
