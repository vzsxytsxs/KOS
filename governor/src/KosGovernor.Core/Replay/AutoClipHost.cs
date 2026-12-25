using System.Diagnostics;
using System.Net.Sockets;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>
/// Automatic clips in the engine: while the replay records and a game with its switch on is open, it takes that game's own reports (CS2
/// posts them, LoL is asked once a second) and has the replay save the plays the user chose. One thread, made the first time a switch is on;
/// it sleeps while the replay doesn't record, with no port open and no process looked for.
/// </summary>
internal sealed class AutoClipHost : IDisposable
{
    const int LolMisses = 5; // answers missed in a row that end a match: one slow answer in the middle of it doesn't
    const int GameCheckMs = 3_000, RetryMs = 60_000, FreshMs = 45_000; // CS2 posts at least every 20 s (its file's heartbeat)

    readonly Func<ReplaySettings> _settings;
    readonly Func<bool> _recording;
    readonly Func<string, bool> _save;
    readonly Func<string, bool> _open;
    readonly Func<bool, string?> _cs2File;
    readonly Func<LolClient> _newLol;
    readonly Action<AutoClipStatus> _publish;
    readonly int _port;
    readonly AutoResetEvent _wake = new(false);
    readonly object _lock = new(); // CS2's posts come on the listener's thread
    readonly ClipPlanner _cs2Plan = new(), _lolPlan = new();
    readonly ClipBudget _budget = new();
    Thread? _thread;
    volatile bool _stopped;
    (bool Cs2, bool Lol, bool Recording)? _seen;

    // The thread's own
    Cs2Listener? _listener;
    Cs2Events _cs2 = new();
    LolClient? _lolClient;
    LolEvents _lol = new();
    string? _player, _token, _problem, _published, _fileFailed;
    bool? _fileOn; // null: not done yet, or it failed
    long _fileAt = long.MinValue / 2;
    bool _cs2Open, _lolOpen, _lolMatch;
    int _lolMissed;
    long _gamesAt = long.MinValue / 2, _cs2At = long.MinValue / 2;

    /// <param name="save">Saves a clip with that label; false: not now (another one is being written), asked again.</param>
    public AutoClipHost(Func<ReplaySettings> settings, Func<bool> recording, Func<string, bool> save, Func<string, bool>? open = null,
        Func<bool, string?>? cs2File = null, Action<AutoClipStatus>? publish = null, int port = Cs2Config.Port, Func<LolClient>? lol = null)
    {
        (_settings, _recording, _save, _port) = (settings, recording, save, port);
        _open = open ?? Open;
        _cs2File = cs2File ?? Cs2Config.Apply;
        _newLol = lol ?? (() => new LolClient());
        _publish = publish ?? AutoClipStatus.Publish;
    }

    /// <summary>Follows the settings and the replay (the engine's tick, or right after a change); never waits.</summary>
    public void Sync()
    {
        var s = _settings().AutoClips;
        var now = (s.Cs2.On, s.Lol.On, _recording());
        if (_seen == now) return;
        var first = _seen is null;
        _seen = now;
        if (first && !s.Cs2.On && !s.Lol.On && !File.Exists(AutoClipStatus.FilePath)) return; // never turned on: nothing to clean either
        if (_thread is null) (_thread = new Thread(Loop) { IsBackground = true, Name = "KOS automatic clips" }).Start();
        else _wake.Set();
    }

    void Loop()
    {
        while (!_stopped)
        {
            try { _wake.WaitOne(Step(Environment.TickCount64) ? 1000 : _fileOn is null ? RetryMs : Timeout.Infinite); }
            catch (Exception ex)
            {
                Log.Error("Automatic clips failed (tried again in a minute)", ex);
                Close(); // no port stays open behind a failure
                _wake.WaitOne(RetryMs);
            }
        }
        Close();
    }

    /// <summary>One round; true while there is something to look at again in a second.</summary>
    internal bool Step(long now)
    {
        var s = _settings();
        var (cs2, lol) = (s.AutoClips.Cs2, s.AutoClips.Lol);
        var active = (cs2.On || lol.On) && _recording();
        if (cs2.On != _fileOn && (_fileOn is not null || now - _fileAt >= RetryMs)) ApplyFile(cs2.On, now);
        if (!active) Close();
        else
        {
            if (now - _gamesAt >= GameCheckMs)
            {
                _gamesAt = now;
                var open = cs2.On && _open("cs2");
                if (open != _cs2Open && cs2.On) ApplyFile(true, now); // an update or a verification of the game may have taken it
                _cs2Open = open;
                _lolOpen = lol.On && _open("League of Legends");
            }
            Listen(cs2.On && _cs2Open);
            Ask(lol.On && _lolOpen, lol, s.Seconds, now);
            Due(_cs2Plan, "CS2", now);
            Due(_lolPlan, "LoL", now);
        }
        Publish(cs2, lol, active, now);
        return active;
    }

