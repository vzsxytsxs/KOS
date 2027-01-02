using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using KosToolbox.Core.Text;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// The engine side of couch mode (governor/README.md, Couch mode). While it is on (<see cref="CouchSettings"/>, off by default),
/// KosCouch.exe (beside the engine) runs hidden as the logged-in user without administrator rights, in a job that ends it with the
/// engine, talking over two named pipes made like KOS Replay's (only that user may open them, checked to be that process). One thread
/// of its own does everything here: it reads the controllers (XInput's, and PlayStation ones by HID: <see cref="PadSet"/>) for the logo
/// button and, only while the app's window is in front, hands it the buttons; it sends the app what it shows (games, the game open
/// now, sound, gamemode) and does what the app asks, a closed list checked again here (<see cref="CouchVerb"/>). The logo button held
/// over a game opens the engine's quick panel as the overlay (<see cref="QuickPanelHost.OpenByPad"/>), and while that is open the
/// buttons are the panel's. A switch of where the picture is shown and its 15 s return are <see cref="CouchDisplay"/>'s; the seconds
/// left are told to the app from here. Off: no process, no pipe, no controller read; the thread looks at the switch every two seconds.
/// On only with a controller connected (<see cref="CouchPresence"/>): the controllers are looked at every two seconds with no app, and
/// the app runs from when one is connected until ten minutes after none is and couch mode isn't open.
/// </summary>
internal sealed class CouchHost : IDisposable
{
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosCouch.exe");
    const string WindowClass = "KosCouch", ShortcutName = "KOS Couch.lnk", Who = "Couch mode";
    /// <summary>Between two looks at the switch and at the controller slots that were empty (reading an empty slot is the slow one).</summary>
    const int SettingsMs = 2000, FrontMs = 16, HiddenMs = 33, BusyMs = 250;
    /// <summary>Between two looks at the clock while a switch of screens waits for its answer: the app shows the seconds left.</summary>
    const int CountMs = 100;
    /// <summary>How long after the logo button opened the couch Windows' Game Bar, opened by the same press, is looked for.</summary>
    const int GameBarMs = 4000, KillMs = 5000;
    /// <summary>Lines of the app that may wait for the couch thread; the app sends one for a button pressed, so more than this is no hand's doing.</summary>
    internal const int MaxWaiting = 64;
    static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(2);

    sealed class App
    {
        public required SafeFileHandle Job;
        public required NamedPipeServerStream Input, Output;
        public required int Pid;
        public volatile bool Ready, Ended;
    }

    readonly Engine _engine;
    readonly QuickPanelHost _panel;
    readonly EnginePhoneHost _phone;
    readonly XInputPads _xinput = new();
    readonly PlayStationPads _playStation = new();
    readonly PadSet _pads;
    readonly AutoResetEvent _wake = new(false);
    readonly ConcurrentQueue<(App App, string Line)> _lines = new();
    readonly Thread _thread;
    readonly List<DateTime> _starts = [];
    readonly List<PadKey> _keys = [];
    readonly Dictionary<string, string> _sent = new(StringComparer.Ordinal);
    readonly HashSet<string> _outputs = new(StringComparer.Ordinal);
    readonly GameWatch _watch = new();
    readonly GameClose _close = new();
    readonly CouchPace _pace = new();
    readonly CouchPresence _presence = new();
    readonly CouchDisplay _display;
    readonly CaptureListing _listing;
    volatile bool _stop;
    volatile Func<string> _state = () => Txt.Off; // read when shown: it follows the language
    CouchSettings? _settings;
    bool? _shortcut;
    string? _gaveUp;
    App? _app;
    IntPtr _window;
    long _settingsAt, _rescanAt, _secondAt, _byButtonAt = -1, _killedAt = -1;
    bool _inCouch, _gameBarNoted, _refusedLogged, _noGuideLogged;
    // The game open now, as the last look found it; what closing acts on.
    RunningGame? _running;
    string? _closing;
    /// <summary>The running game was in exclusive full screen when it was last seen in front (never seen in front: it never was).</summary>
    bool _exclusive;
    int _exclusivePid;
    IntPtr _frontChecked;
    bool _frontIsGameBar;
    // The game list as last built, and what it was built from.
    List<CouchGame> _games = [];
    /// <summary>The captures the app was last sent: what it may ask to open. Null: it never asked for the list.</summary>
    List<CouchCapture>? _captures;
    /// <summary>The game whose page the app last opened, and the sessions it was sent: what game-set and game-captures are about.</summary>
    (LibraryGame Game, List<GameSessionSummary> Sessions)? _sheet;
    /// <summary>The light bar option (phase 26d), and what each PlayStation controller was last sent (a colour,
    /// <see cref="CouchLight.Own"/> or <see cref="CouchLight.Untouched"/>).</summary>
    CouchLight _light = CouchLight.From(null, null);
    readonly int[] _lightSent = [CouchLight.Untouched, CouchLight.Untouched, CouchLight.Untouched, CouchLight.Untouched];
    long _lightReadAt, _lightAgainAt = long.MaxValue;
    bool _lightGamemode;
    const int LightAgainMs = 3000;
    /// <summary>The controller test, while the app has it open.</summary>
    CouchPadTest? _padTest;
    /// <summary>What the main screen can't do (HDR, digital vibrance), asked once for each start of the app.</summary>
    SheetGrey? _screenGrey;
    /// <summary>The captures last asked for were one game's: the list is sent again whatever it holds.</summary>
    bool _capturesOfGame;
    IReadOnlyList<LibraryGame>? _libraryUsed;
    GovernorConfig? _configUsed;
    DateTime _historyUsed;
    Dictionary<string, LibraryGame> _programs = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="panel">The quick panel: the overlay the logo button's hold opens over a game.</param>
    /// <param name="notice">The engine's notices: what the capture button did over a game, and what TV mode couldn't put back after
    /// the couch closed.</param>
    public CouchHost(Engine engine, QuickPanelHost panel, Action<string, string, bool>? notice = null) : this(engine, panel, new CouchDisplay(), notice) { }

    /// <param name="display">The screens this couch switches. The tests give one over screens of their own: there is no other way
    /// in, so nothing they do here reaches a real screen.</param>
    internal CouchHost(Engine engine, QuickPanelHost panel, CouchDisplay display, Action<string, string, bool>? notice = null)
    {
        (_engine, _panel, _display, _notice) = (engine, panel, display, notice ?? ((_, _, _) => { }));
        _listing = new CaptureListing(() => _wake.Set());
        _pads = new PadSet(_playStation, _xinput);
        _phone = new EnginePhoneHost(engine, () => { }, () => engine.Config.Screenshots ?? new());
        _display.Sound ??= new PhoneSound(_phone);
        _thread = new Thread(Loop) { IsBackground = true, Name = "KOS Couch" };
    }

    /// <summary>TV mode's sound outputs: the engine's own audio, as the phone API and the couch's Output line change it.</summary>
    sealed class PhoneSound(EnginePhoneHost phone) : ICouchSound
    {
        public string? Default() => phone.Audio()?.Outputs?.FirstOrDefault(o => o.Default)?.Id;
        public string? Set(string id) => phone.SetOutput(id);
    }

    readonly Action<string, string, bool> _notice;
    /// <summary>Lines for the app made off the couch thread (the capture button's result): sent at the next round.</summary>
    readonly ConcurrentQueue<string> _toApp = new();
    readonly SteamDownloads _steam = new();
    long _steamAt;
    /// <summary>1 while a look at Steam's files, or the capture button's action, runs on a pool thread: the next waits for it.</summary>
    int _steamLooking, _capturing;
    bool _batterySaid;
    /// <summary>The screens of the last tv-screens line, by key, and the outputs of the last outputs line, in order: what a tv-setup's
    /// places point at.</summary>
    List<string> _tvScreens = [];
    List<string> _outputOrder = [];
    /// <summary>The game being watched for a crash: a handle to its first process (kept so its exit code can be read once it ends).</summary>
    SafeProcessHandle? _gameHandle;
    int _gamePid;
    string _gameExe = "", _gameName = "";
    DateTime _gameSince;
    /// <summary>A game that ended without an exception code: WER's folder may still come within <see cref="CrashLookMs"/>.</summary>
    (string Exe, string Name, DateTime Since, long Until)? _crashLook;
    long _crashLookAt;
    /// <summary>The first process of the game couch mode last asked to close: its end is not a crash.</summary>
    int _closedPid;
    const int CrashLookMs = 10_000, SteamMs = 30_000;

