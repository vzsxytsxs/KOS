using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// scripts\restore-dependencies.ps1 -Download against a local folder standing in for the vendors (file:// links, allowed only with the
/// test switch): an empty image folder is filled and verifies; a download, a zip entry or a single file whose hash isn't the manifest's
/// places nothing and makes the script fail; an entry the manifest doesn't name is never taken from the zip; http is refused.
/// </summary>
public sealed class RestoreDependenciesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-restore-test-" + Guid.NewGuid().ToString("N"));
    string Vendor => Path.Combine(_dir, "vendor");
    string Image => Path.Combine(_dir, "image");
    string Cache => Path.Combine(_dir, "cache");
    string Manifest => Path.Combine(_dir, "dependencies.json");

    public RestoreDependenciesTests()
    {
        Directory.CreateDirectory(Vendor);
        Directory.CreateDirectory(Image);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* a temp folder still in use: the system cleans it later */ }
        catch (UnauthorizedAccessException) { /* same */ }
    }

    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    static readonly byte[] Tool = "tool program bytes"u8.ToArray(), Lib = "library bytes"u8.ToArray(), Extra = "not in the manifest"u8.ToArray(), Msi = "installer bytes"u8.ToArray();

    byte[] MakeZip(bool withExtra = true, byte[]? lib = null)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] data)
            {
                var e = z.CreateEntry(name);
                e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); // the same bytes on every call
                using var s = e.Open();
                s.Write(data);
            }
            Add("bin/tool.exe", Tool);
            Add("lib.dll", lib ?? Lib);
            if (withExtra) Add("../../evil.exe", Extra);
        }
        return ms.ToArray();
    }

    /// <summary>A manifest with one zip entry (two files) and one single-file entry; the vendor folder gets <paramref name="zip"/> and <paramref name="msi"/>.</summary>
    void Write(byte[] zip, byte[] msi, string? zipShaOverride = null, string scheme = "file")
    {
        File.WriteAllBytes(Path.Combine(Vendor, "pkg.zip"), zip);
        File.WriteAllBytes(Path.Combine(Vendor, "setup.msi"), msi);
        string Url(string name) => scheme == "file" ? new Uri(Path.Combine(Vendor, name)).AbsoluteUri : $"http://example.invalid/{name}";
        var goodZip = MakeZip();
        var doc = new JsonObject
        {
            ["schema"] = 2,
            ["dependencies"] = new JsonArray
            {
                new JsonObject
                {
                    ["id"] = "zipdep",
                    ["download"] = new JsonObject
                    {
                        ["url"] = Url("pkg.zip"), ["size"] = goodZip.Length, ["sha256"] = zipShaOverride ?? Sha(goodZip), ["archive"] = "zip",
                        ["entries"] = new JsonObject { ["bin/tool.exe"] = "src/Windows/tool.exe", ["lib.dll"] = "src/Windows/lib.dll" },
                    },
                    ["files"] = new JsonArray
                    {
                        new JsonObject { ["path"] = "src/Windows/tool.exe", ["size"] = Tool.Length, ["sha256"] = Sha(Tool) },
                        new JsonObject { ["path"] = "src/Windows/lib.dll", ["size"] = Lib.Length, ["sha256"] = Sha(Lib) },
                    },
                },
                new JsonObject
                {
                    ["id"] = "filedep",
                    ["download"] = new JsonObject { ["url"] = Url("setup.msi"), ["size"] = Msi.Length, ["sha256"] = Sha(Msi), ["archive"] = "file" },
                    ["files"] = new JsonArray { new JsonObject { ["path"] = "src/bin/setup.msi", ["size"] = Msi.Length, ["sha256"] = Sha(Msi) } },
                },
            },
        };
        File.WriteAllText(Manifest, doc.ToJsonString());
    }

    (int Code, string Output) Run(string mode, bool allowFile = true)
    {
        var script = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), "..", "scripts", "restore-dependencies.ps1"));
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" {mode} -Manifest \"{Manifest}\" -ImageRoot \"{Image}\" -Cache \"{Cache}\"" + (allowFile ? " -AllowFileUrls" : ""))
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.Environment.Remove("PSModulePath"); // a PowerShell 7 parent's module path hides 5.1's own modules (CI starts from pwsh)
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(120_000), "restore-dependencies.ps1 did not finish");
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    string[] PlacedFiles() => Directory.Exists(Image) ? Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Where(f => f.StartsWith(Image, StringComparison.OrdinalIgnoreCase)).ToArray() : [];

    [Fact]
    public void AnEmptyImageFolderIsFilledFromTheVendors_AndThenVerifies()
    {
        Write(MakeZip(), Msi);
        var (code, output) = Run("-Download");
        Assert.True(code == 0, output);
        Assert.Contains("restored: 3", output);
        Assert.Equal(Tool, File.ReadAllBytes(Path.Combine(Image, "src", "Windows", "tool.exe")));
        Assert.Equal(Lib, File.ReadAllBytes(Path.Combine(Image, "src", "Windows", "lib.dll")));
        Assert.Equal(Msi, File.ReadAllBytes(Path.Combine(Image, "src", "bin", "setup.msi")));
        Assert.Equal(3, PlacedFiles().Length); // the zip's extra entry (and its ../ path) was never taken
        Assert.False(File.Exists(Path.Combine(_dir, "evil.exe")));
        Assert.Equal(0, Run("-VerifyOnly", allowFile: false).Code);
    }

    [Fact]
    public void AnEmptyImageFolderFailsVerification()
    {
        Write(MakeZip(), Msi);
        var (code, output) = Run("-VerifyOnly", allowFile: false);
        Assert.True(code == 3, output);
        Assert.Contains("MISSING  src/Windows/tool.exe", output);
    }

    [Fact]
    public void ADownloadWithAnotherHashPlacesNothing_AndFails()
    {
        Write(MakeZip(), "tampered installer"u8.ToArray());          // the vendor's single file changed
        File.WriteAllBytes(Path.Combine(Vendor, "pkg.zip"), MakeZip(withExtra: false)); // and the zip is another zip
        var (code, output) = Run("-Download");
        Assert.True(code == 3, output);
        Assert.Contains("DOWNLOAD MISMATCH zipdep", output);
        Assert.Contains("DOWNLOAD MISMATCH filedep", output);
        Assert.Empty(PlacedFiles());
        Assert.Empty(Directory.Exists(Cache) ? Directory.GetFiles(Cache) : []); // nothing wrong is kept for the next run either
    }

    [Fact]
    public void AZipEntryWithAnotherHashIsNotPlaced_EvenWhenTheZipMatchesTheManifest()
    {
        var zip = MakeZip(lib: "another library"u8.ToArray());
        Write(zip, Msi, zipShaOverride: Sha(zip)); // a manifest whose zip hash fits, but whose file hash for lib.dll doesn't
        var doc = JsonNode.Parse(File.ReadAllText(Manifest))!;
        doc["dependencies"]![0]!["download"]!["size"] = zip.Length;
        File.WriteAllText(Manifest, doc.ToJsonString());
        var (code, output) = Run("-Download");
        Assert.Equal(1, code);
        Assert.Contains("FILE HASH DIFFERS src/Windows/lib.dll", output);
        Assert.False(File.Exists(Path.Combine(Image, "src", "Windows", "lib.dll")));
        Assert.False(File.Exists(Path.Combine(Image, "src", "Windows", "lib.dll.kos-tmp")));
        Assert.True(File.Exists(Path.Combine(Image, "src", "Windows", "tool.exe")));
    }

    [Fact]
    public void FileLinksNeedTheTestSwitch_AndPlainHttpIsRefused()
    {
        Write(MakeZip(), Msi);
        var (code, output) = Run("-Download", allowFile: false);
        Assert.True(code == 3, output);
        Assert.Contains("NOT HTTPS zipdep", output);
        Write(MakeZip(), Msi, scheme: "http");
        (code, output) = Run("-Download");
        Assert.True(code == 3, output);
        Assert.Contains("NOT HTTPS filedep", output);
        Assert.Empty(PlacedFiles());
    }
}
