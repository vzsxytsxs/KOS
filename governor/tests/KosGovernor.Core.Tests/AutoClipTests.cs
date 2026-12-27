using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Automatic clips (governor/README.md): whose play it is, when it becomes a clip, and what may reach the engine.</summary>
public sealed class AutoClipTests
{
    const string Me = "76561198000000001", Other = "76561198000000002", Token = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";
    static readonly AutoClipGame Default = new() { On = true };

    /// <summary>A post in the game's own format (provider, map, player_id, player_state).</summary>
    static string Post(int kills = 0, string player = Me, string phase = "live", string mode = "competitive", string team = "CT", int ct = 3, int t = 2, string map = "de_dust2", string token = Token) => $$"""
        { "provider": { "name": "Counter-Strike: Global Offensive", "appid": 730, "version": 14013, "steamid": "{{Me}}", "timestamp": 1766692800 },
          "map": { "mode": "{{mode}}", "name": "{{map}}", "phase": "{{phase}}", "round": 5, "team_ct": { "score": {{ct}}, "timeouts_remaining": 1 }, "team_t": { "score": {{t}}, "timeouts_remaining": 1 }, "num_matches_to_win_series": 0 },
          "player": { "steamid": "{{player}}", "name": "x", "observer_slot": 1, "team": "{{team}}", "activity": "playing",
            "state": { "health": 100, "armor": 100, "helmet": true, "flashed": 0, "smoked": 0, "burning": 0, "money": 800, "round_kills": {{kills}}, "round_killhs": 0, "equip_value": 4400 } },
          "auth": { "token": "{{token}}" } }
        """;

    static (bool NewMatch, Play? Play) Read(Cs2Events e, string post, AutoClipGame? wants = null)
    {
        using var json = JsonDocument.Parse(post);
        return e.Read(json.RootElement, wants ?? Default);
    }

    // ---------- CS2: whose play ----------

    [Fact]
    public void MyKillsInARoundCountFromTheChosenNumber()
    {
        var e = new Cs2Events();
        Assert.True(Read(e, Post(0)).NewMatch);
        Assert.Null(Read(e, Post(1)).Play);
        Assert.Null(Read(e, Post(2)).Play);
        Assert.Equal(new Play(3, false), Read(e, Post(3)).Play);
        Assert.Null(Read(e, Post(3)).Play); // the same count again (a heartbeat)
        Assert.Equal(new Play(4, false), Read(e, Post(4)).Play);
        Assert.Null(Read(e, Post(0)).Play); // the next round
        Assert.Null(Read(e, Post(1)).Play);
        Assert.Null(Read(e, Post(5), new AutoClipGame { On = true, Kills = 0 }).Play); // kills never
    }

    [Fact]
    public void DeadAndWatchingATeammateHisKillsAreNotMine()
    {
        var e = new Cs2Events();
        Read(e, Post(0));
        Read(e, Post(1));
        Assert.Null(Read(e, Post(3, player: Other)).Play);
        Assert.Null(Read(e, Post(5, player: Other)).Play);
        Assert.Null(Read(e, Post(0)).Play); // back to me: his count isn't my start
        Assert.Equal(new Play(3, false), Read(e, Post(3)).Play);
    }

    [Fact]
    public void KillsFromBeforeTheFirstPostWarmupAndGamesWithoutRoundsAreNoPlay()
    {
        var e = new Cs2Events();
        Assert.Null(Read(e, Post(4)).Play); // the engine started in the middle of a round
        e = new Cs2Events();
        Read(e, Post(0, phase: "warmup"));
        Assert.Null(Read(e, Post(3, phase: "warmup")).Play);
        foreach (var mode in new[] { "deathmatch", "gungameprogressive", "training" })
        {
            e = new Cs2Events();
            Read(e, Post(0, mode: mode));
            Assert.Null(Read(e, Post(9, mode: mode)).Play);
        }
    }

    [Theory]
    [InlineData("CT", 13, 7, true)]
    [InlineData("T", 13, 7, false)]
    [InlineData("T", 7, 13, true)]
    [InlineData("CT", 12, 12, false)] // a draw
    public void AWinIsMySidesAndSaidOnce(string team, int ct, int t, bool won)
    {
        var e = new Cs2Events();
        Read(e, Post(0, team: team, ct: 6, t: 6));
        Read(e, Post(0, player: Other, team: team == "CT" ? "T" : "CT")); // watching the other side at the end
        Assert.Equal(won ? new Play(0, true) : null, Read(e, Post(0, player: Other, phase: "gameover", ct: ct, t: t)).Play);
        Assert.Equal((false, null), Read(e, Post(0, phase: "gameover", team: team, ct: ct, t: t)));
        Assert.True(Read(e, Post(0, phase: "warmup")).NewMatch); // the next one, on the same map
    }

    [Fact]
    public void TheLastKillAndTheWinInOnePostAreOnePlayAndAWinCanBeLeftOut()
    {
        var e = new Cs2Events();
        Read(e, Post(2));
        Assert.Equal(new Play(3, true), Read(e, Post(3, phase: "gameover", ct: 13)).Play);
        e = new Cs2Events();
        Read(e, Post(2));
        Assert.Null(Read(e, Post(2, phase: "gameover", ct: 13), new AutoClipGame { On = true, Win = false }).Play);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{ \"map\": 3, \"player\": [] }")]
    [InlineData("{ \"map\": { \"name\": \"\\ud800\", \"phase\": \"live\" } }")] // half of a surrogate pair: not text
    [InlineData("{ \"map\": { \"name\": \"de_dust2\", \"phase\": \"live\", \"mode\": \"competitive\" }, \"player\": { \"steamid\": 7, \"state\": { \"round_kills\": \"3\" } } }")]
    [InlineData("{ \"map\": { \"name\": \"de_dust2\", \"phase\": \"live\", \"mode\": \"competitive\" }, \"player\": { \"state\": { \"round_kills\": 5 } } }")] // no ids: two missing ones aren't the same
    public void APostWithOddValuesIsNoPlay(string post)
    {
        var e = new Cs2Events();
        Assert.Null(Read(e, post).Play);
        Assert.Null(Read(e, post).Play);
    }

