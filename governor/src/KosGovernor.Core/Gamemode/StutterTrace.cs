using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.Latency;

namespace KosGovernor.Core;

/// <summary>
/// The ETW sessions behind the stutter report. Frames: the game's Present calls, from DXGI (Direct3D 10 and later), or from the graphics
/// kernel for a game that makes none there (<see cref="Kernel"/>: it costs more, so only then). Ring: interrupts and disk operations kept
/// only in 16 MB of memory, written to a file and read when a stutter asks (<see cref="Read"/>). Switches: which thread each processor runs, for
/// a few seconds at a time (<see cref="StartSwitches"/>: many more events, so never all along). Reads only: nothing is opened in the game or
/// put into it, the filter is a process number. Needs administrator.
/// </summary>
internal sealed unsafe class StutterTrace : IDisposable
{
    const string FramesName = "KOS Engine Frames", RingName = "KOS Engine Stutter Ring", SwitchesName = "KOS Engine Switches";
    static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), DxgKrnl = new("802EC45A-1E99-4B83-9920-87C98277BA9D"),
        DiskIo = new("3d6fa8d4-fe05-11d0-9dda-00c04fd7ba7c"), ThreadEvents = new("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c");
    const ushort DxgiPresent = 42, KernelPresent = 184;
    const uint DxgiPresentTest = 1; // DXGI_PRESENT_TEST: asks, shows no frame

    static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
    public static double Now => Stopwatch.GetTimestamp() * MsPerTick;

    // One trace at a time: the callbacks are static (Native AOT, kept alive for ETW).
    static readonly Callback OnFrameCallback = OnFrame, OnRingCallback = OnRing, OnSwitchCallback = OnSwitch;
    static StutterTrace? _current;
    /// <summary>One starts or ends at a time: an old one whose thread was stuck may still be ending when the next begins.</summary>
    static readonly object Turn = new();

    readonly object _gate = new();
    readonly Dictionary<ulong, List<double>> _frames = new();
    readonly KernelModules _modules = KernelModules.Read(keepDebug: true); // the engine keeps SeDebugPrivilege on
    readonly string _file;
    ulong _framesHandle, _framesTrace;
    Thread? _consumer;
    volatile int _pid;
    public bool Kernel { get; private set; }
    public bool Ring { get; }

    StutterEvidence? _into;
    HashSet<int>? _gameThreads;

    /// <summary>Only administrators read it: the ring's file holds addresses of the kernel, which Windows hides from everybody else.</summary>
    static string Folder => Path.Combine(ConfigStore.Directory, "Stutters");
    static string FileIn(string folder) => Path.Combine(folder, "ring.etl");

    /// <summary>What an engine that crashed left: its sessions and the ring's file.</summary>
    public static void CleanUp()
    {
        StopSessions();
        if (ConfigStore.FolderProblem() is null && Directory.Exists(Folder) && KosToolbox.Core.Persistence.AdminFolder.Problem(ConfigStore.Directory, Folder) is null) Delete(FileIn(Folder));
    }

    /// <summary>By name, whoever started them: also when the thread that should close them is stuck.</summary>
    public static void StopSessions() { Control(FramesName, null, Stop); Control(RingName, null, Stop); Control(SwitchesName, null, Stop); }
    static void Delete(string file) { try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Stutters: {file} couldn't be deleted ({ex.Message})."); } }

    /// <param name="folder">Null = the engine's own folder, made here.</param>
    public StutterTrace(string? folder = null)
    {
        if (folder is null)
        {
            ConfigStore.PrepareDirectory();
            KosToolbox.Core.Persistence.AdminFolder.Prepare(KosToolbox.Core.Persistence.AppPaths.TheKosRoot, folder = Folder, usersRead: false);
        }
        _file = FileIn(folder);
        lock (Turn) Begin();
        // Without it there are still stutters, with fewer causes to name.
        try { Start(RingName, Buffering | SystemLogger, FlagDpc | FlagInterrupt | FlagDiskIo | FlagNoSysConfig, null, 256); Ring = true; }
        catch (Win32Exception ex) { Log.Warn($"Stutters: interrupts and disk aren't recorded ({ex.Message})."); }
    }

    void Begin()
    {
        StopSessions();
        _current = this;
        _framesHandle = Start(FramesName, RealTime, 0, null, 0);
        try
        {
            _framesTrace = Open(FramesName, null, OnFrameCallback);
            _consumer = new Thread(() => { var t = _framesTrace; ProcessTrace(&t, 1, 0, 0); }) { IsBackground = true, Name = "Game frames" };
            _consumer.Start();
        }
        catch { Dispose(); throw; }
    }

    /// <summary>The game whose frames are read (0 = none); <paramref name="kernel"/>: from the graphics kernel instead of DXGI.</summary>
    public void Follow(int pid, bool kernel)
    {
        if (pid == 0) Disable(Dxgi); else Enable(Dxgi, DxgiPresent, (uint)pid); // stays on beside the kernel's: frames there turn it off again
        if (kernel) Enable(DxgKrnl, KernelPresent, 0);
        else if (Kernel) Disable(DxgKrnl);
        lock (_gate) { _pid = pid; Kernel = kernel; _frames.Clear(); }
    }

    void Disable(Guid provider) => EnableTraceEx2(_framesHandle, &provider, 0, 0, 0, 0, 0, null);

    void Enable(Guid provider, ushort id, uint pid)
    {
        // EVENT_FILTER_EVENT_ID (in, one id) and the process: Windows drops every other event before it costs anything.
        var ids = stackalloc byte[6];
        ids[0] = 1; ids[1] = 0; *(ushort*)(ids + 2) = 1; *(ushort*)(ids + 4) = id;
        var filters = stackalloc ulong[4];
        filters[0] = (ulong)ids; filters[1] = 6 | (0x80000200ul << 32);
        filters[2] = (ulong)&pid; filters[3] = 4 | (0x80000004ul << 32);
        var p = stackalloc ulong[6]; // ENABLE_TRACE_PARAMETERS
        new Span<ulong>(p, 6).Clear();
        *(uint*)p = 2;
        p[4] = (ulong)filters;
        *(uint*)(p + 5) = pid == 0 ? 1u : 2u; // a kernel provider takes no process filter: OnFrame looks at it
        var error = EnableTraceEx2(_framesHandle, &provider, 1, 5, ulong.MaxValue, 0, 0, p);
        if (error != 0) throw new Win32Exception(error);
    }

    /// <summary>The frames since the last call, per swap chain (0 = the graphics kernel's).</summary>
    public Dictionary<ulong, List<double>> TakeFrames()
    {
        lock (_gate)
        {
            var taken = new Dictionary<ulong, List<double>>(_frames);
            _frames.Clear();
            return taken;
        }
    }

    /// <summary>Frame events Windows dropped so far: a hole in them looks like a stutter.</summary>
    public long Lost() => Control(FramesName, null, Query);

    /// <summary>The swap chain a Present event of the game is for (0 = the graphics kernel's); null for another process or a Present that shows nothing.</summary>
    internal static ulong? Present(byte* r, int pid)
    {
        // EVENT_RECORD (x64): Flags 4, ProcessId 12, TimeStamp 16, ProviderId 24, Id 40, UserDataLength 86, UserData 96
        if (*(int*)(r + 12) != pid) return null;
        if (*(Guid*)(r + 24) != Dxgi) return 0;
        var data = *(byte**)(r + 96);
        var wide = (*(ushort*)(r + 4) & 0x20) == 0; // EVENT_HEADER_FLAG_32_BIT_HEADER: a 32-bit game's pointers are 4 bytes
        if (*(ushort*)(r + 86) < 12 || (*(uint*)(data + (wide ? 8 : 4)) & DxgiPresentTest) != 0) return null;
        return wide ? *(ulong*)data : *(uint*)data;
    }

    static void OnFrame(IntPtr record)
    {
        try
        {
            if (_current is not { } t || Present((byte*)record, t._pid) is not { } chain) return;
            lock (t._gate)
            {
                if (!t._frames.TryGetValue(chain, out var list))
                {
                    if (t._frames.Count >= 32) return; // no game has that many: a program making events up
                    t._frames[chain] = list = new();
                }
                if (list.Count < 100_000) list.Add(*(long*)((byte*)record + 16) * MsPerTick);
            }
        }
        catch { } // never let an exception reach ETW's native caller
    }

    /// <summary>Reads what the ring holds now into <paramref name="into"/>. <paramref name="gameThreads"/>: whose disk operations count.</summary>
    public void Read(StutterEvidence into, HashSet<int> gameThreads)
    {
        into.TraceFrom = double.PositiveInfinity;
        into.Routines = new();
        into.Disk = new();
        if (!Ring || !ReferenceEquals(_current, this)) return;
        (_into, _gameThreads) = (into, gameThreads);
        try { FromMemory(RingName, OnRingCallback); }
        finally { (_into, _gameThreads) = (null, null); }
    }

    /// <summary>Writes what a session holds in memory to the file, reads it and deletes it.</summary>
    void FromMemory(string session, Callback callback)
    {
        try
        {
            File.Delete(_file);
            if (Control(session, _file, Flush) < 0) return;
            var trace = Open(null, _file, callback);
            ProcessTrace(&trace, 1, 0, 0);
            CloseTrace(trace);
        }
        finally { Delete(_file); }
    }

    List<Switch>? _switches;

    /// <summary>Starts recording which thread each processor runs; false when Windows refuses. The oldest are overwritten past 32 MB.</summary>
    public bool StartSwitches()
    {
        if (!ReferenceEquals(_current, this)) return false;
        Control(SwitchesName, null, Stop);
        try { Start(SwitchesName, Buffering | SystemLogger, FlagSwitch | FlagReady | FlagNoSysConfig, null, 512); return true; }
        catch (Win32Exception ex) { Log.Warn($"Interruptions: thread switches can't be recorded ({ex.Message})."); return false; }
    }

    /// <summary>Stops it and returns what was recorded, oldest first; <paramref name="read"/> false = thrown away.</summary>
    public List<Switch> EndSwitches(bool read)
    {
        var list = _switches = new();
        if (!ReferenceEquals(_current, this)) return list; // a newer watch has the sessions
        try { if (read) FromMemory(SwitchesName, OnSwitchCallback); }
        finally { _switches = null; Control(SwitchesName, null, Stop); }
        return list;
    }

    static void OnSwitch(IntPtr record)
    {
        try { if (_current?._switches is { } list && SwitchOf((byte*)record) is { } s) list.Add(s); }
        catch { } // never let an exception reach ETW's native caller
    }

    /// <summary>ReadyThread (50): the thread that woke up at 0. CSwitch (36): the new thread at 0, the old one at 4, and the old one's state at 14 (1 = ready: it still had work and was put aside).</summary>
    internal static Switch? SwitchOf(byte* r)
    {
        if (*(Guid*)(r + 24) != ThreadEvents) return null;
        var data = *(byte**)(r + 96);
        if (r[45] == 50 && *(ushort*)(r + 86) >= 4) return Switch.Woke(*(long*)(r + 16) * MsPerTick, *(int*)data);
        if (r[45] != 36 || *(ushort*)(r + 86) < 16) return null;
        return new(*(long*)(r + 16) * MsPerTick, r[80], *(int*)data, *(int*)(data + 4), data[14] == 1);
    }

    static void OnRing(IntPtr record)
    {
        try
        {
            var r = (byte*)record;
            if (_current is not { _into: { } into } t) return;
            var provider = *(Guid*)(r + 24);
            var opcode = r[45];
            var length = *(ushort*)(r + 86);
            var data = *(byte**)(r + 96);
            var end = *(long*)(r + 16) * MsPerTick;
            if (provider == LatencyCollector.PerfInfo && length >= 16 && LatencyCollector.Wanted(provider, opcode))
            {
                into.TraceFrom = Math.Min(into.TraceFrom, end);
                var start = *(long*)data * MsPerTick;
                if (start <= end) into.Routines.Add(new(start, end, r[80], t._modules.Find(*(ulong*)(data + 8))));
            }
            else if (provider == DiskIo && opcode is 10 or 11 && length >= 52 && t._gameThreads!.Contains(*(int*)(data + 48))) // read, write: response time at 40, thread at 48
                into.Disk.Add(new(end - *(long*)(data + 40) * MsPerTick, end));
        }
        catch { } // never let an exception reach ETW's native caller
    }

    public void Dispose()
    {
        lock (Turn)
        {
            if (ReferenceEquals(_current, this)) { StopSessions(); _current = null; } // else a newer one has them: only this one's handle is closed
            _consumer?.Join(1000); // ProcessTrace returns once its session ends
            if (_framesTrace != 0) CloseTrace(_framesTrace);
            _framesTrace = 0;
        }
    }

    // ---------- ETW ----------

    const uint Query = 0, Stop = 1, Flush = 3;
    const uint RealTime = 0x100, Buffering = 0x400, SystemLogger = 0x02000000;
    const uint FlagDpc = 0x20, FlagInterrupt = 0x40, FlagDiskIo = 0x100, FlagSwitch = 0x10, FlagReady = 0x800, FlagNoSysConfig = 0x10000000;
    const int PropertiesSize = 120, NameBytes = 2048;

    static ulong Start(string name, uint mode, uint flags, string? file, uint buffers)
    {
        var b = Properties(file);
        try
        {
            *(Guid*)(b + 24) = Guid.NewGuid();
            *(uint*)(b + 40) = 1; // QPC timestamps
            *(uint*)(b + 48) = 64; // KB a buffer
            var minimum = (uint)Math.Min(2 * Environment.ProcessorCount + 8, 256);
            *(uint*)(b + 52) = buffers > 0 ? buffers : minimum;
            *(uint*)(b + 56) = buffers > 0 ? buffers : minimum * 2;
            *(uint*)(b + 64) = mode;
            *(uint*)(b + 68) = buffers > 0 ? 0u : 1u; // flushed every second
            *(uint*)(b + 72) = flags;
            ulong handle;
            var error = StartTraceW(&handle, name, b);
            return error == 0 ? handle : throw new Win32Exception(error);
        }
        finally { Marshal.FreeHGlobal((IntPtr)b); }
    }

    /// <summary>The events lost so far; -1 when the session isn't there or refuses.</summary>
    static long Control(string name, string? file, uint code)
    {
        var b = Properties(file);
        try { return ControlTraceW(0, name, b, code) == 0 ? (long)*(uint*)(b + 88) + *(uint*)(b + 96) + *(uint*)(b + 100) : -1; }
        finally { Marshal.FreeHGlobal((IntPtr)b); }
    }

    static ulong Open(string? session, string? file, Callback callback)
    {
        var log = stackalloc byte[448]; // EVENT_TRACE_LOGFILEW
        new Span<byte>(log, 448).Clear();
        var name = Marshal.StringToHGlobalUni(session ?? file);
        try
        {
            *(IntPtr*)(log + (session is null ? 0 : 8)) = name;
            *(uint*)(log + 28) = (session is null ? 0 : RealTime) | 0x1000 | 0x10000000; // raw timestamps, event records
            *(IntPtr*)(log + 424) = Marshal.GetFunctionPointerForDelegate(callback);
            var trace = OpenTraceW(log);
            return trace == ulong.MaxValue ? throw new Win32Exception(Marshal.GetLastWin32Error()) : trace;
        }
        finally { Marshal.FreeHGlobal(name); }
    }

    /// <summary>Zeroed EVENT_TRACE_PROPERTIES with room for the session's name and the file's after it.</summary>
    static byte* Properties(string? file)
    {
        const int size = PropertiesSize + 2 * NameBytes;
        var b = (byte*)Marshal.AllocHGlobal(size);
        new Span<byte>(b, size).Clear();
        *(uint*)b = size;
        *(uint*)(b + 44) = 0x20000; // WNODE_FLAG_TRACED_GUID
        *(uint*)(b + 116) = PropertiesSize;
        if (file is null) return b;
        *(uint*)(b + 112) = PropertiesSize + NameBytes;
        file.AsSpan(0, Math.Min(file.Length, NameBytes / 2 - 1)).CopyTo(new Span<char>(b + PropertiesSize + NameBytes, NameBytes / 2));
        return b;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void Callback(IntPtr record);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(ulong* handle, string name, byte* properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong handle, string name, byte* properties, uint code);
    [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong handle, Guid* provider, uint code, byte level, ulong any, ulong all, uint timeout, ulong* parameters);
    [DllImport("advapi32.dll", SetLastError = true)] static extern ulong OpenTraceW(byte* logfile);
    [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong* handles, uint count, IntPtr start, IntPtr end);
    [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
}
