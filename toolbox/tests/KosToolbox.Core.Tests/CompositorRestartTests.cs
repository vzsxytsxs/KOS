using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>"Restart the compositor" (phase 19 item 2): when it is refused, which dwm.exe it ends, and which new one counts as back.</summary>
public class CompositorRestartTests
{
    const string Sys = @"C:\Windows\System32";
    static readonly DateTime T0 = new(2026, 12, 12, 2, 0, 0);
    static CompositorRestart.Candidate Dwm(int pid, int session = 1, string? path = @"C:\Windows\System32\dwm.exe", int startedSecondsAfterT0 = -600) =>
        new(pid, path, session, T0.AddSeconds(startedSecondsAfterT0));

    [Fact]
    public void RefusedWhileGamemodeIsOnOrWithoutARecentReading()
    {
        Assert.NotNull(CompositorRestart.Problem(null, T0));
        Assert.NotNull(CompositorRestart.Problem(new CompositorReading { At = T0, Gamemode = true }, T0.AddSeconds(3)));
        Assert.Null(CompositorRestart.Problem(new CompositorReading { At = T0, Gamemode = false, Leak = true }, T0.AddSeconds(3)));
        Assert.Null(CompositorRestart.Problem(new CompositorReading { At = T0 }, T0.AddSeconds(10)));
        Assert.NotNull(CompositorRestart.Problem(new CompositorReading { At = T0 }, T0.AddSeconds(11)));  // the engine stopped: gamemode unknown
        Assert.NotNull(CompositorRestart.Problem(new CompositorReading { At = T0 }, T0.AddSeconds(-11))); // a reading from the future (clock moved)
    }

    [Fact]
    public void OnlyThisSessionsWindowsDwmIsEnded()
    {
        Assert.Equal(780, CompositorRestart.Pick([Dwm(780), Dwm(900, session: 2)], 1, Sys)?.Pid);
        Assert.Equal(780, CompositorRestart.Pick([Dwm(780, path: @"c:\windows\system32\DWM.EXE")], 1, Sys)?.Pid);
        Assert.Null(CompositorRestart.Pick([Dwm(780, path: @"C:\Users\x\dwm.exe")], 1, Sys));       // a look-alike
        Assert.Null(CompositorRestart.Pick([Dwm(780, path: @"C:\Windows\System32\..\Temp\dwm.exe")], 1, Sys));
        Assert.Null(CompositorRestart.Pick([Dwm(780, path: null)], 1, Sys));                         // its path couldn't be read
        Assert.Null(CompositorRestart.Pick([Dwm(780), Dwm(781)], 1, Sys));                            // two in one session: not guessed
        Assert.Null(CompositorRestart.Pick([], 1, Sys));
    }

    [Fact]
    public void BackMeansANewOneInTheSameSessionStartedAfterTheOldEnded()
    {
        var old = Dwm(780);
        Assert.Null(CompositorRestart.Back([old], old, T0, Sys));                                     // the old one, still listed
        var late = Dwm(780, startedSecondsAfterT0: 1);
        Assert.Null(CompositorRestart.Back([late], late, T0, Sys));                                   // its own pid never counts, whatever its start time
        Assert.Null(CompositorRestart.Back([Dwm(990, startedSecondsAfterT0: -30)], old, T0, Sys));     // older than the restart
        Assert.Null(CompositorRestart.Back([Dwm(990, session: 2, startedSecondsAfterT0: 1)], old, T0, Sys));
        Assert.Equal(5988, CompositorRestart.Back([old, Dwm(5988, startedSecondsAfterT0: 1)], old, T0, Sys)?.Pid);
    }
}
