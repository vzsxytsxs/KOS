using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace KosGovernor.Core;

/// <summary>
/// The web page's port: its certificate (signed by this PC's own authority, <see cref="KosToolbox.Core.Phone.PhoneWeb"/>), the port, and the
/// only Host values it answers to ("address:port" for each address the certificate names).
/// </summary>
/// <param name="Files">The page's files by name (index.html, app.js...); the engine's embedded ones by default.</param>
public sealed record PhoneWebEndpoint(X509Certificate2 Cert, int Port, IReadOnlyList<string> Hosts, Func<string, byte[]?>? Files = null);

/// <summary>
/// HTTP over the web page's TLS connection, before any message reaches the phone API: one GET, nothing else. The request is read whole (at most
/// <see cref="MaxHead"/> bytes) and refused unless its Host is one of this PC's addresses with the port (a name pointed at this PC, DNS
/// rebinding, is refused). A page file is answered with a strict content security policy and the connection closed. <c>/ws</c> becomes a
/// WebSocket only with the WebSocket headers and an Origin exactly this page's own (another site's page, or none, is refused). No answer allows
/// another origin (no CORS), and nothing is done for a GET or a cookie: actions only come as messages on a WebSocket signed in with a token.
/// </summary>
internal static class PhoneWebFront
{
    public const int MaxHead = 4096, MaxHeaders = 48;
    /// <summary>A send on the WebSocket that takes longer (a phone that stopped reading) ends the connection.</summary>
    internal static TimeSpan SendTimeout = TimeSpan.FromSeconds(10);
    const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"; // RFC 6455 §1.3

    /// <summary>What a request came to: a WebSocket, a page file answered (both null), or refused (why, for the log, and the status sent).</summary>
    public readonly record struct Result(WebSocket? Socket, string? Refused, int Status = 0);

