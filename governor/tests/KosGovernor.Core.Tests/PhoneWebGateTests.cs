using System.Net;
using System.Net.Sockets;
using System.Text;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The iPhone web page is Beta (docs/phone-api.md, Web page): its own switch, off by default. Off, the engine opens no port for it and no
/// firewall rule is made; on, it serves. And its profile's port.
/// </summary>
public sealed class PhoneWebGateTests
{
    static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Off_by_default_the_engine_opens_nothing_for_the_web_page()
    {
        var fresh = new PhoneApiState();
        Assert.False(fresh.WebEnabled);
        Assert.Equal(default, PhoneApiRunner.Wants(fresh, Now));
        // a profile name left in the state opens nothing while the page is off
        Assert.Equal(default, PhoneApiRunner.Wants(new PhoneApiState { ProfilePath = "x.mobileconfig", ProfileUntilUtc = Now.AddMinutes(1) }, Now));
        // and the page's rules are added in one place only: turning the page on (turning it off and ending an offer remove them)
        var src = Path.Combine(Root(), "toolbox", "src");
        var adds = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select(l => (File: Path.GetFileName(f), Line: l.Trim())))
            .Where(x => x.Line.Contains("PhoneFirewall.Add(", StringComparison.Ordinal) && (x.Line.Contains("PhoneFirewall.Web", StringComparison.Ordinal) || x.Line.Contains("PhoneFirewall.Profile", StringComparison.Ordinal)))
            .ToList();
        Assert.Equal(["PhoneWebControl.cs", "PhoneWebControl.cs"], adds.Select(a => a.File));
        Assert.Contains(adds, a => a.Line == "PhoneFirewall.Add(port, subnets, engine!, PhoneFirewall.Web);");
    }

    [Fact]
    public void On_the_engine_serves_the_web_page_and_off_it_does_not()
    {
        Assert.Equal(new PhoneApiRunner.Wanted(false, true, null), PhoneApiRunner.Wants(new PhoneApiState { WebEnabled = true }, Now));
        Assert.Equal(new PhoneApiRunner.Wanted(true, false, null), PhoneApiRunner.Wants(new PhoneApiState { Enabled = true }, Now)); // the app's switch alone
        using var off = new PhoneServer(new NoHost(), new NoStore(), null, 0, _ => true, bind: IPAddress.Loopback);
        Assert.Equal(0, off.WebPort);
        var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(PhoneWeb.MakeCertificates([IPAddress.Parse("192.168.1.20")], "PC", DateTimeOffset.UtcNow).LeafPfx);
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        using var on = new PhoneServer(new NoHost(), new NoStore(), null, 0, _ => true, bind: IPAddress.Loopback,
            web: new PhoneWebEndpoint(cert, port, [$"192.168.1.20:{port}"], _ => "x"u8.ToArray()));
        Assert.Equal(port, on.WebPort);
        using var tcp = new TcpClient();
        tcp.Connect(IPAddress.Loopback, port); // listening
    }

    [Fact]
    public void The_saved_state_opens_only_what_its_switches_say()
    {
        Assert.Equal(default, PhoneApiRunner.Wants(null, Now));
        Assert.Equal(new PhoneApiRunner.Wanted(true, true, null), PhoneApiRunner.Wants(new PhoneApiState { Enabled = true, WebEnabled = true }, Now));
        var offering = new PhoneApiState { WebEnabled = true, ProfilePath = "x.mobileconfig", ProfileUntilUtc = Now.AddMinutes(1) };
        Assert.Equal(new PhoneApiRunner.Wanted(false, true, "x.mobileconfig"), PhoneApiRunner.Wants(offering, Now));
        Assert.Null(PhoneApiRunner.Wants(offering, Now.AddMinutes(2)).Profile); // the window ended
        offering.WebEnabled = false;
        Assert.Null(PhoneApiRunner.Wants(offering, Now).Profile); // never without the page
    }

    [Fact]
    public void Off_there_is_no_port()
    {
        using var server = new PhoneServer(new NoHost(), new NoStore(), null, 0, _ => true, bind: IPAddress.Loopback);
        Assert.Equal((0, 0), (server.Port, server.WebPort));
    }

    [Fact]
    public void The_profile_goes_once_to_a_request_for_its_name_on_this_pcs_address()
    {
        var profile = PhoneWeb.Profile(PhoneWeb.MakeCertificates([IPAddress.Parse("192.168.1.20")], "PC", Now).CaDer, "PC");
        var downloads = new List<IPAddress>();
        using var s2 = Serve(profile, out var port, downloads);
        var host = $"192.168.1.20:{port}";
        Assert.StartsWith("HTTP/1.1 421", Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: kos.example:{port}\r\n\r\n")); // rebinding
        Assert.StartsWith("HTTP/1.1 421", Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 404", Request(port, $"GET /other.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 404", Request(port, $"GET / HTTP/1.1\r\nHost: {host}\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 405", Request(port, $"POST /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
        lock (downloads) Assert.Empty(downloads);
        var answer = Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 200", answer);
        Assert.Contains("Content-Type: application/x-apple-aspen-config", answer);
        Assert.EndsWith(Encoding.UTF8.GetString(profile), answer);
        Until(() => s2.Stopped); // the answer ends before the server records it
        lock (downloads) Assert.Equal([IPAddress.Loopback], downloads);
        Assert.Throws<SocketException>(() => new TcpClient().Connect(IPAddress.Loopback, port)); // closed after one download
    }

    [Fact]
    public void Nothing_a_page_or_another_device_sends_shuts_the_iphone_out_of_the_profile()
    {
        var profile = Encoding.UTF8.GetBytes("profile");
        var downloads = new List<IPAddress>();
        using var server = Serve(profile, out var port, downloads);
        var host = $"192.168.1.20:{port}";
        for (var i = 0; i < 2 * PhoneProfileServer.MaxLogged; i++) // what any page can send: another name, a POST, a name that points here
        {
            Assert.StartsWith("HTTP/1.1 404", Request(port, $"GET /x.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
            Assert.StartsWith("HTTP/1.1 405", Request(port, $"POST /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
            Assert.StartsWith("HTTP/1.1 421", Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: kos.example:{port}\r\n\r\n"));
        }
        // a request whose bytes come slowly (one every 0.5 s) is closed when its time is up, not after 4096 of them
        var started = DateTime.UtcNow;
        using (var slow = new TcpClient())
        {
            slow.Connect(IPAddress.Loopback, port);
            var s = slow.GetStream();
            try { while (DateTime.UtcNow - started < TimeSpan.FromSeconds(20)) { s.WriteByte((byte)'G'); Thread.Sleep(500); } }
            catch (IOException) { } // closed by the server: the point
        }
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.Zero, PhoneProfileServer.RequestTimeout + TimeSpan.FromSeconds(3));
        Assert.StartsWith("HTTP/1.1 200", Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
        Until(() => server.Stopped);
        lock (downloads) Assert.Equal([IPAddress.Loopback], downloads);
    }

    [Fact]
    public void The_profile_port_closes_at_the_end_of_its_window()
    {
        var profile = Encoding.UTF8.GetBytes("profile");
        using var server = new PhoneProfileServer(profile, "a.mobileconfig", 0, [], TimeSpan.FromMilliseconds(300), _ => true, _ => { }, IPAddress.Loopback);
        var port = server.Port;
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!server.Stopped && DateTime.UtcNow < until) Thread.Sleep(50);
        Assert.True(server.Stopped);
        Assert.Throws<SocketException>(() => new TcpClient().Connect(IPAddress.Loopback, port));
    }

    static PhoneProfileServer Serve(byte[] profile, out int port, List<IPAddress> downloads)
    {
        // the engine knows its port before it starts (the state's ProfilePort): take a free one first, as it would be set
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return new PhoneProfileServer(profile, "abc.mobileconfig", port, [$"192.168.1.20:{port}"], TimeSpan.FromMinutes(1), _ => true, a => { lock (downloads) downloads.Add(a); }, IPAddress.Loopback);
    }

    static void Until(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!done() && DateTime.UtcNow < until) Thread.Sleep(20);
        Assert.True(done());
    }

    static string Request(int port, string request)
    {
        using var tcp = new TcpClient();
        tcp.Connect(IPAddress.Loopback, port);
        tcp.ReceiveTimeout = 3000;
        var s = tcp.GetStream();
        s.Write(Encoding.ASCII.GetBytes(request));
        using var m = new MemoryStream();
        s.CopyTo(m);
        return Encoding.UTF8.GetString(m.ToArray());
    }

    internal static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Directory.Build.props")) || !Directory.Exists(Path.Combine(dir, "governor"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }

    sealed class NoStore : IPhoneStore
    {
        public T Change<T>(Func<PhoneApiState, T> change) => change(new PhoneApiState());
    }

    sealed class NoHost : IPhoneHost
    {
        public PhoneSnapshot Read() => PhoneSnapshot.Empty;
        public void Sampling(bool on) { }
        public void SetGamemode(bool on) { }
        public string? SetProfile(int index) => null;
        public string[] Running(IReadOnlyList<DeckButton> deck) => [];
        public string? Press(DeckButton button, bool hold) => null;
        public string? SetOption(string key, int value) => null;
        public PhonePeripheral[] Peripherals() => [];
        public string? SetPeripheral(string id, string setting, int value, int? color, out PhonePeripheral? now) { now = null; return null; }
        public IPhoneTerminal OpenTerminal(Action<string> output, Action<string> ended) => throw new InvalidOperationException();
        public string? TerminalBlocked() => null;
        public void Record(string deviceName, string deviceId, string what) { }
        public PhoneGame[] Games() => [];
        public byte[]? Cover(string id, out string error) { error = ""; return null; }
        public string? Play(string id) => null;
        public string? Power(string action, string deviceName) => null;
        public PhoneMessage? Audio() => null;
        public string? SetVolume(string? app, int value) => null;
        public string? SetMute(string? app, bool muted) => null;
        public string? SetOutput(string id) => null;
        public string? Media(string key) => null;
        public PhoneShot? Shot(out string error) { error = ""; return null; }
        public string? SaveClip() => null;
        public string? Type(string text, bool enter) => null;
        public string Mac(IPAddress local) => "";
    }
}
