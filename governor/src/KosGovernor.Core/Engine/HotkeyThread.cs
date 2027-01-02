using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// A thread of the engine with its own message loop for global hotkeys (registered to the thread: WM_HOTKEY comes to its queue) and for
/// work that must run there (<see cref="Post"/>): the instant replay's keys and the quick panel's key and window. The tray thread can be
/// busy for a moment (the status window, the firewall popup); a key pressed in a game is answered at once from here.
/// </summary>
internal sealed class HotkeyThread : IDisposable
{
    const uint WmHotkey = 0x312, WmApp = 0x8000, WmRun = WmApp + 1, WmEnd = WmApp + 2;

    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    readonly ConcurrentQueue<Action> _work = new();
    readonly ConcurrentDictionary<int, (Hotkey Key, bool On, Action Pressed)> _keys = new(); // written on the thread, read from any
    readonly Action<string, string> _warn;
    uint _threadId;

    /// <param name="warn">A key another program holds (title, text), said once per key combination.</param>
    public HotkeyThread(string name, EngineTask task, Action<string, string> warn, Action? onStart = null)
    {
        _warn = warn;
        _thread = new Thread(() => { using (TaskMeter.Own(task)) Run(onStart); }) { IsBackground = true, Name = name };
        _thread.Start();
        _ready.Wait(5000);
    }

    /// <summary>The thread's id (a window made on it gets its messages here).</summary>
    public uint ThreadId => _threadId;

    /// <summary>Runs <paramref name="work"/> on this thread (any thread).</summary>
    public void Post(Action work)
    {
        _work.Enqueue(work);
        if (_threadId != 0) PostThreadMessage(_threadId, WmRun, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Registers, changes or (null) releases hotkey <paramref name="id"/> (any thread); <paramref name="pressed"/> runs on this thread.</summary>
    public void Set(int id, Hotkey? key, string what, Action pressed) => Post(() => Register(id, key, what, pressed));

    /// <summary>Whether hotkey <paramref name="id"/> is registered now (the tests and the status read it).</summary>
    public bool IsRegistered(int id) => _keys.TryGetValue(id, out var k) && k.On;

    void Run(Action? onStart)
    {
        SetThreadDpiAwarenessContext((IntPtr)(-4)); // PER_MONITOR_AWARE_V2: a window made here works in physical pixels
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // the thread's queue exists before anyone posts to it
        _threadId = GetCurrentThreadId();
        try { onStart?.Invoke(); }
        catch (Exception ex) { Log.Error($"{Thread.CurrentThread.Name}: starting failed", ex); }
        _ready.Set();
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.hwnd == IntPtr.Zero && msg.message == WmEnd) break;
            if (msg.hwnd == IntPtr.Zero && msg.message == WmRun) { RunWork(); continue; }
            if (msg.hwnd == IntPtr.Zero && msg.message == WmHotkey)
            {
                if (_keys.TryGetValue((int)msg.wParam, out var k))
                    try { k.Pressed(); }
                    catch (Exception ex) { Log.Error($"{Thread.CurrentThread.Name}: a hotkey failed", ex); }
                continue;
            }
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
        foreach (var (id, k) in _keys) if (k.On) UnregisterHotKey(IntPtr.Zero, id);
        _keys.Clear();
    }

    void RunWork()
    {
        while (_work.TryDequeue(out var w))
            try { w(); }
            catch (Exception ex) { Log.Error($"{Thread.CurrentThread.Name}: work failed", ex); }
    }

    void Register(int id, Hotkey? key, string what, Action pressed)
    {
        var had = _keys.TryGetValue(id, out var k);
        var same = had && key is not null && k.Key.Modifiers == key.Modifiers && k.Key.Key == key.Key;
        if (same && k.On) { _keys[id] = (k.Key, true, pressed); return; }
        if (had && k.On) UnregisterHotKey(IntPtr.Zero, id);
        if (key is null) { _keys.TryRemove(id, out _); return; }
        var on = RegisterHotKey(IntPtr.Zero, id, key.Modifiers | 0x4000, key.Key); // MOD_NOREPEAT
        _keys[id] = (new Hotkey { Modifiers = key.Modifiers, Key = key.Key }, on, pressed);
        if (!on && !same)
        {
            Log.Warn($"The {what} hotkey couldn't be registered (another program may use it): {Native.Win32Message(Marshal.GetLastWin32Error())}");
            KosToolbox.Core.Text.UiLanguage.Reload();
            var shown = what switch // "what" stays English for the log
            {
                "quick panel" => KosToolbox.Core.Text.Txt.EngKeyQuickPanel,
                "save clip" => KosToolbox.Core.Text.Txt.EngKeySaveClip,
                "replay on/off" => KosToolbox.Core.Text.Txt.EngKeyReplayToggle,
                _ => what,
            };
            _warn(KosToolbox.Core.Text.Txt.EngKeyBusyTitle, KosToolbox.Core.Text.Txt.EngKeyBusy(shown));
        }
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WmEnd, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(3000);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Msg { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int ptX, ptY; }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern int GetMessage(out Msg msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
