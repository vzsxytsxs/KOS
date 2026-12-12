using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>When the compositor reading (phase 19 item 1) is taken, from a scripted process list: the frame statistics are this PC's own.</summary>
public class CompositorMonitorTests
{
    // dwm.exe in session 1 with its CPU time and one busy thread (times in 100 ns)
    static ProcessEntry Dwm(long cpu, int pid = 780, long created = 1000, int session = 1, long privateBytes = 200_000_000) =>
        new(pid, 600, "dwm.exe", created, 13, 900, session, 0, [new ThreadEntry(1, 5, 15, 15, 5, 0, 0, cpu)], cpu, 0, privateBytes);

    [Fact]
    public void ReadsEveryThreeSecondsOnlyWhileWanted()
    {
        var m = new CompositorMonitor { IsCompositor = _ => true };
        Assert.Null(m.Tick([Dwm(0)], 1, wanted: false, 0));
        Assert.Null(m.Last);
        Assert.Null(m.Tick([Dwm(0)], 1, wanted: true, 1_000));              // the first one is the starting point of the CPU numbers
        Assert.Null(m.Tick([Dwm(1_000_000)], 1, wanted: true, 3_999));      // not due yet
        var r = m.Tick([Dwm(3_000_000)], 1, wanted: true, 4_000);           // 0.3 s of CPU in 3 s
        Assert.NotNull(r);
        Assert.Equal(0.1, r!.Cpu, 3);
        Assert.Equal(0.1, r.BusiestThread, 3);
        Assert.Equal((780, 200_000_000L), (r.Pid, r.PrivateBytes));
        Assert.True((DateTime.Now - r.At).Duration() < TimeSpan.FromSeconds(5));
        Assert.Same(r, m.Last);
        Assert.Null(m.Tick([Dwm(3_000_000)], 1, wanted: true, 6_000));      // 2 s later: not due
        Assert.False(r.Gamemode);
        Assert.True(m.Tick([Dwm(3_000_000)], 1, wanted: true, 7_000, gamemode: true)!.Gamemode); // what refuses the restart during a game

        Assert.Null(m.Tick([Dwm(3_000_000)], 1, wanted: false, 8_000));     // nobody looks and gamemode is off: forgotten
        Assert.Null(m.Last);
        Assert.Null(m.Tick([Dwm(9_000_000)], 1, wanted: true, 11_000));     // a new starting point, not 0.6 s over 3 s
    }

    [Fact]
    public void ANewDwmOrAnotherSessionsIsNotCompared()
    {
        var m = new CompositorMonitor { IsCompositor = _ => true };
        m.Tick([Dwm(0)], 1, true, 0);
        Assert.Null(m.Tick([Dwm(50_000_000, pid: 990)], 1, true, 3_000));                  // restarted: a starting point again
        Assert.NotNull(m.Tick([Dwm(50_000_000, pid: 990)], 1, true, 6_000));
        Assert.Null(m.Tick([Dwm(90_000_000, pid: 990, created: 2000)], 1, true, 9_000));  // the same pid, another process
        Assert.NotNull(m.Tick([Dwm(90_000_000, pid: 990, created: 2000)], 1, true, 12_000));
        Assert.Null(new CompositorMonitor { IsCompositor = _ => true }.Tick([Dwm(0, session: 2)], 1, true, 0));
        var other = new CompositorMonitor { IsCompositor = _ => true };
        other.Tick([Dwm(0, session: 2), Dwm(0, pid: 781)], 1, true, 0);
        Assert.Equal(781, other.Tick([Dwm(90_000_000, session: 2), Dwm(0, pid: 781)], 1, true, 3_000)?.Pid); // session 2's dwm never counts
    }

    [Fact]
    public void AProgramRenamedDwmIsNeverRead()
    {
        var m = new CompositorMonitor { IsCompositor = pid => pid != 666 }; // 666: a program of the user named dwm.exe, listed first
        m.Tick([Dwm(0, pid: 666), Dwm(0)], 1, true, 0);
        var r = m.Tick([Dwm(90_000_000, pid: 666), Dwm(3_000_000)], 1, true, 3_000);
        Assert.Equal((780, 0.1), (r!.Pid, Math.Round(r.Cpu, 3)));
        Assert.Null(new CompositorMonitor { IsCompositor = _ => false }.Tick([Dwm(0)], 1, true, 0));
        var two = new CompositorMonitor { IsCompositor = _ => true };                       // a second System32 dwm.exe in the session: neither is read
        two.Tick([Dwm(0, pid: 666), Dwm(0)], 1, true, 0);
        Assert.Null(two.Tick([Dwm(90_000_000, pid: 666), Dwm(3_000_000)], 1, true, 3_000));
    }
}