    /// <summary>The status window's line.</summary>
    public string State => _state();
    /// <summary>KosCouch.exe's process; 0 while it doesn't run.</summary>
    public int Pid => _app?.Pid ?? 0;

    /// <summary>The couch is open: set when the app is told to show itself. The tests, with no app to tell, say so themselves.</summary>
    internal bool InCouch { get => _inCouch; set => _inCouch = value; }

    public void Start()
    {
        CouchTyping.Shared.Arrived = () => _wake.Set();
        _thread.Start();
    }

    /// <summary>Something the app shows may have changed (gamemode, the configuration): looked at now rather than at the next second.</summary>
    public void Poke()
    {
        Interlocked.Exchange(ref _secondAt, 0);
        _wake.Set();
    }

    void Loop()
    {
        using var own = TaskMeter.Own(EngineTask.Couch);
        _display.RecoverAtStart(); // a switch of screens nobody answered before the engine closed
        while (!_stop)
        {
            var wait = SettingsMs;
            try { wait = Step(Environment.TickCount64); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error("Couch mode: a step failed", ex); }
            _wake.WaitOne(wait);
        }
        End();
    }

    /// <summary>The engine is stopping: the app is closed and, however that went, a switch of screens nobody answered is undone now
    /// (nobody is left to count it back; without this it would wait for the engine's next start).</summary>
    internal void End()
    {
        try { StopApp(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error("Couch mode: stopping KosCouch.exe failed", ex); }
        _display.Back();
    }

    /// <summary>One round; returns how long to wait for the next (a line from the app or <see cref="Poke"/> cuts the wait short).</summary>
    int Step(long now)
    {
        if (now >= _settingsAt)
        {
            _settingsAt = now + SettingsMs;
            var read = CouchSettings.Read();
            if (read != _settings)
            {
                if (_settings is null || read.HoldMs != _settings.HoldMs || read.Combo != _settings.Combo || read.Capture != _settings.Capture)
                    _pads.Configure(read.HoldMs, read.Combo, read.Capture);
                if (_settings is not null) Log.Info($"Couch mode: {(read.PadOnly ? "on only with a controller connected" : read.Enabled ? "on" : "off")} (hold {read.HoldMs} ms, combination {read.Combo}, capture button {(read.Capture ? "on" : "off")}).");
                if (_settings is not null && read.TvAtStart != _settings.TvAtStart) _sent.Remove("tv"); // told again with the facts
                if (read.PadOnly != _settings?.PadOnly) _presence.Reset();
                _settings = read;
            }
            SyncShortcut(read.Enabled);
        }
        if (_settings is not { Enabled: true })
        {
            if (_app is not null) { StopApp(); Log.Info("Couch mode: turned off, KosCouch.exe closed."); }
            _playStation.Close();
            _gaveUp = null;
            _starts.Clear();
            _state = () => Txt.Off;
            return SettingsMs;
        }
        var padOnly = _settings.PadOnly;
        // Only with a controller connected, and closed: it stays closed until one is, or until the Start menu shortcut asks.
        if (padOnly) ClearEnded(); // one that ended by itself is started again only while it is still wanted
        if (padOnly && _app is null && !_presence.Starts(now, Watch(now), Asked(now)))
        {
            if (_gaveUp is null) _state = () => Txt.CouchWaitingController;
            return SettingsMs;
        }
        if (!EnsureApp()) return SettingsMs;

        while (_lines.TryDequeue(out var item))
            if (item.App == _app) Handle(item.Line, now);
        foreach (var verb in _pace.Due(now)) Do(verb, now);
        while (_toApp.TryDequeue(out var result)) Send(result);
        // at most a queue's worth a round: a phone that never stops sending can't keep this thread from the controllers
        for (var i = 0; i < CouchTyping.MaxWaiting && CouchTyping.Shared.Take(out var typed); i++) Send(CouchLines.Typed(typed.Text, typed.Enter));
        // Steam's downloads, from its own files: a notice for each that finished. Off this thread, one look at a time: a look over
        // many libraries (which any program of the user can list) never holds up the couch, nor the count that puts the screens back.
        if (now >= _steamAt && Interlocked.CompareExchange(ref _steamLooking, 1, 0) == 0)
        {
            _steamAt = now + SteamMs;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    foreach (var app in _steam.Look(SteamLibrary.SteamPath()))
                    {
                        Log.Info($"Couch mode: Steam finished downloading {app.Name}.");
                        _toApp.Enqueue(CouchNotices.Line(CouchNoticeKind.Download, app.Name));
                        _wake.Set();
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error("Couch mode: looking at Steam's downloads failed", ex); }
                finally { Volatile.Write(ref _steamLooking, 0); }
            });
        }
        if (_listing.Take(_app) is { } listed) // one read for an app that is gone never comes out of there
        {
            _captures = listed;
            SendChanged([CouchCaptures.Lines(listed)]);
        }
        // After the app's lines: an answer that came in time counts. Before anything that depends on the window: the screens go back
        // when the time ends whether the couch is in front, behind a game or hidden.
        var waited = _display.Pending;
        if (_display.Tell(now) is { } told) Send(told);
        if (waited && !_display.Pending) ScreensChanged(); // nobody answered: they went back
        if (_app is not { Ended: false, Ready: true })
        {
            if (padOnly) Watch(now); // the logo button tapped while the app starts is kept for when it is ready
            return _display.Pending ? CountMs : padOnly ? HiddenMs : BusyMs;
        }

