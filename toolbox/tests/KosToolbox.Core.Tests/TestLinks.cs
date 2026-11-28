using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>Helpers for the link and owner tests: everything happens inside a temp folder the test owns (a junction needs neither administrator nor developer mode).</summary>
internal static class TestLinks
{
    public static string NewTemp(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        // These temp folders play "TheKOS" (the root AdminFolder.Prepare checks the owner of): the Administrators group owns it, set explicitly where this shell can.
        if (Elevation.IsAdmin) OwnByAdministrators(dir);
        return dir;
    }

    /// <summary>Makes <paramref name="link"/> a junction to <paramref name="target"/> (the link path must not exist).</summary>
    public static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        if (!new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("mklink /J failed");
    }

    /// <summary>Makes the current user the owner of the folder: what a folder a standard user created beforehand looks like.</summary>
    public static void OwnByCurrentUser(string path)
    {
        var info = new DirectoryInfo(path);
        var acl = info.GetAccessControl();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        info.SetAccessControl(acl);
    }

    /// <summary>
    /// Makes the Administrators group the owner of the folder, explicitly: what a folder made by an elevated process is NOT guaranteed to have (with UAC off, the default
    /// owner of the token can be the user; on a CI runner it is the group). Throws if the owner read back is not the group, so a PC that can't do it fails loudly.
    /// </summary>
    public static void OwnByAdministrators(string path)
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var info = new DirectoryInfo(path);
        var acl = info.GetAccessControl();
        acl.SetOwner(admins);
        info.SetAccessControl(acl);
        var owner = new DirectoryInfo(path).GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        if (owner != admins) throw new InvalidOperationException($"{path} is owned by {owner}, not by the Administrators group: this shell can't set it.");
    }

    /// <summary>
    /// For a test that needs an elevated shell: when it isn't, says so in the test output ("NOT RUN") and returns true so the test returns early (xUnit 2 has no runtime
    /// skip). A shell that IS elevated never takes the early return: ElevatedShellTests fails if it then can't set an owner.
    /// </summary>
    public static bool NotElevated(ITestOutputHelper output, [CallerMemberName] string? test = null)
    {
        if (Elevation.IsAdmin) return false;
        output.WriteLine($"NOT RUN ({test}): needs an elevated shell; not exercised in this run.");
        return true;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    struct TokenPrivilege { public uint Count; public long Luid; public uint Attributes; }

    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TokenPrivilege state, uint length, out TokenPrivilege previous, out uint returned);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);

    sealed class PrivilegeScope(List<(string Name, bool WasEnabled)> changed) : IDisposable
    {
        public void Dispose() { foreach (var (name, was) in changed) if (was) SetPrivilege(name, true); }
    }

    /// <summary>Sets the enabled state of a privilege of this process's token and returns whether it was enabled before (false too when the token doesn't hold it).</summary>
    static bool SetPrivilege(string name, bool enable)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x20 | 0x08, out var token)) return false; // TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY
        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid)) return false;
            var state = new TokenPrivilege { Count = 1, Luid = luid, Attributes = enable ? 2u : 0u }; // SE_PRIVILEGE_ENABLED
            if (!AdjustTokenPrivileges(token, false, ref state, (uint)System.Runtime.InteropServices.Marshal.SizeOf<TokenPrivilege>(), out var previous, out _)) return false;
            return previous.Count == 1 && (previous.Attributes & 2) != 0;
        }
        finally { CloseHandle(token); }
    }

    /// <summary>
    /// For the tests that deny an entry's access to everyone: with SeBackupPrivilege or SeRestorePrivilege enabled in the token (it depends on how the test runner was started; a
    /// child process inherits the state) Windows lets a directory listing through a Deny entry, so "an entry that can't be read" would not exist. KOS Setup's own process has them
    /// disabled. The privileges are switched off for this process until the scope is disposed.
    /// </summary>
    public static IDisposable WithoutBackupPrivileges()
    {
        var changed = new List<(string, bool)>();
        foreach (var name in new[] { "SeBackupPrivilege", "SeRestorePrivilege" }) changed.Add((name, SetPrivilege(name, false)));
        return new PrivilegeScope(changed);
    }

    /// <summary>Runs icacls (the only way to write an entry with the generic rights GA or GW: FileSystemAccessRule refuses them).</summary>
    public static void Icacls(string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "icacls.exe"), arguments) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("icacls " + arguments + " failed: " + p.ExitCode);
    }

    public static string Sddl(string path) => new DirectoryInfo(path).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);

    /// <summary>Unlinks every junction without touching its target, then deletes the folder tree.</summary>
    public static void Delete(string dir)
    {
        try { foreach (var d in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories).Where(d => new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList()) Directory.Delete(d); }
        catch (IOException) { /* temp cleanup: left to the OS */ }
        try { Directory.Delete(dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }
}
