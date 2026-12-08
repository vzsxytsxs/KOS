using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Microsoft.Win32.SafeHandles;

namespace KosToolbox.Core.Gpu;

/// <summary>
/// memtest_vulkan (zlib license, GpuZelenograd), the VRAM test on GPU › Overclock: not shipped, downloaded on the first test from its pinned
/// GitHub release (the same URL, size and SHA-256 as <c>manifests/dependencies.json</c>'s onDemand entry; a test compares them). The exe isn't
/// Authenticode-signed upstream, so the pin is the check (as for Open-Shell): it is written to an administrators-only folder and its bytes are
/// checked again before every run. Its one network call is <see cref="Url"/>.
/// </summary>
public static class MemtestVulkan
{
    public const string Version = "0.5.0";
    public const string Url = "https://github.com/GpuZelenograd/memtest_vulkan/releases/download/v0.5.0/memtest_vulkan-v0.5.0.exe";
    public const string Sha256 = "09E67704210762AE8D8AD70FE6D71275EEFBE815CC2C0658CD5AFC8E231D0DF6";
    public const long Size = 598528;
    public const string Page = "https://github.com/GpuZelenograd/memtest_vulkan";
    static string Folder => Path.Combine(RwPackage.ToolboxFolder, "memtest_vulkan");

    /// <summary>Null when <paramref name="bytes"/> are exactly the pinned exe; otherwise what is wrong.</summary>
    internal static string? Problem(byte[] bytes, string sha256 = Sha256, long size = Size) =>
        bytes.LongLength != size ? Txt.MemtestWrongFile($"{bytes.LongLength} bytes, expected {size}")
        : !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase) ? Txt.MemtestWrongFile("SHA-256 differs")
        : null;

    /// <summary>The verified exe's path (downloaded the first time), or <see cref="DownloadUnavailableException"/> with the reason. Needs administrator.</summary>
    public static string Prepare() => Prepare(Download, RwPackage.ProtectedDirectory, Folder, Sha256, Size);

    internal static string Prepare(Func<string, byte[]> fetch, Action<string> prepareDirectory, string folder, string sha256, long size)
    {
        prepareDirectory(Path.GetDirectoryName(folder)!);
        prepareDirectory(folder);
        var exe = Path.Combine(folder, "memtest_vulkan.exe");
        if (File.Exists(exe) && Problem(File.ReadAllBytes(exe), sha256, size) is null) return exe;
        byte[] bytes;
        try { bytes = fetch(Url); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidOperationException)
        {
            Log.Warn($"memtest_vulkan: the download failed: {ex.Message}");
            throw new DownloadUnavailableException(Txt.MemtestDownloadFailed(ex.Message));
        }
        if (Problem(bytes, sha256, size) is { } wrong) throw new DownloadUnavailableException(wrong);
        File.WriteAllBytes(exe, bytes);
        // Checked again where it runs from (written from the checked bytes, in an administrators-only folder).
        if (Problem(File.ReadAllBytes(exe), sha256, size) is { } after) { File.Delete(exe); throw new DownloadUnavailableException(after); }
        Log.Info($"memtest_vulkan {Version} downloaded (SHA-256 verified)");
        return exe;
    }

    static byte[] Download(string url)
    {
        // HttpClient follows GitHub's redirect to its download host, never from https to http; the SHA-256 decides whatever the host.
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        using var response = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var stream = response.Content.ReadAsStream();
        return OpenShellPackage.ReadCapped(stream, response.Content.Headers.ContentLength, Size);
    }
}

/// <summary>What memtest_vulkan reported so far (its own output lines, read by <see cref="MemtestOutput.Read"/>).</summary>
public sealed class MemtestProgress
{
    /// <summary>The device line it tests ("1: Bus=0x01:00 DevId=0x2187   4GB NVIDIA GeForce GTX 1650 SUPER").</summary>
    public string? Device { get; internal set; }
    public long Iterations { get; internal set; }
    public double Seconds { get; internal set; }
    public double WriteGBps { get; internal set; }
    public double CheckGBps { get; internal set; }
    /// <summary>The sum of the "total errors" of every error report (each check that failed reports its own count).</summary>
    public long Errors { get; internal set; }
    public bool ErrorsFound { get; internal set; }
    /// <summary>Its standard 5-minute test ended without errors (it then goes on testing until stopped).</summary>
    public bool StandardPassed { get; internal set; }
    /// <summary>The line of a runtime or start-up error (no Vulkan device, allocation failed); the test stopped.</summary>
    public string? Failure { get; internal set; }
}

