using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Latency;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// Watches a game's frame times during gamemode and, when it stutters, looks at what else was happening (<see cref="StutterEvidence"/>). A
/// thread of its own, because the engine's own look (every 1 to 3 seconds) is too slow for a stutter. Only reads: Present events, interrupts
/// and disk through ETW (<see cref="StutterTrace"/>), the process list four times a second, the card, CPU and memory once a second, and, when
/// the user turned it on, a ping. Only what surrounds a stutter is kept. Costs measured in governor/README.md.
/// </summary>
internal sealed class StutterWatch : IDisposable
{
    const int StepMs = 50, FocusMs = 100, ProgramsMs = 250, SecondMs = 1000, PingMs = 250, PingTimeoutMs = 500;
    /// <summary>The ring is read at most this often: a game that stutters all the time isn't slowed further by asking why.</summary>
    const double ReadEveryMs = 5000;
    /// <summary>In front this long without a DXGI frame: the graphics kernel is asked instead (Vulkan, OpenGL, Direct3D 9).</summary>
    const double KernelAfterMs = 10_000;
    /// <summary>Less of the game than this (a launcher's window) isn't enough to say it didn't stutter.</summary>
    const double MinJudgedMs = 10_000;
    internal const int MaxInterrupters = 8;

    readonly StutterTrace _trace;
    readonly StutterFinder _finder = new();
    readonly StutterEvidence _evidence = new();
    readonly StutterLog _log = new();
    readonly List<FoundStutter> _waiting = new();
    readonly ManualResetEventSlim _stop = new();
    /// <summary>The watch's thread is done with what the report is made of (closing the trace may still take a moment).</summary>
    readonly ManualResetEventSlim _done = new();
    readonly object _dropGate = new();
    readonly double _startMs = StutterTrace.Now;
    readonly DateTime _start = DateTime.Now;
    readonly string? _bus;
    readonly CpuSensors? _cpuSensors;
    readonly Pdh? _pdh;
    readonly IntPtr _pagesIn;
    readonly SystemLoad _load = new();
    volatile string? _pingHost;
    bool _pinged;
    readonly List<Probe> _probes = new();
    volatile bool _routerAnswered, _hostAnswered;
    volatile bool _failed;
    volatile HashSet<int> _tree = new();
    volatile int _pid;

    // Only the watch's thread:
    int _followed;
    bool _sawGame;
    HashSet<int> _gameThreads = new();
    bool _cursor;
    ulong _chain;
    double _frontSince = double.NaN, _lastRead = double.NegativeInfinity;
    long _lost;
    IReadOnlyList<ProcessEntry> _snapshot = [];
    double _snapshotAt;
    readonly LookSchedule _look = new();
    int _looks;
    double _lookedSeconds;
    readonly Dictionary<int, int> _owners = new();
    readonly Dictionary<int, ProcessEntry> _met = new();
    readonly Dictionary<string, Interrupter> _interrupters = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="folder">Where the ring's file is for a moment; null = the engine's administrators-only folder.</param>
    public StutterWatch(string? folder = null)
    {
        _trace = new StutterTrace(folder);
        try { _bus = GpuTuner.FirstLight()?.BusId; } catch (Exception ex) { Log.Warn($"Stutters: the card isn't watched ({ex.Message})."); }
        if (PawnIo.InstallFolder is not null)
            try { _cpuSensors = CpuSensors.Open(); } catch (Exception ex) { Log.Warn($"Stutters: the CPU's heat isn't watched ({ex.Message})."); }
        try { _pdh = new Pdh(); _pagesIn = _pdh.Add(@"\Memory\Pages Input/sec"); _pdh.Collect(); }
        catch (Exception ex) { Log.Warn($"Stutters: paging isn't watched ({ex.Message})."); }
        // This thread owns the trace, the counters and the sensors: it closes them itself, however late it ends.
        Run("Stutter watch", () =>
        {
            try { Loop(); if (_look.Looking) _trace.EndSwitches(read: false); if (_waiting.Count > 0) Judge(StutterTrace.Now); }
            catch { _failed = true; throw; }
            finally { _done.Set(); _trace.Dispose(); _cpuSensors?.Dispose(); _pdh?.Dispose(); }
        });
    }

    /// <summary>The engine's tick: the address to ping while a game is open, or null for no ping. It can change during a session.</summary>
    public void Ping(string? host)
    {
        _pingHost = host;
        if (host is null || _pinged) return;
        _pinged = true;
        Run("Stutter ping: router", () => Pings(_ => "", _ => PingTest.Gateways().FirstOrDefault()));
        Run("Stutter ping: internet", () => Pings(h => h, h => PingTest.ResolveAsync(h, CancellationToken.None).GetAwaiter().GetResult()));
    }

