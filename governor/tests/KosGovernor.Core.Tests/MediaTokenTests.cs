using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// "Open without administrator rights", the optional setting of KOS Photos and KOS Video (shell\media\Token.cpp), through
/// shell\bin\KosMediaCore.dll. Off (the default), the app stays in its process. On, a process with administrator rights starts
/// another one under a standard user's token and that one doesn't start a third; one without those rights has nothing to leave.
/// The tests that need administrator rights say so by failing on the other side's expectation, never by being skipped: where the
/// tests run without them (a PC with UAC on), "on" must not start anything; where they run with them (CI), it must.
/// </summary>
public sealed class MediaTokenTests : IDisposable
{
    const string D = "KosMediaCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaLeaveAdmin(string key, string exe, string commandLine, out uint processId);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaOpenWithoutAdmin(string key, int set);
    [DllImport(D)] static extern int KosMediaIsElevated();

    [DllImport("kernel32.dll", SetLastError = true)] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint id);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(SafeAccessTokenHandle token, int what, byte[] buffer, int size, out int needed);

    const int Stay = 0, Left = 1, Failed = 2;
    const string Marker = "KOS_MEDIA_WITHOUT_ADMIN";
    static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
    static readonly string Sleeper = Path.Combine(System32, @"WindowsPowerShell\v1.0\powershell.exe");
    const string SleeperLine = "powershell.exe -NoProfile -NonInteractive -Command Start-Sleep -Seconds 60";

    readonly string _key = @"Software\TheKOS-test-" + Guid.NewGuid().ToString("N");
    readonly List<Process> _started = [];

    static MediaTokenTests() => NativeLibrary.Load(MediaDll());

    static string MediaDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "media", "Token.cpp")))
                {
                    var dll = Path.Combine(dir.FullName, "shell", "bin", D);
                    Assert.True(File.Exists(dll), $"{dll} is missing: run shell\\build.cmd first.");
                    return dll;
                }
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    public void Dispose()
    {
        foreach (var p in _started)
            using (p)
                try { p.Kill(); p.WaitForExit(5000); }
                catch (InvalidOperationException) { } // it already ended
        Registry.CurrentUser.DeleteSubKeyTree(_key, false);
    }

    /// <summary>What a process's token says: read while the process runs.</summary>
    sealed record Token(bool Elevated, string Integrity, bool Administrator, int[] Privileges);

    static Token TokenOf(Process process)
    {
        using var handle = OpenProcess(0x1000, false, (uint)process.Id); // PROCESS_QUERY_LIMITED_INFORMATION
        Assert.False(handle.IsInvalid, "OpenProcess: " + Marshal.GetLastWin32Error());
        Assert.True(OpenProcessToken(handle, 0x0008 | 0x0002, out var token), "OpenProcessToken: " + Marshal.GetLastWin32Error()); // TOKEN_QUERY | TOKEN_DUPLICATE
        using (token)
        {
            byte[] Read(int what)
            {
                GetTokenInformation(token, what, [], 0, out var size);
                var buffer = new byte[size];
                Assert.True(GetTokenInformation(token, what, buffer, size, out _), $"GetTokenInformation({what}): {Marshal.GetLastWin32Error()}");
                return buffer;
            }
            var elevated = BitConverter.ToInt32(Read(20)) != 0;                 // TokenElevation
            var label = Read(25);                                              // TokenIntegrityLevel: a pointer to the SID, then the SID
            var integrity = new SecurityIdentifier(label, IntPtr.Size * 2).Value; // TOKEN_MANDATORY_LABEL is SID_AND_ATTRIBUTES: the SID follows it
            var privileges = Read(3);                                          // TokenPrivileges: a count, then LUID (8 bytes) and attributes (4) each
            var ids = Enumerable.Range(0, BitConverter.ToInt32(privileges)).Select(i => BitConverter.ToInt32(privileges, 4 + i * 12)).Order().ToArray();
            using var identity = new WindowsIdentity(token.DangerousGetHandle());
            return new Token(elevated, integrity, new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator), ids);
        }
    }

    int Leave(out Process? started, string? exe = null)
    {
        var result = KosMediaLeaveAdmin(_key, exe ?? Sleeper, SleeperLine, out var id);
        started = id == 0 ? null : Process.GetProcessById((int)id);
        if (started is not null) _started.Add(started);
        return result;
    }

    [Fact]
    public void TheSettingIsOffUntilItIsTurnedOn_AndOnlyOneMeansOn()
    {
        Assert.Equal(0, KosMediaOpenWithoutAdmin(_key, -1)); // no key at all: off
        Assert.Equal(1, KosMediaOpenWithoutAdmin(_key, 1));
        Assert.Equal(1, Registry.CurrentUser.OpenSubKey(_key)!.GetValue("OpenWithoutAdmin"));
        Assert.Equal(RegistryValueKind.DWord, Registry.CurrentUser.OpenSubKey(_key)!.GetValueKind("OpenWithoutAdmin"));
        Assert.Equal(0, KosMediaOpenWithoutAdmin(_key, 0));
        Assert.Equal(0, Registry.CurrentUser.OpenSubKey(_key)!.GetValue("OpenWithoutAdmin"));
        using (var key = Registry.CurrentUser.CreateSubKey(_key))
        {
            key.SetValue("OpenWithoutAdmin", 2, RegistryValueKind.DWord);
            Assert.Equal(0, KosMediaOpenWithoutAdmin(_key, -1));
            key.SetValue("OpenWithoutAdmin", "1", RegistryValueKind.String); // not a number: off
            Assert.Equal(0, KosMediaOpenWithoutAdmin(_key, -1));
        }
    }

    [Fact]
    public void Off_TheAppStaysInItsProcess()
    {
        Assert.Equal(Stay, Leave(out var started));
        Assert.Null(started);
        KosMediaOpenWithoutAdmin(_key, 0);
        Assert.Equal(Stay, Leave(out started));
        Assert.Null(started);
    }

    [Fact]
    public void On_AProcessWithAdministratorRightsStartsOneWithoutThem()
    {
        KosMediaOpenWithoutAdmin(_key, 1);
        var result = Leave(out var started);
        if (KosMediaIsElevated() == 0)
        {
            // nothing to leave: these tests are running without administrator rights (CI runs them with)
            Assert.Equal(Stay, result);
            Assert.Null(started);
            return;
        }
        Assert.Equal(Left, result);
        Assert.NotNull(started);
        Assert.False(started!.WaitForExit(1500), "the process started under the new token ended at once: it couldn't run with it");
        var token = TokenOf(started);
        Assert.False(token.Elevated);
        Assert.Equal("S-1-16-8192", token.Integrity);      // medium
        Assert.False(token.Administrator);                 // the group is there to deny only
        Assert.Equal([23], token.Privileges);              // SeChangeNotifyPrivilege, the one every program has
        Assert.Equal(WindowsIdentity.GetCurrent().User, UserOf(started)); // still the same user
        Assert.Null(Environment.GetEnvironmentVariable(Marker)); // the mark was for the new process only
    }

    static SecurityIdentifier? UserOf(Process process)
    {
        using var handle = OpenProcess(0x1000, false, (uint)process.Id);
        Assert.True(OpenProcessToken(handle, 0x0008, out var token));
        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle())) return identity.User;
    }

    [Fact]
    public void On_TheProcessThatWasStartedThatWayStartsNoOther()
    {
        KosMediaOpenWithoutAdmin(_key, 1);
        Environment.SetEnvironmentVariable(Marker, "1"); // what the second process finds in its environment
        try
        {
            Assert.Equal(Stay, Leave(out var started));
            Assert.Null(started);
            Assert.Equal("1", Environment.GetEnvironmentVariable(Marker));
        }
        finally { Environment.SetEnvironmentVariable(Marker, null); }
    }

    [Fact]
    public void On_AStartThatFailsSaysSo_AndTheAppGoesOn()
    {
        KosMediaOpenWithoutAdmin(_key, 1);
        var result = Leave(out var started, Path.Combine(System32, "kos-no-such-program.exe"));
        Assert.Null(started);
        Assert.Equal(KosMediaIsElevated() == 0 ? Stay : Failed, result);
        Assert.Null(Environment.GetEnvironmentVariable(Marker));
    }

    /// <summary>What is left when the start fails: the process's own privileges go. Looked at in another process (rundll32 runs the
    /// DLL's own DropPrivileges), since the tests' process must keep its own.</summary>
    [Fact]
    public void DroppingPrivilegesLeavesOnlyTheOneEveryProgramHas()
    {
        var process = Process.Start(new ProcessStartInfo(Path.Combine(System32, "rundll32.exe"), $"\"{MediaDll()}\",KosMediaDropPrivileges") { UseShellExecute = false })!;
        _started.Add(process);
        int[] privileges = [];
        for (var i = 0; i < 50 && !process.HasExited; i++) // it starts, loads the DLL, drops them
        {
            privileges = TokenOf(process).Privileges;
            if (privileges.Length == 1) break;
            Thread.Sleep(100);
        }
        Assert.False(process.HasExited, "rundll32 ended: the entry point wasn't found or it failed");
        Assert.Equal([23], privileges);
    }
}
