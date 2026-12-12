using System.Diagnostics;

namespace KosToolbox.Core.SystemInfo;

/// <summary>
/// "Restart the compositor" (phase 19 item 2; the Stability page's button, never automatic, Risk = High): ends this session's
/// dwm.exe (Windows' own, in System32) and waits for Windows to start it again. Refused while gamemode is on: in the KOS-test VM a
/// restart took a game in exclusive full screen out of it for good (its Present failed from then on) and froze a borderless one for
/// about 6 s (evidence\phase-19\vm\item2-dwm-restart.txt). The choice and the read-back are pure; only <see cref="Restart"/> acts.
/// </summary>
public static class CompositorRestart
{
    /// <summary>How long Windows gets to bring the compositor back (the VM took 0.6 s, once 6.6 s).</summary>
    public static readonly TimeSpan BackWithin = TimeSpan.FromSeconds(20);

    public sealed record Candidate(int Pid, string? Path, int Session, DateTime Started);

    public sealed record Result(bool Done, string? Problem, int OldPid, int NewPid, TimeSpan Took);

    /// <summary>A reading older than this (the engine reads every 3 s while the page is open) can't say gamemode is off now.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Why the button is off now, or null. The last reading says whether gamemode is on: none yet, or one older than <see cref="FreshFor"/>
    /// (the engine stopped, or the page just opened on an old file), refuses too.
    /// </summary>
    public static string? Problem(CompositorReading? last, DateTime now) =>
        last is null || (now - last.At).Duration() > FreshFor ? "No recent reading of the compositor." // TODO Txt (phase 19)
        : last.Gamemode ? "Off while gamemode is on: restarting the compositor can take a game out of full screen." // TODO Txt (phase 19)
        : null;

    /// <summary>This session's compositor: dwm.exe from System32, in <paramref name="session"/>; null when there isn't exactly one.</summary>
    public static Candidate? Pick(IEnumerable<Candidate> dwms, int session, string system32)
    {
        var expected = System.IO.Path.Combine(system32, "dwm.exe");
        var mine = dwms.Where(d => d.Session == session && d.Path is { } p && string.Equals(System.IO.Path.GetFullPath(p), expected, StringComparison.OrdinalIgnoreCase)).ToList();
        return mine.Count == 1 ? mine[0] : null;
    }

    /// <summary>The new compositor, once there: this session's, not the old one, started after it ended.</summary>
    public static Candidate? Back(IEnumerable<Candidate> dwms, Candidate old, DateTime endedAt, string system32) =>
        Pick(dwms.Where(d => d.Pid != old.Pid && d.Started >= endedAt.AddSeconds(-1)), old.Session, system32);

    /// <summary>
    /// Ends this session's dwm.exe and waits for the new one (elevated; the toolbox is). The engine's latest reading is loaded here, not
    /// taken from the page, so a page left open can't restart it after gamemode turned on.
    /// </summary>
    public static Result Restart()
    {
        if (Problem(CompositorHealth.Load(), DateTime.Now) is { } problem) return new(false, problem, 0, 0, TimeSpan.Zero);
        var session = Process.GetCurrentProcess().SessionId;
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (Pick(Running(), session, system32) is not { } old) return new(false, "This session's dwm.exe wasn't found.", 0, 0, TimeSpan.Zero); // TODO Txt (phase 19)
        var clock = Stopwatch.StartNew();
        var endedAt = DateTime.Now;
        try
        {
            using var p = Process.GetProcessById(old.Pid);
            // the same process as picked: a dwm that ended meanwhile and a program of the user that took its pid differ in start time and path
            if (p.SessionId != session || p.ProcessName != "dwm" || p.StartTime != old.Started
                || !string.Equals(Execution.KosApps.ImagePath(p.Id), old.Path, StringComparison.OrdinalIgnoreCase)) return new(false, "The process changed before it could be restarted.", old.Pid, 0, TimeSpan.Zero); // TODO Txt (phase 19)
            p.Kill();
            p.WaitForExit(5000);
            endedAt = DateTime.Now;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new(false, ex.Message, old.Pid, 0, clock.Elapsed);
        }
        while (clock.Elapsed < BackWithin)
        {
            if (Back(Running(), old, endedAt, system32) is { } fresh) return new(true, null, old.Pid, fresh.Pid, clock.Elapsed);
            Thread.Sleep(200);
        }
        return new(false, "Windows didn't start the compositor again within 20 s.", old.Pid, 0, clock.Elapsed); // TODO Txt (phase 19)
    }

    static List<Candidate> Running()
    {
        var list = new List<Candidate>();
        foreach (var p in Process.GetProcessesByName("dwm"))
            using (p)
                try { list.Add(new(p.Id, Execution.KosApps.ImagePath(p.Id), p.SessionId, p.StartTime)); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { list.Add(new(p.Id, null, p.SessionId, DateTime.MinValue)); }
        return list;
    }
}
