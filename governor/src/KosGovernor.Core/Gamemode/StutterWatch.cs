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
    const int StepMs = 50, FocusMs = 100, ProgramsMs = 250, SecondMs = 1000, PingMs = 250;
    /// <summary>The ring is read at most this often: a game that stutters all the time isn't slowed further by asking why.</summary>
    const double ReadEveryMs = 5000;
    /// <summary>In front this long without a DXGI frame: the graphics kernel is asked instead (Vulkan, OpenGL, Direct3D 9).</summary>
    const double KernelAfterMs = 10_000;

    readonly StutterTrace _trace;
    readonly StutterFinder _finder = new();
    readonly StutterEvidence _evidence = new();
    readonly StutterLog _log = new();
    readonly List<FoundStutter> _waiting = new();
    readonly ManualResetEventSlim _stop = new();
    readonly List<Thread> _threads = new();
    readonly object _dropGate = new();
    readonly double _startMs = StutterTrace.Now;
    readonly DateTime _start = DateTime.Now;
    readonly string? _bus;
    readonly CpuSensors? _cpuSensors;
    readonly Pdh? _pdh;
    readonly IntPtr _pagesIn;
    readonly SystemLoad _load = new();
    readonly bool _ping;
    readonly List<Probe> _probes = new();
    volatile bool _pingWorked;
    volatile HashSet<int> _tree = new();
    volatile int _pid;

    // Only the watch's thread:
    int _followed;
    bool _cursor;
    ulong _chain;
    double _frontSince = double.NaN, _lastRead = double.NegativeInfinity;
    long _lost;
    bool _sawFrames;
    IReadOnlyList<ProcessEntry> _snapshot = [];
    double _snapshotAt;

    /// <param name="folder">An administrators-only folder: the ring's file is there for a moment.</param>
    /// <param name="pingHost">Null = no ping (the default).</param>
    public StutterWatch(string folder, string? pingHost)
    {
        _trace = new StutterTrace(folder);
        try { _bus = GpuTuner.FirstLight()?.BusId; } catch (Exception ex) { Log.Warn($"Stutters: the card isn't watched ({ex.Message})."); }
        if (PawnIo.InstallFolder is not null)
            try { _cpuSensors = CpuSensors.Open(); } catch (Exception ex) { Log.Warn($"Stutters: the CPU's heat isn't watched ({ex.Message})."); }
        try { _pdh = new Pdh(); _pagesIn = _pdh.Add(@"\Memory\Pages Input/sec"); _pdh.Collect(); }
        catch (Exception ex) { Log.Warn($"Stutters: paging isn't watched ({ex.Message})."); }
        _ping = pingHost is not null;
        Run("Stutter watch", Loop);
        if (pingHost is null) return;
        Run("Stutter ping: router", () => Pings("", () => PingTest.Gateways().FirstOrDefault()));
        Run("Stutter ping: internet", () => Pings(pingHost, () => PingTest.ResolveAsync(pingHost, CancellationToken.None).GetAwaiter().GetResult()));
    }

    void Run(string name, Action body)
    {
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { Log.Warn($"{name}: stopped ({ex.Message})."); }
        }) { IsBackground = true, Name = name };
        _threads.Add(t);
        t.Start();
    }

    /// <summary>The engine's tick: the game's process, and it with its launcher and what they opened.</summary>
    public void Game(int pid, HashSet<int> tree) { _tree = tree; _pid = pid; }

    /// <summary>A device or network link the engine saw missing: it dropped some time since its last look.</summary>
    public void Dropped(string name, double withinMs)
    {
        var now = StutterTrace.Now;
        lock (_dropGate) _log.Dropped(now - withinMs, now, name);
    }

    void Loop()
    {
        double focus = 0, programs = 0, second = 0;
        while (!_stop.Wait(StepMs))
        {
            var now = StutterTrace.Now;
            if (_pid != _followed && _pid != 0) Follow(_pid, kernel: false, now);
            if (_followed == 0) continue;
            if (now - focus >= FocusMs) { focus = now; Focus(now); }
            if (now - programs >= ProgramsMs) { programs = now; Programs(now); }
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

    void Pc(double now)
    {
        GpuSensors? gpu = null;
        try { if (_bus is not null) gpu = GpuTuner.ReadSensorsLight(_bus); } catch (Exception) { } // a driver reset makes the card unreadable for a moment
        bool? hot = null;
        try { hot = _cpuSensors?.Read().ThermalThrottling; } catch (Exception) { }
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
            _sawFrames = true;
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
        var threads = _snapshot.Where(p => p.Pid == _followed).SelectMany(p => p.Threads).Select(t => t.Tid).ToHashSet();
        try { _trace.Read(_evidence, threads); }
        catch (Exception ex) { Log.Warn($"Stutters: the interrupts and disk around a stutter couldn't be read ({ex.Message})."); }
        lock (_probes) { _evidence.Probes.AddRange(_probes); _probes.Clear(); }
        foreach (var s in _waiting)
        {
            var reasons = _evidence.Judge(s);
            lock (_dropGate) _log.Add(s, reasons);
        }
        _waiting.Clear();
    }

    /// <summary>One echo every <see cref="PingMs"/> while a game is followed.</summary>
    void Pings(string name, Func<IPAddress?> find)
    {
        using var ping = new Ping();
        IPAddress? address = null;
        while (!_stop.Wait(address is null ? 5000 : PingMs))
        {
            if (_pid == 0) continue;
            try { address ??= find(); }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or InvalidOperationException) { continue; } // no network now: tried again
            if (address is null) continue;
            var at = StutterTrace.Now;
            var ms = PingTest.ProbeAsync(ping, address).GetAwaiter().GetResult();
            if (ms is not null) _pingWorked = true;
            lock (_probes)
            {
                _probes.Add(new(at, name, ms));
                if (_probes.Count > 1000) _probes.RemoveRange(0, 500); // about a minute of two targets
            }
        }
    }

    /// <summary>Stops watching and returns the session's stutters; null when no listed game was open.</summary>
    /// <param name="driverResets">From the System log.</param>
    public SessionStutters? Finish(IEnumerable<DateTime> driverResets)
    {
        End();
        if (_followed == 0) return null;
        // The last seconds can't be judged as usual (nothing came after them): only what already waits.
        if (_waiting.Count > 0) Judge(StutterTrace.Now);
        return _log.Report(_sawFrames, !_ping ? StutterPing.Off : _pingWorked ? StutterPing.Worked : StutterPing.Failed,
            driverResets.Select(d => _startMs + (d - _start).TotalMilliseconds).ToList(), ms => _start.AddMilliseconds(ms - _startMs));
    }

    void End()
    {
        _stop.Set();
        foreach (var t in _threads) t.Join(3000);
    }

    public void Dispose()
    {
        End();
        _trace.Dispose();
        _cpuSensors?.Dispose();
        _pdh?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
}
