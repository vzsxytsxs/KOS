using System.Diagnostics;
using System.Runtime.InteropServices;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// What the phone opens (Stream Deck, terminal) runs as the logged-in user and never as administrator, even when this test runs elevated
/// and UAC is off (Explorer's own token is then a full administrator's). Without Explorer (a CI runner's service session) there is no user
/// to run as: it must refuse, not fall back to the caller's token.
/// </summary>
public sealed class UserLaunchTests
{
    [Fact]
    public void A_program_started_for_the_phone_is_never_elevated_and_runs_at_medium_integrity()
    {
        if (UserLaunch.ShellSession() is null)
        {
            Assert.Throws<InvalidOperationException>(() => UserLaunch.StartUnelevated(@"C:\Windows\System32\cmd.exe", "/c exit"));
            return;
        }
        var si = new UserLaunch.StartupInfoEx { Flags = 0x1, ShowWindow = 0 }; // STARTF_USESHOWWINDOW, SW_HIDE
        var (process, thread, pid) = UserLaunch.CreateUnelevated(@"C:\Windows\System32\cmd.exe", "cmd.exe /d /c ping -n 3 127.0.0.1 >nul", 0x08000000, null, ref si); // CREATE_NO_WINDOW
        try
        {
            var token = UserLaunch.TokenOf(pid);
            Assert.NotNull(token);
            Assert.False(token.Value.Elevated);
            Assert.Equal(8192, token.Value.Integrity); // medium
            using var self = Process.GetCurrentProcess();
            Assert.Equal(UserLaunch.ShellSession(), Process.GetProcessById(pid).SessionId);
        }
        finally
        {
            try { Process.GetProcessById(pid).Kill(); } catch (ArgumentException) { } // already ended
            CloseHandle(process);
            CloseHandle(thread);
        }
    }

    [Fact]
    public void A_program_started_unelevated_really_runs_to_its_end()
    {
        if (UserLaunch.ShellSession() is null) return; // covered by the refusal above
        // With UAC off the token's owner and default DACL are Administrators'; left so, the restricted process can't open itself and hangs.
        var pid = UserLaunch.StartUnelevated(Path.Combine(Environment.SystemDirectory, "whoami.exe"), "");
        using var p = Process.GetProcessById(pid);
        Assert.True(p.WaitForExit(10_000), "the program hung at start");
    }

    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
