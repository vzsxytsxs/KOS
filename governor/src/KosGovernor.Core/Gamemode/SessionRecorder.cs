using KosToolbox.Core.Text;
using System.Net.NetworkInformation;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// Gamemode session report. While gamemode is on the engine samples the CPU, memory and NVIDIA card about once a second and watches what
/// interfered: busy background programs, the game losing focus, devices and network links dropping. At the end it adds the display
/// driver resets and hardware errors the System log recorded meanwhile, and the report goes to sessions.json for the toolbox's
/// Hardware › Stability page. CPU temperature, package power and (Intel) throttling come from PawnIO, when installed (Setup).
/// </summary>
internal sealed class SessionRecorder : IDisposable
{
    internal struct Stat
    {
        public int Count;
        public double Sum, Min, Max;
        public void Add(double v)
        {
            if (Count++ == 0) Min = Max = v;
            else { Min = Math.Min(Min, v); Max = Math.Max(Max, v); }
            Sum += v;
        }
        public readonly double Avg => Count == 0 ? 0 : Sum / Count;
    }

    /// <summary>NVML clock event (throttle) reasons worth reporting; "bad" ones are warnings.</summary>
    internal static (ulong Bit, string Name, bool Bad)[] GpuReasons =>
    [
        (0x4, Txt.EngSrReasonPower, false), (0x20, Txt.EngSrReasonThermalDriver, true), (0x40, Txt.EngSrReasonThermalHardware, true),
        (0x8, Txt.EngSrReasonHardware, true), (0x80, Txt.EngSrReasonPowerBrake, true), (0x10, Txt.EngSrReasonSyncBoost, false),
        (0x2, Txt.EngSrReasonAppClock, false), (0x100, Txt.EngSrReasonDisplayClock, false),
    ];

    /// <summary>Device classes whose removal is reported (others are software devices that come and go).</summary>
    static readonly HashSet<string> DeviceClasses = new(StringComparer.OrdinalIgnoreCase)
        { "AudioEndpoint", "MEDIA", "Mouse", "Keyboard", "HIDClass", "USB", "Net", "Bluetooth", "Monitor", "Image", "Camera", "XnaComposite", "XboxComposite" };

    readonly DateTime _start = DateTime.Now;
    readonly string _profile;
    readonly int _self = Environment.ProcessId;
    string? _game;
    /// <summary>The game's program (without ".exe"): its history entry.</summary>
    internal string? Program { get; private set; }
    int _gamePid;
    /// <summary>Once-a-second FPS readings from RTSS, counted per FPS (0 to <see cref="MaxFps"/>): the average and the lowest 1 % without a growing list.</summary>
    internal readonly int[] FpsCounts = new int[MaxFps + 1];
    internal const int MaxFps = 1000;
    internal Func<int, int> FpsOf = pid => Rtss.Frames(pid).Fps;
    long _lastMs = Environment.TickCount64;
    double _seconds;

    readonly SystemLoad _load = new();
    readonly Pdh? _pdh;
    readonly IntPtr _dpc, _isr, _perf, _limit, _freq, _pagesIn;
    internal Stat Cpu, Dpc, Isr, BusyMhz, PerfLimit, CpuTemp, CpuWatts;
    readonly CpuSensors? _cpuSensors;
    internal string? CpuSensorSource, CpuSensorProblem;
    /// <summary>Samples read through PawnIO, and those with the thermal or power-limit flag set (Intel).</summary>
    internal int CpuFlagSamples, CpuThrottled, CpuPowerLimited, CpuSensorFailures;
    internal int Limited;
    internal double PagesRead, PagesPeak;
    internal ulong MinAvail = ulong.MaxValue, TotalPhys;
    internal double PeakCommit;

    readonly string? _bus;
    internal string? GpuName, GpuProblem;
    internal Stat GpuLoad, GpuTemp, Hotspot, Junction, PowerW, GpuMhz;
    internal uint? PowerLimitW;
    internal ulong VramPeak, VramTotal;
    internal int GpuBusy, GpuFailures;
    internal readonly Dictionary<ulong, int> Reasons = new();

