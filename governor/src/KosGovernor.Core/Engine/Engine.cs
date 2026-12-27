using System.Text.RegularExpressions;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// The engine: every interval it reads the process list and applies each program's rule once per start (and again
/// when the configuration changes or gamemode switches). Thread rules are checked every interval on the threads that
/// have not matched yet (the description may appear after the thread is created).
/// </summary>
public sealed class Engine
{
    readonly CpuTopology _topo = CpuTopology.Current;
    readonly Dictionary<int, long> _seen = new(), _seenThreads = new();
    readonly Dictionary<int, (long Create, ModuleMap Map)> _modules = new();
    /// <summary>Processes whose rule also covers the programs they open, and those programs (pid → start, rule).</summary>
    readonly Dictionary<int, (long Create, ProcessRule Rule)> _tree = new();
    /// <summary>Games given the gamemode cores (pid → start): back to all cores when gamemode turns off.</summary>
    readonly Dictionary<int, long> _gameCores = new();
    /// <summary>CPU sets for games without a rule while gamemode is on; null = off.</summary>
    ProcessRule? _gameRule;
    readonly SystemLoad _load = new();
    readonly AutoGamemode _auto = new();
    readonly CpuUsage _usage = new();
    readonly CpuLimiter _limiter = new();
    readonly Restraint _restraint = new();
    readonly ThreadDirector _director = new(CpuTopology.Current);
    // The Director page's channel (DirectorChannel, one way: published here, read by the governor) and the session's Director section.
    DirectorSummary _directorSummary = new();
    long _directorPublishedMs = long.MinValue;
    bool _directorIdlePublished;
    /// <summary>The thread director has a game: the engine samples every second (its measurements need it).</summary>
    public bool Directing => _director.Game is not null || _system?.Held.Exists(h => !h.UntilEnd) == true; // a program held back returns soon after the game leaves the front
    /// <summary>The last interrupt trace (thread director), written by its own thread.</summary>
    volatile InterruptLoad? _interrupts;
    volatile bool _tracing;
    bool _traceFailed;
    long _lastTraceMs = -60_000;
    readonly RuleExtras _extras = new();
    /// <summary>Games told to keep their timer resolution in the background (pid, start).</summary>
    readonly HashSet<(int, long)> _timerGames = new();
    long _gamemodeSinceMs, _lastPurgeMs;
    bool _memoryCleaned, _audio, _dwmMmcss;
    readonly int _session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
    Dictionary<string, ProcessRule> _active = new(StringComparer.OrdinalIgnoreCase);
    GameList _games = new(Array.Empty<GameEntry>());
    string? _game, _autoGame;
    GamemodeSystemState? _system;
    SessionRecorder? _recorder;
    RtssOsd? _osd;
    DateTime _stamp;
    bool _loaded;
    volatile bool _toggle;
    EventWaitHandle? _gamemodeFlag;

    public GovernorConfig Config { get; private set; } = new();
    /// <summary>
    /// Anti-cheat compatibility as read when the configuration loads and when gamemode turns on (docs/anticheat.md), and the profile's gamemode settings with it
    /// applied: this is what every gamemode feature below reads, so what the switch skips is decided in one place.
    /// </summary>
    readonly AntiCheatState _anti = new();
    internal GamemodeSystemSettings Sys => _anti.Effective(_sessionSystem ?? Config.Active.System);
    /// <summary>False only in tests: gamemode switches the engine's own state (profile, rules, game settings) but nothing in Windows
    /// (system changes, named event, RTSS, session report, programs).</summary>
    internal bool SystemEffects { get; init; } = true;

    // The game that turned gamemode on with settings of its own (automatic gamemode only), the profile they name and its gamemode
    // settings with the game's frame limit on top; all null otherwise, so without per-game settings nothing here costs anything.
    PerGameSettings? _gameSettings;
    Profile? _sessionProfile;
    GamemodeSystemSettings? _sessionSystem;
    /// <summary>The game's screen mode, as a rule the rules' screen mode code applies and journals (rule-state.json).</summary>
    ProcessRule? _gameDisplay;

    /// <summary>The profile gamemode uses now: the game's own while it turned gamemode on, else the active one.</summary>
    public Profile Current => _sessionProfile ?? Config.Active;
    /// <summary>The settings of the game that turned gamemode on (null when none, or gamemode is off).</summary>
    public PerGameSettings? GameSettings => Gamemode ? _gameSettings : null;
    /// <summary>The profile name in effect for the game that turned gamemode on with settings of its own; null otherwise.</summary>
    public string? GameProfile => Gamemode && _gameSettings is not null ? Current.Name : null;

    /// <summary>The per-game profile and settings from <see cref="_gameSettings"/> and the configuration as it is now (a name not found: the active one).</summary>
    void ResolveSession()
    {
        if (_gameSettings is not { } g) { (_sessionProfile, _sessionSystem) = (null, null); return; }
        var profile = g.Profile is null ? null : Config.Profiles.Find(p => p.Name.Equals(g.Profile, StringComparison.OrdinalIgnoreCase));
        if (g.Profile is not null && profile is null) Log.Warn($"Gamemode: the profile \"{g.Profile}\" of {g.Name} doesn't exist; the active one is used.");
        _sessionProfile = profile;
        _sessionSystem = WithGame((profile ?? Config.Active).System, g);
    }

