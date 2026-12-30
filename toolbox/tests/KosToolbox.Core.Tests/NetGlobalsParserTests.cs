using System.Diagnostics;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Network;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The Network page's TCP/UDP rows must read the same values on a Windows in another language: CIM gives numbers, netsh text is matched by its
/// English labels or else by position, and a translated on/off word is understood only through a row CIM also answered.
/// </summary>
public class NetGlobalsParserTests
{
    // Real output of `netsh int tcp show global`, `int udp show global`, `int tcp show supplemental` on the audit machine (English Windows 11,
    // trailing spaces as netsh prints them).
    const string EnTcp = "\r\nQuerying active state...\r\n\r\nTCP Global Parameters\r\n----------------------------------------------\r\n" +
        "Receive-Side Scaling State          : enabled \r\nReceive Window Auto-Tuning Level    : disabled \r\nAdd-On Congestion Control Provider  : default \r\n" +
        "ECN Capability                      : enabled \r\nRFC 1323 Timestamps                 : disabled \r\nInitial RTO                         : 300 \r\n" +
        "Receive Segment Coalescing State    : enabled \r\nNon Sack Rtt Resiliency             : enabled \r\nMax SYN Retransmissions             : 2 \r\n" +
        "Fast Open                           : enabled \r\nFast Open Fallback                  : disabled \r\nHyStart                             : disabled \r\n" +
        "Proportional Rate Reduction         : enabled \r\nPacing Profile                      : off \r\n\r\n";
    const string EnUdp = "\r\nQuerying active state...\r\n\r\nUDP Global Parameters\r\n----------------------------------------------\r\n" +
        "Receive Offload State               : enabled \r\nSend Offload State                  : enabled \r\n\r\n";
    const string EnSupp = "\r\nThe TCP global default template is internet\r\n\r\nTCP Supplemental Parameters\r\n----------------------------------------------\r\n" +
        "Minimum RTO (msec)                  : 300 \r\nInitial Congestion Window (MSS)     : 10 \r\nCongestion Control Provider         : newreno \r\n" +
        "Enable Congestion Window Restart    : disabled \r\nDelayed ACK timeout (msec)          : 40 \r\nDelayed ACK frequency               : 2 \r\n" +
        "Enable RACK                         : enabled \r\nEnable Tail Loss Probe              : enabled \r\n\r\n" +
        "Please use the 'netsh int tcp show supplementalports' and \r\n'netsh int tcp show supplementalsubnets' commands to view active filters.\r\n";

    // SYNTHETIC: the same lines with Portuguese labels and on/off words, written from the audit's examples ("Endereço IP", "Conectado"), NOT captured
    // from a Portuguese Windows. The technical words (newreno, off) are left as they are; the pacing value is translated, which nothing can resolve.
    const string PtTcp = "\r\nConsultando estado ativo...\r\n\r\nParâmetros Globais de TCP\r\n----------------------------------------------\r\n" +
        "Estado de Escalonamento Lateral de Recepção : habilitado \r\nNível de Ajuste Automático da Janela : desabilitado \r\nProvedor de Controle de Congestionamento : padrão \r\n" +
        "Capacidade de ECN                   : habilitado \r\nCarimbos de Data/Hora RFC 1323      : desabilitado \r\nRTO Inicial                         : 300 \r\n" +
        "Estado de Coalescência de Segmentos : habilitado \r\nResiliência de RTT Não Sack         : habilitado \r\nMáximo de Retransmissões SYN        : 2 \r\n" +
        "Abertura Rápida                     : habilitado \r\nFallback da Abertura Rápida         : desabilitado \r\nHyStart                             : desabilitado \r\n" +
        "Redução Proporcional de Taxa        : habilitado \r\nPerfil de Pacing                    : desativado \r\n\r\n";
    const string PtUdp = "\r\nConsultando estado ativo...\r\n\r\nParâmetros Globais de UDP\r\n----------------------------------------------\r\n" +
        "Estado de Descarga de Recepção      : habilitado \r\nEstado de Descarga de Envio         : habilitado \r\n\r\n";
    const string PtSupp = "\r\nO modelo padrão global de TCP é internet\r\n\r\nParâmetros Suplementares de TCP\r\n----------------------------------------------\r\n" +
        "RTO mínimo (ms)                     : 300 \r\nJanela de congestionamento inicial (MSS) : 10 \r\nProvedor de Controle de Congestionamento : newreno \r\n" +
        "Reinício da janela de congestionamento : desabilitado \r\nTempo limite de ACK atrasado (ms) : 40 \r\nFrequência de ACK atrasado : 2 \r\n" +
        "Habilitar RACK                      : habilitado \r\nHabilitar Tail Loss Probe           : habilitado \r\n\r\n" +
        "Use os comandos 'netsh int tcp show supplementalports' e \r\n'netsh int tcp show supplementalsubnets' para exibir os filtros ativos.\r\n";