        var window = Window();
        var shown = window != IntPtr.Zero && IsWindowVisible(window);
        var front = GetForegroundWindow();
        var inFront = shown && front == window;
        // The Game Bar opened by the same logo press sits over the couch and has the keyboard: the couch still takes the controller
        // then, so its notice about the Game Bar can be answered.
        var forward = inFront || shown && GameBarInFront(front);
        _playStation.Shown = shown;
        var overlay = _panel.PadOpen; // the quick panel, opened by the hold: the controller is its own until it closes
        var pads = PollPads(now, forward, overlay);
        Lights(now);
        PadTested(forward, now);
        // Only with a controller connected: closed once none was connected, with couch mode not open, for the time it is kept.
        if (padOnly && !_presence.Stays(now, pads, _inCouch))
        {
            StopApp();
            _starts.Clear(); // closed on purpose: the count of starts toward giving up begins afresh
            Log.Info(_presence.Waited
                ? $"Couch mode: no controller for {CouchPresence.LingerMs / 60_000} minutes, KosCouch.exe closed."
                : "Couch mode: on only with a controller connected and none is, KosCouch.exe closed.");
            return SettingsMs;
        }
        if (now >= Interlocked.Read(ref _secondAt))
        {
            Interlocked.Exchange(ref _secondAt, now + 1000);
            Second(now, shown, forward, front);
        }
        var wait = pads ? forward || overlay ? FrontMs : HiddenMs : forward || _watch.Id is not null || _closing is not null ? BusyMs : SettingsMs;
        wait = Math.Min(wait, _pace.WaitMs(now) ?? wait); // a request that waits for its turn is done when it comes
        return _display.Pending ? Math.Min(wait, CountMs) : wait;
    }

    // ---------- the app's process ----------
    void ClearEnded()
    {
        if (_app is not { Ended: true } gone) return;
        Log.Warn("Couch mode: KosCouch.exe ended.");
        Abandon(gone);
        Forget();
    }

    bool EnsureApp()
    {
        ClearEnded();
        if (_app is not null) return true;
        if (_gaveUp is { } why) { _state = () => why; return false; }
        var exe = ExePath;
        if (!File.Exists(exe)) return GiveUp(Txt.CouchExeMissing);
        // The engine is elevated: only a file SYSTEM or Administrators own (KOS\engine in Program Files).
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) return GiveUp(owner);
        if (UserLaunch.ShellSession() is null) { _state = () => Txt.CouchWaitingDesktop; return false; } // no Explorer yet: no user to run it as
        if (!StartHost.MayStart(_starts, DateTime.UtcNow)) return GiveUp(Txt.CouchKeptClosing);
        _starts.Add(DateTime.UtcNow);
        _state = () => Txt.CouchStarting;
        try
        {
            _app = StartApp(exe);
            _state = !XInputPads.Available ? () => Txt.CouchNoControllers : () => Txt.On;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Couch mode: KosCouch.exe couldn't start", ex);
            var error = ex.Message;
            _state = () => Txt.CouchCouldntStart(error);
            return false;
        }
    }

    bool GiveUp(string why)
    {
        _gaveUp = why;
        _state = () => why;
        Log.Warn($"Couch mode: {why}");
        return false;
    }

    App StartApp(string exe)
    {
        var name = "KOS-couch-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var input = PhoneTerminalProcess.Pipe(name + "-in", PipeDirection.Out, user);
        var output = PhoneTerminalProcess.Pipe(name + "-out", PipeDirection.In, user);
        try
        {
            var (job, pid) = PhoneTerminalProcess.StartInJob(exe, $"\"{exe}\" --pipe-in {name}-in --pipe-out {name}-out", Path.GetDirectoryName(exe)!, "KOS Couch");
            try
            {
                PhoneTerminalProcess.Accept(input, pid);
                PhoneTerminalProcess.Accept(output, pid);
            }
            catch { job.Dispose(); throw; }
            var app = new App { Job = job, Input = input, Output = output, Pid = pid };
            new Thread(() => { using (TaskMeter.Own(EngineTask.Couch)) Read(app); }) { IsBackground = true, Name = "KOS Couch lines" }.Start();
            Log.Info($"Couch mode: KosCouch.exe started hidden (pid {pid}).");
            return app;
        }
        catch
        {
            input.Dispose();
            output.Dispose();
            throw;
        }
    }

    /// <summary>The app's lines, queued for the couch thread; a line past the limit, more lines waiting than <see cref="MaxWaiting"/>, or
    /// the pipe's end, ends that app (a line dropped instead could be the one that says the couch was left).</summary>
    void Read(App app)
    {
        try
        {
            if (!ReplayHost.ReadLines(app.Output, line =>
                {
                    if (_lines.Count >= MaxWaiting) throw new InvalidDataException();
                    _lines.Enqueue((app, line));
                    _wake.Set();
                }))
                Log.Warn($"Couch mode: a line from KosCouch.exe ran past {ReplayHost.MaxLine} bytes; ended.");
        }
        catch (InvalidDataException) { Log.Warn($"Couch mode: KosCouch.exe sent lines faster than they are taken ({MaxWaiting} waiting); ended."); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { } // the pipe closed
        app.Ended = true;
        _wake.Set();
    }

    /// <summary>Ends an app: its job closed (which ends the process) and the engine's ends of both pipes closed.</summary>
    static void Abandon(App app)
    {
        app.Ended = true;
        app.Job.Dispose(); // KILL_ON_JOB_CLOSE
        try { app.Input.Dispose(); } catch (IOException) { } // the pipe broke already
        try { app.Output.Dispose(); } catch (IOException) { } // the pipe broke already
    }

    void StopApp()
    {
        if (_app is not { } app) return;
        if (!app.Ended) Send("quit");
        Abandon(app);
        Forget();
    }

    /// <summary>Nothing of the app that is gone carries over to the next one.</summary>
    internal void Forget()
    {
        _app = null;
        _window = IntPtr.Zero;
        _sent.Clear();
        _outputs.Clear();
        _inCouch = false;
        CouchTyping.Shared.Set(false);
        _watch.Forget();
        _close.Reset();
        _pace.Reset();
        (_closing, _killedAt, _byButtonAt) = (null, -1, -1);
        _captures = null;
        (_sheet, _screenGrey, _capturesOfGame) = (null, null, false);
        EndPadTest(tell: false);
        _pads.Release();
        _display.Back(); // nobody is left to answer a switch of screens: as they were, now
        TvLeft(); // nor to be in TV mode
        _gameHandle?.Dispose();
        (_gameHandle, _gamePid, _crashLook) = (null, 0, null);
    }

    /// <summary>TV mode ends with the couch: what it changed goes back, and what didn't is said by the engine's notice (the app is
    /// gone or hiding).</summary>
    void TvLeft()
    {
        if (_display.TvOff() is { Count: > 0 } missed) _notice(Txt.CouchTvTitle, Txt.CouchTvMissed(Missed(missed)), true);
    }

    static string Missed(IReadOnlyList<string> what) => string.Join(", ", what.Select(w => w switch { "screen" => Txt.CouchTvScreen, "sound" => Txt.CouchTvSound, _ => "HDR" }));

    /// <summary>
    /// Writes lines to the app (one write, however many lines). An app that doesn't take them within <see cref="SendTimeout"/> stopped
    /// reading: it is ended rather than waited on, and started again at the next round.
    /// </summary>
    bool Send(string lines)
    {
        if (_app is not { Ended: false } app) return false;
        var bytes = Encoding.UTF8.GetBytes(lines + "\n");
        try
        {
            var write = app.Input.WriteAsync(bytes).AsTask(); // overlapped: no thread waits in the pipe
            if (write.Wait(SendTimeout)) return true;
            _ = write.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); // it fails once the pipe closes: observed here
            Log.Warn($"Couch mode: KosCouch.exe didn't take a line within {SendTimeout.TotalSeconds:0} s; ended.");
        }
        catch (Exception ex) when (ex is AggregateException or IOException or ObjectDisposedException or InvalidOperationException) { } // the pipe closed
        Abandon(app);
        return false;
    }

    /// <summary>Only the lines that changed since they were last sent (the app keeps what it was told while hidden).</summary>
    void SendChanged(IEnumerable<string> lines, string? then = null)
    {
        var send = new List<string>();
        foreach (var line in lines)
        {
            var end = line.AsSpan().IndexOfAny('\t', '\n'); // the game list is one block of lines: its kind is its first line
            var kind = end < 0 ? line : line[..end];
            if (_sent.TryGetValue(kind, out var last) && last == line) continue;
            _sent[kind] = line;
            send.Add(line);
        }
        if (then is not null) send.Add(then);
        if (send.Count > 0) Send(string.Join('\n', send));
    }

    /// <summary>The Start menu shortcut follows the switch. KosCouch.exe makes and removes it, as the user: the engine may run as another account.</summary>
    void SyncShortcut(bool enabled)
    {
        if (_shortcut == enabled) return;
        var was = _shortcut;
        _shortcut = enabled;
        var exe = ExePath;
        if (!File.Exists(exe) || KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is not null) return;
        var there = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName));
        if (enabled ? there : was != true && !there) return;
        try { UserLaunch.StartUnelevated(exe, enabled ? "--register" : "--unregister"); }
        catch (InvalidOperationException ex) { Log.Warn($"Couch mode: its Start menu shortcut wasn't {(enabled ? "made" : "removed")}: {ex.Message}"); _shortcut = was; } // no Explorer yet: tried again
    }

    // ---------- the controllers ----------
    /// <summary>The controllers read with no app to hand a button to (only with a controller connected: the app closed, or still
    /// starting); true when one is connected. Nothing is handed on. A tap of the logo button is kept for the app
    /// (<see cref="CouchPresence"/>); a hold is dropped (closed, the looks are two seconds apart: too far to tell one).</summary>
    bool Watch(long now)
    {
        var rescan = now >= _rescanAt;
        if (rescan) _rescanAt = now + SettingsMs;
        _keys.Clear();
        var was = _pads.InUse;
        if (_pads.Poll(now, rescan, forward: false, _keys) == GuideEvent.Tap) _presence.Tapped(now);
        if (_pads.InUse != was) _panel.PadSigns(_pads.PlayStation); // the overlay's hints; the app is told at its opening (Facts)
        return _pads.Any;
    }

    /// <summary>Only with a controller connected, and closed: the Start menu shortcut found no window to ask and left its request
    /// (<see cref="CouchSettings.TakeOpenAsked"/>). The app starts, and couch mode opens once it is ready, as for a kept tap that
    /// isn't the button's.</summary>
    bool Asked(long now)
    {
        if (!CouchSettings.TakeOpenAsked(DateTime.UtcNow)) return false;
        Log.Info("Couch mode: asked for by its Start menu shortcut with KosCouch.exe closed; it starts.");
        _presence.Tapped(now, byButton: false);
        return true;
    }

    /// <summary>Reads the connected controllers (and, every two seconds, the empty slots); true when one is connected. The buttons go
    /// to the quick panel while it is open as the overlay (<paramref name="overlay"/>), to the app while it is in front
    /// (<paramref name="forward"/>), and nowhere otherwise.</summary>
    bool PollPads(long now, bool forward, bool overlay)
    {
        var rescan = now >= _rescanAt;
        if (rescan) _rescanAt = now + SettingsMs;
        _keys.Clear();
        var was = _pads.InUse;
        var logo = _pads.Poll(now, rescan, forward || overlay, _keys);
        var any = _pads.Any;
        if (any && !_noGuideLogged && XInputPads.Available && !_xinput.GuideReadable)
        {
            _noGuideLogged = true;
            Log.Warn("Couch mode: this Windows' XInput doesn't report the logo button; the button combination and the Start menu shortcut open it.");
            _state = () => Txt.CouchOnCombination;
        }
        if (_pads.InUse != was)
        {
            SendChanged(Controller()); // before its key: the icons are that controller's from this press on
            _panel.PadSigns(_pads.PlayStation); // and the signs in the overlay's hints
        }
        if (_pads.Captured != GuideEvent.None) Capture(_pads.Captured == GuideEvent.Hold, forward);
        if (any && CouchNotices.BatteryLow(_pads.Percent, _pads.Battery, ref _batterySaid))
        {
            Log.Info("Couch mode: the controller's battery is low.");
            Send(CouchNotices.Line(CouchNoticeKind.Battery, "", Math.Max(_pads.Percent, -1)));
        }
        if (logo == GuideEvent.Tap) Tap(now, byButton: true);
        else if (logo == GuideEvent.Hold) Hold();
        else if (_keys.Count > 0)
        {
            if (overlay) _panel.Pad(_keys);
            else Send(string.Join('\n', _keys.Select(k => "pad\t" + k)));
        }
        return any;
    }

    /// <summary>
    /// The capture button (phase 26d): a tap saves a screenshot as the quick panel's does, a hold saves the replay's clip as its key
    /// does (with its own notices when the replay is off or not recording). Off this thread: a screenshot takes a moment. Over a game
    /// the engine's notice says so; with the couch in front the app's toast does.
    /// </summary>
    void Capture(bool clip, bool inCouch)
    {
        if (Interlocked.CompareExchange(ref _capturing, 1, 0) != 0) return; // the one before is still being saved
        Log.Info($"Couch mode: the capture button {(clip ? "held: the replay's clip" : "tapped: a screenshot")}.");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (clip)
                {
                    var why = ReplayHost.Current is { } replay ? replay.Save(fromKey: !inCouch) : "replay-off";
                    if (inCouch) _toApp.Enqueue(why is null ? "done\tclip-saved" : "done\t" + why);
                    else if (ReplayHost.Current is null) _notice(Txt.EngClipNotSaved, Txt.EngReplayIsOff, true);
                }
                else
                {
                    var path = _phone.Screenshot();
                    if (inCouch) _toApp.Enqueue(path is null ? "done\tshot-failed" : "done\tshot-saved");
                    else _notice(path is null ? Txt.PanelScreenshotFailed : Txt.PanelScreenshotSaved, path is null ? Txt.PanelSeeLog : Path.GetFileName(path), path is null);
                }
                _wake.Set();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error("Couch mode: the capture button's action failed", ex); }
            finally { Volatile.Write(ref _capturing, 0); }
        });
    }

    /// <summary>The logo button held (<see cref="CouchLogic.OnHold"/>): over a game the quick panel opens as the overlay; held again, it closes.</summary>
    void Hold()
    {
        var window = Window();
        var shown = window != IntPtr.Zero && IsWindowVisible(window);
        var front = GetForegroundWindow();
        var inFront = shown && front == window;
        var overlay = _panel.PadOpen; // a panel opened by its key is not the overlay: over a game, the hold opens it again as one
        switch (CouchLogic.OnHold(new CouchScene(true, shown, inFront, !overlay && !inFront && GameInFront(front), overlay)))
        {
            case CouchAction.Overlay:
                Log.Info("Couch mode: the logo button held over a game; the quick panel opens as the overlay.");
                _panel.OpenByPad();
                break;
            case CouchAction.CloseOverlay:
                _panel.Close();
                break;
            case CouchAction.Forward: // in couch mode itself: the app says a hold is for a game in front
                Send("done\thold-needs-game");
                break;
        }
    }

    /// <summary>The window in front is a game's: the game couch mode found open (<see cref="Look"/>), or a program gamemode takes for a game.</summary>
    bool GameInFront(IntPtr front)
    {
        if (front == IntPtr.Zero || GetWindowThreadProcessId(front, out var pid) == 0 || pid == 0) return false;
        Look(front);
        return _running?.Pids.Contains(pid) == true || ProcessControl.ImagePath(pid) is { } path && _engine.IsGame(Path.GetFileName(path));
    }

    /// <summary>The logo button's tap (or the Start menu shortcut): what it means depends on where the couch is.</summary>
    void Tap(long now, bool byButton)
    {
        var window = Window();
        var shown = window != IntPtr.Zero && IsWindowVisible(window);
        var front = GetForegroundWindow();
        switch (CouchLogic.OnTap(new CouchScene(true, shown, shown && front == window, Overlay: byButton && _panel.PadOpen)))
        {
            case CouchAction.CloseOverlay: // the overlay is open over the game: the button closes it, as B does (a panel opened by its key is left alone)
                _panel.Close();
                break;
            case CouchAction.Open:
                Open(now, front, byButton ? "tap" : "open");
                _byButtonAt = byButton ? now : -1;
                break;
            case CouchAction.Front: // open behind another window (the game): told what changed meanwhile, then to the front
                Look(front);
                SendChanged(Facts());
                ToFront(window);
                break;
            case CouchAction.Forward when byButton: // the app decides: back to the game, or leave
                Send("pad\tLogo");
                break;
        }
    }

    /// <summary>Tells the app everything it shows but the sound (read after: it can take a moment) and to show itself.</summary>
    void Open(long now, IntPtr front, string reason)
    {
        Look(front);
        SendChanged(Facts(), "show\t" + reason);
        (_inCouch, _gameBarNoted) = (true, false);
        Interlocked.Exchange(ref _secondAt, now + 1000);
        if (_settings is { TvAtStart: true } && CouchTvChoice.Read() is { Configured: true } tv && !_display.TvOn) TvOn(tv, now); // "open in TV mode"
    }

    /// <summary>TV mode on: the count starts like a switch of screens (Step tells the app the seconds left).</summary>
    void TvOn(CouchTvChoice choice, long now)
    {
        if (!_display.TvSwitch(choice, now)) Send("done\tfailed");
        ScreensChanged();
        SendChanged([TvLine()]);
    }

    /// <summary>TV mode's setup: the screens (kept by key for the answer), the outputs again (their order is what the answer points
    /// at), and what is chosen now.</summary>
    void SendTvScreens()
    {
        SendSound();
        var screens = _display.Screens().Take(CouchLines.MaxScreens).ToList();
        _tvScreens = [.. screens.Select(s => s.Key)];
        var choice = CouchTvChoice.Read();
        _sent.Remove("tv-screens"); // asked again: answered again
        SendChanged([CouchLines.TvScreens([.. screens.Select(s => s.Name)], _tvScreens.IndexOf(choice.Screen), choice.Output is null ? -1 : _outputOrder.IndexOf(choice.Output), choice.Hdr)]);
    }

    string TvLine() => CouchLines.Tv(_display.TvOn, CouchTvChoice.Read().Configured, _settings?.TvAtStart == true);

    // ---------- what the app shows ----------
    /// <summary><see cref="CouchRunning.Find"/> over the processes running now, each with its program file as the engine reads it.</summary>
    internal static RunningGame? RunningNow(int session, IReadOnlyDictionary<string, LibraryGame> programs, string? prefer, IReadOnlyList<LibraryGame> games) =>
        CouchRunning.Find(Snapshot.Take(), session, programs, prefer, games, ProcessControl.ImagePath);

    /// <summary>Looks at the processes: the game open now, and whether it was in exclusive full screen when last seen in front.</summary>
    void Look(IntPtr front)
    {
        var library = _engine.Library?.Games ?? [];
        if (!ReferenceEquals(library, _libraryUsed)) _programs = Engine.LibraryPrograms(library, null);
        Games(library);
        _running = UserLaunch.ShellSession() is { } session ? RunningNow(session, _programs, _watch.Id ?? _engine.GamemodeLibraryId, library) : null;
        if (_running is null || _running.Pids[0] != _exclusivePid) (_exclusive, _exclusivePid) = (false, _running?.Pids[0] ?? 0);
        WatchCrash(Environment.TickCount64);
        if (_running is not null && front != IntPtr.Zero && GetWindowThreadProcessId(front, out var pid) != 0 && _running.Pids.Contains(pid))
            _exclusive = NotificationState() == 3; // QUNS_RUNNING_D3D_FULL_SCREEN
    }

    /// <summary>
    /// A game that crashed (phase 26d): the game couch mode found running holds a handle to its first process; when it is no longer
    /// running, its exit code says an exception (<see cref="CouchNotices.Crashed"/>), or Windows Error Reporting's folder for it comes
    /// within <see cref="CrashLookMs"/> (<see cref="CouchNotices.Reported"/>). Only games couch mode saw (it looks while it is in front,
    /// a game it started or went back to runs, or one is closing). A game closed from couch mode is not a crash.
    /// </summary>
    void WatchCrash(long now)
    {
        var pid = _running?.Pids[0] ?? 0;
        if (pid != _gamePid)
        {
            if (_gameHandle is { } ended)
            {
                uint code = 259; // STILL_ACTIVE: it runs on, just isn't the game found now
                if (!GetExitCodeProcess(ended, out code)) code = 259;
                ended.Dispose();
                _gameHandle = null;
                // closed from couch mode: by the process that was asked to close, since _closing is forgotten once the game is gone
                switch (CouchNotices.Ended(code, _closing is not null || _gamePid == _closedPid))
                {
                    case GameEnd.Crashed: Crashed(_gameName, $"exit code 0x{code:X8}"); break;
                    case GameEnd.MaybeReported: (_crashLook, _crashLookAt) = ((_gameExe, _gameName, _gameSince, now + CrashLookMs), 0); break;
                }
            }
            _closedPid = 0; // that process's number may be another game's one day
            _gamePid = pid;
            if (pid != 0 && _running is { } running)
            {
                var handle = OpenProcess(0x00101000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE
                _gameHandle = handle.IsInvalid ? null : handle;
                if (handle.IsInvalid) handle.Dispose();
                // Windows' record of a crash of this process is made after it started: one of an earlier run of the same exe is older
                var since = _gameHandle is not null && GetProcessTimes(_gameHandle, out var created, out _, out _, out _) ? DateTime.FromFileTimeUtc(created) : DateTime.UtcNow;
                (_gameExe, _gameName, _gameSince) = (Path.GetFileName(ProcessControl.ImagePath(pid) ?? ""), running.Game.Name, since);
            }
        }
        if (_crashLook is { } look && now >= _crashLookAt) // the folders are listed once a second while the record may still come
        {
            _crashLookAt = now + 1000;
            if (look.Exe.Length > 0 && CouchNotices.Reported(CouchNotices.WerFolders(), look.Exe, look.Since)) { _crashLook = null; Crashed(look.Name, "Windows Error Reporting"); }
            else if (now >= look.Until) _crashLook = null;
        }
    }

    void Crashed(string name, string why)
    {
        Log.Info($"Couch mode: {name} ended with an error ({why}).");
        Send(CouchNotices.Line(CouchNoticeKind.Crash, name));
    }

    /// <summary>The game list, built again only when the library, the configuration or the history file changed.</summary>
    List<CouchGame> Games(IReadOnlyList<LibraryGame> library)
    {
        var config = _engine.Config;
        DateTime history = default;
        try { history = File.GetLastWriteTimeUtc(GameHistory.FilePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // no date: the times are worked out again when it can be read
        if (ReferenceEquals(library, _libraryUsed) && ReferenceEquals(config, _configUsed) && history == _historyUsed) return _games;
        (_libraryUsed, _configUsed, _historyUsed) = (library, config, history);
        return _games = CouchGames.Build(library, GameHistory.Load(), config);
    }

    /// <summary>Every line but the sound's, from what <see cref="Look"/> found.</summary>
    List<string> Facts()
    {
        var config = _engine.Config;
        // The whole list is one block for SendChanged: sent again only when a game in it changed.
        var lines = new List<string> { string.Join('\n', ["games-begin", .. _games.Select(CouchGames.Line), "games-end"]) };
        var now = _running is { } r ? _games.FirstOrDefault(g => g.Id == r.Game.Id) ?? new CouchGame(r.Game.Id, r.Game.Name, r.Game.Launcher, "", "", "", 0, 0, "") : null;
        lines.Add(CouchLines.Running(now, _running?.SinceUnix ?? 0));
        lines.Add(CouchLines.Gamemode(_engine.Gamemode));
        lines.Add(CouchLines.Profiles(config.ActiveProfile, config.Profiles.Select(p => p.Name).ToList()));
        lines.AddRange(Controller());
        lines.Add(_display.Line());
        lines.Add(TvLine());
        lines.Add(CouchLines.Light(_light));
        return lines;
    }

    /// <summary>After the screens changed: the app is told how they are now, and an open couch stays in front (Windows moves the
    /// windows about when a screen goes on or off).</summary>
    void ScreensChanged()
    {
        SendChanged([_display.Line()]);
        if (_inCouch && Window() is var window && IsWindowVisible(window)) ToFront(window);
    }

    /// <summary>The controller in use: whose icons the app shows, and its battery.</summary>
    string[] Controller() =>
        [CouchLines.Controller(_pads.PlayStation), _pads.Percent is >= 0 and var percent ? CouchLines.BatteryPercent(percent) : CouchLines.Battery(_pads.Battery)];

    void SendSound()
    {
        if (_phone.Audio() is not { } a) return;
        var outputs = (a.Outputs ?? []).Select(o => (o.Id, o.Name, o.Default)).ToList();
        _outputs.Clear();
        foreach (var o in outputs) _outputs.Add(o.Id);
        _outputOrder = [.. outputs.Where(o => o.Id.Length > 0 && o.Name.Length > 0).Take(CouchLines.MaxOutputs).Select(o => o.Id)]; // the outputs line's order

        SendChanged([CouchLines.Audio(a.Volume ?? 0, a.Muted == true), CouchLines.Outputs(outputs)]);
    }

    /// <summary>
    /// Once a second while the couch is in front, a game it stepped aside for runs, or a game is being closed. Behind another window
    /// (a game) it costs nothing: what it shows is read again when it comes back to the front.
    /// </summary>
    void Second(long now, bool shown, bool inFront, IntPtr front)
    {
        if (!inFront && _watch.Id is null && _closing is null) return;
        Look(front);
        if (_watch.Id is { } watched && _watch.Tick(now, _running?.Game.Id == watched) && _inCouch && !shown)
        {
            Log.Info("Couch mode: the game closed; the couch is back.");
            SendChanged(Facts(), "show\tclosed"); // the focus stays where it was
            return;
        }
        if (_closing is not null)
        {
            var alive = _running?.Game.Id == _closing;
            switch (_close.Tick(now, alive))
            {
                case GameClose.Step.Closed:
                    (_closing, _killedAt) = (null, -1);
                    SendChanged(Facts(), "done\tclosed");
                    break;
                case GameClose.Step.TimedOut:
                    Log.Info("Couch mode: the game didn't close within 10 s; the app offers to force it.");
                    Send("note\tstuck");
                    break;
                default:
                    if (_killedAt >= 0 && now - _killedAt >= KillMs)
                    {
                        Log.Warn("Couch mode: the game is still there after it was ended.");
                        _close.Reset();
                        (_closing, _killedAt) = (null, -1);
                        Send("done\tfailed");
                    }
                    break;
            }
        }
        if (!inFront) return;
        SendChanged(Facts());
        SendSound();
        if (_byButtonAt >= 0 && now - _byButtonAt > GameBarMs) _byButtonAt = -1;
        if (CouchLogic.GameBarNotice(_byButtonAt >= 0, GameBarInFront(front), _gameBarNoted))
        {
            _gameBarNoted = true;
            Log.Info("Couch mode: Windows' Game Bar opened with the same logo press; the app says so.");
            Send("note\tgamebar");
        }
    }

    // ---------- what the app asks ----------
    /// <summary>
    /// A line of the app. It runs as the signed-in user, so every line counts as sent by any program of that user (keys posted to its
    /// window, its memory): the list holds only what such a program could do by itself or through the quick panel (and, since the
    /// game's page, one step of a library game's own FPS limit, HDR, vibrance, or a GPU profile the toolbox already built for this
    /// card: the README says so), each kind is done
    /// at most once per its interval (<see cref="CouchPace"/>), and a game is closed with that user's rights (<see cref="UserProcesses"/>).
    /// </summary>
    internal void Handle(string line, long now)
    {
        if (CouchVerb.Parse(line) is not { } verb) Refused(); // not from the list, or a value out of range
        else if (_pace.Take(verb, now)) Do(verb, now);
    }

    /// <summary>Dropped: said once, never echoed.</summary>
    void Refused()
    {
        if (_refusedLogged) return;
        _refusedLogged = true;
        Log.Warn("Couch mode: a line from KosCouch.exe was refused and dropped.");
    }

    void Do(CouchVerb verb, long now)
    {
        if (!verb.AllowedWhen(_inCouch)) { Refused(); return; } // asked while the couch isn't open, or it was left while this waited
        switch (verb.Kind)
        {
            case CouchVerbKind.Field:
                CouchTyping.Shared.Set(verb.Value == 1);
                break;
            case CouchVerbKind.Ready:
                _app!.Ready = true;
                if (_presence.TakeTap(now, out var byButton)) Tap(now, byButton); // only with a controller connected: the press, or the shortcut's request, that came before it was ready
                break;
            case CouchVerbKind.Open:
                if (_app!.Ready) Tap(now, byButton: false);
                break;
            case CouchVerbKind.Shown:
                ToFront(Window());
                SendSound();
                break;
            case CouchVerbKind.Left:
                foreach (var waiting in _pace.Due(now, all: true)) Do(waiting, now); // what was last chosen (a profile, the volume) is done before it closes
                _inCouch = false;
                CouchTyping.Shared.Set(false);
                _watch.Forget();
                Log.Info("Couch mode: closed by the user.");
                if (_display.Pending) { _display.Back(); ScreensChanged(); } // left with a switch of screens unanswered: as they were
                TvLeft(); // leaving couch mode leaves TV mode
                break;
            case CouchVerbKind.Tv:
                if (verb.Value == 1)
                {
                    if (CouchTvChoice.Read() is { Configured: true } choice) TvOn(choice, now);
                    else SendTvScreens(); // the first press: the setup first
                }
                else
                {
                    var missed = _display.TvOff();
                    ScreensChanged();
                    SendChanged([TvLine()]);
                    if (missed.Count > 0) Send("done\ttv-missed\t" + string.Join(',', missed));
                }
                break;
            case CouchVerbKind.TvScreens:
                SendTvScreens();
                break;
            case CouchVerbKind.TvSetup:
                var (screen, output, hdr) = CouchVerb.TvSetup(verb.Text)!.Value;
                if (screen >= _tvScreens.Count || output != CouchVerb.NoOutput && output >= _outputOrder.Count) { Refused(); break; } // places in lists it wasn't sent
                var saved = new CouchTvChoice(_tvScreens[screen], output == CouchVerb.NoOutput ? null : _outputOrder[output], hdr == 2 ? -1 : hdr).Save();
                Log.Info("Couch mode: TV mode's choice saved.");
                _sent.Remove("tv");
                SendChanged([TvLine()], saved ? "done\ttv-saved" : "done\tfailed");
                break;
            case CouchVerbKind.Play:
                Play(verb.Text, now);
                break;
            case CouchVerbKind.Back:
                Back(now);
                break;
            case CouchVerbKind.CloseGame:
                CloseGame(now);
                break;
            case CouchVerbKind.ForceClose:
                ForceClose(now);
                break;
            case CouchVerbKind.Volume:
                Done(_phone.SetVolume(null, verb.Value), sound: true);
                break;
            case CouchVerbKind.Mute:
                Done(_phone.SetMute(null, verb.Value == 1), sound: true);
                break;
            case CouchVerbKind.Output:
                Done(_outputs.Contains(verb.Text) ? _phone.SetOutput(verb.Text) : "audio-unknown", sound: true); // only an output it was told about
                break;
            case CouchVerbKind.Gamemode:
                Log.Info($"Couch mode: gamemode {(verb.Value == 1 ? "on" : "off")}.");
                _phone.SetGamemode(verb.Value == 1);
                break;
            case CouchVerbKind.Profile:
                Log.Info($"Couch mode: profile {verb.Value}.");
                Done(_phone.SetProfile(verb.Value), sound: false);
                Interlocked.Exchange(ref _secondAt, 0);
                break;
            case CouchVerbKind.Power:
                Done(_phone.Power(verb.Text, "KOS Couch", Who), sound: false);
                break;
            case CouchVerbKind.GameBarClose:
                Send(CloseGameBar() ? "done\tgamebar-closed" : "done\tfailed");
                break;
            case CouchVerbKind.Captures:
                ListCaptures();
                break;
            case CouchVerbKind.CaptureOpen:
                OpenCapture(verb.Text);
                break;
            case CouchVerbKind.Sheet:
                SendSheet(verb.Text);
                break;
            case CouchVerbKind.GameSet:
                SetOfGame((SheetSetting)(verb.Value / 2), verb.Value % 2 == 1);
                break;
            case CouchVerbKind.GameCaptures:
                if (_sheet is not null) ListCaptures(verb.Value);
                else Send(CouchCaptures.Lines([])); // no page was asked for: the app emptied its list for this, and is told it stays empty
                break;
            case CouchVerbKind.Display: // the count starts: Step tells the app the seconds left
                if (_display.Pending) break; // its question is up: a press that was on its way is no new switch, and no failure
                if (!_display.Switch((KosToolbox.Core.Gpu.DisplayWhere)verb.Value, now)) Send("done\tfailed");
                ScreensChanged();
                break;
            case CouchVerbKind.DisplayKeep:
                _display.Keep();
                break;
            case CouchVerbKind.DisplayBack:
                if (_display.Pending) { _display.Back(); ScreensChanged(); }
                break;
            case CouchVerbKind.Hdr:
                if (!_display.SetHdr(verb.Value == 1)) Send("done\tfailed");
                _sent.Remove("display"); // the app showed its own guess: it is told what is true, changed or not
                SendChanged([_display.Line()]);
                break;
            // How the app's moves were drawn while it was in front: the log is where the screen's rate shows. Taken with the couch
            // closed too (it is sent as the window leaves the front), so any program of the user can have it written: three capped
            // numbers, at most two lines a second (CouchPace), in a log that rotates.
            case CouchVerbKind.Frames:
                if (CouchVerb.FramesLine(verb.Text) is { } said) Log.Info(said);
                break;
            // The light bar option, chosen in the Controls tab: kept where the toolbox's controller card keeps it, and sent to the
            // controllers from the next round on. The app is told what it is now, kept or not.
            case CouchVerbKind.Light:
                var light = new CouchLight((LightMode)(verb.Value / 8), verb.Value % 8);
                if (light.Save()) _light = light;
                else Send("done\tfailed");
                _sent.Remove("light");
                SendChanged([CouchLines.Light(_light)]);
                break;
            case CouchVerbKind.PadTest:
                if (verb.Value == 0) EndPadTest(tell: false); // left from the keyboard: the app closed it already
                else if (_padTest is null) (_padTest, _pads.Testing) = (new CouchPadTest(), true);
                break;
        }
    }

    /// <summary>
    /// The Captures tab's list, read when the app asks (its tab was opened, or its window came back to the front on it), with the
    /// user's rights: the two folders are the user's to choose and can be anywhere, so they are read on a thread of their own
    /// (<see cref="CaptureListing"/>) and the list reaches the app at the round after it came (<see cref="Step"/>).
    /// </summary>
    // shortcut: every listing opens each clip listed for its length (at most 200 short reads); keep the lengths by path, size and
    // time if a slow disk makes the tab wait.
    /// <param name="ofGame">The game page's: only the captures made during that session of its game (<see cref="CouchSheet.Of"/>).</param>
    void ListCaptures(int? ofGame = null)
    {
        var config = _engine.Config;
        string clips = config.Replay.FolderPath, shots = config.Screenshots.Folder ?? ScreenshotOverlay.DefaultFolder; // as KOS names them
        Func<CouchCapture, bool>? only = null;
        if (ofGame is { } which && _sheet is { } sheet) only = capture => CouchSheet.Of(capture, sheet.Sessions, which);
        // The app empties its list when a game's captures are asked for, and shows every capture again after: either way the
        // list is sent even when it is the one sent last.
        if (only is not null || _capturesOfGame) _sent.Remove("captures-begin");
        _capturesOfGame = only is not null;
        _listing.Ask(_app!, () => UserLaunch.AsStandardUser(() => CouchCaptures.List(clips, shots, only: only)));
    }

    /// <summary>
    /// The light bar option (phase 26d), on every DualSense and DualShock 4 the couch reads: each is sent what
    /// <see cref="CouchLight.Wanted"/> says for it (the one colour, its own battery's colour, the colour of the game that runs), and
    /// only when that changed (<see cref="CouchLight.Changes"/>); going back to the controller's own light gives it back.
    /// The option is read again every two seconds: the toolbox's controller card writes it too.
    /// </summary>
    void Lights(long now)
    {
        if (now >= _lightReadAt)
        {
            _lightReadAt = now + SettingsMs;
            var read = CouchLight.Read();
            if (read != _light)
            {
                _light = read;
                SendChanged([CouchLines.Light(read)]);
            }
        }
        // Gamemode writes its own light bar when it turns on or off (its profile's, when it has one): this option's colour is sent
        // again a moment after.
        // shortcut: by time, not by knowing gamemode's write is done; upgrade if a controller is seen keeping gamemode's colour.
        if (_engine.Gamemode != _lightGamemode) (_lightGamemode, _lightAgainAt) = (_engine.Gamemode, now + LightAgainMs);
        var again = now >= _lightAgainAt;
        if (again) _lightAgainAt = long.MaxValue;
        var game = _light.Mode == LightMode.Game && _running?.Game.Program is { } program ? _engine.Config.AutoGamemode.SettingsFor(program)?.LightBar : null;
        for (var slot = 0; slot < PadSet.PlayStationSlots; slot++)
        {
            if (!_playStation.Connected(slot)) { _lightSent[slot] = CouchLight.Untouched; continue; }
            if (again && _lightSent[slot] >= 0) _lightSent[slot] = CouchLight.Untouched;
            var wanted = _light.Wanted(_playStation.Percent(slot), game);
            if (!CouchLight.Changes(_lightSent[slot], wanted)) continue;
            _playStation.Light(slot, wanted);
            _lightSent[slot] = wanted ?? CouchLight.Own; // also when it wasn't taken: not tried again at every round
        }
    }

    /// <summary>The controller test (phase 26d), while the app has it open: every reading of the controller in use goes through
    /// <see cref="CouchPadTest"/>, and what it says goes to the app. It ends when B was held, and when the couch leaves the front.</summary>
    void PadTested(bool forward, long now)
    {
        if (_padTest is null) return;
        if (!forward) { EndPadTest(); return; }
        if (_pads.Sample is not { } sample) return; // no controller yet: the app waits for one
        var lines = _padTest.Step(sample, now, out var done);
        if (lines.Count > 0) Send(string.Join('\n', lines));
        if (done) EndPadTest();
    }

    void EndPadTest(bool tell = true)
    {
        if (_padTest is null) return;
        _padTest = null;
        _pads.Testing = false;
        _pads.Release(); // B, held to leave it, is no press for the tab it goes back to
        _pads.IgnoreHeld(); // nor the logo or capture button, still down from the test
        if (tell) Send("padtest-end");
    }

    /// <summary>
    /// The game page's block (phase 26d): the game's newest sessions from the gamemode history and its own settings, as the entry
    /// the toolbox's Games page keeps has them. Only for a game of the library the app was sent.
    /// </summary>
    void SendSheet(string id)
    {
        _sheet = null;
        if (_libraryUsed?.FirstOrDefault(g => g.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is not { } game) return;
        var sessions = GameHistory.For(GameHistory.Load(), game.Program is { } p ? game.Programs.Append(p) : game.Programs); // as the toolbox's page lists them
        _sheet = (game, sessions);
        Send(CouchSheet.Lines(game.Id, sessions, SheetNow(game, _engine.Config)));
    }

    /// <summary>The game's settings in that configuration, and what of them is grey here and now.</summary>
    SheetSettings SheetNow(LibraryGame game, GovernorConfig config)
    {
        IReadOnlyList<string> gpus = [];
        try { gpus = KosToolbox.Core.Gpu.GamemodeGpu.Load()?.Built() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Couch mode: the GPU profiles weren't read: {ex.Message}"); }
        _screenGrey ??= ScreenGrey();
        var grey = (game.Program is null ? SheetGrey.NoProgram : 0) | (_engine.AntiCheatHolds(game) ? SheetGrey.FpsHeld : 0) | (gpus.Count == 0 ? SheetGrey.NoGpu : 0) | _screenGrey.Value
            | (_light.Mode != LightMode.Game ? SheetGrey.NoLight : 0);
        return CouchSheet.Read(game.Program is { } p ? config.AutoGamemode.SettingsFor(p) : null, gpus, grey);
    }

    /// <summary>What gamemode couldn't set on the main screen, asked the way gamemode itself asks when a game starts.</summary>
    static SheetGrey ScreenGrey()
    {
        try
        {
            var screen = new GamemodeDisplayHost.WindowsDisplay();
            if (screen.Primary() is not { } gdi) return SheetGrey.NoHdr | SheetGrey.NoVibrance;
            return (screen.Hdr(gdi) is null ? SheetGrey.NoHdr : 0) | (screen.Vibrance(gdi) is null ? SheetGrey.NoVibrance : 0);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Couch mode: the main screen wasn't read: {ex.Message}"); return SheetGrey.NoHdr | SheetGrey.NoVibrance; }
    }

    /// <summary>
    /// One press on a setting of the game's page: a step down or up, kept where the toolbox's Games page keeps it (the game's
    /// entry in the configuration, saved and checked as any save; a GPU profile's copy in gamemode-gpu.json after it, as the
    /// toolbox does). The app is told what the settings are now, changed or not.
    /// </summary>
    void SetOfGame(SheetSetting which, bool up)
    {
        if (_sheet is not { } sheet) return;
        try
        {
            var config = ConfigStore.Load();
            if (CouchSheet.Press(config, sheet.Game.Program, SheetNow(sheet.Game, config), which, up))
            {
                // The configuration first: its own limits (how many games have an entry) are what bounds the GPU file's list too.
                // If the GPU file then can't be written, the app is told it failed and the next press writes both again.
                ConfigStore.Save(config);
                var own = config.AutoGamemode.SettingsFor(sheet.Game.Program!);
                // A GPU file that can't be read now is left alone (never written from nothing: that would drop its on and off
                // profiles), and it is saved only when the game's copy really changed. Left alone with a profile to give: the
                // entry names a copy the game doesn't have, so the app is told it failed (the row is grey from then on).
                if (which == SheetSetting.Gpu)
                {
                    if (KosToolbox.Core.Gpu.GamemodeGpu.Load() is { } gpu) { if (gpu.SetGame(sheet.Game.Program!, own?.GpuProfile)) gpu.Save(); }
                    else if (own?.GpuProfile is not null) Send("done\tfailed");
                }
                Log.Info($"{Who}: {sheet.Game.Name}'s own settings changed on its page ({which}): FPS limit {own?.FpsLimit?.ToString() ?? "none"}, GPU profile {own?.GpuProfile ?? "none"}, light bar {own?.LightBar?.ToString("X6") ?? "none"}, HDR {own?.Hdr?.ToString() ?? "none"}, vibrance {own?.Vibrance?.ToString() ?? "none"}.");
            }
            Send(CouchSheet.Line(SheetNow(sheet.Game, config)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Warn($"{Who}: {sheet.Game.Name}'s setting wasn't changed: {ex.Message}");
            Send("done\tfailed");
        }
    }

    /// <summary>Opens a capture of the list the app was sent, as the user: in KOS Video or KOS Photos when installed, else in the
    /// program Windows opens that kind of file with (X in the app; A shows it in the app's own viewer, which asks nothing here).</summary>
    void OpenCapture(string name)
    {
        string? problem = null;
        if (CouchCaptures.Named(_captures, name) is not { } capture) problem = "it isn't in the list the app was sent";
        else
            try
            {
                UserLaunch.Launch(CouchCaptures.Open(capture, EngineHost.VideoPath, EngineHost.PhotosPath, GameLaunch.Explorer));
                Log.Info($"{Who}: {capture.Name} opened.");
                return;
            }
            catch (InvalidOperationException ex) { problem = ex.Message; }
        Log.Warn($"{Who}: a capture wasn't opened: {problem}");
        Send("done\tcapture-failed");
    }

    /// <summary>A refusal becomes the app's notice; the sound is read again either way, so the app shows what is true.</summary>
    void Done(string? error, bool sound)
    {
        if (error is not null) Send("done\tfailed");
        if (sound) SendSound();
    }

    /// <summary>Starts a library game as the toolbox's Play does. The app hid itself as it asked: a game that can't start brings it back.</summary>
    void Play(string id, long now)
    {
        string? problem = null;
        if ((_engine.Library?.Games ?? []).FirstOrDefault(g => g.Id == id) is not { } game) problem = "it isn't in the library";
        else if (GameLaunch.For(game, out var why) is not { } command) problem = why ?? "it can't be started";
        else
            try
            {
                UserLaunch.Launch(command);
                Log.Info($"{Who}: {game.Name} started through {game.Launcher}.");
                _watch.Watch(game.Id, now, running: false);
                Interlocked.Exchange(ref _secondAt, 0);
                return;
            }
            catch (InvalidOperationException ex) { problem = ex.Message; }
        Log.Warn($"{Who}: a game wasn't started: {problem}");
        Send("show\tclosed\ndone\tplay-failed");
    }

    /// <summary>Back to the game open behind: its window to the front first, then the couch hides (no desktop in between).</summary>
    void Back(long now)
    {
        Look(IntPtr.Zero);
        if (_running is not { } running) { SendChanged(Facts()); return; } // it closed meanwhile: the app shows there is none
        ToFront(GameWindow(running.Pids));
        Send("hide");
        _watch.Watch(running.Game.Id, now, running: true);
    }

    /// <summary>
    /// The running game's processes that closing may touch: in the user's session (<see cref="CouchRunning.Find"/>) and running from
    /// that game's own folder, or its own program file (<see cref="CouchRunning.IsOf"/>: a process that only has a game's name is left
    /// alone), and only those the signed-in user could end themselves (<see cref="UserProcesses"/>). The caller closes the handles.
    /// </summary>
    List<(int Pid, SafeProcessHandle Process)> Closable(RunningGame running)
    {
        var games = _engine.Library?.Games ?? [];
        return UserProcesses.Open(running.Pids, path => CouchRunning.IsOf(games, running.Game, path));
    }

    void CloseGame(long now)
    {
        Look(IntPtr.Zero);
        if (_close.Request(now, _running is not null) != GameClose.Step.Ask) return;
        var running = _running!;
        _closing = running.Game.Id;
        _closedPid = running.Pids[0];
        var open = Closable(running);
        var asked = PhoneDeckHost.CloseWindows(open.Select(o => o.Pid).ToList()); // while the handles are held no number is another process's
        foreach (var (_, process) in open) process.Dispose();
        Log.Info($"{Who}: asked {running.Game.Name} to close ({asked} window(s)).");
        Interlocked.Exchange(ref _secondAt, now + 1000);
    }

    void ForceClose(long now)
    {
        Look(IntPtr.Zero);
        var alive = _running is not null && _running.Game.Id == _closing;
        switch (_close.Force(now, alive, _exclusive || NotificationState() == 3))
        {
            case GameClose.Step.RefusedFullScreen:
                Log.Info($"{Who}: {_running!.Game.Name} not ended: it is in exclusive full screen.");
                Send("done\tforce-refused");
                break;
            case GameClose.Step.Kill:
                var ended = UserProcesses.End(Closable(_running!));
                Log.Info($"{Who}: ended {_running!.Game.Name} ({ended} process(es)), asked for after it didn't close.");
                _killedAt = now;
                Interlocked.Exchange(ref _secondAt, now + 500);
                break;
            default:
                Send("done\tfailed"); // no offer was on, or the game is gone
                break;
        }
    }

    /// <summary>Windows' Game Bar, when it is the window in front (it answers the same logo button).</summary>
    bool GameBarInFront(IntPtr front)
    {
        if (front == _frontChecked) return _frontIsGameBar;
        _frontChecked = front;
        return _frontIsGameBar = front != IntPtr.Zero && GetWindowThreadProcessId(front, out var pid) != 0 && IsGameBar(pid);
    }

    static bool IsGameBar(int pid) => ProcessControl.ImagePath(pid) is { } path && IsGameBar(path);

    static bool IsGameBar(string path) =>
        Path.GetFileName(path).Equals("GameBar.exe", StringComparison.OrdinalIgnoreCase) && path.Contains(@"\Microsoft.XboxGamingOverlay_", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Close now": ends the Game Bar's process in the user's session, with that user's rights like a game's (it starts again by
    /// itself when called). False: none was there.</summary>
    static bool CloseGameBar()
    {
        if (UserLaunch.ShellSession() is not { } session) return false;
        var pids = new List<int>();
        foreach (var p in Process.GetProcessesByName("GameBar"))
            using (p)
                try { if (p.SessionId == session) pids.Add(p.Id); }
                catch (InvalidOperationException) { } // it ended meanwhile
        var ended = UserProcesses.End(UserProcesses.Open(pids, IsGameBar));
        Log.Info($"{Who}: Windows' Game Bar closed ({ended} process(es)).");
        return ended > 0;
    }

    // ---------- windows ----------
    /// <summary>The app's window: the one of its class that belongs to the process the engine started.</summary>
    IntPtr Window()
    {
        if (_app is not { } app) return IntPtr.Zero;
        if (_window != IntPtr.Zero && IsWindow(_window)) return _window;
        // Every window of the class is looked at: another program's window of that name, made first, doesn't hide the app's.
        for (var found = IntPtr.Zero; (found = FindWindowExW(IntPtr.Zero, found, WindowClass, null)) != IntPtr.Zero;)
            if (GetWindowThreadProcessId(found, out var pid) != 0 && pid == app.Pid) return _window = found;
        return _window = IntPtr.Zero;
    }

    /// <summary>The largest visible top-level window of those processes (a game's main window, minimized or not).</summary>
    static IntPtr GameWindow(List<int> pids)
    {
        var best = IntPtr.Zero;
        long area = -1;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || GetWindowThreadProcessId(h, out var pid) == 0 || !pids.Contains(pid)) return true; // GW_OWNER
            var size = GetWindowRect(h, out var r) ? (long)(r.Right - r.Left) * (r.Bottom - r.Top) : 0;
            if (size > area) (best, area) = (h, size);
            return true;
        }, IntPtr.Zero);
        return best;
    }

    /// <summary>
    /// Brings a window to the front from this process, which is not the one in front: Windows allows it while this thread's input is
    /// attached to the front window's thread. No key or click is made up for it.
    /// </summary>
    internal static bool ToFront(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        var front = GetForegroundWindow();
        if (front == window) return true;
        uint mine = GetCurrentThreadId(), theirs = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, out _);
        // A window that stopped answering is never attached to: this thread would wait with it.
        var attached = theirs != 0 && theirs != mine && !IsHungAppWindow(front) && AttachThreadInput(mine, theirs, true);
        try
        {
            if (IsIconic(window)) ShowWindowAsync(window, 9); // SW_RESTORE, posted: a game that stopped answering can't hold this thread
            BringWindowToTop(window);
            return SetForegroundWindow(window);
        }
        finally { if (attached) AttachThreadInput(mine, theirs, false); }
    }

    static int NotificationState()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 ? state : 0; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return 0; }
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        if (_thread.IsAlive) _thread.Join(5000);
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string? className, string? title);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32.dll", SetLastError = true)] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
}
