using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The phone API end to end on loopback: a real TLS server (a test certificate), a test client that pins it, the state in memory and a
/// fake engine. Pairing, tokens, the closed list of actions, the attempt limit and the "local network only" gate.
/// </summary>
[Collection("PhoneServer")] // the server's time limits are static: shortened here, one test at a time
public sealed partial class PhoneServerTests : IDisposable
{
    sealed class FakeHost : IPhoneHost
    {
        public volatile PhoneSnapshot Now = new(12, 55, 40, 61, 8000, 16000, 144, false, 0, ["Default", "Gaming"], "", false, [], new PhoneDirector(), new() { ["threadDirector"] = 1 }, []);
        public readonly List<bool> Gamemode = new();
        public readonly List<int> Profiles = new();
        public readonly List<(string Path, string Arguments, bool Hold)> Pressed = new();
        public volatile string[] RunningIds = [];
        public volatile int Reads, SamplingOn, Overlaps;
        /// <summary>The sensors as the real host has them: closed, there is no CPU temperature.</summary>
        public volatile bool SensorsOpen;
        /// <summary>Runs inside Sampling, before the sensors change: a test holds it or makes it fail.</summary>
        public volatile Action<bool>? OnSampling;
        int _inside;
        /// <summary>Counts a call that starts while another thread is still opening, reading or closing.</summary>
        void Enter() { if (Interlocked.Increment(ref _inside) > 1) Interlocked.Increment(ref Overlaps); }
        public PhoneSnapshot Read()
        {
            Enter();
            try { Interlocked.Increment(ref Reads); return SensorsOpen ? Now : Now with { CpuTemp = -1 }; }
            finally { Interlocked.Decrement(ref _inside); }
        }
        public void Sampling(bool on)
        {
            Enter();
            try { if (on) Interlocked.Increment(ref SamplingOn); OnSampling?.Invoke(on); SensorsOpen = on; }
            finally { Interlocked.Decrement(ref _inside); }
        }
        public void SetGamemode(bool on) { lock (Gamemode) Gamemode.Add(on); }
        public string? SetProfile(int index) { lock (Profiles) Profiles.Add(index); return index is 0 or 1 ? null : "no such profile"; }
        public string[] Running(IReadOnlyList<DeckButton> deck) => RunningIds.Where(id => deck.Any(b => b.Id == id)).ToArray();
        public readonly List<(string Key, int Value)> Options = new();
        public string? SetOption(string key, int value) { lock (Options) Options.Add((key, value)); return key == "threadDirector" ? null : "not an option"; }
        public readonly List<string> PeripheralCalls = new();
        public PhonePeripheral[] Peripherals() { lock (PeripheralCalls) PeripheralCalls.Add("list"); return [new PhonePeripheral { Id = "ABC123ABC123", Name = "Viper", Dpi = 800, Settings = ["dpi"] }]; }
        public string? SetPeripheral(string id, string setting, int value, int? color, out PhonePeripheral? now)
        {
            lock (PeripheralCalls) PeripheralCalls.Add($"{id} {setting} {value} {color}");
            now = id == "ABC123ABC123" && setting == "dpi" ? new PhonePeripheral { Id = id, Name = "Viper", Dpi = value, Settings = ["dpi"] } : null;
            return now is null ? "device-refused" : null;
        }
        /// <summary>History lines and terminal input, in the order they happened.</summary>
        public readonly List<string> Events = new();
        public volatile bool HistoryFails;
        public FakeTerminal? Terminal;
        /// <summary>Set: OpenTerminal waits on it (cmd starting), after setting Entered.</summary>
        public volatile ManualResetEventSlim? Gate;
        public readonly ManualResetEventSlim Entered = new();
        public volatile bool OpenFails;
        public readonly List<FakeTerminal> Opened = new();
        public IPhoneTerminal OpenTerminal(Action<string> output, Action<string> ended)
        {
            Entered.Set();
            Gate?.Wait(10_000);
            if (OpenFails) throw new InvalidOperationException("cmd didn't start");
            var t = new FakeTerminal(this, output, ended);
            lock (Opened) Opened.Add(t);
            return Terminal = t;
        }
        public volatile string? Blocked;
        public string? TerminalBlocked() => Blocked;
        public void Record(string deviceName, string deviceId, string what)
        {
            if (HistoryFails) throw new IOException("disk full");
            lock (Events) Events.Add($"history {deviceName}: {what}");
        }
        public string? Press(DeckButton button, bool hold) { lock (Pressed) Pressed.Add((button.Path, button.Arguments, hold)); return button.Name == "Broken" ? "deck-failed" : null; }

        public volatile string? TypeError;
        public string? Type(string text, bool enter) { Ask($"type {text} {enter}"); return TypeError; }

        // ---------- version 2 ----------
        /// <summary>What the v2 actions were asked, in order.</summary>
        public readonly List<string> Asked = new();
        void Ask(string what) { lock (Asked) Asked.Add(what); }
        /// <summary>The library the fake PC lists; null = the two games below.</summary>
        public PhoneGame[]? Library;
        public PhoneGame[] Games() { Ask("games"); return Library ?? [new PhoneGame { Id = "steam:730", Name = "Counter-Strike 2", Launcher = "Steam", LastPlayed = 1_700_000_000, Profile = "Gaming" }, new PhoneGame { Id = "riot:valorant.live", Name = "VALORANT", Launcher = "Riot" }]; }
        public byte[]? Cover(string id, out string error)
        {
            Ask("cover " + id);
            error = id == "riot:valorant.live" ? "cover-none" : "game-unknown";
            return id == "steam:730" ? [0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9] : null;
        }
        public string? Play(string id) { Ask("play " + id); return id == "steam:730" ? null : id == "riot:valorant.live" ? "game-failed" : "game-unknown"; }
        public string? PowerError;
        public string? Power(string action, string deviceName) { Ask($"power {action} {deviceName}"); return PowerError; }
        public volatile bool AudioFails;
        public PhoneMessage? Audio()
        {
            Ask("audio");
            return AudioFails ? null : new PhoneMessage { Volume = 40, Muted = false, Outputs = [new PhoneAudioOutput { Id = "0a1b2c3d4e5f", Name = "Speakers", Default = true }], Apps = [new PhoneAudioApp { Id = "aaaaaaaaaaaa", Name = "Spotify", Volume = 80 }] };
        }
        public string? SetVolume(string? app, int value) { Ask($"volume {app ?? "-"} {value}"); return app is null or "aaaaaaaaaaaa" ? null : "audio-unknown"; }
        public string? SetMute(string? app, bool muted) { Ask($"mute {app ?? "-"} {muted}"); return null; }
        public string? SetOutput(string id) { Ask("output " + id); return id == "0a1b2c3d4e5f" ? null : "audio-unknown"; }
        public string? Media(string key) { Ask("media " + key); return null; }
        public volatile string? ClipError;
        public string? SaveClip() { Ask("clip"); return ClipError; }
        public volatile byte[]? ShotBytes = new byte[800_000];
        public PhoneShot? Shot(out string error) { Ask("shot"); error = "shot-failed"; return ShotBytes is { } b ? new PhoneShot(b, 1600, 900, "Screenshot 2026-12-08 120000.png") : null; }
        /// <summary>Runs in the middle of a sign-in: the phone already counts as in front, the readings don't know it yet.</summary>
        public volatile Action? OnMac;
        public string Mac(IPAddress local) { OnMac?.Invoke(); return IPAddress.IsLoopback(local) ? "AA:BB:CC:DD:EE:FF" : ""; }
    }

    sealed class FakeTerminal(FakeHost host, Action<string> output, Action<string> ended) : IPhoneTerminal
    {
        public volatile bool Disposed;
        public void Send(string line) { lock (host.Events) host.Events.Add("run " + line); output("out: " + line + "\r\n"); }
        public void Exit() => ended("exited");
        public void Dispose() { Disposed = true; ended("closed"); }
    }

    sealed class MemoryStore : IPhoneStore
    {
        public readonly PhoneApiState State = new() { Enabled = true };
        public T Change<T>(Func<PhoneApiState, T> change) { lock (State) return change(State); }
    }