    /// <summary>What CIM says on the audit machine for those rows (the Internet row of MSFT_NetTCPSetting and the global offloads).</summary>
    static Dictionary<string, string> Cim() => new()
    {
        ["rss"] = "enabled", ["rsc"] = "enabled", ["autotuninglevel"] = "disabled", ["ecncapability"] = "enabled", ["timestamps"] = "disabled",
        ["initialrto"] = "300", ["maxsynretransmissions"] = "2", ["nonsackrttresiliency"] = "enabled", ["congestion"] = "newreno",
    };

    static readonly Dictionary<string, string?> Expected = new()
    {
        ["rss"] = "enabled", ["autotuninglevel"] = "disabled", ["congestion"] = "newreno", ["ecncapability"] = "enabled", ["timestamps"] = "disabled",
        ["initialrto"] = "300", ["rsc"] = "enabled", ["nonsackrttresiliency"] = "enabled", ["maxsynretransmissions"] = "2", ["fastopen"] = "enabled",
        ["fastopenfallback"] = "disabled", ["hystart"] = "disabled", ["prr"] = "enabled", ["pacingprofile"] = "off", ["uro"] = "enabled", ["uso"] = "enabled",
        ["taskoffload"] = null, ["packetcoalescingfilter"] = null, ["networkdirect"] = null, // PowerShell only
        ["loopbacklargemtu"] = null, // its own netsh sections (int ipv4|ipv6 show global), not given here
    };

    // The "General Global Parameters" of `netsh int ipv4|ipv6 show global` on the audit machine (English Windows 11 26200), in netsh's order;
    // only "Loopback Large Mtu" (line 18) varies here. A translated copy swaps the on/off words the way PtTcp does.
    static string IpSection(string loopback, bool portuguese = false)
    {
        string On(bool on) => portuguese ? on ? "habilitado" : "desabilitado" : on ? "enabled" : "disabled";
        var rows = new (string Label, string Value)[]
        {
            ("Default Hop Limit", "128 hops"), ("Neighbor Cache Limit", "256 entries per interface"), ("Route Cache Limit", "4096 entries per compartment"),
            ("Reassembly Limit", "133769504 bytes"), ("ICMP Redirects", On(true)), ("Source Routing Behavior", "dontforward"), ("Task Offload", On(true)),
            ("Dhcp Media Sense", On(true)), ("Media Sense Logging", On(false)), ("MLD Level", "all"), ("MLD Version", "version3"), ("Multicast Forwarding", On(false)),
            ("Group Forwarded Fragments", On(false)), ("Randomize Identifiers", On(true)), ("Address Mask Reply", On(false)), ("Minimum Mtu", "576"),
            ("Flow Label", On(false)), ("Loopback Large Mtu", loopback), ("Loopback Worker Count", "1"), ("Loopback Execution Mode", "inline"),
            ("Source Based ECMP", On(true)), ("Reassembly Out Of Order Limit", "32 fragments"), ("Multiple ARP Announcements", On(true)), ("SLAAC Privacy Level", "1"),
            ("SLAAC DAD Attempts", "4294967294"), ("Route Policies", On(false)), ("Recursive Reassembly", On(false)), ("ICMP Jumbograms", On(false)),
        };
        var label = (string l) => portuguese ? "Parâmetro " + l.Length : l; // translated labels: none is the English one
        return "\r\nQuerying active state...\r\n\r\nGeneral Global Parameters\r\n---------------------------------------------\r\n" +
               string.Concat(rows.Select(r => $"{label(r.Label),-36}: {r.Value}\r\n")) +
               "\r\nCurrent Global Statistics\r\n---------------------------------------------\r\nNumber of Compartments              : 1\r\n";
    }