    /// <summary>Program name → CPU % × seconds and peak CPU % (share of the whole machine).</summary>
    internal readonly Dictionary<string, (double Sum, double Peak)> Busy = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, int> FocusLost = new(StringComparer.OrdinalIgnoreCase);
    internal bool GameSeen;
    bool _inGame;
    HashSet<string>? _present;
    readonly Dictionary<string, PnpDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Name → first time and count (grouped: a flapping link or hub can't grow the report without bound).</summary>
    internal readonly Dictionary<string, (DateTime First, int Count)> Removed = new(StringComparer.OrdinalIgnoreCase), LinkDrops = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, bool> _links = new();
    /// <summary>The game's stutters; null when they can't be watched (<see cref="_stutterProblem"/>).</summary>
    readonly StutterWatch? _stutters;
    readonly bool _stutterProblem;

    /// <param name="stutters">Starts the watch on the game's stutters (the engine's; there is one per PC); null = not watched.</param>
    internal SessionRecorder(string profile, bool live = true, Func<StutterWatch>? stutters = null)
    {
        _profile = profile;
        if (!live) return; // tests
        _load.CpuPercent(); // baseline
        try
        {
            _pdh = new Pdh();
            _dpc = _pdh.Add(@"\Processor Information(_Total)\% DPC Time");
            _isr = _pdh.Add(@"\Processor Information(_Total)\% Interrupt Time");
            _perf = _pdh.Add(@"\Processor Information(_Total)\% Processor Performance");
            _limit = _pdh.Add(@"\Processor Information(_Total)\% Performance Limit");
            _freq = _pdh.Add(@"\Processor Information(_Total)\Processor Frequency");
            _pagesIn = _pdh.Add(@"\Memory\Pages Input/sec");
            _pdh.Collect();
        }
        catch (Exception ex) { Log.Warn($"Session report: no performance counters ({ex.Message})."); }
        if (PawnIo.InstallFolder is null) CpuSensorProblem = Txt.EngSrInstallPawnIo;
        else
        {
            try
            {
                _cpuSensors = CpuSensors.Open();
                CpuSensorSource = _cpuSensors.Source;
                _cpuSensors.Read(); // energy baseline
            }
            catch (Exception ex)
            {
                CpuSensorProblem = ex.Message;
                Log.Warn($"Session report: CPU sensors through PawnIO unavailable ({ex.Message}).");
                _cpuSensors?.Dispose();
                _cpuSensors = null;
            }
        }
        try { if (GpuTuner.FirstLight() is { } g) (_bus, GpuName) = (g.BusId, g.Name); } // NVAPI: no NVML session for the report
        catch (Exception ex) { GpuProblem = ex.Message; }
        try
        {
            foreach (var d in PnpDevices.Enumerate(presentOnly: true)) _devices[d.InstanceId] = d;
            _present = PnpDevices.PresentIds();
        }
        catch (Exception ex) { Log.Warn($"Session report: devices aren't watched ({ex.Message})."); }
        Links();
        try { _stutters = stutters?.Invoke(); }
        catch (Exception ex) { _stutterProblem = true; Log.Warn($"Session report: stutters aren't watched ({ex.Message})."); }
    }

    /// <summary>Every engine tick while gamemode is on; samples at most once a second (the focus every tick).</summary>
    public void Tick(IReadOnlyList<ProcessEntry> snapshot, CpuUsage usage, Func<string, bool> isGame, Func<string, string> label)
    {
        var tree = Engine.GameTree(snapshot, isGame);
        if (_game is null && snapshot.FirstOrDefault(p => isGame(p.Name)) is { } game) (_game, Program, _gamePid) = (label(game.Name), GameList.Key(game.Name), game.Pid);
        Focus(snapshot, tree);
        _stutters?.Game(GamePid(snapshot), tree);
        var nowMs = Environment.TickCount64;
        if (nowMs - _lastMs < 1000) return;
        var dt = (nowMs - _lastMs) / 1000.0;
        _lastMs = nowMs;
        _seconds += dt;
        var cpu = _load.CpuPercent();
        Cpu.Add(cpu);
        Counters(cpu, dt);
        Memory();
        CpuSensorsSample();
        Gpu();
        Frames(snapshot);
        Programs(snapshot, usage, tree, dt);
        Devices(dt);
        Links(dt);
    }

    /// <summary>The game's FPS as RTSS measures it (nothing without RTSS); its first process, or a new one of the same program after a restart.</summary>
    void Frames(IReadOnlyList<ProcessEntry> snapshot)
    {
        if (GamePid(snapshot) is > 0 and var pid && FpsOf(pid) is > 0 and var fps) FpsCounts[Math.Min(fps, MaxFps)]++;
    }

    /// <summary>The address to ping at the game's stutters; null = no ping (the engine passes the setting on every tick).</summary>
    public void Ping(string? host) => _stutters?.Ping(host);

    int GamePid(IReadOnlyList<ProcessEntry> snapshot)
    {
        if (Program is null) return 0;
        if (!snapshot.Any(p => p.Pid == _gamePid)) _gamePid = snapshot.FirstOrDefault(p => GameList.Key(p.Name).Equals(Program, StringComparison.OrdinalIgnoreCase))?.Pid ?? 0;
        return _gamePid;
    }

    /// <summary>Average FPS and the lowest 1 % of the readings (the reading below which 1 % of them fall); null without readings.</summary>
    internal (double Avg, double Low1)? Fps()
    {
        long n = 0, sum = 0;
        for (var f = 0; f <= MaxFps; f++) { n += FpsCounts[f]; sum += (long)f * FpsCounts[f]; }
        if (n == 0) return null;
        var target = Math.Max(1, (long)Math.Ceiling(n * 0.01));
        long seen = 0;
        var low = 0;
        for (; low <= MaxFps; low++) if ((seen += FpsCounts[low]) >= target) break;
        return ((double)sum / n, low);
    }

    /// <summary>The game's history entry for this session; null when no listed game was open.</summary>
    internal GameSessionSummary? Summary(DateTime end, string? driver, string? windows) => Program is null ? null : new GameSessionSummary
    {
        Start = _start.ToUniversalTime(), Minutes = (int)(end - _start).TotalMinutes,
        Fps = Fps()?.Avg is { } a ? Math.Round(a, 1) : null, Low1 = Fps()?.Low1,
        CpuTemp = CpuTemp.Count > 0 ? (int)Math.Round(CpuTemp.Avg) : null, GpuTemp = GpuTemp.Count > 0 ? (int)Math.Round(GpuTemp.Avg) : null,
        CpuTempMax = CpuTemp.Count > 0 ? (int)Math.Round(CpuTemp.Max) : null, GpuTempMax = GpuTemp.Count > 0 ? (int)Math.Round(GpuTemp.Max) : null,
        Driver = driver, Windows = windows, Stutters = Stutters?.CountsOnly(),
    };

    void Focus(IReadOnlyList<ProcessEntry> snapshot, HashSet<int> tree)
    {
        if (tree.Count == 0) { _inGame = false; return; }
        GameSeen = true;
        var fg = Native.ForegroundPid();
        var inGame = tree.Contains(fg);
        if (_inGame && !inGame && fg != 0 && fg != Environment.ProcessId) // the engine's own quick panel over the game is no other program
        {
            var name = snapshot.FirstOrDefault(p => p.Pid == fg)?.Name ?? $"pid {fg}";
            FocusLost[name] = FocusLost.GetValueOrDefault(name) + 1;
        }
        _inGame = inGame;
    }

    void Counters(double cpu, double dt)
    {
        if (_pdh is null) return;
        _pdh.Collect();
        double? One(IntPtr c) => c == IntPtr.Zero ? null : _pdh.Values(c).Values.Cast<double?>().FirstOrDefault();
        if (One(_dpc) is { } dpc) Dpc.Add(dpc);
        if (One(_isr) is { } isr) Isr.Add(isr);
        if (cpu >= 25 && One(_perf) is { } perf && One(_freq) is { } mhz && mhz > 0) BusyMhz.Add(mhz * perf / 100);
        if (One(_limit) is { } limit)
        {
            PerfLimit.Add(limit);
            if (limit < 99.5) Limited++;
        }
        if (One(_pagesIn) is { } pages)
        {
            PagesRead += pages * dt;
            PagesPeak = Math.Max(PagesPeak, pages);
        }
    }

    void Memory()
    {
        var m = new Native.MemoryStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MemoryStatus>() };
        if (!Native.GlobalMemoryStatusEx(ref m)) return;
        TotalPhys = m.TotalPhys;
        MinAvail = Math.Min(MinAvail, m.AvailPhys);
        if (m.TotalPageFile > 0) PeakCommit = Math.Max(PeakCommit, 100.0 * (m.TotalPageFile - m.AvailPageFile) / m.TotalPageFile);
    }

