using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// KOS Engine's screenshot hotkeys and overlay on a thread of their own: the tray thread can be busy for a moment (the status window,
/// the firewall popup), and a screenshot has to freeze the screen at once. Only that thread is per-monitor DPI aware.
/// </summary>
public sealed class ScreenshotHost : IDisposable
{
    const uint WmHotkey = 0x312, WmApp = 0x8000, WmSync = WmApp + 1, WmEnd = WmApp + 2;
    const int HotkeyRegion = 1, HotkeyFull = 2;

    readonly Func<ScreenshotSettings> _settings;
    readonly Action<string, string, bool> _notify;
    readonly Action<string, string> _notifyPrivate;
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    uint _threadId;
    ScreenshotOverlay? _overlay;
    readonly (Hotkey? Key, bool On)[] _registered = new (Hotkey?, bool)[3];

    /// <param name="notifyPrivate">A notice whose text goes to no log (the text read from the screen).</param>
    public ScreenshotHost(Func<ScreenshotSettings> settings, Action<string, string, bool> notify, Action<string, string> notifyPrivate)
    {
        _notifyPrivate = notifyPrivate;
        _settings = settings;
        _notify = notify;
        _thread = new Thread(Run) { IsBackground = true, Name = "Screenshots" };
        _thread.Start();
        _ready.Wait(5000);
    }

    /// <summary>Whether the frozen screen is up, and how long the last one took from the key (the VM harness reads them).</summary>
    public bool IsOpen => _overlay?.IsOpen == true;
    public double LastFreezeMs => _overlay?.LastFreezeMs ?? 0;

    /// <summary>The overlay's frame over given pixels, by its real paint routine and without a window (the probe's pictures).</summary>
    public static int[] RenderSample(int[] screen, int width, int height, ShotRect selection, IEnumerable<ShotMark> marks, ShotTool tool, int dpi, int hover = -1)
    {
        using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
        o.Load(screen, new ShotRect(0, 0, width, height));
        o.Select(selection);
        foreach (var m in marks) o.Add(m);
        o.SetTool(tool);
        return o.RenderFrame(dpi, hover);
    }

    /// <summary>The settings may have changed: hotkeys registered or released (any thread).</summary>
    public void Refresh() { if (_threadId != 0) PostThreadMessage(_threadId, WmSync, IntPtr.Zero, IntPtr.Zero); }

    void Run()
    {
        try
        {
            SetThreadDpiAwarenessContext((IntPtr)(-4)); // PER_MONITOR_AWARE_V2: physical pixels on every monitor
            _overlay = new ScreenshotOverlay(_settings, _notify) { NotifyPrivate = _notifyPrivate };
            _threadId = GetCurrentThreadId();
        }
        catch (Exception ex) { Log.Error("Screenshots: the overlay couldn't be created", ex); }
        finally { _ready.Set(); }
        if (_overlay is null) return;
        Sync();
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.message == WmEnd && msg.hwnd == IntPtr.Zero) break;
            if (msg.message == WmSync && msg.hwnd == IntPtr.Zero) { Sync(); continue; }
            if (msg.message == WmHotkey && msg.hwnd == _overlay.Handle)
            {
                var since = Stopwatch.StartNew();
                try { if (!_overlay.IsOpen && _settings().IsOn) { KosToolbox.Core.Text.UiLanguage.Reload(); _overlay.Begin(full: msg.wParam == HotkeyFull, since); } }
                catch (Exception ex) { Log.Error("Screenshot failed", ex); _overlay.Close(); _notify(KosToolbox.Core.Text.Txt.EngShotFailed, ex.Message, true); }
                continue;
            }
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
        for (var id = 1; id < _registered.Length; id++) if (_registered[id].On) UnregisterHotKey(_overlay.Handle, id);
        _overlay.Dispose();
    }

    void Sync()
    {
        var s = _settings();
        Register(HotkeyRegion, s.IsOn ? s.RegionHotkey : null, "region");
        Register(HotkeyFull, s.IsOn ? s.FullHotkey : null, "full-screen");
    }

    /// <summary>(Re)registers a hotkey that changed; a key another program holds is said once per combination.</summary>
    void Register(int id, Hotkey? hk, string what)
    {
        var (had, on) = _registered[id];
        var same = hk is not null && had is not null && had.Modifiers == hk.Modifiers && had.Key == hk.Key;
        if (same && on) return;
        if (on) UnregisterHotKey(_overlay!.Handle, id);
        if (hk is null) { _registered[id] = (null, false); return; }
        var ok = RegisterHotKey(_overlay!.Handle, id, hk.Modifiers | 0x4000, hk.Key); // MOD_NOREPEAT
        _registered[id] = (new Hotkey { Modifiers = hk.Modifiers, Key = hk.Key }, ok);
        if (!ok && !same)
        {
            Log.Warn($"The {what} screenshot hotkey couldn't be registered (another program may use it): {Native.Win32Message(Marshal.GetLastWin32Error())}");
            KosToolbox.Core.Text.UiLanguage.Reload();
            _notify(KosToolbox.Core.Text.Txt.EngShotKeyBusyTitle, KosToolbox.Core.Text.Txt.EngKeyBusy(id == HotkeyFull ? KosToolbox.Core.Text.Txt.EngKeyShotFull : KosToolbox.Core.Text.Txt.EngKeyShotRegion), true);
        }
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WmEnd, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(3000);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int ptX, ptY; }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern int GetMessage(out Msg msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
