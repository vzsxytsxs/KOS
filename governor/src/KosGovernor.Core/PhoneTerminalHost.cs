using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using KosToolbox.Core.Phone;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>A terminal session the phone drives: a line in, the output out (a fake one in the tests).</summary>
public interface IPhoneTerminal : IDisposable
{
    /// <summary>One line typed on the phone (already checked and written to the history).</summary>
    void Send(string line);
}

/// <summary>
/// The phone's terminal on the engine: <c>cmd.exe</c> in a process of its own, never inside the engine, started as the logged-in user without
/// administrator rights (<see cref="UserLaunch.CreateUnelevated"/>: Administrators deny-only, medium integrity) and with no window. Its input
/// and output go through two named pipes with random names (128 bits), made first-instance-only and openable only by that user, SYSTEM and
/// Administrators; the engine checks that the process at the other end is the one it started. Everything runs in a job that ends it, and
/// all it started, when the session closes or the engine stops.
/// </summary>
internal sealed class PhoneTerminalProcess : IPhoneTerminal
{
    const int ChunkChars = 4096;
    internal static TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    readonly SafeFileHandle _job;
    readonly NamedPipeServerStream _input;
    readonly NamedPipeServerStream _output;
    readonly Action<string> _onOutput;
    readonly Action<string> _onEnded;
    readonly int _pid;
    int _ended;

    /// <param name="onOutput">The output as it comes (UTF-8 text; called on the reading thread).</param>
    /// <param name="onEnded">Once, when the session ends: "exited" (cmd closed) or "closed" (disposed).</param>
    /// <param name="allowFullAdminUser">Tests only: run whatever <see cref="PhoneTerminal.AccountProblem"/> says (the restricted token itself is what they check).</param>
    public PhoneTerminalProcess(Action<string> onOutput, Action<string> onEnded, bool allowFullAdminUser = false)
    {
        (_onOutput, _onEnded) = (onOutput, onEnded);
        if (!allowFullAdminUser && PhoneTerminal.AccountProblem(PhoneTerminal.ReadAccount()) is { } problem)
            throw new InvalidOperationException($"The signed-in account can't have a terminal ({problem}): docs/phone-api.md, Terminal.");
        var name = "KOS-terminal-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!; // the engine runs as the logged-in user (its task's interactive token)
        _input = Pipe(name + "-in", PipeDirection.Out, user);
        _output = Pipe(name + "-out", PipeDirection.In, user);
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        // The outer cmd (as the user) opens the pipes and gives them to the inner one as its input and output. /d: no AutoRun commands
        // from the registry; UTF-8 output.
        var line = $"cmd.exe /d /q /c \"\"{cmd}\" /d /q /k chcp 65001>nul <\\\\.\\pipe\\{name}-in >\\\\.\\pipe\\{name}-out 2>&1\"";
        try
        {
            (_job, _pid) = StartInJob(cmd, line, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "the terminal");
            try
            {
                Accept(_input, _pid);
                Accept(_output, _pid);
            }
            catch { _job.Dispose(); throw; } // ends whatever started
        }
        catch
        {
            _input.Dispose();
            _output.Dispose();
            throw;
        }
        new Thread(Read) { IsBackground = true, Name = "KOS phone terminal" }.Start();
    }

    /// <summary>
    /// Starts <paramref name="exe"/> as the logged-in user without administrator rights (<see cref="UserLaunch.CreateUnelevated"/>), with no
    /// window, inside a job that ends it and all it started when the job's handle closes (disposed, or the engine stops). CREATE_SUSPENDED: in
    /// the job before it runs anything. Also KOS Replay's process (<see cref="ReplayHost"/>).
    /// </summary>
    internal static (SafeFileHandle Job, int Pid) StartInJob(string exe, string commandLine, string directory, string what)
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        try
        {
            if (job.IsInvalid) throw Error("creating the job");
            var limits = new ExtendedLimits { BasicLimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>())) throw Error("limiting the job");
            var si = new UserLaunch.StartupInfoEx { Flags = 0x1, ShowWindow = 0 }; // STARTF_USESHOWWINDOW, SW_HIDE
            var (process, thread, pid) = UserLaunch.CreateUnelevated(exe, commandLine, 0x4 | 0x08000000, directory, ref si); // CREATE_SUSPENDED | CREATE_NO_WINDOW
            try
            {
                if (!AssignProcessToJobObject(job, process)) { TerminateProcess(process, 1); throw Error($"putting {what} in its job"); }
                UserLaunch.ResumeThread(thread);
            }
            finally { CloseHandle(thread); CloseHandle(process); }
            return (job, pid);
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    /// <summary>The terminal's process (tests check its token).</summary>
    public int Pid => _pid;

