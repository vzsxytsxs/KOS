using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using KosToolbox.Core.Phone;

namespace KosGovernor.Core;

/// <summary>What the phone API reads and does on the engine (a fake one in the tests).</summary>
public interface IPhoneHost
{
    /// <summary>The readings now (called once a second on the server's own thread while a phone is connected).</summary>
    PhoneSnapshot Read();
    /// <summary>The first phone connected (true) or the last one left: sensors are opened only in between.</summary>
    void Sampling(bool on);
    void SetGamemode(bool on);
    /// <summary>Null when done; otherwise why not (English).</summary>
    string? SetProfile(int index);
    /// <summary>The ids of the Stream Deck buttons whose program runs now.</summary>
    string[] Running(IReadOnlyList<DeckButton> deck);
    /// <summary>A Stream Deck button the toolbox saved (never what the phone sent): null when done, else the error for the phone.</summary>
    string? Press(DeckButton button, bool hold);
    /// <summary>One gamemode or thread director option (<see cref="PhoneOptions"/>), saved as KOS Governor saves it: null when done, else why not (English).</summary>
    string? SetOption(string key, int value);
    /// <summary>The supported peripherals, read now (only when the phone asks).</summary>
    PhonePeripheral[] Peripherals();
    /// <summary>One peripheral setting, checked against the device's own report and read back: null when done (<paramref name="now"/>), else the error for the phone.</summary>
    string? SetPeripheral(string id, string setting, int value, int? color, out PhonePeripheral? now);
}

/// <summary>Where pairing and tokens are read and saved: the phone API's state file (a store in memory in the tests).</summary>
public interface IPhoneStore
{
    T Change<T>(Func<PhoneApiState, T> change);
}

public sealed class PhoneFileStore : IPhoneStore
{
    public T Change<T>(Func<PhoneApiState, T> change) => PhoneApi.Change(change);
}