    // ---------- LoL ----------

    /// <summary>In the format of Riot's sample (static.developer.riotgames.com/docs/lol/liveclientdata_events.json).</summary>
    static string Events(params string[] more) => "{ \"Events\": [ " + string.Join(", ", new[]
    {
        "{ \"EventID\": 0, \"EventName\": \"GameStart\", \"EventTime\": 0.0563 }",
        "{ \"EventID\": 1, \"EventName\": \"MinionsSpawning\", \"EventTime\": 65.0 }",
    }.Concat(more)) + " ] }";
    static string Multi(int id, string who, int streak) => $"{{ \"EventID\": {id}, \"EventName\": \"Multikill\", \"EventTime\": 200.5, \"KillerName\": \"{who}\", \"KillStreak\": {streak} }}";
    static string End(int id, string result) => $"{{ \"EventID\": {id}, \"EventName\": \"GameEnd\", \"EventTime\": 1500.5, \"Result\": \"{result}\" }}";

    static Play? Read(LolEvents e, string events, string? me = "Riot Tuxedo#TXC1", AutoClipGame? wants = null)
    {
        using var json = JsonDocument.Parse(events);
        return e.Read(json.RootElement, me, wants ?? Default);
    }

    [Fact]
    public void InLolOnlyMyMultikillsAndMyWinCount()
    {
        var e = new LolEvents();
        Assert.Null(Read(e, Events()));
        Assert.Null(Read(e, Events(Multi(2, "Riot Tuxedo", 2))));
        Assert.Null(Read(e, Events(Multi(2, "Riot Tuxedo", 2), Multi(3, "Someone Else", 5))));
        string[] now = [Multi(2, "Riot Tuxedo", 2), Multi(3, "Someone Else", 5), Multi(4, "Riot Tuxedo", 3), Multi(5, "riot tuxedo", 4)];
        Assert.Equal(new Play(4, false), Read(e, Events(now)));
        Assert.Null(Read(e, Events(now))); // each event once
        Assert.Equal(new Play(0, true), Read(e, Events([.. now, End(6, "Win")])));
        e = new LolEvents();
        Read(e, Events());
        Assert.Null(Read(e, Events(End(2, "Lose"))));
    }

    [Fact]
    public void InLolWatchingAMatchAndWhatHappenedBeforeTheFirstReadAreNoPlay()
    {
        var e = new LolEvents();
        Assert.Null(Read(e, Events(Multi(2, "Riot Tuxedo", 5))));
        Assert.Null(Read(e, Events(Multi(2, "Riot Tuxedo", 5))));
        foreach (var nobody in new[] { null, "" })
        {
            e = new LolEvents();
            Read(e, Events(), nobody);
            Assert.Null(Read(e, Events(Multi(2, "", 5), End(3, "Win")), nobody));
        }
        Assert.Null(Read(new LolEvents(), "{ \"Events\": 4 }"));
        Assert.Null(Read(new LolEvents(), "7"));
    }

    // ---------- when ----------

    [Fact]
    public void AClipWaitsForTheEndOfThePlayAndCloseOnesAreOne()
    {
        var p = new ClipPlanner();
        p.Add(new(3, false), 1_000, 60);
        Assert.Null(p.Take(15_999));
        p.Add(new(4, false), 10_000, 60); // within 15 s: the same clip, a little later
        Assert.Null(p.Take(24_999));
        Assert.Equal(new Play(4, false), p.Take(25_000));
        Assert.Null(p.Take(99_000)); // once
        p.Add(new(3, false), 100_000, 60);
        p.Add(new(0, true), 101_000, 60); // nothing comes after a win: 5 s
        Assert.Null(p.Take(105_999));
        Assert.Equal(new Play(3, true), p.Take(106_000));
    }

    [Fact]
    public void AShortClipNeverWaitsUntilThePlayIsGoneFromIt()
    {
        var p = new ClipPlanner();
        p.Add(new(3, false), 0, 15);
        Assert.NotNull(p.Take(5_000));
        for (var t = 100_000L; t < 150_000; t += 10_000) p.Add(new(3, false), t, 60); // a long chain
        Assert.NotNull(p.Take(150_000)); // 10 s before the first one leaves a 60 s clip
    }

    [Fact]
    public void AMatchHasALimitAndTheNextOneStartsAgain()
    {
        var p = new ClipPlanner();
        var now = 0L;
        int Clips(int plays) { var n = 0; for (var i = 0; i < plays; i++) { p.Add(new(3, false), now += 60_000, 60); if (p.Take(now + 15_000) is not null) n++; } return n; }
        Assert.Equal(ClipPlanner.MaxPerMatch, Clips(ClipPlanner.MaxPerMatch + 5));
        p.NewMatch();
        Assert.Equal(1, Clips(1));
    }

    [Fact]
    public async Task MatchesForgedOneAfterAnotherStopAtTheHoursLimit()
    {
        var b = new ClipBudget();
        for (var i = 0; i < ClipBudget.MaxPerHour; i++) Assert.True(b.Take(i * 1000));
        Assert.False(b.Take(3_599_999));
        Assert.True(b.Take(3_600_000)); // the first one is an hour old
        Assert.False(b.Take(3_600_001));

        var port = FreePort();
        var settings = new ReplaySettings();
        settings.AutoClips.Cs2.On = true;
        var saved = 0;
        using var host = new AutoClipHost(() => settings, () => true, _ => { saved++; return true; }, n => n == "cs2", _ => Token, _ => { }, port);
        host.Step(Environment.TickCount64);
        for (var i = 0; i < ClipBudget.MaxPerHour + 5; i++)
        {
            await Send(port, Http(port, Post(0)));
            await Send(port, Http(port, Post(0, phase: "gameover", ct: 13)));
            host.Step(Environment.TickCount64 + 6_000);
        }
        Assert.Equal(ClipBudget.MaxPerHour, saved);
        settings.AutoClips.Cs2.On = false;
        host.Step(Environment.TickCount64);
    }

