using System.Security.Cryptography;
using System.Text.Json;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// GPU › Overclock › VRAM test: memtest_vulkan's output is read from real lines (captured from a 25 s run of 0.5.0 on a GTX 1650 SUPER, and
/// the error/result lines from its src/main.rs format strings), and only the pinned exe is ever written or kept (fakes stand in for the network
/// and the protected folder).
/// </summary>
public class MemtestVulkanTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-memtest-" + Guid.NewGuid().ToString("N"));
    string Folder => Path.Combine(_dir, "Toolbox", "memtest_vulkan");
    static readonly byte[] Exe = [7, 8, 9, 10];
    static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    readonly List<string> _prepared = [];

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (DirectoryNotFoundException) { } // nothing was created
    }

    string Prepare(Func<string, byte[]> fetch) =>
        MemtestVulkan.Prepare(fetch, d => { _prepared.Add(d); Directory.CreateDirectory(d); }, Folder, Sha(Exe), Exe.Length);

    static MemtestProgress ReadAll(params string[] lines)
    {
        var p = new MemtestProgress();
        foreach (var line in lines) MemtestOutput.Read(line, p);
        return p;
    }

    [Fact]
    public void ARealRun_IsRead_DeviceIterationsAndSpeeds()
    {
        var p = ReadAll(
            "Standard 5-minute test of 1: Bus=0x01:00 DevId=0x2187   4GB NVIDIA GeForce GTX 1650 SUPER",
            "      1 iteration. Passed  0.0311 seconds  written:    1.4GB 137.0GB/sec        checked:    2.8GB 130.5GB/sec",
            "     37 iteration. Passed  1.0163 seconds  written:   49.5GB 152.2GB/sec        checked:   99.0GB 143.3GB/sec",
            "    184 iteration. Passed  5.0066 seconds  written:  202.1GB 125.7GB/sec        checked:  404.2GB 118.9GB/sec");
        Assert.Equal("1: Bus=0x01:00 DevId=0x2187   4GB NVIDIA GeForce GTX 1650 SUPER", p.Device);
        Assert.Equal(184, p.Iterations);
        Assert.Equal(5.0066, p.Seconds);
        Assert.Equal(125.7, p.WriteGBps);
        Assert.Equal(118.9, p.CheckGBps);
        Assert.False(p.ErrorsFound);
        Assert.Equal(0, p.Errors);
        Assert.Null(p.Failure);
    }

    [Fact]
    public void SpeedsAbove999_RunIntoTheGB_AndAreStillRead()
    {
        // "{:7.1}GB{:6.1}GB/sec": a speed of 1000 GB/s or more leaves no space after "GB".
        var p = ReadAll("   9000 iteration. Passed 30.0000 seconds  written: 30000.0GB1024.5GB/sec        checked: 60000.0GB1000.0GB/sec");
        Assert.Equal(9000, p.Iterations);
        Assert.Equal(1024.5, p.WriteGBps);
        Assert.Equal(1000.0, p.CheckGBps);
    }

    [Fact]
    public void ErrorReports_AreCounted_AndTheResultLinesRead()
    {
        var p = ReadAll(
            "Error found. Mode NextRe, total errors 0x20 out of 0x2C000000 (0.00000007%)",
            "Errors address range: 0x1000..=0x2000  iteration:12",
            "Error found. Mode InitialReadAfterWrite, total errors 0x3 out of 0x2C000000 (0.00000001%)",
            "Standard 5-minute test fail - ERRORS FOUND");
        Assert.True(p.ErrorsFound);
        Assert.Equal(0x23, p.Errors);
        Assert.False(p.StandardPassed);
    }

    [Theory]
    [InlineData("memtest_vulkan: memory/gpu ERRORS FOUND, testing finished.", true, false)]
    [InlineData("Standard 5-minute test PASSed! Just press Ctrl+C unless you plan long test run.", false, true)]
    [InlineData("memtest_vulkan: no any errors, testing PASSed.", false, false)]
    public void TheResultLines(string line, bool errors, bool standardPassed)
    {
        var p = ReadAll(line);
        Assert.Equal(errors, p.ErrorsFound);
        Assert.Equal(standardPassed, p.StandardPassed);
        Assert.Null(p.Failure);
    }

    [Theory]
    [InlineData("memtest_vulkan: INIT OR FIRST testing failed due to runtime error")]
    [InlineData("memtest_vulkan: First test passed, but THEN runtime error occured")]
    [InlineData("Runtime error: ERROR_DEVICE_LOST")]
    [InlineData("memtest_vulkan: early exit during init: no vulkan devices")]
    public void RuntimeErrors_AreTheFailure(string line)
    {
        var p = ReadAll(line);
        Assert.Equal(line, p.Failure);
        Assert.False(p.ErrorsFound);
    }

    [Fact]
    public void OtherLines_MeanNothing()
    {
        var p = new MemtestProgress();
        Assert.False(MemtestOutput.Read("Loading memory info for selected device index 0...", p));
        Assert.False(MemtestOutput.Read("Extended endless test started; testing more than 2 hours is usually unneeded", p));
        Assert.False(MemtestOutput.Read("", p));
        Assert.Equal(0, p.Iterations);
    }

    [Fact]
    public void ThePinnedExe_IsDownloadedOnce_IntoTheProtectedFolder_ThenReused()
    {
        string? asked = null;
        var exe = Prepare(url => { asked = url; return Exe; });
        Assert.Equal(MemtestVulkan.Url, asked);
        Assert.Equal([Path.GetDirectoryName(Folder)!, Folder], _prepared); // the Toolbox folder is made safe before the folder inside it
        Assert.Equal(Path.Combine(Folder, "memtest_vulkan.exe"), exe);
        Assert.Equal(Exe, File.ReadAllBytes(exe));
        Assert.Equal(exe, Prepare(_ => throw new InvalidOperationException("fetched again")));
    }

    [Theory]
    [InlineData(new byte[] { 7, 8, 9, 11 })]    // the right size, another SHA-256
    [InlineData(new byte[] { 7, 8, 9, 10, 0 })] // another size
    public void AnyOtherDownload_IsNeitherWrittenNorReturned(byte[] offered)
    {
        var ex = Assert.Throws<DownloadUnavailableException>(() => Prepare(_ => offered));
        Assert.StartsWith(Txt.MemtestWrongFile("").Split('(')[0], ex.Message);
        Assert.False(File.Exists(Path.Combine(Folder, "memtest_vulkan.exe")));
    }

    [Fact]
    public void ASavedCopyThatChanged_IsNeverRun_TheDownloadReplacesIt()
    {
        Directory.CreateDirectory(Folder);
        var exe = Path.Combine(Folder, "memtest_vulkan.exe");
        File.WriteAllBytes(exe, [7, 8, 9, 99]);
        var fetched = false;
        Assert.Equal(exe, Prepare(_ => { fetched = true; return Exe; }));
        Assert.True(fetched);
        Assert.Equal(Exe, File.ReadAllBytes(exe));
    }

    [Fact]
    public void AFailedDownload_SaysSo()
    {
        var ex = Assert.Throws<DownloadUnavailableException>(() => Prepare(_ => throw new HttpRequestException("offline")));
        Assert.Equal(Txt.MemtestDownloadFailed("offline"), ex.Message);
    }

    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    [Fact]
    public void ThePinIsTheManifestsOnDemandEntry_WithItsLicense()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "manifests", "dependencies.json")));
        var entry = doc.RootElement.GetProperty("onDemand").EnumerateArray().Single(e => e.GetProperty("id").GetString() == "memtest-vulkan");
        var sha = entry.GetProperty("sha256").GetString()!;
        Assert.Matches("^[0-9a-f]{64}$", sha);
        Assert.Equal(MemtestVulkan.Sha256, sha, ignoreCase: true);
        Assert.Equal(MemtestVulkan.Size, entry.GetProperty("size").GetInt64());
        Assert.Equal(MemtestVulkan.Url, entry.GetProperty("url").GetString());
        Assert.Equal(MemtestVulkan.Version, entry.GetProperty("version").GetString());
        Assert.Equal("zlib", entry.GetProperty("license").GetString());
        Assert.StartsWith("https://github.com/GpuZelenograd/memtest_vulkan/", entry.GetProperty("licenseUrl").GetString());
        Assert.Equal("allowed", entry.GetProperty("redistribution").GetString());
        Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("redistributionTerms").GetString()));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", entry.GetProperty("checked").GetString());
        Assert.False(entry.GetProperty("inImage").GetBoolean());
        // A versioned https link (a moving "latest" link could serve another file; the hash would refuse it, but the pin must be exact).
        Assert.StartsWith("https://github.com/GpuZelenograd/memtest_vulkan/releases/download/v0.5.0/", MemtestVulkan.Url);
        Assert.Contains("memtest_vulkan-v0.5.0.exe", File.ReadAllText(Path.Combine(Repo(), "docs", "network.md")));
    }
}
