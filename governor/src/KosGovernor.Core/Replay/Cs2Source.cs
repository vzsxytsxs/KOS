using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>
/// CS2's Game State Integration file (game\csgo\cfg\gamestate_integration_kos.cfg): where CS2 posts and the password made on this PC. It
/// is there only while the switch is on. The game's folder is the user's, so it is read, written and deleted with the user's rights, and a
/// file of that name that isn't KOS's is never touched. The password is kept nowhere else: CS2 reads the file only as it starts, so an
/// engine that starts later takes the one already there.
/// </summary>
public static class Cs2Config
{
    public const string FileName = "gamestate_integration_kos.cfg";
    public const int Port = 47918, AppId = 730;
    const string Block = "KOS automatic clips";

    /// <summary>CS2's cfg folder from Steam's own files; null when CS2 isn't installed.</summary>
    public static string? Folder(string? steam) =>
        steam is not null && SteamLibrary.Installed(steam).FirstOrDefault(g => g.AppId == AppId) is { InstallDir.Length: > 0 } g && g.InstallDir.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && g.InstallDir != ".."
        && Path.Combine(g.Library, "steamapps", "common", g.InstallDir, "game", "csgo", "cfg") is var cfg && Directory.Exists(cfg) ? cfg : null;

    internal static string Text(string token) => $$"""
        "{{Block}}"
        {
            "uri" "http://127.0.0.1:{{Port}}/"
            "timeout" "1.1"
            "buffer" "0.1"
            "throttle" "0.5"
            "heartbeat" "20.0"
            "auth"
            {
                "token" "{{token}}"
            }
            "data"
            {
                "provider" "1"
                "map" "1"
                "player_id" "1"
                "player_state" "1"
            }
        }
        """;

    /// <summary>Whether a file's text is KOS's own, and its password when it still has one.</summary>
    static (bool Ours, string? Token) Look(string? text) =>
        Vdf.Parse(text)?.Block(Block) is { } b ? (true, b.Block("auth")?.Text("token") is { Length: 64 } t && t.All(char.IsAsciiHexDigitLower) ? t : null) : (false, null);

    /// <summary>The file as it should be, written only when it isn't; its password.</summary>
    public static string Ensure(string folder)
    {
        var path = Path.Combine(folder, FileName);
        string? token = null;
        if (File.Exists(path))
        {
            var text = SteamLibrary.ReadSmall(path);
            (var ours, token) = Look(text);
            if (!ours) throw new IOException(Txt.AutoClipFileTaken(path));
            if (token is not null && text == Text(token)) return token;
        }
        token ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        File.WriteAllText(path, Text(token));
        return token;
    }

    public static void Remove(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (File.Exists(path) && Look(SteamLibrary.ReadSmall(path)).Ours) File.Delete(path);
    }

    /// <summary>For the installed game, as the signed-in user: the file's password with the switch on, null (and no file) with it off.</summary>
    public static string? Apply(bool on)
    {
        if (Folder(SteamLibrary.SteamPath()) is not { } folder) return on ? throw new IOException(Txt.AutoClipCs2NotFound) : null;
        return UserLaunch.AsStandardUser(() => { if (on) return Ensure(folder); Remove(folder); return null; });
    }
}

