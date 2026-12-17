using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The iPhone web page's certificates, profile, pairing code and read-back (docs/phone-api.md, Web page).</summary>
public sealed class PhoneWebTests
{
    static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
    static readonly IPAddress[] Hosts = [IPAddress.Parse("192.168.1.20"), IPAddress.Parse("10.0.0.7")];

    [Fact]
    public void The_web_page_is_off_until_its_beta_switch_is_turned_on()
    {
        Assert.False(new PhoneApiState().WebEnabled);
        Assert.Contains("Beta", Txt.PhoneWebTitle, StringComparison.Ordinal);
        using (UiLanguage.Use(true)) Assert.Contains("Beta", Txt.PhoneWebTitle, StringComparison.Ordinal);
    }

    [Fact]
    public void The_authority_may_sign_only_this_pcs_addresses()
    {
        var made = PhoneWeb.MakeCertificates(Hosts, "DESKTOP-1", Now);
        using var ca = new X509Certificate2(made.CaDer);
        Assert.False(ca.HasPrivateKey);
        var basic = ca.Extensions.OfType<X509BasicConstraintsExtension>().Single();
        Assert.True(basic.Critical && basic.CertificateAuthority && basic.HasPathLengthConstraint);
        Assert.Equal(0, basic.PathLengthConstraint);
        var usage = ca.Extensions.OfType<X509KeyUsageExtension>().Single();
        Assert.True(usage.Critical);
        Assert.Equal(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, usage.KeyUsages);
        Assert.Equal("1.2.840.10045.2.1", ca.PublicKey.Oid.Value); // EC (P-256)

        var nc = ca.Extensions["2.5.29.30"]!;
        Assert.True(nc.Critical);
        var (permitted, excluded) = ReadConstraints(nc.RawData);
        Assert.Equal(["ip 192.168.1.20/255.255.255.255", "ip 10.0.0.7/255.255.255.255", "dns invalid", "email invalid"], permitted);
        Assert.Equal(["ip " + new IPAddress(new byte[16]) + "/" + new IPAddress(new byte[16])], excluded);
    }

    [Fact]
    public void The_page_certificate_names_the_addresses_and_lasts_825_days_like_its_authority()
    {
        var made = PhoneWeb.MakeCertificates(Hosts, "DESKTOP-1", Now);
        using var ca = new X509Certificate2(made.CaDer);
        using var leaf = new X509Certificate2(made.LeafPfx, (string?)null, X509KeyStorageFlags.EphemeralKeySet);
        Assert.True(leaf.HasPrivateKey);
        Assert.Equal(Hosts, PhoneWeb.Hosts(leaf));
        Assert.Equal(TimeSpan.FromDays(825), leaf.NotAfter - leaf.NotBefore);
        Assert.Equal((ca.NotBefore, ca.NotAfter), (leaf.NotBefore, leaf.NotAfter));
        Assert.Equal("1.3.6.1.5.5.7.3.1", Assert.Single(leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages.Cast<Oid>()).Value);
        Assert.False(leaf.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        Assert.Equal(ca.SubjectName.RawData, leaf.IssuerName.RawData);
        Assert.NotNull(leaf.GetECDsaPublicKey());

        // signed by the authority: a chain to it as the only trusted root builds
        using var chain = Chain(ca);
        Assert.True(chain.Build(leaf), string.Join(", ", chain.ChainStatus.Select(s => s.Status)));
    }

    [Fact]
    public void Each_authority_is_new()
    {
        var a = PhoneWeb.MakeCertificates(Hosts, "PC", Now);
        var b = PhoneWeb.MakeCertificates(Hosts, "PC", Now);
        Assert.NotEqual(PhoneWeb.Fingerprint(a.CaDer), PhoneWeb.Fingerprint(b.CaDer));
        using var leafA = new X509Certificate2(a.LeafPfx, (string?)null, X509KeyStorageFlags.EphemeralKeySet);
        using var caB = new X509Certificate2(b.CaDer);
        using var chain = Chain(caB);
        Assert.False(chain.Build(leafA)); // A's page certificate isn't B's authority's
    }

    [Fact]
    public void Only_ipv4_addresses_are_taken()
    {
        Assert.Throws<ArgumentException>(() => PhoneWeb.MakeCertificates([IPAddress.Parse("fe80::1")], "PC", Now));
        Assert.Throws<ArgumentException>(() => PhoneWeb.MakeCertificates([], "PC", Now));
    }

    [Fact]
    public void Making_the_certificates_writes_no_key_file()
    {
        var folders = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Crypto\Keys"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Crypto\RSA"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Crypto\Keys"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Crypto\RSA\MachineKeys"),
        };
        var before = folders.SelectMany(Files).ToHashSet();
        for (var i = 0; i < 3; i++) PhoneWeb.MakeCertificates(Hosts, "PC", Now);
        Assert.Empty(folders.SelectMany(Files).Where(f => !before.Contains(f)));

        static IEnumerable<string> Files(string folder)
        {
            try { return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }
    }