    static void Run(string name, Action body)
    {
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { Log.Warn($"{name}: stopped ({ex.Message})."); }
        }) { IsBackground = true, Name = name };
        t.Start();
    }

    /// <summary>The engine's tick: the game's process (0 = closed), and it with its launcher and what they opened.</summary>
    public void Game(int pid, HashSet<int> tree) { _tree = tree; _pid = pid; }

    /// <summary>A device or network link the engine saw missing: it dropped some time since its last look.</summary>
    public void Dropped(string name, double withinMs, bool link)
    {
        var now = StutterTrace.Now;
        lock (_dropGate) _log.Dropped(now - withinMs, now, name, link);
    }

    void Loop()
    {
        double focus = 0, programs = 0, second = 0;
        while (!_stop.Wait(StepMs))
        {
            var now = StutterTrace.Now;
            if (_pid is var pid && pid != _followed)
            {
                if (_waiting.Count > 0) Judge(now); // of the game that closed
                Follow(pid, kernel: false, now);
            }
            if (_followed == 0) continue;
            if (now - focus >= FocusMs) { focus = now; Focus(now); }
            if (now - programs >= ProgramsMs) { programs = now; Programs(now); }
            Look(now);
            if (now - second < SecondMs) continue;
            second = now;
            Pc(now);
            Frames(now);
            _evidence.Trim(now);
        }
    }

    void Follow(int pid, bool kernel, double now)
    {
        _followed = pid;
        _sawGame |= pid != 0;
        _trace.Follow(pid, kernel);
        _finder.Restart(now);
        _chain = 0;
        _frontSince = double.NaN;
        if (kernel) Log.Info("Stutters: the game's frames are read from the graphics kernel (it doesn't use Direct3D 10 or later).");
    }

    /// <summary>The game out of front (alt-tab), or the pointer appearing or going (a menu): what happens then is no stutter.</summary>
    void Focus(double now)
    {
        if (!_tree.Contains(Native.ForegroundPid())) { _finder.Disturb(now); _frontSince = double.NaN; return; }
        if (double.IsNaN(_frontSince)) _frontSince = now;
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref info)) return;
        var shown = (info.Flags & 1) != 0;
        if (shown != _cursor) _finder.Disturb(now);
        _cursor = shown;
    }

    void Programs(double now)
    {
        var (before, from) = (_snapshot, _snapshotAt);
        (_snapshot, _snapshotAt) = (Snapshot.Take(), now);
        if (_snapshot.FirstOrDefault(p => p.Pid == _followed) is { } game) _gameThreads = game.Threads.Select(t => t.Tid).ToHashSet();
        var total = _load.CpuPercent();
        if (before.Count == 0) return;
        _evidence.Cpu.Add(new(from, now, total, Busiest(before, _snapshot, (now - from) * Environment.ProcessorCount, _tree)));
    }

    /// <summary>The programs outside the game with the most CPU between two lists (same name added up), as a share of the whole PC.</summary>
    internal static List<(string Name, double Percent)> Busiest(IReadOnlyList<ProcessEntry> before, IReadOnlyList<ProcessEntry> after, double cpuMs, HashSet<int> tree)
    {
        var was = new Dictionary<(int, long), long>(before.Count);
        foreach (var p in before) was[(p.Pid, p.CreateTime)] = p.CpuTime;
        var used = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in after)
            if (p.Pid != 0 && !tree.Contains(p.Pid) && p.CpuTime - was.GetValueOrDefault((p.Pid, p.CreateTime)) is > 0 and var time)
                used[p.Name] = used.GetValueOrDefault(p.Name) + time / 10_000.0 / cpuMs * 100;
        return used.OrderByDescending(u => u.Value).Take(3).Select(u => (u.Key, u.Value)).ToList();
    }

    /// <summary>A few seconds of thread switches, only while the game stays in front: elsewhere the answer isn't about playing.</summary>
    void Look(double now)
    {
        var next = _look.Next(now, _frontSince);
        if (next == LookStep.Start && !_trace.StartSwitches()) _look.GiveUp();
        if (next is LookStep.Wait or LookStep.Read or LookStep.Discard)
        {
            foreach (var p in _snapshot)
            {
                _met[p.Pid] = p; // also one that closes before the end
                foreach (var t in p.Threads) _owners[t.Tid] = p.Pid;
            }
            if (next == LookStep.Wait) return;
            var switches = _trace.EndSwitches(read: next == LookStep.Read);
            if (next == LookStep.Read) Interrupted(switches);
            _owners.Clear();
            _met.Clear();
        }
    }

    void Interrupted(List<Switch> switches)
    {
        var (by, seconds) = Interruptions.Count(switches, _owners, _followed);
        if (seconds <= 0) return;
        _looks++;
        _lookedSeconds += seconds;
        foreach (var (pid, (ms, times)) in by)
        {
            if (!_met.TryGetValue(pid, out var p)) continue;
            if (!_interrupters.TryGetValue(p.Name, out var i))
            {
                var path = ProcessControl.ImagePath(pid);
                _interrupters[p.Name] = i = new() { Exe = p.Name, Title = Title(path), Kind = Interruptions.KindOf(p.Name, path, _tree.Contains(pid), p.SessionId == Session, ProcessControl.HasUiAccess(pid)) };
            }
            i.Ms += ms;
            i.Times += times;
        }
    }

    static readonly int Session = System.Diagnostics.Process.GetCurrentProcess().SessionId;

    static string Title(string? path)
    {
        if (path is null) return "";
        try { return System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; } // its name is enough
    }

    /// <summary>Who took the processor from the game, after <see cref="Finish"/>; null when there was no look (a short session).</summary>
    public SessionInterrupters? Interrupters() => !_done.IsSet || _looks == 0 ? null : Top(_looks, _lookedSeconds, _interrupters.Values);

    internal static SessionInterrupters Top(int looks, double seconds, IEnumerable<Interrupter> all) => new()
    {
        Samples = looks, Seconds = Math.Round(seconds, 1),
        List = all.Where(i => i.Ms >= seconds * 0.05).OrderByDescending(i => i.Ms).Take(MaxInterrupters).ToList(), // below 0.05 ms a second there is nothing to win
    };

    void Pc(double now)
    {
        GpuSensors? gpu = null;
        try { if (_bus is not null) gpu = GpuTuner.ReadSensorsLight(_bus); } catch (Exception) { } // a driver reset makes the card unreadable for a moment
        bool? hot = null;
        try { hot = _cpuSensors?.Read().ThermalThrottling; } catch (Exception) { } // not read this second: null, never evidence
        double pages = 0;
        if (_pdh is not null && _pagesIn != IntPtr.Zero) { _pdh.Collect(); pages = _pdh.Values(_pagesIn).Values.FirstOrDefault(); }
        var m = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        var read = Native.GlobalMemoryStatusEx(ref m) && m.TotalPhys > 0;
        _evidence.Pc.Add(new(now, gpu?.ThrottleReasons, gpu?.GraphicsMhz, gpu?.GpuLoad, hot, read ? 100.0 * m.AvailPhys / m.TotalPhys : 100, read ? m.AvailPhys / 1048576.0 : 0, pages));
    }

    void Frames(double now)
    {
        var frames = _trace.TakeFrames();
        if (_trace.Kernel && frames.Keys.Any(k => k != 0)) { Follow(_followed, kernel: false, now); return; } // DXGI after all: it was only slow to start
        if (frames.Count == 0)
        {
            if (!_trace.Kernel && _chain == 0 && now - _frontSince >= KernelAfterMs) Follow(_followed, kernel: true, now);
        }
        else
        {
            // A game can have more than one swap chain (a launcher window, an overlay): the busiest one is the game, and stays it until clearly beaten.
            var (chain, times) = frames.MaxBy(f => f.Value.Count);
            if (chain != _chain && frames.GetValueOrDefault(_chain) is { } mine && mine.Count * 2 >= times.Count) (chain, times) = (_chain, mine);
            if (chain != _chain) { _chain = chain; _finder.Restart(now); }
            foreach (var t in times) _finder.Add(t);
        }
        var lost = _trace.Lost();
        if (lost != _lost) { _lost = lost; _finder.Disturb(now); _finder.Disturb(now - SecondMs); }
        _waiting.AddRange(_finder.Take(now));
        if (_waiting.Count == 0 || now - _lastRead < ReadEveryMs) return;
        Judge(now);
    }

    void Judge(double now)
    {
        _lastRead = now;
        try { _trace.Read(_evidence, _gameThreads); }
        catch (Exception ex) { Log.Warn($"Stutters: the interrupts and disk around a stutter couldn't be read ({ex.Message})."); }
        lock (_probes) { _evidence.Probes.AddRange(_probes); _probes.Clear(); }
        foreach (var s in _waiting)
        {
            var reasons = _evidence.Judge(s);
            lock (_dropGate) _log.Add(s, reasons);
        }
        _waiting.Clear();
        (_evidence.Routines, _evidence.Disk) = (new(), new()); // read again at the next one: tens of thousands of them, not kept meanwhile
    }

    /// <summary>One echo every <see cref="PingMs"/> while a game is open and the option is on.</summary>
    void Pings(Func<string, string> name, Func<string, IPAddress?> find)
    {
        using var ping = new Ping();
        IPAddress? address = null;
        string? of = null;
        while (!_stop.Wait(address is null ? 5000 : PingMs))
        {
            if (_pid == 0 || _pingHost is not { } host) continue;
            if (host != of) (of, address) = (host, null);
            try { address ??= find(host); }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or InvalidOperationException) { continue; } // no network now: tried again
            if (address is null) continue;
            var at = StutterTrace.Now;
            double? ms;
            try { ms = ping.Send(address, PingTimeoutMs) is { Status: IPStatus.Success } ? StutterTrace.Now - at : null; } // Windows reports whole ms: timed here
            catch (PingException) { ms = null; }
            if (ms is not null) { if (name(host).Length == 0) _routerAnswered = true; else _hostAnswered = true; }
            lock (_probes)
            {
                _probes.Add(new(at, name(host), ms));
                if (_probes.Count > 1000) _probes.RemoveRange(0, 500); // about a minute of two targets
            }
        }
    }

    /// <summary>Stops watching and returns the session's stutters; null when no listed game was open.</summary>
    /// <param name="driverResets">From the System log.</param>
    public SessionStutters? Finish(IEnumerable<DateTime> driverResets)
    {
        _stop.Set();
        // Stuck (a display driver that doesn't answer): what it found is still its own, and the engine doesn't wait for it.
        if (!_done.Wait(2000))
        {
            StutterTrace.StopSessions(); // nobody else would, if the engine is exiting
            Log.Warn("Stutters: the watch didn't stop in time; this session's are lost.");
            return new();
        }
        if (!_sawGame) return null;
        var report = _log.Report(Measured(_failed, _finder.JudgedMs), !_pinged ? StutterPing.Off : _routerAnswered && _hostAnswered ? StutterPing.Worked : StutterPing.Failed,
            driverResets.Select(d => _startMs + (d - _start).TotalMilliseconds).ToList(), ms => _start.AddMilliseconds(ms - _startMs));
        if (!_trace.Ring) report.NotWatched.AddRange([StutterCause.Interrupts, StutterCause.Disk]);
        if (_bus is null) report.NotWatched.Add(StutterCause.GpuLimit);
        if (_cpuSensors is null) report.NotWatched.Add(StutterCause.CpuLimit);
        return report;
    }

    internal static bool Measured(bool failed, double judgedMs) => !failed && judgedMs >= MinJudgedMs;

    /// <summary>Only asks: the watch's thread closes what it uses, and the ping's ends with its last reply.</summary>
    public void Dispose() => _stop.Set();

    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
}