    static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8",
        [".webmanifest"] = "application/manifest+json", [".png"] = "image/png", [".svg"] = "image/svg+xml",
    };

    public static Result Serve(Stream stream, PhoneWebEndpoint web)
    {
        if (ReadHead(stream) is not { } head) return Refuse(stream, 400, "not a request");
        if (Parse(head) is not { } request) return Refuse(stream, 400, "malformed request");
        var (method, target, headers) = request;

        // Host first: a name that points at this PC (DNS rebinding) or another address gets nothing, not even a page file
        if (!headers.TryGetValue("host", out var host) || !web.Hosts.Contains(host, StringComparer.OrdinalIgnoreCase))
            return Refuse(stream, 421, "not this PC's address");
        if (method != "GET") return Refuse(stream, 405, "not a GET");

        if (target == "/ws")
        {
            if (!headers.TryGetValue("origin", out var origin) || !string.Equals(origin, "https://" + host, StringComparison.OrdinalIgnoreCase))
                return Refuse(stream, 403, "another origin");
            if (!headers.TryGetValue("upgrade", out var upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase)
                || !headers.TryGetValue("connection", out var connection) || !connection.Split(',').Any(t => t.Trim().Equals("upgrade", StringComparison.OrdinalIgnoreCase))
                || !headers.TryGetValue("sec-websocket-version", out var version) || version != "13"
                || !headers.TryGetValue("sec-websocket-key", out var key) || !IsKey(key))
                return Refuse(stream, 400, "not a WebSocket request");
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + WebSocketGuid)));
            Write(stream, $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n", []);
            return new Result(WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.Zero }), null);
        }

        var name = target == "/" ? "index.html" : target[1..];
        var type = name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.') ? Types.GetValueOrDefault(Path.GetExtension(name)) : null;
        var body = type is null ? null : (web.Files ?? Embedded)(name);
        if (body is null)
        {
            Write(stream, Head("404 Not Found", "text/plain; charset=utf-8", 0, host), []); // not counted: browsers ask for icons of their own
            return new Result(null, null);
        }
        Write(stream, Head("200 OK", type!, body.Length, host), body);
        return new Result(null, null);
    }

    static string Head(string status, string type, int length, string host) =>
        $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {length}\r\nCache-Control: no-cache\r\n"
        + $"Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self' wss://{host}; "
        + "manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n"
        + "X-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\nCross-Origin-Resource-Policy: same-origin\r\n"
        + "Cross-Origin-Opener-Policy: same-origin\r\nConnection: close\r\n\r\n";

    static Result Refuse(Stream stream, int status, string why)
    {
        try { Write(stream, $"HTTP/1.1 {status} {(status == 421 ? "Misdirected Request" : status == 403 ? "Forbidden" : status == 405 ? "Method Not Allowed" : "Bad Request")}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", []); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } // gone already
        return new Result(null, why, status);
    }

    static void Write(Stream stream, string head, byte[] body)
    {
        stream.Write(Encoding.ASCII.GetBytes(head));
        if (body.Length > 0) stream.Write(body);
        stream.Flush();
    }

    static bool IsKey(string key)
    {
        Span<byte> bytes = stackalloc byte[18];
        return key.Length == 24 && Convert.TryFromBase64String(key, bytes, out var n) && n == 16;
    }

    /// <summary>The request's head up to the blank line; null when it is longer than <see cref="MaxHead"/> or anything follows it (a browser waits for the answer).</summary>
    internal static string? ReadHead(Stream stream)
    {
        var buffer = new byte[MaxHead];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = stream.Read(buffer, length, buffer.Length - length);
            if (read == 0) return null;
            length += read;
            var end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return end + 4 == length ? Encoding.ASCII.GetString(buffer, 0, end) : null;
        }
        return null;
    }

    /// <summary>The method, the path and the headers (names in lower case); null when malformed or a header comes twice.</summary>
    internal static (string Method, string Target, Dictionary<string, string> Headers)? Parse(string head)
    {
        var lines = head.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || first[2] != "HTTP/1.1" || !first[1].StartsWith('/') || lines.Length - 1 > MaxHeaders) return null;
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0 || line.Any(c => c < 0x20 && c != '\t' || c > 0x7E)) return null;
            if (!headers.TryAdd(line[..colon].Trim().ToLowerInvariant(), line[(colon + 1)..].Trim())) return null; // twice: which one would count?
        }
        return (first[0], first[1], headers);
    }

    /// <summary>The page's files, embedded in the engine (KosGovernor.Core.csproj, kosweb/).</summary>
    static byte[]? Embedded(string name)
    {
        using var s = typeof(PhoneWebFront).Assembly.GetManifestResourceStream("kosweb/" + name);
        if (s is null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>The phone API's messages as WebSocket text messages: at most <see cref="PhoneServer.MaxLine"/> bytes each, text only.</summary>
    internal sealed class WebSocketChannel(WebSocket socket) : PhoneServer.IPhoneChannel
    {
        readonly byte[] _buffer = new byte[PhoneServer.MaxLine + 1];

        public string? Next(TimeSpan timeout)
        {
            using var cancel = new CancellationTokenSource(timeout);
            var length = 0;
            while (true)
            {
                var r = socket.ReceiveAsync(_buffer.AsMemory(length), cancel.Token).AsTask().GetAwaiter().GetResult();
                if (r.MessageType == WebSocketMessageType.Close) return null;
                if (r.MessageType != WebSocketMessageType.Text) throw new IOException("Only text messages are taken.");
                length += r.Count;
                if (length > PhoneServer.MaxLine) throw new IOException("A message longer than the phone API allows.");
                if (r.EndOfMessage) return Encoding.UTF8.GetString(_buffer, 0, length);
            }
        }

        public void Write(string json)
        {
            using var cancel = new CancellationTokenSource(SendTimeout);
            socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, cancel.Token).GetAwaiter().GetResult();
        }
    }
}
