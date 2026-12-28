using System.Runtime.InteropServices;
using System.Text;
using KosToolbox.Core.Settings;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// KOS Start, the KOS Start menu (shell\start, chosen in the toolbox: HKCU\Software\TheKOS\Start → Enabled = 1).
/// <list type="bullet">
/// <item>While it is chosen, KosStart.exe (beside the engine) runs in the user's session, started with Explorer's own token (never
/// more than Explorer has: what it opens runs as the user, unless the user asks for "Run as administrator", which is Windows' own elevation). Its keyboard hook takes the Windows key; the Start button's click comes through KosShell.dll in
/// Explorer, which <see cref="ShellHost"/> loads for it even with no taskbar style.</item>
/// <item>A KosStart.exe that ends is started again, at most <see cref="MaxStarts"/> times in <see cref="StartWindow"/>; then not until
/// the choice is turned off and on again while Windows' own Start menu is there to open instead. Choosing KOS Start in the toolbox
/// renames Windows' menu away (user decision, 2026-12-06: it never opens in KOS Start's place); then nothing else opens, so KosStart.exe
/// is tried again whenever the window allows (at most <see cref="MaxStarts"/> starts in <see cref="StartWindow"/>), never given up.</item>
/// <item>When another menu is chosen, KosStart.exe is asked to close (WM_CLOSE to its window), and ended if it doesn't.</item>
/// <item>When the user changes what it draws with (the GPU or the processor), it is closed the same way and started again: that end isn't
/// counted as one of <see cref="MaxStarts"/>.</item>
/// </list>
/// </summary>
internal sealed class StartHost
{
    const string KeyPath = @"Software\TheKOS\Start", ValueName = "Enabled", WindowClass = "KosStart.Menu";
    internal const int MaxStarts = 3;
    internal static readonly TimeSpan StartWindow = TimeSpan.FromMinutes(10);
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosStart.exe");
    /// <summary>The status window's line: null when KOS Start isn't the chosen menu.</summary>
    public static volatile string? State;

    readonly Action<string> _warn;
    readonly List<DateTime> _starts = new();
    bool _gaveUp, _refusalLogged, _closeAsked, _waitWarned;
    bool _cpuDrawing, _redrawing; // the choice in KOS Start's settings; KosStart.exe is being closed to start again with it
    bool? _drawn;                 // the choice at the last tick. shortcut: one changed while no engine runs waits for KosStart's next start
    DateTime _configTime;

    public StartHost(Action<string> warn) => _warn = warn;

    /// <summary>KOS Start is the chosen menu: only the DWORD 1 (anything else, or nothing, is Windows' or Open-Shell's menu).</summary>
    internal static bool Wanted(Func<string, string, object?>? read = null)
    {
        read ??= (path, name) => { using var key = Registry.CurrentUser.OpenSubKey(path); return key?.GetValue(name); };
        try { return read(KeyPath, ValueName) is int v && v == 1; }
        catch { return false; }
    }

    /// <summary>The starts within the window, and whether another one is allowed (pure: the tests drive it).</summary>
    internal static bool MayStart(List<DateTime> starts, DateTime now)
    {
        starts.RemoveAll(t => now - t > StartWindow);
        return starts.Count < MaxStarts;
    }

    /// <summary>The user changed what KOS Start draws with (<paramref name="last"/>: at the last tick, null at the first): it is started
    /// again. Closed on purpose, so its starts are forgotten: changing it back and forth never reaches <see cref="MaxStarts"/>.</summary>
    internal static bool Redraws(bool? last, bool now, List<DateTime> starts)
    {
        if (last is null || last == now) return false;
        starts.Clear();
        return true;
    }

