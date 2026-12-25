using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// Opens gamemode programs with Explorer's token (a standard user's while UAC is on), not the elevated engine's: a game or
/// Discord opened this way is the same as one opened from the Start menu.
/// </summary>
public static class UserLaunch
{
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, IntPtr attributes, int impersonation, int type, out SafeAccessTokenHandle duplicate);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessWithTokenW(SafeAccessTokenHandle token, uint logonFlags, string? application, string commandLine, uint flags,
        IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] internal static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] internal static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] internal static extern bool TerminateProcess(IntPtr h, uint code);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    public static void Start(StartEntry entry)
    {
        if (Validation.StartProblem(entry) is { } problem) throw new InvalidOperationException(problem);
        if (!File.Exists(entry.Path)) throw new FileNotFoundException($"{entry.Path} doesn't exist.");
        var commandLine = $"\"{entry.Path}\"{(string.IsNullOrWhiteSpace(entry.Arguments) ? "" : " " + entry.Arguments)}";
        var pi = Create(entry.Path, commandLine);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        Log.Info($"Gamemode: started {commandLine} (pid {pi.dwProcessId})");
    }

    /// <summary>Starts a program (already checked by the caller) as the normal user, without waiting. Its pid and start time (0 when it couldn't be read).</summary>
    internal static (int Pid, long Create) StartProgram(string path)
    {
        var pi = Create(path, $"\"{path}\"");
        GetProcessTimes(pi.hProcess, out var created, out _, out _, out _);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        Log.Info($"Started {path} (pid {pi.dwProcessId}) as the normal user.");
        return ((int)pi.dwProcessId, created);
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);

    /// <summary>Runs a program as the normal user and waits for it: its exit code, or null when it didn't end in time (it's ended then).</summary>
    internal static uint? Run(string path, string commandLine, int timeoutMs)
    {
        var pi = Create(path, commandLine);
        CloseHandle(pi.hThread);
        try
        {
            if (WaitForSingleObject(pi.hProcess, (uint)timeoutMs) == 0 && GetExitCodeProcess(pi.hProcess, out var code)) return code;
            TerminateProcess(pi.hProcess, 1);
            return null;
        }
        finally { CloseHandle(pi.hProcess); }
    }

    /// <summary>
    /// Runs <paramref name="work"/> impersonating Explorer's user: named objects a normal process created are opened with the
    /// rights that user has, so a link planted under such a name can't lead the elevated engine to its own objects.
    /// </summary>
    internal static T AsShellUser<T>(Func<T> work)
    {
        using var token = ShellToken(impersonation: true);
        return System.Security.Principal.WindowsIdentity.RunImpersonated(token, work);
    }

    /// <summary>
    /// Runs <paramref name="work"/> as the signed-in user without administrator rights, whatever UAC is: the token
    /// <see cref="StartUnelevated"/> starts programs with (with UAC off, Explorer's own is a full administrator's). For work asked
    /// for by a program started that way: it is done with that program's rights and no more.
    /// </summary>
    internal static T AsStandardUser<T>(Func<T> work)
    {
        using var shell = ShellToken(impersonation: true);
        using var token = Unelevated(shell);
        return System.Security.Principal.WindowsIdentity.RunImpersonated(token, work);
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool CreateRestrictedToken(SafeAccessTokenHandle existing, uint flags, int disableCount, SidAndAttributes[] disable,
        int deleteCount, IntPtr delete, int restrictCount, IntPtr restrict, out SafeAccessTokenHandle restricted);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(SafeAccessTokenHandle token, int cls, ref SidAndAttributes label, int length);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(SafeAccessTokenHandle token, int cls, IntPtr info, int length, out int returned);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint ResumeThread(IntPtr thread);

    [StructLayout(LayoutKind.Sequential)] struct SidAndAttributes { public IntPtr Sid; public uint Attributes; }

    /// <summary>A game's Play (toolbox Games page, phone): the command <see cref="GameLaunch"/> built, as the signed-in user without administrator rights.</summary>
    public static int Launch(LaunchCommand command) => StartUnelevated(command.Program, command.Arguments);

    /// <summary>
    /// Starts a program as the logged-in user and never with administrator rights (the phone's Stream Deck): Explorer's token with the
    /// Administrators group made deny-only, the privileges cut to a standard user's and the integrity level set to medium. With UAC on,
    /// Explorer's token is already that; with UAC off (KOS's Advanced profile) it is a full administrator's, so it is always restricted.
    /// A program that requires administrator is refused by Windows (error 740), never elevated. Returns the pid.
    /// </summary>
    internal static int StartUnelevated(string path, string arguments)
    {
        var commandLine = $"\"{path}\"{(string.IsNullOrWhiteSpace(arguments) ? "" : " " + arguments)}";
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        var pi = CreateUnelevated(path, commandLine, 0, Path.GetDirectoryName(path), ref si);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return pi.dwProcessId;
    }

    /// <summary>Like <see cref="StartUnelevated"/>, with the caller's flags (CREATE_SUSPENDED, ...) and startup info (pipes); the caller closes the handles.</summary>
    internal static (IntPtr Process, IntPtr Thread, int Pid) CreateUnelevated(string path, string commandLine, uint flags, string? directory, ref StartupInfoEx startup)
    {
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), dwFlags = startup.Flags, wShowWindow = startup.ShowWindow,
            hStdInput = startup.StdInput, hStdOutput = startup.StdOutput, hStdError = startup.StdError };
        var pi = CreateUnelevated(path, commandLine, flags, directory, ref si);
        return (pi.hProcess, pi.hThread, pi.dwProcessId);
    }

    /// <summary>
    /// Starts a program with Explorer's token as it is, so at Explorer's own integrity level (KOS Bar: Windows lets only a program at
    /// the taskbar's level, or above it, put a window on the taskbar and move its windows). With UAC on that is a standard user's token;
    /// with UAC off (KOS's Advanced profile) it is a full administrator's, like everything else Explorer starts there. The caller closes the handles.
    /// </summary>
    internal static (IntPtr Process, IntPtr Thread, int Pid) CreateAsShell(string path, string commandLine, uint flags, string? directory, ref StartupInfoEx startup)
    {
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), dwFlags = startup.Flags, wShowWindow = startup.ShowWindow,
            hStdInput = startup.StdInput, hStdOutput = startup.StdOutput, hStdError = startup.StdError };
        var pi = CreateAsShell(path, commandLine, flags, directory, ref si);
        return (pi.hProcess, pi.hThread, pi.dwProcessId);
    }

    /// <summary>The parts of STARTUPINFO a caller of <see cref="CreateUnelevated(string,string,uint,string?,ref StartupInfoEx)"/> may set.</summary>
    internal struct StartupInfoEx { public int Flags; public short ShowWindow; public IntPtr StdInput, StdOutput, StdError; }

    static ProcessInformation CreateUnelevated(string path, string commandLine, uint flags, string? directory, ref StartupInfo si)
    {
        using var shell = ShellToken(impersonation: false);
        using var token = Unelevated(shell);
        if (!CreateProcessWithTokenW(token, 0, path, commandLine, flags, IntPtr.Zero, directory, ref si, out var pi))
        {
            var error = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"starting {path} failed: {Native.Win32Message(error)}") { HResult = error }; // 740: it requires administrator
        }
        return pi;
    }

    /// <summary>
    /// A standard user's copy of <paramref name="token"/>: the administrator groups deny-only (Administrators and the other built-in
    /// operator groups, and on a domain Domain/Schema/Enterprise Admins and Group Policy Creator Owners: the main groups UAC's filter makes deny-only, not its whole list), no
    /// extra privileges, medium integrity.
    /// </summary>
    static SafeAccessTokenHandle Unelevated(SafeAccessTokenHandle token)
    {
        var groups = AdminGroups(token).Select(Sid).ToArray();
        var medium = Sid("S-1-16-8192");
        try
        {
            // DISABLE_MAX_PRIVILEGE | LUA_TOKEN: only SeChangeNotifyPrivilege is left, and Windows treats it as a filtered (standard) token
            if (!CreateRestrictedToken(token, 0x1 | 0x4, groups.Length, groups.Select(g => new SidAndAttributes { Sid = g }).ToArray(), 0, IntPtr.Zero, 0, IntPtr.Zero, out var restricted))
                throw Error("restricting Explorer's token");
            var label = new SidAndAttributes { Sid = medium, Attributes = 0x20 }; // SE_GROUP_INTEGRITY
            if (!SetTokenInformation(restricted, 25, ref label, Marshal.SizeOf<SidAndAttributes>() + 12)) // TokenIntegrityLevel: the label and its 12-byte SID
            {
                var error = Error("lowering the token to medium integrity");
                restricted.Dispose();
                throw error;
            }
            try { OwnDefaults(restricted); }
            catch { restricted.Dispose(); throw; }
            return restricted;
        }
        finally
        {
            foreach (var g in groups) Marshal.FreeHGlobal(g);
            Marshal.FreeHGlobal(medium);
        }
    }

    /// <summary>The administrator groups in <paramref name="token"/>; always Administrators (deny-only already in a filtered token).</summary>
    internal static List<string> AdminGroups(SafeAccessTokenHandle token)
    {
        var found = new List<string> { "S-1-5-32-544" };
        GetTokenInformation(token, 2, IntPtr.Zero, 0, out var size); // TokenGroups: the size first
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetTokenInformation(token, 2, buffer, size, out _)) throw Error("reading the token's groups");
            var count = Marshal.ReadInt32(buffer);
            for (var i = 0; i < count; i++) // TOKEN_GROUPS: a count, then SID_AND_ATTRIBUTES (a pointer and a DWORD, padded to two pointers)
            {
                var sid = new System.Security.Principal.SecurityIdentifier(Marshal.ReadIntPtr(buffer, IntPtr.Size + i * 2 * IntPtr.Size)).Value;
                if (IsAdminGroup(sid) && !found.Contains(sid)) found.Add(sid);
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return found;
    }

    /// <summary>Administrators, Power Users, Account/Server/Print/Backup/Network Configuration/Cryptographic Operators, Access Control Assistance Operators; on a domain Domain, Schema and Enterprise Admins and Group Policy Creator Owners.</summary>
    internal static bool IsAdminGroup(string sid) =>
        sid is "S-1-5-32-544" or "S-1-5-32-547" or "S-1-5-32-548" or "S-1-5-32-549" or "S-1-5-32-550" or "S-1-5-32-551" or "S-1-5-32-556" or "S-1-5-32-569" or "S-1-5-32-579"
        || (sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) && (sid.EndsWith("-512", StringComparison.Ordinal) || sid.EndsWith("-518", StringComparison.Ordinal)
            || sid.EndsWith("-519", StringComparison.Ordinal) || sid.EndsWith("-520", StringComparison.Ordinal)));

    /// <summary>
    /// The token's owner and default DACL become the user's own: with UAC off they are Administrators', which this token only has
    /// deny-only, so a process started with it couldn't open its own process and thread objects and would hang at start.
    /// </summary>
    static void OwnDefaults(SafeAccessTokenHandle token)
    {
        var buffer = Marshal.AllocHGlobal(256);
        try
        {
            if (!GetTokenInformation(token, 1, buffer, 256, out _)) throw Error("reading the token's user"); // TokenUser: SID_AND_ATTRIBUTES
            var user = Marshal.ReadIntPtr(buffer);
            var owner = user;
            if (!SetTokenPointer(token, 4, ref owner, IntPtr.Size)) throw Error("setting the token's owner"); // TokenOwner
            var sid = new System.Security.Principal.SecurityIdentifier(user);
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor($"D:(A;;GA;;;{sid.Value})(A;;GA;;;SY)", 1, out var descriptor, out _)) throw Error("making the default DACL");
            try
            {
                if (!GetSecurityDescriptorDacl(descriptor, out _, out var dacl, out _)) throw Error("reading the default DACL");
                if (!SetTokenPointer(token, 6, ref dacl, IntPtr.Size)) throw Error("setting the token's default DACL"); // TokenDefaultDacl
            }
            finally { LocalFree(descriptor); }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("advapi32.dll", SetLastError = true, EntryPoint = "SetTokenInformation")] static extern bool SetTokenPointer(SafeAccessTokenHandle token, int cls, ref IntPtr value, int length);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out IntPtr descriptor, out uint size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetSecurityDescriptorDacl(IntPtr descriptor, out bool present, out IntPtr dacl, out bool defaulted);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static IntPtr Sid(string sddl)
    {
        var sid = new System.Security.Principal.SecurityIdentifier(sddl);
        var bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        var p = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        return p;
    }

    /// <summary>A process's token as the checks see it: elevated (TokenElevation) and its integrity level's RID (8192 medium, 12288 high); null if unreadable.</summary>
    internal static (bool Elevated, int Integrity)? TokenOf(int pid)
    {
        using var process = ProcessControl.Open(pid, Native.ProcessQueryLimited);
        if (process is null || !OpenProcessToken(process, 0x0008, out var token)) return null; // TOKEN_QUERY
        using (token)
        {
            var buffer = Marshal.AllocHGlobal(64);
            try
            {
                if (!GetTokenInformation(token, 20, buffer, 4, out _)) return null; // TokenElevation
                var elevated = Marshal.ReadInt32(buffer) != 0;
                if (!GetTokenInformation(token, 25, buffer, 64, out _)) return null; // TokenIntegrityLevel: TOKEN_MANDATORY_LABEL
                var sid = Marshal.ReadIntPtr(buffer);
                var count = Marshal.ReadByte(sid, 1); // SubAuthorityCount; the RID is the last sub-authority
                return (elevated, Marshal.ReadInt32(sid, 8 + 4 * (count - 1)));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    static ProcessInformation Create(string path, string commandLine)
    {
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        return CreateAsShell(path, commandLine, 0, Path.GetDirectoryName(path), ref si);
    }

    static ProcessInformation CreateAsShell(string path, string commandLine, uint flags, string? directory, ref StartupInfo si)
    {
        using var primary = ShellToken(impersonation: false);
        if (!CreateProcessWithTokenW(primary, 0, path, commandLine, flags, IntPtr.Zero, directory, ref si, out var pi))
            throw Error($"starting {path}");
        return pi;
    }

    /// <summary>The session of the logged-in user's Explorer; null when it doesn't run.</summary>
    internal static int? ShellSession()
    {
        if (GetWindowThreadProcessId(GetShellWindow(), out var pid) == 0 || pid == 0) return null;
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.SessionId; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    /// <summary>A copy of Explorer's token: primary, to start a process with it, or for impersonation.</summary>
    static SafeAccessTokenHandle ShellToken(bool impersonation)
    {
        if (GetWindowThreadProcessId(GetShellWindow(), out var shellPid) == 0 || shellPid == 0)
            throw new InvalidOperationException("Explorer isn't running, so the program can't be opened as the normal user.");
        using var shell = ProcessControl.Open(shellPid, Native.ProcessQueryLimited) ?? throw Error("opening Explorer");
        if (!OpenProcessToken(shell, 0x0002, out var token)) throw Error("reading Explorer's token"); // TOKEN_DUPLICATE
        using (token)
        {
            // QUERY | ASSIGN_PRIMARY | DUPLICATE | IMPERSONATE | ADJUST_DEFAULT | ADJUST_SESSIONID; SecurityImpersonation, TokenPrimary or TokenImpersonation.
            if (!DuplicateTokenEx(token, 0x0008 | 0x0001 | 0x0002 | 0x0004 | 0x0080 | 0x0100, IntPtr.Zero, 2, impersonation ? 2 : 1, out var copy))
                throw Error("copying Explorer's token");
            return copy;
        }
    }

    static Exception Error(string what) => new InvalidOperationException($"{what} failed: {Native.Win32Message(Marshal.GetLastWin32Error())}");
}