    [Fact]
    public void AFailedRemovalOfTheFileIsTriedAgain()
    {
        var settings = new ReplaySettings();
        var (tries, fails) = (0, true);
        using var host = new AutoClipHost(() => settings, () => false, _ => true, _ => false, _ => { tries++; return fails ? throw new InvalidOperationException("Explorer isn't running") : null; }, _ => { });
        host.Step(0);
        host.Step(30_000);
        Assert.Equal(1, tries);
        fails = false;
        host.Step(60_000);
        host.Step(200_000); // done: not again
        Assert.Equal(2, tries);
    }

    [Fact]
    public void AfterAFailureNoPortStaysOpen()
    {
        var port = FreePort();
        var settings = new ReplaySettings();
        settings.AutoClips.Cs2.On = true;
        var fail = false;
        var published = new ManualResetEventSlim();
        using var host = new AutoClipHost(() => fail ? throw new FormatException("odd") : settings, () => true, _ => true, _ => true, _ => Token, _ => published.Set(), port);
        host.Sync();
        Assert.True(published.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(Listens(port));
        fail = true;
        Assert.True(SpinWait.SpinUntil(() => !Listens(port), TimeSpan.FromSeconds(5)));
    }

    // ---------- an automatic clip never takes the place of one asked for ----------

    [Fact]
    public void AClipAskedForWaitsOnlyForTheAutomaticOneBeingWrittenAndGoesNext()
    {
        var r = new ReplayHost.Running { Job = null!, Input = null!, Output = null!, Signature = "", Pid = 0 };
        Assert.True(ReplayHost.NextSave(r, auto: true, 0));
        Assert.False(ReplayHost.NextSave(r, auto: true, 10));
        Assert.False(ReplayHost.NextSave(r, auto: false, 20)); // the key: held, not lost
        Assert.Equal((true, true), ReplayHost.SaveDone(r, 1000));
        Assert.False(ReplayHost.NextSave(r, auto: true, 1010)); // the user's is being written now
        Assert.Equal((false, false), ReplayHost.SaveDone(r, 2000));
        Assert.True(ReplayHost.NextSave(r, auto: false, 3000));
        Assert.False(ReplayHost.NextSave(r, auto: true, 3010));
        Assert.True(ReplayHost.NextSave(r, auto: true, 3000 + 60_000)); // KosReplay.exe never answered: not held for ever
    }

    /// <summary>The replay's host with a KosReplay.exe that is only a pipe: what it was sent, and the notices shown.</summary>
    sealed class FakeReplay : IDisposable
    {
        readonly System.IO.Pipes.NamedPipeClientStream _client;
        readonly System.Collections.Concurrent.BlockingCollection<string> _sent = new();
        public readonly GovernorConfig Config = new();
        public readonly List<(string Title, string Text)> Notices = [];
        public readonly ReplayHost Host;
        public readonly ReplayHost.Running Running;

        public FakeReplay()
        {
            var name = "KOS-test-" + Guid.NewGuid().ToString("N");
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
            var input = PhoneTerminalProcess.Pipe(name + "-in", System.IO.Pipes.PipeDirection.Out, user);
            _client = new(".", name + "-in", System.IO.Pipes.PipeDirection.In);
            _client.Connect(2000);
            input.WaitForConnection();
            Config.Replay.Enabled = true;
            Host = new ReplayHost(() => Config, () => false, () => null, () => IntPtr.Zero, (title, text, _) => Notices.Add((title, text)));
            Running = new() { Job = new Microsoft.Win32.SafeHandles.SafeFileHandle(IntPtr.Zero, true), Input = input, Output = PhoneTerminalProcess.Pipe(name + "-out", System.IO.Pipes.PipeDirection.In, user), Signature = "", Pid = 0, Ready = true };
            Host._running = Running;
            new Thread(() => { try { using var r = new StreamReader(_client); while (r.ReadLine() is { } l) _sent.Add(l); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* the test closed the pipe */ } }) { IsBackground = true }.Start();
        }

        /// <summary>The next line KosReplay.exe is sent; null when none comes.</summary>
        public string? Sent(int ms = 3000) => _sent.TryTake(out var l, ms) ? l : null;
        public void Says(string line) => Host.Handle(Running, line);
        public void Dispose() { Host._running = null; Host.Dispose(); Running.Job.Dispose(); Running.Input.Dispose(); Running.Output.Dispose(); _client.Dispose(); }
    }

    const string AutoFile = @"C:\Clips\KOS Replay 2026-12-25 21-32-05 CS2 3 kills.mp4", KeyFile = @"C:\Clips\KOS Replay 2026-12-25 21-32-08.mp4";

    [Theory]
    [InlineData("saved 60.0\t" + AutoFile)]
    [InlineData("error save\tthe disk is full")]
    public void TheKeyPressedDuringAnAutomaticClipIsSavedRightAfterItHoweverItEnds(string end)
    {
        using var r = new FakeReplay();
        Assert.True(r.Host.SaveAuto("CS2 3 kills"));
        Assert.Equal("save CS2 3 kills", r.Sent());
        Assert.Null(r.Host.Save()); // taken, not refused
        Assert.Null(r.Sent(200));   // and not sent while the other is written
        r.Says("error mic\tthe microphone is gone"); // not the clip's end
        Assert.Null(r.Sent(200));
        r.Says(end);
        Assert.Equal("save", r.Sent());
        Assert.False(r.Host.SaveAuto("CS2 4 kills")); // the user's is being written
        r.Says("saved 60.0\t" + KeyFile);
        Assert.Null(r.Sent(200)); // once
        Assert.True(r.Host.SaveAuto("CS2 4 kills"));
    }

    [Fact]
    public void TheNoticeCanBeTurnedOffForAutomaticClipsOnly()
    {
        using var r = new FakeReplay();
        void Auto(string end) { Assert.True(r.Host.SaveAuto("CS2 3 kills")); r.Says(end); }
        void Key(string end) { Assert.Null(r.Host.Save()); r.Says(end); }
        Auto("saved 60.0\t" + AutoFile);
        Assert.Contains(Path.GetFileName(AutoFile), Assert.Single(r.Notices).Text); // on by default
        r.Notices.Clear();

        r.Config.Replay.AutoClips.Notice = false;
        Auto("saved 60.0\t" + AutoFile);
        Auto("error save\tthe disk is full");
        Assert.Empty(r.Notices);
        Key("saved 60.0\t" + KeyFile);
        Assert.Contains(Path.GetFileName(KeyFile), Assert.Single(r.Notices).Text);
        Key("error save\tthe disk is full");
        Assert.Equal(2, r.Notices.Count);
    }

    // ---------- the name ----------

    [Fact]
    public void AnAutomaticClipsNameSaysTheGameAndThePlayInBothLanguages()
    {
        foreach (var (pt, label) in new[] { (false, "CS2 3 kills"), (true, "CS2 3 abates") })
        {
            using var _ = UiLanguage.Use(pt);
            Assert.Equal(label, AutoClipName.Label("CS2", new(3, false)));
            foreach (var play in new Play[] { new(3, false), new(5, true), new(0, true), new(12, false) })
                foreach (var game in new[] { "CS2", "LoL" })
                {
                    var name = $"KOS Replay 2026-12-25 21-32-05 {AutoClipName.Label(game, play)}.mp4";
                    Assert.True(AutoClipName.IsAuto(name), name);
                    Assert.NotNull(CouchCaptures.Of(@"C:\Clips\" + name, true)); // couch mode's Captures lists it
                    Assert.True(Encoding.UTF8.GetByteCount("save " + AutoClipName.Label(game, play)) < 64); // what KosReplay.exe reads of a line
                }
        }
        foreach (var other in new[] { "KOS Replay 2026-12-25 21-32-05.mp4", "KOS Replay 2026-12-25 21-32-05 (2).mp4", "KOS Replay 2026-12-25 21-32-05 CS2.mp4", "KOS Replay 2026-12-25 21-32-05 CS2 best.mp4" })
            Assert.False(AutoClipName.IsAuto(other), other);
    }

    // ---------- the port ----------

    static async Task<string> Send(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        try
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(request));
            using var reader = new StreamReader(stream);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return (await reader.ReadLineAsync(limit.Token) ?? "").Replace("HTTP/1.1 ", "");
        }
        catch (IOException) { return "closed"; }
    }

    static string Http(int port, string body, string? headers = null, string method = "POST") =>
        $"{method} / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nUser-Agent: Valve/Steam HTTP Client 1.0 (730)\r\nContent-Type: application/json\r\n{headers}Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";

    [Fact]
    public async Task OnlyAPostWithThePasswordIsRead()
    {
        var posts = 0;
        using var listener = new Cs2Listener(Token, _ => posts++, 0);
        var port = listener.Port;
        Assert.Equal(IPAddress.Loopback, listener.Address.Address); // this PC only
        Assert.Equal("200 OK", await Send(port, Http(port, Post())));
        Assert.Equal(1, posts);
        Assert.Equal("403 Forbidden", await Send(port, Http(port, Post(token: Token.Replace('0', '1')))));
        Assert.Equal("403 Forbidden", await Send(port, Http(port, "{}")));
        Assert.Equal("400 Bad Request", await Send(port, Http(port, "{ \"auth\": ")));
        Assert.Equal("400 Bad Request", await Send(port, Http(port, new string('[', 200)))); // nested too deep
        Assert.Equal("400 Bad Request", await Send(port, "nonsense\r\n\r\n"));
        Assert.Equal("403 Forbidden", await Send(port, Http(port, Post(), "Origin: https://example.com\r\n"))); // a web page
        Assert.Equal("403 Forbidden", await Send(port, Http(port, Post()).Replace($"127.0.0.1:{port}", "evil.test")));
        Assert.Equal("405 Method Not Allowed", await Send(port, Http(port, Post(), method: "PUT")));
        Assert.Equal("411 Length Required", await Send(port, $"POST / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n"));
        Assert.Equal(1, posts);
    }

    [Fact]
    public async Task AHugePostIsRefusedUnreadAndTheNextOneStillWorks()
    {
        var posts = 0;
        using var listener = new Cs2Listener(Token, _ => posts++, 0);
        var port = listener.Port;
        Assert.Equal("413 Content Too Large", await Send(port, $"POST / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nContent-Length: {Cs2Listener.MaxBody + 1}\r\n\r\n"));
        Assert.Equal("431 Request Header Fields Too Large", await Send(port, new string('x', Cs2Listener.MaxHead)));
        Assert.Equal("closed", (await Send(port, $"POST / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nContent-Length: 500\r\n\r\n{{")) is "" or "closed" ? "closed" : "answered"); // never finishes: cut off
        Assert.Equal("200 OK", await Send(port, Http(port, Post())));
        Assert.Equal(1, posts);
    }

    [Fact]
    public async Task AFloodWaitsForTheNextSecond()
    {
        using var listener = new Cs2Listener(Token, _ => { }, 0);
        var port = listener.Port;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < Cs2Listener.MaxPerSecond * 2 + 2; i++) Assert.Equal("200 OK", await Send(port, Http(port, Post())));
        Assert.True(clock.ElapsedMilliseconds >= 1000, $"{clock.ElapsedMilliseconds} ms");
    }