/// <summary>
/// Where CS2 posts: 127.0.0.1 only, open only while the switch is on, the replay records and CS2 is open. Any program of this PC can
/// connect, so a post is read only up to <see cref="MaxBody"/>, one at a time, each within <see cref="RequestTimeout"/>, at most
/// <see cref="MaxPerSecond"/> a second, and counts only with the file's password. A web page's request (it has an Origin, or another Host) is refused.
/// </summary>
internal sealed class Cs2Listener : IDisposable
{
    public const int MaxHead = 4096, MaxBody = 64 * 1024, MaxPerSecond = 20;
    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);
    readonly TcpListener _listener;
    readonly byte[] _token;
    readonly Action<JsonElement> _post;
    volatile bool _stopped;
    bool _refusedLogged, _acceptLogged;

    internal IPEndPoint Address => (IPEndPoint)_listener.LocalEndpoint;
    public int Port => Address.Port;

    /// <param name="post">Called on the listener's own thread with each post that has the password.</param>
    public Cs2Listener(string token, Action<JsonElement> post, int port = Cs2Config.Port)
    {
        (_token, _post) = (Encoding.UTF8.GetBytes(token), post);
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Server.ExclusiveAddressUse = true;
        _listener.Start(4);
        new Thread(Loop) { IsBackground = true, Name = "KOS CS2 events" }.Start();
    }

    void Loop()
    {
        var (second, taken) = (0L, 0);
        while (!_stopped)
        {
            try
            {
                TcpClient taking;
                try { taking = _listener.AcceptTcpClient(); }
                catch (Exception ex) when (!_stopped && ex is SocketException or InvalidOperationException)
                {
                    if (!_acceptLogged) { _acceptLogged = true; Log.Warn($"Automatic clips: taking a connection failed; others aren't logged: {ex.Message}"); }
                    Thread.Sleep(500); // never a busy loop
                    continue;
                }
                using var client = taking;
                var now = Environment.TickCount64;
                if (now - second >= 1000) (second, taken) = (now, 0);
                if (++taken > MaxPerSecond) Thread.Sleep((int)Math.Max(0, 1000 - (now - second))); // a flood waits, and never keeps a core busy
                using var deadline = new Timer(_ => client.Close(), null, RequestTimeout, Timeout.InfiniteTimeSpan); // the whole post, however slowly it comes
                var stream = client.GetStream();
                var status = Take(stream);
                if (status[0] != '2' && !_refusedLogged) { _refusedLogged = true; Log.Warn($"Automatic clips: a request that isn't CS2's was refused ({status}); others aren't logged."); }
                stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { } // the connection broke, or the port was closed (the loop then ends)
            catch (Exception ex) { Log.Error("Automatic clips: a post from CS2 failed", ex); }
        }
    }

    string Take(Stream stream)
    {
        var buffer = new byte[MaxHead + MaxBody];
        int length = 0, end;
        while ((end = buffer.AsSpan(0, Math.Min(length, MaxHead)).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (length >= MaxHead) return "431 Request Header Fields Too Large";
            var read = stream.Read(buffer, length, MaxHead - length);
            if (read == 0) return "400 Bad Request";
            length += read;
        }
        if (PhoneWebFront.Parse(Encoding.ASCII.GetString(buffer, 0, end)) is not { } head) return "400 Bad Request";
        if (head.Headers.ContainsKey("origin") || !head.Headers.TryGetValue("host", out var host) || host != $"127.0.0.1:{Port}") return "403 Forbidden";
        if (head.Method != "POST") return "405 Method Not Allowed";
        if (!head.Headers.TryGetValue("content-length", out var size) || !int.TryParse(size, System.Globalization.NumberStyles.None, null, out var body)) return "411 Length Required";
        if (body > MaxBody) return "413 Content Too Large";
        var start = end + 4;
        while (length < start + body)
        {
            var read = stream.Read(buffer, length, start + body - length);
            if (read == 0) return "400 Bad Request";
            length += read;
        }
        try
        {
            using var json = JsonDocument.Parse(buffer.AsMemory(start, body), new() { MaxDepth = 16 });
            var token = Cs2Events.Get(json.RootElement, "auth") is { } auth ? Cs2Events.Text(auth, "token") : null;
            if (token is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), _token)) return "403 Forbidden";
            if (!_stopped) _post(json.RootElement);
            return "200 OK";
        }
        catch (JsonException) { return "400 Bad Request"; }
    }

    public void Dispose()
    {
        _stopped = true;
        _listener.Stop();
    }
}