/// <summary>
/// KOS Engine's phone API (docs/phone-api.md): TLS over TCP on the local network, one JSON object per line. A phone pairs once with the
/// one-time code of the toolbox's QR code (it pins this certificate), then connects with its own token; the engine then sends what changed
/// once a second, and takes the closed list of actions. Only built while the API is on: off, the engine has no socket and no thread for it.
/// Limits: <see cref="MaxConnections"/> connections, lines up to <see cref="MaxLine"/> bytes, time limits on every step, and an address
/// that fails <see cref="MaxFailures"/> times is refused for <see cref="BlockTime"/>.
/// </summary>
public sealed class PhoneServer : IDisposable
{
    public const int MaxConnections = 4, MaxUnsignedPerAddress = 2, MaxLine = 1024, MaxFailures = 5, Version = 1;
    public static readonly TimeSpan BlockTime = TimeSpan.FromMinutes(5), FailureWindow = TimeSpan.FromMinutes(5);
    /// <summary>Per read; <see cref="SignInTimeout"/> bounds the whole way from the connection to signed in (a byte every few seconds can't hold a slot).</summary>
    internal static TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5), FirstLineTimeout = TimeSpan.FromSeconds(10), IdleTimeout = TimeSpan.FromSeconds(45),
        SignInTimeout = TimeSpan.FromSeconds(15);
    internal static int SampleMs = 1000;

    readonly IPhoneHost _host;
    readonly IPhoneStore _store;
    readonly X509Certificate2 _cert;
    readonly Func<IPAddress, bool> _allowed;
    readonly Func<DateTime> _now;
    readonly TcpListener _listener;
    readonly Thread _accept;
    readonly object _lock = new();
    readonly List<Connection> _connections = new();
    readonly Dictionary<IPAddress, (int Count, DateTime First, DateTime Until)> _failures = new();
    readonly AutoResetEvent _poke = new(false);
    Thread? _sampler;
    volatile IReadOnlyList<DeckButton> _deck = [];
    volatile bool _stopped;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    /// <summary>Phones connected and signed in now (the status window).</summary>
    public int Clients { get { lock (_lock) return _connections.Count(c => c.Device is not null); } }

    /// <param name="allowed">Whether a remote address may connect at all (this PC's local networks; any in the tests).</param>
    public PhoneServer(IPhoneHost host, IPhoneStore store, X509Certificate2 cert, int port, Func<IPAddress, bool> allowed, Func<DateTime>? now = null, IPAddress? bind = null)
    {
        (_host, _store, _cert, _allowed, _now) = (host, store, cert, allowed, now ?? (() => DateTime.UtcNow));
        _listener = new TcpListener(bind ?? IPAddress.Any, port);
        _listener.Server.ExclusiveAddressUse = true; // no other program can take the port beside it
        _listener.Start(MaxConnections);
        _accept = new Thread(AcceptLoop) { IsBackground = true, Name = "KOS phone API" };
        _accept.Start();
    }

    /// <summary>Sends the readings now (gamemode or the profile just changed), not at the next second.</summary>
    public void Poke() => _poke.Set();

    /// <summary>
    /// The saved state changed (or the server just started): closes the connections of phones no longer in <paramref name="state"/> (revoked
    /// in the toolbox) and sends the Stream Deck to the phones when it changed.
    /// </summary>
    public void Update(PhoneApiState state)
    {
        var deck = state.Deck.Select(Copy).ToList();
        var changed = !SameDeck(_deck, deck);
        if (changed) _deck = deck;
        List<Connection> signedIn;
        lock (_lock)
        {
            foreach (var c in _connections.Where(c => c.Device is { } d && !state.Devices.Any(x => x.Id == d)).ToList()) c.Close();
            signedIn = _connections.Where(c => c.Device is not null).ToList();
        }
        if (changed) foreach (var c in signedIn) c.SendDeck();
        _poke.Set();
    }

    static DeckButton Copy(DeckButton b) => new() { Id = b.Id, Name = b.Name, Path = b.Path, Arguments = b.Arguments, Icon = b.Icon };

    static bool SameDeck(IReadOnlyList<DeckButton> a, IReadOnlyList<DeckButton> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Id == p.Second.Id && p.First.Name == p.Second.Name && p.First.Path == p.Second.Path
            && p.First.Arguments == p.Second.Arguments && p.First.Icon == p.Second.Icon);

    PhoneMessage DeckMessage() => new() { T = "deck", Deck = _deck.Select(b => new PhoneDeckItem { Id = b.Id, Name = b.Name, Icon = b.Icon }).ToArray() };

    void AcceptLoop()
    {
        while (!_stopped)
        {
            TcpClient? client = null;
            try
            {
                client = _listener.AcceptTcpClient();
                var remote = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
                if (IPAddress.IsLoopback(remote)) remote = IPAddress.Loopback; // 127.0.0.2, 127.0.0.3...: one address for the limits

                Connection? connection = null;
                var allowed = _allowed(remote);
                lock (_lock)
                    if (allowed && !Blocked(remote) && _connections.Count < MaxConnections
                        && _connections.Count(c => c.Device is null && c.Remote.Equals(remote)) < MaxUnsignedPerAddress)
                        _connections.Add(connection = new Connection(this, client, remote));
                if (connection is null)
                {
                    if (!allowed) Log.Warn($"Phone API: a connection from {remote} refused (not this PC's local network).");
                    client.Dispose();
                    continue;
                }
                new Thread(connection.Run) { IsBackground = true, Name = "KOS phone connection" }.Start();
            }
            catch (Exception ex)
            {
                client?.Dispose();
                if (_stopped) return;
                // A connection reset before it was taken: the next one. Anything else is logged; the loop never takes the engine down.
                if (ex is not (SocketException or ObjectDisposedException or InvalidOperationException)) Log.Error("Phone API: taking a connection failed", ex);
            }
        }
    }

    bool Blocked(IPAddress remote) => _failures.TryGetValue(remote, out var f) && f.Until > _now();

    /// <summary>A wrong code, token or request from <paramref name="remote"/>: after <see cref="MaxFailures"/> within the window it is refused for <see cref="BlockTime"/>.</summary>
    void Failed(IPAddress remote)
    {
        var now = _now();
        lock (_lock)
        {
            var (count, first, until) = _failures.TryGetValue(remote, out var had) && now - had.First < FailureWindow ? had : (0, now, had.Until);
            if (++count >= MaxFailures) (count, first, until) = (0, now, now + BlockTime);
            _failures[remote] = (count, first, until);
            if (_failures.Count > 256) foreach (var old in _failures.Where(x => x.Value.Until < now && now - x.Value.First > FailureWindow).Select(x => x.Key).ToList()) _failures.Remove(old);
        }
    }

    void Left(Connection connection)
    {
        lock (_lock) _connections.Remove(connection);
    }

    /// <summary>A phone signed in: the readings start (one thread for every phone) if they aren't running.</summary>
    void SignedIn()
    {
        lock (_lock)
        {
            if (_sampler is not null) { _poke.Set(); return; }
            _sampler = new Thread(SampleLoop) { IsBackground = true, Name = "KOS phone readings" };
            _sampler.Start();
        }
    }

    void SampleLoop()
    {
        try
        {
            try { using (TaskMeter.Measure(EngineTask.Phone)) _host.Sampling(true); }
            catch (Exception ex) { Log.Warn($"Phone API: opening the sensors failed: {ex.Message}"); }
            while (!_stopped)
            {
                List<Connection> signedIn;
                lock (_lock)
                {
                    signedIn = _connections.Where(c => c.Device is not null).ToList();
                    if (signedIn.Count == 0) { _sampler = null; break; }
                }
                using (TaskMeter.Measure(EngineTask.Phone))
                {
                    PhoneSnapshot now;
                    try { now = _host.Read() with { Running = _host.Running(_deck) }; }
                    catch (Exception ex) { Log.Warn($"Phone API: reading the PC failed: {ex.Message}"); now = PhoneSnapshot.Empty; }
                    foreach (var c in signedIn) c.Push(now);
                }
                _poke.WaitOne(SampleMs);
            }
        }
        finally
        {
            try { _host.Sampling(false); }
            catch (Exception ex) { Log.Warn($"Phone API: closing the sensors failed: {ex.Message}"); }
            lock (_lock) if (_sampler == Thread.CurrentThread) _sampler = null;
        }
    }

    public void Dispose()
    {
        _stopped = true;
        _listener.Stop(); // closes the port: the accept loop ends
        lock (_lock) foreach (var c in _connections.ToList()) c.Close();
        _poke.Set();
        _accept.Join(2000);
        _sampler?.Join(2000);
    }

    /// <summary>One phone's connection, on its own thread: TLS, then a pair or auth line first, then requests until it closes.</summary>
    sealed class Connection(PhoneServer server, TcpClient client, IPAddress remote)
    {
        readonly object _write = new();
        SslStream? _ssl;
        PhoneSnapshot? _sent;
        volatile string? _device;
        volatile bool _closed;

        public string? Device => _device;
        public IPAddress Remote => remote;

        public void Run()
        {
            // Not signed in by then: closed and counted against the address, however slowly the bytes keep coming.
            using var deadline = new Timer(_ => { if (_device is null && !_closed) { server.Failed(remote); Close(); } }, null, SignInTimeout, Timeout.InfiniteTimeSpan);
            try
            {
                client.NoDelay = true; // a gamemode press answers in one round trip, not after Nagle's delay
                client.ReceiveTimeout = client.SendTimeout = (int)HandshakeTimeout.TotalMilliseconds;
                _ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                _ssl.AuthenticateAsServer(new SslServerAuthenticationOptions
                {
                    ServerCertificate = server._cert, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13, ClientCertificateRequired = false,
                });
                client.ReceiveTimeout = (int)FirstLineTimeout.TotalMilliseconds;
                var reader = new LineReader(_ssl);
                while (!_closed && reader.Next() is { } line)
                {
                    if (!Handle(line)) break;
                    client.ReceiveTimeout = (int)IdleTimeout.TotalMilliseconds;
                }
            }
            catch (Exception ex)
            {
                // A TLS handshake that failed or a connection silent too long counts against the address; anything unexpected is logged
                // (a connection's thread never takes the engine down).
                if (_device is null && !_closed) server.Failed(remote);
                if (ex is not (IOException or AuthenticationException or SocketException or ObjectDisposedException or InvalidOperationException))
                    Log.Error($"Phone API: the connection from {remote} failed", ex);
            }
            finally
            {
                Close();
                server.Left(this);
            }
        }

        /// <summary>One request; false closes the connection.</summary>
        bool Handle(string line)
        {
            var r = PhoneJson.Parse(line);
            if (r?.T is not { } t) return Refuse(r, "bad-request");
            if (_device is null)
                return t switch
                {
                    "pair" => Pair(r),
                    "auth" => Auth(r),
                    _ => Refuse(r, "not-signed-in"),
                };
            switch (t)
            {
                case "ping":
                    Send(new PhoneMessage { T = "pong", N = r.N });
                    return true;
                case "gamemode" when r.On is { } on:
                    server._host.SetGamemode(on);
                    Send(new PhoneMessage { T = "ok", N = r.N });
                    return true;
                case "profile" when r.Index is { } index:
                    using (TaskMeter.Measure(EngineTask.Phone))
                        if (server._host.SetProfile(index) is { } problem) { Send(new PhoneMessage { T = "error", N = r.N, Error = "profile" }); Log.Warn($"Phone API: profile {index} refused: {problem}"); }
                        else Send(new PhoneMessage { T = "ok", N = r.N });
                    server.Poke();
                    return true;
                case "option" when r.Key is { Length: <= 32 } key && r.Value is { } value:
                    using (TaskMeter.Measure(EngineTask.Phone))
                        if (server._host.SetOption(key, value) is { } refused) { Send(new PhoneMessage { T = "error", N = r.N, Error = "option" }); Log.Warn($"Phone API: option {Shown(key)} = {value} refused: {refused}"); }
                        else { Send(new PhoneMessage { T = "ok", N = r.N }); Log.Info($"Phone API: option {key} set to {value}."); }
                    server.Poke();
                    return true;
                case "devices":
                    using (TaskMeter.Measure(EngineTask.Phone))
                        Send(new PhoneMessage { T = "devices", N = r.N, Devices = server._host.Peripherals() });
                    return true;
                case "device" when r.Id is { Length: <= 32 } device && r.Key is { Length: <= 16 } setting && r.Value is { } v:
                    using (TaskMeter.Measure(EngineTask.Phone))
                    {
                        if (server._host.SetPeripheral(device, setting, v, r.Color, out var now) is { } failed) { Send(new PhoneMessage { T = "error", N = r.N, Error = failed }); return true; }
                        Send(new PhoneMessage { T = "ok", N = r.N });
                        if (now is not null) Send(new PhoneMessage { T = "device", Devices = [now] });
                    }
                    return true;
                case "deck" when r.Id is { } id:
                    // only an id: what runs is the button the toolbox saved, never a path or argument from the phone
                    if (PhoneDeck.Find(server._deck, id) is not { } button) { Send(new PhoneMessage { T = "error", N = r.N, Error = "deck-unknown" }); return true; }
                    using (TaskMeter.Measure(EngineTask.Phone))
                        Send(server._host.Press(button, r.Hold == true) is { } error ? new PhoneMessage { T = "error", N = r.N, Error = error } : new PhoneMessage { T = "ok", N = r.N });
                    server.Poke();
                    return true;
                default:
                    Log.Warn($"Phone API: {Shown(t)} refused (not an action the phone may ask for).");
                    Send(new PhoneMessage { T = "error", N = r.N, Error = "unknown-action" });
                    return false;
            }
        }

        bool Refuse(PhoneRequest? r, string error)
        {
            server.Failed(remote);
            Send(new PhoneMessage { T = "error", N = r?.N, Error = error });
            return false;
        }

        bool Pair(PhoneRequest r)
        {
            string? token = null;
            PhoneDevice? device = null;
            var result = server._store.Change(s => PhoneApi.TryPair(s, r.Code, r.Name, server._now(), out device, out token));
            if (result != PairResult.Paired)
            {
                Log.Warn($"Phone API: pairing from {remote} refused ({result}).");
                return Refuse(r, result switch { PairResult.Expired => "pair-expired", PairResult.NoCode => "pair-closed", PairResult.Full => "full", _ => "pair-code" });
            }
            Log.Info($"Phone API: \"{device!.Name}\" paired from {remote}.");
            Send(new PhoneMessage { T = "paired", N = r.N, Id = device.Id, Token = token });
            return Welcome(device.Id, r);
        }

        bool Auth(PhoneRequest r)
        {
            PhoneDevice? device = null;
            var result = server._store.Change(s => PhoneApi.Authenticate(s, r.Id, r.Token, server._now(), out device));
            if (result != AuthResult.Ok)
            {
                Log.Warn($"Phone API: sign-in from {remote} refused ({result}).");
                return Refuse(r, result == AuthResult.Expired ? "expired" : "auth");
            }
            return Welcome(device!.Id, r);
        }

        bool Welcome(string id, PhoneRequest r)
        {
            _device = id;
            Send(new PhoneMessage { T = "hello", N = r.N, V = Version, Pc = Environment.MachineName });
            SendDeck();
            server.SignedIn();
            return true;
        }

        public void SendDeck() => Send(server.DeckMessage());

        /// <summary>What changed since the last line this phone got (from the sampler thread).</summary>
        public void Push(PhoneSnapshot now)
        {
            lock (_write)
            {
                if (now.Delta(_sent) is not { } delta) return;
                _sent = now;
                Send(delta);
            }
        }

        void Send(PhoneMessage message)
        {
            if (_closed || _ssl is null) return;
            var bytes = Encoding.UTF8.GetBytes(PhoneJson.Write(message) + "\n");
            lock (_write)
            {
                try { _ssl.Write(bytes); _ssl.Flush(); }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { Close(); } // the phone went away
            }
        }

        int _closing;

        /// <summary>Any thread, any number of times: only the first call closes.</summary>
        public void Close()
        {
            _closed = true;
            if (Interlocked.Exchange(ref _closing, 1) == 1) return;
            try { _socket.Shutdown(SocketShutdown.Both); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { } // the phone already closed it
            client.Dispose();
        }

        readonly Socket _socket = client.Client;

        static string Shown(string t) => t.Length > 32 ? $"\"{t[..32]}…\"" : $"\"{t}\"";
    }

    /// <summary>Lines of at most <see cref="MaxLine"/> bytes (UTF-8); a longer one ends the connection (IOException).</summary>
    internal sealed class LineReader(Stream stream)
    {
        readonly byte[] _buffer = new byte[MaxLine + 1];
        int _length;

        public string? Next()
        {
            while (true)
            {
                var newline = Array.IndexOf(_buffer, (byte)'\n', 0, _length);
                if (newline >= 0)
                {
                    var line = Encoding.UTF8.GetString(_buffer, 0, newline).TrimEnd('\r');
                    Array.Copy(_buffer, newline + 1, _buffer, 0, _length - newline - 1);
                    _length -= newline + 1;
                    return line;
                }
                if (_length >= MaxLine) throw new IOException("A line longer than the phone API allows.");
                var read = stream.Read(_buffer, _length, _buffer.Length - _length);
                if (read == 0) return null;
                _length += read;
            }
        }
    }
}