    // ---------- CS2's file ----------

    [Fact]
    public void TheFileIsKossOwnKeepsItsPasswordAndNeverReplacesAnother()
    {
        var folder = Directory.CreateTempSubdirectory("kos-clips-").FullName;
        try
        {
            var path = Path.Combine(folder, Cs2Config.FileName);
            var token = Cs2Config.Ensure(folder);
            Assert.Matches("^[0-9a-f]{64}$", token);
            var root = Vdf.Parse(File.ReadAllText(path))!.Block("KOS automatic clips")!;
            Assert.Equal(($"http://127.0.0.1:{Cs2Config.Port}/", token), (root.Text("uri"), root.Block("auth")!.Text("token")));
            Assert.Equal(token, Cs2Config.Ensure(folder)); // CS2 has read it: an engine that starts again keeps it
            File.WriteAllText(path, Cs2Config.Text(token).Replace("\"throttle\" \"0.5\"", "\"throttle\" \"9\""));
            Assert.Equal(token, Cs2Config.Ensure(folder));
            Assert.Equal(Cs2Config.Text(token), File.ReadAllText(path));
            File.WriteAllText(path, Cs2Config.Text("short"));
            Assert.NotEqual("short", Cs2Config.Ensure(folder));
            Cs2Config.Remove(folder);
            Assert.False(File.Exists(path));
            Cs2Config.Remove(folder); // nothing there

            File.WriteAllText(path, "\"Another tool\" { \"uri\" \"http://127.0.0.1:3000\" }");
            Assert.Throws<IOException>(() => Cs2Config.Ensure(folder));
            Cs2Config.Remove(folder);
            Assert.Contains("Another tool", File.ReadAllText(path));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Cs2sFolderComesFromSteamsOwnFiles()
    {
        var steam = Directory.CreateTempSubdirectory("kos-steam-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
            void Manifest(string dir) => File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_730.acf"), $"\"AppState\" {{ \"appid\" \"730\" \"name\" \"Counter-Strike 2\" \"StateFlags\" \"4\" \"installdir\" \"{dir}\" }}");
            Manifest("CS");
            Assert.Null(Cs2Config.Folder(steam));
            var cfg = Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common", "CS", "game", "csgo", "cfg")).FullName;
            Assert.Equal(cfg, Cs2Config.Folder(steam));
            Manifest(@"x\\..\\CS"); // a name, never a path
            Assert.Null(Cs2Config.Folder(steam));
            Assert.Null(Cs2Config.Folder(null));
        }
        finally { Directory.Delete(steam, true); }
    }

    // ---------- the host ----------

    static int FreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    static bool Listens(int port)
    {
        try { using var l = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true }; l.Start(); return false; }
        catch (SocketException) { return true; }
    }