    void CpuSensorsSample()
    {
        if (_cpuSensors is null) return;
        try { AddCpu(_cpuSensors.Read()); }
        catch (Exception ex)
        {
            if (CpuSensorFailures++ == 0) Log.Warn($"Session report: reading the CPU through PawnIO failed ({ex.Message}).");
        }
    }

    internal void AddCpu(CpuSensorReading r)
    {
        if (r.TemperatureC is { } t) CpuTemp.Add(t);
        if (r.PackageWatts is { } w) CpuWatts.Add(w);
        if (r.ThermalThrottling is not { } throttling) return;
        CpuFlagSamples++;
        if (throttling) CpuThrottled++;
        if (r.PowerLimited == true) CpuPowerLimited++;
    }

    void Gpu()
    {
        if (_bus is null) return;
        GpuSensors s;
        try { s = GpuTuner.ReadSensorsLight(_bus); }
        catch (Exception ex)
        {
            if (GpuFailures++ == 0) Log.Warn($"Session report: reading the GPU failed ({ex.Message}).");
            return;
        }
        AddGpu(s);
    }

    internal void AddGpu(GpuSensors s)
    {
        if (s.TemperatureC is { } t) GpuTemp.Add(t);
        if (s.HotspotC is { } h) Hotspot.Add(h);
        if (s.MemoryJunctionC is { } j) Junction.Add(j);
        if (s.PowerMw is { } p) PowerW.Add(p / 1000.0);
        if (s.PowerLimitMw is { } pl) PowerLimitW = pl / 1000;
        if (s.VramUsed is { } used) VramPeak = Math.Max(VramPeak, used);
        if (s.VramTotal is { } total) VramTotal = total;
        if (s.GpuLoad is not { } load) return;
        GpuLoad.Add(load);
        if (load < 50) return; // clocks and limits only count under load
        GpuBusy++;
        if (s.GraphicsMhz is { } mhz) GpuMhz.Add(mhz);
        foreach (var (bit, _, _) in GpuReasons)
            if ((s.ThrottleReasons & bit) != 0) Reasons[bit] = Reasons.GetValueOrDefault(bit) + 1;
    }