    static readonly X509Certificate2 Cert = MakeCert();
    readonly FakeHost _host = new();
    readonly MemoryStore _store = new();
    DateTime _now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
    bool _allowed = true;
    readonly PhoneServer _server;

    public PhoneServerTests()
    {
        PhoneServer.HandshakeTimeout = PhoneServer.FirstLineTimeout = TimeSpan.FromSeconds(4);
        PhoneServer.IdleTimeout = TimeSpan.FromSeconds(10);
        PhoneServer.SignInTimeout = TimeSpan.FromSeconds(6);
        PhoneServer.SampleMs = 100;
        _server = new PhoneServer(_host, _store, Cert, 0, _ => _allowed, () => _now, IPAddress.Loopback);
    }

    public void Dispose() => _server.Dispose();

    static X509Certificate2 MakeCert()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var made = new CertificateRequest("CN=KOS test", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return new X509Certificate2(made.Export(X509ContentType.Pfx)); // SChannel needs a key in a key store, not an ephemeral one
    }

    /// <summary>A phone: TLS that accepts only the pinned certificate, one JSON object per line.</summary>
    internal sealed class Client : IDisposable
    {
        readonly TcpClient _tcp;
        readonly SslStream _ssl;
        readonly StreamReader _reader;

        public Client(int port, string? pin = null)
        {
            _tcp = new TcpClient();
            _tcp.Connect(IPAddress.Loopback, port);
            _tcp.ReceiveTimeout = 2000; // shorter than the server's time limits below: a connection the server keeps open shows as a timeout
            pin ??= PhoneApi.Fingerprint(Cert);
            _ssl = new SslStream(_tcp.GetStream(), false, (_, cert, _, _) => cert is not null && Convert.ToHexString(SHA256.HashData(cert.GetRawCertData())) == pin);
            _ssl.AuthenticateAsClient("kos");
            _reader = new StreamReader(_ssl, Encoding.UTF8);
        }

        public void Send(string json) { _ssl.Write(Encoding.UTF8.GetBytes(json + "\n")); _ssl.Flush(); }
        public void SendRaw(byte[] bytes) { _ssl.Write(bytes); _ssl.Flush(); }

