using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Network;

/// <summary>
/// Turns what "netsh int tcp|udp show ..." prints and what CIM reports into the English words <see cref="NetGlobals"/> uses ("enabled",
/// "newreno", "300"), without relying on the language of Windows: the CIM values are numbers, the netsh lines are matched by their English
/// label when those are there and otherwise by position (the layout of the validated build, guarded by the line count), and a translated
/// on/off word is understood only through a row whose CIM value says what that word means. Pure functions: the tests feed them text.
/// </summary>
static class NetGlobalsParser
{
    // Number of "label : value" lines of each netsh section on the validated build; another count means another layout: that section is not read by position.
    public const int TcpGlobalLines = 14, UdpGlobalLines = 2, SupplementalLines = 8, IpGlobalLines = 28;

    // The names of the numbers MSFT_NetTCPSetting reports, from the Enum blocks of $PSHOME\Modules\NetTCPIP\MSFT_NetTCPSetting.cdxml
    // (what Get-NetTCPSetting prints); a test compares them with Get-NetTCPSetting for every row.
    internal static readonly string[] AutoTuningLevels = ["disabled", "highlyrestricted", "restricted", "normal", "experimental"];
    internal static readonly string[] OnOffNames = ["disabled", "enabled"];
    internal static readonly string[] TimestampNames = ["disabled", "enabled", "allowed"];
    internal static readonly string[] CongestionProviders = ["default", "newreno", "ctcp", "dctcp", "ledbat", "cubic", "bbr2"];
    // AutoTuningLevelEffective: 0 = Local, 1 = GroupPolicy (which level wins). AutoTuningLevelGroupPolicy also has NotConfigured = 254 and NotChanged = 255.
    internal const int FromGroupPolicy = 1;

    static string? Name(string[] names, JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) && n >= 0 && n < names.Length ? names[n] : null;

