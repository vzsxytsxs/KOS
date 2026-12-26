using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>A command run as TrustedInstaller ended with another exit code than 0 (or superUser couldn't run it, or it timed out). The message says which and is the toast.</summary>
public sealed class TrustedInstallerException(string message, int exitCode) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>
/// For what administrators may not change (protected keys, services, tasks, system files): the command runs as TrustedInstaller through superUser
/// (superUser64.exe in Windows' folder, from the KOS image or KOS Setup), as the KOS scripts do. `/ws` waits for the command, shares the hidden console of
/// ProcessRunner (no window) and returns the command's exit code: 0 or <see cref="TrustedInstallerException"/>. What is read back afterwards only
/// checks the result. The arguments are built from the catalog (path, name, type, value), never from free text.
/// </summary>
static class TrustedInstaller
{
    /// <summary>Where the KOS image and KOS Setup put superUser (administrators-only Windows folder, as PowerRun was).</summary>
    internal static string Exe { get; set; } = Path.Combine(ProcessRunner.WindowsFolder, "superUser64.exe"); // tests set it
    public static bool Available => Elevation.IsAdmin && Problem is null;
    /// <summary>Null when superUser is there; otherwise what to do (an install older than superUser: KOS Setup puts it in place). Never another program in its place.</summary>
    public static string? Problem => File.Exists(Exe) ? null : Txt.SuperUserMissing(Exe);

    /// <summary>Runs superUser (tests replace it): file, arguments, timeout.</summary>
    internal static Func<string, string, TimeSpan, ProcessResult> Runner = (file, args, timeout) => ProcessRunner.Run(file, args, timeout);

    /// <summary>superUser's own failures with /w: -(1000000 + 1..6) (bad argument, no SeDebugPrivilege, TrustedInstaller service, process creation, other, exit code).</summary>
    internal static bool SuperUserFailed(int code) => code is <= -1000001 and >= -1000006;

    /// <summary>
    /// superUser's command line: /ws (wait, same console, the command's exit code), then the target by its full path in quotes, then its arguments.
    /// A full path can't start with / or -, which superUser would read as one of its options, and is never looked up through PATH or the current folder.
    /// </summary>
    internal static string Arguments(string target, string args)
    {
        if (!Path.IsPathFullyQualified(target) || target.Contains('"')) throw new ArgumentException($"Unexpected program for TrustedInstaller: {target}");
        return "/ws " + ProcessRunner.Quote(target) + (args.Length > 0 ? " " + args : "");
    }

    /// <summary>Runs <paramref name="target"/> as TrustedInstaller and waits for it; anything but exit code 0 is a <see cref="TrustedInstallerException"/>, in the log too.</summary>
    internal static void Run(string target, string args, TimeSpan timeout)
    {
        if (Problem is { } missing) throw new UnauthorizedAccessException(missing);
        var command = $"{Path.GetFileName(target)} {args}".Trim();
        Log.Info($"As TrustedInstaller (superUser): {command}");
        var r = Runner(Exe, Arguments(target, args), timeout);
        if (!r.TimedOut && r.ExitCode == 0) return;
        var message = r.TimedOut ? Txt.TrustedInstallerTimedOut(command, (int)timeout.TotalSeconds)
            : SuperUserFailed(r.ExitCode) ? Txt.SuperUserCouldNotRun(command, r.ExitCode)
            : Txt.TrustedInstallerFailed(command, r.ExitCode);
        var output = r.Output.Trim();
        Log.Warn(message + (output.Length > 0 ? $" Output: {output}" : ""));
        throw new TrustedInstallerException(message, r.TimedOut ? -1 : r.ExitCode);
    }

    static readonly TimeSpan Quick = TimeSpan.FromSeconds(60);
    static string Reg => Path.Combine(Environment.SystemDirectory, "reg.exe");

    public static void RegWrite(RegistrySetting s, string? value)
    {
        var key = $@"HKLM\{s.RealPath}";
        Log.Info($"Access denied on {s.Display}; writing as TrustedInstaller.");
        Run(Reg, value is null
            ? $"delete {ProcessRunner.Quote(key)} /v {ProcessRunner.Quote(s.Name)} /f"
            : $"add {ProcessRunner.Quote(key)} /v {ProcessRunner.Quote(s.Name)} /t {RegType(s.Kind)} /d {ProcessRunner.Quote(value)} /f", Quick);
        if (!s.ValueEquals(s.Read(), value)) throw new UnauthorizedAccessException($"Couldn't write {s.Display}, not even as TrustedInstaller.");
    }

    /// <summary>
    /// A protected service's startup type through the Service Control Manager as TrustedInstaller (sc config), for services that refuse
    /// administrators (Delivery Optimization). True once the SCM reports it.
    /// </summary>
    public static bool SetServiceStart(string service, int start)
    {
        if (start is not (2 or 3 or 4) || service.Length == 0 || !service.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException($"Unexpected service or start type: {service} {start}");
        Run(Path.Combine(Environment.SystemDirectory, "sc.exe"), $"config {service} start= {(start switch { 2 => "auto", 3 => "demand", _ => "disabled" })}", Quick);
        return ServiceStart(service) == start;
    }

    /// <summary>
    /// The startup type the Service Control Manager has for a service: the Start value of its key (2 auto, 3 demand, 4 disabled), which is
    /// what `sc qc` prints as START_TYPE in the language of Windows. Null when the key or value can't be read.
    /// </summary>
    internal static int? ServiceStart(string service)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service);
        return key?.GetValue("Start") as int?;
    }

    /// <summary>
    /// Turns a scheduled task on or off as TrustedInstaller (schtasks /change), for tasks that refuse administrators. True once
    /// <paramref name="done"/> reads the new state back.
    /// </summary>
    public static bool SetTaskEnabled(string path, bool enable, Func<bool> done)
    {
        // The path goes on the command line in quotes: only the characters task paths use.
        if (!path.StartsWith('\\') || path.IndexOfAny(new[] { '"', '%', '!', '&', '|', '<', '>', '^' }) >= 0) throw new ArgumentException($"Unexpected task path: {path}");
        path = "\\" + path.TrimStart('\\'); // schtasks wants one leading backslash
        Log.Info($"Access denied on the task {path}; changing it as TrustedInstaller.");
        Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), $"/change /tn {ProcessRunner.Quote(path)} {(enable ? "/enable" : "/disable")}", Quick);
        return done();
    }

    /// <summary>Writes a binary value under HKLM (a key only SYSTEM may write, such as the NVIDIA driver's display database).</summary>
    public static void RegWriteBinary(string path, string name, byte[] value)
    {
        Run(Reg, $@"add {ProcessRunner.Quote($@"HKLM\{path}")} /v {ProcessRunner.Quote(name)} /t REG_BINARY /d {Convert.ToHexString(value)} /f", Quick);
        using var key = Registry.LocalMachine.OpenSubKey(path);
        if (!(key?.GetValue(name) is byte[] now && now.AsSpan().SequenceEqual(value)))
            throw new UnauthorizedAccessException($@"Couldn't write HKLM\{path}\{name}, not even as TrustedInstaller.");
    }

    /// <summary>Deletes HKLM\<paramref name="path"/> and everything under it (a key the KOS deletes and Windows put back).</summary>
    public static void RegDeleteKey(string path)
    {
        Log.Info($@"Access denied deleting HKLM\{path}; deleting as TrustedInstaller.");
        Run(Reg, $@"delete {ProcessRunner.Quote($@"HKLM\{path}")} /f", Quick);
        using var key = Registry.LocalMachine.OpenSubKey(path);
        if (key is not null) throw new UnauthorizedAccessException($@"Couldn't delete HKLM\{path}, not even as TrustedInstaller.");
    }

    /// <summary>
    /// Deletes a system file or folder TrustedInstaller owns, as the KOS image build does (del /f, rmdir /s /q: a link inside is
    /// removed, not followed). The caller checks that no link is on the path.
    /// </summary>
    public static void DeletePath(string path, bool folder)
    {
        // cmd reads % ! & | < > ^ even inside quotes or without spaces: such a path is never put on its command line.
        if (path.IndexOfAny(new[] { '"', '%', '!', '&', '|', '<', '>', '^' }) >= 0) throw new InvalidOperationException($"Unexpected path: {path}");
        // A big folder (Edge) takes a while.
        Run(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c {(folder ? "rmdir /s /q" : "del /f /q")} \"{path}\"", folder ? TimeSpan.FromMinutes(5) : Quick);
        // del and rmdir end with 0 even when something stayed (in use): read back.
        if (folder ? Directory.Exists(path) : File.Exists(path)) throw new IOException($"Couldn't delete {path}, not even as TrustedInstaller (in use?).");
    }

    /// <summary>Copies a file to a new name in a folder TrustedInstaller owns. The caller checks that no link is on the paths.</summary>
    public static void CopyFile(string source, string target)
    {
        // copy would follow a link already at the target: only a name that is free is written
        if (File.Exists(target) || Directory.Exists(target) || AdminFolder.IsLink(target)) throw new IOException($"{target} already exists; nothing was copied.");
        foreach (var path in new[] { source, target })
            if (path.IndexOfAny(new[] { '"', '%', '!', '&', '|', '<', '>', '^' }) >= 0) throw new InvalidOperationException($"Unexpected path: {path}");
        Run(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c copy /y \"{source}\" \"{target}\"", Quick);
        if (!File.Exists(target)) throw new IOException($"Couldn't copy {source} to {target}, not even as TrustedInstaller.");
    }

    static string RegType(RegistryValueKind k) => k switch
    {
        RegistryValueKind.DWord => "REG_DWORD",
        RegistryValueKind.QWord => "REG_QWORD",
        RegistryValueKind.ExpandString => "REG_EXPAND_SZ",
        RegistryValueKind.Binary => "REG_BINARY",
        RegistryValueKind.MultiString => "REG_MULTI_SZ",
        _ => "REG_SZ",
    };
}