    [Fact]
    public void The_profile_carries_only_the_authority()
    {
        var made = PhoneWeb.MakeCertificates(Hosts, "PC<&>", Now);
        var xml = XDocument.Parse(Encoding.UTF8.GetString(PhoneWeb.Profile(made.CaDer, "PC<&>")), LoadOptions.None);
        var top = Dict(xml.Root!.Element("dict")!);
        Assert.Equal("Configuration", top["PayloadType"].Value);
        Assert.Equal("KOS Engine on PC<&>", top["PayloadDisplayName"].Value);
        var payload = Assert.Single(top["PayloadContent"].Elements("dict"));
        var p = Dict(payload);
        Assert.Equal("com.apple.security.root", p["PayloadType"].Value);
        Assert.Equal(made.CaDer, Convert.FromBase64String(p["PayloadContent"].Value));
        Assert.Equal(PhoneWeb.Profile(made.CaDer, "PC<&>"), PhoneWeb.Profile(made.CaDer, "PC<&>")); // every download is the same file

        static Dictionary<string, XElement> Dict(XElement dict) =>
            dict.Elements("key").ToDictionary(k => k.Value, k => (XElement)k.NextNode!);
    }

    [Fact]
    public void The_read_back_takes_80_bits_typed_as_the_iphone_shows_them()
    {
        var fingerprint = PhoneWeb.Fingerprint(PhoneWeb.MakeCertificates(Hosts, "PC", Now).CaDer);
        var first = fingerprint[..20];
        Assert.True(PhoneWeb.ReadBackMatches(first, fingerprint));
        Assert.True(PhoneWeb.ReadBackMatches(string.Join(" ", first.Chunk(2).Select(c => new string(c))).ToLowerInvariant(), fingerprint));
        Assert.True(PhoneWeb.ReadBackMatches(string.Join(":", first.Chunk(2).Select(c => new string(c))), fingerprint));
        Assert.False(PhoneWeb.ReadBackMatches(first[..19], fingerprint)); // fewer than 80 bits
        Assert.False(PhoneWeb.ReadBackMatches(fingerprint[..21], fingerprint));
        Assert.False(PhoneWeb.ReadBackMatches(first[..19] + (first[19] == 'A' ? 'B' : 'A'), fingerprint));
        Assert.False(PhoneWeb.ReadBackMatches(fingerprint[1..21], fingerprint));
        Assert.False(PhoneWeb.ReadBackMatches(null, fingerprint));
        Assert.False(PhoneWeb.ReadBackMatches(new string('G', 20), fingerprint));
        // the whole check: exactly one certificate listed
        Assert.True(PhoneWeb.ReadBackPasses(first, 1, fingerprint));
        Assert.False(PhoneWeb.ReadBackPasses(first, 2, fingerprint));
        Assert.False(PhoneWeb.ReadBackPasses(first, 0, fingerprint));
        Assert.False(PhoneWeb.ReadBackPasses(first[..19] + "0", 1, fingerprint[..19] + "1" + fingerprint[20..]));
    }

