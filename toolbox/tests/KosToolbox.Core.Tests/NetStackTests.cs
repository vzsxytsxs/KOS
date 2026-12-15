using KosToolbox.Core.Network;
using KosToolbox.Core.Text;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The Network page's IP interface (Set-NetIPInterface) and Winsock (AFD) rows: parsing, validation, the write script and its read-back.</summary>
public class NetStackTests
{
    // ---------- Winsock (AFD) ----------

    [Theory]
    [InlineData("afd:DefaultReceiveWindow", "", true)]          // empty = the Windows default (the value is deleted)
    [InlineData("afd:DefaultReceiveWindow", "65536", true)]
    [InlineData("afd:DefaultReceiveWindow", "1024", false)]     // below the range
    [InlineData("afd:DefaultReceiveWindow", "-1", false)]
    [InlineData("afd:DefaultReceiveWindow", "64k", false)]
    [InlineData("afd:TransmitWorker", "32", true)]
    [InlineData("afd:TransmitWorker", "20", false)]             // in range but not one of the two values
    [InlineData("afd:PriorityBoost", "17", false)]
    [InlineData("afd:IrpStackSize", "4", false)]                // not offered: undocumented for AFD
    public void WinsockAcceptsOnlyItsRangesAndEmpty(string key, string value, bool ok)
    {
        Assert.Equal(ok, NetWinsock.Problem(key, value) is null);
        Assert.Equal(ok, NetGlobals.Problem(key, value) is null);   // the page asks NetGlobals
    }

