using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// Calls back as soon as another window comes to the front, from a thread of its own that exists only while this does. The engine uses it while a gamemode option
/// slows background programs down, so the one the user switches to is put back at once instead of at the next interval.
/// </summary>
internal sealed class ForegroundWatch : IDisposable
{
    const uint EventSystemForeground = 3, OutOfContext = 0, WmQuit = 0x12;
    /// <summary>Between two calls: a program that keeps swapping windows doesn't keep the engine busy. The last change is never lost, only late.</summary>
    const int GapMs = 250;
    readonly WinEventProc _callback; // kept: Windows only has a pointer to it
    readonly Timer _call;
    long _calledMs;
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    uint _threadId;

    public ForegroundWatch(Action changed)
    {
        _call = new Timer(_ => { Interlocked.Exchange(ref _calledMs, Environment.TickCount64); changed(); });
        _callback = (_, _, _, _, _, _, _) => _call.Change(Math.Max(0, Interlocked.Read(ref _calledMs) + GapMs - Environment.TickCount64), Timeout.Infinite);
        _thread = new Thread(Run) { IsBackground = true, Name = "Foreground watch" };
        _thread.Start();
        _ready.Wait();
    }

    void Run()
    {
        _threadId = GetCurrentThreadId();
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // makes the queue, so the quit message can't be lost
        var hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _callback, 0, 0, OutOfContext);
        if (hook == IntPtr.Zero) Log.Warn("Gamemode: Windows doesn't report window changes; the program in front is noticed at the next interval.");
        _ready.Set();
        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
    }

    public void Dispose()
    {
        PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(2000);
        _call.Dispose();
        _ready.Dispose();
    }

    /// <summary>The program in front, asked of its window alone: the process, usually the game, isn't opened. A Store app's window is a frame of ApplicationFrameHost.exe that
    /// holds the app's own window: the app is meant.</summary>
    internal static int FrontPid()
    {
        var window = GetForegroundWindow();
        if (GetWindowThreadProcessId(window, out var pid) == 0) return 0;
        var type = new char[64];
        if (new string(type, 0, GetClassName(window, type, type.Length)) != "ApplicationFrameWindow") return pid;
        for (var child = FindWindowEx(window, IntPtr.Zero, null, null); child != IntPtr.Zero; child = FindWindowEx(window, child, null, null))
            if (GetWindowThreadProcessId(child, out var app) != 0 && app != pid) return app;
        return pid;
    }

    delegate void WinEventProc(IntPtr hook, uint @event, IntPtr window, int objectId, int childId, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public int X, Y; public uint Private; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, [Out] char[] name, int length);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(out Message m, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")] static extern bool PostThreadMessage(uint thread, uint id, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
}
