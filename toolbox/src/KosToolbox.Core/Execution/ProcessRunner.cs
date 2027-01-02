using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace KosToolbox.Core.Execution;

public sealed record ProcessResult(int ExitCode, string Output, bool TimedOut);

public static class ProcessRunner
{
    /// <summary>
    /// The code page console programs write in (netsh, sc, bcdedit, schtasks, powershell.exe...): the system's OEM code page, 850 on a Windows in
    /// Portuguese, where "Não" and "Endereço" are single bytes that UTF-8 would turn into U+FFFD.
    /// </summary>
    public static Encoding OemEncoding => Oem.Value;

    static readonly Lazy<Encoding> Oem = new(() => EncodingForCodePage((int)GetOEMCP()));

    /// <summary>The encoding of a code page; the code page tables need the provider, registered once. UTF-8 (the old default) if it isn't known.</summary>
    internal static Encoding EncodingForCodePage(int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(codePage); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException) { return Encoding.UTF8; } // an OEM code page this runtime can't convert
    }

    [DllImport("kernel32.dll")] static extern uint GetOEMCP();

    /// <summary>
    /// The PSModulePath every child gets: Windows PowerShell's own module folder alone. Started with exactly this, PowerShell 5.1 adds
    /// Program Files' module folder (administrators only) and nothing else. Any other value, the machine default included, makes it put the
    /// user's Documents\WindowsPowerShell\Modules (or an HKCU PSModulePath) first: folders a standard user can write, whose modules an
    /// elevated powershell.exe would then load through command auto-discovery.
    /// </summary>
    public static string SystemModulePath => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");

    /// <summary>
    /// Windows' folder as Windows reports it (the parent of GetSystemDirectory), never the windir or SystemRoot variable: a user can set those in
    /// HKCU\Environment, and an elevated app's environment is built from it. Every child gets both pinned to this: the KOS scripts run
    /// %SystemRoot%\superUser64.exe as TrustedInstaller.
    /// </summary>
    public static string WindowsFolder => Path.GetDirectoryName(Environment.SystemDirectory)!;

    /// <summary>Program Files as Windows reports it, pinned for the same reason. ProgramW6432 is the one that counts: Windows gives a child's ProgramFiles its value.</summary>
    public static string ProgramFilesFolder => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    /// <summary>
    /// The same pin in this process's own environment, as soon as KosToolbox.Core loads (Toolbox, Firewall, Governor, Engine, Builder): what an
    /// app starts without ProcessRunner (an installer, an uninstaller or a tool through ShellExecute) inherits it, and so does any PowerShell
    /// those start. An elevation doesn't inherit anything: a RunAs start of KOS pins it itself, but a program that asks
    /// for administrator rights itself (a third-party installer started from a toolbox that isn't administrator) gets Windows' fresh
    /// environment, and any PowerShell inside it is as safe as that program makes it.
    /// </summary>
#pragma warning disable CA2255 // it must hold before any code of the apps starts a process
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void PinOwnEnvironment()
    {
        Environment.SetEnvironmentVariable("PSModulePath", SystemModulePath);
        Environment.SetEnvironmentVariable("windir", WindowsFolder);
        Environment.SetEnvironmentVariable("SystemRoot", WindowsFolder);
        Environment.SetEnvironmentVariable("ProgramFiles", ProgramFilesFolder);
        Environment.SetEnvironmentVariable("ProgramW6432", ProgramFilesFolder);
    }

    /// <summary>
    /// Runs a process without a window, captures the output and closes standard input
    /// (with optional <paramref name="stdin"/>) so script menus and "pause" do not hang. <paramref name="onLine"/> gets each line
    /// as it comes (a line a tool rewrites in place with \r counts as a line), from the reading threads. The output (standard output and
    /// error alike) is read in <paramref name="encoding"/>, or in the OEM code page of Windows when it is null; pass one for a tool known to
    /// write another (sfc writes UTF-16).
    /// </summary>
    public static async Task<ProcessResult> RunAsync(string fileName, string arguments, string? workingDirectory = null,
        string? stdin = null, TimeSpan? timeout = null, CancellationToken ct = default, Encoding? encoding = null, Action<string>? onLine = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        encoding ??= OemEncoding;
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
            WorkingDirectory = workingDirectory ?? Environment.SystemDirectory,
        };
        // cmd does not look for commands in the current folder: a "reg.bat" left next to a script is not run in place of reg.exe.
        psi.Environment["NoDefaultCurrentDirectoryInExePath"] = "1";
        if (environment is not null) foreach (var (k, v) in environment) psi.Environment[k] = v;
        // A powershell.exe child (or one a script starts) loads modules only from Windows' folders, never from the user's. Last: no caller overrides it.
        psi.Environment["PSModulePath"] = SystemModulePath;
        psi.Environment["windir"] = psi.Environment["SystemRoot"] = WindowsFolder;
        psi.Environment["ProgramFiles"] = psi.Environment["ProgramW6432"] = ProgramFilesFolder;
        using var p = new Process { StartInfo = psi };
        var output = new StringBuilder();
        void Received(string? line)
        {
            if (line is null) return;
            lock (output) { output.AppendLine(line); onLine?.Invoke(line); }
        }
        p.OutputDataReceived += (_, e) => Received(e.Data);
        p.ErrorDataReceived += (_, e) => Received(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (stdin is not null) await p.StandardInput.WriteAsync(stdin).ConfigureAwait(false);
        p.StandardInput.Close();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? TimeSpan.FromMinutes(5));
        try
        {
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { /* already exited */ }
            lock (output) return new ProcessResult(-1, output.ToString(), TimedOut: true);
        }
        p.WaitForExit(); // ensures the output events have finished
        lock (output) return new ProcessResult(p.ExitCode, output.ToString(), false);
    }

    /// <summary>Synchronous version for quick reads (e.g. bcdedit).</summary>
    public static ProcessResult Run(string fileName, string arguments, TimeSpan? timeout = null)
        => RunAsync(fileName, arguments, timeout: timeout ?? TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();

    /// <summary>Quoting per the CommandLineToArgvW rules, for paths with spaces.</summary>
    public static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
        var sb = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') sb.Append('\\', backslashes * 2 + 1);
            else sb.Append('\\', backslashes);
            backslashes = 0;
            sb.Append(c);
        }
        sb.Append('\\', backslashes * 2).Append('"');
        return sb.ToString();
    }
}
