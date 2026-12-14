using System.Diagnostics;
using System.Runtime.InteropServices;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// What the phone opens (Stream Deck, terminal) runs as the logged-in user and never as administrator, even when this test runs elevated
/// and UAC is off (Explorer's own token is then a full administrator's). Without Explorer (a CI runner's service session) there is no user
/// to run as: it must refuse, not fall back to the caller's token.
/// </summary>
[Collection("Child processes")] // never beside another class that starts cmd /c ping under this process (ReplaySettingsTests' probe): the PING walks below would find its ping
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
            try { Process.GetProcessById(pid).Kill(entireProcessTree: true); } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or AggregateException) { } // already ended; the tree too, or its ping is left without a parent
            CloseHandle(process);
            CloseHandle(thread);
        }
    }

    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

    /// <summary>KOS Bar: under Explorer's level (UAC off: Explorer high, a lowered KosBar medium) Windows gives it no window on the taskbar.</summary>
    [Fact]
    public void KOS_Bar_is_started_at_Explorer_s_own_level_whatever_it_is()
    {
        var si = new UserLaunch.StartupInfoEx { Flags = 0x1, ShowWindow = 0 }; // STARTF_USESHOWWINDOW, SW_HIDE
        const string cmd = @"C:\Windows\System32\cmd.exe", line = "cmd.exe /d /c ping -n 3 127.0.0.1 >nul";
        if (UserLaunch.ShellSession() is null)
        {
            Assert.Throws<InvalidOperationException>(() => UserLaunch.CreateAsShell(cmd, line, 0x08000000, null, ref si));
            return;
        }
        GetWindowThreadProcessId(GetShellWindow(), out var explorer);
        var (process, thread, pid) = UserLaunch.CreateAsShell(cmd, line, 0x08000000, null, ref si); // CREATE_NO_WINDOW
        try
        {
            Assert.NotNull(UserLaunch.TokenOf(explorer));
            Assert.Equal(UserLaunch.TokenOf(explorer), UserLaunch.TokenOf(pid)); // elevated or not, and the integrity level
            Assert.Equal(UserLaunch.ShellSession(), Process.GetProcessById(pid).SessionId);
        }
        finally
        {
            try { Process.GetProcessById(pid).Kill(entireProcessTree: true); } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or AggregateException) { }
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

    [Fact]
    public void The_phone_s_terminal_is_cmd_in_its_own_process_unelevated_and_ended_with_everything_it_started()
    {
        var output = new System.Text.StringBuilder();
        var ended = new ManualResetEventSlim();
        if (UserLaunch.ShellSession() is null)
        {
            Assert.Throws<InvalidOperationException>(() => new PhoneTerminalProcess(_ => { }, _ => { }, allowFullAdminUser: true));
            return;
        }
        string? why = null;
        int child;
        using (var t = new PhoneTerminalProcess(s => { lock (output) output.Append(s); }, w => { why = w; ended.Set(); }, allowFullAdminUser: true)) // the token itself is what this checks
        {
            Assert.NotEqual(Environment.ProcessId, t.Pid);
            Assert.Equal((false, 8192), UserLaunch.TokenOf(t.Pid));
            t.Send("whoami /groups /fo csv /nh");
            t.Send("start /b ping -n 60 127.0.0.1 >nul");
            t.Send("echo done-%COMSPEC:~0,1%");
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(15)) { lock (output) if (output.ToString().Contains("done-")) break; Thread.Sleep(50); }
            string text;
            lock (output) text = output.ToString();
            Assert.Contains("S-1-16-8192", text);     // medium mandatory level
            Assert.DoesNotContain("S-1-16-12288", text); // never high
            clock.Restart(); // a loaded PC can take longer than a fixed half second to start the ping
            while ((child = Process.GetProcessesByName("PING").Select(p => p.Id).FirstOrDefault(id => ParentOf(ParentOf(id)) == t.Pid)) == 0
                && clock.Elapsed < TimeSpan.FromSeconds(10))
                Thread.Sleep(50);
            Assert.NotEqual(0, child); // the ping it started runs, under the terminal (outer cmd, inner cmd, ping)
        }
        Assert.True(ended.Wait(5000));
        Assert.Equal("closed", why);
        var gone = Stopwatch.StartNew(); // the job's kill is asynchronous: waited for, up to a deadline
        while (Running(child) && gone.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(50);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(child)); // the job ended it too
    }

    [Fact]
    public void The_terminal_starts_without_the_tests_bypass_exactly_when_the_account_check_allows_it()
    {
        if (PhoneTerminal.AccountProblem(PhoneTerminal.ReadAccount()) is { } problem)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => new PhoneTerminalProcess(_ => { }, _ => { }));
            Assert.Contains(problem, ex.Message);
            return;
        }
        // UAC off (this PC), a standard account or an administrator's at "Always notify": it opens, still unelevated
        using var t = new PhoneTerminalProcess(_ => { }, _ => { });
        Assert.Equal((false, 8192), UserLaunch.TokenOf(t.Pid));
    }

    [Theory]
    [InlineData("S-1-5-32-544", true)]
    [InlineData("S-1-5-32-551", true)]   // Backup Operators
    [InlineData("S-1-5-21-1-2-3-512", true)] // Domain Admins
    [InlineData("S-1-5-21-1-2-3-519", true)] // Enterprise Admins
    [InlineData("S-1-5-21-1-2-3-513", false)] // Domain Users
    [InlineData("S-1-5-32-545", false)]  // Users
    [InlineData("S-1-5-11", false)]
    public void Administrator_groups_are_made_deny_only(string sid, bool admin) => Assert.Equal(admin, UserLaunch.IsAdminGroup(sid));

    [Fact]
    public void Looking_for_the_terminal_s_ping_skips_a_ping_whose_parent_has_ended()
    {
        // CI run 47914618639: a ping whose parent had exited was on the machine, so walking every PING threw instead of skipping it.
        var before = Process.GetProcessesByName("PING").Select(p => p.Id).ToHashSet();
        // Held to the end: while a handle to the ended cmd is open, Windows doesn't give its pid to another process (one this test host
        // starts would make the ping look like the terminal's).
        using var cmd = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c start \"\" /b ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
        cmd.WaitForExit();
        var mine = Process.GetProcessesByName("PING").Where(p => !before.Contains(p.Id) && ParentOf(p.Id) == cmd.Id).ToList(); // not another program's new ping
        try
        {
            Assert.NotEmpty(mine);
            Assert.All(mine, p => Assert.Equal(0, ParentOf(ParentOf(p.Id)))); // its parent is gone, and that is not an error
            Assert.Equal(0, Process.GetProcessesByName("PING").Select(p => p.Id).FirstOrDefault(id => ParentOf(ParentOf(id)) == Environment.ProcessId)); // the terminal test's walk, over all of them
        }
        finally
        {
            foreach (var p in mine) { try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already ended */ } }
        }
    }

    static bool Running(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return true; }
        catch (ArgumentException) { return false; } // ended
    }

    static int ParentOf(int pid)
    {
        var info = new long[6];
        if (pid == 0) return 0;
        try
        {
            using var p = Process.GetProcessById(pid);
            return NtQueryInformationProcess(p.Handle, 0, info, info.Length * 8, out _) == 0 ? (int)info[5] : 0; // PROCESS_BASIC_INFORMATION.InheritedFromUniqueProcessId
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return 0; // another program's ping (or its parent) ended or can't be opened: it isn't under the terminal, whose chain is still running
        }
    }

    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr process, int cls, long[] info, int length, out int returned);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
