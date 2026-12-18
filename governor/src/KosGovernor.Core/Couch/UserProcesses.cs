using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// The processes couch mode may close or end, taken with the rights the couch app itself runs with (the signed-in user without
/// administrator rights, whatever UAC is) and never with the engine's. Which processes are "the game's" comes from data any program
/// of that user can write (a store's manifest, a game added by hand, a process's name), so each one is opened for ending as that
/// user: a process Windows wouldn't let them end doesn't open, whatever the library says about its folder, and the engine ends
/// nothing the program that asked couldn't end itself. Which processes those are is Windows' own access check, and nothing here
/// adds to it. The program file is read from the handle that is kept, so the process checked is the process closed or ended,
/// whatever becomes of its number meanwhile.
/// </summary>
internal static class UserProcesses
{
    /// <summary>
    /// Those of <paramref name="pids"/> the signed-in user could end and whose program file <paramref name="mine"/> takes, each open
    /// for ending; the caller closes the handles (<see cref="End"/> does). Without Explorer there is no user to ask as: none.
    /// </summary>
    internal static List<(int Pid, SafeProcessHandle Process)> Open(IEnumerable<int> pids, Func<string, bool> mine) => Open(pids, mine, UserLaunch.AsStandardUser);

    /// <summary>The same with the user given (<paramref name="asUser"/> runs its work as that user): what the tests drive.</summary>
    internal static List<(int Pid, SafeProcessHandle Process)> Open(IEnumerable<int> pids, Func<string, bool> mine, Func<Func<SafeProcessHandle?>, SafeProcessHandle?> asUser)
    {
        var open = new List<(int, SafeProcessHandle)>();
        foreach (var pid in pids)
        {
            SafeProcessHandle? process;
            try { process = asUser(() => ProcessControl.Open(pid, Native.ProcessTerminate | Native.ProcessQueryLimited)); }
            catch (InvalidOperationException) { continue; } // no Explorer: nobody to ask as, so it isn't taken
            if (process is null) continue;
            if (ProcessControl.ImagePath(process) is { } path && mine(path)) open.Add((pid, process));
            else process.Dispose();
        }
        return open;
    }

    /// <summary>Ends them and closes the handles; how many were ended.</summary>
    internal static int End(List<(int Pid, SafeProcessHandle Process)> open)
    {
        var ended = 0;
        foreach (var (_, process) in open)
            using (process)
                if (Native.TerminateProcess(process, 1)) ended++;
        return ended;
    }
}