internal enum LookStep { None, Start, Wait, Read, Discard }

/// <summary>When to look at who interrupts the game: <see cref="LookMs"/> after a minute in front, then every five, at most <see cref="MaxLooks"/> a
/// session. One during which the game left the front is thrown away and tried again after another minute.</summary>
internal sealed class LookSchedule
{
    internal const double LookMs = 5000, FirstMs = 60_000, NextMs = 300_000;
    internal const int MaxLooks = 12;
    double _since = double.NaN, _due = double.NaN;
    int _done;
    public bool Looking => !double.IsNaN(_since);

    /// <param name="frontSince">Since when the game has been in front; NaN = it isn't.</param>
    public LookStep Next(double now, double frontSince)
    {
        if (Looking)
        {
            var left = double.IsNaN(frontSince) || frontSince > _since;
            if (!left && now - _since < LookMs) return LookStep.Wait;
            (_since, _due) = (double.NaN, now + (left ? FirstMs : NextMs));
            if (left) return LookStep.Discard;
            _done++;
            return LookStep.Read;
        }
        if (double.IsNaN(frontSince) || _done >= MaxLooks || now - frontSince < FirstMs || now < _due) return LookStep.None;
        _since = now;
        return LookStep.Start;
    }

    /// <summary>Windows refused the trace: not asked again this session.</summary>
    public void GiveUp() => (_since, _done) = (double.NaN, MaxLooks);
}
