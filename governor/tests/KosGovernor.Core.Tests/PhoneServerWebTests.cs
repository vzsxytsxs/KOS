using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The iPhone web page's port end to end on loopback: HTTPS with a certificate from this PC's own authority, the page's files, and the WebSocket
/// that carries the phone API's messages. Host, Origin and DNS rebinding are refused before anything reaches the fake engine.
/// </summary>
public sealed partial class PhoneServerTests
{
    static readonly IPAddress WebAddress = IPAddress.Parse("192.168.1.20");
    static readonly X509Certificate2 WebCert = new(PhoneWeb.MakeCertificates([WebAddress, IPAddress.Parse("10.0.0.7")], "TEST", DateTimeOffset.UtcNow).LeafPfx);
    static readonly Dictionary<string, byte[]> WebFiles = new()
    {
        ["index.html"] = Encoding.UTF8.GetBytes("<!doctype html><title>KOS</title>"),
        ["app.js"] = Encoding.UTF8.GetBytes("console.log(1)"),
    };

    PhoneServer WebServer(bool app = false)
    {
        var port = FreePort();
        return new PhoneServer(_host, _store, app ? Cert : null, 0, _ => _allowed, () => _now, IPAddress.Loopback,
            new PhoneWebEndpoint(WebCert, port, [$"{WebAddress}:{port}", $"10.0.0.7:{port}"], name => WebFiles.GetValueOrDefault(name)));
    }

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>A browser's connection: TLS to the web port (the page's certificate), one raw HTTP request.</summary>
    sealed class Browser : IDisposable
    {
        readonly TcpClient _tcp = new();
        public readonly SslStream Ssl;

        public Browser(int port)
        {
            _tcp.Connect(IPAddress.Loopback, port);
            _tcp.ReceiveTimeout = 3000;
            Ssl = new SslStream(_tcp.GetStream(), false, (_, cert, _, _) => cert is not null && cert.GetRawCertData().SequenceEqual(WebCert.RawData));
            Ssl.AuthenticateAsClient(WebAddress.ToString());
        }

        /// <summary>Sends the request and reads the answer's status line and headers (and the body by Content-Length).</summary>
        public (int Status, Dictionary<string, string> Headers, byte[] Body) Request(string request)
        {
            Ssl.Write(Encoding.ASCII.GetBytes(request));
            Ssl.Flush();
            var head = new List<byte>();
            while (!(head.Count >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
            {
                var b = Ssl.ReadByte();
                if (b < 0) return (0, new(), []);
                head.Add((byte)b);
            }
            var lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var headers = lines.Skip(1).ToDictionary(l => l[..l.IndexOf(':')].ToLowerInvariant(), l => l[(l.IndexOf(':') + 1)..].Trim());
            var body = new byte[headers.TryGetValue("content-length", out var n) ? int.Parse(n) : 0];
            Ssl.ReadExactly(body);
            return (int.Parse(lines[0].Split(' ')[1]), headers, body);
        }

        public bool Closed()
        {
            try { return Ssl.Read(new byte[1]) == 0; }
            catch (IOException) { return true; }
        }

        public void Dispose() { Ssl.Dispose(); _tcp.Dispose(); }
    }

    static string Get(string path, int port, string? host = null, string? origin = null, bool upgrade = false, string method = "GET") =>
        $"{method} {path} HTTP/1.1\r\nHost: {host ?? $"{WebAddress}:{port}"}\r\n"
        + (origin is null ? "" : $"Origin: {origin}\r\n")
        + (upgrade ? "Upgrade: websocket\r\nConnection: keep-alive, Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n" : "")
        + "\r\n";

    /// <summary>The page's WebSocket, signed in or not: one JSON message per text message.</summary>
    sealed class WebPhone : IDisposable
    {
        readonly Browser _browser;
        readonly WebSocket _socket;

        public WebPhone(int port, string? origin = null)
        {
            _browser = new Browser(port);
            var (status, headers, _) = _browser.Request(Get("/ws", port, origin: origin ?? $"https://{WebAddress}:{port}", upgrade: true));
            Assert.Equal(101, status);
            Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", headers["sec-websocket-accept"]); // RFC 6455's own example
            _socket = WebSocket.CreateFromStream(_browser.Ssl, new WebSocketCreationOptions { IsServer = false, KeepAliveInterval = TimeSpan.Zero });
        }

        public void Send(string json) => _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult();
        public void SendBytes(byte[] b, WebSocketMessageType type) => _socket.SendAsync(b, type, true, default).GetAwaiter().GetResult();

        public JsonElement? Next()
        {
            var buffer = new byte[2_000_000];
            var length = 0;
            try
            {
                using var cancel = new CancellationTokenSource(3000);
                while (true)
                {
                    var r = _socket.ReceiveAsync(buffer.AsMemory(length), cancel.Token).AsTask().GetAwaiter().GetResult();
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    length += r.Count;
                    if (r.EndOfMessage) return JsonDocument.Parse(buffer.AsMemory(0, length)).RootElement;
                }
            }
            catch (OperationCanceledException ex) { throw new TimeoutException("the server neither answered nor closed", ex); }
            catch (Exception ex) when (ex is WebSocketException or IOException) { return null; }
        }

        public JsonElement Expect(string t)
        {
            while (Next() is { } m)
                if (m.GetProperty("t").GetString() == t) return m;
                else if (m.GetProperty("t").GetString() is not ("state" or "deck")) Assert.Fail($"expected {t}, got {m}");
            Assert.Fail($"expected {t}, the connection closed");
            return default;
        }

        public bool Closed() { while (Next() is not null) { } return true; }

        public void Dispose() { _socket.Dispose(); _browser.Dispose(); }
    }

    string OpenWebPairing() => _store.Change(s => PhoneWeb.StartPairing(s, _now));

    (string Id, string Token) WebPair(WebPhone c, string code)
    {
        c.Send($$"""{"t":"pair","n":1,"code":"{{code}}","name":"iPhone <15>"}""");
        var paired = c.Expect("paired");
        c.Expect("hello");
        return (paired.GetProperty("id").GetString()!, paired.GetProperty("token").GetString()!);
    }

    [Fact]
    public void The_web_page_pairs_with_its_typed_code_and_then_works_like_the_app()
    {
        using var server = WebServer();
        Assert.Equal(0, server.Port); // the app's port stays closed: only the web page is on
        var code = OpenWebPairing();
        string id, token;
        using (var c = new WebPhone(server.WebPort))
        {
            (id, token) = WebPair(c, code.ToLowerInvariant());
            Assert.Equal(12, c.Expect("state").GetProperty("cpu").GetInt32());
            c.Send("""{"t":"gamemode","n":2,"on":true}""");
            Assert.Equal(2, c.Expect("ok").GetProperty("n").GetInt32());
        }
        Assert.Equal([true], _host.Gamemode);
        var device = Assert.Single(_store.State.Devices);
        Assert.True(device.Web);
        Assert.Equal("iPhone 15", device.Name);

        using var again = new WebPhone(server.WebPort);
        again.Send($$"""{"t":"auth","n":3,"id":"{{id}}","token":"{{token}}"}""");
        Assert.Equal(PhoneServer.Version, again.Expect("hello").GetProperty("v").GetInt32());
    }

    [Fact]
    public void The_page_files_come_with_a_strict_policy_and_nothing_for_other_origins()
    {
        using var server = WebServer();
        var port = server.WebPort;
        using (var b = new Browser(port))
        {
            var (status, headers, body) = b.Request(Get("/", port));
            Assert.Equal(200, status);
            Assert.Equal(WebFiles["index.html"], body);
            Assert.Equal("text/html; charset=utf-8", headers["content-type"]);
            Assert.Equal($"default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self' wss://{WebAddress}:{port}; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'", headers["content-security-policy"]);
            Assert.Equal("nosniff", headers["x-content-type-options"]);
            Assert.Equal("no-referrer", headers["referrer-policy"]);
            Assert.DoesNotContain(headers.Keys, k => k.StartsWith("access-control-", StringComparison.Ordinal)); // no CORS
            Assert.True(b.Closed());
        }
        using (var b = new Browser(port)) Assert.Equal("text/javascript; charset=utf-8", b.Request(Get("/app.js", port)).Headers["content-type"]);
        using (var b = new Browser(port)) Assert.Equal(404, b.Request(Get("/favicon.ico", port)).Status); // not a file of the page
        using (var b = new Browser(port)) Assert.Equal(404, b.Request(Get("/../phone.json", port)).Status);
        using (var b = new Browser(port)) Assert.Equal(404, b.Request(Get("/index.html?x=1", port)).Status);
        Assert.Empty(_host.Asked);
    }

    [Theory]
    [InlineData("127.0.0.1:{port}", null)] // loopback: not an address the certificate names
    [InlineData("192.168.1.99:{port}", null)] // another address
    [InlineData("192.168.1.20", null)] // no port
    [InlineData("192.168.1.20:1", null)] // another port
    [InlineData("kos.example:{port}", null)] // DNS rebinding: a name that now points at this PC
    [InlineData("kos.example:{port}", "https://kos.example:{port}")] // ... with its own page's origin
    [InlineData("", null)] // empty
    [InlineData(null, null)] // none
    public void A_request_for_another_host_is_refused_before_anything_reaches_the_engine(string? host, string? origin)
    {
        using var server = WebServer();
        var port = server.WebPort;
        host = host?.Replace("{port}", port.ToString());
        origin = origin?.Replace("{port}", port.ToString());
        foreach (var path in new[] { "/", "/ws" })
        {
            using var b = new Browser(port);
            var request = host is null
                ? $"GET {path} HTTP/1.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nOrigin: https://{WebAddress}:{port}\r\n\r\n"
                : Get(path, port, host, origin ?? $"https://{WebAddress}:{port}", upgrade: path == "/ws");
            var (status, _, body) = b.Request(request);
            Assert.Equal(421, status);
            Assert.Empty(body);
            Assert.True(b.Closed());
        }
        AssertNothingReachedTheEngine();
    }

    [Theory]
    [InlineData("https://evil.example")] // another site's page
    [InlineData("https://evil.example:{port}")]
    [InlineData("http://192.168.1.20:{port}")] // not https
    [InlineData("https://10.0.0.7:{port}")] // another address of this PC: not the page this socket is for
    [InlineData("https://192.168.1.20")] // no port
    [InlineData("null")] // a sandboxed frame or a file
    [InlineData(null)] // none
    public void A_websocket_from_another_origin_is_refused_before_anything_reaches_the_engine(string? origin)
    {
        using var server = WebServer();
        var port = server.WebPort;
        var code = OpenWebPairing();
        using (var b = new Browser(port))
        {
            var request = origin is null ? Get("/ws", port, upgrade: true) : Get("/ws", port, origin: origin.Replace("{port}", port.ToString()), upgrade: true);
            Assert.Equal(403, b.Request(request).Status);
            Assert.True(b.Closed());
        }
        AssertNothingReachedTheEngine();
        Assert.NotNull(_store.State.WebPairCodeHash); // the code is still there: nothing was tried with it
        using var right = new WebPhone(port); // the page's own origin still works
        WebPair(right, code);
    }

    [Theory]
    [InlineData("POST / HTTP/1.1\r\nHost: {host}\r\nContent-Length: 0\r\n\r\n", 405)]
    [InlineData("GET /ws HTTP/1.1\r\nHost: {host}\r\nOrigin: https://{host}\r\n\r\n", 400)] // not a WebSocket request
    [InlineData("GET /ws HTTP/1.1\r\nHost: {host}\r\nOrigin: https://{host}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 8\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n", 400)]
    [InlineData("GET /ws HTTP/1.1\r\nHost: {host}\r\nOrigin: https://{host}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: short\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: {host}\r\nHost: {host}\r\n\r\n", 400)] // twice
    [InlineData("GET / HTTP/1.0\r\nHost: {host}\r\n\r\n", 400)]
    [InlineData("GET http://{host}/ HTTP/1.1\r\nHost: {host}\r\n\r\n", 400)]
    public void Anything_but_a_plain_get_is_refused(string request, int status)
    {
        using var server = WebServer();
        var host = $"{WebAddress}:{server.WebPort}";
        using var b = new Browser(server.WebPort);
        Assert.Equal(status, b.Request(request.Replace("{host}", host)).Status);
        AssertNothingReachedTheEngine();
    }

    [Fact]
    public void A_request_longer_than_the_limit_or_followed_by_data_is_closed()
    {
        using var server = WebServer();
        using (var b = new Browser(server.WebPort))
            Assert.Equal(400, b.Request($"GET / HTTP/1.1\r\nHost: {WebAddress}:{server.WebPort}\r\nX: {new string('a', PhoneWebFront.MaxHead)}\r\n\r\n").Status);
        using (var b = new Browser(server.WebPort))
            Assert.Equal(400, b.Request($"GET / HTTP/1.1\r\nHost: {WebAddress}:{server.WebPort}\r\n\r\nGET / HTTP/1.1\r\n\r\n").Status);
    }

    [Fact]
    public void What_any_site_on_the_iphone_can_send_does_not_lock_the_iphone_out()
    {
        using var server = WebServer();
        var port = server.WebPort;
        var code = OpenWebPairing();
        for (var i = 0; i < PhoneServer.MaxFailures + 2; i++)
        {
            // another site's page: a POST, a WebSocket with its own Origin, a request it aborts, a TLS handshake it drops
            using (var b = new Browser(port)) Assert.Equal(405, b.Request(Get("/", port, method: "POST")).Status);
            using (var b = new Browser(port)) Assert.Equal(403, b.Request(Get("/ws", port, origin: "https://evil.example", upgrade: true)).Status);
            using (var b = new Browser(port)) b.Ssl.Write("GET / HTTP/1.1\r\n"u8.ToArray());
            using (var tcp = new TcpClient()) tcp.Connect(IPAddress.Loopback, port);
        }
        Thread.Sleep(300); // the server's side of the dropped ones
        using var right = new WebPhone(port);
        WebPair(right, code);
    }

    [Fact]
    public void Wrong_codes_on_the_page_s_websocket_count_against_the_address()
    {
        using var server = WebServer();
        OpenWebPairing();
        for (var i = 0; i < PhoneServer.MaxFailures; i++)
        {
            using var c = new WebPhone(server.WebPort);
            c.Send("""{"t":"pair","n":1,"code":"AAAAA-AAAAA","name":"x"}""");
            Assert.Contains(c.Expect("error").GetProperty("error").GetString(), new[] { "pair-code", "pair-closed" }); // the 5th drops the code too
        }
        using var tcp = new TcpClient();
        tcp.Connect(IPAddress.Loopback, server.WebPort);
        tcp.ReceiveTimeout = 3000;
        Assert.Equal(0, tcp.GetStream().Read(new byte[1]));
    }

    [Fact]
    public void Requests_for_another_host_count_against_the_address()
    {
        using var server = WebServer();
        for (var i = 0; i < PhoneServer.MaxFailures; i++)
        {
            using var b = new Browser(server.WebPort);
            Assert.Equal(421, b.Request(Get("/", server.WebPort, host: "kos.example")).Status);
        }
        // blocked now: closed before TLS, the page's own request too
        using var tcp = new TcpClient();
        tcp.Connect(IPAddress.Loopback, server.WebPort);
        tcp.ReceiveTimeout = 3000;
        Assert.Equal(0, tcp.GetStream().Read(new byte[1]));
    }

    [Fact]
    public void Tokens_work_only_on_their_own_side()
    {
        using var server = WebServer(app: true);
        string appId, appToken, webId, webToken;
        var appCode = OpenPairing();
        using (var c = new Client(server.Port)) (appId, appToken) = Pair(c, appCode);
        using (var c = new WebPhone(server.WebPort)) (webId, webToken) = WebPair(c, OpenWebPairing());

        using (var c = new WebPhone(server.WebPort))
        {
            c.Send($$"""{"t":"auth","n":1,"id":"{{appId}}","token":"{{appToken}}"}""");
            Assert.Equal("auth", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
        using (var c = new Client(server.Port))
        {
            c.Send($$"""{"t":"auth","n":1,"id":"{{webId}}","token":"{{webToken}}"}""");
            Assert.Equal("auth", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
        // and a code: the app's never pairs on the web port, the web page's never on the app's
        var code = OpenPairing();
        using (var c = new WebPhone(server.WebPort))
        {
            c.Send($$"""{"t":"pair","n":1,"code":"{{code}}","name":"x"}""");
            Assert.Equal("pair-closed", c.Expect("error").GetProperty("error").GetString());
        }
        var webCode = OpenWebPairing();
        using (var c = new Client(server.Port))
        {
            c.Send($$"""{"t":"pair","n":1,"code":"{{webCode}}","name":"x"}""");
            Assert.Equal("pair-code", c.Expect("error").GetProperty("error").GetString());
        }
        Assert.Equal(2, _store.State.Devices.Count);
    }

    [Fact]
    public void The_terminal_is_never_opened_from_the_web_page()
    {
        _store.Change(s =>
        {
            s.TerminalEnabled = true;
            return PhoneTerminal.SetPin(s, "123456");
        });
        using var server = WebServer();
        using var c = new WebPhone(server.WebPort);
        WebPair(c, OpenWebPairing());
        _store.Change(s => { foreach (var d in s.Devices) d.Terminal = true; return 0; }); // even allowed in the toolbox
        c.Send("""{"t":"term-open","n":5,"pin":"123456"}""");
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        Assert.Null(_host.Terminal);
        lock (_host.Events) Assert.Empty(_host.Events);
    }

    [Fact]
    public void A_message_longer_than_a_line_or_not_text_ends_the_connection()
    {
        using var server = WebServer();
        var code = OpenWebPairing();
        using (var c = new WebPhone(server.WebPort))
        {
            c.Send("{\"t\":\"ping\",\"x\":\"" + new string('a', PhoneServer.MaxLine) + "\"}");
            Assert.True(c.Closed());
        }
        using (var c = new WebPhone(server.WebPort))
        {
            c.SendBytes(Encoding.UTF8.GetBytes("""{"t":"ping"}"""), WebSocketMessageType.Binary);
            Assert.True(c.Closed());
        }
        using (var c = new WebPhone(server.WebPort)) WebPair(c, code); // the code survived: neither got that far
    }

    [Fact]
    public void A_web_page_screenshot_longer_than_a_line_reaches_it()
    {
        _store.State.ShotEnabled = true;
        using var server = WebServer();
        server.Update(_store.State); // the engine reads the switches from the saved state
        using var c = new WebPhone(server.WebPort);
        WebPair(c, OpenWebPairing());
        c.Send("""{"t":"shot","n":9}""");
        Assert.Equal(_host.ShotBytes!.Length, Convert.FromBase64String(c.Expect("shot").GetProperty("image").GetString()!).Length);
    }

    void AssertNothingReachedTheEngine()
    {
        lock (_host.Asked) Assert.Empty(_host.Asked);
        lock (_host.Gamemode) Assert.Empty(_host.Gamemode);
        lock (_host.Events) Assert.Empty(_host.Events);
        Assert.Empty(_store.State.Devices);
    }
}
