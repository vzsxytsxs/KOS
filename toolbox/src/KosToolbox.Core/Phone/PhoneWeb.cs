using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Security.AccessControl;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;

namespace KosToolbox.Core.Phone;

/// <summary>
/// The web page for an iPhone (docs/phone-api.md, Web page): KOS Engine serves it over HTTPS on the local network with a certificate signed by
/// a certificate authority of this PC's own, made once, restricted to this PC's IPv4 addresses (name constraints) and whose private key is
/// never written anywhere: it signs the page's certificate and is gone. The iPhone installs that authority from a profile.
/// </summary>
public static class PhoneWeb
{
    /// <summary>
    /// Whether this build may open the web page at all, decided at compile time (-p:KosWebClient=true, the define KOS_WEB_CLIENT). No published
    /// build sets it until the iPhone tests that block it pass (docs/phone-api.md); then KOS Engine never opens the port and the toolbox shows no switch.
    /// </summary>
#if KOS_WEB_CLIENT
    public static bool Built => true;
#else
    public static bool Built => false;
#endif

    public const int DefaultPort = 47914, DefaultProfilePort = 47915, CodeLength = 10, ReadBackLength = 20;
    /// <summary>Apple's limit for a server certificate (support.apple.com/103769), also under a root the user installed.</summary>
    public static readonly TimeSpan CertificateLifetime = TimeSpan.FromDays(825);
    /// <summary>The profile's port is open at most this long per toolbox screen.</summary>
    public static readonly TimeSpan ProfileWindow = TimeSpan.FromMinutes(5);

    /// <summary>The page's certificate with its private key (SYSTEM and Administrators only, as the app's engine-cert.pfx).</summary>
    public static string CertPath => Path.Combine(PhoneApi.Directory, "web-cert.pfx");
    /// <summary>The authority's certificate (public: it is what the profile carries).</summary>
    public static string CaPath => Path.Combine(PhoneApi.Directory, "web-ca.cer");

    // ---------- the pairing code (typed on the iPhone) ----------

    /// <summary>Crockford's base32: no I, L, O or U, so a code read off the screen is typed back right.</summary>
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>
    /// Opens the web page's pairing: a new code of <see cref="CodeLength"/> characters (50 bits; five wrong answers drop it), valid for
    /// <see cref="PhoneApi.PairCodeLifetime"/>. Only its hash is kept. Returns it as shown (ABCDE-FGHJK).
    /// </summary>
    public static string StartPairing(PhoneApiState state, DateTime now)
    {
        var code = new string(Enumerable.Range(0, CodeLength).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());
        (state.WebPairCodeHash, state.WebPairCodeExpiresUtc, state.WebPairCodeFailures) = (PhoneApi.Hash(code), now + PhoneApi.PairCodeLifetime, 0);
        return $"{code[..5]}-{code[5..]}";
    }

    public static void EndPairing(PhoneApiState state) => (state.WebPairCodeHash, state.WebPairCodeFailures) = (null, 0);

