using System.Runtime.InteropServices;
using System.Security.Principal;
using KosToolbox.Core.Execution;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Makes the owner of every folder and file the test process creates the same on every PC. The default owner of an elevated token depends on what started the
/// shell: the Administrators group from Explorer, Task Scheduler or a CI runner (with UAC off too: measured 2026-12-16 on a PC and in the VM), the user from Git Bash,
/// whose runtime sets it (with UAC off nothing resets it for the children), and the tests that make "a folder of the administrators" must not depend on which. The sandbox of each test project sets the process token's default owner to the Administrators group (an elevated process may), or, with
/// the environment variable KOS_TEST_TOKEN_OWNER=user, to the current user: that is how to run the whole suite as a shell started from Git Bash. Compiled into the test projects
/// that need it (a link to this file). Does nothing when the shell isn't elevated.
/// </summary>
internal static class TestTokenOwner
{
    const uint TokenAdjustDefault = 0x80, TokenQuery = 0x8, TokenOwnerClass = 4;

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    /// <summary>Sets the default owner of the process token; returns false (and changes nothing) when the shell isn't elevated or Windows refuses.</summary>
    public static bool Apply() => Set(Environment.GetEnvironmentVariable("KOS_TEST_TOKEN_OWNER") == "user"
        ? WindowsIdentity.GetCurrent().User!
        : new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));

    /// <summary>Sets that default owner to <paramref name="owner"/> (a test that does must run alone and call <see cref="Apply"/> after).</summary>
    public static bool Set(SecurityIdentifier owner)
    {
        if (!Elevation.IsAdmin) return false;
        var sid = new byte[owner.BinaryLength];
        owner.GetBinaryForm(sid, 0);
        // TOKEN_OWNER is a struct holding a pointer to the SID: one block with the pointer first, then the SID.
        var block = Marshal.AllocHGlobal(IntPtr.Size + sid.Length);
        IntPtr token = IntPtr.Zero;
        try
        {
            Marshal.WriteIntPtr(block, block + IntPtr.Size);
            Marshal.Copy(sid, 0, block + IntPtr.Size, sid.Length);
            return OpenProcessToken(GetCurrentProcess(), TokenAdjustDefault | TokenQuery, out token) && SetTokenInformation(token, (int)TokenOwnerClass, block, IntPtr.Size);
        }
        finally { if (token != IntPtr.Zero) CloseHandle(token); Marshal.FreeHGlobal(block); }
    }
}