    internal static NamedPipeServerStream Pipe(string name, PipeDirection direction, System.Security.Principal.SecurityIdentifier user)
    {
        // Only the user (read and write), SYSTEM and Administrators
        var security = new PipeSecurity();
        security.SetSecurityDescriptorSddlForm($"D:P(A;;GRGW;;;{user.Value})(A;;GA;;;SY)(A;;GA;;;BA)", AccessControlSections.Access);
        var pipe = NamedPipeServerStreamAcl.Create(name, direction, 1, PipeTransmissionMode.Byte, PipeOptions.FirstPipeInstance | PipeOptions.Asynchronous, 0, 0, security,
            HandleInheritability.None, PipeAccessRights.ChangePermissions | PipeAccessRights.TakeOwnership);
        try { MediumLabel(pipe.SafePipeHandle); }
        catch { pipe.Dispose(); throw; }
        return pipe;
    }

    /// <summary>
    /// Labels the pipe medium integrity, so the unelevated terminal may write it: an object the elevated engine makes is labelled high
    /// (no write up from medium). Set on the open handle (WRITE_OWNER): a label in the descriptor at creation would need SeSecurityPrivilege.
    /// </summary>
    static void MediumLabel(SafePipeHandle pipe)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor("S:(ML;;NW;;;ME)", 1, out var descriptor, out _)) throw Error("making the integrity label");
        try
        {
            if (!GetSecurityDescriptorSacl(descriptor, out _, out var sacl, out _)) throw Error("reading the integrity label");
            var error = SetSecurityInfo(pipe, 6, 0x10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl); // SE_KERNEL_OBJECT, LABEL_SECURITY_INFORMATION
            if (error != 0) throw new InvalidOperationException($"labelling the terminal's pipe failed: {Native.Win32Message((int)error)}");
        }
        finally { LocalFree(descriptor); }
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out IntPtr descriptor, out uint size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetSecurityDescriptorSacl(IntPtr descriptor, out bool present, out IntPtr sacl, out bool defaulted);
    [DllImport("advapi32.dll")] static extern uint SetSecurityInfo(SafePipeHandle handle, int type, uint info, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    /// <summary>Waits for the terminal to open the pipe and checks it is that process; anything else ends the session.</summary>
    internal static void Accept(NamedPipeServerStream pipe, int pid)
    {
        // Waits for the connection or the process's end, whichever comes first: a child that exits without opening its pipes (bad
        // arguments, a missing DLL) never holds the caller for the whole timeout.
        using var stop = new CancellationTokenSource();
        var connect = pipe.WaitForConnectionAsync(stop.Token);
        Process? child = null;
        try { child = Process.GetProcessById(pid); }
        catch (ArgumentException) { } // ended already: only a connection made before counts
        using (child)
        {
            Task.WaitAny([connect, child?.WaitForExitAsync(stop.Token) ?? Task.CompletedTask], ConnectTimeout);
            if (!connect.IsCompleted) ((IAsyncResult)connect).AsyncWaitHandle.WaitOne(250); // it may have connected just before it ended
            stop.Cancel();
            if (!connect.IsCompletedSuccessfully)
                throw new InvalidOperationException(child is null || child.HasExited ? "the program ended before opening its pipes" : "the terminal didn't open its pipes");
        }
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var client) || client != pid)
            throw new InvalidOperationException($"another process (pid {client}) opened the terminal's pipe");
    }

    public void Send(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\r\n");
        try { _input.Write(bytes); _input.Flush(); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { End("exited"); } // cmd is gone
    }

    void Read()
    {
        var decoder = Encoding.UTF8.GetDecoder(); // a character split between two reads is kept for the next
        var bytes = new byte[ChunkChars];
        var chars = new char[ChunkChars + 4];
        try
        {
            int read;
            while ((read = _output.Read(bytes, 0, bytes.Length)) > 0)
            {
                var n = decoder.GetChars(bytes, 0, read, chars, 0);
                if (n > 0) _onOutput(new string(chars, 0, n));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { } // the pipe closed
        End("exited");
    }

    void End(string why)
    {
        if (Interlocked.Exchange(ref _ended, 1) == 1) return;
        _job.Dispose(); // KILL_ON_JOB_CLOSE: cmd and everything it started end
        try { _input.Dispose(); } catch (IOException) { } // the pipe broke already
        _onEnded(why);
    }

    public void Dispose()
    {
        End("closed");
        _output.Dispose();
    }

    static Exception Error(string what) => new InvalidOperationException($"{what} failed: {Native.Win32Message(Marshal.GetLastWin32Error())}");

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint BasicLimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(SafeFileHandle job, int cls, ref ExtendedLimits info, int length);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}