    [Theory]
    [InlineData("enabled", "enabled", "enabled")]
    [InlineData("disabled", "disabled", "disabled")]
    [InlineData("disabled", "enabled", "enabled")]   // localhost over IPv6 still has the large MTU: not "disabled"
    [InlineData("enabled", "disabled", "enabled")]
    public void LoopbackLargeMtuIsDisabledOnlyWhenIpv4AndIpv6Are(string v4, string v6, string expected)
    {
        foreach (var position in new[] { false, true })
            Assert.Equal(expected, NetGlobalsParser.Interpret(EnTcp, EnUdp, EnSupp, new Dictionary<string, string>(), position, IpSection(v4), IpSection(v6))["loopbacklargemtu"]);
        // a translated Windows: by position, with the words the tcp rows taught through CIM
        string Pt(string v) => v == "enabled" ? "habilitado" : "desabilitado";
        Assert.Equal(expected, NetGlobalsParser.Interpret(PtTcp, PtUdp, PtSupp, Cim(), ipv4: IpSection(Pt(v4), true), ipv6: IpSection(Pt(v6), true))["loopbacklargemtu"]);
    }

    [Fact]
    public void LoopbackLargeMtuIsNotGuessed()
    {
        // one section unreadable (another line count, translated) or a word nothing taught: unreadable, never "enabled"
        var shortPt = WithoutLine(IpSection("desabilitado", true), "Parâmetro 9 "); // "MLD Level" (9 letters): 27 lines now
        Assert.NotEqual(IpSection("desabilitado", true), shortPt);
        Assert.Null(NetGlobalsParser.Interpret(PtTcp, PtUdp, PtSupp, Cim(), ipv4: shortPt, ipv6: IpSection("desabilitado", true))["loopbacklargemtu"]);
        Assert.Null(NetGlobalsParser.Interpret(PtTcp, PtUdp, PtSupp, new Dictionary<string, string>(), ipv4: IpSection("desabilitado", true), ipv6: IpSection("desabilitado", true))["loopbacklargemtu"]);
        Assert.Null(NetGlobalsParser.Interpret(EnTcp, EnUdp, EnSupp, new Dictionary<string, string>(), ipv4: IpSection("disabled"), ipv6: "")["loopbacklargemtu"]);
        var row = NetGlobals.Known.Single(k => k.Key == "loopbacklargemtu");
        Assert.StartsWith("Recommended when BBR2 is enabled", row.Note);
        Assert.Null(NetGlobals.Problem("loopbacklargemtu", "disabled"));
        Assert.NotNull(NetGlobals.Problem("loopbacklargemtu", "off"));
        // right below the congestion provider (the BBR2 row)
        Assert.Equal(Array.FindIndex(NetGlobals.Known, k => k.Key == "congestion") + 1, Array.FindIndex(NetGlobals.Known, k => k.Key == "loopbacklargemtu"));
    }

    static void Same(IReadOnlyDictionary<string, string?> expected, IReadOnlyDictionary<string, string?> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        foreach (var (key, value) in expected) Assert.True(actual[key] == value, $"{key}: expected {value ?? "(unreadable)"}, got {actual[key] ?? "(unreadable)"}");
    }

    static string WithoutLine(string section, string startsWith) =>
        string.Join("\r\n", section.Split("\r\n").Where(l => !l.StartsWith(startsWith, StringComparison.Ordinal)));

    [Fact]
    public void EnglishOutputGivesTheValuesTheLabelParserGave() =>
        Same(Expected, NetGlobalsParser.Interpret(EnTcp, EnUdp, EnSupp, new Dictionary<string, string>()));

