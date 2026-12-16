using System.Net;
using System.Net.Sockets;
using System.Text;

namespace KosGovernor.Core;

/// <summary>
/// The profile's port (docs/phone-api.md, Web page): plain HTTP, open only while the toolbox's iPhone screen offers the profile (at most
/// <see cref="KosToolbox.Core.Phone.PhoneWeb.ProfileWindow"/>) and only until the first complete download. One GET of the random file name,
/// with a Host that is one of this PC's addresses and the port; anything else is answered with an error and closed. Who downloaded it goes to
/// the toolbox through the state (<paramref name="downloaded"/>), which shows it; the file name itself is never logged. Connections are taken one
/// at a time, each with a short time limit.
/// </summary>
public sealed class PhoneProfileServer : IDisposable
{
    internal static TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    /// <summary>Requests for another host or that ran out of time: after this many from an address, its connections are closed unread (no other
    /// program's request holds the one slot for long); only that many refusals are logged in all. Other refusals (a page can send them) aren't counted.</summary>
    public const int MaxRefused = 5;
    readonly Dictionary<IPAddress, int> _refused = new(); // the accept thread's only
    int _logged;
    readonly TcpListener _listener;
    readonly Thread _accept;
    readonly Timer _until;
    volatile bool _stopped, _closed;
    int _disposed;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    /// <summary>Done: the window ended or the profile was downloaded once (the port is closed).</summary>
    public bool Stopped => _closed;
    public string Path { get; }

    public PhoneProfileServer(byte[] profile, string path, int port, IReadOnlyList<string> hosts, TimeSpan window, Func<IPAddress, bool> allowed,
        Action<IPAddress> downloaded, IPAddress? bind = null)
    {
        Path = path;
        _listener = new TcpListener(bind ?? IPAddress.Any, port);
        _listener.Server.ExclusiveAddressUse = true; // no other program can take the port beside it: the toolbox also checks who listens
        _listener.Start(4);
        _until = new Timer(_ => Dispose(), null, window, Timeout.InfiniteTimeSpan);
        _accept = new Thread(() => Loop(profile, hosts, allowed, downloaded)) { IsBackground = true, Name = "KOS phone profile" };
        _accept.Start();
    }

    void Loop(byte[] profile, IReadOnlyList<string> hosts, Func<IPAddress, bool> allowed, Action<IPAddress> downloaded)
    {
        while (!_stopped)
        {
            IPAddress? remote = null;
            try
            {
                using var client = _listener.AcceptTcpClient();
                remote = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
                if (!allowed(remote) || _refused.GetValueOrDefault(remote) >= MaxRefused) continue;
                client.ReceiveTimeout = client.SendTimeout = (int)RequestTimeout.TotalMilliseconds;
                var stream = client.GetStream();
                var request = PhoneWebFront.ReadHead(stream) is { } head ? PhoneWebFront.Parse(head) : null;
                string? status = request is not { } r ? "400 Bad Request"
                    : !r.Headers.TryGetValue("host", out var host) || !hosts.Contains(host, StringComparer.OrdinalIgnoreCase) ? "421 Misdirected Request"
                    : r.Method != "GET" ? "405 Method Not Allowed"
                    : r.Target != "/" + Path ? "404 Not Found"
                    : null;
                if (status is not null)
                {
                    stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                    Refused(remote, status, counted: status.StartsWith("421", StringComparison.Ordinal));
                    continue;
                }
                stream.Write(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 200 OK\r\nContent-Type: application/x-apple-aspen-config\r\nContent-Disposition: attachment; filename=\"kos-engine.mobileconfig\"\r\n"
                    + $"Content-Length: {profile.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"));
                stream.Write(profile);
                stream.Flush();
                client.Client.Shutdown(SocketShutdown.Send);
                Log.Info($"Phone profile: downloaded by {remote}; the port closes.");
                downloaded(remote);
                Dispose(); // one complete download: done
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                if (_stopped) return; // closed meanwhile: the next connection's failure isn't the loop's
                if (remote is not null) Refused(remote, "no request in time, or closed", counted: true);
            }
            catch (Exception ex)
            {
                Log.Error("Phone profile: a request failed", ex);
            }
        }
    }

    void Refused(IPAddress remote, string why, bool counted)
    {
        var n = counted ? _refused[remote] = _refused.GetValueOrDefault(remote) + 1 : 0;
        if (++_logged <= MaxRefused) Log.Warn($"Phone profile: a request from {remote} refused ({why}){(n == MaxRefused ? "; its next connections are closed unread" : "")}.");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stopped = true;
        _until.Dispose();
        _listener.Stop();
        _closed = true; // only once the port is closed
    }
}