    /// <summary>The drawing choice, read again only when KOS Start's settings file changed (this runs every tick).</summary>
    bool CpuDrawing()
    {
        try
        {
            var time = File.GetLastWriteTimeUtc(StartMenus.KosStartConfig); // no file: a fixed time, and the default
            if (time != _configTime) (_cpuDrawing, _configTime) = (new KosStartDrawingSetting().Read() == "cpu", time);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // being written: the next tick
        return _cpuDrawing;
    }

    /// <summary>What opens while KOS Start can't: Windows' menu when it is in place, else nothing (it is renamed away).</summary>
    internal static string Fallback(bool windowsStart) => windowsStart ? "Windows' Start menu"
        : "no Start menu (Windows' own is off: Win+R, KosToolbox, then Tweaks › Visuals › Start menu › Windows brings it back)";

    /// <summary>After too many starts: given up until chosen again only when Windows' menu takes over; without it, tried again later.</summary>
    internal static bool GivesUp(bool windowsStart) => windowsStart;

    static bool WindowsStartThere() => File.Exists(KosToolbox.Core.Settings.StartMenus.HostExe);

    /// <summary>Every engine tick. Returns whether KosShell.dll is wanted in Explorer for the Start button.</summary>
    public bool Sync()
    {
        if (!Wanted())
        {
            State = null;
            (_gaveUp, _refusalLogged, _waitWarned) = (false, false, false);
            _starts.Clear();
            (_drawn, _redrawing) = (null, false);
            Close("Another Start menu is chosen: KOS Start closed.");
            return false;
        }
        var running = Running();
        var cpu = CpuDrawing();
        _redrawing = (_redrawing || Redraws(_drawn, cpu, _starts)) && running.Count > 0;
        _drawn = cpu;
        if (_redrawing)
        {
            Close($"KOS Start: closed to start again drawing with the {(cpu ? "processor" : "GPU")}.");
            State = "KOS Start";
            return true;
        }
        _closeAsked = false;
        if (running.Count > 0) { State = "KOS Start"; return true; }
        if (_gaveUp) { State = "KOS Start stopped (ended too often): " + Fallback(true); return true; }
        if (!File.Exists(ExePath)) { Refuse($"KOS Start: {ExePath} is missing; meanwhile: {Fallback(WindowsStartThere())}."); return true; }
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(ExePath) is { } owner) { Refuse($"KOS Start: {owner}"); return true; }
        var now = DateTime.UtcNow;
        if (!MayStart(_starts, now))
        {
            var windows = WindowsStartThere();
            if (GivesUp(windows))
            {
                _gaveUp = true;
                Log.Warn($"KOS Start ended {MaxStarts} times within {StartWindow.TotalMinutes:0} minutes: not started again until KOS Start is chosen again in the toolbox. Windows' Start menu opens meanwhile.");
                _warn(KosToolbox.Core.Text.Txt.EngStartGaveUp);
            }
            else if (!_waitWarned)
            {
                _waitWarned = true;
                Log.Warn($"KOS Start ended {MaxStarts} times within {StartWindow.TotalMinutes:0} minutes: started again once the {StartWindow.TotalMinutes:0} minutes allow. Meanwhile: {Fallback(false)}.");
                _warn(KosToolbox.Core.Text.Txt.EngStartRetries);
            }
            State = "KOS Start stopped (ended too often): " + Fallback(windows);
            return true;
        }
        try
        {
            UserLaunch.StartProgram(ExePath); // with Explorer's token: no Explorer yet is an exception, tried again next tick
            _starts.Add(now);
            _waitWarned = false;
            State = "KOS Start";
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException)
        {
            State = "KOS Start not running yet (no Explorer)";
            if (!_refusalLogged) { Log.Warn($"KOS Start: {ex.Message}"); _refusalLogged = true; }
        }
        return true;
    }

    void Refuse(string text)
    {
        State = "KOS Start missing: " + Fallback(WindowsStartThere());
        if (!_refusalLogged) { Log.Warn(text); _refusalLogged = true; }
    }

    /// <summary>KosStart.exe processes started from the engine's folder (another program of that name isn't touched).</summary>
    static List<int> Running()
    {
        var list = new List<int>();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("KosStart"))
            using (p)
                if (ProcessControl.ImagePath(p.Id) is { } image && string.Equals(image, ExePath, StringComparison.OrdinalIgnoreCase)) list.Add(p.Id);
        return list;
    }

    /// <summary>Another menu is chosen, or it starts again to draw another way: KosStart.exe closes (its window gets WM_CLOSE); one that ignored that on the last tick is ended.</summary>
    void Close(string why)
    {
        var running = Running();
        if (running.Count == 0) { _closeAsked = false; return; }
        if (_closeAsked)
        {
            foreach (var pid in running)
                try { using var p = System.Diagnostics.Process.GetProcessById(pid); p.Kill(); Log.Info($"KOS Start (pid {pid}) didn't close: ended."); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // already ended, or not ours to end
            _closeAsked = false;
            return;
        }
        for (var w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, WindowClass, null)) != IntPtr.Zero;)
            if (GetWindowThreadProcessId(w, out var pid) != 0 && running.Contains((int)pid)) PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
        _closeAsked = true;
        Log.Info(why);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
}
