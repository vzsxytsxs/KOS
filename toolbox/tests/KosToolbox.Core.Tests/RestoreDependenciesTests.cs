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

    /// <summary>KosOcr.exe's library and models are a list of their own (shell\build.cmd): only that list's files are placed.</summary>
    [Fact]
    public void AnotherListOfTheManifest_IsPlacedAlone()
    {
        Write(MakeZip(), Msi);
        var doc = JsonNode.Parse(File.ReadAllText(Manifest))!.AsObject();
        var list = doc["dependencies"]!.AsArray();
        var file = list[1]!;
        list.RemoveAt(1);
        doc["engineOcr"] = new JsonArray { file };
        File.WriteAllText(Manifest, doc.ToJsonString());
        var (code, output) = Run("-Download -Section engineOcr");
        Assert.True(code == 0, output);
        Assert.EndsWith("setup.msi", Assert.Single(PlacedFiles()));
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

    static readonly byte[] ByHand = "the version the image needs"u8.ToArray(), Newer = "the vendor's newest release"u8.ToArray();

    /// <summary>A manifest with one required entry that is placed by hand (as PowerRun 1.6 was, until 2026-12-18): no link, only the page and what to do.</summary>
    void WriteByHand() => File.WriteAllText(Manifest, new JsonObject
    {
        ["schema"] = 2,
        ["dependencies"] = new JsonArray
        {
            new JsonObject
            {
                ["id"] = "byhand",
                ["download"] = new JsonObject { ["archive"] = "manual", ["page"] = "https://example.invalid/tool", ["manual"] = "place the old tool.exe with -Source" },
                ["files"] = new JsonArray { new JsonObject { ["path"] = "src/Windows/tool.exe", ["size"] = ByHand.Length, ["sha256"] = Sha(ByHand) } },
            },
        },
    }.ToJsonString());

    [Fact]
    public void AFilePlacedByHandIsNeverDownloaded_AndOnlyTheOneWithTheManifestsHashIsAccepted()
    {
        WriteByHand();
        var target = Path.Combine(Image, "src", "Windows", "tool.exe");
        var source = Path.Combine(_dir, "source");
        Directory.CreateDirectory(Path.Combine(source, "src", "Windows"));

        var (code, output) = Run("-Download");
        Assert.True(code == 1, output); // required: missing is a problem, and nothing is fetched
        Assert.Contains("MANUAL byhand: place the old tool.exe with -Source", output);
        Assert.Empty(PlacedFiles());

        File.WriteAllBytes(Path.Combine(source, "src", "Windows", "tool.exe"), Newer);
        (code, output) = Run($"-Source \"{source}\"");
        Assert.True(code == 1, output);
        Assert.Contains("SOURCE HASH DIFFERS src/Windows/tool.exe", output);
        Assert.Empty(PlacedFiles());

        // the newer release left in the image folder (what ISO 20261212 was built with) fails the check
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, Newer);
        (code, output) = Run("-VerifyOnly", allowFile: false);
        Assert.True(code == 1, output);
        Assert.Contains("MISMATCH src/Windows/tool.exe", output);

        File.WriteAllBytes(Path.Combine(source, "src", "Windows", "tool.exe"), ByHand);
        (code, output) = Run($"-Source \"{source}\"");
        Assert.True(code == 0, output);
        Assert.Equal(ByHand, File.ReadAllBytes(target));
        Assert.Equal(0, Run("-VerifyOnly", allowFile: false).Code);
    }

    static JsonNode RepoEntry(string id)
    {
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        return JsonNode.Parse(File.ReadAllText(Path.Combine(repo, "manifests", "dependencies.json")))!["dependencies"]!.AsArray().Single(d => (string?)d!["id"] == id)!;
    }

    [Fact]
    public void TheSuperUserOfTheImageIsDownloadedFromItsPinnedRelease_Required_AndPinnedByHash()
    {
        // superUser replaced PowerRun (2026-12-18): a versioned GitHub release, so the restore downloads it and the hashes decide.
        var entry = RepoEntry("superuser");
        Assert.Equal("6.2", (string?)entry["version"]);
        Assert.Null(entry["optional"]);
        var download = entry["download"]!;
        Assert.Equal("https://github.com/mspaintmsi/superUser/releases/download/v6.2/superUser-6.2-Intel-msvcrt-bin.zip", (string?)download["url"]);
        Assert.Equal(41480, (long)download["size"]!);
        Assert.Equal("6229325128e081cfbfe96637223c0e44b03b5d00bc59705c22a8ccbf328a57a1", (string?)download["sha256"]); // = the release's SHA256SUMS
        Assert.Equal("zip", (string?)download["archive"]);
        Assert.Equal("src/Windows/superUser64.exe", (string?)Assert.Single(download["entries"]!.AsObject()).Value);
        var file = Assert.Single(entry["files"]!.AsArray())!;
        Assert.Equal("src/Windows/superUser64.exe", (string?)file["path"]);
        Assert.Equal(15872, (long)file["size"]!);
        Assert.Equal("d077f8b5448ef64cb1de5777b38996b09b99a4f0fde002503e8839b72bdc394f", (string?)file["sha256"]);
        // PowerRun left the manifest: no entry may bring it back.
        Assert.DoesNotContain(JsonNode.Parse(File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "manifests", "dependencies.json")))!["dependencies"]!.AsArray(),
            d => ((string?)d!["id"] ?? "").Contains("powerrun", StringComparison.OrdinalIgnoreCase));
        // Where the file was put back (a build PC; it is never in Git, so not on CI): it must be that one.
        var placed = Path.Combine(ImageImportTests.ImageRoot(), "src", "Windows", "superUser64.exe");
        if (File.Exists(placed))
            Assert.True(Sha(File.ReadAllBytes(placed)) == (string?)file["sha256"],
                $"{placed} is not superUser 6.2: put it back with scripts\\restore-dependencies.ps1 -Download -Only superuser.");
    }

    [Fact]
    public void TheRestoreChecksSuperUsersHashes_ATamperedReleaseOrExePlacesNothing()
    {
        // The repository's own superuser entry, with its link pointed at a local stand-in for the release.
        var entry = RepoEntry("superuser").DeepClone();
        var zipPath = Path.Combine(Vendor, "superUser.zip");
        entry["download"]!["url"] = new Uri(zipPath).AbsoluteUri;
        File.WriteAllText(Manifest, new JsonObject { ["schema"] = 2, ["dependencies"] = new JsonArray { entry } }.ToJsonString());
        var target = Path.Combine(Image, "src", "Windows", "superUser64.exe");
        byte[] Zip(byte[] exe)
        {
            using var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) { using var s = z.CreateEntry("superUser64.exe").Open(); s.Write(exe); }
            return ms.ToArray();
        }

        // A release zip that isn't the pinned one (size and SHA-256 differ): nothing is unpacked.
        File.WriteAllBytes(zipPath, Zip("not superUser"u8.ToArray()));
        var (code, output) = Run("-Download -Only superuser");
        Assert.True(code == 1, output);
        Assert.Contains("DOWNLOAD MISMATCH superuser", output);
        Assert.False(File.Exists(target));

        // A zip that matches the manifest's download pin but whose exe isn't the pinned one: the exe's own hash stops it.
        var tampered = Zip("not superUser either"u8.ToArray());
        File.WriteAllBytes(zipPath, tampered);
        entry["download"]!["size"] = tampered.Length;
        entry["download"]!["sha256"] = Sha(tampered);
        File.WriteAllText(Manifest, new JsonObject { ["schema"] = 2, ["dependencies"] = new JsonArray { entry.DeepClone() } }.ToJsonString());
        (code, output) = Run("-Download -Only superuser");
        Assert.True(code == 1, output);
        Assert.Contains("FILE HASH DIFFERS src/Windows/superUser64.exe", output);
        Assert.False(File.Exists(target));
        Assert.Equal(1, Run("-VerifyOnly", allowFile: false).Code);
    }
}
