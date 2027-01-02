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
    /// <summary>Starts a terminal (cmd in a process of its own, unelevated): <paramref name="output"/> as it comes, <paramref name="ended"/> once.</summary>
    IPhoneTerminal OpenTerminal(Action<string> output, Action<string> ended);
    /// <summary>Why no terminal can be opened on this PC now (an error code for the phone), or null.</summary>
    string? TerminalBlocked();
    /// <summary>One line in the terminal's history (written before what it describes runs).</summary>
    void Record(string deviceName, string deviceId, string what);

    // ---------- version 2 ----------
    /// <summary>The game library for the phone, newest played first (at most <see cref="PhoneServer.MaxGames"/>).</summary>
    PhoneGame[] Games();
    /// <summary>A game's cover as a JPEG; null with "game-unknown" or "cover-none".</summary>
    byte[]? Cover(string id, out string error);
    /// <summary>Starts a library game as the toolbox's Play does: null when started, else the error for the phone.</summary>
    string? Play(string id);
    /// <summary>shutdown, restart, sleep or lock (already checked, and allowed by the toolbox's switch): null when done, else "power-failed".</summary>
    string? Power(string action, string deviceName);
    /// <summary>The sound now; null when it can't be read.</summary>
    PhoneMessage? Audio();
    /// <summary><paramref name="app"/> null = the default output. Null when done, else "audio-unknown" or "audio-failed".</summary>
    string? SetVolume(string? app, int value);
    string? SetMute(string? app, bool muted);
    string? SetOutput(string id);
    /// <summary>playpause, next or previous (already checked): the media key.</summary>
    string? Media(string key);
    /// <summary>A screenshot (the game's monitor, else the main one), saved as usual; null with "shot-failed".</summary>
    PhoneShot? Shot(out string error);
    /// <summary>Saves the instant replay's last seconds: null when asked, else "replay-off", "replay-not-recording" or "replay-unavailable".</summary>
    string? SaveClip();
    /// <summary>Text for couch mode's open field (already checked): null when taken, else "type-closed" or "type-busy".</summary>
    string? Type(string text, bool enter);
    /// <summary>The MAC address (AA:BB:CC:DD:EE:FF) of the adapter that has <paramref name="local"/>; "" unknown.</summary>
    string Mac(IPAddress local);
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
/// The iPhone web page (<see cref="PhoneWebEndpoint"/>, its own port and switch) is a second way in to the same server: HTTPS for the page's
/// files and a WebSocket that carries the same messages (<see cref="PhoneWebFront"/>); only web devices sign in there, never on the app's port,
/// and the terminal is never theirs. Attempts and blocks are counted per address across both.
/// </summary>
public sealed class PhoneServer : IDisposable, IPanelPhones
{
    public const int MaxConnections = 4, MaxUnsignedPerAddress = 2, MaxLine = 1024, MaxFailures = 5, MaxTerminals = 2, Version = 5, MaxGames = 300;
    /// <summary>Background connections (one per phone), apart from <see cref="MaxConnections"/>.</summary>
    public const int MaxLinks = 4;
    /// <summary>The web page's port: a browser fetches the page's files on connections of their own, a few at once.</summary>
    public const int MaxWebConnections = 8, MaxWebUnsignedPerAddress = 6;
    /// <summary>A phone may ask for a screenshot at most this often.</summary>
    internal static TimeSpan ShotInterval = TimeSpan.FromSeconds(3);
    /// <summary>
    /// A phone may save a clip at most this often, or once per clip length when that is longer (two clips never overlap), and all phones
    /// together at most <see cref="MaxClipsPerHour"/> an hour: each clip is up to ~1.5 GB on disk and, over the folder's limit, the oldest go.
    /// </summary>
    internal static TimeSpan ClipInterval = TimeSpan.FromSeconds(15);
    internal const int MaxClipsPerHour = 12;
    /// <summary>The replay's clip length in seconds (the engine's settings; 0 in the tests).</summary>
    internal static Func<int> ClipSeconds = () => ReplayHost.Current?.ClipSeconds ?? 0;
    internal static readonly string[] PowerActions = ["shutdown", "restart", "sleep", "lock"], MediaKeys = ["playpause", "next", "previous"];
    public static readonly TimeSpan BlockTime = TimeSpan.FromMinutes(5), FailureWindow = TimeSpan.FromMinutes(5);
    /// <summary>Per read; <see cref="SignInTimeout"/> bounds the whole way from the connection to signed in (a byte every few seconds can't hold a slot).</summary>
    internal static TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5), FirstLineTimeout = TimeSpan.FromSeconds(10), IdleTimeout = TimeSpan.FromSeconds(45),
        SignInTimeout = TimeSpan.FromSeconds(15);
    internal static int SampleMs = 1000;
    /// <summary>
    /// The background connection: the PC asks "still there?" this often and closes it after <see cref="LinkIdle"/> of silence. The PC asks, not
    /// the phone: with its screen off the phone's processor sleeps and its timers stop, but a packet from the PC wakes it.
    /// </summary>
    internal static TimeSpan LinkPing = TimeSpan.FromSeconds(60), LinkIdle = TimeSpan.FromSeconds(150),
        LinkSendTimeout = TimeSpan.FromSeconds(20); // a file's parts over a slow Wi-Fi
    /// <summary>Lines a second taken from a background connection, after a first burst; the rest wait in the phone.</summary>
    internal static int LinkBurst = 200, LinkPerSecond = 20;
    /// <summary>The phone the panel shows, or gamemode's count of it, may have changed (any thread; must not block).</summary>
    public Action? PanelChanged { get; set; }
    /// <summary>A request of the panel was answered by the phone: what it was, and whether it was done.</summary>
    public Action<string, bool, int?>? PanelDone { get; set; }
    /// <summary>A line for KOS Start beside the phone's picture, and what to do once KOS Start has it.</summary>
    public Action<PanelLine, Action?>? PanelTell { get; set; }
    /// <summary>A terminal with no line typed this long closes (<see cref="PhoneTerminal.IdleTime"/>).</summary>
    internal static TimeSpan TerminalIdle = PhoneTerminal.IdleTime;
    int _terminals; // open (or starting) terminals, at most MaxTerminals

    readonly IPhoneHost _host;
    readonly IPhoneStore _store;
    readonly X509Certificate2? _cert;
    readonly PhoneWebEndpoint? _web;
    readonly Func<IPAddress, bool> _allowed;
    readonly Func<DateTime> _now;
    readonly TcpListener? _listener, _webListener;
    readonly List<Thread> _accept = new();
    readonly object _lock = new();
    readonly List<Connection> _connections = new();
    readonly Dictionary<IPAddress, (int Count, DateTime First, DateTime Until)> _failures = new();
    /// <summary>Each phone's last screenshot (by device id, under _lock): the interval holds across its connections.</summary>
    readonly Dictionary<string, DateTime> _lastShot = new(), _lastClip = new();
    /// <summary>The clips phones saved in the last hour (under _lock).</summary>
    readonly List<DateTime> _clips = new();
    readonly AutoResetEvent _poke = new(false);
    Thread? _sampler;
    volatile IReadOnlyList<DeckButton> _deck = [];
    volatile PhoneApiState _state = new();
    volatile bool _stopped;

    /// <summary>The app's port (0 when only the web page is on).</summary>
    public int Port => _listener is null ? 0 : ((IPEndPoint)_listener.LocalEndpoint).Port;
    public int WebPort => _webListener is null ? 0 : ((IPEndPoint)_webListener.LocalEndpoint).Port;
    /// <summary>Phones connected and signed in now (the status window).</summary>
    public int Clients { get { lock (_lock) return _connections.Select(c => c.Device).OfType<string>().Distinct().Count(); } }

    /// <param name="cert">The app's certificate; null = the app's port stays closed (only the web page is on).</param>
    /// <param name="allowed">Whether a remote address may connect at all (this PC's local networks; any in the tests).</param>
    /// <param name="web">The web page's port, certificate and addresses; null = closed.</param>
    public PhoneServer(IPhoneHost host, IPhoneStore store, X509Certificate2? cert, int port, Func<IPAddress, bool> allowed, Func<DateTime>? now = null, IPAddress? bind = null, PhoneWebEndpoint? web = null)
    {
        (_host, _store, _cert, _web, _allowed, _now) = (host, store, cert, web, allowed, now ?? (() => DateTime.UtcNow));
        try
        {
            if (cert is not null) _listener = Listen(bind, port, MaxConnections, false);
            if (web is not null) _webListener = Listen(bind, web.Port, MaxWebConnections, true);
        }
        catch { Dispose(); throw; }
    }

    TcpListener Listen(IPAddress? bind, int port, int backlog, bool web)
    {
        var listener = new TcpListener(bind ?? IPAddress.Any, port);
        listener.Server.ExclusiveAddressUse = true; // no other program can take the port beside it
        listener.Start(backlog);
        var thread = new Thread(() => { using (TaskMeter.Own(EngineTask.Phone)) AcceptLoop(listener, web); }) { IsBackground = true, Name = web ? "KOS phone web page" : "KOS phone API" };
        _accept.Add(thread);
        thread.Start();
        return listener;
    }

    /// <summary>Sends the readings now (gamemode or the profile just changed), not at the next second.</summary>
    public void Poke() => _poke.Set();

    /// <summary>
    /// The saved state changed (or the server just started): closes the connections of phones no longer in <paramref name="state"/> (revoked
    /// in the toolbox) and sends the Stream Deck to the phones when it changed.
    /// </summary>
    public void Update(PhoneApiState state)
    {
        var panelChanged = _panelOn != state.PanelEnabled;
        (_state, _panelOn) = (state, state.PanelEnabled);
        var deck = state.Deck.Where(b => !b.Unconfirmed).Select(Copy).ToList(); // an imported button runs only once the user saved it in the toolbox
        var changed = !SameDeck(_deck, deck);
        if (changed) _deck = deck;
        List<Connection> revoked, signedIn, links;
        lock (_lock)
        {
            revoked = _connections.Where(c => c.Device is { } d && !state.Devices.Any(x => x.Id == d)).ToList();
            links = _connections.Where(c => c.Link is not null).Except(revoked).ToList();
            signedIn = _connections.Where(c => c.InFront).Except(revoked).ToList();
        }
        if (!state.PanelEnabled) foreach (var c in links) c.EndLink();
        if (panelChanged) foreach (var c in signedIn) c.SendPanel(state.PanelEnabled);
        foreach (var c in revoked) c.Close(); // outside _lock: closing waits for the connection's own locks
        foreach (var c in signedIn) if (c.HasTerminal && !c.StillOpenable(state)) c.CloseTerminal("off"); // turned off, phone no longer allowed, or a new PIN
        if (changed) foreach (var c in signedIn) c.SendDeck();
        _poke.Set();
    }

    static DeckButton Copy(DeckButton b) => new() { Id = b.Id, Name = b.Name, Path = b.Path, Arguments = b.Arguments, Icon = b.Icon };

    static bool SameDeck(IReadOnlyList<DeckButton> a, IReadOnlyList<DeckButton> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Id == p.Second.Id && p.First.Name == p.Second.Name && p.First.Path == p.Second.Path
            && p.First.Arguments == p.Second.Arguments && p.First.Icon == p.Second.Icon);

    PhoneMessage DeckMessage() => new() { T = "deck", Deck = _deck.Select(b => new PhoneDeckItem { Id = b.Id, Name = b.Name, Icon = b.Icon }).ToArray() };

    void AcceptLoop(TcpListener listener, bool web)
    {
        var (max, unsigned) = web ? (MaxWebConnections, MaxWebUnsignedPerAddress) : (MaxConnections, MaxUnsignedPerAddress);
        while (!_stopped)
        {
            TcpClient? client = null;
            try
            {
                client = listener.AcceptTcpClient();
                var remote = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
                if (IPAddress.IsLoopback(remote)) remote = IPAddress.Loopback; // 127.0.0.2, 127.0.0.3...: one address for the limits

                Connection? connection = null;
                var allowed = _allowed(remote);
                lock (_lock)
                    if (!_stopped && allowed && !Blocked(remote) && _connections.Count(c => c.Web == web && c.Link is null) < max
                        && _connections.Count(c => c.Web == web && c.Device is null && c.Remote.Equals(remote)) < unsigned)
                        _connections.Add(connection = new Connection(this, client, remote, web));
                if (connection is null)
                {
                    if (!allowed) Log.Warn($"Phone API: a connection from {remote} refused (not this PC's local network).");
                    client.Dispose();
                    continue;
                }
                new Thread(() => { using (TaskMeter.Own(EngineTask.Phone)) connection.Run(); }) { IsBackground = true, Name = web ? "KOS phone web connection" : "KOS phone connection" }.Start();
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
        if (connection.Link is not null) LinkChanged();
    }

    // ---------- the phone's panel ----------
    Connection? CurrentLink() { lock (_lock) return _connections.Where(c => c.Link is not null).MaxBy(c => c.LinkOrder); }

    /// <summary>A background connection came or went: the toolbox reads which phone it is, and the panel shows it.</summary>
    void LinkChanged()
    {
        try { _store.Change(s => { s.PanelDevice = CurrentLink()?.Device; return 0; }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException) { Log.Warn($"Phone panel: its state couldn't be saved ({ex.Message})."); }
        PanelChanged?.Invoke();
    }

    PhoneLinkState? IPanelPhones.Current(out string name)
    {
        var c = CurrentLink();
        name = c?.Name ?? "";
        return c?.Link;
    }

    bool IPanelPhones.Ask(PanelAsk ask) => CurrentLink() is { } c && c.Ask(ask);

    void IPanelPhones.StopMoves()
    {
        List<Connection> all;
        lock (_lock) all = _connections.Where(c => c.Link is not null).ToList();
        foreach (var c in all) c.StopMoves();
    }

    long _linkOrder;
    bool _panelOn; // as the phones in front were last told

    /// <summary>A phone signed in: the readings start (one thread for every phone) if they aren't running.</summary>
    void SignedIn()
    {
        lock (_lock)
        {
            if (_sampler is not null) { _poke.Set(); return; }
            _sampler = new Thread(() => { using (TaskMeter.Own(EngineTask.Phone)) SampleLoop(); }) { IsBackground = true, Name = "KOS phone readings" };
            _sampler.Start();
        }
    }

    /// <summary>
    /// The readings' only thread. <see cref="_sampler"/> is cleared after the sensors closed, never before: a phone that signs in during the
    /// close finds this thread, which opens them again itself (a second thread's sensors would be closed by the first one's close).
    /// </summary>
    void SampleLoop()
    {
        while (!_stopped)
        {
            SampleWhileInFront();
            lock (_lock) if (!_connections.Any(c => c.InFront)) { _sampler = null; return; }
        }
    }

    /// <summary>Opens the sensors, sends the readings until no phone has the app open, and closes them.</summary>
    void SampleWhileInFront()
    {
        try
        {
            try { using (TaskMeter.Measure(EngineTask.Phone, always: true)) _host.Sampling(true); }
            catch (Exception ex) { Log.Warn($"Phone API: opening the sensors failed: {ex.Message}"); }
            _poke.Reset(); // a sign-in during the last close: the reading below answers it, not a second one right after
            while (!_stopped)
            {
                List<Connection> signedIn;
                lock (_lock) signedIn = _connections.Where(c => c.InFront).ToList(); // a background connection alone reads no sensor
                if (signedIn.Count == 0) break;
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
            try { using (TaskMeter.Measure(EngineTask.Phone, always: true)) _host.Sampling(false); }
            catch (Exception ex) { Log.Warn($"Phone API: closing the sensors failed: {ex.Message}"); }
        }
    }

    /// <summary>Gamemode ended: its summary goes once to the phones connected now (none is kept for one that isn't).</summary>
    public void Session(PhoneMessage session)
    {
        List<Connection> signedIn;
        lock (_lock) signedIn = _connections.Where(c => c.InFront).ToList();
        // each on the pool: this runs on the engine's loop, and a phone that stops reading would hold it for the send timeout
        foreach (var c in signedIn) ThreadPool.QueueUserWorkItem(_ => c.SendSession(session));
    }

    public void Dispose()
    {
        _stopped = true;
        _listener?.Stop(); // closes the port: the accept loop ends
        _webListener?.Stop();
        List<Connection> open;
        Thread? sampler;
        lock (_lock) (open, sampler) = (_connections.ToList(), _sampler); // under _lock: a readings' thread seen here has started
        foreach (var c in open) c.Close(); // outside _lock, as in Update
        _poke.Set();
        foreach (var t in _accept) t.Join(2000);
        sampler?.Join(2000);
    }

    /// <summary>One phone's connection, on its own thread: TLS, then a pair or auth line first, then requests until it closes.</summary>
    sealed class Connection(PhoneServer server, TcpClient client, IPAddress remote, bool web)
    {
        readonly object _write = new();
        SslStream? _ssl;
        volatile IPhoneChannel? _channel;
        PhoneSnapshot? _sent;
        volatile string? _device;
        volatile bool _closed;

        public string? Device => _device;
        public string Name => _deviceName;
        /// <summary>Set: this is a phone's background connection (the panel), not the app in front.</summary>
        public PhoneLinkState? Link => _link;
        volatile PhoneLinkState? _link;
        public long LinkOrder;
        /// <summary>Signed in with the app open: gets the readings, the Stream Deck and the session summary.</summary>
        public bool InFront => _device is not null && _link is null;
        Timer? _ping;
        readonly Allowance _pace = new(LinkBurst, LinkPerSecond);
        readonly Dictionary<int, string> _asked = new(); // the panel's requests not answered yet
        int _askNumber;
        public IPAddress Remote => remote;

        // On the web port only what the page's own WebSocket does counts (and a wrong Host, which no browser sends to a page it trusts):
        // any site the iPhone opens can make it send a POST, a WebSocket with its own Origin or an aborted request, and would lock it out.
        bool Counts => !web || _channel is not null;
        public bool Web => web;

        public void Run()
        {
            // Not signed in by then: closed and counted against the address, however slowly the bytes keep coming.
            using var deadline = new Timer(_ => { if (_device is null && !_closed) { if (Counts) server.Failed(remote); Close(); } }, null, SignInTimeout, Timeout.InfiniteTimeSpan);
            try
            {
                client.NoDelay = true; // a gamemode press answers in one round trip, not after Nagle's delay
                client.ReceiveTimeout = client.SendTimeout = (int)HandshakeTimeout.TotalMilliseconds;
                _ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                _ssl.AuthenticateAsServer(new SslServerAuthenticationOptions
                {
                    ServerCertificate = web ? server._web!.Cert : server._cert, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13, ClientCertificateRequired = false,
                });
                client.ReceiveTimeout = (int)FirstLineTimeout.TotalMilliseconds;
                if (web)
                {
                    // a page file (answered, closed), a refused request (counted against the address) or the WebSocket
                    var front = PhoneWebFront.Serve(_ssl, server._web!);
                    if (front.Refused is { } why)
                    {
                        if (front.Status == 421) server.Failed(remote);
                        Log.Warn($"Phone web page: a request from {remote} refused ({why}).");
                    }
                    if (front.Socket is null) return;
                    _channel = new PhoneWebFront.WebSocketChannel(front.Socket);
                }
                else _channel = new LineChannel(_ssl, client);
                var timeout = FirstLineTimeout;
                while (!_closed && _channel.Next(timeout) is { } line)
                {
                    if (!Handle(line)) break;
                    timeout = _link is null ? IdleTimeout : LinkIdle;
                }
            }
            catch (Exception ex)
            {
                // A TLS handshake that failed or a connection silent too long counts against the address; anything unexpected is logged
                // (a connection's thread never takes the engine down).
                if (_device is null && !_closed && Counts) server.Failed(remote);
                if (ex is not (IOException or AuthenticationException or SocketException or ObjectDisposedException or InvalidOperationException
                    or System.Net.WebSockets.WebSocketException or OperationCanceledException))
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
            if (_link is { } link) return HandleLink(link, line);
            var r = PhoneJson.Parse(line);
            if (r?.T is not { } t) return Refuse(r, "bad-request");
            if (_device is null)
                return t switch
                {
                    "pair" => Pair(r),
                    "auth" => Auth(r),
                    _ => Refuse(r, "not-signed-in"),
                };
            if (web && t.StartsWith("term-", StringComparison.Ordinal))
            {
                // never from the web page, whatever the toolbox allowed that device: not an action a web token can ask for
                Log.Warn($"Phone web page: the terminal refused to \"{DeviceName}\" from {remote}.");
                Send(new PhoneMessage { T = "error", N = r.N, Error = "unknown-action" });
                return false;
            }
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
                case "term-open":
                    return OpenTerminal(r);
                case "term-in" when r.Text is { } text:
                    return TerminalLine(r, text);
                case "term-close":
                    CloseTerminal("closed");
                    Send(new PhoneMessage { T = "ok", N = r.N });
                    return true;
                case "games":
                    using (TaskMeter.Measure(EngineTask.Phone))
                        Send(new PhoneMessage { T = "games", N = r.N, Games = server._host.Games().Take(MaxGames).ToArray() });
                    return true;
                case "cover" when r.Id is { Length: > 0 and <= 128 } id:
                    using (TaskMeter.Measure(EngineTask.Phone))
                        Send(server._host.Cover(id, out var noCover) is { } jpeg
                            ? new PhoneMessage { T = "cover", N = r.N, Id = id, Image = Convert.ToBase64String(jpeg) }
                            : new PhoneMessage { T = "error", N = r.N, Id = id, Error = noCover });
                    return true;
                case "play" when r.Id is { Length: > 0 and <= 128 } id:
                    using (TaskMeter.Measure(EngineTask.Phone))
                        Send(server._host.Play(id) is { } notStarted ? new PhoneMessage { T = "error", N = r.N, Error = notStarted } : new PhoneMessage { T = "ok", N = r.N });
                    return true;
                case "power" when r.Action is { } action && PowerActions.Contains(action):
                    if (!server._state.PowerEnabled) { Send(new PhoneMessage { T = "error", N = r.N, Error = "power-off" }); return true; }
                    Log.Info($"Phone API: \"{DeviceName}\" from {remote} asked to {action} the PC.");
                    // answered first: after a shutdown or sleep there is no connection left to answer on
                    Send(new PhoneMessage { T = "ok", N = r.N });
                    if (server._host.Power(action, DeviceName) is { } powerFailed) Send(new PhoneMessage { T = "error", N = r.N, Error = powerFailed });
                    return true;
                case "audio":
                    SendAudio(r.N);
                    return true;
                case "volume" when r.Value is >= 0 and <= 100 && r.App is null or { Length: > 0 and <= 32 }:
                    return Audio(r, server._host.SetVolume(r.App, r.Value!.Value));
                case "mute" when r.Value is 0 or 1 && r.App is null or { Length: > 0 and <= 32 }:
                    return Audio(r, server._host.SetMute(r.App, r.Value == 1));
                case "output" when r.Id is { Length: > 0 and <= 32 } output:
                    return Audio(r, server._host.SetOutput(output));
                case "media" when r.Key is { } key && MediaKeys.Contains(key):
                    Send(server._host.Media(key) is { } mediaFailed ? new PhoneMessage { T = "error", N = r.N, Error = mediaFailed } : new PhoneMessage { T = "ok", N = r.N });
                    return true;
                case "shot":
                    return TakeShot(r);
                case "clip":
                    return SaveClip(r);
                case "type" when r.Enter is { } enter && CouchTyping.Valid(r.Text):
                    // never logged: it is what the person typed
                    Send(server._host.Type(r.Text!, enter) is { } notTyped ? new PhoneMessage { T = "error", N = r.N, Error = notTyped } : new PhoneMessage { T = "ok", N = r.N });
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

        /// <summary>A sound change: "ok" then the sound as it is now, or the error.</summary>
        bool Audio(PhoneRequest r, string? error)
        {
            if (error is not null) { Send(new PhoneMessage { T = "error", N = r.N, Error = error }); return true; }
            Send(new PhoneMessage { T = "ok", N = r.N });
            SendAudio(null);
            return true;
        }

        void SendAudio(int? n)
        {
            PhoneMessage? audio;
            using (TaskMeter.Measure(EngineTask.Phone)) audio = server._host.Audio();
            if (audio is null) { Send(new PhoneMessage { T = "error", N = n, Error = "audio-failed" }); return; }
            audio.T = "audio";
            audio.N = n;
            Send(audio);
        }

        /// <summary>
        /// Only while the toolbox's screenshot switch is on (off by default: a phone could read whatever is on screen); at most one every
        /// <see cref="ShotInterval"/> per phone, across its connections; sent only to the phone that asked.
        /// </summary>
        /// <summary>Whether this phone asked within <paramref name="interval"/> (across its connections); otherwise marks now.</summary>
        bool TooSoon(Dictionary<string, DateTime> last, TimeSpan interval)
        {
            var now = server._now();
            lock (server._lock)
            {
                if (last.TryGetValue(_device!, out var at) && now - at < interval) return true;
                last[_device!] = now;
                return false;
            }
        }

        /// <summary>
        /// Only while the toolbox's "Save clip from the phone" switch is on (off by default: a clip can push older ones out of the folder);
        /// <see cref="ClipInterval"/> (or the clip length) per phone, <see cref="MaxClipsPerHour"/> for all phones.
        /// </summary>
        bool SaveClip(PhoneRequest r)
        {
            if (!server._state.ClipEnabled) { Send(new PhoneMessage { T = "error", N = r.N, Error = "clip-off" }); return true; }
            var interval = TimeSpan.FromSeconds(Math.Max(ClipInterval.TotalSeconds, ClipSeconds()));
            if (TooSoon(server._lastClip, interval)) { Send(new PhoneMessage { T = "error", N = r.N, Error = "clip-busy" }); return true; }
            lock (server._lock)
            {
                var now = server._now();
                server._clips.RemoveAll(at => now - at >= TimeSpan.FromHours(1));
                if (server._clips.Count >= MaxClipsPerHour) { Send(new PhoneMessage { T = "error", N = r.N, Error = "clip-limit" }); return true; }
                server._clips.Add(now);
            }
            using (TaskMeter.Measure(EngineTask.Phone))
                Send(server._host.SaveClip() is { } noClip ? new PhoneMessage { T = "error", N = r.N, Error = noClip } : new PhoneMessage { T = "ok", N = r.N });
            return true;
        }

        bool TakeShot(PhoneRequest r)
        {
            if (!server._state.ShotEnabled) { Send(new PhoneMessage { T = "error", N = r.N, Error = "shot-off" }); return true; }
            if (TooSoon(server._lastShot, ShotInterval)) { Send(new PhoneMessage { T = "error", N = r.N, Error = "shot-busy" }); return true; }
            PhoneShot? shot;
            string error;
            using (TaskMeter.Measure(EngineTask.Phone)) shot = server._host.Shot(out error);
            if (shot is null) { Send(new PhoneMessage { T = "error", N = r.N, Error = error }); return true; }
            Log.Info($"Phone API: screenshot {shot.File} sent to \"{DeviceName}\".");
            Send(new PhoneMessage { T = "shot", N = r.N, Image = Convert.ToBase64String(shot.Jpeg), W = shot.Width, H = shot.Height, File = shot.File });
            EngineMemory.TrimSoon(); // again after the send: the base64 and JSON strings are garbage only now
            return true;
        }

        public void SendSession(PhoneMessage session) => Send(session);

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
            var result = server._store.Change(s => PhoneApi.TryPair(s, r.Code, r.Name, server._now(), out device, out token, web));
            if (result != PairResult.Paired)
            {
                Log.Warn($"Phone API: pairing from {remote} refused ({result}).");
                return Refuse(r, result switch { PairResult.Expired => "pair-expired", PairResult.NoCode => "pair-closed", PairResult.Full => "full", _ => "pair-code" });
            }
            Log.Info($"Phone API: \"{device!.Name}\" paired from {remote}.");
            Send(new PhoneMessage { T = "paired", N = r.N, Id = device.Id, Token = token });
            return Welcome(device, r);
        }

        bool Auth(PhoneRequest r)
        {
            PhoneDevice? device = null;
            var result = server._store.Change(s => PhoneApi.Authenticate(s, r.Id, r.Token, server._now(), out device, web));
            if (result != AuthResult.Ok)
            {
                Log.Warn($"Phone API: sign-in from {remote} refused ({result}).");
                return Refuse(r, result == AuthResult.Expired ? "expired" : "auth");
            }
            if (r.Link == true) return !web && StartLink(device!, r);
            return Welcome(device!, r);
        }

        bool Welcome(PhoneDevice device, PhoneRequest r)
        {
            (_device, _deviceName) = (device.Id, device.Name);
            string mac;
            try { mac = client.Client.LocalEndPoint is IPEndPoint local ? server._host.Mac(local.Address) : ""; }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException or System.Net.NetworkInformation.NetworkInformationException) { mac = ""; }
            Send(new PhoneMessage { T = "hello", N = r.N, V = Version, Pc = Environment.MachineName, OptionTexts = PhoneOptions.Texts, Mac = mac, Power = server._state.PowerEnabled, Shot = server._state.ShotEnabled, Clip = server._state.ClipEnabled, Panel = !web && server._state.PanelEnabled });
            SendDeck();
            server.SignedIn();
            return true;
        }

        // ---------- the background connection ----------
        /// <summary>Signed in for the panel: off in the toolbox, the phone is told and the connection closes. One per phone: the newest stays.</summary>
        bool StartLink(PhoneDevice device, PhoneRequest r)
        {
            _deviceName = device.Name;
            var on = server._state.PanelEnabled;
            List<Connection> old = [];
            if (on)
                lock (server._lock)
                {
                    old = server._connections.Where(c => c != this && c.Link is not null && c.Device == device.Id).ToList();
                    if (server._connections.Count(c => c.Link is not null) - old.Count >= MaxLinks) on = false;
                    else
                    {
                        LinkOrder = ++server._linkOrder;
                        (_device, _link) = (device.Id, new PhoneLinkState()); // together: a second sign-in at once sees it as this phone's
                    }
                }
            _device = device.Id;
            Send(new PhoneMessage { T = "hello", N = r.N, V = Version, Pc = Environment.MachineName, Panel = on });
            if (!on) return false;
            foreach (var c in old) c.Close(); // outside _lock, as in Update
            if (!server._state.PanelEnabled) { EndLink(); return false; } // turned off meanwhile
            (_channel as LineChannel)?.Allow(PhoneLinkState.MaxDataLine); // only now: a phone not signed in keeps the short limit
            client.SendTimeout = (int)LinkSendTimeout.TotalMilliseconds;
            _ping = new Timer(_ => Send(new PhoneMessage { T = "ping" }), null, LinkPing, LinkPing);
            if (_closed) { _ping.Dispose(); return false; } // replaced meanwhile: Close found no timer to end
            Log.Info($"Phone panel: \"{device.Name}\" connected in the background.");
            server.LinkChanged();
            return true;
        }

        /// <summary>One line of the background connection; its content is never logged.</summary>
        bool HandleLink(PhoneLinkState link, string line)
        {
            var l = PhoneJson.ParseLink(line);
            if (line.Length > PhoneLinkState.MaxLine && l?.T != "l-data") l = null; // only a transfer's parts are that long
            var moving = link.Moving(l?.T);
            if (!moving) for (int wait; (wait = _pace.Take(Environment.TickCount64)) > 0 && !_closed;) Thread.Sleep(wait); // this phone's own thread: the rest waits in the phone
            using (TaskMeter.Measure(EngineTask.Phone))
            {
                switch (l?.T)
                {
                    case "pong": return true;
                    case "ping": Send(new PhoneMessage { T = "pong", N = l.N }); return true;
                    case "l-done" when l is { N: { } n, Ok: { } ok }:
                        string? what;
                        lock (_asked) _asked.Remove(n, out what);
                        var moved = link.Ended(n, out var move);
                        if (what is not null && (moved || what is not ("file" or "photo"))) server.PanelDone?.Invoke(what, ok, move);
                        return true;
                }
                if (l is null || !link.Take(l))
                {
                    Log.Warn($"Phone panel: a line from \"{Name}\" refused; its background connection closed.");
                    return Refuse(new PhoneRequest { N = l?.N }, "unknown-action");
                }
            }
            while (link.Tell() is { } tell)
                server.PanelTell?.Invoke(tell, tell is { T: "photo-data", Size: { } moved } ? () => { if (link.PictureTaken(tell.Move, moved) is { } taken) Send(taken); } : null);
            if (!moving) server.PanelChanged?.Invoke();
            return true;
        }

        /// <summary>A request of the panel, sent as the phone's line; false when it isn't one this phone may get.</summary>
        public bool Ask(PanelAsk ask)
        {
            var part = ask.T is "file-data" or "stop"; // of a transfer that has its number already
            var n = part ? 0 : Interlocked.Increment(ref _askNumber);
            if (_link?.Ask(ask, n) is not { } message) return false;
            if (!part)
                lock (_asked)
                {
                    message.N = n;
                    if (_asked.Count >= 32) _asked.Clear(); // a phone that answers nothing
                    _asked[n] = ask.T!;
                }
            Send(message);
            return true;
        }

        public void StopMoves() { foreach (var stop in _link?.StopAll() ?? []) Send(stop); }

        /// <summary>The panel was turned off in the toolbox: the phone stops its service, and the connection closes.</summary>
        public void EndLink()
        {
            Send(new PhoneMessage { T = "panel", Panel = false });
            Close();
        }

        public void SendPanel(bool on) { if (!web) Send(new PhoneMessage { T = "panel", Panel = on }); }

        public void SendDeck() => Send(server.DeckMessage());

        // ---------- the terminal ----------
        // Lock order: _term is never held while sending, starting or disposing a terminal (Send may close the connection, which closes the
        // terminal); requests of one connection come one at a time from its reader thread, so only closes race with them.
        readonly object _term = new();
        IPhoneTerminal? _terminal;
        Timer? _idle;
        string? _pinAtOpen;
        bool _opening, _closeWhileOpening;

        // its own, not the server's copy of the state: a phone that just paired isn't in that copy until the engine reads phone.json again
        string _deviceName = "Phone";
        string DeviceName => _deviceName;

        /// <summary>
        /// The PIN checks (on, this phone allowed, a PIN set, not locked, right) go through the saved state: wrong PINs are counted there.
        /// Refused while the host's account check refuses (<see cref="IPhoneHost.TerminalBlocked"/>). Only PIN attempts are written to the history
        /// (and counted against the address, so a phone can't flood it with refusals).
        /// </summary>
        bool OpenTerminal(PhoneRequest r)
        {
            var device = _device!;
            if (server._host.TerminalBlocked() is { } blocked) { Send(new PhoneMessage { T = "error", N = r.N, Error = blocked }); return true; }
            // the PIN hash the check accepted: a session lives only while that is still the PIN
            var (result, pin) = server._store.Change(s => (PhoneTerminal.CheckPin(s, device, r.Pin, server._now()), s.TerminalPin));
            if (result != PinResult.Ok)
            {
                Log.Warn($"Phone API: the terminal was refused to \"{DeviceName}\" from {remote} ({result}).");
                if (result is PinResult.Wrong or PinResult.Locked) server.Failed(remote); // counted against the address too
                if (result is PinResult.Wrong) Recorded($"terminal refused: {result}"); // a locked-out phone's attempts aren't written: they could flood the history
                Send(new PhoneMessage { T = "error", N = r.N, Error = result switch { PinResult.Off => "term-off", PinResult.NotAllowed => "term-not-allowed", PinResult.NoPin => "term-no-pin", PinResult.Locked => "term-locked", _ => "term-pin" } });
                if (server.Blocked(remote)) Close(); // too many failures from this address: not only new connections are refused
                return true;
            }
            lock (_term)
            {
                if (_terminal is not null) { _pinAtOpen = pin; } // already open: nothing to start
                else (_opening, _closeWhileOpening) = (true, false);
            }
            if (!_opening) { Send(new PhoneMessage { T = "ok", N = r.N }); return true; }
            var error = Start(pin!);
            lock (_term) _opening = false;
            if (error is not null) { Send(new PhoneMessage { T = "error", N = r.N, Error = error }); return true; }
            Log.Info($"Phone API: terminal opened for \"{DeviceName}\" from {remote}.");
            Send(new PhoneMessage { T = "ok", N = r.N });
            return true;
        }

        /// <summary>Takes a terminal slot (at most <see cref="MaxTerminals"/> in all, reserved atomically), writes the history, starts cmd; an error code or null.</summary>
        string? Start(string pin)
        {
            if (Interlocked.Increment(ref server._terminals) > MaxTerminals) { Interlocked.Decrement(ref server._terminals); return "term-busy"; }
            IPhoneTerminal? started = null;
            var kept = false;
            try
            {
                if (!Recorded("terminal opened")) return "term-history";
                try { started = server._host.OpenTerminal(text => Send(new PhoneMessage { T = "term-out", Text = text }), why => TerminalEnded(why)); }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"Phone API: the terminal couldn't start: {ex.Message}");
                    return "term-failed";
                }
                lock (_term)
                {
                    // closed, turned off, phone no longer allowed or a new PIN while cmd started (Update skips a connection whose terminal is starting)
                    if (!_closeWhileOpening && !_closed && PhoneTerminal.StillAllowed(server._state, _device!) && server._state.TerminalPin == pin)
                    {
                        (_terminal, _pinAtOpen) = (started, pin);
                        _idle = new Timer(_ => CloseTerminal("idle"), null, TerminalIdle, Timeout.InfiniteTimeSpan);
                        (started, kept) = (null, true);
                    }
                }
                return kept ? null : "term-closed"; // closed (turned off, revoked, disconnected) while it started
            }
            finally
            {
                started?.Dispose();
                if (!kept) Interlocked.Decrement(ref server._terminals); // the slot goes back unless the terminal is now this connection's (CloseTerminal gives it back)
            }
        }

        /// <summary>A line for the terminal: checked, still allowed (same PIN as at opening), written to the history, then typed.</summary>
        bool TerminalLine(PhoneRequest r, string text)
        {
            IPhoneTerminal? terminal;
            lock (_term) terminal = _terminal;
            if (terminal is null) { Send(new PhoneMessage { T = "error", N = r.N, Error = "term-closed" }); return true; }
            if (!StillOpenable(server._state)) { CloseTerminal("off"); Send(new PhoneMessage { T = "error", N = r.N, Error = "term-closed" }); return true; }
            if (PhoneTerminal.CleanCommand(text) is not { } line) { Send(new PhoneMessage { T = "error", N = r.N, Error = "term-bad" }); return true; }
            if (!Recorded(line)) { Send(new PhoneMessage { T = "error", N = r.N, Error = "term-history" }); return true; } // nothing runs that the history doesn't hold
            lock (_term) _idle?.Change(TerminalIdle, Timeout.InfiniteTimeSpan);
            terminal.Send(line);
            Send(new PhoneMessage { T = "ok", N = r.N });
            return true;
        }

        /// <summary>On, this phone still allowed and the PIN not changed since the terminal opened.</summary>
        public bool StillOpenable(PhoneApiState state)
        {
            string? pin;
            lock (_term) pin = _pinAtOpen;
            return PhoneTerminal.StillAllowed(state, _device!) && pin is not null && state.TerminalPin == pin;
        }

        public bool HasTerminal { get { lock (_term) return _terminal is not null; } }

        /// <summary>Ends the terminal (any thread, any number of times): its process and all it started end; the phone gets "term-end".</summary>
        public void CloseTerminal(string why)
        {
            IPhoneTerminal? terminal;
            lock (_term)
            {
                if (_opening) _closeWhileOpening = true;
                (terminal, _terminal) = (_terminal, null);
                _idle?.Dispose();
                _idle = null;
            }
            if (terminal is null) return;
            Interlocked.Decrement(ref server._terminals);
            terminal.Dispose();
            Recorded($"terminal closed ({why})");
            Send(new PhoneMessage { T = "term-end", Error = why });
        }

        /// <summary>One line in the history for this phone; false (logged) when it can't be written.</summary>
        bool Recorded(string what)
        {
            if (_device is not { } device) return false;
            try { server._host.Record(DeviceName, device, what); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Log.Error("Phone API: the terminal's history can't be written", ex);
                return false;
            }
        }

        void TerminalEnded(string why)
        {
            if (why != "closed") CloseTerminal(why); // cmd exited by itself ("exit")
        }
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
            if (_closed || _channel is not { } channel) return;
            var json = PhoneJson.Write(message);
            var failed = false;
            lock (_write)
            {
                try { channel.Write(json); }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException
                    or System.Net.WebSockets.WebSocketException or OperationCanceledException) { failed = true; } // the phone went away
            }
            if (failed) Close(); // outside _write: closing ends the terminal, which takes its own lock
        }

        int _closing;

        /// <summary>Any thread, any number of times: only the first call closes.</summary>
        public void Close()
        {
            _closed = true;
            if (Interlocked.Exchange(ref _closing, 1) == 0)
            {
                try { _socket.Shutdown(SocketShutdown.Both); }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { } // the phone already closed it
                client.Dispose();
                _ping?.Dispose();
            }
            CloseTerminal("disconnected");
        }

        readonly Socket _socket = client.Client;

        static string Shown(string t) => t.Length > 32 ? $"\"{t[..32]}…\"" : $"\"{t}\"";
    }

    /// <summary>One connection's messages: JSON lines over TLS (the app) or WebSocket text messages (the web page).</summary>
    internal interface IPhoneChannel
    {
        /// <summary>The next message, null when the other side closed; IOException (too long), or a timeout after <paramref name="timeout"/>.</summary>
        string? Next(TimeSpan timeout);
        void Write(string json);
    }

    sealed class LineChannel(SslStream ssl, TcpClient client) : IPhoneChannel
    {
        readonly LineReader _reader = new(ssl);
        public void Allow(int max) => _reader.Allow(max);

        public string? Next(TimeSpan timeout)
        {
            client.ReceiveTimeout = (int)timeout.TotalMilliseconds;
            return _reader.Next();
        }

        public void Write(string json)
        {
            ssl.Write(Encoding.UTF8.GetBytes(json + "\n"));
            ssl.Flush();
        }
    }

    /// <summary>Lines of at most <paramref name="max"/> bytes (UTF-8); a longer one ends the connection (IOException).</summary>
    internal sealed class LineReader(Stream stream, int max = MaxLine)
    {
        byte[] _buffer = new byte[max + 1];
        int _length;

        /// <summary>Longer lines from now on.</summary>
        public void Allow(int longest)
        {
            max = longest;
            Array.Resize(ref _buffer, longest + 1);
        }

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
                if (_length >= max) throw new IOException("A line longer than the phone API allows.");
                var read = stream.Read(_buffer, _length, _buffer.Length - _length);
                if (read == 0) return null;
                _length += read;
            }
        }
    }
}