    [Fact]
    public async Task NothingListensUnlessItIsOnTheReplayRecordsAndTheGameIsOpen()
    {
        var port = FreePort();
        var settings = new ReplaySettings();
        var (recording, open, looked) = (false, false, 0);
        var saved = new List<string>();
        var states = new List<AutoClipState>();
        var files = new List<bool>();
        var host = new AutoClipHost(() => settings, () => recording, l => { saved.Add(l); return true; }, n => { looked++; return open && n == "cs2"; },
            on => { files.Add(on); return on ? Token : null; }, s => states.Add(s.Cs2), port);
        var now = Environment.TickCount64;

        (recording, open) = (true, true);
        Assert.False(host.Step(now)); // off, with everything else there
        Assert.False(Listens(port));
        Assert.Equal((0, AutoClipState.Off), (looked, states[^1]));
        Assert.Equal([false], files);

        settings.AutoClips.Cs2.On = true;
        recording = false;
        Assert.False(host.Step(now));
        Assert.False(Listens(port));
        Assert.Equal((0, AutoClipState.WaitingForReplay), (looked, states[^1]));

        (recording, open) = (true, false);
        Assert.True(host.Step(now));
        Assert.False(Listens(port));
        Assert.Equal(AutoClipState.WaitingForGame, states[^1]);

        open = true;
        host.Step(now + 4_000);
        Assert.True(Listens(port));
        Assert.Equal(AutoClipState.WaitingForData, states[^1]);

        await Send(port, Http(port, Post(2)));
        await Send(port, Http(port, Post(3)));
        host.Step(now + 4_500);
        Assert.Equal(AutoClipState.Receiving, states[^1]);
        Assert.Empty(saved); // the play's end isn't there yet
        host.Step(Environment.TickCount64 + 16_000);
        using (UiLanguage.Use(false)) Assert.Equal(["CS2 3 kills"], saved);

        settings.AutoClips.Cs2.On = false;
        Assert.False(host.Step(now + 30_000));
        Assert.False(Listens(port));
        Assert.Equal((false, AutoClipState.Off), (files[^1], states[^1]));
        host.Dispose();
    }

    [Fact]
    public async Task AGameThatClosesRightAfterThePlayStillGetsItsClip()
    {
        var port = FreePort();
        var settings = new ReplaySettings();
        settings.AutoClips.Cs2.On = true;
        var open = true;
        var saved = new List<string>();
        using var host = new AutoClipHost(() => settings, () => true, l => { saved.Add(l); return true; }, _ => open, _ => Token, _ => { }, port);
        var now = Environment.TickCount64;
        host.Step(now);
        await Send(port, Http(port, Post(0)));
        await Send(port, Http(port, Post(0, phase: "gameover", ct: 13)));
        open = false;
        host.Step(now + 3_000);
        Assert.Single(saved);
        settings.AutoClips.Cs2.On = false;
        host.Step(now + 6_000);
    }