    [Fact]
    public void WinsockWritesADwordReadsItBackAndEmptyDeletesIt()
    {
        var path = $@"Software\KosTests\afd-{Guid.NewGuid():N}";
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path, writable: true);
            Assert.All(NetWinsock.Read(key), r => { Assert.Equal("", r.Value); Assert.Equal("", r.Default); Assert.NotNull(r.Note); });
            NetWinsock.Write(key, "afd:DefaultSendWindow", "131072");
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("DefaultSendWindow"));
            Assert.Equal("131072", NetWinsock.Read(key).Single(r => r.Key == "afd:DefaultSendWindow").Value);
            NetWinsock.Write(key, "afd:DefaultSendWindow", "");
            Assert.Null(key.GetValue("DefaultSendWindow"));
            key.SetValue("PriorityBoost", "odd", RegistryValueKind.String);      // a value someone wrote as text shows as it is
            Assert.Equal("odd", NetWinsock.Read(key).Single(r => r.Key == "afd:PriorityBoost").Value);
            Assert.Throws<ArgumentException>(() => NetWinsock.Write(key, "afd:Nope", "1"));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }

    // ---------- IP interface ----------

    const string Json = "[{\"AddressFamily\":23,\"Forwarding\":0,\"RouterDiscovery\":1,\"NlMtu\":1500,\"EcnMarking\":9}," +
                        "{\"AddressFamily\":2,\"Forwarding\":1,\"RouterDiscovery\":2,\"NeighborDiscoverySupported\":1,\"DadTransmits\":3,\"EcnMarking\":3}]";

    [Fact]
    public void InterfaceRowsTurnCimNumbersIntoSetNetIPInterfaceWords_IPv4First()
    {
        var rows = NetIpInterface.Parse(Json);
        var v4Rows = NetIpInterface.Rows.Count(r => !r.V6Only);
        Assert.Equal(v4Rows + NetIpInterface.Rows.Length, rows.Count);
        Assert.All(rows.Take(v4Rows), r => Assert.Equal("ipv4", r.Protocol));
        Assert.DoesNotContain(rows, r => r.Key == "ipv4:Advertising");      // IPv4 refuses it: not offered
        Assert.Contains(rows, r => r.Key == "ipv6:Advertising");
        string? V(string key) => rows.Single(r => r.Key == key).Value;
        Assert.Equal("Enabled", V("ipv4:Forwarding"));
        Assert.Equal("ControlledByDHCP", V("ipv4:RouterDiscovery"));
        Assert.Equal("AppDecide", V("ipv4:EcnMarking"));
        Assert.Equal("3", V("ipv4:DadTransmits"));
        Assert.Null(V("ipv4:NlMtu"));                  // not in the JSON: unreadable, never a guess
        Assert.Equal("Enabled", V("ipv6:RouterDiscovery"));
        Assert.Null(V("ipv6:EcnMarking"));             // a number that isn't one of the words
        Assert.Equal("1500", V("ipv6:NlMtu"));
        Assert.EndsWith("IPv6", rows.Single(r => r.Key == "ipv6:NlMtu").Label);
        Assert.Equal("1", rows.Single(r => r.Key == "ipv6:DadTransmits").Default);
        Assert.Equal("3", rows.Single(r => r.Key == "ipv4:DadTransmits").Default);
        Assert.Single(NetIpInterface.Parse("{\"AddressFamily\":2}").Select(r => r.Protocol).Distinct());   // one object, not an array
        Assert.Empty(NetIpInterface.Parse("not json"));
    }

    [Fact]
    public void EveryRowHasANoteInBothLanguagesAndAWindowsDefaultItAccepts()
    {
        foreach (var portuguese in new[] { false, true })
        {
            using var _ = UiLanguage.Use(portuguese);
            foreach (var r in NetIpInterface.Rows) Assert.False(string.IsNullOrWhiteSpace(Txt.NetIpNote(r.Name)), r.Name);
            foreach (var r in NetWinsock.Rows) Assert.False(string.IsNullOrWhiteSpace(Txt.NetAfdNote(r.Name)), r.Name);
        }
        foreach (var r in NetIpInterface.Rows)
        {
            if (!r.V6Only) Assert.Null(NetIpInterface.Problem($"ipv4:{r.Name}", r.Default4));
            Assert.Null(NetIpInterface.Problem($"ipv6:{r.Name}", r.Default6));
        }
    }

    [Theory]
    [InlineData("ipv4:Forwarding", "Enabled", true)]
    [InlineData("ipv4:Forwarding", "enabled", false)]                 // the exact word Set-NetIPInterface takes
    [InlineData("ipv4:Forwarding", "Disabled; Restart-Computer", false)]
    [InlineData("ipv6:NlMtu", "1280", true)]
    [InlineData("ipv6:NlMtu", "100000", false)]
    [InlineData("ipv4:NlMtu", "+1500", false)]
    [InlineData("ipv4:ReachableTime", "30000", false)]                // not offered: Windows rerolls it, nothing to read back
    [InlineData("ipv5:Forwarding", "Enabled", false)]
    [InlineData("ipv4:Advertising", "Disabled", false)]               // IPv6 only
    [InlineData("ipv6:Advertising", "Enabled", true)]
    [InlineData("ipv4:RetransmitTime", "1500", true)]
    [InlineData("ipv4:RetransmitTime", "1001", false)]                // Windows keeps whole half-seconds: 1001 would read back 1000
    [InlineData("ipv6:DadRetransmitTime", "100", false)]
    [InlineData("ipv4:NeighborUnreachabilityDetection", "Enabled", false)]   // refused by Windows on a clean install: not offered
    public void InterfaceAcceptsOnlyItsWordsAndRanges(string key, string value, bool ok)
    {
        Assert.Equal(ok, NetIpInterface.Problem(key, value) is null);
        Assert.Equal(ok, NetGlobals.Problem(key, value) is null);
    }

    [Fact]
    public void TheWriteScriptQuotesTheAdapterAndUsesSetNetIPInterfacesParameterNames()
    {
        var script = NetIpInterface.SetScript(@"PCI\VEN_10EC&DEV_8168\4&1'2", new[] { ("ipv6:NlMtu", "1400"), ("ipv4:RouterDiscovery", "Disabled") });
        Assert.Contains(@"PnPDeviceID -eq 'PCI\VEN_10EC&DEV_8168\4&1''2'", script);
        Assert.Contains("-AddressFamily IPv6 -NlMtuBytes 1400 -ErrorAction Stop", script);
        Assert.Contains("-AddressFamily IPv4 -RouterDiscovery Disabled -ErrorAction Stop", script);
        Assert.Contains("CimInstanceProperties['NlMtu'].Value", script);   // read back by its CIM name
        Assert.Throws<ArgumentException>(() => NetIpInterface.Set("x", new[] { ("ipv4:Forwarding", "On") }));   // validated before anything runs
    }

    [Fact]
    public void AChangeIsConfirmedOnlyByItsReadBack()
    {
        var changes = new[] { ("ipv4:Forwarding", "Disabled"), ("ipv4:NlMtu", "1400"), ("ipv4:EcnMarking", "UseEct0"), ("ipv4:DadTransmits", "2"), ("ipv6:WeakHostSend", "Enabled") };
        var output = "OK|ipv4:Forwarding|0\r\nOK|ipv4:NlMtu|1500\r\nERR|ipv4:EcnMarking|Access denied\r\nOK|ipv4:DadTransmits|\r\n";
        var errors = NetIpInterface.Results(changes, output, 0);
        Assert.Equal(4, errors.Count);
        Assert.Contains(Txt.NetGlobalStillReports("MTU (bytes)", "1500", "1400"), errors);
        Assert.Contains("ECN Marking: Access denied", errors);
        Assert.Contains(Txt.NetGlobalNotConfirmed("Duplicate Address Probes", "2"), errors);               // an empty read-back
        Assert.Contains(Txt.NetGlobalNotConfirmed("Weak Host Send · IPv6", "Enabled"), errors);           // no line at all
        Assert.Equal(new[] { "Adapter not found" }, NetIpInterface.Results(changes, "ERR|*|Adapter not found", 1));
        Assert.Empty(NetIpInterface.Results(new[] { ("ipv4:Forwarding", "Disabled") }, "OK|ipv4:Forwarding|0", 0));
    }

    [Fact]
    public void ApplyingWithoutAnAdapterPropertyDoesNotAskForAnAdapterRestart()
    {
        using var _ = UiLanguage.Use(false);
        // seen in real use: interface rows apply at once, the toast told the user to restart the adapter anyway
        Assert.Equal("3 values saved and verified.", Txt.NicApplied(3, restarted: false, reboot: false));
        Assert.Equal("3 values saved and verified. The adapter was restarted.", Txt.NicApplied(3, restarted: true, reboot: false));
    }

    [Fact]
    public async Task ReadingThisMachinesAdapterGivesItsIPv4InterfaceRows()
    {
        if (!OperatingSystem.IsWindows()) return;
        // read-only: the page's one PowerShell call, for the first connected physical adapter (none on the machine: nothing to check)
        if (NetAdapters.List(includeVirtual: false).FirstOrDefault(a => a.InterfaceId is not null) is not { } adapter) return;
        var (globals, _) = await NetGlobals.ReadAllAsync(adapter.InstanceId);
        var v4 = globals.Where(g => g.Protocol == "ipv4").ToList();
        if (v4.Count == 0) return; // IPv4 unbound from this adapter
        Assert.Equal(NetIpInterface.Rows.Count(r => !r.V6Only), v4.Count);
        Assert.All(v4, g => Assert.NotNull(g.Value));
        Assert.Equal(NetGlobals.Known.Length, globals.Count(g => !NetIpInterface.IsKey(g.Key)));
    }
}
