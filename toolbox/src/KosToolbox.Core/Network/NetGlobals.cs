using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Network;

/// <summary>
/// A global TCP/UDP netsh parameter. Empty <see cref="Options"/> = a number (Min–Max). <see cref="Value"/> is what
/// "netsh int tcp/udp show global" currently reports (null if it couldn't be read).
/// </summary>
public sealed record NetGlobal(string Key, string Label, string Protocol, IReadOnlyList<string> Options, int Min, int Max, string? Value)
{
    public bool IsNumber => Options.Count == 0;
    /// <summary>A short line shown under the row (when to use it), or null.</summary>
    public string? Note { get; init; }
    /// <summary>The Windows default to go back to ("" = no saved value), or null when the row has none to offer.</summary>
    public string? Default { get; init; }
}

/// <summary>A protocol/service bound to the adapter (the connection's "Properties" list in Windows).</summary>
public sealed record NetBinding(string ComponentId, string DisplayName, bool Enabled);

/// <summary>
/// Global TCP/UDP parameters (netsh int tcp/udp set global) and the adapter's bindings (Enable/Disable-NetAdapterBinding).
/// Writing needs administrator (the toolbox runs elevated); the accepted values are a fixed list defined here.
/// </summary>
public static class NetGlobals
{
    static readonly string[] OnOff = { "enabled", "disabled" };

    /// <summary>One row: <see cref="Label"/> is netsh's English label, <see cref="Index"/> its position in the section on the validated build (0 for the PowerShell ones).</summary>
    internal readonly record struct KnownGlobal(string Key, string Label, string Protocol, string[] Options, int Min, int Max, int Index, string? Note = null);

    // Exact label in netsh's English output (and its position in the section) -> "set global" parameter.
    internal static readonly KnownGlobal[] Known =
    {
        new("rss", "Receive-Side Scaling State", "tcp", OnOff, 0, 0, 0),
        new("autotuninglevel", "Receive Window Auto-Tuning Level", "tcp", new[] { "disabled", "highlyrestricted", "restricted", "normal", "experimental" }, 0, 0, 1),
        // The supplemental "internet" template (set global's "Add-On Congestion Control Provider", tcp row 2, no longer applies on Windows 10/11).
        new("congestion", "Congestion Control Provider", "supp", new[] { "cubic", "newreno", "ctcp", "dctcp", "bbr2", "default" }, 0, 0, 2),
        // "netsh int ipv4|ipv6 set global loopbacklargemtu": both at once (localhost uses either); reads "enabled" unless both are disabled.
        new("loopbacklargemtu", "Loopback Large Mtu", "ip", OnOff, 0, 0, 17, Txt.LoopbackLargeMtuNote),
        new("ecncapability", "ECN Capability", "tcp", new[] { "enabled", "disabled", "default" }, 0, 0, 3),
        new("timestamps", "RFC 1323 Timestamps", "tcp", new[] { "enabled", "disabled", "allowed", "default" }, 0, 0, 4),
        new("initialrto", "Initial RTO", "tcp", Array.Empty<string>(), 300, 3000, 5),
        new("rsc", "Receive Segment Coalescing State", "tcp", OnOff, 0, 0, 6),
        new("nonsackrttresiliency", "Non Sack Rtt Resiliency", "tcp", OnOff, 0, 0, 7),
        new("maxsynretransmissions", "Max SYN Retransmissions", "tcp", Array.Empty<string>(), 2, 8, 8),
        new("fastopen", "Fast Open", "tcp", OnOff, 0, 0, 9),
        new("fastopenfallback", "Fast Open Fallback", "tcp", OnOff, 0, 0, 10),
        new("hystart", "HyStart", "tcp", OnOff, 0, 0, 11),
        new("prr", "Proportional Rate Reduction", "tcp", OnOff, 0, 0, 12),
        new("pacingprofile", "Pacing Profile", "tcp", new[] { "off", "initialwindow", "slowstart", "always", "default" }, 0, 0, 13),
        new("uro", "Receive Offload State", "udp", OnOff, 0, 0, 0),
        new("uso", "Send Offload State", "udp", OnOff, 0, 0, 1),
        // Set-NetOffloadGlobalSetting (PowerShell).
        new("taskoffload", "Task Offload", "offload", OnOff, 0, 0, 0),
        new("packetcoalescingfilter", "Packet Coalescing Filter", "offload", OnOff, 0, 0, 0),
        new("networkdirect", "NetworkDirect (RDMA)", "offload", OnOff, 0, 0, 0),
        // NetworkDirectAcrossIPSubnets is left out: on client Windows, Set answers "available on servers only".
    };