    [Fact]
    public void AProblemWithTheFileOrThePortIsSaid()
    {
        var settings = new ReplaySettings();
        settings.AutoClips.Cs2.On = true;
        AutoClipStatus? last = null;
        using (var host = new AutoClipHost(() => settings, () => true, _ => true, _ => true, _ => throw new IOException("no CS2 here"), s => last = s, FreePort()))
            host.Step(Environment.TickCount64);
        Assert.Equal((AutoClipState.Problem, "no CS2 here"), (last!.Cs2, last.Cs2Problem));

        using var taken = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
        taken.Start();
        var port = ((IPEndPoint)taken.LocalEndpoint).Port;
        using (var host = new AutoClipHost(() => settings, () => true, _ => true, _ => true, _ => Token, s => last = s, port))
            host.Step(Environment.TickCount64);
        Assert.Equal(AutoClipState.Problem, last.Cs2);
        Assert.Contains(port.ToString(), last.Cs2Problem);
    }

    // ---------- LoL's certificate ----------

    [Fact]
    public void AVersionOneRootLikeRiotsIsTrustedForItsOwnCertificatesOnly()
    {
        using var root = X509Certificate2.CreateFromPem(TestRoot);
        using var leaf = X509Certificate2.CreateFromPem(TestLeaf);
        using var riot = X509Certificate2.CreateFromPem(LolClient.RiotRoot);
        Assert.Equal((1, "CA8C9D325B4CDC464C6C94A585C85E91EC23D40BA5BF3AE2822B951A4A504EA3"), (riot.Version, riot.GetCertHashString(HashAlgorithmName.SHA256)));
        Assert.Equal(1, root.Version);
        Assert.True(LolClient.FromRoot(leaf, null, root));
        Assert.False(LolClient.FromRoot(leaf, null, riot));
        Assert.False(LolClient.FromRoot(null, null, riot));
    }

    /// <summary>LoL's side of the port: a TLS server whose certificate a root of the test's own signed. A null answer is a closed connection.</summary>
    sealed class FakeLol : IDisposable
    {
        readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        readonly X509Certificate2 _server;
        public volatile string? Player = "\"Riot Tuxedo#TXC1\"", Answer;
        public int Asked;
        public string Root { get; }
        public string Address => $"https://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public FakeLol()
        {
            using var rootKey = RSA.Create(2048);
            var ca = new CertificateRequest("CN=KOS test root", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            ca.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var root = ca.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(2));
            using var key = RSA.Create(2048);
            using var signed = new CertificateRequest("CN=rclient", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).Create(root, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1), [1, 2, 3]);
            using var with = signed.CopyWithPrivateKey(key);
            _server = new X509Certificate2(with.Export(X509ContentType.Pfx)); // Windows' TLS needs the key in a store
            Root = root.ExportCertificatePem();
            _listener.Start();
            _ = Task.Run(Serve);
        }

        public LolClient Client() => new(Address, Root);