    static string? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out var n) ? n.ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// The row of <c>MSFT_NetTCPSetting</c> named Internet (the template netsh's global and supplemental output belongs to: its congestion
    /// provider is the one "show supplemental" prints) as the toolbox's words, by Known key; what is missing or out of range is left out.
    /// </summary>
    public static Dictionary<string, string> FromTcpSetting(string json)
    {
        var values = new Dictionary<string, string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return values;
            JsonElement P(string name) => r.TryGetProperty(name, out var p) ? p : default;
            void Put(string key, string? value) { if (value is not null) values[key] = value; }
            var level = P("AutoTuningLevelLocal");
            // With a group policy in force the effective level is the policy's (netsh prints "Querying active state").
            if (P("AutoTuningLevelEffective") is { ValueKind: JsonValueKind.Number } eff && eff.TryGetInt32(out var from) && from == FromGroupPolicy
                && Name(AutoTuningLevels, P("AutoTuningLevelGroupPolicy")) is not null) level = P("AutoTuningLevelGroupPolicy");
            Put("autotuninglevel", Name(AutoTuningLevels, level));
            Put("ecncapability", Name(OnOffNames, P("EcnCapability")));
            Put("timestamps", Name(TimestampNames, P("Timestamps")));
            Put("initialrto", Number(P("InitialRto")));
            Put("maxsynretransmissions", Number(P("MaxSynRetransmissions")));
            Put("nonsackrttresiliency", Name(OnOffNames, P("NonSackRttResiliency")));
            Put("congestion", Name(CongestionProviders, P("CongestionProvider")));
        }
        catch (JsonException) { /* not JSON: nothing from CIM, netsh is read instead */ }
        return values;
    }

    /// <summary>The lines of a netsh section as "label : value", by label (the English way: only meaningful when the labels are English).</summary>
    public static Dictionary<string, string> ByLabel(string output)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in output.Split('\n'))
        {
            var i = line.IndexOf(':');
            if (i > 0) values[line[..i].Trim()] = line[(i + 1)..].Trim();
        }
        return values;
    }

    /// <summary>
    /// The values of the "label : value" lines under the dashed line, in order. Null (unreadable) when there is no dashed line, a line
    /// there has no colon, or there are not exactly <paramref name="expected"/> of them.
    /// </summary>
    public static List<string>? ByPosition(string output, int expected)
    {
        var lines = output.Split('\n').Select(l => l.Trim()).ToList();
        var dashes = lines.FindIndex(l => l.Length >= 5 && l.All(c => c == '-'));
        if (dashes < 0) return null;
        var values = new List<string>();
        foreach (var line in lines.Skip(dashes + 1))
        {
            if (line.Length == 0) break;
            var i = line.IndexOf(':');
            if (i < 0) return null;
            values.Add(line[(i + 1)..].Trim());
        }
        return values.Count == expected ? values : null;
    }

    static int LinesOf(string protocol) => protocol switch { "tcp" => TcpGlobalLines, "udp" => UdpGlobalLines, _ => SupplementalLines };

    /// <summary>
    /// The current value of every row of <see cref="NetGlobals"/>, by key (null = unreadable). <paramref name="cim"/> holds what CIM said, by key
    /// (words as in the Options); it wins, and it also teaches which translated word means what, so the netsh-only rows can be understood.
    /// <paramref name="forcePosition"/> reads the netsh text by position even when its English labels are there (used by the tests).
    /// </summary>
    public static Dictionary<string, string?> Interpret(string tcp, string udp, string supplemental, IReadOnlyDictionary<string, string> cim, bool forcePosition = false,
        string ipv4 = "", string ipv6 = "")
    {
        var raw = new Dictionary<string, (string? Word, bool ByLabel)>();
        foreach (var (protocol, output) in new[] { ("tcp", tcp), ("udp", udp), ("supp", supplemental) })
        {
            var rows = NetGlobals.Known.Where(k => k.Protocol == protocol).ToList();
            var labels = ByLabel(output);
            if (!forcePosition && rows.Count(k => labels.ContainsKey(k.Label)) * 2 > rows.Count) // most English labels there (an untranslated one like "HyStart" is not enough)
            {
                foreach (var k in rows) raw[k.Key] = (labels.GetValueOrDefault(k.Label), true);
                continue;
            }
            var positional = ByPosition(output, LinesOf(protocol));
            foreach (var k in rows) raw[k.Key] = (positional is null ? null : positional[k.Index], false);
        }

        // Words of this Windows' language, learned from the rows that CIM also answered: "habilitado" + enabled. A word that two rows
        // translate to different things is dropped.
        var words = new Dictionary<string, string?>();
        foreach (var k in NetGlobals.Known)
            if (cim.TryGetValue(k.Key, out var english) && raw.TryGetValue(k.Key, out var r) && r.Word is { Length: > 0 } w)
            {
                var key = w.ToLowerInvariant();
                words[key] = words.TryGetValue(key, out var seen) && seen != english ? null : english;
            }

        // An on/off word of "netsh int ipv4|ipv6 show global": the English word, or one the tcp rows taught; null if neither.
        string? IpWord(string output, NetGlobals.KnownGlobal k)
        {
            var labels = ByLabel(output);
            var w = !forcePosition && labels.TryGetValue(k.Label, out var byLabel) ? byLabel : ByPosition(output, IpGlobalLines)?[k.Index];
            if (w is not { Length: > 0 }) return null;
            var lower = w.ToLowerInvariant();
            return k.Options.Contains(lower) ? lower : words.TryGetValue(lower, out var learned) && learned is not null && k.Options.Contains(learned) ? learned : null;
        }

        var result = new Dictionary<string, string?>();
        foreach (var k in NetGlobals.Known)
        {
            if (k.Protocol == "ip")
            {
                // IPv4 and IPv6 as one row: "disabled" only when both are, unreadable when either is
                var (v4, v6) = (IpWord(ipv4, k), IpWord(ipv6, k));
                result[k.Key] = v4 is null || v6 is null ? null : v4 == "disabled" && v6 == "disabled" ? "disabled" : "enabled";
                continue;
            }
            if (cim.TryGetValue(k.Key, out var fromCim)) { result[k.Key] = fromCim; continue; }
            if (!raw.TryGetValue(k.Key, out var r) || r.Word is not { Length: > 0 } w) { result[k.Key] = null; continue; }
            var lower = w.ToLowerInvariant();
            if (k.Options.Length == 0) // a number
                result[k.Key] = int.TryParse(lower, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n.ToString(CultureInfo.InvariantCulture) : null;
            else if (k.Options.Contains(lower)) result[k.Key] = lower; // the English word
            else if (words.TryGetValue(lower, out var learned) && learned is not null && k.Options.Contains(learned)) result[k.Key] = learned;
            else result[k.Key] = r.ByLabel ? lower : null; // English labels: the word as netsh printed it, as before
        }
        return result;
    }

    /// <summary>
    /// Whether "set global" worked: null, or the reason it did not. The exit code says netsh accepted it, but success is only reported after a
    /// read-back: the value now reported (<paramref name="readBack"/>) must be the one written, except for "default", which Windows may turn into a
    /// concrete state. A read-back that can't be understood (null) is "not confirmed", never success.
    /// </summary>
    public static string? SetProblem(string label, string written, int exitCode, string output, string? readBack)
    {
        if (exitCode != 0) return Txt.NetGlobalFailed(label, output, exitCode);
        if (readBack is null) return Txt.NetGlobalNotConfirmed(label, written);
        if (written != "default" && !string.Equals(readBack, written, StringComparison.OrdinalIgnoreCase)) return Txt.NetGlobalStillReports(label, readBack, written);
        return null;
    }
}
