using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode closes and ends a game's processes with the signed-in user's rights, never the engine's: a process Windows wouldn't let
/// that user end isn't taken, whatever the library says about it. Tried for real on this test's own process, asked for as its own
/// user and as one that may not end it (Windows' anonymous user). Which processes a user may end is Windows' own access check, and
/// nothing here adds to it: on a PC with UAC off it let a standard user's token end that user's programs that run with
/// administrator rights, so no test here says it can't. With UAC on it was not tried.
/// </summary>
public sealed class UserProcessesTests
{
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, IntPtr attributes, int impersonation, int type, out SafeAccessTokenHandle duplicate);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool ImpersonateAnonymousToken(IntPtr thread);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool RevertToSelf();

    /// <summary>Runs work as a copy of this process's own token: the user who may end it.</summary>
    static SafeProcessHandle? AsItsUser(Func<SafeProcessHandle?> work)
    {
        Assert.True(OpenProcessToken(GetCurrentProcess(), 0x0002, out var own)); // TOKEN_DUPLICATE
        using (own)
        {
            Assert.True(DuplicateTokenEx(own, 0x0008 | 0x0004, IntPtr.Zero, 2, 2, out var copy)); // QUERY | IMPERSONATE; SecurityImpersonation, TokenImpersonation
            using (copy) return WindowsIdentity.RunImpersonated(copy, work);
        }
    }

    /// <summary>Runs work as Windows' anonymous user, whom no process's access list lets in.</summary>
    static SafeProcessHandle? AsNobody(Func<SafeProcessHandle?> work)
    {
        Assert.True(ImpersonateAnonymousToken(GetCurrentThread()));
        try { return work(); }
        finally { Assert.True(RevertToSelf()); }
    }

    static void Close(List<(int Pid, SafeProcessHandle Process)> taken) { foreach (var (_, process) in taken) process.Dispose(); }

    [Fact]
    public void AProcessIsTaken_OnlyWithTheRightsOfTheUserAskedAs()
    {
        var me = Environment.ProcessId;
        string? seen = null;
        var taken = UserProcesses.Open([me], path => { seen = path; return true; }, AsItsUser);
        try
        {
            Assert.Equal(new[] { me }, taken.Select(t => t.Pid));                   // as this process's own user: taken
            Assert.Equal(Environment.ProcessPath, seen, ignoreCase: true);          // and asked about by its own program file
        }
        finally { Close(taken); }

        // As a user who may not end it: not taken, and its program file is never asked about. (The engine itself could open it.)
        Assert.Empty(UserProcesses.Open([me], _ => throw new Xunit.Sdk.XunitException("taken as a user that may not end it"), AsNobody));
        Assert.Empty(UserProcesses.Open([me], _ => false, AsItsUser));               // not the program asked for
        Assert.Empty(UserProcesses.Open([me], _ => true, _ => throw new InvalidOperationException("Explorer isn't running"))); // nobody to ask as
        Assert.Empty(UserProcesses.Open([0, -1], _ => true, AsItsUser));             // no such process
    }

    [Fact]
    public void WhatWasTaken_IsEnded()
    {
        var name = "KosCouchTest" + Guid.NewGuid().ToString("N")[..12];
        var waitfor = Path.Combine(Environment.SystemDirectory, "waitfor.exe");     // waits for a signal nobody sends
        using var child = Process.Start(new ProcessStartInfo(waitfor, $"{name} /t 120") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            Assert.Empty(UserProcesses.Open([child.Id], path => !path.Equals(waitfor, StringComparison.OrdinalIgnoreCase), AsItsUser));
            Assert.Empty(UserProcesses.Open([child.Id], _ => true, AsNobody));
            Assert.False(child.HasExited);
            Assert.Equal(1, UserProcesses.End(UserProcesses.Open([child.Id], path => path.Equals(waitfor, StringComparison.OrdinalIgnoreCase), AsItsUser)));
            Assert.True(child.WaitForExit(10_000));
            Assert.Equal(1, child.ExitCode);
            Assert.Equal(0, UserProcesses.End([]));
        }
        finally
        {
            try { child.Kill(); }
            catch (InvalidOperationException) { } // ended, as it should have
        }
    }

    /// <summary>The engine asks as the signed-in user. Without Explorer (a CI runner's service session) there is nobody to ask as,
    /// and nothing is taken; with it, only what was asked for can be.</summary>
    [Fact]
    public void TheEngineAsksAsTheSignedInUser_AndTakesNothingWithoutOne()
    {
        var taken = UserProcesses.Open([Environment.ProcessId], _ => true);
        try
        {
            if (UserLaunch.ShellSession() is null) Assert.Empty(taken);
            else Assert.All(taken, t => Assert.Equal(Environment.ProcessId, t.Pid));
        }
        finally { Close(taken); }
    }

    /// <summary>That user is never an administrator, whatever UAC is: with it off, Explorer's own token is a full administrator's,
    /// and the couch app that asks doesn't run with it. Where there is no Explorer there is no such user (the test above).</summary>
    [Fact]
    public void TheUserAskedAs_IsNotAnAdministrator()
    {
        if (UserLaunch.ShellSession() is null) return;
        Assert.False(UserLaunch.AsStandardUser(() =>
        {
            using var who = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(who).IsInRole(WindowsBuiltInRole.Administrator);
        }));
    }

    /// <summary>The engine's look at the processes running now tells two games with a program of the same name apart by the program
    /// file it reads itself: this test's own process, whose name the map gives to another game, is the game's whose folder it runs from.</summary>
    [Fact]
    public void TheGameRunningNow_IsTheOneWhoseFolderItsProcessRunsFrom()
    {
        using var me = Process.GetCurrentProcess();
        var file = ProcessControl.ImagePath(me.Id)!;
        var name = GameList.Key(Path.GetFileName(file));
        var byName = new LibraryGame { Id = "epic:other", Name = "Other", Launcher = "Epic", Folder = @"Q:\Games\Other", Programs = [name] };
        var here = new LibraryGame { Id = "steam:here", Name = "Here", Launcher = "Steam", Folder = Path.GetDirectoryName(file)! };
        LibraryGame[] games = [byName, here];
        var programs = Engine.LibraryPrograms(games, null);
        Assert.Same(byName, programs[name]); // the name alone says the other game

        var found = CouchHost.RunningNow(me.SessionId, programs, here.Id, games);
        Assert.Equal(here.Id, found?.Game.Id);
        Assert.Contains(me.Id, found!.Pids);
    }
}
