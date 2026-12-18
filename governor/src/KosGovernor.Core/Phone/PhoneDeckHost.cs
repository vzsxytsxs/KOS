using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.Phone;

namespace KosGovernor.Core;

/// <summary>
/// The Stream Deck on the engine: a button pressed on the phone runs only what the toolbox saved for that id. Tap opens the program as the
/// logged-in user without administrator rights (<see cref="UserLaunch.StartUnelevated"/>) or, when it runs, asks its windows to close
/// (WM_CLOSE, as the X does); hold ends it. Only processes of that exact program in the logged-in user's session are touched.
/// </summary>
internal static class PhoneDeckHost
{
    /// <summary>The ids of the buttons whose program runs now (the phone shows them lit).</summary>
    public static string[] Running(IReadOnlyList<DeckButton> deck)
    {
        if (deck.Count == 0 || UserLaunch.ShellSession() is not { } session) return [];
        return deck.Where(b => Instances(b.Path, session).Count > 0).Select(b => b.Id).ToArray();
    }

    /// <summary>Null when done; otherwise the error the phone gets (docs/phone-api.md).</summary>
    public static string? Press(DeckButton button, bool hold)
    {
        if (button.Unconfirmed) { Log.Warn($"Phone API: Stream Deck button \"{button.Name}\" refused: imported and not confirmed in the toolbox yet."); return "deck-unknown"; }
        if (PhoneDeck.Problem(button) is { } problem) { Log.Warn($"Phone API: Stream Deck button \"{button.Name}\" refused: {problem}"); return "deck-invalid"; }
        if (UserLaunch.ShellSession() is not { } session) return "deck-failed"; // no Explorer: no user to run it as
        var running = Instances(button.Path, session);
        if (hold)
        {
            if (running.Count == 0) return "deck-not-running";
            foreach (var pid in running)
                try { using var p = Process.GetProcessById(pid); p.Kill(); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // already ended
            Log.Info($"Phone API: Stream Deck ended {button.Path} ({running.Count} process(es)).");
            return null;
        }
        if (running.Count > 0)
        {
            var asked = CloseWindows(running);
            Log.Info($"Phone API: Stream Deck asked {button.Path} to close ({asked} window(s)).");
            return asked > 0 ? null : "deck-no-window";
        }
        if (!File.Exists(button.Path)) return "deck-missing";
        try
        {
            var pid = UserLaunch.StartUnelevated(button.Path, button.Arguments);
            Log.Info($"Phone API: Stream Deck opened {button.Path} (pid {pid}) as the logged-in user, without administrator rights.");
            return null;
        }
        catch (InvalidOperationException ex)
        {
            Log.Warn($"Phone API: Stream Deck couldn't open {button.Path}: {ex.Message}");
            return ex.HResult == 740 ? "deck-needs-admin" : "deck-failed"; // ERROR_ELEVATION_REQUIRED: never elevated from the phone
        }
    }

    /// <summary>Processes whose image is exactly <paramref name="path"/>, in the logged-in user's session.</summary>
    internal static List<int> Instances(string path, int session)
    {
        var list = new List<int>();
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using (p)
                try
                {
                    if (p.SessionId == session && ProcessControl.ImagePath(p.Id) is { } image && string.Equals(image, path, StringComparison.OrdinalIgnoreCase))
                        list.Add(p.Id);
                }
                catch (InvalidOperationException) { } // it ended meanwhile
        return list;
    }

    /// <summary>Posts WM_CLOSE to the visible top-level windows (not owned by another) of <paramref name="pids"/>; how many.</summary>
    internal static int CloseWindows(List<int> pids)
    {
        var count = 0;
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero && GetWindowThreadProcessId(h, out var pid) != 0 && pids.Contains((int)pid) // GW_OWNER
                && PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero)) // WM_CLOSE
                count++;
            return true;
        }, IntPtr.Zero);
        return count;
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
}