    /// <summary>The code as typed: upper case, without spaces and dashes, O read as 0 and I or L as 1.</summary>
    public static string? NormalizeCode(string? typed) =>
        typed is null ? null : new string(typed.ToUpperInvariant().Where(c => c is not (' ' or '-')).Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c }).ToArray());

    // ---------- the certificates ----------

    /// <summary>What <see cref="MakeCertificates"/> returns: the authority's certificate (no key) and the page's certificate with its key as a PFX.</summary>
    public sealed record Certificates(byte[] CaDer, byte[] LeafPfx);

    /// <summary>
    /// A new authority and the page's certificate for <paramref name="hosts"/> (IPv4 only). The authority: P-256 key in CNG, not exportable and
    /// never persisted, CA with path length 0, key usage keyCertSign and cRLSign only, the same validity as the page's certificate, and critical
    /// name constraints that permit only those addresses (/32), the DNS name and e-mail "invalid" (no real name of either form) and exclude
    /// every IPv6 address. The page's certificate: P-256, the addresses as IP SANs, serverAuth, <see cref="CertificateLifetime"/>.
    /// </summary>
    public static Certificates MakeCertificates(IReadOnlyList<IPAddress> hosts, string pcName, DateTimeOffset now)
    {
        if (hosts.Count == 0 || hosts.Any(h => h.AddressFamily != AddressFamily.InterNetwork)) throw new ArgumentException("IPv4 addresses only.", nameof(hosts));
        var (notBefore, notAfter) = (now.AddHours(-1), now.AddHours(-1) + CertificateLifetime);

        // a key with no name is never persisted; disposing both handles (end of this method) ends it: nothing can sign for it again
        using var cng = CngKey.Create(CngAlgorithm.ECDsaP256, null, new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.None });
        using var caKey = new ECDsaCng(cng);
        {
            var caName = Name($"KOS Engine on {pcName} (local network)");
            var signer = X509SignatureGenerator.CreateForECDsa(caKey);
            using var caCert = AuthorityRequest(hosts, caName, caKey).Create(caName, signer, notBefore, notAfter, Serial()); // no key attached: only the signature
            using var leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var san = new SubjectAlternativeNameBuilder();
            foreach (var h in hosts) san.AddIpAddress(h);
            using var leafCert = PageRequest(san.Build(false), leafKey, caCert).Create(caName, signer, notBefore, notAfter, Serial());
            using var withKey = leafCert.CopyWithPrivateKey(leafKey);
            return new Certificates(caCert.RawData, withKey.Export(X509ContentType.Pfx));
        }
    }

    /// <summary>The authority's request (also the tests' and the iPhone checks' test authority, which keeps its key).</summary>
    public static CertificateRequest AuthorityRequest(IEnumerable<IPAddress> hosts, X500DistinguishedName name, ECDsa key)
    {
        var ca = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        ca.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        ca.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        ca.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(ca.PublicKey, false));
        ca.CertificateExtensions.Add(NameConstraints(hosts));
        return ca;
    }

    /// <summary>The page certificate's request for <paramref name="san"/>, issued by <paramref name="ca"/>.</summary>
    public static CertificateRequest PageRequest(X509Extension san, ECDsa key, X509Certificate2 ca)
    {
        var leaf = new CertificateRequest(Name("KOS Engine web page"), key, HashAlgorithmName.SHA256);
        leaf.CertificateExtensions.Add(san);
        leaf.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leaf.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        leaf.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        leaf.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(leaf.PublicKey, false));
        leaf.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        return leaf;
    }

    public static X500DistinguishedName Name(string commonName)
    {
        var b = new X500DistinguishedNameBuilder();
        b.AddCommonName(commonName);
        return b.Build();
    }

    public static byte[] Serial()
    {
        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F; // positive
        return serial;
    }

    /// <summary>
    /// RFC 5280 §4.2.1.10, critical: a constraint applies only to the name form it names, so the DNS and e-mail forms are each permitted only
    /// "invalid", or the authority could still sign any site's or mailbox's name.
    /// </summary>
    internal static X509Extension NameConstraints(IEnumerable<IPAddress> hosts)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        {
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0))) // permittedSubtrees
            {
                foreach (var h in hosts)
                    using (w.PushSequence())
                        w.WriteOctetString([.. h.GetAddressBytes(), 255, 255, 255, 255], new Asn1Tag(TagClass.ContextSpecific, 7)); // iPAddress, /32
                using (w.PushSequence()) w.WriteCharacterString(UniversalTagNumber.IA5String, "invalid", new Asn1Tag(TagClass.ContextSpecific, 2)); // dNSName
                using (w.PushSequence()) w.WriteCharacterString(UniversalTagNumber.IA5String, "invalid", new Asn1Tag(TagClass.ContextSpecific, 1)); // rfc822Name
            }
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1))) // excludedSubtrees
            using (w.PushSequence())
                w.WriteOctetString(new byte[32], new Asn1Tag(TagClass.ContextSpecific, 7)); // ::/0
        }
        return new X509Extension("2.5.29.30", w.Encode(), true);
    }

    /// <summary>The IPv4 addresses a certificate names (its IP SANs): the only Host the web page answers to.</summary>
    public static List<IPAddress> Hosts(X509Certificate2 cert) =>
        cert.Extensions.OfType<X509SubjectAlternativeNameExtension>().SelectMany(e => e.EnumerateIPAddresses())
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();

    /// <summary>SHA-256 of a certificate, as the iPhone shows it (hex, upper case).</summary>
    public static string Fingerprint(byte[] der) => Convert.ToHexString(SHA256.HashData(der));

    /// <summary>
    /// The read-back: the first <see cref="ReadBackLength"/> hex characters (80 bits) of the authority's SHA-256 as the iPhone shows it, typed in
    /// the toolbox (spaces and colons ignored). Compared in constant time.
    /// </summary>
    public static bool ReadBackMatches(string? typed, string fingerprint)
    {
        var t = new string((typed ?? "").Where(c => !char.IsWhiteSpace(c) && c != ':').ToArray()).ToUpperInvariant();
        if (t.Length != ReadBackLength || !t.All(Uri.IsHexDigit) || fingerprint.Length < ReadBackLength) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(t), Encoding.ASCII.GetBytes(fingerprint[..ReadBackLength].ToUpperInvariant()));
    }

    /// <summary>The whole read-back: the 80 bits match and the profile listed exactly one certificate (a swapped one could add a second authority).</summary>
    public static bool ReadBackPasses(string? typed, int certificates, string fingerprint) => certificates == 1 && ReadBackMatches(typed, fingerprint);

    // ---------- the files ----------

    /// <summary>Null when the folder and both files are trustworthy (not links, owned by SYSTEM or Administrators).</summary>
    public static string? Problem() =>
        AdminFolder.Problem(AppPaths.TheKosRoot, PhoneApi.Directory)
        ?? (File.Exists(CertPath) ? ToolDiscovery.OwnerProblem(CertPath) : null)
        ?? (File.Exists(CaPath) ? ToolDiscovery.OwnerProblem(CaPath) : null);

    /// <summary>
    /// Writes both (administrator): the page's certificate with its key readable by SYSTEM and Administrators only, the authority's certificate
    /// beside it (also admin-only: only the engine, elevated, reads it to make the profile). Each replaces an older one.
    /// </summary>
    public static void Save(Certificates made)
    {
        AdminFolder.Prepare(AppPaths.TheKosRoot, PhoneApi.Directory);
        Write(CertPath, made.LeafPfx);
        Write(CaPath, made.CaDer);

        static void Write(string path, byte[] bytes)
        {
            var tmp = path + ".tmp";
            File.Delete(tmp); // an old .tmp could be a hard link to another file
            using (var file = new FileInfo(tmp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.WriteThrough, PhoneApi.PrivateFileSecurity()))
                file.Write(bytes);
            File.Move(tmp, path, overwrite: true);
        }
    }

    /// <summary>Deletes the page's certificate and its key, and the authority's certificate (turned off: a new authority next time).</summary>
    public static void Delete()
    {
        File.Delete(CertPath);
        File.Delete(CaPath);
    }

    /// <summary>The page's certificate with its key, for the TLS server (as the app's: its key lives in the machine store until disposed).</summary>
    public static X509Certificate2 LoadCertificate()
    {
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        return new X509Certificate2(File.ReadAllBytes(CertPath), (string?)null, X509KeyStorageFlags.MachineKeySet);
    }

    /// <summary>The addresses the saved page certificate names, read without its key (nothing is written to a key store); empty when there is none.</summary>
    public static List<IPAddress> SavedHosts()
    {
        if (!File.Exists(CertPath)) return [];
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        using var cert = new X509Certificate2(File.ReadAllBytes(CertPath), (string?)null, X509KeyStorageFlags.EphemeralKeySet);
        return Hosts(cert);
    }

    /// <summary>The authority's certificate as saved; null when there is none.</summary>
    public static byte[]? LoadAuthority()
    {
        if (!File.Exists(CaPath)) return null;
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        return File.ReadAllBytes(CaPath);
    }

    // ---------- the profile ----------

    /// <summary>
    /// The configuration profile the iPhone installs: exactly one payload, the authority's certificate (com.apple.security.root); nothing else
    /// (no Home Screen icon, VPN, DNS or Wi-Fi). Its identifiers come from the certificate, so every download is the same file.
    /// </summary>
    public static byte[] Profile(byte[] caDer, string pcName)
    {
        var hash = SHA256.HashData(caDer);
        var outer = new Guid(hash.AsSpan(0, 16)).ToString().ToUpperInvariant();
        var inner = new Guid(hash.AsSpan(16, 16)).ToString().ToUpperInvariant();
        var pc = SecurityElement.Escape(pcName);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            	<key>PayloadContent</key>
            	<array>
            		<dict>
            			<key>PayloadCertificateFileName</key>
            			<string>kos-engine-local.cer</string>
            			<key>PayloadContent</key>
            			<data>{Convert.ToBase64String(caDer)}</data>
            			<key>PayloadDisplayName</key>
            			<string>KOS Engine on {pc}</string>
            			<key>PayloadIdentifier</key>
            			<string>org.thekos.web.ca.{inner}</string>
            			<key>PayloadType</key>
            			<string>com.apple.security.root</string>
            			<key>PayloadUUID</key>
            			<string>{inner}</string>
            			<key>PayloadVersion</key>
            			<integer>1</integer>
            		</dict>
            	</array>
            	<key>PayloadDescription</key>
            	<string>Lets this iPhone open KOS Engine's page on {pc}. It is valid only for that PC's addresses on the local network.</string>
            	<key>PayloadDisplayName</key>
            	<string>KOS Engine on {pc}</string>
            	<key>PayloadIdentifier</key>
            	<string>org.thekos.web.{outer}</string>
            	<key>PayloadRemovalDisallowed</key>
            	<false/>
            	<key>PayloadType</key>
            	<string>Configuration</string>
            	<key>PayloadUUID</key>
            	<string>{outer}</string>
            	<key>PayloadVersion</key>
            	<integer>1</integer>
            </dict>
            </plist>
            """;
        return Encoding.UTF8.GetBytes(xml.Replace("\r\n", "\n"));
    }

    /// <summary>The profile's link for the toolbox's QR code (plain http: the iPhone doesn't trust anything of this PC yet).</summary>
    public static string ProfileUri(IPAddress host, int port, string path) => $"http://{host}:{port}/{path}";

    /// <summary>The page's link, once the authority is trusted.</summary>
    public static string PageUri(IPAddress host, int port) => $"https://{host}:{port}/";

    /// <summary>A new random file name for the profile (it is in the link only; never logged).</summary>
    public static string NewProfilePath() => PhoneApi.NewSecret(12) + ".mobileconfig";
}