        /// <summary>The next line as JSON; null when the server closed the connection. A server that stays silent (no line, not closed) throws.</summary>
        public JsonElement? Next()
        {
            try { return _reader.ReadLine() is { } line ? JsonDocument.Parse(line).RootElement : null; }
            catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut }) { throw new TimeoutException("the server neither answered nor closed", ex); }
            catch (IOException) { return null; } // closed (reset) by the server
        }

        /// <summary>The next line of type <paramref name="t"/> (state and deck lines in between are skipped).</summary>
        public JsonElement Expect(string t)
        {
            while (Next() is { } m)
                if (m.GetProperty("t").GetString() == t) return m;
                else if (m.GetProperty("t").GetString() is not ("state" or "deck")) Assert.Fail($"expected {t}, got {m}");
            Assert.Fail($"expected {t}, the connection closed");
            return default;
        }

        public bool Closed() { while (Next() is not null) { } return true; }

        public void Dispose() { _ssl.Dispose(); _tcp.Dispose(); }
    }

    string OpenPairing() => _store.Change(s => PhoneApi.StartPairing(s, _now));

    (string Id, string Token) Pair(Client c, string code)
    {
        c.Send($$"""{"t":"pair","n":1,"code":"{{code}}","name":"Pixel <8>"}""");
        var paired = c.Expect("paired");
        Assert.Equal(1, paired.GetProperty("n").GetInt32());
        c.Expect("hello");
        return (paired.GetProperty("id").GetString()!, paired.GetProperty("token").GetString()!);
    }

    [Fact]
    public void A_phone_pairs_with_the_code_then_signs_in_with_its_token_and_gets_the_readings()
    {
        var code = OpenPairing();
        string id, token;
        using (var c = new Client(_server.Port))
        {
            (id, token) = Pair(c, code);
            var state = c.Expect("state");
            Assert.Equal(12, state.GetProperty("cpu").GetInt32());
            Assert.Equal(61, state.GetProperty("gpuTemp").GetInt32());
            Assert.Equal(144, state.GetProperty("fps").GetInt32());
            Assert.Equal("Gaming", state.GetProperty("profiles")[1].GetString());
        }
        var device = Assert.Single(_store.State.Devices);
        Assert.Equal("Pixel 8", device.Name); // cleaned
        Assert.NotEqual(token, device.TokenHash); // only the hash is kept
        Assert.Null(_store.State.PairCodeHash); // the code is used up

        using var again = new Client(_server.Port);
        again.Send($$"""{"t":"auth","n":2,"id":"{{id}}","token":"{{token}}"}""");
        var hello = again.Expect("hello");
        Assert.Equal(PhoneServer.Version, hello.GetProperty("v").GetInt32());
        // the options' texts as KOS Governor shows them, so the app never says something else
        Assert.Contains(hello.GetProperty("optionTexts").EnumerateArray(), o => o.GetProperty("key").GetString() == "wifiLowLatency" && o.GetProperty("name").GetString() == KosToolbox.Core.Text.Txt.GmWifiName);
        again.Expect("state");
        // Only what changed is sent: the CPU moves, the rest stays.
        _host.Now = _host.Now with { Cpu = 50 };
        var delta = again.Expect("state");
        Assert.Equal(50, delta.GetProperty("cpu").GetInt32());
        Assert.False(delta.TryGetProperty("gpuTemp", out _));
    }

    [Fact]
    public void A_used_code_and_a_wrong_code_are_refused()
    {
        var code = OpenPairing();
        using (var c = new Client(_server.Port)) Pair(c, code);
        using (var c = new Client(_server.Port))
        {
            c.Send($$"""{"t":"pair","code":"{{code}}"}""");
            Assert.Equal("pair-closed", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
        OpenPairing();
        using (var c = new Client(_server.Port))
        {
            c.Send("""{"t":"pair","code":"guess"}""");
            Assert.Equal("pair-code", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
        Assert.Single(_store.State.Devices);
    }

    [Fact]
    public void An_expired_token_and_a_wrong_token_are_refused()
    {
        var code = OpenPairing();
        string id, token;
        using (var c = new Client(_server.Port)) (id, token) = Pair(c, code);
        using (var c = new Client(_server.Port))
        {
            c.Send($$"""{"t":"auth","id":"{{id}}","token":"{{token}}x"}""");
            Assert.Equal("auth", c.Expect("error").GetProperty("error").GetString());
        }
        _now += PhoneApi.TokenLifetime + TimeSpan.FromMinutes(1);
        using (var c = new Client(_server.Port))
        {
            c.Send($$"""{"t":"auth","id":"{{id}}","token":"{{token}}"}""");
            Assert.Equal("expired", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
    }

    [Fact]
    public void Nothing_but_pair_or_auth_is_taken_before_signing_in()
    {
        using var c = new Client(_server.Port);
        c.Send("""{"t":"gamemode","on":true}""");
        Assert.Equal("not-signed-in", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        Assert.Empty(_host.Gamemode);
    }

    [Fact]
    public void A_text_is_not_taken_before_signing_in()
    {
        using var c = new Client(_server.Port);
        c.Send("""{"t":"type","n":1,"text":"a","enter":true}""");
        Assert.Equal("not-signed-in", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        lock (_host.Asked) Assert.Empty(_host.Asked);
    }

    [Fact]
    public void Gamemode_and_profile_are_done_and_an_action_off_the_list_is_refused()
    {
        var code = OpenPairing();
        using var c = new Client(_server.Port);
        Pair(c, code);
        c.Send("""{"t":"gamemode","n":7,"on":true}""");
        Assert.Equal(7, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"profile","n":8,"index":1}""");
        Assert.Equal(8, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"profile","n":9,"index":5}""");
        Assert.Equal("profile", c.Expect("error").GetProperty("error").GetString());
        c.Send("""{"t":"ping","n":10}""");
        Assert.Equal(10, c.Expect("pong").GetProperty("n").GetInt32());
        c.Send("""{"t":"run","n":11,"name":"cmd.exe"}""");
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        Assert.Equal([true], _host.Gamemode);
        Assert.Equal([1, 5], _host.Profiles);
    }

    [Fact]
    public void An_address_that_fails_five_times_is_refused_for_a_while()
    {
        for (var i = 0; i < PhoneServer.MaxFailures; i++)
        {
            using var c = new Client(_server.Port);
            c.Send("""{"t":"auth","id":"nobody","token":"x"}""");
            c.Expect("error");
        }
        Assert.ThrowsAny<IOException>(() => { using var c = new Client(_server.Port); c.Send("""{"t":"ping"}"""); c.Next(); });
        _now += PhoneServer.BlockTime + TimeSpan.FromSeconds(1);
        using var after = new Client(_server.Port); // allowed again
        after.Send("""{"t":"auth","id":"nobody","token":"x"}""");
        Assert.Equal("auth", after.Expect("error").GetProperty("error").GetString());
    }

    [Fact]
    public void A_connection_that_drips_bytes_without_signing_in_is_closed_at_the_sign_in_deadline()
    {
        using var c = new Client(_server.Port);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var closed = false;
        while (!closed && clock.Elapsed < TimeSpan.FromSeconds(14)) // each byte comes well within the per-read limit (4 s)
        {
            try { c.SendRaw("a"u8.ToArray()); Thread.Sleep(1000); }
            catch (IOException) { closed = true; }
        }
        Assert.True(closed, "still open after 14 s");
        Assert.InRange(clock.Elapsed.TotalSeconds, PhoneServer.SignInTimeout.TotalSeconds - 0.5, PhoneServer.SignInTimeout.TotalSeconds + 4);
    }

    [Fact]
    public void One_address_holds_at_most_two_connections_that_are_not_signed_in()
    {
        using var first = new TcpClient();
        using var second = new TcpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0)); // another loopback address is the same address
        first.Connect(IPAddress.Loopback, _server.Port);
        second.Connect(IPAddress.Loopback, _server.Port);
        Thread.Sleep(300); // both taken by the server
        Assert.ThrowsAny<Exception>(() => { using var c = new Client(_server.Port); });
        // Signed-in phones don't count: a paired one still gets in once a slot is free.
        first.Dispose();
        second.Dispose();
        Thread.Sleep(300);
        var code = OpenPairing();
        using var phone = new Client(_server.Port);
        Pair(phone, code);
    }

    [Fact]
    public void An_address_outside_the_local_network_is_closed_before_TLS()
    {
        _allowed = false;
        Assert.ThrowsAny<Exception>(() => { using var c = new Client(_server.Port); });
    }

    [Fact]
    public void A_line_longer_than_the_limit_and_bad_JSON_close_the_connection()
    {
        using (var c = new Client(_server.Port))
        {
            c.SendRaw(Encoding.UTF8.GetBytes(new string('a', PhoneServer.MaxLine + 10)));
            Assert.True(c.Closed());
        }
        using (var c = new Client(_server.Port))
        {
            c.Send("{not json");
            Assert.Equal("bad-request", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed());
        }
    }

    [Fact]
    public void A_revoked_phone_is_disconnected()
    {
        var code = OpenPairing();
        using var c = new Client(_server.Port);
        var (id, _) = Pair(c, code);
        _store.Change(s => PhoneApi.Revoke(s, id));
        _server.Update(_store.State);
        Assert.True(c.Closed());
    }

    void SaveDeck()
    {
        _store.Change(s =>
        {
            s.Deck.Add(new DeckButton { Id = "notepad1", Name = "Notes", Path = @"C:\Windows\notepad.exe", Arguments = "/A", Icon = "iVBORw0KGgo=" });
            s.Deck.Add(new DeckButton { Id = "broken01", Name = "Broken", Path = @"C:\Nope\broken.exe" });
            return 0;
        });
        _server.Update(_store.State);
    }

    [Fact]
    public void The_Stream_Deck_is_sent_on_sign_in_with_ids_names_and_icons_never_the_programs()
    {
        SaveDeck();
        using var c = new Client(_server.Port);
        c.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"P"}""");
        c.Expect("paired");
        c.Expect("hello");
        JsonElement deck;
        while ((deck = c.Next()!.Value).GetProperty("t").GetString() != "deck") { }
        var buttons = deck.GetProperty("deck").EnumerateArray().ToList();
        Assert.Equal(["notepad1", "broken01"], buttons.Select(b => b.GetProperty("id").GetString()));
        Assert.Equal("Notes", buttons[0].GetProperty("name").GetString());
        Assert.Equal("iVBORw0KGgo=", buttons[0].GetProperty("icon").GetString());
        Assert.DoesNotContain("notepad.exe", deck.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/A", deck.GetRawText());
    }

    [Fact]
    public void A_deck_press_runs_only_the_saved_button_whatever_path_the_phone_sends()
    {
        SaveDeck();
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        c.Send("""{"t":"deck","n":5,"id":"notepad1","path":"C:\\evil.exe","arguments":"/c del *","hold":false}""");
        Assert.Equal(5, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"deck","n":6,"id":"notepad1","hold":true}""");
        c.Expect("ok");
        lock (_host.Pressed) Assert.Equal([(@"C:\Windows\notepad.exe", "/A", false), (@"C:\Windows\notepad.exe", "/A", true)], _host.Pressed);
    }

    [Fact]
    public void An_unknown_deck_id_is_refused_and_nothing_runs()
    {
        SaveDeck();
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        foreach (var id in new[] { "nope", "NOTEPAD1", "", @"C:\\Windows\\notepad.exe", new string('a', 40) })
        {
            c.Send($$"""{"t":"deck","n":7,"id":"{{id}}"}""");
            Assert.Equal("deck-unknown", c.Expect("error").GetProperty("error").GetString());
        }
        c.Send("""{"t":"deck","n":8,"id":"broken01"}""");
        Assert.Equal("deck-failed", c.Expect("error").GetProperty("error").GetString());
        lock (_host.Pressed) Assert.Equal([(@"C:\Nope\broken.exe", "", false)], _host.Pressed);
    }

    [Fact]
    public void An_imported_button_not_confirmed_yet_is_neither_sent_nor_run()
    {
        _store.Change(s =>
        {
            s.Deck.Add(new DeckButton { Id = "imported", Name = "From a file", Path = @"C:\x\tool.exe", Unconfirmed = true });
            s.Deck.Add(new DeckButton { Id = "notepad1", Name = "Notes", Path = @"C:\Windows\notepad.exe" });
            return 0;
        });
        _server.Update(_store.State);
        using var c = new Client(_server.Port);
        c.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"P"}""");
        c.Expect("paired");
        JsonElement deck;
        while ((deck = c.Next()!.Value).GetProperty("t").GetString() != "deck") { }
        Assert.Equal(["notepad1"], deck.GetProperty("deck").EnumerateArray().Select(b => b.GetProperty("id").GetString()));
        c.Send("""{"t":"deck","n":9,"id":"imported"}""");
        Assert.Equal("deck-unknown", c.Expect("error").GetProperty("error").GetString());
        lock (_host.Pressed) Assert.Empty(_host.Pressed);
    }

    [Fact]
    public void The_running_buttons_are_in_the_state_and_a_changed_deck_is_sent_again()
    {
        SaveDeck();
        _host.RunningIds = ["notepad1"];
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        JsonElement state;
        while (!(state = c.Expect("state")).TryGetProperty("running", out _)) { }
        Assert.Equal(["notepad1"], state.GetProperty("running").EnumerateArray().Select(e => e.GetString()));
        _store.Change(s => { s.Deck.RemoveAt(1); return 0; });
        _server.Update(_store.State);
        JsonElement deck;
        while ((deck = c.Next()!.Value).GetProperty("t").GetString() != "deck") { }
        Assert.Single(deck.GetProperty("deck").EnumerateArray());
    }

    [Fact]
    public void A_client_pinning_another_certificate_refuses_the_server()
    {
        Assert.ThrowsAny<Exception>(() => { using var c = new Client(_server.Port, pin: new string('0', 64)); });
    }

    [Fact]
    public void The_state_line_holds_only_what_changed()
    {
        var a = PhoneSnapshot.Empty with { Cpu = 10, Profiles = ["A"] };
        Assert.Null(a.Delta(a));
        Assert.Null(a.Delta(a with { Profiles = ["A"] })); // equal lists, not the same array
        var m = (a with { Cpu = 11, Game = "Portal 2" }).Delta(a)!;
        Assert.Equal(11, m.Cpu);
        Assert.Equal("Portal 2", m.Game);
        Assert.Null(m.Gpu);
        Assert.Null(m.Profiles);
        Assert.Equal("""{"t":"state","cpu":11,"game":"Portal 2"}""", PhoneJson.Write(m));
        var full = a.Delta(null)!;
        Assert.Equal(-1, full.Gpu);
        Assert.Equal(["A"], full.Profiles!);
    }

    [Fact]
    public void Requests_are_read_with_their_own_names_and_bad_ones_are_null()
    {
        var r = PhoneJson.Parse("""{"t":"gamemode","n":3,"on":false}""")!;
        Assert.Equal(("gamemode", 3, false), (r.T, r.N, r.On));
        Assert.Null(PhoneJson.Parse("""{"t":"profile","index":"one"}"""));
        Assert.Null(PhoneJson.Parse("nope"));
    }

    [Fact]
    public void The_frame_rate_is_read_from_the_game_s_RTSS_entry_and_bad_memory_gives_none()
    {
        const int Offset = 64, Size = 0x3080;
        var mem = new byte[Offset + Size * 2];
        BinaryPrimitives.WriteUInt32LittleEndian(mem, 0x52545353);
        BinaryPrimitives.WriteUInt32LittleEndian(mem.AsSpan(4), 0x0002000E);
        BinaryPrimitives.WriteUInt32LittleEndian(mem.AsSpan(8), Size);
        BinaryPrimitives.WriteUInt32LittleEndian(mem.AsSpan(12), Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(mem.AsSpan(16), 2);
        var entry = mem.AsSpan(Offset + Size); // the second entry is the game
        BinaryPrimitives.WriteUInt32LittleEndian(entry, 4321);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[268..], 10_000);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[272..], 11_000);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[276..], 165);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[280..], 6_061); // dwFrameTime, µs
        Assert.Equal((165, 6_061), Rtss.Frames(mem, 4321));
        Assert.Equal((-1, -1), Rtss.Frames(mem, 99));
        BinaryPrimitives.WriteUInt32LittleEndian(entry[280..], 0); // no frame yet
        Assert.Equal((165, -1), Rtss.Frames(mem, 4321));
        BinaryPrimitives.WriteUInt32LittleEndian(mem.AsSpan(16), 3); // an array past the end of the view
        Assert.Equal((-1, -1), Rtss.Frames(mem, 4321));
    }

    [Fact]
    public void An_option_goes_to_the_engine_and_a_refused_one_is_an_error_not_a_disconnection()
    {
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        c.Send("""{"t":"option","n":11,"key":"threadDirector","value":0}""");
        Assert.Equal(11, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"option","n":12,"key":"powerPlanId","value":1}""");
        Assert.Equal("option", c.Expect("error").GetProperty("error").GetString());
        c.Send("""{"t":"option","n":13,"key":"threadDirector"}"""); // no value: not an action the phone may ask for
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        lock (_host.Options) Assert.Equal([("threadDirector", 0), ("powerPlanId", 1)], _host.Options);
    }

    [Fact]
    public void The_options_and_the_director_are_in_the_state_only_when_they_change()
    {
        var a = PhoneSnapshot.Empty with { Options = new() { ["threadDirector"] = 1 } };
        Assert.Null(a.Delta(a with { Options = new() { ["threadDirector"] = 1 } }));
        var m = (a with { Options = new() { ["threadDirector"] = 0 }, Held = ["cleanMemory"] }).Delta(a)!;
        Assert.Equal(0, m.Options!["threadDirector"]);
        Assert.Equal(["cleanMemory"], m.Held!);
        Assert.Null(m.Director);
        var directing = a with { Director = new PhoneDirector { Active = true, Game = "cs2.exe", Load = 40 } };
        Assert.Null(directing.Delta(directing with { Director = new PhoneDirector { Active = true, Game = "cs2.exe", Load = 40 } }));
        Assert.Equal(41, (directing with { Director = new PhoneDirector { Active = true, Game = "cs2.exe", Load = 41 } }).Delta(directing)!.Director!.Load);
    }

    [Fact]
    public void Peripherals_are_read_only_when_asked_and_a_change_is_answered_with_the_device_read_back()
    {
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        Thread.Sleep(300); // a few readings go by: no peripheral is read for them
        lock (_host.PeripheralCalls) Assert.Empty(_host.PeripheralCalls);
        c.Send("""{"t":"devices","n":20}""");
        var list = c.Expect("devices");
        Assert.Equal(20, list.GetProperty("n").GetInt32());
        Assert.Equal("Viper", list.GetProperty("devices")[0].GetProperty("name").GetString());
        c.Send("""{"t":"device","n":21,"id":"ABC123ABC123","key":"dpi","value":1600}""");
        c.Expect("ok");
        Assert.Equal(1600, c.Expect("device").GetProperty("devices")[0].GetProperty("dpi").GetInt32());
        c.Send("""{"t":"device","n":22,"id":"ABC123ABC123","key":"sleep","value":60,"color":255}""");
        Assert.Equal("device-refused", c.Expect("error").GetProperty("error").GetString());
        c.Send("""{"t":"device","n":23,"id":"ABC123ABC123","key":"dpi"}"""); // no value
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        lock (_host.PeripheralCalls) Assert.Equal(["list", "ABC123ABC123 dpi 1600 ", "ABC123ABC123 sleep 60 255"], _host.PeripheralCalls);
    }

    (Client C, string Id) TerminalPhone(bool allowed = true)
    {
        var c = new Client(_server.Port);
        var (id, _) = Pair(c, OpenPairing());
        _store.Change(s =>
        {
            s.TerminalEnabled = true;
            s.Devices.Single(d => d.Id == id).Terminal = allowed;
            return PhoneTerminal.SetPin(s, "482916");
        });
        _server.Update(_store.State);
        return (c, id);
    }

    List<string> Events() { lock (_host.Events) return _host.Events.ToList(); }

    [Fact]
    public void The_terminal_opens_with_the_right_PIN_records_each_line_before_running_it_and_streams_the_output()
    {
        var (c, _) = TerminalPhone();
        using (c)
        {
            c.Send("""{"t":"term-in","n":30,"text":"dir"}""");
            Assert.Equal("term-closed", c.Expect("error").GetProperty("error").GetString()); // not open yet
            c.Send("""{"t":"term-open","n":31,"pin":"482916"}""");
            c.Expect("ok");
            c.Send("""{"t":"term-in","n":32,"text":"whoami"}""");
            Assert.Equal("out: whoami\r\n", c.Expect("term-out").GetProperty("text").GetString());
            c.Expect("ok");
            c.Send("""{"t":"term-in","n":33,"text":"dir\r\ndel *"}""");
            Assert.Equal("term-bad", c.Expect("error").GetProperty("error").GetString());
            c.Send("""{"t":"term-close","n":34}""");
            Assert.Equal("closed", c.Expect("term-end").GetProperty("error").GetString());
            c.Expect("ok");
        }
        Assert.Equal(["history Pixel 8: terminal opened", "history Pixel 8: whoami", "run whoami", "history Pixel 8: terminal closed (closed)"], Events());
        Assert.True(_host.Terminal!.Disposed);
    }

    [Fact]
    public void A_wrong_PIN_is_refused_counted_in_the_state_and_recorded()
    {
        var (c, id) = TerminalPhone();
        using (c)
        {
            c.Send("""{"t":"term-open","n":40,"pin":"000000"}""");
            Assert.Equal("term-pin", c.Expect("error").GetProperty("error").GetString());
            Assert.Equal(1, _store.State.Devices.Single(d => d.Id == id).PinFailures);
            Assert.Null(_host.Terminal);
        }
        Assert.Equal(["history Pixel 8: terminal refused: Wrong"], Events());
    }

    [Fact]
    public void A_paired_phone_not_allowed_for_the_terminal_is_refused()
    {
        var (c, _) = TerminalPhone(allowed: false);
        using (c)
        {
            c.Send("""{"t":"term-open","n":41,"pin":"482916"}""");
            Assert.Equal("term-not-allowed", c.Expect("error").GetProperty("error").GetString());
        }
        Assert.Null(_host.Terminal);
    }

    [Fact]
    public void Nothing_runs_when_the_history_can_t_be_written()
    {
        var (c, _) = TerminalPhone();
        using (c)
        {
            c.Send("""{"t":"term-open","n":50,"pin":"482916"}""");
            c.Expect("ok");
            _host.HistoryFails = true;
            c.Send("""{"t":"term-in","n":51,"text":"del *"}""");
            Assert.Equal("term-history", c.Expect("error").GetProperty("error").GetString());
        }
        Assert.DoesNotContain(Events(), e => e.StartsWith("run ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_terminal_closes_when_idle_and_when_it_is_turned_off_in_the_toolbox()
    {
        var idle = PhoneServer.TerminalIdle;
        PhoneServer.TerminalIdle = TimeSpan.FromMilliseconds(600);
        try
        {
            var (c, _) = TerminalPhone();
            using (c)
            {
                c.Send("""{"t":"term-open","n":60,"pin":"482916"}""");
                c.Expect("ok");
                Assert.Equal("idle", c.Expect("term-end").GetProperty("error").GetString());
                Assert.True(_host.Terminal!.Disposed);
                PhoneServer.TerminalIdle = TimeSpan.FromMinutes(5);
                c.Send("""{"t":"term-open","n":61,"pin":"482916"}""");
                c.Expect("ok");
                var second = _host.Terminal!;
                _store.Change(s => s.TerminalEnabled = false);
                _server.Update(_store.State);
                Assert.Equal("off", c.Expect("term-end").GetProperty("error").GetString());
                Assert.True(second.Disposed);
                c.Send("""{"t":"term-in","n":62,"text":"dir"}""");
                Assert.Equal("term-closed", c.Expect("error").GetProperty("error").GetString());
            }
        }
        finally { PhoneServer.TerminalIdle = idle; }
    }

    [Fact]
    public void A_revoked_phone_s_terminal_ends_with_its_connection()
    {
        var (c, id) = TerminalPhone();
        using (c)
        {
            c.Send("""{"t":"term-open","n":70,"pin":"482916"}""");
            c.Expect("ok");
            _store.Change(s => PhoneApi.Revoke(s, id));
            _server.Update(_store.State);
            Assert.True(c.Closed());
        }
        Assert.True(_host.Terminal!.Disposed);
    }

    [Fact]
    public void Each_line_typed_keeps_the_terminal_open_past_the_idle_time()
    {
        var idle = PhoneServer.TerminalIdle;
        PhoneServer.TerminalIdle = TimeSpan.FromMilliseconds(1500);
        try
        {
            var (c, _) = TerminalPhone();
            using (c)
            {
                c.Send("""{"t":"term-open","n":80,"pin":"482916"}""");
                c.Expect("ok");
                for (var i = 0; i < 4; i++) // 4 × 600 ms: well past 1.5 s in all
                {
                    Thread.Sleep(600);
                    c.Send($$"""{"t":"term-in","n":{{81 + i}},"text":"echo {{i}}"}""");
                    c.Expect("term-out");
                    c.Expect("ok");
                }
                Assert.False(_host.Terminal!.Disposed);
            }
        }
        finally { PhoneServer.TerminalIdle = idle; }
    }

    [Fact]
    public void While_the_account_check_refuses_the_terminal_never_opens_and_no_PIN_is_tried()
    {
        var (c, id) = TerminalPhone();
        _host.Blocked = "term-admin-account"; // an administrator at UAC's default level (UAC off no longer refuses: PhoneTerminalTests)
        using (c)
        {
            c.Send("""{"t":"term-open","n":90,"pin":"000000"}""");
            Assert.Equal("term-admin-account", c.Expect("error").GetProperty("error").GetString());
            c.Send("""{"t":"term-open","n":91,"pin":"482916"}""");
            Assert.Equal("term-admin-account", c.Expect("error").GetProperty("error").GetString());
        }
        Assert.Null(_host.Terminal);
        Assert.Equal(0, _store.State.Devices.Single(d => d.Id == id).PinFailures);
    }

    [Fact]
    public void Refusals_that_aren_t_PIN_attempts_aren_t_written_to_the_history()
    {
        var (c, _) = TerminalPhone(allowed: false);
        using (c)
            for (var i = 0; i < 3; i++)
            {
                c.Send($$"""{"t":"term-open","n":{{100 + i}},"pin":"482916"}""");
                Assert.Equal("term-not-allowed", c.Expect("error").GetProperty("error").GetString());
            }
        Assert.Empty(Events());
    }

    [Fact]
    public void A_new_PIN_closes_the_terminals_opened_with_the_old_one()
    {
        var (c, _) = TerminalPhone();
        using (c)
        {
            c.Send("""{"t":"term-open","n":110,"pin":"482916"}""");
            c.Expect("ok");
            _store.Change(s => PhoneTerminal.SetPin(s, "135790"));
            _server.Update(_store.State);
            Assert.Equal("off", c.Expect("term-end").GetProperty("error").GetString());
            c.Send("""{"t":"term-open","n":111,"pin":"482916"}""");
            Assert.Equal("term-pin", c.Expect("error").GetProperty("error").GetString());
            c.Send("""{"t":"term-open","n":112,"pin":"135790"}""");
            c.Expect("ok");
        }
    }

    [Fact]
    public void At_most_two_terminals_are_open_at_once_and_a_closed_one_frees_its_place()
    {
        var phones = new List<(Client C, string Id)>();
        for (var i = 0; i < 3; i++) { var c = new Client(_server.Port); phones.Add((c, Pair(c, OpenPairing()).Id)); }
        _store.Change(s =>
        {
            s.TerminalEnabled = true;
            foreach (var d in s.Devices) d.Terminal = true;
            return PhoneTerminal.SetPin(s, "482916");
        });
        _server.Update(_store.State);
        try
        {
            phones[0].C.Send("""{"t":"term-open","n":120,"pin":"482916"}""");
            phones[0].C.Expect("ok");
            phones[1].C.Send("""{"t":"term-open","n":121,"pin":"482916"}""");
            phones[1].C.Expect("ok");
            phones[2].C.Send("""{"t":"term-open","n":122,"pin":"482916"}""");
            Assert.Equal("term-busy", phones[2].C.Expect("error").GetProperty("error").GetString());
            phones[0].C.Send("""{"t":"term-close","n":123}""");
            phones[0].C.Expect("term-end");
            phones[0].C.Expect("ok");
            phones[2].C.Send("""{"t":"term-open","n":124,"pin":"482916"}""");
            phones[2].C.Expect("ok");
        }
        finally { foreach (var p in phones) p.C.Dispose(); }
    }

    /// <summary>Two fresh phones can both open a terminal: no slot was kept by what came before.</summary>
    void BothSlotsAreFree()
    {
        var phones = new List<Client>();
        try
        {
            for (var i = 0; i < 2; i++)
            {
                var c = new Client(_server.Port);
                phones.Add(c);
                var id = Pair(c, OpenPairing()).Id;
                _store.Change(s => { s.Devices.Single(d => d.Id == id).Terminal = true; return 0; });
            }
            _server.Update(_store.State);
            foreach (var c in phones)
            {
                c.Send("""{"t":"term-open","n":200,"pin":"482916"}""");
                Assert.Equal("ok", c.Expect("ok").GetProperty("t").GetString());
            }
        }
        finally { foreach (var c in phones) c.Dispose(); }
    }

    [Theory]
    [InlineData("close")]
    [InlineData("off")]
    [InlineData("pin")]
    public void A_terminal_closed_turned_off_or_re_PINned_while_cmd_starts_is_ended_and_its_place_given_back(string what)
    {
        var (c, _) = TerminalPhone();
        using (c)
        {
            _host.Gate = new ManualResetEventSlim();
            c.Send("""{"t":"term-open","n":130,"pin":"482916"}""");
            Assert.True(_host.Entered.Wait(5000));
            if (what == "close") c.Send("""{"t":"term-close","n":131}"""); // queued behind the open on this connection
            if (what == "off") { _store.Change(s => s.TerminalEnabled = false); _server.Update(_store.State); }
            if (what == "pin") { _store.Change(s => PhoneTerminal.SetPin(s, "482916")); _server.Update(_store.State); } // same digits, a new hash
            _host.Gate.Set();
            if (what == "close")
            {
                c.Expect("ok"); // opened, then the close that waited for it
                Assert.Equal("closed", c.Expect("term-end").GetProperty("error").GetString());
            }
            else Assert.Equal("term-closed", c.Expect("error").GetProperty("error").GetString());
        }
        _host.Gate = null;
        lock (_host.Opened) Assert.All(_host.Opened, t => Assert.True(t.Disposed));
        _store.Change(s => { s.TerminalEnabled = true; return PhoneTerminal.SetPin(s, "482916"); });
        Thread.Sleep(300); // the closed connection leaves the server
        BothSlotsAreFree();
    }

    [Fact]
    public void A_phone_that_disconnects_while_cmd_starts_leaves_no_terminal_and_no_slot()
    {
        var (c, _) = TerminalPhone();
        _host.Gate = new ManualResetEventSlim();
        c.Send("""{"t":"term-open","n":140,"pin":"482916"}""");
        Assert.True(_host.Entered.Wait(5000));
        c.Dispose();
        Thread.Sleep(300);
        _host.Gate.Set();
        _host.Gate = null;
        Thread.Sleep(300);
        lock (_host.Opened) Assert.All(_host.Opened, t => Assert.True(t.Disposed));
        BothSlotsAreFree();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_terminal_that_can_t_start_or_be_recorded_gives_its_place_back(bool startFails)
    {
        var (c, _) = TerminalPhone();
        using (c)
        {
            if (startFails) _host.OpenFails = true; else _host.HistoryFails = true;
            for (var i = 0; i < 3; i++) // three times: a leaked place would leave none
            {
                c.Send($$"""{"t":"term-open","n":{{150 + i}},"pin":"482916"}""");
                Assert.Equal(startFails ? "term-failed" : "term-history", c.Expect("error").GetProperty("error").GetString());
            }
            (_host.OpenFails, _host.HistoryFails) = (false, false);
        }
        Thread.Sleep(300);
        BothSlotsAreFree();
    }

    [Fact]
    public void A_locked_out_phone_s_attempts_aren_t_written_and_too_many_failures_end_the_connection()
    {
        var (c, id) = TerminalPhone();
        using (c)
        {
            _store.Change(s => s.Devices.Single(d => d.Id == id).PinLockedUntilUtc = _now.AddMinutes(10));
            for (var i = 0; i < PhoneServer.MaxFailures - 1; i++)
            {
                c.Send($$"""{"t":"term-open","n":{{160 + i}},"pin":"482916"}""");
                Assert.Equal("term-locked", c.Expect("error").GetProperty("error").GetString());
            }
            Assert.Empty(Events());
            c.Send("""{"t":"term-open","n":170,"pin":"482916"}""");
            Assert.Equal("term-locked", c.Expect("error").GetProperty("error").GetString());
            Assert.True(c.Closed()); // the address is now refused: this connection ends too
        }
    }

    // ---------- version 2 ----------

    Client SignedIn()
    {
        var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        return c;
    }

    string Error(Client c) => c.Expect("error").GetProperty("error").GetString()!;

    [Fact]
    public void A_text_goes_to_the_PC_and_a_closed_field_is_said_without_closing_the_connection()
    {
        using var c = SignedIn();
        c.Send("""{"t":"type","n":2,"text":"half life","enter":true}""");
        Assert.Equal(2, c.Expect("ok").GetProperty("n").GetInt32());
        _host.TypeError = "type-closed";
        c.Send("""{"t":"type","n":3,"text":"","enter":false}""");
        Assert.Equal("type-closed", Error(c));
        c.Send("""{"t":"ping","n":4}""");
        c.Expect("pong");
        lock (_host.Asked) Assert.Equal(["type half life True", "type  False"], _host.Asked);
    }

    [Fact]
    public void A_text_over_200_units_closes_the_connection()
    {
        using var c = SignedIn();
        c.Send($$"""{"t":"type","n":2,"text":"{{new string('a', 201)}}","enter":false}""");
        Assert.Equal("unknown-action", Error(c));
        Assert.True(c.Closed());
        lock (_host.Asked) Assert.Empty(_host.Asked);
    }

    [Fact]
    public void Hello_says_version_5_with_the_adapters_MAC_and_whether_power_is_allowed_and_state_has_the_games_id()
    {
        _host.Now = _host.Now with { GameId = "steam:730" };
        using var c = new Client(_server.Port);
        c.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
        c.Expect("paired");
        var hello = c.Expect("hello");
        Assert.Equal(5, hello.GetProperty("v").GetInt32());
        Assert.Equal("AA:BB:CC:DD:EE:FF", hello.GetProperty("mac").GetString());
        Assert.False(hello.GetProperty("power").GetBoolean());
        Assert.Equal("steam:730", c.Expect("state").GetProperty("gameId").GetString());
    }

    [Fact]
    public void Games_covers_and_play_go_by_the_library_id()
    {
        using var c = SignedIn();
        c.Send("""{"t":"games","n":2}""");
        var games = c.Expect("games");
        Assert.Equal(2, games.GetProperty("n").GetInt32());
        Assert.Equal(["steam:730", "riot:valorant.live"], games.GetProperty("games").EnumerateArray().Select(g => g.GetProperty("id").GetString()));
        Assert.Equal(1_700_000_000, games.GetProperty("games")[0].GetProperty("lastPlayed").GetInt64());
        c.Send("""{"t":"cover","n":3,"id":"steam:730"}""");
        var cover = c.Expect("cover");
        Assert.Equal(("steam:730", 3), (cover.GetProperty("id").GetString(), cover.GetProperty("n").GetInt32()));
        Assert.Equal([0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9], Convert.FromBase64String(cover.GetProperty("image").GetString()!));
        c.Send("""{"t":"cover","n":4,"id":"riot:valorant.live"}""");
        var none = c.Expect("error");
        Assert.Equal(("cover-none", "riot:valorant.live", 4), (none.GetProperty("error").GetString(), none.GetProperty("id").GetString(), none.GetProperty("n").GetInt32()));
        c.Send("""{"t":"play","n":5,"id":"steam:730"}""");
        Assert.Equal(5, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"play","n":6,"id":"riot:valorant.live"}""");
        Assert.Equal("game-failed", Error(c));
        c.Send("""{"t":"play","n":7,"id":"nope"}""");
        Assert.Equal("game-unknown", Error(c));
        lock (_host.Asked) Assert.Equal(["games", "cover steam:730", "cover riot:valorant.live", "play steam:730", "play riot:valorant.live", "play nope"], _host.Asked);
    }

    [Fact]
    public void At_most_300_games_are_sent_and_a_game_id_over_the_limit_is_refused()
    {
        _host.Library = Enumerable.Range(0, PhoneServer.MaxGames + 1).Select(i => new PhoneGame { Id = $"steam:{i}", Name = $"Game {i}", Launcher = "Steam" }).ToArray();
        using var c = SignedIn();
        c.Send("""{"t":"games","n":2}""");
        Assert.Equal(300, c.Expect("games").GetProperty("games").GetArrayLength());
        var longest = "steam:" + new string('1', PhoneServer.MaxGameId - 6);
        c.Send($$"""{"t":"cover","n":3,"id":"{{longest}}"}""");                // the longest: asked
        Assert.Equal("game-unknown", Error(c));
        c.Send($$"""{"t":"play","n":4,"id":"{{longest}}1"}""");                // one more: refused, and the connection closed
        Assert.Equal("unknown-action", Error(c));
        Assert.True(c.Closed());
        lock (_host.Asked) Assert.Equal(["games", "cover " + longest], _host.Asked);
    }

    [Fact]
    public void A_phone_that_just_paired_is_named_before_the_engine_reads_the_state_again()
    {
        _server.Update(new PhoneApiState { Enabled = true, PowerEnabled = true }); // the engine's copy, read before the pairing: the new phone isn't in it
        using var c = SignedIn();
        c.Send("""{"t":"power","n":2,"action":"lock"}""");
        c.Expect("ok");
        c.Send("""{"t":"ping","n":3}""");
        c.Expect("pong");
        lock (_host.Asked) Assert.Equal(["power lock Pixel 8"], _host.Asked);
    }

    [Fact]
    public void A_power_action_windows_refuses_is_answered_ok_then_power_failed_with_the_same_number()
    {
        _host.PowerError = "power-failed";
        _store.State.PowerEnabled = true;
        _server.Update(_store.State);
        using var c = SignedIn();
        c.Send("""{"t":"power","n":7,"action":"restart"}""");
        Assert.Equal(7, c.Expect("ok").GetProperty("n").GetInt32());     // sent before acting: after a shutdown there is no one to answer
        var failed = c.Expect("error");
        Assert.Equal(("power-failed", 7), (failed.GetProperty("error").GetString(), failed.GetProperty("n").GetInt32()));
        c.Send("""{"t":"ping","n":8}""");
        c.Expect("pong");                                                  // still connected
    }

    [Fact]
    public void Power_needs_the_toolboxs_switch_and_only_the_four_actions()
    {
        using (var c = SignedIn())
        {
            c.Send("""{"t":"power","n":2,"action":"shutdown"}""");
            Assert.Equal("power-off", Error(c));
            lock (_host.Asked) Assert.Empty(_host.Asked);                 // nothing reached the PC
        }
        _store.State.PowerEnabled = true;
        _server.Update(_store.State);
        using (var p = new Client(_server.Port))
        {
            p.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
            p.Expect("paired");
            Assert.True(p.Expect("hello").GetProperty("power").GetBoolean()); // the phone shows its power buttons
        }
        using (var c = SignedIn())
        {
            c.Send("""{"t":"power","n":3,"action":"lock"}""");
            Assert.Equal(3, c.Expect("ok").GetProperty("n").GetInt32());   // answered first: after a shutdown there is no connection left
            c.Send("""{"t":"ping","n":30}""");
            c.Expect("pong");                                               // one request at a time: the lock is done by now
            lock (_host.Asked) Assert.Equal(["power lock Pixel 8"], _host.Asked);
            c.Send("""{"t":"power","n":4,"action":"hibernate"}""");        // not in the list: refused and the connection closed
            Assert.Equal("unknown-action", Error(c));
            Assert.True(c.Closed());
        }
    }

    [Fact]
    public void Sound_is_read_changed_and_sent_back()
    {
        using var c = SignedIn();
        c.Send("""{"t":"audio","n":2}""");
        var audio = c.Expect("audio");
        Assert.Equal((40, 2), (audio.GetProperty("volume").GetInt32(), audio.GetProperty("n").GetInt32()));
        Assert.Equal("Speakers", audio.GetProperty("outputs")[0].GetProperty("name").GetString());
        Assert.True(audio.GetProperty("outputs")[0].GetProperty("default").GetBoolean());
        c.Send("""{"t":"volume","n":3,"value":25}""");
        Assert.Equal(3, c.Expect("ok").GetProperty("n").GetInt32());
        c.Expect("audio");                                                // the sound as it is now, after the change
        c.Send("""{"t":"volume","n":4,"app":"aaaaaaaaaaaa","value":0}""");
        c.Expect("ok");
        c.Expect("audio");
        c.Send("""{"t":"volume","n":5,"app":"bbbbbbbbbbbb","value":10}""");
        Assert.Equal("audio-unknown", Error(c));
        c.Send("""{"t":"mute","n":6,"value":1}""");
        c.Expect("ok");
        c.Expect("audio");
        c.Send("""{"t":"output","n":7,"id":"0a1b2c3d4e5f"}""");
        c.Expect("ok");
        c.Expect("audio");
        c.Send("""{"t":"media","n":8,"key":"next"}""");
        c.Expect("ok");
        _host.AudioFails = true;
        c.Send("""{"t":"audio","n":9}""");
        Assert.Equal("audio-failed", Error(c));
        lock (_host.Asked) Assert.Equal(["audio", "volume - 25", "audio", "volume aaaaaaaaaaaa 0", "audio", "volume bbbbbbbbbbbb 10", "mute - True", "audio", "output 0a1b2c3d4e5f", "audio", "media next", "audio"], _host.Asked);
    }

    [Theory]
    [InlineData("""{"t":"volume","n":2,"value":101}""")]
    [InlineData("""{"t":"volume","n":2,"value":-1}""")]
    [InlineData("""{"t":"mute","n":2,"value":2}""")]
    [InlineData("""{"t":"media","n":2,"key":"stop"}""")]
    [InlineData("""{"t":"cover","n":2}""")]
    [InlineData("""{"t":"volume","n":2,"app":"0123456789012345678901234567890123","value":5}""")]
    [InlineData("""{"t":"type","n":2,"text":"a"}""")]
    [InlineData("""{"t":"type","n":2,"enter":false}""")]
    [InlineData("""{"t":"type","n":2,"text":"a\tb","enter":false}""")]
    [InlineData("""{"t":"type","n":2,"text":"a\nb","enter":true}""")]
    [InlineData("""{"t":"type","n":2,"text":"a\u2028","enter":false}""")]
    public void A_v2_request_outside_its_limits_closes_the_connection(string line)
    {
        using var c = SignedIn();
        c.Send(line);
        Assert.Equal("unknown-action", Error(c));
        Assert.True(c.Closed());
        lock (_host.Asked) Assert.Empty(_host.Asked);
    }

    [Fact]
    public void Save_clip_needs_the_toolboxs_switch_and_hello_says_whether_it_is_on()
    {
        using (var c = new Client(_server.Port))
        {
            c.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
            c.Expect("paired");
            Assert.False(c.Expect("hello").GetProperty("clip").GetBoolean()); // off by default: the phone hides its Save clip card
            c.Send("""{"t":"clip","n":2}""");
            Assert.Equal("clip-off", Error(c));
            c.Send("""{"t":"ping","n":3}""");
            c.Expect("pong");
            lock (_host.Asked) Assert.Empty(_host.Asked); // the replay was never asked
        }
        _store.State.ClipEnabled = true;
        _server.Update(_store.State);
        using var on = new Client(_server.Port);
        on.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
        on.Expect("paired");
        var hello = on.Expect("hello");
        Assert.True(hello.GetProperty("clip").GetBoolean());
        Assert.False(hello.GetProperty("shot").GetBoolean()); // a switch of its own
    }

    [Fact]
    public void A_phone_saves_one_clip_per_clip_length_and_all_phones_at_most_12_an_hour()
    {
        _store.State.ClipEnabled = true;
        _server.Update(_store.State);
        var seconds = PhoneServer.ClipSeconds;
        try
        {
            PhoneServer.ClipSeconds = () => 60; // a 60 s clip: the 15 s floor doesn't count
            using var c = SignedIn();
            c.Send("""{"t":"clip","n":1}""");
            c.Expect("ok");
            _now += TimeSpan.FromSeconds(59);
            c.Send("""{"t":"clip","n":2}""");
            Assert.Equal("clip-busy", Error(c));
            _now += TimeSpan.FromSeconds(1);
            for (var i = 0; i < PhoneServer.MaxClipsPerHour - 1; i++)
            {
                c.Send($$"""{"t":"clip","n":{{10 + i}}}""");
                c.Expect("ok");
                _now += TimeSpan.FromSeconds(60);
            }
            // 12 clips in the last hour (at 0, 60, ..., 660 s; now 720 s): the 13th waits until the first is an hour old.
            c.Send("""{"t":"clip","n":30}""");
            Assert.Equal("clip-limit", Error(c));
            using (var other = SignedIn()) // the cap is for all phones together
            {
                other.Send("""{"t":"clip","n":1}""");
                Assert.Equal("clip-limit", Error(other));
            }
            _now += TimeSpan.FromHours(1) - TimeSpan.FromSeconds(720);
            c.Send("""{"t":"clip","n":31}""");
            c.Expect("ok");
            lock (_host.Asked) Assert.Equal(PhoneServer.MaxClipsPerHour + 1, _host.Asked.Count(a => a == "clip"));
        }
        finally { PhoneServer.ClipSeconds = seconds; }
    }

    [Fact]
    public void Save_clip_asks_the_replay_and_says_why_not()
    {
        _store.State.ClipEnabled = true;
        _server.Update(_store.State);
        using var c = SignedIn();
        c.Send("""{"t":"clip","n":2}""");
        Assert.Equal(2, c.Expect("ok").GetProperty("n").GetInt32());
        c.Send("""{"t":"clip","n":3}"""); // again within the interval: refused without asking the replay
        Assert.Equal("clip-busy", Error(c));
        using (var other = SignedIn()) // another phone has its own interval
        {
            other.Send("""{"t":"clip","n":1}""");
            other.Expect("ok");
        }
        _now += PhoneServer.ClipInterval;
        _host.ClipError = "replay-not-recording";
        c.Send("""{"t":"clip","n":4}""");
        Assert.Equal("replay-not-recording", Error(c));
        c.Send("""{"t":"ping","n":5}"""); // a refusal, not a bad request: the connection stays
        c.Expect("pong");
        lock (_host.Asked) Assert.Equal(["clip", "clip", "clip"], _host.Asked);
    }

    [Fact]
    public void The_state_says_when_the_replay_records()
    {
        var off = PhoneSnapshot.Empty;
        var on = off with { Replay = true };
        Assert.True(on.Delta(off)!.Replay);
        Assert.Null(on.Delta(on)); // unchanged: nothing sent
        Assert.False(off.Delta(on)!.Replay);
        Assert.Contains("\"replay\":true", PhoneJson.Write(on.Delta(null)!));
    }

    [Fact]
    public void A_screenshot_needs_the_toolboxs_switch_and_hello_says_whether_it_is_on()
    {
        using (var c = new Client(_server.Port))
        {
            c.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
            c.Expect("paired");
            Assert.False(c.Expect("hello").GetProperty("shot").GetBoolean()); // off by default: the phone hides its Screenshot button
            c.Send("""{"t":"shot","n":2}""");
            Assert.Equal("shot-off", Error(c));
            c.Send("""{"t":"ping","n":3}""");
            c.Expect("pong");                                                 // refused, still connected
            lock (_host.Asked) Assert.Empty(_host.Asked);                    // the screen was never read
        }
        _store.State.ShotEnabled = true;
        _server.Update(_store.State);
        using var on = new Client(_server.Port);
        on.Send($$"""{"t":"pair","n":1,"code":"{{OpenPairing()}}","name":"Pixel"}""");
        on.Expect("paired");
        var hello = on.Expect("hello");
        Assert.True(hello.GetProperty("shot").GetBoolean());
        Assert.False(hello.GetProperty("power").GetBoolean());               // a switch of its own: power stays off
    }

    [Fact]
    public void The_3_second_limit_is_per_phone_across_its_connections()
    {
        _store.State.ShotEnabled = true;
        _server.Update(_store.State);
        using var c = new Client(_server.Port);
        var (id, token) = Pair(c, OpenPairing());
        using var second = new Client(_server.Port);                     // the same phone signed in again
        second.Send($$"""{"t":"auth","n":1,"id":"{{id}}","token":"{{token}}"}""");
        second.Expect("hello");
        using var other = SignedIn();                                     // another phone
        c.Send("""{"t":"shot","n":2}""");
        c.Expect("shot");
        second.Send("""{"t":"shot","n":3}""");
        Assert.Equal("shot-busy", Error(second));
        other.Send("""{"t":"shot","n":4}""");
        other.Expect("shot");
        lock (_host.Asked) Assert.Equal(["shot", "shot"], _host.Asked);
    }

    [Fact]
    public void A_screenshot_goes_only_to_the_phone_that_asked_at_most_every_3_seconds()
    {
        _store.State.ShotEnabled = true;
        _server.Update(_store.State);
        using var c = SignedIn();
        using var other = SignedIn();
        c.Send("""{"t":"shot","n":2}""");
        var shot = c.Expect("shot");                                     // a line far over 1024 bytes: only the phone's lines are capped
        Assert.Equal((800_000, 1600, 900, "Screenshot 2026-12-08 120000.png"), (Convert.FromBase64String(shot.GetProperty("image").GetString()!).Length, shot.GetProperty("w").GetInt32(), shot.GetProperty("h").GetInt32(), shot.GetProperty("file").GetString()));
        c.Send("""{"t":"shot","n":3}""");
        Assert.Equal("shot-busy", Error(c));
        _now += PhoneServer.ShotInterval;
        _host.ShotBytes = null;
        c.Send("""{"t":"shot","n":4}""");
        Assert.Equal("shot-failed", Error(c));
        other.Send("""{"t":"ping","n":9}""");
        Assert.Equal(9, other.Expect("pong").GetProperty("n").GetInt32()); // the other phone got no shot line in between
        lock (_host.Asked) Assert.Equal(["shot", "shot"], _host.Asked);
    }

    [Fact]
    public void A_phone_that_stops_reading_doesnt_hold_the_engines_loop_when_the_session_summary_goes_out()
    {
        _store.State.ShotEnabled = true;
        _server.Update(_store.State);
        _host.ShotBytes = new byte[24_000_000];                         // 32 MB of base64: far more than the socket buffers hold
        using var c = SignedIn();
        c.Send("""{"t":"shot","n":2}""");                               // and never read: the connection's thread is stuck writing it
        Thread.Sleep(1000);
        var report = new KosToolbox.Core.SystemInfo.GamemodeSession { Start = new DateTime(2026, 12, 8, 20, 0, 0), End = new DateTime(2026, 12, 8, 20, 30, 0), Game = "Portal 2", Summary = "30 min" };
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _server.Session(PhoneApiRunner.SessionMessage(report, null));    // called on the engine's loop
        Assert.True(timer.ElapsedMilliseconds < 1000, $"{timer.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void The_session_summary_goes_to_the_phones_connected_then()
    {
        using var c = SignedIn();
        using var notSignedIn = new Client(_server.Port);
        var report = new KosToolbox.Core.SystemInfo.GamemodeSession { Start = new DateTime(2026, 12, 8, 20, 0, 0), End = new DateTime(2026, 12, 8, 21, 30, 0), Game = "Counter-Strike 2", Summary = "1 h 30 min, no warnings" };
        _server.Session(PhoneApiRunner.SessionMessage(report, ("Counter-Strike 2", new GameSessionSummary { Minutes = 90, Fps = 143.6, Low1 = 88, CpuTemp = 71 })));
        var session = c.Expect("session");
        Assert.Equal(("Counter-Strike 2", 90, 144, 88, 71, -1, "1 h 30 min, no warnings"),
            (session.GetProperty("game").GetString(), session.GetProperty("minutes").GetInt32(), session.GetProperty("fps").GetInt32(), session.GetProperty("low1").GetInt32(),
             session.GetProperty("cpuTemp").GetInt32(), session.GetProperty("gpuTemp").GetInt32(), session.GetProperty("summary").GetString()));
        _server.Session(PhoneApiRunner.SessionMessage(report, null));
        var noGame = c.Expect("session");
        Assert.Equal((90, -1), (noGame.GetProperty("minutes").GetInt32(), noGame.GetProperty("fps").GetInt32()));
        notSignedIn.Send("""{"t":"ping","n":1}""");
        Assert.Equal("not-signed-in", Error(notSignedIn));              // nothing was pushed to it before
    }
}
