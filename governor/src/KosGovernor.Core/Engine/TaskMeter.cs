using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>The engine's tasks, as the status window lists them.</summary>
public enum EngineTask { Rules, FanCurve, GpuProfile, Peripherals, Rtss, Firewall, Equalizer, Shell, Tray, Phone, Library, Replay, Panel, Bar, Couch }

/// <summary>
/// CPU and memory per engine task, for the status window. Each task's work runs inside <see cref="Measure"/>: the scope reads the
/// thread's cycle counter and the process's private bytes before and after, and books the difference to the task (a scope inside
/// another one is taken out of the outer one). With the window closed (<see cref="On"/> false) a scope costs one flag read, except
/// a task's first run, which is always measured: that is the memory its start-up took. A thread that works for one task alone says so
/// once (<see cref="Own"/>) and all it runs is the task's, with nothing measured on the way.
/// The CPU figure is exact (cycles). The memory figure is an estimate: private bytes are per process, so a scope takes out what
/// scopes on any thread booked while it ran, and books nothing when other threads did much of the process's work meanwhile (at the
/// engine's start everything opens at once: the taskbar style showed 17 MB that were others'). Memory a task took and gave back still
/// counts; the status lines scale the estimates down to what the process really holds above its base.
/// </summary>
public sealed class TaskMeter
{
    static readonly int Count = Enum.GetValues<EngineTask>().Length;
    static readonly long[] Cycles = new long[Count], Bytes = new long[Count];
    static readonly bool[] Seen = new bool[Count];
    static readonly List<OwnThread> Owned = new(); // under its own lock
    [ThreadStatic] static OwnThread? t_owner;
    [ThreadStatic] static long t_childCycles;
    /// <summary>Bytes booked by every scope so far, on any thread.</summary>
    static long _booked;

    /// <summary>The status window is open.</summary>
    public static volatile bool On;

    /// <summary>The current thread's and the process's cycle counts and the process's private bytes; tests replace them.</summary>
    internal static Func<long> ThreadCycles = () => QueryThreadCycleTime(GetCurrentThread(), out var c) ? (long)c : 0;
    internal static Func<long> ProcessCycles = () => QueryProcessCycleTime(GetCurrentProcess(), out var c) ? (long)c : 0;
    internal static Func<long> PrivateBytes = () => ProcessPrivateBytes(GetCurrentProcess());

    /// <param name="always">Measured with the window closed too: a step that takes or gives back memory (sensors opened, a server started).</param>
    public static Scope Measure(EngineTask task, bool always = false)
    {
        var i = (int)task;
        if (!On && !always && Seen[i]) return default;
        Seen[i] = true;
        var scope = new Scope(i, ThreadCycles(), ProcessCycles(), PrivateBytes(), Interlocked.Read(ref _booked), t_childCycles);
        t_childCycles = 0;
        return scope;
    }

    public readonly struct Scope : IDisposable
    {
        readonly int _task;
        readonly long _cycles, _process, _bytes, _booked, _outerCycles;
        readonly bool _active;

        internal Scope(int task, long cycles, long process, long bytes, long booked, long outerCycles) =>
            (_task, _cycles, _process, _bytes, _booked, _outerCycles, _active) = (task, cycles, process, bytes, booked, outerCycles, true);

        public void Dispose()
        {
            if (!_active) return;
            var cycles = ThreadCycles() - _cycles;
            // Inner scopes and other threads' scopes booked their own growth meanwhile
            var bytes = PrivateBytes() - _bytes - (Interlocked.Read(ref TaskMeter._booked) - _booked);
            var own = cycles - t_childCycles;
            if (t_owner is not { } owner) Interlocked.Add(ref Cycles[_task], own);
            else if ((int)owner.Task != _task) // the whole thread is counted for its owner: this part moves from it
            {
                Interlocked.Add(ref Cycles[_task], own);
                Interlocked.Add(ref Cycles[(int)owner.Task], -own);
            }
            if (cycles >= (ProcessCycles() - _process) * 0.8) // else whose growth it was can't be told
            {
                Interlocked.Add(ref Bytes[_task], bytes);
                Interlocked.Add(ref TaskMeter._booked, bytes);
            }
            t_childCycles = _outerCycles + cycles; // what this scope ran counts as a child of the scope around it
        }
    }

    /// <summary>The calling thread works for <paramref name="task"/> until this is disposed (on the same thread): all its CPU is the task's.</summary>
    public static OwnThread Own(EngineTask task)
    {
        DuplicateHandle(GetCurrentProcess(), GetCurrentThread(), GetCurrentProcess(), out var thread, 0x0800, false, 0); // THREAD_QUERY_LIMITED_INFORMATION
        var own = new OwnThread(task, thread, ThreadCycles());
        lock (Owned) Owned.Add(own);
        return t_owner = own;
    }

    public sealed class OwnThread(EngineTask task, IntPtr thread, long from) : IDisposable
    {
        internal EngineTask Task => task;
        internal long Cycles => QueryThreadCycleTime(thread, out var now) ? (long)now - from : 0;
        public void Dispose()
        {
            lock (Owned) if (Owned.Remove(this)) { TaskMeter.Cycles[(int)task] += ThreadCycles() - from; CloseHandle(thread); }
            t_owner = null;
        }
    }

    /// <summary>Every task's cycles so far: what its scopes booked and what its own threads ran.</summary>
    internal static long[] TotalCycles()
    {
        var all = new long[Count];
        lock (Owned)
        {
            for (var i = 0; i < Count; i++) all[i] = Interlocked.Read(ref Cycles[i]);
            foreach (var t in Owned) all[(int)t.Task] += t.Cycles;
        }
        return all;
    }

