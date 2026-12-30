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

    readonly Action<string, string> _warn;
    readonly List<DateTime> _starts = new();
    string? _gaveUp;
    int _hotkeyTold; // the shortcut (1 to 4) already said to be taken
    bool _closeAsked;

    public ClipHost(Action<string, string> warn) => _warn = warn;

    /// <summary>Off, on, or what is wrong, in the user's language (the status window's line).</summary>
    public volatile string State = Txt.Off;

    /// <summary>Every engine tick.</summary>
    public void Sync()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ClipSettings.Path);
        var running = Running();
        if (!ClipSettings.Enabled(key?.GetValue("Enabled")))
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
            var taken = ClipSettings.TakenHotkey(key?.GetValue("HotkeyChoice"), key?.GetValue("HotkeyTaken"));
            State = taken is null ? Txt.On : Txt.ClipHotkeyTaken(taken);
            var now = taken is null ? 0 : ClipSettings.Choice(key?.GetValue("HotkeyChoice")) + 1;
            if (now != 0 && now != _hotkeyTold) _warn(Txt.ClipTitle, Txt.ClipHotkeyTaken(taken!));
            _hotkeyTold = now;
            return;
        }
        if (_gaveUp is not null) { State = _gaveUp; return; }
        if (!File.Exists(ExePath)) { GiveUp(Txt.ClipExeMissing); return; }
        // The engine is elevated: only a file SYSTEM or Administrators own
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(ExePath) is { } owner) { GiveUp(owner); return; }
        if (UserLaunch.ShellSession() is null) { State = Txt.BarWaitingDesktop; return; }
        if (!StartHost.MayStart(_starts, DateTime.UtcNow)) { GiveUp(Txt.ClipKeptClosing); _warn(Txt.ClipTitle, Txt.ClipKeptClosing); return; }
        _starts.Add(DateTime.UtcNow);
        UserLaunch.StartProgram(ExePath);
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
            foreach (var pid in running)
                try { using var p = Process.GetProcessById(pid); p.Kill(); Log.Info($"KosClip.exe (pid {pid}) didn't close: ended."); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // already ended, or not ours to end
            _closeAsked = false;
            return;
        }
        for (var w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, "KosClip.Window", null)) != IntPtr.Zero;)
            if (GetWindowThreadProcessId(w, out var pid) != 0 && running.Contains((int)pid)) PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
        _closeAsked = true;
        Log.Info("KOS clipboard history: turned off, KosClip.exe closed.");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
}
