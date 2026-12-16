using System.Net;
using System.Net.Sockets;
using System.Text;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The iPhone web page stays closed in every published build until the iPhone tests that block it pass (docs/phone-api.md, Web page): it
/// opens only in a build made with -p:KosWebClient=true, which no build script passes. And its profile's port.
/// </summary>
public sealed class PhoneWebGateTests
{
    static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void This_build_can_not_open_the_web_page()
    {
        Assert.False(PhoneWeb.Built); // CI and every publish build without the switch
        var on = new PhoneApiState { WebEnabled = true, ProfilePath = "x.mobileconfig", ProfileUntilUtc = Now.AddMinutes(1) };
        Assert.Equal(new PhoneApiRunner.Wanted(false, false, null), PhoneApiRunner.Wants(on, PhoneWeb.Built, Now));
    }

    [Fact]
    public void The_saved_state_opens_only_what_its_switches_say()
    {
        Assert.Equal(default, PhoneApiRunner.Wants(null, true, Now));
        Assert.Equal(new PhoneApiRunner.Wanted(true, false, null), PhoneApiRunner.Wants(new PhoneApiState { Enabled = true, WebEnabled = true }, false, Now));
        Assert.Equal(new PhoneApiRunner.Wanted(false, true, null), PhoneApiRunner.Wants(new PhoneApiState { WebEnabled = true }, true, Now));
        var offering = new PhoneApiState { WebEnabled = true, ProfilePath = "x.mobileconfig", ProfileUntilUtc = Now.AddMinutes(1) };
        Assert.Equal(new PhoneApiRunner.Wanted(false, true, "x.mobileconfig"), PhoneApiRunner.Wants(offering, true, Now));
        Assert.Null(PhoneApiRunner.Wants(offering, true, Now.AddMinutes(2)).Profile); // the window ended
        offering.WebEnabled = false;
        Assert.Null(PhoneApiRunner.Wants(offering, true, Now).Profile); // never without the page
    }

    [Fact]
    public void No_build_or_release_script_makes_a_web_page_build()
    {
        var root = Root();
        // every script, workflow, response file and project of the repository (bin, obj and other checkouts aside): none sets the switch
        string[] kinds = [".ps1", ".psm1", ".cmd", ".bat", ".yml", ".yaml", ".rsp", ".props", ".targets", ".csproj", ".sln", ".py", ".sh"];
        var files = Files(root).Where(f => kinds.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
        Assert.Contains(files, f => f.EndsWith(@".github\workflows\release.yml", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith(@"installer\build-release.ps1", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith(@"governor\src\KosGovernor.Engine\KosGovernor.Engine.csproj", StringComparison.Ordinal));
        var props = Path.Combine(root, "Directory.Build.props");
        Assert.Empty(files.Where(f => f != props && File.ReadAllText(f).Contains("KosWebClient", StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetRelativePath(root, f)));
        // the switch is a define of its own, set only by that property from the command line (an environment variable leaves it off)
        var text = File.ReadAllText(props);
        Assert.Contains("<PropertyGroup Condition=\"'$(KosWebClient)' == 'true' and '$([System.Environment]::GetEnvironmentVariable(`KosWebClient`))' == ''\">", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "KOS_WEB_CLIENT"));
    }

    static IEnumerable<string> Files(string dir)
    {
        foreach (var f in Directory.EnumerateFiles(dir)) yield return f;
        foreach (var d in Directory.EnumerateDirectories(dir))
            if (Path.GetFileName(d) is not ("bin" or "obj" or ".git" or "node_modules" or ".gradle" or "build" or "worktrees" or "TestResults"))
                foreach (var f in Files(d)) yield return f;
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
        lock (downloads) Assert.Equal([IPAddress.Loopback], downloads);
        Assert.True(s2.Stopped);
        Assert.Throws<SocketException>(() => new TcpClient().Connect(IPAddress.Loopback, port)); // closed after one download
    }

    [Fact]
    public void Requests_for_another_host_close_the_profiles_port_to_that_address_but_a_page_s_requests_do_not()
    {
        var profile = Encoding.UTF8.GetBytes("profile");
        using var server = Serve(profile, out var port, []);
        var host = $"192.168.1.20:{port}";
        for (var i = 0; i < PhoneProfileServer.MaxRefused + 2; i++) // what any page can send: another name, a POST
        {
            Assert.StartsWith("HTTP/1.1 404", Request(port, $"GET /x.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
            Assert.StartsWith("HTTP/1.1 405", Request(port, $"POST /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"));
        }
        for (var i = 0; i < PhoneProfileServer.MaxRefused; i++)
            Assert.StartsWith("HTTP/1.1 421", Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: kos.example:{port}\r\n\r\n"));
        string answer;
        try { answer = Request(port, $"GET /abc.mobileconfig HTTP/1.1\r\nHost: {host}\r\n\r\n"); }
        catch (IOException) { answer = ""; } // reset: closed with the request unread
        Assert.Equal("", answer); // closed unread now
        Assert.False(server.Stopped);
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

    static string Root()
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
        public string Mac(IPAddress local) => "";
    }
}
