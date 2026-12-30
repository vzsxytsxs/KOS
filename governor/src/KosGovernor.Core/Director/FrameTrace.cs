using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>Which thread of the game delivered its frames since the last question.</summary>
public interface IFrameThread : IDisposable
{
    /// <summary>The thread, or null when no frame was seen (a paused game, or an API this doesn't see).</summary>
    int? Take();
}

/// <summary>
/// The thread director's optional signal (<see cref="GamemodeSystemSettings.FrameThread"/>): a real-time trace of the present events only, picked
/// by number before they reach this process: DXGI (Direct3D 10 to 12, and Vulkan where the driver goes through it) and Direct3D 9, on the thread
/// that called Present; without any of those, the kernel's own present, which can be a thread of the driver. Runs only with the option on and
/// while a game is directed. Reads only: nothing of the game is opened. One at a time (the director has one game).
/// </summary>
public sealed class FrameTrace : IFrameThread
{
    public const string SessionName = "KOS Governor Frames";
    static readonly Guid Dxgi = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9"), Direct3D9 = new("783aca0a-790e-4d7f-8451-aa850511c6b9"), Kernel = new("802ec45a-1e99-4b83-9920-87c98277ba9d");
    static readonly EtwDriverTrace.EventRecordCallback Callback = OnEvent; // kept alive for ETW (a static: Native AOT, no closure)
    static volatile FrameTrace? _current;

    readonly int _pid;
    readonly Dictionary<int, int> _called = new(), _kernel = new();
    ulong _trace = EtwDriverTrace.InvalidTrace;
    Thread? _reader;

    internal FrameTrace(int pid) => _pid = pid;

    public static IFrameThread Start(int pid)
    {
        var t = new FrameTrace(pid);
        try { t.Open(); return t; }
        catch { t.Dispose(); throw; }
    }

    void Open()
    {
        StopSession(); // one left by an engine that crashed
        var session = StartSession();
        Enable(session, Dxgi, 0, 42, 55);          // Present, and present with overlay planes
        Enable(session, Direct3D9, 0, 1);
        Enable(session, Kernel, 0x8000001, 184);
        _current = this;
        var logfile = new EtwDriverTrace.EventTraceLogfile
        {
            LoggerName = Marshal.StringToHGlobalUni(SessionName), ProcessTraceMode = EtwDriverTrace.ProcessRealTime | EtwDriverTrace.ProcessEventRecord,
            EventRecordCallback = Marshal.GetFunctionPointerForDelegate(Callback),
        };
        try { _trace = EtwDriverTrace.OpenTraceW(ref logfile); }
        finally { Marshal.FreeHGlobal(logfile.LoggerName); }
        if (_trace == EtwDriverTrace.InvalidTrace) throw new Win32Exception(Marshal.GetLastWin32Error());
        var trace = _trace;
        _reader = new Thread(() => EtwDriverTrace.ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "Frame trace" };
        _reader.Start();
    }

    static ulong StartSession()
    {
        var props = EtwDriverTrace.Properties();
        try
        {
            var p = Marshal.PtrToStructure<EtwDriverTrace.TraceProperties>(props);
            (p.ClientContext, p.LogFileMode, p.BufferSizeKb, p.MinimumBuffers, p.MaximumBuffers, p.FlushTimer) = (1, EtwDriverTrace.RealTimeMode, 64, 8, 32, 1);
            Marshal.StructureToPtr(p, props, false);
            var error = EtwDriverTrace.StartTraceW(out var session, SessionName, props);
            return error == 0 ? session : throw new Win32Exception(error);
        }
        finally { Marshal.FreeHGlobal(props); }
    }

    /// <summary>Turns a provider on for these event numbers only: Windows drops the rest before they are written.</summary>
    static void Enable(ulong session, Guid provider, ulong keyword, params ushort[] events)
    {
        // EVENT_FILTER_EVENT_ID (FilterIn, Reserved, Count, numbers) and the EVENT_FILTER_DESCRIPTOR that points to it, in one block.
        var size = 4 + 2 * events.Length;
        var block = Marshal.AllocHGlobal(16 + size);
        try
        {
            var filter = block + 16;
            Marshal.WriteInt16(filter, 1);
            Marshal.WriteInt16(filter, 2, (short)events.Length);
            for (var i = 0; i < events.Length; i++) Marshal.WriteInt16(filter, 4 + 2 * i, (short)events[i]);
            Marshal.WriteInt64(block, filter);
            Marshal.WriteInt32(block, 8, size);
            Marshal.WriteInt32(block, 12, unchecked((int)0x80000200)); // EVENT_FILTER_TYPE_EVENT_ID
            var p = new EnableParameters { Version = 2, Filters = block, FilterCount = 1 };
            var error = EnableTraceEx2(session, ref provider, 1, 4, keyword, 0, 0, ref p);
            if (error != 0) throw new Win32Exception(error);
        }
        finally { Marshal.FreeHGlobal(block); }
    }

    static void OnEvent(IntPtr record)
    {
        try
        {
            // EVENT_RECORD (x64): ThreadId at 8, ProcessId at 12, ProviderId at 24.
            if (_current is { } t && Marshal.ReadInt32(record, 12) == t._pid) t.Add(Marshal.PtrToStructure<Guid>(record + 24) == Kernel, Marshal.ReadInt32(record, 8));
        }
        catch { } // never let an exception reach ETW's native caller
    }

    internal void Add(bool kernel, int tid)
    {
        lock (_called)
        {
            var to = kernel ? _kernel : _called;
            to[tid] = to.GetValueOrDefault(tid) + 1;
        }
    }

    public int? Take()
    {
        lock (_called)
        {
            var from = _called.Count > 0 ? _called : _kernel;
            int? tid = from.Count == 0 ? null : from.MaxBy(t => t.Value).Key;
            _called.Clear();
            _kernel.Clear();
            return tid;
        }
    }

    public void Dispose()
    {
        if (ReferenceEquals(_current, this)) _current = null;
        StopSession(); // ProcessTrace returns once the session ends
        _reader?.Join(5000);
        if (_trace != EtwDriverTrace.InvalidTrace) EtwDriverTrace.CloseTrace(_trace);
        _trace = EtwDriverTrace.InvalidTrace;
    }

    /// <summary>Stops the session if it runs (one left by a crash, at the next start).</summary>
    public static void StopSession() => EtwDriverTrace.StopSession(SessionName);

    /// <summary>ENABLE_TRACE_PARAMETERS (48 bytes on x64); only the fields used here.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    struct EnableParameters
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(32)] public IntPtr Filters;
        [FieldOffset(40)] public uint FilterCount;
    }

    [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong session, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, ref EnableParameters parameters);
}