    /// <summary>Row key -> property of MSFT_NetOffloadGlobalSetting, for what CIM can say about a row (rss and rsc are the same state netsh shows).</summary>
    static readonly Dictionary<string, string> CimOffloadProperties = new()
    {
        ["rss"] = "ReceiveSideScaling", ["rsc"] = "ReceiveSegmentCoalescing",
        ["taskoffload"] = "TaskOffload", ["packetcoalescingfilter"] = "PacketCoalescingFilter", ["networkdirect"] = "NetworkDirect",
    };

    /// <summary>Parameter name in Set-NetOffloadGlobalSetting.</summary>
    static readonly Dictionary<string, string> OffloadNames = new()
    {
        ["taskoffload"] = "TaskOffload", ["packetcoalescingfilter"] = "PacketCoalescingFilter", ["networkdirect"] = "NetworkDirect",
    };

    /// <summary>Only the PowerShell error message (without "At line:1 char:1" and the rest of the report).</summary>
    static string PsError(string output) =>
        output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("At line", StringComparison.OrdinalIgnoreCase) && !l.StartsWith('+'))
            is { } first && first.Contains(" : ") ? first[(first.IndexOf(" : ", StringComparison.Ordinal) + 3)..] : output.Trim();

    static string Netsh => Path.Combine(Environment.SystemDirectory, "netsh.exe");
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>
    /// Reads everything at once, in parallel: the three "netsh … show" calls and a single PowerShell call with the TCP settings, the
    /// global offloads and the adapter's bindings (starting PowerShell is the slowest part). CIM answers in numbers, so what it knows is
    /// read from it; the rest comes from the netsh text by label or, on a Windows in another language, by position
    /// (<see cref="NetGlobalsParser"/>): a row that can't be understood has a null value. Without <paramref name="instanceId"/>,
    /// bindings are not read.
    /// </summary>
    public static async Task<(List<NetGlobal> Globals, List<NetBinding> Bindings)> ReadAllAsync(string? instanceId)
    {
        // CIM directly instead of Get-NetAdapter/Get-NetOffloadGlobalSetting: loading the NetAdapter module costs ~1.5 s.
        // In the CIM class the offloads are numbers (0 = Disabled, 1 = Enabled).
        var bindingsScript = instanceId is null ? "" :
            $"$a = Get-CimInstance -Namespace $ns -ClassName MSFT_NetAdapter | Where-Object PnPDeviceID -eq {PsQuote(instanceId)} | Select-Object -First 1; " +
            "if ($a) { 'BINDINGS=' + (Get-CimInstance -Namespace $ns -ClassName MSFT_NetAdapterBindingSettingData | Where-Object Name -eq $a.Name | Select-Object ComponentID,DisplayName,Enabled | ConvertTo-Json -Compress) }; " +
            NetIpInterface.ReadScript;
        // The Internet row of MSFT_NetTCPSetting is the template netsh's global and supplemental output shows (see NetGlobalsParser.FromTcpSetting).
        // CimInstanceProperties gives the number itself even in a session where the NetTCPIP module has turned the enums into names.
        const string tcpScript = "$t = Get-CimInstance -Namespace $ns -ClassName MSFT_NetTCPSetting | Where-Object SettingName -eq 'Internet' | Select-Object -First 1; " +
            "if ($t) { $h = @{}; foreach ($n in 'AutoTuningLevelLocal','AutoTuningLevelEffective','AutoTuningLevelGroupPolicy','EcnCapability','Timestamps','InitialRto'," +
            "'MaxSynRetransmissions','NonSackRttResiliency','CongestionProvider') { $h[$n] = $t.CimInstanceProperties[$n].Value }; 'TCP=' + (ConvertTo-Json -Compress -InputObject $h) }; ";
        var psScript = "$ns = 'root/StandardCimv2'; $o = Get-CimInstance -Namespace $ns -ClassName MSFT_NetOffloadGlobalSetting; " +
                       string.Join("; ", CimOffloadProperties.Values.Select(n => $"'{n}=' + ('Disabled','Enabled')[$o.{n}]")) + "; " + tcpScript + bindingsScript;
        var tasks = new[]
        {
            ProcessRunner.RunAsync(Netsh, "int tcp show global", timeout: TimeSpan.FromSeconds(15)),
            ProcessRunner.RunAsync(Netsh, "int udp show global", timeout: TimeSpan.FromSeconds(15)),
            ProcessRunner.RunAsync(Netsh, "int tcp show supplemental", timeout: TimeSpan.FromSeconds(15)), // default template: "internet"
            ProcessRunner.RunAsync(PowerShell, $"-NoProfile -NonInteractive -Command \"{psScript.Replace("\"", "\\\"")}\"", timeout: TimeSpan.FromSeconds(45)),
            ProcessRunner.RunAsync(Netsh, "int ipv4 show global", timeout: TimeSpan.FromSeconds(15)),
            ProcessRunner.RunAsync(Netsh, "int ipv6 show global", timeout: TimeSpan.FromSeconds(15)),
        };
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var cim = new Dictionary<string, string>();
        var bindings = new List<NetBinding>();
        var interfaceRows = new List<NetGlobal>();
        foreach (var line in results[3].Output.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("BINDINGS=", StringComparison.Ordinal)) bindings = ParseBindings(line["BINDINGS=".Length..]);
            else if (line.StartsWith("IPIF=", StringComparison.Ordinal)) interfaceRows = NetIpInterface.Parse(line["IPIF=".Length..]);
            else if (line.StartsWith("TCP=", StringComparison.Ordinal))
                foreach (var (key, value) in NetGlobalsParser.FromTcpSetting(line["TCP=".Length..])) cim[key] = value;
            else if (line.Split('=', 2) is [var name, var value] && CimOffloadProperties.FirstOrDefault(o => o.Value == name.Trim()).Key is { } key
                     && value.Trim().ToLowerInvariant() is "enabled" or "disabled")
                cim[key] = value.Trim().ToLowerInvariant();
        }
        var current = NetGlobalsParser.Interpret(results[0].Output, results[1].Output, results[2].Output, cim, ipv4: results[4].Output, ipv6: results[5].Output);
        var globals = Known.Select(k => new NetGlobal(k.Key, k.Label, k.Protocol, k.Options, k.Min, k.Max, current.GetValueOrDefault(k.Key)) { Note = k.Note }).ToList();
        // The adapter's own IPv4/IPv6 rows come last (protocol "ipv4"/"ipv6"); without an adapter there are none.
        return (globals.Concat(interfaceRows).ToList(), bindings);
    }

    static List<NetBinding> ParseBindings(string json)
    {
        json = json.Trim();
        if (json.Length == 0) return new();
        try
        {
            using var doc = JsonDocument.Parse(json.StartsWith('[') ? json : $"[{json}]");
            return doc.RootElement.EnumerateArray().Select(e => new NetBinding(
                    e.GetProperty("ComponentID").GetString() ?? "", e.GetProperty("DisplayName").GetString() ?? "", e.GetProperty("Enabled").GetBoolean()))
                .Where(b => b.ComponentId.Length > 0).ToList();
        }
        catch (JsonException ex) { Log.Warn($"Reading adapter bindings failed: {ex.Message}"); return new(); }
    }

    /// <summary>Null if the value is accepted for the parameter; otherwise the reason.</summary>
    public static string? Problem(string key, string value)
    {
        if (NetWinsock.IsKey(key)) return NetWinsock.Problem(key, value);
        if (NetIpInterface.IsKey(key)) return NetIpInterface.Problem(key, value);
        if (Known.FirstOrDefault(k => k.Key == key) is not { Key: not null } k) return Txt.NetGlobalUnknown(key);
        if (k.Options.Length > 0) return k.Options.Contains(value) ? null : Txt.NetGlobalNotOption;
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= k.Min && n <= k.Max ? null : Txt.NetGlobalRange(k.Min, k.Max);
    }

    /// <summary>netsh int tcp|udp set global key=value (only parameters and values from the list).</summary>
    public static void Set(string key, string value)
    {
        if (NetWinsock.IsKey(key)) { NetWinsock.Set(key, value); return; }
        if (Problem(key, value) is { } problem) throw new ArgumentException(problem);
        if (!Elevation.IsAdmin) throw new InvalidOperationException(Txt.NetGlobalNeedsAdmin);
        var k = Known.First(x => x.Key == key);
        if (k.Protocol == "offload")
        {
            // Values from the fixed list: Enabled/Disabled/Allowed/Blocked with a capital first letter.
            var pretty = char.ToUpperInvariant(value[0]) + value[1..];
            var ps = ProcessRunner.Run(PowerShell, $"-NoProfile -NonInteractive -Command \"Set-NetOffloadGlobalSetting -{OffloadNames[key]} {pretty} -ErrorAction Stop\"", TimeSpan.FromSeconds(60));
            if (ps.ExitCode != 0) throw new InvalidOperationException($"{k.Label}: {PsError(ps.Output)}");
            Log.Info($"Set-NetOffloadGlobalSetting -{OffloadNames[key]} {pretty}");
            return;
        }
        var args = k.Protocol switch
        {
            "supp" => $"int tcp set supplemental template=internet congestionprovider={value}",
            "ip" => $"int ipv4 set global {key}={value}",
            _ => $"int {k.Protocol} set global {key}={value}",
        };
        var r = ProcessRunner.Run(Netsh, args, TimeSpan.FromSeconds(20));
        // An "ip" row is IPv4 and IPv6 together: IPv6 only after IPv4 took it; the read-back below checks both.
        if (k.Protocol == "ip" && r.ExitCode == 0)
        {
            args = $"int ipv6 set global {key}={value}";
            r = ProcessRunner.Run(Netsh, args, TimeSpan.FromSeconds(20));
        }
        // The exit code says whether netsh accepted it (its confirmation text is in the language of Windows); then the new state is read back.
        var readBack = r.ExitCode == 0 ? ReadBack(k) : null;
        if (NetGlobalsParser.SetProblem(k.Label, value, r.ExitCode, r.Output, readBack) is { } failure) throw new InvalidOperationException(failure);
        Log.Info($"netsh {args}");
    }

    /// <summary>
    /// What Windows reports for a row now, read the way the page reads it (CIM first, the netsh text with the words CIM teaches), so a Windows in
    /// another language is understood too; null when that still can't be understood or the read fails.
    /// </summary>
    static string? ReadBack(KnownGlobal k)
    {
        try { return ReadAllAsync(null).GetAwaiter().GetResult().Globals.FirstOrDefault(g => g.Key == k.Key)?.Value; }
        catch (Exception e) { Log.Warn($"Reading {k.Label} back failed: {e.Message}"); return null; }
    }

    // ---------- bindings ----------

    static string PsQuote(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>
    /// Enables/disables several bindings in a single PowerShell call (each call takes ~2 s to start). Returns the errors per
    /// component (empty = all good).
    /// </summary>
    public static List<string> SetBindings(string instanceId, IReadOnlyList<(string ComponentId, bool Enabled)> changes)
    {
        if (changes.Count == 0) return new();
        if (!Elevation.IsAdmin) throw new InvalidOperationException(Txt.NetBindingsNeedAdmin);
        foreach (var (id, _) in changes)
            if (id.Length == 0 || id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))) throw new ArgumentException($"Invalid component: {id}");
        var steps = string.Join("; ", changes.Select(c =>
            $"try {{ {(c.Enabled ? "Enable" : "Disable")}-NetAdapterBinding -Name $a.Name -ComponentID {c.ComponentId} -ErrorAction Stop; 'OK|{c.ComponentId}' }} " +
            $"catch {{ 'ERR|{c.ComponentId}|' + $_.Exception.Message }}"));
        var script = $"$a = Get-NetAdapter | Where-Object PnPDeviceID -eq {PsQuote(instanceId)} | Select-Object -First 1; " +
                     $"if (-not $a) {{ 'ERR|*|Adapter not found'; exit 1 }}; {steps}";
        var r = ProcessRunner.Run(PowerShell, $"-NoProfile -NonInteractive -Command \"{script.Replace("\"", "\\\"")}\"", TimeSpan.FromSeconds(120));
        var errors = new List<string>();
        foreach (var line in r.Output.Split('\n').Select(l => l.Trim()))
        {
            var parts = line.Split('|', 3);
            if (parts is ["OK", var ok]) Log.Info($"Network binding {ok} on {instanceId}: {(changes.First(c => c.ComponentId == ok).Enabled ? "on" : "off")}");
            else if (parts is ["ERR", var id, var message]) errors.Add($"{id}: {message}");
        }
        if (errors.Count == 0 && r.ExitCode != 0) errors.Add(PsError(r.Output));
        return errors;
    }
}