    [Fact]
    public void EnglishOutputReadByPositionGivesTheSameValues() =>
        Same(Expected, NetGlobalsParser.Interpret(EnTcp, EnUdp, EnSupp, new Dictionary<string, string>(), forcePosition: true));

    [Fact]
    public void CimWinsOverTheNetshText()
    {
        var cim = Cim(); cim["ecncapability"] = "disabled"; cim["initialrto"] = "1000";
        var got = NetGlobalsParser.Interpret(EnTcp, EnUdp, EnSupp, cim);
        Assert.Equal("disabled", got["ecncapability"]);
        Assert.Equal("1000", got["initialrto"]);
        Assert.Equal("enabled", got["fastopen"]); // not in CIM: netsh text
    }

    [Fact]
    public void PortugueseOutputWithCimGivesTheSameValuesExceptTheTranslatedPacingWord()
    {
        var expected = new Dictionary<string, string?>(Expected) { ["pacingprofile"] = null };
        // the netsh-only rows (fastopen, fastopenfallback, hystart, prr, uro, uso) are understood through the words the CIM rows teach
        Same(expected, NetGlobalsParser.Interpret(PtTcp, PtUdp, PtSupp, Cim()));
    }

    [Fact]
    public void PortugueseOutputWithoutCimIsNotGuessed()
    {
        var got = NetGlobalsParser.Interpret(PtTcp, PtUdp, PtSupp, new Dictionary<string, string>());
        foreach (var key in new[] { "rss", "autotuninglevel", "ecncapability", "timestamps", "rsc", "nonsackrttresiliency", "fastopen", "fastopenfallback", "hystart", "prr", "pacingprofile", "uro", "uso" })
            Assert.Null(got[key]);
        // numbers and the technical word of the congestion provider need no dictionary
        Assert.Equal("300", got["initialrto"]);
        Assert.Equal("2", got["maxsynretransmissions"]);
        Assert.Equal("newreno", got["congestion"]);
    }

    [Fact]
    public void ASectionWithAnotherLineCountIsNotReadByPosition()
    {
        var shortTcp = WithoutLine(PtTcp, "Perfil de Pacing");
        var got = NetGlobalsParser.Interpret(shortTcp, PtUdp, PtSupp, Cim());
        Assert.Null(got["fastopen"]); Assert.Null(got["hystart"]); Assert.Null(got["prr"]); // the tcp section is unreadable...
        Assert.Equal("enabled", got["rss"]); Assert.Equal("300", got["initialrto"]); // ...but CIM still answers its rows
        Assert.Null(got["uro"]); // the udp section is intact, but its translated word was only learned from the tcp rows, now unreadable
        // the same for English text read by position
        var shortEn = NetGlobalsParser.Interpret(WithoutLine(EnTcp, "Pacing Profile"), EnUdp, EnSupp, new Dictionary<string, string>(), forcePosition: true);
        Assert.Null(shortEn["fastopen"]);
        Assert.Equal("enabled", shortEn["uro"]);
        // no dashed line, or a line without a colon under it
        Assert.Null(NetGlobalsParser.ByPosition("nothing here", 2));
        Assert.Null(NetGlobalsParser.ByPosition("----------\r\nA : 1\r\nno colon\r\n", 2));
        Assert.Equal(["1", "2"], NetGlobalsParser.ByPosition("x\r\n----------\r\nA : 1 \r\nB : 2\r\n\r\nfooter : not counted\r\n", 2));
    }