    /// <summary>One task's share: percent of all processors over the last seconds (<see cref="Window"/>), and its estimated memory (never negative).</summary>
    public readonly record struct Usage(double CpuPercent, long Bytes);

    /// <summary>
    /// The whole engine over the same seconds, then each task in <see cref="EngineTask"/> order. <paramref name="BaseBytes"/>: the
    /// private bytes before any task started (the runtime), which no task's estimate may eat into.
    /// </summary>
    public sealed record Sample(double CpuPercent, long PrivateBytes, Usage[] Tasks, long BaseBytes = 0);

    static long _base;
    /// <summary>Engine start, before the tasks: what the process holds with nothing running yet.</summary>
    public static void MarkBase() => _base = ProcessPrivateBytes(GetCurrentProcess());

    /// <summary>Samples (one a second) the CPU figures span: most tasks run every few seconds, and one second alone would say 0 in between.</summary>
    internal const int Window = 10;
    readonly Queue<(long[] Tasks, long Process, long Wall)> _past = new();

    // Sampling state lives in an instance so the window owns it; the counters above are the engine's.
    TaskMeter() { }
    public static TaskMeter Start()
    {
        var m = new TaskMeter();
        m.Take(); // the first real sample measures from here
        return m;
    }

    /// <summary>The usage over the last <see cref="Window"/> calls.</summary>
    public Sample Take()
    {
        var cycles = TotalCycles();
        QueryProcessCycleTime(GetCurrentProcess(), out var process);
        var now = (Tasks: cycles, Process: (long)process, Wall: System.Diagnostics.Stopwatch.GetTimestamp());
        var then = _past.Count == 0 ? now : _past.Peek();
        _past.Enqueue(now);
        if (_past.Count > Window + 1) _past.Dequeue();
        var cpu = Percent(now.Process - then.Process, now.Wall - then.Wall);
        var shares = Shares(cycles.Zip(then.Tasks, (n, t) => n - t).ToArray(), now.Process - then.Process, cpu);
        return new Sample(cpu, ProcessPrivateBytes(GetCurrentProcess()), shares.Select((s, i) => new Usage(s, Math.Max(0, Interlocked.Read(ref Bytes[i])))).ToArray(), _base);
    }

    /// <summary>
    /// Cycles as the percent of all processors over a stretch of wall time (Stopwatch ticks). Windows' process times move a whole clock
    /// tick (15.6 ms) at a time, which reads an idle engine as 0 most seconds; the cycle counts run at the processor's base frequency.
    /// </summary>
    internal static double Percent(long cycles, long wall) =>
        wall <= 0 || cycles <= 0 ? 0 : cycles / BaseHz / (wall / (double)System.Diagnostics.Stopwatch.Frequency) / Environment.ProcessorCount * 100;

    static readonly double BaseHz = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", null) is int mhz and > 0
        ? mhz * 1e6 : 3e9; // always written by Windows at boot

    /// <summary>The CPU and private bytes of another process a task runs in (KosBar.exe...), over the same seconds as the tasks'.</summary>
    internal sealed class OtherProcess
    {
        readonly Queue<(long Cycles, long Wall)> _past = new();
        int _pid;

        /// <summary>Null when it isn't running (pid 0) or can't be read. Its CPU is 0 at the first reading.</summary>
        public Usage? Read(int pid)
        {
            var wall = System.Diagnostics.Stopwatch.GetTimestamp();
            // another process, or the window was closed meanwhile: from here
            if (pid != _pid || _past.Count > 0 && wall - _past.Last().Wall > 5 * System.Diagnostics.Stopwatch.Frequency) _past.Clear();
            _pid = pid;
            if (pid == 0) return null;
            var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return null;
            try
            {
                if (!QueryProcessCycleTime(process, out var cycles)) return null;
                _past.Enqueue(((long)cycles, wall));
                if (_past.Count > Window + 1) _past.Dequeue();
                var then = _past.Peek();
                return new Usage(Percent((long)cycles - then.Cycles, wall - then.Wall), ProcessPrivateBytes(process));
            }
            finally { CloseHandle(process); }
        }
    }

    /// <summary>Splits the process's CPU percent by each task's part of the process's cycles.</summary>
    internal static double[] Shares(long[] taskCycles, long processCycles, double processPercent) =>
        taskCycles.Select(c => processCycles <= 0 ? 0 : Math.Clamp(processPercent * c / processCycles, 0, processPercent)).ToArray();

    /// <summary>Tests: the counters back to zero.</summary>
    internal static void Reset()
    {
        Array.Clear(Cycles);
        Array.Clear(Bytes);
        Array.Clear(Seen);
        (t_childCycles, _booked) = (0, 0);
    }

    internal static long TaskCycles(EngineTask t) => TotalCycles()[(int)t];
    internal static long TaskBytes(EngineTask t) => Interlocked.Read(ref Bytes[(int)t]);

    static long ProcessPrivateBytes(IntPtr process)
    {
        var c = new MemoryCounters { cb = Marshal.SizeOf<MemoryCounters>() };
        return GetProcessMemoryInfo(process, ref c, c.cb) ? (long)c.PrivateUsage : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryCounters
    {
        public int cb, PageFaultCount;
        public nuint PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage,
            PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess, out IntPtr target, int access, bool inherit, int options);
    [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, int size);
}
