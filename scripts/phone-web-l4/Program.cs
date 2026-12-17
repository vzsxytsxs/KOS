// The iPhone checks of docs/phone-api.md (Web page for iPhones), for a test PC and a test iPhone only. Makes a test authority with exactly
// the restrictions of the real one (PhoneWeb.AuthorityRequest), keeps its key in memory while it runs (never written), and serves:
//   http://<ip>:47919/l4.mobileconfig        the test authority's profile (its SHA-256 is printed: compare with the iPhone's)
//   https://<ip>:47920 ... 47927              one page per case, each with its own certificate (see Cases below)
// Nothing is saved but the profile's file in the folder given. Ctrl+C ends it. Needs the ports open to the iPhone (a firewall rule for
// this program, removed afterwards) and the profile removed from the iPhone at the end.
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using KosToolbox.Core.Phone;

if (args.Length < 2 || !IPAddress.TryParse(args[0], out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
{
    Console.WriteLine("phone-web-l4 <this PC's IPv4 address> <folder for the profile>");
    return 2;
}
Directory.CreateDirectory(args[1]);
var now = DateTimeOffset.UtcNow;
using var caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
var caName = PhoneWeb.Name("KOS L4 test authority");
using var ca = PhoneWeb.AuthorityRequest([ip], caName, caKey).CreateSelfSigned(now.AddHours(-1), now.AddHours(-1) + PhoneWeb.CertificateLifetime);
var profile = PhoneWeb.Profile(ca.RawData, "L4 TEST");
File.WriteAllBytes(Path.Combine(args[1], "l4.mobileconfig"), profile);

// expected: what Safari should do with the page on that port
var cases = new (int Port, string Check, string Expected, Func<X509Certificate2> Make)[]
{
    (47920, "7", "opens, no warning, wss connects", () => Leaf(ca, ip, null, 825)),
    (47921, "1", "refused (an IP outside the authority's)", () => Leaf(ca, ip, s => s.AddIpAddress(IPAddress.Parse("192.0.2.10")), 30)),
    (47922, "2", "refused (a DNS name)", () => Leaf(ca, ip, s => s.AddDnsName("example.com"), 30)),
    (47923, "3", "refused (an IPv6 address)", () => Leaf(ca, ip, s => s.AddIpAddress(IPAddress.Parse("fe80::1")), 30)),
    (47924, "4", "refused (an e-mail address)", () => Leaf(ca, ip, s => s.AddEmailAddress("l4@example.com"), 30)),
    (47925, "5", "refused (an authority under it: path length 0)", () => UnderIntermediate(ca, ip)),
    (47926, "9", "opens (825 days)", () => Leaf(ca, ip, null, 825)),
    (47927, "9", "refused (826 days)", () => Leaf(ca, ip, null, 826)),
};
Console.WriteLine($"Profile: http://{ip}:47919/l4.mobileconfig");
Console.WriteLine($"Test authority SHA-256: {PhoneWeb.Fingerprint(ca.RawData)} (first 20: {PhoneWeb.Fingerprint(ca.RawData)[..20]})");
foreach (var c in cases) Console.WriteLine($"Check {c.Check}: https://{ip}:{c.Port}/  expected: {c.Expected}");
var threads = cases.Select(c => Serve(c.Port, c.Make(), c.Check, c.Expected)).ToList();
threads.Add(ServeProfile(47919, profile));
Thread.Sleep(Timeout.Infinite);
return 0;

static X509Certificate2 Leaf(X509Certificate2 ca, IPAddress ip, Action<SubjectAlternativeNameBuilder>? extra, int days)
{
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var san = new SubjectAlternativeNameBuilder();
    san.AddIpAddress(ip); // the name the iPhone asks for always matches: only the authority's restrictions can refuse
    extra?.Invoke(san);
    var from = DateTimeOffset.UtcNow.AddHours(-1);
    using var cert = PhoneWeb.PageRequest(san.Build(), key, ca).Create(ca, from, from.AddDays(days), PhoneWeb.Serial());
    return new X509Certificate2(cert.CopyWithPrivateKey(key).Export(X509ContentType.Pfx));
}

static X509Certificate2 UnderIntermediate(X509Certificate2 ca, IPAddress ip)
{
    using var subKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var from = DateTimeOffset.UtcNow.AddHours(-1);
    using var sub = PhoneWeb.AuthorityRequest([ip], PhoneWeb.Name("KOS L4 intermediate"), subKey).Create(ca, from, from.AddDays(30), PhoneWeb.Serial());
    using var subWithKey = sub.CopyWithPrivateKey(subKey);
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var san = new SubjectAlternativeNameBuilder();
    san.AddIpAddress(ip);
    using var leaf = PhoneWeb.PageRequest(san.Build(), key, subWithKey).Create(subWithKey, from, from.AddDays(30), PhoneWeb.Serial());
    var withKey = new X509Certificate2(leaf.CopyWithPrivateKey(key).Export(X509ContentType.Pfx));
    Intermediates[withKey.Thumbprint] = new X509Certificate2(sub.RawData);
    return withKey;
}

static Thread Serve(int port, X509Certificate2 cert, string check, string expected)
{
    var context = Intermediates.TryGetValue(cert.Thumbprint, out var sub)
        ? SslStreamCertificateContext.Create(cert, new X509Certificate2Collection(sub), offline: true) : SslStreamCertificateContext.Create(cert, null, offline: true);
    var listener = new TcpListener(IPAddress.Any, port);
    listener.Start();
    var t = new Thread(() =>
    {
        while (true)
        {
            var client = listener.AcceptTcpClient();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    using (client)
                    using (var ssl = new SslStream(client.GetStream()))
                    {
                        client.ReceiveTimeout = 5000;
                        ssl.AuthenticateAsServer(new SslServerAuthenticationOptions { ServerCertificateContext = context });
                        var body = Encoding.UTF8.GetBytes($"<!doctype html><meta name=viewport content=\"width=device-width\"><h1>Check {check}: the page opened</h1><p>Expected: {expected}</p>");
                        ssl.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                        ssl.Write(body);
                        Console.WriteLine($"Check {check} (port {port}): the TLS handshake succeeded from {client.Client.RemoteEndPoint}");
                    }
                }
                catch (Exception ex) { Console.WriteLine($"Check {check} (port {port}): refused or closed ({ex.GetType().Name})"); }
            });
        }
    }) { IsBackground = true };
    t.Start();
    return t;
}

static Thread ServeProfile(int port, byte[] profile)
{
    var listener = new TcpListener(IPAddress.Any, port);
    listener.Start();
    var t = new Thread(() =>
    {
        while (true)
        {
            using var client = listener.AcceptTcpClient();
            try
            {
                var s = client.GetStream();
                s.ReadTimeout = 5000;
                s.Read(new byte[4096]);
                s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/x-apple-aspen-config\r\nContent-Length: {profile.Length}\r\nConnection: close\r\n\r\n"));
                s.Write(profile);
                Console.WriteLine($"Profile downloaded by {client.Client.RemoteEndPoint}");
            }
            catch (IOException) { } // the iPhone went away mid-request: the next one
        }
    }) { IsBackground = true };
    t.Start();
    return t;
}

static partial class Program
{
    static readonly Dictionary<string, X509Certificate2> Intermediates = new();
}