    [Fact]
    public void AWordThatTwoRowsTranslateDifferentlyIsNotLearned()
    {
        // SYNTHETIC: rss says "x" is enabled and ecn says "x" is disabled -> "x" means nothing, so the netsh-only row that says "x" is unreadable
        var tcp = PtTcp.Replace("Estado de Escalonamento Lateral de Recepção : habilitado", "Estado de Escalonamento Lateral de Recepção : xx")
                       .Replace("Capacidade de ECN                   : habilitado", "Capacidade de ECN                   : xx")
                       .Replace("Abertura Rápida                     : habilitado", "Abertura Rápida                     : xx");
        var cim = Cim(); cim["ecncapability"] = "disabled";
        var got = NetGlobalsParser.Interpret(tcp, PtUdp, PtSupp, cim);
        Assert.Null(got["fastopen"]);
        Assert.Equal("enabled", got["rss"]); // CIM still wins for its own rows
    }

    [Fact]
    public void TcpSettingNumbersBecomeTheToolboxWords()
    {
        var got = NetGlobalsParser.FromTcpSetting("{\"AutoTuningLevelLocal\":3,\"AutoTuningLevelEffective\":0,\"AutoTuningLevelGroupPolicy\":254,\"EcnCapability\":1,\"Timestamps\":2," +
                                                  "\"InitialRto\":300,\"MaxSynRetransmissions\":2,\"NonSackRttResiliency\":0,\"CongestionProvider\":5}");
        Assert.Equal("normal", got["autotuninglevel"]); Assert.Equal("enabled", got["ecncapability"]); Assert.Equal("allowed", got["timestamps"]);
        Assert.Equal("300", got["initialrto"]); Assert.Equal("2", got["maxsynretransmissions"]); Assert.Equal("disabled", got["nonsackrttresiliency"]);
        Assert.Equal("cubic", got["congestion"]);
        // a group policy decides the effective level
        Assert.Equal("restricted", NetGlobalsParser.FromTcpSetting("{\"AutoTuningLevelLocal\":3,\"AutoTuningLevelEffective\":1,\"AutoTuningLevelGroupPolicy\":2}")["autotuninglevel"]);
        // out of range, null, not JSON: left out
        var odd = NetGlobalsParser.FromTcpSetting("{\"AutoTuningLevelLocal\":99,\"EcnCapability\":null,\"CongestionProvider\":200}");
        Assert.Empty(odd);
        Assert.Empty(NetGlobalsParser.FromTcpSetting("not json"));
        Assert.Empty(NetGlobalsParser.FromTcpSetting("[1,2]"));
    }