    void ApplyFile(bool on, long now)
    {
        _fileAt = now;
        try
        {
            var token = _cs2File(on);
            if (token != _token) StopListening(); // it answers to the new password
            (_token, _problem, _fileOn, _fileFailed) = (token, null, on, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            if (_fileFailed != ex.Message) Log.Warn($"Automatic clips: CS2's configuration file couldn't be {(on ? "written" : "removed")} (tried again every minute): {ex.Message}");
            (_token, _problem, _fileOn, _fileFailed) = (null, on ? ex.Message : null, null, ex.Message);
        }
    }

    void Listen(bool wanted)
    {
        if (!wanted || _token is null) { StopListening(); return; }
        if (_listener is not null) return;
        try
        {
            lock (_lock) _cs2 = new();
            _listener = new Cs2Listener(_token, Cs2Post, _port);
            _problem = null;
            Log.Info($"Automatic clips: listening for CS2 on 127.0.0.1:{_port}.");
        }
        catch (SocketException ex)
        {
            var why = Txt.AutoClipPortTaken(_port, ex.Message);
            if (_problem != why) Log.Warn("Automatic clips: " + why);
            _problem = why; // tried again in a second
        }
    }

    void Cs2Post(System.Text.Json.JsonElement post)
    {
        var s = _settings();
        var now = Environment.TickCount64;
        lock (_lock)
        {
            _cs2At = now;
            var (newMatch, play) = _cs2.Read(post, s.AutoClips.Cs2);
            if (newMatch) _cs2Plan.NewMatch();
            if (play is { } p) _cs2Plan.Add(p, now, s.Seconds);
        }
    }

    void Ask(bool wanted, AutoClipGame lol, int seconds, long now)
    {
        if (!wanted) { StopAsking(); return; }
        _lolClient ??= _newLol();
        if (_lolClient.Events() is not { } events) // no match, or it ended
        {
            if (_lolMatch && ++_lolMissed >= LolMisses) EndLolMatch();
            return;
        }
        (_lolMatch, _lolMissed) = (true, 0);
        using (events)
        {
            _player ??= _lolClient.Player(); // not told yet, or watching a match: asked again
            if (_lol.Read(events.RootElement, _player, lol) is { } play) lock (_lock) _lolPlan.Add(play, now, seconds);
        }
    }

    void EndLolMatch()
    {
        (_lolMatch, _lolMissed, _player, _lol) = (false, 0, null, new());
        lock (_lock) { _lolPlan.Hurry(); _lolPlan.NewMatch(); }
    }

    void Due(ClipPlanner plan, string game, long now)
    {
        Play? play;
        lock (_lock) play = plan.Take(now);
        if (play is not { } p) return;
        var label = AutoClipName.Label(game, p);
        if (!_budget.Take(now)) { Log.Warn($"Automatic clips: {label} wasn't saved: {ClipBudget.MaxPerHour} in the last hour already."); return; }
        for (var tries = 0; !_save(label) && !_stopped && _recording(); tries++)
        {
            if (tries == 20) { Log.Warn($"Automatic clips: {label} wasn't saved, the replay is busy."); return; }
            Thread.Sleep(500);
        }
    }

    void Publish(AutoClipGame cs2, AutoClipGame lol, bool active, long now)
    {
        bool fresh;
        lock (_lock) fresh = now - _cs2At < FreshMs;
        static AutoClipState State(bool on, bool active, bool problem, bool open, bool data) =>
            !on ? AutoClipState.Off : problem ? AutoClipState.Problem : !active ? AutoClipState.WaitingForReplay : !open ? AutoClipState.WaitingForGame : data ? AutoClipState.Receiving : AutoClipState.WaitingForData;
        var status = new AutoClipStatus
        {
            Cs2 = State(cs2.On, active, _problem is not null, _cs2Open, fresh), Lol = State(lol.On, active, false, _lolOpen, _player is not null),
            Cs2Problem = cs2.On ? _problem : null,
        };
        var key = $"{status.Cs2} {status.Lol} {status.Cs2Problem}";
        if (key == _published) return; // written only when it changes
        _published = key;
        try { _publish(status); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Warn($"Automatic clips: the state couldn't be written: {ex.Message}"); }
    }

    static bool Open(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    void StopListening()
    {
        if (_listener is null) return;
        _listener.Dispose();
        _listener = null;
        lock (_lock) { _cs2At = long.MinValue / 2; _cs2Plan.Hurry(); } // the game closed: what it had is saved while the replay still records
    }

    void StopAsking()
    {
        if (_lolClient is null) return;
        _lolClient.Dispose();
        _lolClient = null;
        EndLolMatch();
    }

    void Close()
    {
        StopListening();
        StopAsking();
        lock (_lock) { _cs2Plan.Forget(); _lolPlan.Forget(); } // nothing records any more
        (_cs2Open, _lolOpen, _gamesAt) = (false, false, long.MinValue / 2);
    }

    public void Dispose()
    {
        _stopped = true;
        _wake.Set();
        _thread?.Join(3000);
    }
}
