using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Firewall;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The phone API's rules: pairing codes, tokens, "local network only", its firewall rule, its certificate file and the QR code.</summary>
[Collection("AppPaths.DataRoot")] // phone.json lives under AppPaths.TheKosRoot, which other classes point at a folder of their own meanwhile
public sealed class PhoneApiTests
{
    static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_pairing_code_works_once_within_its_time()
    {
        var state = new PhoneApiState();
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, "x", "a", Now, out _, out _));
        var code = PhoneApi.StartPairing(state, Now);
        Assert.Equal(22, code.Length); // 128 bits, base64url
        Assert.Equal(PairResult.Paired, PhoneApi.TryPair(state, code, "Pixel", Now.AddMinutes(4), out var device, out var token));
        Assert.Equal(PhoneApi.Hash(token!), device!.TokenHash);
        Assert.Equal(Now.AddMinutes(4) + PhoneApi.TokenLifetime, device.ExpiresUtc);
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, code, "Again", Now.AddMinutes(4), out _, out _));

        code = PhoneApi.StartPairing(state, Now);
        Assert.Equal(PairResult.Expired, PhoneApi.TryPair(state, code, "Late", Now + PhoneApi.PairCodeLifetime + TimeSpan.FromSeconds(1), out _, out _));
        Assert.Null(state.PairCodeHash);
        Assert.Single(state.Devices);
    }

    [Fact]
    public void Wrong_codes_are_counted_and_the_code_is_dropped_after_the_limit()
    {
        var state = new PhoneApiState();
        var code = PhoneApi.StartPairing(state, Now);
        for (var i = 1; i < PhoneApi.MaxPairFailures; i++)
        {
            Assert.Equal(PairResult.Wrong, PhoneApi.TryPair(state, "guess" + i, null, Now, out _, out _));
            Assert.NotNull(state.PairCodeHash);
        }
        Assert.Equal(PairResult.Wrong, PhoneApi.TryPair(state, new string('a', 500), null, Now, out _, out _));
        Assert.Null(state.PairCodeHash); // dropped: even the right code no longer works
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, code, null, Now, out _, out _));
        Assert.Empty(state.Devices);
    }

    [Fact]
    public void No_more_than_the_maximum_of_phones_pair()
    {
        var state = new PhoneApiState();
        for (var i = 0; i < PhoneApi.MaxDevices; i++)
            Assert.Equal(PairResult.Paired, PhoneApi.TryPair(state, PhoneApi.StartPairing(state, Now), "p" + i, Now, out _, out _));
        Assert.Equal(PairResult.Full, PhoneApi.TryPair(state, PhoneApi.StartPairing(state, Now), "one more", Now, out _, out _));
        Assert.Equal(PhoneApi.MaxDevices, state.Devices.Count);
    }

    [Fact]
    public void A_token_signs_in_until_it_expires_and_each_sign_in_moves_the_expiry()
    {
        var state = new PhoneApiState();
        PhoneApi.TryPair(state, PhoneApi.StartPairing(state, Now), "Pixel", Now, out var device, out var token);
        var later = Now.AddDays(20);
        Assert.Equal(AuthResult.Ok, PhoneApi.Authenticate(state, device!.Id, token, later, out var signedIn));
        Assert.Same(device, signedIn);
        Assert.Equal(later + PhoneApi.TokenLifetime, device.ExpiresUtc);
        Assert.Equal(AuthResult.Wrong, PhoneApi.Authenticate(state, device.Id, token + "x", later, out var wrong));
        Assert.Null(wrong);
        Assert.Equal(AuthResult.Wrong, PhoneApi.Authenticate(state, device.Id, null, later, out _));
        Assert.Equal(AuthResult.Unknown, PhoneApi.Authenticate(state, "other", token, later, out _));
        var expires = device.ExpiresUtc;
        Assert.Equal(AuthResult.Expired, PhoneApi.Authenticate(state, device.Id, token, expires.AddSeconds(1), out _));
        Assert.Equal(expires, device.ExpiresUtc); // an expired token doesn't come back by trying
        Assert.True(PhoneApi.Revoke(state, device.Id));
        Assert.Equal(AuthResult.Unknown, PhoneApi.Authenticate(state, device.Id, token, later, out _));
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("169.254.10.10", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd00::5", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("100.64.0.1", false)] // carrier-grade NAT: not this home's network
    [InlineData("2001:db8::1", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("::ffff:192.168.0.2", true)]
    public void Only_private_link_local_and_loopback_addresses_are_local(string address, bool local) =>
        Assert.Equal(local, PhoneApi.IsLocal(IPAddress.Parse(address)));

    [Fact]
    public void A_remote_end_is_allowed_only_from_this_PC_or_one_of_its_networks()
    {
        var subnets = new[] { (IPAddress.Parse("192.168.1.0"), 24, IPAddress.Parse("192.168.1.20")) };
        Assert.True(PhoneApi.Allowed(IPAddress.Parse("192.168.1.77"), subnets));
        Assert.True(PhoneApi.Allowed(IPAddress.Parse("::ffff:192.168.1.77"), subnets));
        Assert.True(PhoneApi.Allowed(IPAddress.Loopback, subnets));
        Assert.False(PhoneApi.Allowed(IPAddress.Parse("192.168.2.77"), subnets)); // another private network
        Assert.False(PhoneApi.Allowed(IPAddress.Parse("8.8.8.8"), subnets));
        Assert.False(PhoneApi.Allowed(IPAddress.Parse("192.168.1.77"), []));
        Assert.Equal(IPAddress.Parse("10.20.0.0"), PhoneApi.Network(IPAddress.Parse("10.20.30.40"), 16));
        Assert.Equal(IPAddress.Parse("10.20.30.32"), PhoneApi.Network(IPAddress.Parse("10.20.30.40"), 27));
    }

    [Fact]
    public void The_local_networks_found_are_private_with_their_network_address()
    {
        foreach (var (network, prefix, address) in PhoneApi.LocalSubnets())
        {
            Assert.True(PhoneApi.IsLocal(address));
            Assert.Equal(network, PhoneApi.Network(address, prefix));
        }
    }

    [Fact]
    public void A_phone_s_name_keeps_only_plain_characters()
    {
        Assert.Equal("Pixel 8 Pro", PhoneApi.CleanName("Pixel 8 Pro"));
        Assert.Equal("scriptalert(1)script", PhoneApi.CleanName("<script>alert(1)</script>"));
        Assert.Equal("Phone", PhoneApi.CleanName("\u0000\n<>"));
        Assert.Equal(40, PhoneApi.CleanName(new string('a', 100)).Length);
    }

    [Fact]
    public void The_firewall_rule_lets_in_only_TCP_on_the_port_from_the_local_networks()
    {
        var rule = PhoneFirewall.Rule(47913, [(IPAddress.Parse("192.168.1.0"), 24, IPAddress.Parse("192.168.1.20")), (IPAddress.Parse("10.0.0.0"), 8, IPAddress.Parse("10.1.1.1"))],
            @"C:\Program Files\KOS\engine\KosEngine.exe");
        Assert.Equal((PhoneFirewall.RuleId, FirewallDirection.In, Wfp.ProtocolTcp, "47913"), (rule.Id, rule.Direction, (byte)rule.Protocol!, rule.LocalPorts));
        Assert.Equal("192.168.1.0/24, 10.0.0.0/8", rule.RemoteAddresses);
        Assert.True(rule.Allow);
        Assert.Null(FirewallPolicy.Problem(rule));
        var plan = FirewallPolicy.Build(new FirewallConfig { Enabled = true, Rules = [rule] }, [], _ => true);
        var allows = plan.Filters.Where(f => f.Name.Contains(PhoneFirewall.RuleName)).ToList();
        Assert.NotEmpty(allows);
        Assert.All(allows, f => Assert.Equal(Wfp.LayerAcceptV4, f.Layer)); // inbound IPv4 only: no outbound, no IPv6 opening
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void The_pairing_link_carries_the_addresses_port_fingerprint_and_code()
    {
        Assert.Equal("kos://pair?h=192.168.1.20,10.0.0.2&p=47913&f=AB12&c=code_-1",
            PhoneApi.PairingUri([IPAddress.Parse("192.168.1.20"), IPAddress.Parse("10.0.0.2")], 47913, "AB12", "code_-1"));
    }

    [Fact]
    public void The_state_is_saved_and_read_back_under_the_lock()
    {
        var saved = PhoneApi.Change(s => { s.Enabled = true; return PhoneApi.StartPairing(s, Now); });
        var read = PhoneApi.Load();
        Assert.True(read.Enabled);
        Assert.Equal(PhoneApi.Hash(saved), read.PairCodeHash);
        PhoneApi.Change(s => { s.Enabled = false; PhoneApi.EndPairing(s); return 0; });
        Assert.False(PhoneApi.Load().Enabled);
    }

    [Fact]
    public void A_change_that_changes_nothing_leaves_the_file_and_the_lock_is_for_administrators_only()
    {
        PhoneApi.Change(s => { s.Enabled = true; return 0; });
        var written = File.GetLastWriteTimeUtc(PhoneApi.StatePath);
        File.SetLastWriteTimeUtc(PhoneApi.StatePath, written.AddMinutes(-5));
        Assert.Equal(AuthResult.Unknown, PhoneApi.Change(s => PhoneApi.Authenticate(s, "nobody", "x", Now, out _))); // a refused sign-in
        Assert.Equal(written.AddMinutes(-5), File.GetLastWriteTimeUtc(PhoneApi.StatePath));
        PhoneApi.Change(s => { s.Enabled = false; return 0; });
        Assert.NotEqual(written.AddMinutes(-5), File.GetLastWriteTimeUtc(PhoneApi.StatePath));
        // A program of the user can't open (and hold) the lock or the state: only SYSTEM and Administrators have an entry.
        foreach (var file in new[] { Path.Combine(PhoneApi.Directory, "phone.lock"), PhoneApi.StatePath })
        {
            var rules = new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
            Assert.Equal(["S-1-5-18", "S-1-5-32-544"], rules.Select(r => ((SecurityIdentifier)r.IdentityReference).Value).Distinct().OrderBy(s => s));
        }
    }

    [Fact]
    public void Turning_off_removes_the_rules_and_wakes_the_engine_even_when_the_state_can_t_be_saved()
    {
        var done = new List<string>();
        var ex = Assert.Throws<UnauthorizedAccessException>(() => PhoneControl.Off(() => throw new UnauthorizedAccessException("held"), () => done.Add("rules"), () => done.Add("wake")));
        Assert.Equal("held", ex.Message); // the error still shows on the page
        Assert.Equal(["rules", "wake"], done);
        done.Clear();
        Assert.Throws<IOException>(() => PhoneControl.Off(() => done.Add("save"), () => throw new IOException("netsh"), () => done.Add("wake")));
        Assert.Equal(["save", "wake"], done);
    }

    [Theory]
    [InlineData(null, 2, 2, nameof(Text.Txt.PhoneNoEngine))] // never a rule for any program
    [InlineData(@"C:\Program Files\KOS\engine\KosEngine.exe", 0, 0, nameof(Text.Txt.PhoneNoNetwork))]
    [InlineData(@"C:\Program Files\KOS\engine\KosEngine.exe", 2, 0, nameof(Text.Txt.PhonePublicNetwork))] // only Public networks
    [InlineData(@"C:\Program Files\KOS\engine\KosEngine.exe", 2, 1, null)]
    public void The_API_turns_on_only_with_KOS_Engine_installed_and_a_network_that_isnt_Public(string? engine, int local, int notPublic, string? problem) =>
        Assert.Equal(TxtByName.Get(problem), PhoneControl.Problem(engine, local, notPublic));

    [Fact]
    public void The_network_categories_are_read_as_interface_indexes()
    {
        Assert.Equal([12, 7], PhoneControl.ParseIndexes("12\r\n7\r\n\r\nWARNING: x\r\n"));
        Assert.Empty(PhoneControl.ParseIndexes(""));
        Assert.Empty(PhoneApi.LocalSubnets(_ => true)); // every interface left out: no network at all
    }

    [Fact]
    public void Windows_Firewall_s_rule_is_for_KOS_Engine_from_the_local_subnet_on_Private_and_Domain_networks_only()
    {
        var args = PhoneFirewall.WindowsRuleArgs(47913, @"C:\Program Files\KOS\engine\KosEngine.exe");
        Assert.Contains("dir=in action=allow protocol=TCP localport=47913", args);
        Assert.Contains("remoteip=localsubnet", args);
        Assert.Contains("profile=private,domain", args);
        Assert.Contains("program=\"C:\\Program Files\\KOS\\engine\\KosEngine.exe\"", args);
    }

    [Fact]
    public void Uninstalling_KOS_removes_the_phone_API_s_Windows_Firewall_rule()
    {
        var iss = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", "KOS-Setup.iss"));
        var uninstall = iss[iss.IndexOf("procedure CurUninstallStepChanged", StringComparison.Ordinal)..];
        Assert.Contains($"'advfirewall firewall delete rule name=\"{PhoneFirewall.RuleName}\"'", uninstall);
    }

    [Fact]
    public void The_certificate_file_is_readable_by_SYSTEM_and_Administrators_only_and_made_once()
    {
        var fingerprint = PhoneApi.EnsureCertificate();
        Assert.Matches("^[0-9A-F]{64}$", fingerprint);
        Assert.Equal(fingerprint, PhoneApi.EnsureCertificate());
        using (var cert = PhoneApi.LoadCertificate())
        {
            Assert.True(cert.HasPrivateKey);
            Assert.Equal(fingerprint, PhoneApi.Fingerprint(cert));
        }
        var rules = new FileInfo(PhoneApi.CertPath).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        var who = rules.Select(r => ((SecurityIdentifier)r.IdentityReference).Value).Distinct().OrderBy(s => s).ToList();
        Assert.Equal(["S-1-5-18", "S-1-5-32-544"], who);
        Assert.All(rules, r => Assert.False(r.IsInherited));
    }

    [Fact]
    public void The_QR_code_of_a_pairing_link_matches_the_golden_file_the_phone_tests_decode()
    {
        var link = PhoneApi.PairingUri([IPAddress.Parse("192.168.1.20")], 47913, new string('A', 64), "abcdefghijklmnopqrstuv");
        var qr = QrCode.Encode(link);
        Assert.Equal(8, qr.Version); // 125 bytes: more than version 7-M holds (122)
        var golden = Path.Combine(RepoRoot(), "phone", "app", "src", "test", "resources", "qr-golden.txt");
        var expected = File.ReadAllText(golden).Replace("\r", "");
        Assert.Equal(link, expected.Split('\n')[0]);
        Assert.Equal(expected[(link.Length + 1)..], qr.ToString());
    }

    [Fact]
    public void The_QR_code_has_its_finder_timing_and_format_patterns()
    {
        var qr = QrCode.Encode("kos://pair?h=10.0.0.2&p=1&f=A&c=B");
        Assert.Equal(qr.Version * 4 + 17, qr.Size);
        foreach (var (x, y) in new[] { (0, 0), (qr.Size - 7, 0), (0, qr.Size - 7) })
            for (var i = 0; i < 7; i++)
            {
                Assert.True(qr.Modules[y, x + i]); // the finder's dark border
                Assert.True(qr.Modules[y + 6, x + i]);
                Assert.True(qr.Modules[y + 3, x + 3]); // and its center
            }
        for (var i = 8; i < qr.Size - 8; i++) Assert.Equal(i % 2 == 0, qr.Modules[6, i]);
        Assert.True(qr.Modules[qr.Size - 8, 8]); // the dark module
        Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('x', 300)));
        Assert.Equal(1, QrCode.Encode("short").Version);
    }

    static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "phone")) && Directory.Exists(Path.Combine(dir.FullName, "toolbox"))) return dir.FullName;
        throw new DirectoryNotFoundException("The repository root wasn't found above the test folder.");
    }
}
