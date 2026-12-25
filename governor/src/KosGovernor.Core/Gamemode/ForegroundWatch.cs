using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// Calls back as soon as another window comes to the front, from a thread of its own that exists only while this does. The engine uses it while a gamemode option
/// slows background programs down, so the one the user switches to is put back at once instead of at the next interval.
/// </summary>
internal sealed class ForegroundWatch : IDisposable
{
    const uint EventSystemForeground = 3, OutOfContext = 0, WmQuit = 0x12;
    readonly WinEventProc _callback; // kept: Windows only has a pointer to it
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    uint _threadId;

    public ForegroundWatch(Action changed)
    {
        _callback = (_, _, _, _, _, _, _) => changed();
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
        _ready.Dispose();
    }

    delegate void WinEventProc(IntPtr hook, uint @event, IntPtr window, int objectId, int childId, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public int X, Y; public uint Private; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(out Message m, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")] static extern bool PostThreadMessage(uint thread, uint id, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
}