    [Fact]
    public async Task TheNumberTablesAreTheOnesGetNetTCPSettingPrintsForEveryRow()
    {
        if (!OperatingSystem.IsWindows()) return;
        // For every row of MSFT_NetTCPSetting: the number CIM reports and the enum name Get-NetTCPSetting prints (from the module's own cdxml).
        const string script =
            "foreach ($c in Get-CimInstance -Namespace root/StandardCimv2 -ClassName MSFT_NetTCPSetting) { $s = Get-NetTCPSetting -SettingName $c.SettingName; " +
            "foreach ($p in 'AutoTuningLevelLocal','EcnCapability','Timestamps','NonSackRttResiliency','CongestionProvider') { if ($null -ne $c.CimInstanceProperties[$p].Value) { \"$p|$($c.CimInstanceProperties[$p].Value)|$($s.$p)\" } } }";
        // ProcessRunner drains both streams and has a time limit: reading one stream to its end and then the other deadlocks once
        // the second fills its pipe (errors from a CIM that isn't answering), and that hung the whole run.
        var r = await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script))}", timeout: TimeSpan.FromMinutes(2));
        var output = r.Output;
        Assert.False(r.TimedOut, output);
        var tables = new Dictionary<string, string[]>
        {
            ["AutoTuningLevelLocal"] = NetGlobalsParser.AutoTuningLevels, ["EcnCapability"] = NetGlobalsParser.OnOffNames, ["Timestamps"] = NetGlobalsParser.TimestampNames,
            ["NonSackRttResiliency"] = NetGlobalsParser.OnOffNames, ["CongestionProvider"] = NetGlobalsParser.CongestionProviders,
        };
        var compared = 0;
        foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split('|');
            if (p.Length != 3 || !tables.TryGetValue(p[0], out var names)) continue;
            Assert.True(int.Parse(p[1]) < names.Length, $"{p[0]} = {p[1]} is outside the table");
            Assert.Equal(p[2].ToLowerInvariant(), names[int.Parse(p[1])]);
            compared++;
        }
        Assert.True(compared >= 10, $"only {compared} values were compared: {output}");
    }

    [Fact]
    public void SetOnlyReportsSuccessAfterAReadBackThatIsTheSameReadThePageUses()
    {
        // NetGlobals.Set would run netsh set global, so it is not run here: its source must hand the exit code and the read-back to the decision
        var source = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "src", "KosToolbox.Core", "Network", "NetGlobals.cs"));
        Assert.DoesNotContain("\"Ok.\"", source);
        Assert.Contains("var readBack = r.ExitCode == 0 ? ReadBack(k) : null;", source);
        Assert.Contains("NetGlobalsParser.SetProblem(k.Label, value, r.ExitCode, r.Output, readBack)", source);
        Assert.Contains("ReadAllAsync(null).GetAwaiter().GetResult().Globals", source); // CIM and the learned words included
    }

    [Fact]
    public async Task ReadingThisMachineAnswersEveryRowThatCimKnows()
    {
        if (!OperatingSystem.IsWindows()) return;
        // read-only: netsh show + one PowerShell CIM read; the values themselves depend on the machine
        var clock = Stopwatch.StartNew();
        var (globals, _) = await NetGlobals.ReadAllAsync(null);
        var took = clock.Elapsed.TotalSeconds;
        Assert.Equal(NetGlobals.Known.Length, globals.Count);
        var unread = new[] { "rss", "rsc", "initialrto", "taskoffload", "loopbacklargemtu" }.Where(k => globals.Single(g => g.Key == k).Value is null).ToArray();
        if (unread.Length > 0)
        {
            // What a CI log needs to tell why: the same sources the read uses (CIM for the offloads and InitialRto, netsh for the loopback MTU), asked again.
            var probe = await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"$ns = 'root/StandardCimv2'; " +
                "Get-CimInstance -Namespace $ns -ClassName MSFT_NetOffloadGlobalSetting | Format-List ReceiveSideScaling,ReceiveSegmentCoalescing,TaskOffload; " +
                "Get-CimInstance -Namespace $ns -ClassName MSFT_NetTCPSetting | Where-Object SettingName -eq 'Internet' | Format-List SettingName,InitialRto; " +
                "netsh int ipv4 show global\"", timeout: TimeSpan.FromMinutes(1));
            Assert.Fail($"not read: {string.Join(", ", unread)} (the read took {took:0.0} s). Asked again (exit {probe.ExitCode}, timed out {probe.TimedOut}): {probe.Output}");
        }
    }

    [Theory]
    [InlineData(0, "OK.", "enabled", "enabled", null)]
    [InlineData(0, "Ok.", "enabled", null, "Receive-Side Scaling State: netsh accepted enabled, but the new state could not be read back in this language of Windows, so the change is not confirmed.")]
    [InlineData(0, "OK.", "default", null, "Receive-Side Scaling State: netsh accepted default, but the new state could not be read back in this language of Windows, so the change is not confirmed.")]
    [InlineData(0, "Concluído, mas há um aviso localizado que o código antigo tomava por erro.", "disabled", "disabled", null)]
    [InlineData(0, "", "enabled", "enabled", null)]
    [InlineData(0, "OK.", "default", "enabled", null)] // "default" may read back as a concrete state
    [InlineData(0, "Ok.", "enabled", "disabled", "Receive-Side Scaling State: Windows still reports disabled after setting enabled.")]
    [InlineData(1, "O parâmetro está incorreto.", "enabled", null, "Receive-Side Scaling State: O parâmetro está incorreto.")]
    [InlineData(1, "", "enabled", null, "Receive-Side Scaling State: netsh exit code 1")]
    public void SetSucceedsOnTheExitCodeAndTheReadBack(int exit, string output, string written, string? readBack, string? expected) =>
        Assert.Equal(expected, NetGlobalsParser.SetProblem("Receive-Side Scaling State", written, exit, output, readBack));
}