        async Task Serve()
        {
            while (true)
                try
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    using var tls = new SslStream(client.GetStream());
                    await tls.AuthenticateAsServerAsync(_server);
                    var buffer = new byte[4096];
                    var n = await tls.ReadAsync(buffer);
                    if (n == 0) continue;
                    Interlocked.Increment(ref Asked);
                    if ((Encoding.ASCII.GetString(buffer, 0, n).Contains("activeplayername") ? Player : Answer) is not { } body) continue;
                    await tls.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}"));
                }
                catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException) { } // the client refused the certificate
                catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException) { return; }
        }

        public void Dispose() { _listener.Stop(); _server.Dispose(); }
    }

    [Fact]
    public void LolsAnswerIsReadOnlyFromAServerWithTheRootsCertificate()
    {
        using var lol = new FakeLol();
        using var other = new FakeLol();
        using (var good = lol.Client()) Assert.Equal("Riot Tuxedo#TXC1", good.Player());
        using (var bad = new LolClient(lol.Address, other.Root)) Assert.Null(bad.Player());
        lol.Answer = "\"" + new string('x', LolClient.MaxAnswer) + "\"";
        using (var huge = lol.Client()) Assert.Null(huge.Events());
    }

    /// <summary>A host for LoL only, with the fake game; the clock is the test's.</summary>
    static (AutoClipHost Host, List<string> Saved, Func<AutoClipState> State) Lol(FakeLol game, Func<bool> open)
    {
        var settings = new ReplaySettings();
        settings.AutoClips.Lol.On = true;
        var saved = new List<string>();
        var state = AutoClipState.Off;
        return (new AutoClipHost(() => settings, () => true, l => { saved.Add(l); return true; }, n => n == "League of Legends" && open(), _ => null, s => state = s.Lol, lol: game.Client), saved, () => state);
    }

    [Fact]
    public void LolIsAskedOnlyWhileItIsOpenAndItsPlayBecomesAClip()
    {
        using var _ = UiLanguage.Use(false);
        using var game = new FakeLol();
        var open = false;
        var (host, saved, state) = Lol(game, () => open);
        using (host)
        {
            host.Step(0);
            Assert.Equal((0, AutoClipState.WaitingForGame), (game.Asked, state()));
            open = true;
            host.Step(3_000); // open, no match yet
            Assert.Equal(AutoClipState.WaitingForData, state());
            game.Answer = Events();
            host.Step(4_000);
            Assert.Equal(AutoClipState.Receiving, state());
            game.Answer = Events(Multi(2, "Riot Tuxedo", 3), Multi(3, "Someone Else", 5));
            host.Step(5_000);
            Assert.Empty(saved);
            host.Step(20_000);
            Assert.Equal(["LoL 3 kills"], saved);
            open = false;
            host.Step(24_000);
            var asked = game.Asked;
            host.Step(28_000);
            Assert.Equal((asked, AutoClipState.WaitingForGame), (game.Asked, state()));
        }
    }

    [Fact]
    public void AWinWhoseGameClosesRightAwayIsStillSavedInLol()
    {
        using var _ = UiLanguage.Use(false);
        using var game = new FakeLol { Answer = Events() };
        var open = true;
        var (host, saved, _) = Lol(game, () => open);
        using (host)
        {
            host.Step(0);
            game.Answer = Events(End(2, "Win"));
            host.Step(1_000);
            open = false;
            host.Step(3_000);
            Assert.Equal(["LoL win"], saved);
        }
    }

    [Fact]
    public void AMissedAnswerIsNeitherTheEndOfTheMatchNorOfItsPlays()
    {
        using var _ = UiLanguage.Use(false);
        using var game = new FakeLol { Answer = Events(), Player = null };
        var (host, saved, state) = Lol(game, () => true);
        using (host)
        {
            host.Step(0); // who plays isn't told yet: asked again
            game.Player = "\"Riot Tuxedo#TXC1\"";
            host.Step(1_000);
            game.Answer = null; // slow answers in the middle of the match
            host.Step(2_000);
            host.Step(3_000);
            Assert.Equal(AutoClipState.Receiving, state());
            game.Answer = Events(Multi(2, "Riot Tuxedo", 4)); // made meanwhile
            host.Step(4_000);
            host.Step(19_000);
            Assert.Equal(["LoL 4 kills"], saved);
            game.Answer = null;
            for (var i = 20; i < 25; i++) host.Step(i * 1_000);
            Assert.Equal(AutoClipState.WaitingForData, state()); // five in a row: it ended
            game.Answer = Events(Multi(2, "Riot Tuxedo", 5)); // another match's own events: what was there before the first read is history
            host.Step(26_000);
            host.Step(60_000);
            Assert.Single(saved);
        }
    }

    // ---------- settings and state ----------

    /// <summary>Off until the user turns a game on (user decision, 2026-12-27; LoL also waits for KOS's registration with Riot before any public
    /// version): in a new configuration, one from before the feature, and one with parts missing, also with the replay recording and both games open.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("{ \"Replay\": { \"Enabled\": true, \"When\": \"Always\" } }")]
    [InlineData("{ \"Replay\": { \"Enabled\": true, \"AutoClips\": null } }")]
    [InlineData("{ \"Replay\": { \"Enabled\": true, \"AutoClips\": {} } }")]
    [InlineData("{ \"Replay\": { \"Enabled\": true, \"AutoClips\": { \"Cs2\": null, \"Lol\": null } } }")]
    [InlineData("{ \"Replay\": { \"Enabled\": true, \"AutoClips\": { \"Cs2\": { \"Kills\": 4 }, \"Lol\": { \"Win\": true } } } }")]
    public void NoGameHasAutomaticClipsUntilTheUserTurnsItOn(string saved)
    {
        var c = JsonSerializer.Deserialize(saved, GovernorJson.Default.GovernorConfig)!;
        ReplaySettings.Migrate(c);
        Assert.False(c.Replay.AutoClips.Cs2.On, "Counter-Strike 2 came turned on");
        Assert.False(c.Replay.AutoClips.Lol.On, "League of Legends came turned on");

        using var game = new FakeLol { Answer = Events() };
        var (port, looked, files) = (FreePort(), 0, new List<bool>());
        using var host = new AutoClipHost(() => c.Replay, () => true, _ => true, _ => { looked++; return true; }, on => { files.Add(on); return on ? Token : null; }, _ => { }, port, game.Client);
        Assert.False(host.Step(0));
        Assert.False(host.Step(10_000));
        Assert.False(Listens(port));
        Assert.Equal((0, 0), (looked, game.Asked));
        Assert.DoesNotContain(true, files); // CS2's file is never written
    }

    [Fact]
    public void AutomaticClipsAreOffByDefaultKeptInTheConfigurationAndChecked()
    {
        var c = new GovernorConfig();
        Assert.False(c.Replay.AutoClips.Cs2.On || c.Replay.AutoClips.Lol.On);
        Assert.Equal((3, true, true), (c.Replay.AutoClips.Cs2.Kills, c.Replay.AutoClips.Cs2.Win, c.Replay.AutoClips.Notice));
        c.Replay.AutoClips.Lol = new() { On = true, Kills = 5, Win = false };
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        Assert.Equal((true, 5, false), (back.Replay.AutoClips.Lol.On, back.Replay.AutoClips.Lol.Kills, back.Replay.AutoClips.Lol.Win));
        Assert.Empty(ReplaySettings.Problems(back));
        back.Replay.AutoClips.Lol.Kills = 0;
        Assert.Equal([Txt.AutoClipChoosePlay], ReplaySettings.Problems(back));
        back.Replay.AutoClips.Lol.Kills = 6;
        Assert.Equal([Txt.AutoClipKillsRange(2, 5)], ReplaySettings.Problems(back));
        back.Replay.AutoClips = null!;
        Assert.NotEmpty(ReplaySettings.Problems(back));
        ReplaySettings.Migrate(back);
        Assert.Empty(ReplaySettings.Problems(back));
        var a = back.Replay.AutoClips;
        Assert.Same(a.Cs2, a.For("CS2.exe"));
        Assert.Same(a.Lol, a.For("League of Legends"));
        Assert.Null(a.For("valorant.exe"));
    }

    [Fact]
    public void TheStateSaysWhatToDo()
    {
        var r = new ReplaySettings();
        string Say(AutoClipStatus? s, bool engine = true) => AutoClipStatus.Text(r, cs2: true, engine, s);
        Assert.Equal(Txt.Off, Say(null));
        r.AutoClips.Cs2.On = true;
        Assert.Equal(Txt.AutoClipNoEngine, Say(new() { Cs2 = AutoClipState.Receiving }, engine: false)); // an old file of an engine that is gone
        Assert.Equal(Txt.AutoClipReplayOff, Say(new() { Cs2 = AutoClipState.WaitingForReplay }));
        r.Enabled = true;
        Assert.Equal(Txt.AutoClipWaitsReplay, Say(new() { Cs2 = AutoClipState.WaitingForReplay }));
        Assert.Equal(Txt.AutoClipReceiving, Say(new() { Cs2 = AutoClipState.Receiving }));
        Assert.Equal(Txt.AutoClipNoDataCs2, Say(new() { Cs2 = AutoClipState.WaitingForData }));
        Assert.Equal("why", Say(new() { Cs2 = AutoClipState.Problem, Cs2Problem = "why" }));
        Assert.Null(AutoClipStatus.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    // Public parts only, made with OpenSSL for this test: a root in Riot's format (X.509 version 1, SHA-1, no extensions) and a certificate it signed. Valid to 2046.
    const string TestRoot = """
        -----BEGIN CERTIFICATE-----
        MIIC6TCCAdECFGFkaIIx6IN9u9il43lRj5zAWICzMA0GCSqGSIb3DQEBBQUAMDEx
        EjAQBgNVBAoMCUtPUyB0ZXN0czEbMBkGA1UEAwwSS09TIHRlc3QgYXV0aG9yaXR5
        MB4XDTI2MTIyNTA0MjU0NloXDTQ2MTIyMDA0MjU0NlowMTESMBAGA1UECgwJS09T
        IHRlc3RzMRswGQYDVQQDDBJLT1MgdGVzdCBhdXRob3JpdHkwggEiMA0GCSqGSIb3
        DQEBAQUAA4IBDwAwggEKAoIBAQC9f+Iz123Sr3171S1fDfnX8OLa3oLxTnnTW1jQ
        Zfyg2cXkEJP2v26mdPquEAVvqJx7i6iRKo4KcIwUDRTU0ucHctx0HsUQRbRWICS1
        PBhBPb3zMDd0MqQ8C/s89CuNXBCcNvzj5W7msWsJERgwO9uYME8YDJSNoxUUpy+5
        0wUGeYhAWTfPOi17o2V/IC/QWLE2RLUohjLP0Njs+xG4oxdnyELhvbvsZI8VzS36
        7vEEonexZbqnzKqNbwDKOcRx0UXHWCfI/xhfTzLW5egtfibevlz/rfOLbuTkqgTS
        wBX0NAR6XvJPzQMr8aoiRWUcCcpeM0f0/9VBgBIfWrqO6C7lAgMBAAEwDQYJKoZI
        hvcNAQEFBQADggEBAAqWWK+r5iYXkc4Fhnombch3w/1VjK678JRmIfOF3fGcgiAM
        IHY/A1IWsehI24jYHkYht7Tr2hHQH6FAhPNOVrm7B0fOViiYLk1xv8mraBBTkZqv
        CgaLbMYrYK4VrExa0CAuDwmJXVwuFWxIxrAzS9y2btF6bfHao+eItlhVs7QIZa7+
        1uUmwuVSBIdZ/mRdHBzL51pe7IcAc1IPAVtnBI61U4VgBa7wjVoK1aZpICksS9P4
        Rh9/BZM+Skw0a/Y5NZa0FiPr65dEp2BXci1iI6cnbeMCLWr+l1j6GbDToBiEecv4
        iPxc6v5QGr5lmI4uiyYw8BQk3egQGF1aRo/BFME=
        -----END CERTIFICATE-----
        """;
    const string TestLeaf = """
        -----BEGIN CERTIFICATE-----
        MIIDXjCCAkagAwIBAgIUEjhm3pl+C03w/D4gfHHKGCBShBAwDQYJKoZIhvcNAQEL
        BQAwMTESMBAGA1UECgwJS09TIHRlc3RzMRswGQYDVQQDDBJLT1MgdGVzdCBhdXRo
        b3JpdHkwHhcNMjYxMjI1MDQyNTQ3WhcNNDYxMjIwMDQyNTQ3WjAmMRIwEAYDVQQK
        DAlLT1MgdGVzdHMxEDAOBgNVBAMMB3JjbGllbnQwggEiMA0GCSqGSIb3DQEBAQUA
        A4IBDwAwggEKAoIBAQC3GGQGzw3q7/8UZ72fJXcJOXZpkbdv3jEFZ2wVHYvi9B4A
        taMTK9U9Ob4kysci5k0BtB2ZUr9TXdd6Re0wCMDnZu/od/oIY3qkKSdUncdAgcOW
        5SdQn9p7fac3K+JzZL3TLSSFSAoN725bF2YZ+yAva8ZE8cIUfdr1e3lDBEhOwpig
        iP4dtltSdZlUO/yCfZb43fnBI7drl0tlpZnpx0mFfJ6Q32mF2NuhLcYvrlT0F7gS
        OJMkpF2HwOGIjhUlRAwQySc+bGWX4zUxVxSdM/15kfc01j6STs0YzBdx27HQ/Pkx
        Cz4LfPwq8UcdieC3nVoGvHEnrIgmQMI09o+4CgUdAgMBAAGjeTB3MB0GA1UdDgQW
        BBTha/sSPW8iBo+JBBGzyRP5uaev/zBWBgNVHSMETzBNoTWkMzAxMRIwEAYDVQQK
        DAlLT1MgdGVzdHMxGzAZBgNVBAMMEktPUyB0ZXN0IGF1dGhvcml0eYIUYWRogjHo
        g3272KXjeVGPnMBYgLMwDQYJKoZIhvcNAQELBQADggEBAIej0y5O7zFYmrWsPP5x
        UShNb2MDuzJeRjScfCX3WjOJBOeIjrEJBgSFxGAchNswt4Tdf9u5sjtjdmQlLUR8
        K4yxdAVMxVPGiBjJIwiu9Ud6S7Poh2vVEUNR3b852s9lbdhd9W2K7/o+NpolMdYr
        iDxeKeWM4ZfbkFMhrWbYnCt32rteiQYW1bfKu2qjXvoxa15DTNh+zt21CouBrnrl
        QAqI8EPMK1XPrPODfqu1LUhpEHTBmsKxzjz5hqpkv5NloQ4VhgQHCJiU40+5TZA4
        VnCrArRbc+KxsiK6/ZTdYvMz6UYOM/7jVCJqMvK3QqXVQb2fo1uMVOyuQKPZqFyS
        868=
        -----END CERTIFICATE-----
        """;
}
