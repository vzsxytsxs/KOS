using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// KOS's clipboard history (shell\clip\KosClip.exe), off until the toolbox's <i>Clipboard history</i> is KOS: <c>HKCU\Software\TheKOS\Clip</c>
/// <c>Enabled</c> = 1. The engine keeps it running with Explorer's own token (never more than Explorer has), starts it again when it ends, at
/// most as often as KOS Start's limit allows (<see cref="StartHost.MayStart"/>), then gives up until the choice is made again. Another choice:
/// its window is asked to close, and it is ended if it doesn't. It isn't closed with the engine: what it keeps in memory would be lost.
/// </summary>
internal sealed class ClipHost
{
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosClip.exe");
    static readonly int Session = Process.GetCurrentProcess().SessionId;

    /// <summary>What <see cref="Sync"/> looks at and does outside this class; the tests give their own.</summary>
    internal sealed record World(Func<string, object?> Setting, Func<List<int>> Running, Func<string?> ExeProblem, Func<bool> Desktop, Action Start,
        Action<List<int>> AskToClose, Action<List<int>> End, Func<DateTime> Now);

    readonly Action<string, string> _warn;
    readonly World _w;
    readonly List<DateTime> _starts = new();
    string? _gaveUp;
    int _hotkeyTold; // the shortcut (1 to 4) already said to be taken
    bool _closeAsked;

    public ClipHost(Action<string, string> warn) : this(warn, new World(Setting, Running, () => ExeProblem(ExePath), () => UserLaunch.ShellSession() is not null,
        () => UserLaunch.StartProgram(ExePath), AskToClose, End, () => DateTime.UtcNow)) { }
    internal ClipHost(Action<string, string> warn, World world) => (_warn, _w) = (warn, world);

    static object? Setting(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ClipSettings.Path);
        return key?.GetValue(name);
    }
    /// <summary>The engine is elevated: it starts only a file SYSTEM or Administrators own.</summary>
    internal static string? ExeProblem(string exe) => File.Exists(exe) ? KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) : Txt.ClipExeMissing;

    /// <summary>Off, on, or what is wrong, in the user's language (the status window's line).</summary>
    public volatile string State = Txt.Off;

    /// <summary>Every engine tick.</summary>
    public void Sync()
    {
        var running = _w.Running();
        if (!ClipSettings.Enabled(_w.Setting("Enabled")))
        {
            _starts.Clear();
            (_gaveUp, _hotkeyTold) = (null, 0);
            State = Txt.Off;
            Close(running);
            return;
        }
        _closeAsked = false;
        if (running.Count > 0)
        {
            var taken = ClipSettings.TakenHotkey(_w.Setting("HotkeyChoice"), _w.Setting("HotkeyTaken"));
            State = taken is null ? Txt.On : Txt.ClipHotkeyTaken(taken);
            var now = taken is null ? 0 : ClipSettings.Choice(_w.Setting("HotkeyChoice")) + 1;
            if (now != 0 && now != _hotkeyTold) _warn(Txt.ClipTitle, Txt.ClipHotkeyTaken(taken!));
            _hotkeyTold = now;
            return;
        }
        if (_gaveUp is not null) { State = _gaveUp; return; }
        if (_w.ExeProblem() is { } problem) { GiveUp(problem); return; }
        if (!_w.Desktop()) { State = Txt.BarWaitingDesktop; return; }
        if (!StartHost.MayStart(_starts, _w.Now())) { GiveUp(Txt.ClipKeptClosing); _warn(Txt.ClipTitle, Txt.ClipKeptClosing); return; }
        _starts.Add(_w.Now());
        _w.Start();
        State = Txt.On;
    }

    void GiveUp(string why)
    {
        _gaveUp = State = why;
        Log.Warn($"KOS clipboard history: {why}");
    }

    /// <summary>The KosClip.exe processes of this session started from the engine's folder.</summary>
    static List<int> Running()
    {
        var list = new List<int>();
        foreach (var p in Process.GetProcessesByName("KosClip"))
            using (p)
                if (p.SessionId == Session && string.Equals(ProcessControl.ImagePath(p.Id), ExePath, StringComparison.OrdinalIgnoreCase)) list.Add(p.Id);
        return list;
    }

    void Close(List<int> running)
    {
        if (running.Count == 0) { _closeAsked = false; return; }
        if (_closeAsked)
        {
            _w.End(running);
            _closeAsked = false;
            return;
        }
        _w.AskToClose(running);
        _closeAsked = true;
        Log.Info("KOS clipboard history: turned off, KosClip.exe closed.");
    }

    static void AskToClose(List<int> running)
    {
        for (var w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, "KosClip.Window", null)) != IntPtr.Zero;)
            if (GetWindowThreadProcessId(w, out var pid) != 0 && running.Contains((int)pid)) PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
    }

    static void End(List<int> running)
    {
        foreach (var pid in running)
            try { using var p = Process.GetProcessById(pid); p.Kill(); Log.Info($"KosClip.exe (pid {pid}) didn't close: ended."); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // already ended, or not ours to end
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
}