/// <summary>Reads memtest_vulkan 0.5.0's output (the format strings of its src/main.rs; samples captured from a real run are in the tests).</summary>
public static partial class MemtestOutput
{
    // "     37 iteration. Passed  1.0163 seconds  written:   49.5GB 152.2GB/sec        checked:   99.0GB 143.3GB/sec"
    [GeneratedRegex(@"^\s*(\d+) iteration\. Passed\s+([\d.]+) seconds\s+written:\s*[\d.]+GB\s*([\d.]+)GB/sec\s+checked:\s*[\d.]+GB\s*([\d.]+)GB/sec")]
    private static partial Regex ProgressLine();

    // "Error found. Mode NextRe, total errors 0x20 out of 0x2C000000 (0.00000007%)"
    [GeneratedRegex(@"Error found\. Mode [^,]*, total errors 0x([0-9A-Fa-f]+)")]
    private static partial Regex ErrorLine();

    /// <summary>Updates <paramref name="p"/> from one line; true when the line meant something.</summary>
    public static bool Read(string line, MemtestProgress p)
    {
        static double D(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);
        if (ProgressLine().Match(line) is { Success: true } m)
        {
            p.Iterations = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            p.Seconds = D(m.Groups[2]);
            p.WriteGBps = D(m.Groups[3]);
            p.CheckGBps = D(m.Groups[4]);
            return true;
        }
        if (ErrorLine().Match(line) is { Success: true } e)
        {
            p.ErrorsFound = true;
            p.Errors += long.TryParse(e.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n) ? n : 1;
            return true;
        }
        const string device = "Standard 5-minute test of ";
        if (line.StartsWith(device, StringComparison.Ordinal)) { p.Device = line[device.Length..].Trim(); return true; }
        if (line.Contains("ERRORS FOUND", StringComparison.Ordinal)) { p.ErrorsFound = true; return true; }
        if (line.StartsWith("Standard 5-minute test PASSed", StringComparison.Ordinal)) { p.StandardPassed = true; return true; }
        if (line.Contains("runtime error", StringComparison.OrdinalIgnoreCase) || line.StartsWith("memtest_vulkan: early exit", StringComparison.Ordinal))
        {
            p.Failure = line.Trim();
            return true;
        }
        return false;
    }
}

/// <summary>
/// One memtest_vulkan run: no console window, its output read line by line, in a job that ends it when the toolbox exits (even if it
/// crashes). It is given device "0" (the first one it lists: discrete GPUs first), which also makes it test in this one process without asking.
/// </summary>
public sealed class MemtestRun : IDisposable
{
    readonly Process _process;
    readonly SafeFileHandle _job;
    string? _lastError;

    MemtestRun(Process process, SafeFileHandle job) => (_process, _job) = (process, job);

    public StreamReader Output => _process.StandardOutput;
    /// <summary>Its last line on stderr (Vulkan loader messages), if any.</summary>
    public string? LastError => _lastError;
    public int? ExitCode => _process.HasExited ? _process.ExitCode : null;

    public static MemtestRun Start(string exe)
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) throw new InvalidOperationException("creating the job failed");
        var limits = new ExtendedLimits { BasicLimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>())) { job.Dispose(); throw new InvalidOperationException("limiting the job failed"); }
        var info = new ProcessStartInfo(exe, "0")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        Process process;
        try { process = Process.Start(info) ?? throw new InvalidOperationException("memtest_vulkan didn't start"); }
        catch { job.Dispose(); throw; }
        var run = new MemtestRun(process, job);
        // With one device argument it starts no child process, so nothing escapes the job between the start and this line.
        if (!AssignProcessToJobObject(job, process.Handle)) { run.Dispose(); throw new InvalidOperationException("putting memtest_vulkan in its job failed"); }
        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) run._lastError = e.Data.Trim(); };
        process.BeginErrorReadLine();
        return run;
    }

    /// <summary>Ends the test (it runs until stopped); its output then ends.</summary>
    public void Stop()
    {
        try { if (!_process.HasExited) _process.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } // already gone
    }

    public void Dispose()
    {
        Stop();
        _job.Dispose();
        _process.Dispose();
    }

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
}