    /// <summary>The profile's gamemode settings with the game's frame limit as its RTSS game limit (a copy: the profile isn't changed).
    /// Before the anti-cheat policy, so the switch still holds it off.</summary>
    internal static GamemodeSystemSettings WithGame(GamemodeSystemSettings s, PerGameSettings g)
    {
        if (g.FpsLimit is not { } fps) return s;
        var exe = GameList.Key(g.Name) + ".exe";
        var copy = s.Copy();
        copy.RtssGameLimits = s.RtssGameLimits.Where(l => !l.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)).Append(new RtssGameLimit { Exe = exe, Fps = fps }).ToList();
        return copy;
    }
    /// <summary>The gamemode settings the engine acts on (the profile's, less what anti-cheat compatibility holds off): the phone shows which.</summary>
    /// The phone's options are the active profile's, so during a game's own profile it compares with the active one under the same switch.
    internal GamemodeSystemSettings EffectiveSystem => _sessionSystem is null ? Sys : AntiCheatPolicy.Effective(Config.Active.System, _anti.On);
    /// <summary>Anti-cheat compatibility holds RTSS and the rest off now (the quick panel says why its frame limit can't change).</summary>
    internal bool AntiCheatOn => _anti.On;
    /// <summary>The thread director's last snapshot (the phone's live view); null before the first.</summary>
    internal DirectorSnapshot? LastDirector { get; private set; }
    public bool Gamemode { get; private set; }
    public string Tooltip { get; private set; } = "KOS Engine";
    // For the status window (read from the tray's thread: plain values, a stale one is fine)
    public int RuleCount => _active.Count;
    /// <summary>The game that turned gamemode on; null when it is off or was turned on by hand.</summary>
    public string? GamemodeGame => Gamemode && _auto.TurnedOnByAuto ? _autoGame : null;
    /// <summary>The library id of the game that turned gamemode on; null when none (or it isn't a library game).</summary>
    public string? GamemodeLibraryId => Gamemode && _auto.TurnedOnByAuto && _game is { } g && _libraryPrograms.TryGetValue(GameList.Key(g), out var lg) ? lg.Id : null;
    public bool OverlayOn => _osd is not null;
    /// <summary>Wakes the loop (hotkey and tray menu).</summary>
    public AutoResetEvent Wake { get; } = new(false);
    /// <summary>Configuration reread (the gamemode hotkey may have changed). Called on the loop thread.</summary>
    public event Action? ConfigChanged;
    /// <summary>Gamemode turned on (true) or off, after Windows' own changes. Called on the loop thread.</summary>
    public event Action<bool>? GamemodeSwitched;
    /// <summary>Gamemode just turned on: the text of the tray notice (which profile, and why when it was automatic).</summary>
    public event Action<string>? GamemodeStarted;

    /// <summary>The tray notice when gamemode turns on: the active profile, and the game that turned it on (automatic gamemode).</summary>
    internal static string GamemodeOnText(string profile, string? automatic) => KosToolbox.Core.Text.Txt.EngGamemodeOnText(profile, automatic);
    /// <summary>A gamemode session's report was saved (gamemode off or engine exiting). Called on the loop thread.</summary>
    public event Action<GamemodeSession>? SessionEnded;
    /// <summary>The last session of a listed game (its name and summary), set before <see cref="SessionEnded"/>: the phone's session summary.</summary>
    public (string Game, GameSessionSummary Summary)? LastGameSession { get; private set; }

    public void RequestToggle()
    {
        _toggle = true;
        Wake.Set();
    }

    /// <summary>-1 none, 0 off, 1 on: set from another thread (the phone API), done at the next tick.</summary>
    int _wanted = -1;

    /// <summary>
    /// Gamemode on or off (not a toggle: two presses that arrive before the loop runs can't cancel each other); nothing happens when it
    /// already is. The loop wakes at once.
    /// </summary>
    public void RequestGamemode(bool on)
    {
        Interlocked.Exchange(ref _wanted, on ? 1 : 0);
        Wake.Set();
    }

    /// <summary>Whether the request (-1 none, 0 off, 1 on) changes gamemode: "on" while it is on does nothing, so two presses never cancel out.</summary>
    internal static bool Switches(int wanted, bool gamemode) => wanted >= 0 && (wanted == 1) != gamemode;

    /// <summary>The game list (any thread): whether a process name is a game, and its name to show.</summary>
    public bool IsGame(string processName) =>
        _games.IsGame(processName) || _libraryPrograms.ContainsKey(GameList.Key(processName)) && _games.Find(processName) is not { IsBlacklisted: true };
    public string GameLabel(string processName) =>
        _games.Find(processName)?.DisplayName is not { Length: > 0 } && _libraryPrograms.TryGetValue(GameList.Key(processName), out var g) ? g.Name : _games.Label(processName);

    // ---------- the game library ----------
    /// <summary>The engine's game library (null in tests that don't need it): a process running from a library game's folder counts as that game.</summary>
    public GameLibraryHost? Library { get; set; }
    /// <summary>Program name → library game, for the library's games that may turn gamemode on (not in LibraryOff); replaced whole, read by any thread.</summary>
    volatile Dictionary<string, LibraryGame> _libraryPrograms = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<LibraryGame>? _libraryUsed;
    string _libraryOffUsed = "";
    /// <summary>Processes already looked at (pid, start): each new one is looked up once, never again per tick.</summary>
    readonly Dictionary<int, long> _libraryChecked = new();
    readonly HashSet<int> _libraryAlive = new();
    readonly List<int> _libraryGone = new();

    /// <summary>The library's games that count for automatic gamemode, by program name.</summary>
    internal static Dictionary<string, LibraryGame> LibraryPrograms(IReadOnlyList<LibraryGame> games, IReadOnlyCollection<string>? off)
    {
        var map = new Dictionary<string, LibraryGame>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in games)
        {
            if (off is not null && off.Contains(g.Id)) continue;
            foreach (var p in g.Programs) if (!GameLibrary.IsHelper(p)) map.TryAdd(GameList.Key(p), g);
        }
        return map;
    }

    /// <summary>
    /// New processes of this session that the library doesn't know yet are looked up once: one running from a library game's folder (not a helper such
    /// as a crash reporter, not marked "never a game") becomes that game's program. With an empty library nothing is looked up.
    /// </summary>
    internal void LearnLibrary(IReadOnlyList<ProcessEntry> snapshot, Func<int, string?>? imagePath = null)
    {
        if (Library is not { } library) return;
        var games = library.Games;
        var off = Config.AutoGamemode.LibraryOff;
        var offKey = off is null ? "" : string.Join("|", off);
        if (!ReferenceEquals(games, _libraryUsed) || offKey != _libraryOffUsed)
        {
            _libraryPrograms = LibraryPrograms(games, off);
            (_libraryUsed, _libraryOffUsed) = (games, offKey);
        }
        if (games.Count == 0) { _libraryChecked.Clear(); return; }
        imagePath ??= ProcessControl.ImagePath;
        var added = false;
        foreach (var p in snapshot)
        {
            if (_libraryChecked.TryGetValue(p.Pid, out var created) && created == p.CreateTime) continue;
            added = true;
            _libraryChecked[p.Pid] = p.CreateTime;
            // a game from the game list is looked up too: as the library game's program the phone and the toolbox know which game it is
            if (p.SessionId != _session || p.Pid <= 4 || _libraryPrograms.ContainsKey(GameList.Key(p.Name)) || _games.Find(p.Name) is { IsBlacklisted: true } || GameLibrary.IsHelper(p.Name)) continue;
            if (imagePath(p.Pid) is not { } path || GameLibrary.Owner(games, path) is not { } game || off?.Contains(game.Id) == true) continue;
            if (library.Learn(game, p.Name, path)) _libraryUsed = null; // rebuilt from the library's new list at the next tick
            var map = new Dictionary<string, LibraryGame>(_libraryPrograms, StringComparer.OrdinalIgnoreCase) { [GameList.Key(p.Name)] = game };
            _libraryPrograms = map;
        }
        // a process that ended is forgotten only when the list changed (the same count with nothing new: nobody ended)
        if (!added && _libraryChecked.Count == snapshot.Count) return;
        _libraryAlive.Clear();
        foreach (var p in snapshot) _libraryAlive.Add(p.Pid);
        _libraryGone.Clear();
        foreach (var pid in _libraryChecked.Keys) if (!_libraryAlive.Contains(pid)) _libraryGone.Add(pid);
        foreach (var pid in _libraryGone) _libraryChecked.Remove(pid);
    }

    public void Tick()
    {
        ReloadIfChanged();
        if (_toggle) { _toggle = false; Toggle(); }
        if (Switches(Interlocked.Exchange(ref _wanted, -1), Gamemode)) Toggle();

        var snapshot = Snapshot.Take();
        var nowMs = Environment.TickCount64;
        _usage.Update(snapshot, nowMs, _topo.Cpus.Count);
        LearnLibrary(snapshot);
        Automatic(snapshot);
        TimerResolution.Sync(Config.Timer, Gamemode);
        if (Gamemode && _system is { KeepStopped.Count: > 0 } system) GamemodeSystem.Keep(system);
        var services = _active.Values.Any(r => r.Services.Count > 0) ? Services.ByProcess() : null;
        var alive = new Dictionary<int, long>(snapshot.Count);
        foreach (var p in snapshot) alive[p.Pid] = p.CreateTime;
        var aliveThreads = new HashSet<int>();
        var now = DateTime.UtcNow.ToFileTimeUtc();
        foreach (var p in snapshot)
        {
            if (!_active.TryGetValue(p.Name, out var rule))
            {
                if (!Inherit(p, alive, now) && _gameRule is not null && p.SessionId == _session && IsGame(p.Name)) ApplyGameCores(p);
                continue;
            }
            if (rule.IncludeChildren && rule.Action == RuleAction.Apply) _tree[p.Pid] = (p.CreateTime, rule);
            if (Waiting(rule, p.CreateTime, now)) continue;
            if (!(_seen.TryGetValue(p.Pid, out var created) && created == p.CreateTime))
            {
                _seen[p.Pid] = p.CreateTime;
                ApplyProcess(p, rule, services);
            }
            if (rule.Action == RuleAction.Apply && rule.Threads.Count > 0) ApplyThreads(p, rule, aliveThreads);
        }
        if (Gamemode && _system is { Background: true } background)
        {
            var byPid = new Dictionary<int, ProcessEntry>(snapshot.Count);
            foreach (var p in snapshot) byPid[p.Pid] = p;
            try { GamemodeSystem.Background(background, snapshot, alive, p => Throttleable(p, byPid)); }
            catch (Exception ex) { Log.Warn($"Gamemode: efficiency mode for background programs failed: {ex.Message}"); }
        }
        if (Gamemode && _system is { } restrain && Sys.RestrainBackground)
        {
            var byPid = new Dictionary<int, ProcessEntry>(snapshot.Count);
            foreach (var p in snapshot) byPid[p.Pid] = p;
            try { _restraint.Tick(restrain, snapshot, _usage, p => Throttleable(p, byPid) && !GamemodeSystem.NeverThrottled(p.Name), nowMs); }
            catch (Exception ex) { Log.Warn($"Gamemode: lowering busy background programs failed: {ex.Message}"); }
        }
        if (Gamemode && _system is { } directed)
        {
            try
            {
                if (Sys.ThreadDirector) Direct(directed, snapshot, nowMs);
                else _director.Stop(directed);
            }
            catch (Exception ex) { Log.Warn($"Thread director failed: {ex.Message}"); }
        }
        PublishDirector(nowMs);
        Compositor(snapshot, nowMs);
        SampleInterrupts(nowMs);
        _limiter.Tick(snapshot, p => _active.GetValueOrDefault(p.Name), _usage, nowMs);
        _extras.Tick(snapshot, p => p.SessionId == _session ? ExtrasRule(p) : null, Gamemode && Sys.PowerPlan);
        GameTimers(snapshot);
        if (Gamemode) Memory(snapshot, nowMs);
        Hold(snapshot);
        if (_recorder is not null && !Config.General.SessionReport)
        {
            _recorder.Dispose(); // turned off during the session: nothing saved
            _recorder = null;
            Log.Info("Session report: turned off; this session isn't recorded.");
        }
        if (Gamemode && _recorder is not null)
        {
            _recorder.Ping(Config.General.StutterPing ? Config.General.StutterPingHost : null);
            try { _recorder.Tick(snapshot, _usage, IsGame, GameLabel); }
            catch (Exception ex) { Log.Warn($"Session report: sampling failed: {ex.Message}"); }
        }
        SyncOsd(); // the setting can change during a session
        PruneTree(_tree, alive);
        Prune(_seen, alive.Keys.ToHashSet());
        Prune(_seenThreads, aliveThreads);
        foreach (var pid in _gameCores.Keys.Where(k => !alive.ContainsKey(k)).ToList()) _gameCores.Remove(pid);
        foreach (var pid in _modules.Keys.Where(k => !alive.ContainsKey(k)).ToList()) _modules.Remove(pid);

        var mode = KosToolbox.Core.Text.Txt.EngTooltipMode(Gamemode, _auto.TurnedOnByAuto ? _autoGame : null);
        var tip = $"KOS Engine\n{Current.Name} · Gamemode {mode}\nCPU {_load.CpuPercent():0}%";
        Tooltip = tip.Length > 127 ? tip[..127] : tip;
    }

    /// <summary>Programs the user chose to hold back during games, in the profile in use.</summary>
    internal void Hold(IReadOnlyList<ProcessEntry> snapshot)
    {
        if (Holder is not { } holder) return;
        try
        {
            if (!Gamemode)
            {
                if (_unreleased is null) return;
                var before = _unreleased.Held.Count;
                holder.Restore(_unreleased, snapshot); // tried again until it works
                if (_unreleased.Held.Count != before) GamemodeSystem.Forget(_unreleased);
                if (_unreleased.Held.Count == 0) _unreleased = null;
                return;
            }
            if (_heldRules.Count == 0 && _system is not { Held.Count: > 0 }) return;
            var state = _system ??= new(); // no other gamemode option is on
            var rules = _heldRules.Where(r => !IsGame(r.Exe));
            var tree = snapshot.Any(p => IsGame(p.Name)) ? GameTree(snapshot) : [];
            var front = Foreground();
            holder.Tick(state, snapshot, rules, tree, tree.Contains(front) || front == Environment.ProcessId, _session); // the engine's own panel over the game is still the game
        }
        catch (Exception ex) { Log.Warn($"Gamemode: holding programs back failed: {ex.Message}"); }
    }

    /// <summary>Tests: held programs that are only made up, and which window is in front.</summary>
    internal HeldPrograms? HeldBack { get; init; }
    internal Func<int> Foreground { get; init; } = Native.ForegroundPid;
    HeldPrograms? Holder => HeldBack ?? (SystemEffects ? HeldPrograms.Real : null);
    internal GamemodeSystemState? State => _system;
    List<ProcessRule> _heldRules = [];
    /// <summary>Programs a rule suspends with or without gamemode: its end doesn't resume them.</summary>
    HashSet<string> _suspendedAnyway = [];
    /// <summary>A gamemode that ended with programs Windows wouldn't resume yet.</summary>
    GamemodeSystemState? _unreleased;

    readonly CompositorMonitor _compositor = new();
    long _watchCheckMs = long.MinValue / 2;
    bool _compositorWatched, _compositorFailed;

    /// <summary>The compositor's health: read while gamemode is on or the Stability page is open; published only while the page is open.</summary>
    void Compositor(List<ProcessEntry> snapshot, long nowMs)
    {
        if (nowMs - _watchCheckMs >= CompositorMonitor.IntervalMs) (_watchCheckMs, _compositorWatched) = (nowMs, CompositorHealth.Watched(DateTime.UtcNow));
        try
        {
            if (_compositor.Tick(snapshot, _session, Gamemode || _compositorWatched, nowMs, Gamemode) is { } r && _compositorWatched)
                CompositorHealth.Publish(r);
            _compositorFailed = false;
        }
        catch (Exception ex)
        {
            if (!_compositorFailed) Log.Warn($"Compositor health: reading or publishing failed: {ex.Message}");
            _compositorFailed = true;
        }
    }

    /// <summary>The thread director's game: the one it has while it runs, else the busiest listed game of this session without a CPU rule of its own.</summary>
    void Direct(GamemodeSystemState state, List<ProcessEntry> snapshot, long nowMs)
    {
        var games = snapshot.Where(p => p.SessionId == _session && IsGame(p.Name)
                                        && !(_active.TryGetValue(p.Name, out var r) && (r.CpuSets is not null || r.Affinity is not null))).ToList();
        var game = games.Find(p => (p.Pid, p.CreateTime) == _director.Game) ?? games.MaxBy(p => _usage.Percent(p));
        var tree = game is null ? new HashSet<int>() : GameTree(snapshot);
        // Services and other users' programs stay as they are, as with the memory clean and the restraint.
        _director.Tick(state, Sys, snapshot, game,
            p => p.SessionId != _session || tree.Contains(p.Pid) || _active.ContainsKey(p.Name) || _tree.ContainsKey(p.Pid),
            (tid, created) => _seenThreads.TryGetValue(tid, out var c) && c == created, _interrupts, nowMs);
    }

    /// <summary>
    /// What the thread director does, for KOS Governor (DirectorChannel): once a second while it directs a game, once when it stops. The
    /// session's Director section follows the same snapshots. A failed write is logged once and retried every 30 s (DirectorChannel.Due).
    /// </summary>
    void PublishDirector(long nowMs)
    {
        var active = Gamemode && _system is not null && _director.Game is not null;
        if (!DirectorChannel.Due(active, _directorIdlePublished, _directorPublishFailed, _directorPublishedMs == long.MinValue ? long.MaxValue : nowMs - _directorPublishedMs)) return;
        var seconds = _directorPublishedMs == long.MinValue ? 0 : (nowMs - _directorPublishedMs) / 1000.0;
        _directorPublishedMs = nowMs;
        // Never lets anything out: the rest of the tick (limiter, timers, memory, sessions) must run whatever happens here, a refused
        // config folder (InvalidOperationException from PrepareDirectory) included.
        try
        {
            var snap = _director.Snapshot(_system);
            LastDirector = snap;
            if (Gamemode) _directorSummary.Observe(snap, seconds);
            DirectorChannel.Publish(snap);
            _directorIdlePublished = !snap.Active;
            _directorPublishFailed = false;
        }
        catch (Exception ex)
        {
            if (!_directorPublishFailed) Log.Warn($"Thread director: its state for KOS Governor couldn't be written (tried again every {DirectorChannel.RetryMs / 1000} s): {ex.Message}");
            _directorPublishFailed = true;
        }
    }
    bool _directorPublishFailed;

    /// <summary>Thread director: a 2 s interrupt trace at most once a minute, never in gamemode (the game's own load would steer the placement).</summary>
    void SampleInterrupts(long nowMs)
    {
        var s = Sys;
        if (Gamemode || !s.ThreadDirector || !s.AvoidInterrupts || _tracing || nowMs - _lastTraceMs < 60_000) return;
        _lastTraceMs = nowMs;
        _tracing = true;
        new Thread(() =>
        {
            try { _interrupts = EtwDriverTrace.Sample(TimeSpan.FromSeconds(2)); }
            catch (Exception ex)
            {
                if (!_traceFailed) Log.Warn($"Thread director: the interrupt trace failed (logged once): {ex.Message}");
                _traceFailed = true;
            }
            finally { _tracing = false; }
        }) { IsBackground = true, Name = "Interrupt trace" }.Start();
    }

    /// <summary>With a timer resolution mode on, listed games keep their own timer request in the background (once per start).</summary>
    void GameTimers(List<ProcessEntry> snapshot)
    {
        if (Config.Timer.Mode == TimerMode.Off) { _timerGames.Clear(); return; }
        var alive = new HashSet<(int, long)>();
        foreach (var p in snapshot)
        {
            if (p.SessionId != _session || !IsGame(p.Name)) continue;
            alive.Add((p.Pid, p.CreateTime));
            if (_timerGames.Add((p.Pid, p.CreateTime)) && !TimerResolution.KeepInBackground(p.Pid, p.CreateTime))
                Log.Warn($"{p.Name} (pid {p.Pid}) couldn't be told to keep its timer resolution in the background.");
        }
        _timerGames.RemoveWhere(k => !alive.Contains(k));
    }

    /// <summary>Gamemode's memory clean, after its delay, and the standby list purge when it grows past the limit.</summary>
    void Memory(List<ProcessEntry> snapshot, long nowMs)
    {
        var s = Sys;
        if (s.CleanMemory && !_memoryCleaned && nowMs - _gamemodeSinceMs >= Math.Max(0, s.CleanMemoryDelaySeconds) * 1000L)
        {
            _memoryCleaned = true;
            _lastPurgeMs = nowMs;
            var keep = GameTree(snapshot);
            GamemodeSystem.CleanMemory(snapshot, p => keep.Contains(p.Pid) || p.SessionId != _session); // services and other users stay
        }
        if (!s.PurgeStandby || nowMs - _lastPurgeMs < 60_000 || GamemodeSystem.MemoryLists() is not { } lists) return;
        if (lists.StandbyMb < s.PurgeStandbyMb || lists.FreeMb >= s.PurgeFreeMb) return;
        _lastPurgeMs = nowMs;
        GamemodeSystem.PurgeStandbyList($"standby {lists.StandbyMb:N0} MB, free {lists.FreeMb:N0} MB");
    }

    /// <summary>Listed games, everything they opened (at any depth) and what opened them (a launcher): left alone by the memory clean.</summary>
    internal HashSet<int> GameTree(IReadOnlyList<ProcessEntry> snapshot) => GameTree(snapshot, IsGame);

    internal static HashSet<int> GameTree(IReadOnlyList<ProcessEntry> snapshot, Func<string, bool> isGame)
    {
        var byPid = new Dictionary<int, ProcessEntry>(snapshot.Count);
        foreach (var p in snapshot) byPid[p.Pid] = p;
        var games = snapshot.Where(p => isGame(p.Name)).ToList();
        var set = games.Select(p => p.Pid).ToHashSet();
        for (var added = true; added;)
        {
            added = false;
            foreach (var p in snapshot)
                if (!set.Contains(p.Pid) && set.Contains(p.ParentPid) && byPid[p.ParentPid].CreateTime <= p.CreateTime && set.Add(p.Pid)) added = true;
        }
        foreach (var g in games)
            if (byPid.TryGetValue(g.ParentPid, out var parent) && parent.CreateTime <= g.CreateTime) set.Add(parent.Pid);
        return set;
    }

    static void Prune(Dictionary<int, long> seen, HashSet<int> alive)
    {
        foreach (var id in seen.Keys.Where(k => !alive.Contains(k)).ToList()) seen.Remove(id);
    }

    void ReloadIfChanged()
    {
        var stamp = ConfigStore.Stamp;
        if (_loaded && stamp == _stamp) return;
        _stamp = stamp;
        _loaded = true;
        GovernorConfig config;
        try { config = ConfigStore.Load(); }
        catch (Exception ex)
        {
            Log.Error("The configuration can't be read; the previous rules stay", ex);
            return;
        }
        Use(config);
    }

    /// <summary>A configuration just read (internal: tests hand one in without the config folder).</summary>
    internal void Use(GovernorConfig config)
    {
        Config = config;
        try { _games = new GameList(Config.AutoGamemode.Games); }
        catch (Exception ex) { Log.Error("The game list can't be read; automatic gamemode is off", ex); _games = new(Array.Empty<GameEntry>(), Array.Empty<GameEntry>()); }
        if (!Config.AutoGamemode.Enabled) _auto.Reset();
        if (_gameSettings is not null) ResolveSession(); // the game's profile by name in the configuration as it is now
        RefreshCompat();
        Rebuild();
        if (SystemEffects) KeepRtss();
        // The frame limit changed while gamemode is on (the quick panel): RTSS follows now, journaled like the rest.
        if (SystemEffects && Gamemode && _system is { } system && Sys.RtssFrameLimit != (int)(system.RtssLimitSet ?? 0))
            GamemodeSystem.Step("RTSS frame limit", () => GamemodeSystem.ChangeFrameLimit(system, Sys.RtssFrameLimit, () => Rtss.ReadLimit(), l => Rtss.WriteLimit(l), GamemodeSystem.Save));
        Log.Info($"Configuration loaded: profile \"{Current.Name}\", {_active.Count} rule(s){(Gamemode ? " with gamemode" : "")}, automatic gamemode {(Config.AutoGamemode.Enabled ? "on" : "off")}.");
        ConfigChanged?.Invoke();
    }

    /// <summary>
    /// Automatic gamemode: a listed game open in this Windows session turns it on; when the last one closes it turns off after the delay.
    /// Launchers and programs marked "never a game" don't count.
    /// </summary>
    internal void Automatic(List<ProcessEntry> snapshot)
    {
        var settings = Config.AutoGamemode;
        // With per-game settings the game that opened first decides; without, any listed game will do (the first found, as before).
        _game = !settings.Enabled ? null : settings.PerGame is { Count: > 0 } ? FirstOpened(snapshot, _session, IsGame)
            : snapshot.FirstOrDefault(p => p.SessionId == _session && IsGame(p.Name))?.Name;
        if (!settings.Enabled) return;
        switch (_auto.Next(_game is not null, Gamemode, DateTime.UtcNow, TimeSpan.FromSeconds(settings.OffDelaySeconds)))
        {
            case AutoGamemode.Step.TurnOn:
                _autoGame = GameLabel(_game!);
                _gameSettings = settings.SettingsFor(_game!);
                ResolveSession();
                SetGamemode(true, KosToolbox.Core.Text.Txt.EngAutoStarted(_autoGame, _game!, _gameSettings is null ? null : Current.Name));
                break;
            case AutoGamemode.Step.TurnOff:
                SetGamemode(false, $"no game open for {settings.OffDelaySeconds} s");
                _autoGame = null;
                break;
        }
    }

    /// <summary>The listed game of this session that started first (several open: that one's settings apply); null = none.</summary>
    internal static string? FirstOpened(IReadOnlyList<ProcessEntry> snapshot, int session, Func<string, bool> isGame)
    {
        ProcessEntry? first = null;
        foreach (var p in snapshot)
            if (p.SessionId == session && isGame(p.Name) && (first is null || p.CreateTime < first.CreateTime)) first = p;
        return first?.Name;
    }

    /// <summary>The rule whose power plan and screen mode apply while the program runs: its own, or the gamemode game's screen mode.</summary>
    internal ProcessRule? ExtrasRule(ProcessEntry p)
    {
        var rule = _active.GetValueOrDefault(p.Name);
        return _gameDisplay is { } game && rule?.DisplayMode is null && GameList.Key(p.Name).Equals(GameList.Key(game.Exe), StringComparison.OrdinalIgnoreCase) ? game : rule;
    }

    /// <summary>Profile rules; with gamemode, the "On Enable" ones on top (same program: the gamemode one wins).</summary>
    internal static Dictionary<string, ProcessRule> ActiveRules(Profile profile, bool gamemode)
    {
        var rules = new Dictionary<string, ProcessRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in profile.Rules) if (!r.UndoAtEnd) rules[r.Exe] = r;
        if (gamemode) foreach (var r in profile.OnEnable.Rules) if (!r.UndoAtEnd) rules[r.Exe] = r; // those are HeldPrograms'
        return rules;
    }

    void Rebuild()
    {
        var profile = Current;
        var all = ActiveRules(profile, Gamemode);
        _active = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (exe, r) in all)
        {
            var list = Gamemode && profile.OnEnable.Rules.Contains(r) ? profile.OnEnable.Rules : profile.Rules;
            if (Validation.RuleProblem(r, list, Config.Masks, _topo) is { } problem) Log.Warn($"Rule {exe} ignored: {problem}");
            else _active[exe] = r;
        }
        _suspendedAnyway = !Gamemode ? [] : ActiveRules(Config.Active, false).Values.Where(r => r.Action == RuleAction.Suspend && Validation.RuleProblem(r, Config.Active.Rules, Config.Masks, _topo) is null)
            .Select(r => r.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A rule for always, new during the game, takes the program over. The journal can keep it: after a crash that rule suspends it again.
        _system?.Held.RemoveAll(h => h.UntilEnd && _suspendedAnyway.Contains(h.Exe));
        _heldRules = !Gamemode ? [] : profile.OnEnable.Rules.Where(r => r.UndoAtEnd && Validation.RuleProblem(r, profile.OnEnable.Rules, Config.Masks, _topo) is null).ToList();
        var system = Sys;
        _gameRule = null;
        if (Gamemode && system.GameCores)
        {
            if (Validation.GameCoresProblem(system.GameCoresSpec, Config.Masks, _topo) is { } problem) Log.Warn($"Gamemode: {problem}");
            else _gameRule = new ProcessRule { Exe = "games", CpuSets = system.GameCoresSpec };
        }
        _gameDisplay = null;
        if (Gamemode && _gameSettings is { DisplayMode: { } mode } g)
        {
            var exe = GameList.Key(g.Name) + ".exe";
            if (_active.GetValueOrDefault(exe) is { DisplayMode: not null }) Log.Info($"Gamemode: {exe} has a rule with its own screen mode; that one is used.");
            else _gameDisplay = new ProcessRule { Exe = exe, DisplayMode = mode, PowerPlan = _active.GetValueOrDefault(exe)?.PowerPlan };
        }
        _seen.Clear();
        _seenThreads.Clear();
        _tree.Clear();
    }

    /// <summary>
    /// A program without a rule of its own, opened by one whose rule includes the programs it opens (or by one of those), gets
    /// that rule's process settings once per start.
    /// shortcut: a parent that opens a program and closes between two ticks isn't seen, so that program isn't covered. And when a
    /// recorded parent closes, its pid is reused, and the new process opens a program and closes, all between two ticks, that
    /// program is covered by mistake.
    /// </summary>
    /// <returns>Whether the program is covered by a parent's rule (even if that rule is still waiting its delay).</returns>
    bool Inherit(ProcessEntry p, Dictionary<int, long> alive, long now)
    {
        if (!_tree.TryGetValue(p.ParentPid, out var parent) || !Opened(parent.Create, p, alive)) return false;
        _tree[p.Pid] = (p.CreateTime, parent.Rule);
        if (Waiting(parent.Rule, p.CreateTime, now) || _seen.TryGetValue(p.Pid, out var created) && created == p.CreateTime) return true;
        _seen[p.Pid] = p.CreateTime;
        if (!parent.Rule.IsEmpty) Report(p, $"{parent.Rule.Exe} (opened {p.Name})", ProcessControl.Apply(p.Pid, parent.Rule, Config.Masks, _topo, p.CreateTime));
        return true;
    }

    /// <summary>
    /// The rule's delay since the program started (FILETIME, like the snapshot) hasn't passed yet. Checked every interval, so the rule
    /// applies up to one interval after the delay.
    /// </summary>
    internal static bool Waiting(ProcessRule rule, long created, long now) => rule.DelaySeconds > 0 && now - created < rule.DelaySeconds * TimeSpan.TicksPerSecond;

    /// <summary>Gamemode cores, once per start, for a listed game without a rule of its own.</summary>
    void ApplyGameCores(ProcessEntry p)
    {
        if (_seen.TryGetValue(p.Pid, out var created) && created == p.CreateTime) return;
        _seen[p.Pid] = p.CreateTime;
        _gameCores[p.Pid] = p.CreateTime;
        Report(p, $"gamemode cores ({p.Name})", ProcessControl.Apply(p.Pid, _gameRule!, Config.Masks, _topo, p.CreateTime));
    }

    /// <summary>
    /// Can go into efficiency mode in the background: a program of this session at normal priority or lower (audio and capture programs
    /// often raise theirs), not a game or something a game opened, without a rule of its own or from the program that opened it.
    /// </summary>
    internal bool Throttleable(ProcessEntry p, Dictionary<int, ProcessEntry> byPid) =>
        p.SessionId == _session && p.BasePriority <= 8 && !IsGame(p.Name) && !_active.ContainsKey(p.Name) && !_tree.ContainsKey(p.Pid) && !_heldRules.Any(r => r.Exe.Equals(p.Name, StringComparison.OrdinalIgnoreCase))
        && !(byPid.TryGetValue(p.ParentPid, out var parent) && parent.CreateTime <= p.CreateTime && IsGame(parent.Name));

    /// <summary>
    /// After a tick, drops the recorded processes that closed or whose pid now belongs to another process. Run after the loop, so a
    /// parent that closed since the last tick still passed its rule on to what it opened.
    /// </summary>
    internal static void PruneTree(Dictionary<int, (long Create, ProcessRule Rule)> tree, IReadOnlyDictionary<int, long> alive)
    {
        foreach (var pid in tree.Where(e => !alive.TryGetValue(e.Key, out var now) || now != e.Value.Create).Select(e => e.Key).ToList()) tree.Remove(pid);
    }

    /// <summary>The recorded parent (started at <paramref name="parentCreate"/>) opened <paramref name="child"/>: it started first and its
    /// pid, if still in use, wasn't reused by another process.</summary>
    internal static bool Opened(long parentCreate, ProcessEntry child, IReadOnlyDictionary<int, long> alive) =>
        parentCreate <= child.CreateTime && (!alive.TryGetValue(child.ParentPid, out var now) || now == parentCreate);

    /// <summary>Hotkey, tray or interface: the user takes over (automatic mode doesn't turn off what the user turned on or turn back on what the user turned off).</summary>
    void Toggle()
    {
        SetGamemode(!Gamemode, null);
        _auto.Manual(Gamemode, _game is not null);
        _autoGame = null;
    }

    /// <param name="automatic">Reason when it was automatic gamemode; null = by the user.</param>
    void SetGamemode(bool on, string? automatic)
    {
        Gamemode = on;
        var profile = Current;
        Log.Info($"Gamemode {(Gamemode ? "on" : "off")} (profile \"{profile.Name}\"{(automatic is null ? "" : $", automatic: {automatic}")}).");
        if (Gamemode) RefreshCompat(); // read again at each gamemode start (and at every configuration reload, a mid-session change included)
        if (SystemEffects) SwitchSystem(profile, automatic);
        if (!Gamemode && _gameSettings is not null)
        {
            // The game's profile ends with gamemode: back to the active one before the rules are rebuilt (and the anti-cheat view with it)
            _gameSettings = null;
            ResolveSession();
            RefreshCompat();
        }
        Rebuild();
    }

    /// <summary>What a gamemode switch changes outside the engine's own state: Windows, the named event, RTSS, the session report, programs.</summary>
    void SwitchSystem(Profile profile, string? automatic)
    {
        // The notice first: the changes below take a moment (about 2 s in a VM), and the press should answer at once.
        if (Gamemode) GamemodeStarted?.Invoke(GamemodeOnText(profile.Name, automatic));
        if (Gamemode)
        {
            _gamemodeFlag ??= new EventWaitHandle(false, EventResetMode.ManualReset, Names.GamemodeOn);
            // Windows changes (plan, services, transparency...): the previous state is saved so it can be undone.
            if (_system is null) _system = GamemodeSystem.Apply(Sys);
            TakeUnreleased();
            _directorSummary = new DirectorSummary();
            _directorIdlePublished = false;
            try { if (Config.General.SessionReport) _recorder ??= new SessionRecorder(profile.Name, stutters: () => new StutterWatch()); }
            catch (Exception ex) { Log.Warn($"Session report: recording didn't start: {ex.Message}"); }
            _gamemodeSinceMs = Environment.TickCount64;
            _memoryCleaned = false;
            if (Sys.KeepAwake) { KeepAwake.Set(true); Log.Info("Gamemode: the PC and the screen stay awake."); }
            if (Sys.DwmMmcss) SetDwmMmcss(true);
            if (Sys.LowLatencyAudio)
            {
                _audio = true;
                try { LowLatencyAudio.Start(); }
                catch (Exception ex) { Log.Warn($"Gamemode: low-latency audio failed: {ex.Message}"); }
            }
        }
        else
        {
            _gamemodeFlag?.Dispose();
            _gamemodeFlag = null;
            KeepAwake.Set(false);
            SetDwmMmcss(false);
            StopAudio();
            RestoreSystem();
            ResetGameCores();
            // "On Disable": once, on the programs open now.
            var once = profile.OnDisable.Rules.Where(r => !r.UndoAtEnd && Validation.RuleProblem(r, profile.OnDisable.Rules, Config.Masks, _topo) is null)
                .ToDictionary(r => r.Exe, StringComparer.OrdinalIgnoreCase);
            if (once.Count > 0)
            {
                var services = once.Values.Any(r => r.Services.Count > 0) ? Services.ByProcess() : null;
                foreach (var p in Snapshot.Take())
                    if (once.TryGetValue(p.Name, out var r)) ApplyProcess(p, r, services);
            }
        }
        SyncOsd();
        if (Gamemode) KeepRtss();
        GamemodeSwitched?.Invoke(Gamemode);
        if (!Gamemode) EndSession(); // after everything is undone: the log read and the file write don't delay the restore
        // The session report and the OSD kept NVML open during gamemode: nothing reads it anymore (~20 MB back).
        if (!Gamemode) GpuTuner.ReleaseNvml();
        // Programs: always on a manual switch; on an automatic one only if the profile asks (opening programs by itself can surprise).
        foreach (var s in automatic is null || profile.AutoOpensPrograms ? (Gamemode ? profile.OnEnable : profile.OnDisable).Start : new List<StartEntry>())
        {
            try { UserLaunch.Start(s); }
            catch (Exception ex) { Log.Warn($"Gamemode: {s.Path} wasn't started: {ex.Message}"); }
        }
    }

    /// <summary>Games still open go back to all cores (a rule of their own, if any, is applied again after the rebuild).</summary>
    void ResetGameCores()
    {
        if (_gameCores.Count == 0) return;
        var all = new ProcessRule { Exe = "games", CpuSets = CpuSpec.All };
        foreach (var p in Snapshot.Take())
            if (_gameCores.TryGetValue(p.Pid, out var created) && created == p.CreateTime)
                Report(p, $"gamemode cores undone ({p.Name})", ProcessControl.Apply(p.Pid, all, Config.Masks, _topo, p.CreateTime));
        _gameCores.Clear();
    }

    void SetDwmMmcss(bool on)
    {
        if (on == _dwmMmcss) return;
        _dwmMmcss = on;
        var hr = Native.DwmEnableMMCSS(on ? 1 : 0);
        if (hr < 0) Log.Warn($"Gamemode: DWM MMCSS {(on ? "on" : "off")} failed (0x{hr:X8}).");
        else if (on && Mmcss.Problem() is { } why) Log.Warn($"Gamemode: DWM was put in the MMCSS class, but it has no effect: {why} (Tweaks page in KOS Toolbox).");
        else Log.Info($"Gamemode: DWM {(on ? "in" : "out of")} the MMCSS scheduling class.");
    }

    /// <summary>Reads the switch and rebuilds <see cref="Sys"/>; logs what it skips once per change (the rules for a program's own priority and CPU sets stay).</summary>
    void RefreshCompat() => _anti.Refresh(AntiCheatCompat.IsOn, _sessionSystem ?? Config.Active.System, m => Log.Info(m), m => Log.Warn(m)); // never throws: a failed read counts as on

    /// <summary>"Keep RTSS running": starts it when it isn't (once per trigger: closing it by hand isn't fought every second).</summary>
    void KeepRtss()
    {
        if (!Sys.RtssKeepRunning) return;
        try
        {
            if (Rtss.EnsureRunning() is { } why) Log.Warn($"RTSS wasn't started: {why}.");
        }
        catch (Exception ex) { Log.Warn($"RTSS wasn't started: {ex.Message}"); }
    }

    /// <summary>The RTSS on-screen display runs while gamemode is on and the active profile asks for it.</summary>
    void SyncOsd()
    {
        var want = Gamemode && Sys.RtssOsd;
        if (want == (_osd is not null)) return;
        if (want)
        {
            try { _osd = new RtssOsd(() => Sys.RtssOsdItems, () => (Sys.RtssOsdCompact, Sys.RtssOsdColor, Sys.RtssOsdStyle)); }
            catch (Exception ex) { Log.Warn($"RTSS on-screen display didn't start: {ex.Message}"); }
            return;
        }
        _osd!.Dispose();
        _osd = null;
    }

    void StopAudio()
    {
        if (!_audio) return;
        _audio = false;
        try { LowLatencyAudio.Stop(); }
        catch (Exception ex) { Log.Warn($"Gamemode: turning low-latency audio off failed: {ex.Message}"); }
    }

    internal void RestoreSystem(IReadOnlyList<ProcessEntry>? running = null)
    {
        _director.Reset();
        if (_system is null) return;
        GamemodeSystem.Restore(_system, Holder ?? HeldPrograms.Real, running);
        if (_system.Held.Count > 0) _unreleased = _system;
        _system = null;
    }

    /// <summary>A new gamemode carries on with what the last one couldn't put back: its journal takes the place of the old one.</summary>
    internal void TakeUnreleased()
    {
        if (_unreleased is not { } left) return;
        (_system ??= new()).Held.AddRange(left.Held);
        _unreleased = null;
        GamemodeSystem.Save(_system); // the new gamemode's journal was written without them
    }

    /// <summary>Saves the running session's report (once). At exit the host calls it last: nothing that must be put back waits for it.</summary>
    public void EndSession()
    {
        if (_recorder is not { } recorder) return;
        _recorder = null;
        try
        {
            var report = recorder.Finish();
            if (_directorSummary.Section() is { } director) report.Sections.Add(director);
            GamemodeSessions.Add(report);
            Log.Info($"Gamemode session report saved: {report.Summary}");
            LastGameSession = null; // a session without a listed game has none
            if (recorder.Summary(report.End, GameHistory.DriverVersion(recorder.GpuName), GameHistory.WindowsBuild()) is { } summary)
            {
                GameHistory.Record(recorder.Program!, summary);
                LastGameSession = (report.Game ?? recorder.Program!, summary);
            }
            SessionEnded?.Invoke(report);
        }
        catch (Exception ex) { Log.Warn($"Session report: saving failed: {ex.Message}"); }
        finally { recorder.Dispose(); }
    }

    /// <summary>Engine exiting (Exit in the tray): undoes the Windows changes of a gamemode still on.</summary>
    public void Shutdown()
    {
        // The OSD goes last: its Dispose waits for a running update, which a driver reset can hold.
        try { KeepAwake.Set(false); SetDwmMmcss(false); StopAudio(); RestoreSystem(); ResetGameCores(); EtwDriverTrace.Close(); _osd?.Dispose(); _osd = null; }
        catch (Exception ex) { Log.Error("Restoring gamemode's system changes at exit failed", ex); }
        try { _limiter.Release(); _extras.Release(); TimerResolution.Release(); }
        catch (Exception ex) { Log.Error("Undoing the rules' CPU limits, power plan, screen mode or timer resolution at exit failed", ex); }
    }

    internal void ApplyProcess(ProcessEntry p, ProcessRule rule, Dictionary<int, List<HostedService>>? services)
    {
        // Already suspended (rule reapplied after rereading the configuration): suspending again would add another suspension.
        if (!(rule.Action == RuleAction.Suspend && p.Suspended) && !rule.IsEmpty)
            Report(p, rule.Exe, rule.Action == RuleAction.Suspend && Gamemode && !_suspendedAnyway.Contains(p.Name) && Holder is { } holder
                ? holder.SuspendUntilEnd(_system ??= new(), p) // back when gamemode ends; one suspended before it isn't touched, then or now
                : ProcessControl.Apply(p.Pid, rule, Config.Masks, _topo, p.CreateTime));
        if (rule.Services.Count == 0 || services?.TryGetValue(p.Pid, out var hosted) != true) return;
        foreach (var s in rule.Services)
            if (!s.IsEmpty && hosted!.Any(h => h.Name.Equals(s.Service, StringComparison.OrdinalIgnoreCase)))
                Report(p, $"{rule.Exe} ({s.Service})", ProcessControl.Apply(p.Pid, s, Config.Masks, _topo, p.CreateTime));
    }

    static void Report(ProcessEntry p, string what, List<string> errors)
    {
        if (errors.Count == 0) Log.Info($"Rule {what} applied to pid {p.Pid}.");
        else Log.Warn($"Rule {what} on pid {p.Pid}: {string.Join("; ", errors)}");
    }

    void ApplyThreads(ProcessEntry p, ProcessRule rule, HashSet<int> aliveThreads)
    {
        var needModule = rule.Threads.Any(t => !string.IsNullOrWhiteSpace(t.Module));
        var needDescription = rule.Threads.Any(t => !string.IsNullOrWhiteSpace(t.Description));
        var applied = 0;
        var errors = new HashSet<string>();
        ulong? processAffinity = null;
        var refreshed = false;
        foreach (var t in p.Threads)
        {
            aliveThreads.Add(t.Tid);
            if (_seenThreads.TryGetValue(t.Tid, out var created) && created == t.CreateTime) continue;
            var description = needDescription ? ThreadControl.Description(t.Tid) : null;
            string? module = null;
            if (needModule)
            {
                var start = ThreadControl.StartAddress(t.Tid);
                module = Modules(p, refresh: false).Find(start);
                if (module is null && !refreshed) { refreshed = true; module = Modules(p, refresh: true).Find(start); }
            }
            if (rule.Threads.FirstOrDefault(r => Matches(r, description, module)) is not { } tr) continue;
            _seenThreads[t.Tid] = t.CreateTime;
            if (tr.IsEmpty) continue;
            processAffinity ??= ProcessControl.Read(p.Pid, false, _topo).Affinity ?? 0;
            foreach (var e in ThreadControl.Apply(t.Tid, t.CreateTime, tr,processAffinity.Value, Config.Masks, _topo)) errors.Add(e);
            applied++;
        }
        if (applied > 0) Log.Info($"Thread rules of {rule.Exe} applied to {applied} thread(s) of pid {p.Pid}{(errors.Count > 0 ? ": " + string.Join("; ", errors) : ".")}");
    }

    ModuleMap Modules(ProcessEntry p, bool refresh)
    {
        if (!refresh && _modules.TryGetValue(p.Pid, out var m) && m.Create == p.CreateTime) return m.Map;
        var map = ModuleMap.Read(p.Pid);
        _modules[p.Pid] = (p.CreateTime, map);
        return map;
    }

    /// <summary>Description and module of the rule (the ones filled in) must match; * matches any text.</summary>
    internal static bool Matches(ThreadRule r, string? description, string? module) =>
        (string.IsNullOrWhiteSpace(r.Description) || Glob(r.Description, description))
        && (string.IsNullOrWhiteSpace(r.Module) || Glob(r.Module, module))
        && !(string.IsNullOrWhiteSpace(r.Description) && string.IsNullOrWhiteSpace(r.Module));

    internal static bool Glob(string pattern, string? text) =>
        text is not null && (pattern.Contains('*')
            ? Regex.IsMatch(text, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            : pattern.Equals(text, StringComparison.OrdinalIgnoreCase));
}