    /// <summary>
    /// CPU use of everything outside the game, its launcher and what they opened.
    /// shortcut: uses the CPU % of the last engine interval for the whole second; a burst between samples is missed with a long interval.
    /// </summary>
    void Programs(IReadOnlyList<ProcessEntry> snapshot, CpuUsage usage, HashSet<int> tree, double dt)
    {
        var now = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in snapshot)
            if (p.Pid != _self && !tree.Contains(p.Pid) && usage.Percent(p) is > 0 and var pct) now[p.Name] = now.GetValueOrDefault(p.Name) + pct;
        foreach (var (name, pct) in now)
        {
            var (sum, peak) = Busy.GetValueOrDefault(name);
            Busy[name] = (sum + pct * dt, Math.Max(peak, pct));
        }
    }

    /// <summary>Devices that disappeared (unplugged, or dropped by their driver); names come from the list taken at the start, or when one appears.</summary>
    void Devices(double seconds)
    {
        if (_present is null) return;
        try
        {
            var now = PnpDevices.PresentIds();
            if (now.Any(id => !_present.Contains(id)))
                foreach (var d in PnpDevices.Enumerate(presentOnly: true)) _devices[d.InstanceId] = d;
            // One unplug removes several devices with the same name (HID collections): counted once per sample.
            foreach (var name in _present.Where(id => !now.Contains(id)).Select(id => _devices.TryGetValue(id, out var d) && DeviceClasses.Contains(d.Class) ? d.Name : null)
                         .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Count(Removed, name);
                _stutters?.Dropped(name, seconds * 1000, link: false);
            }
            _present = now;
        }
        catch (Exception ex)
        {
            Log.Warn($"Session report: devices are no longer watched ({ex.Message}).");
            _present = null;
        }
    }

    /// <summary>Wired and Wi-Fi links that went down.</summary>
    void Links(double seconds = 0)
    {
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wireless80211)) continue;
                var up = n.OperationalStatus == OperationalStatus.Up;
                if (_links.TryGetValue(n.Id, out var was) && was && !up) { Count(LinkDrops, n.Name); _stutters?.Dropped(n.Name, seconds * 1000, link: true); }
                _links[n.Id] = up;
            }
        }
        catch (Exception ex) { Log.Warn($"Session report: reading the network adapters failed ({ex.Message})."); }
    }

    internal static void Count(Dictionary<string, (DateTime First, int Count)> seen, string name) =>
        seen[name] = seen.TryGetValue(name, out var s) ? (s.First, s.Count + 1) : (DateTime.Now, 1);

    /// <summary>Gamemode turned off (or the engine is exiting).</summary>
    public GamemodeSession Finish()
    {
        var end = DateTime.Now;
        var events = new List<StabilityEvent>();
        try { events = Stability.Events(100, _start).Where(e => e.Time <= end.AddMinutes(1)).ToList(); }
        catch (Exception ex) { Log.Warn($"Session report: the System log couldn't be read ({ex.Message})."); }
        try { Stutters = _stutters?.Finish(events.Where(e => e.Kind == StabilityKind.DriverReset).Select(e => e.Time)) ?? (_stutterProblem && Program is not null ? new() : null); Interrupters = _stutters?.Interrupters(); }
        catch (Exception ex) { Log.Warn($"Session report: the stutters were lost ({ex.Message})."); }
        return Build(end, events);
    }

    /// <summary>Set by <see cref="Finish"/>; null without a listed game.</summary>
    internal SessionStutters? Stutters;
    internal SessionInterrupters? Interrupters;

    internal GamemodeSession Build(DateTime end, IReadOnlyList<StabilityEvent> events)
    {
        var report = new GamemodeSession { Start = _start, End = end, Game = _game, Profile = _profile, Stutters = Stutters, Interrupters = Interrupters };
        var warnings = new List<string>();
        SessionSection Section(string title) { var s = new SessionSection { Title = title }; report.Sections.Add(s); return s; }
        // brief: the warning's name in the one-line summary (the label otherwise)
        void Line(SessionSection s, string label, string value, bool warning = false, string? brief = null)
        {
            s.Lines.Add(new SessionLine { Label = label, Value = value, Warning = warning });
            if (warning) warnings.Add(brief ?? label);
        }

        var duration = Duration(end - _start);
        var info = Section(Txt.EngSrSession);
        Line(info, Txt.EngSrGame, _game ?? Txt.EngSrNoGame);
        Line(info, Txt.EngSrProfile, _profile);
        Line(info, Txt.EngSrTime, $"{_start:g} – {end:t} ({duration})");
        if (Fps() is { } fps) Line(info, "FPS", Txt.EngSrFps($"{fps.Avg:0}", $"{fps.Low1:0}"));

        var cpu = Section("CPU");
        if (Cpu.Count == 0) Line(cpu, Txt.EngSrLoad, Txt.EngSrTooShort);
        else
        {
            Line(cpu, Txt.EngSrLoad, Txt.EngSrAvgPeak($"{Cpu.Avg:0}", $"{Cpu.Max:0}"));
            if (BusyMhz.Count > 0) Line(cpu, Txt.EngSrClockBusy, Txt.EngSrGhz($"{BusyMhz.Avg / 1000:0.00}", $"{BusyMhz.Min / 1000:0.00}"));
            if (PerfLimit.Count > 0)
            {
                var share = 100.0 * Limited / PerfLimit.Count;
                if (Limited == 0) Line(cpu, Txt.EngSrSpeedLimit, Txt.EngSrNeverBelow);
                else Line(cpu, Txt.EngSrSpeedLimit, Txt.EngSrHeldBelow($"{share:0}", $"{PerfLimit.Min:0}"), share >= 5, Txt.EngSrCpuLimited);
            }
            if (Dpc.Count > 0) Line(cpu, Txt.EngSrDpcTime, Txt.EngSrOfCpu($"{Dpc.Avg:0.0}", $"{Dpc.Max:0.0}"));
            if (Isr.Count > 0) Line(cpu, Txt.EngSrInterruptTime, Txt.EngSrOfCpu($"{Isr.Avg:0.0}", $"{Isr.Max:0.0}"));
        }
        if (CpuTemp.Count > 0)
        {
            Line(cpu, Txt.EngSrTemperature, Txt.EngSrTemp($"{CpuTemp.Avg:0}", $"{CpuTemp.Max:0}", $"{CpuSensorSource}"), CpuTemp.Max >= 95, Txt.EngSrCpuTemp);
            if (CpuWatts.Count > 0) Line(cpu, Txt.EngSrPackagePower, Txt.EngSrWatts($"{CpuWatts.Avg:0}", $"{CpuWatts.Max:0}"));
            if (CpuFlagSamples > 0)
            {
                var hot = 100.0 * CpuThrottled / CpuFlagSamples;
                Line(cpu, Txt.EngSrThermal, CpuThrottled == 0 ? Txt.EngSrNever : Txt.EngSrOfTime($"{hot:0.#}"), CpuThrottled > 0, Txt.EngSrCpuThermal);
                Line(cpu, Txt.EngSrPowerLimit, CpuPowerLimited == 0 ? Txt.EngSrNeverReached : Txt.EngSrPackageLimit($"{100.0 * CpuPowerLimited / CpuFlagSamples:0.#}"));
            }
        }
        else Line(cpu, Txt.EngSrTemperature, Txt.EngSrNotRecordedWhy(CpuSensorProblem ?? (CpuSensorFailures > 0 ? Txt.EngSrPawnIoFailed : Txt.EngSrNoReading)));

        if (TotalPhys > 0)
        {
            var mem = Section(Txt.EngSrMemory);
            var freePct = 100.0 * MinAvail / TotalPhys;
            Line(mem, Txt.EngSrLowestAvailable, Txt.EngSrOfTotal(Gb(MinAvail), Gb(TotalPhys), $"{freePct:0}"), freePct < 5, Txt.EngSrLowMemory);
            Line(mem, Txt.EngSrPeakCommit, Txt.EngSrCommit($"{PeakCommit:0}"), PeakCommit >= 90, Txt.EngSrCommitNear);
            if (_pdh is not null || PagesRead > 0) Line(mem, Txt.EngSrHardFaults, Txt.EngSrHardFaultsValue($"{PagesRead * 4 / 1024:N0}", $"{PagesPeak * 4 / 1024:N0}"));
        }

        var gpu = Section(GpuName is null ? "GPU" : $"GPU · {GpuName}");
        if (GpuLoad.Count == 0) Line(gpu, Txt.EngSrNotRecorded, GpuProblem ?? (GpuFailures > 0 ? Txt.EngSrEveryReadingFailed : Txt.EngSrOnlyNvidia));
        else
        {
            Line(gpu, Txt.EngSrLoad, Txt.EngSrAvgPeak($"{GpuLoad.Avg:0}", $"{GpuLoad.Max:0}"));
            if (GpuMhz.Count > 0) Line(gpu, Txt.EngSrClockLoad, Txt.EngSrMhz($"{GpuMhz.Avg:0}", $"{GpuMhz.Min:0}"));
            if (GpuTemp.Count > 0)
                Line(gpu, Txt.EngSrTemperature, Txt.EngSrPeakC($"{GpuTemp.Max:0}") + (Hotspot.Count > 0 ? Txt.EngSrHotspot($"{Hotspot.Max:0}") : "") + (Junction.Count > 0 ? Txt.EngSrMemoryC($"{Junction.Max:0}") : ""));
            if (PowerW.Count > 0) Line(gpu, Txt.EngSrPower, Txt.EngSrPeakW($"{PowerW.Max:0}") + (PowerLimitW is { } limit ? Txt.EngSrOfW($"{limit}") : ""));
            if (VramTotal > 0) Line(gpu, "VRAM", Txt.EngSrVram($"{VramPeak / 1048576:N0}", $"{VramTotal / 1048576:N0}"), VramPeak >= VramTotal * 0.95, Txt.EngSrVramFull);
            if (GpuBusy == 0) Line(gpu, Txt.EngSrLimits, Txt.EngSrNever50);
            else
            {
                var any = false;
                foreach (var (bit, name, bad) in GpuReasons)
                    if (Reasons.TryGetValue(bit, out var n) && n > 0)
                    {
                        any = true;
                        var share = 100.0 * n / GpuBusy;
                        Line(gpu, Txt.EngSrLimitedBy(name), Txt.EngSrUnderLoad($"{share:0}"), bad && share >= 1, name);
                    }
                if (!any) Line(gpu, Txt.EngSrLimits, Txt.EngSrNoClockLimit);
                if (GpuFailures > 0) Line(gpu, Txt.EngSrFailedReadings, Txt.EngSrFailedValue(GpuFailures));
            }
        }

        var other = Section(Txt.EngSrInterference);
        var busy = Busy.Select(b => (Name: b.Key, Avg: _seconds > 0 ? b.Value.Sum / _seconds : 0, b.Value.Peak))
            .Where(b => b.Avg >= 1).OrderByDescending(b => b.Avg).Take(5).ToList();
        if (busy.Count == 0) Line(other, Txt.EngSrBusyPrograms, Txt.EngSrNoneAbove);
        foreach (var b in busy) Line(other, b.Name, Txt.EngSrOfCpu($"{b.Avg:0.0}", $"{b.Peak:0}"), b.Avg >= 5, Txt.EngSrBusy(b.Name));
        if (!GameSeen) Line(other, Txt.EngSrGameFocus, Txt.EngSrNotTracked);
        else if (FocusLost.Count == 0) Line(other, Txt.EngSrGameFocus, Txt.EngSrNeverLostFocus);
        else Line(other, Txt.EngSrLostFocus, Txt.EngSrTimesList(FocusLost.Values.Sum(), string.Join(", ", FocusLost.OrderByDescending(f => f.Value).Take(5).Select(f => $"{f.Key} ({f.Value})"))));
        if (Removed.Count == 0) Line(other, Txt.EngSrDevicesDisconnected, Txt.EngSrNone);
        foreach (var (name, (first, count)) in Removed.OrderBy(r => r.Value.First))
            Line(other, Txt.EngSrDisconnected, $"{name} · {Times(count, first)}", true, Txt.EngSrDisconnectedBrief(name));
        if (LinkDrops.Count == 0) Line(other, Txt.EngSrLinkDrops, Txt.EngSrNoneDrops);
        foreach (var (name, (first, count)) in LinkDrops.OrderBy(l => l.Value.First))
            Line(other, Txt.EngSrLinkDown, $"{name} · {Times(count, first)}", true, Txt.EngSrLinkDownBrief(name));
        foreach (var e in events.OrderBy(e => e.Time)) Line(other, Txt.EngSrAt(e.Title, $"{e.Time:T}"), e.Detail, e.Severe || e.Kind is StabilityKind.DriverReset or StabilityKind.HardwareError, e.Title);

        var parts = new List<string> { duration };
        if (Cpu.Count > 0) parts.Add(Txt.EngSrCpuAverage($"{Cpu.Avg:0}"));
        if (GpuTemp.Count > 0) parts.Add(Txt.EngSrGpuPeak($"{GpuTemp.Max:0}"));
        if (Stutters is { Measured: true, Count: > 0 and var stuttered }) parts.Add(Txt.GameStutterCountOf(stuttered));
        parts.Add(warnings.Count == 0 ? Txt.EngSrNothing : Txt.EngSrWarnings(warnings.Count, string.Join(", ", warnings.Distinct().Take(3))));
        report.Summary = string.Join(" · ", parts);
        return report;
    }

    static string Times(int count, DateTime first) => Txt.EngSrTimes(count, $"{first:T}");

    internal static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min" : $"{Math.Max(0, (int)t.TotalSeconds)} s";

    static string Gb(ulong bytes) => $"{bytes / 1073741824.0:0.0} GB";

    public void Dispose()
    {
        _stutters?.Dispose();
        _pdh?.Dispose();
        _cpuSensors?.Dispose();
    }
}