    [Fact]
    public void The_web_code_is_typed_back_and_pairs_only_a_web_device()
    {
        var state = new PhoneApiState();
        var shown = PhoneWeb.StartPairing(state, Now);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{5}-[0-9A-HJKMNP-TV-Z]{5}$", shown);
        Assert.Null(state.PairCodeHash); // the app's slot stays closed

        // the app's port never takes it
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, shown, "x", Now, out _, out _));
        var typed = " " + shown.ToLowerInvariant().Replace('0', 'o').Replace('1', 'l') + " ";
        Assert.Equal(PairResult.Paired, PhoneApi.TryPair(state, typed, "iPhone", Now, out var device, out var token, web: true));
        Assert.True(device!.Web);
        Assert.Null(state.WebPairCodeHash);

        // its token signs in only on the web page, an app's only on the app's port
        Assert.Equal(AuthResult.Unknown, PhoneApi.Authenticate(state, device.Id, token, Now, out _));
        Assert.Equal(AuthResult.Ok, PhoneApi.Authenticate(state, device.Id, token, Now, out _, web: true));
        var appCode = PhoneApi.StartPairing(state, Now);
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, appCode, "x", Now, out _, out _, web: true));
        Assert.Equal(PairResult.Paired, PhoneApi.TryPair(state, appCode, "Pixel", Now, out var app, out var appToken));
        Assert.False(app!.Web);
        Assert.Equal(AuthResult.Unknown, PhoneApi.Authenticate(state, app.Id, appToken, Now, out _, web: true));
        Assert.Equal(AuthResult.Ok, PhoneApi.Authenticate(state, app.Id, appToken, Now, out _));
    }

    [Fact]
    public void Five_wrong_web_codes_drop_it()
    {
        var state = new PhoneApiState();
        var code = PhoneWeb.StartPairing(state, Now);
        for (var i = 0; i < PhoneApi.MaxPairFailures; i++) Assert.Equal(PairResult.Wrong, PhoneApi.TryPair(state, "ZZZZZ-ZZZZ" + i, null, Now, out _, out _, web: true));
        Assert.Equal(PairResult.NoCode, PhoneApi.TryPair(state, code, null, Now, out _, out _, web: true));
        code = PhoneWeb.StartPairing(state, Now);
        Assert.Equal(PairResult.Expired, PhoneApi.TryPair(state, code, null, Now + PhoneApi.PairCodeLifetime + TimeSpan.FromSeconds(1), out _, out _, web: true));
    }

    [Theory]
    [InlineData("ip:192.168.1.99")] // another address
    [InlineData("dns:example.com")] // any name
    [InlineData("ip:fe80::1")] // IPv6
    [InlineData("ip:::ffff:192.168.1.20")] // this address written as IPv6
    [InlineData("email:someone@example.com")]
    public void Windows_too_refuses_what_the_authority_may_not_sign(string name)
    {
        // the same restrictions as the real authority, with a key the test keeps: what an iPhone must refuse (docs/phone-api.md, checks 1-4);
        // Windows' own chain engine is checked here, an iPhone only by hand
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var caName = PhoneWeb.Name("KOS test authority");
        using var ca = PhoneWeb.AuthorityRequest(Hosts, caName, key).CreateSelfSigned(Now.AddHours(-1), Now.AddDays(30));
        using var good = Leaf(ca, key, "ip:192.168.1.20");
        using var bad = Leaf(ca, key, name);
        using var chain = Chain(ca);
        Assert.True(chain.Build(good), string.Join(", ", chain.ChainStatus.Select(s => s.Status)));
        using var badChain = Chain(ca);
        Assert.False(badChain.Build(bad));
        Assert.Contains(badChain.ChainStatus, s => s.Status.HasFlag(X509ChainStatusFlags.HasNotPermittedNameConstraint) || s.Status.HasFlag(X509ChainStatusFlags.HasExcludedNameConstraint));
    }

    [Fact]
    public void Windows_refuses_an_authority_under_it()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var caName = PhoneWeb.Name("KOS test authority");
        using var ca = PhoneWeb.AuthorityRequest(Hosts, caName, key).CreateSelfSigned(Now.AddHours(-1), Now.AddDays(30));
        using var subKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var subName = PhoneWeb.Name("KOS test intermediate");
        using var sub = PhoneWeb.AuthorityRequest(Hosts, subName, subKey).Create(ca, Now.AddHours(-1), Now.AddDays(30), PhoneWeb.Serial());
        using var leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(Hosts[0]);
        using var subWithKey = sub.CopyWithPrivateKey(subKey);
        using var leaf = PhoneWeb.PageRequest(san.Build(), leafKey, subWithKey).Create(subWithKey, Now.AddHours(-1), Now.AddDays(30), PhoneWeb.Serial());
        using var chain = Chain(ca);
        chain.ChainPolicy.ExtraStore.Add(sub);
        Assert.False(chain.Build(leaf)); // path length 0
        Assert.Contains(chain.ChainStatus, s => s.Status.HasFlag(X509ChainStatusFlags.InvalidBasicConstraints));
    }

    /// <summary>A page certificate for one name ("ip:", "dns:" or "email:") signed by <paramref name="ca"/>.</summary>
    internal static X509Certificate2 Leaf(X509Certificate2 ca, ECDsa caKey, string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var san = new SubjectAlternativeNameBuilder();
        var (form, value) = (name[..name.IndexOf(':')], name[(name.IndexOf(':') + 1)..]);
        if (form == "ip") san.AddIpAddress(IPAddress.Parse(value));
        else if (form == "dns") san.AddDnsName(value);
        else san.AddEmailAddress(value);
        using var withKey = ca.HasPrivateKey ? null : ca.CopyWithPrivateKey(caKey);
        return PhoneWeb.PageRequest(san.Build(), key, ca).Create(withKey ?? ca, Now.AddHours(-1), Now.AddDays(10), PhoneWeb.Serial());
    }

    static X509Chain Chain(X509Certificate2 root)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = Now.AddDays(1);
        return chain;
    }

    /// <summary>The name constraints' permitted and excluded subtrees as "ip a/m", "dns x", "email x".</summary>
    internal static (List<string> Permitted, List<string> Excluded) ReadConstraints(byte[] der)
    {
        var r = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
        var permitted = Subtrees(r.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)));
        var excluded = Subtrees(r.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 1)));
        Assert.False(r.HasData);
        return (permitted, excluded);

        static List<string> Subtrees(AsnReader s)
        {
            var list = new List<string>();
            while (s.HasData)
            {
                var sub = s.ReadSequence();
                var tag = sub.PeekTag();
                list.Add(tag.TagValue switch
                {
                    7 => Ip(sub.ReadOctetString(tag)),
                    2 => "dns " + sub.ReadCharacterString(UniversalTagNumber.IA5String, tag),
                    1 => "email " + sub.ReadCharacterString(UniversalTagNumber.IA5String, tag),
                    _ => "other",
                });
                Assert.False(sub.HasData); // no minimum or maximum
            }
            return list;
        }

        static string Ip(byte[] b) => $"ip {new IPAddress(b[..(b.Length / 2)])}/{new IPAddress(b[(b.Length / 2)..])}";
    }
}
