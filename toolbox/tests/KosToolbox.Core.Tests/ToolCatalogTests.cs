using System.IO.Compression;
using System.Text;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Tools › Get tools and the game runtimes (Phase 9): what the elevated side accepts from a tool id, how a tool zip is unpacked, and that the
/// browsers and runtimes the image no longer ships are offered only through the pinned path.
/// </summary>
[Collection("AppPaths.DataRoot")] // DownloadManifest.Source is replaced here
public sealed class ToolCatalogTests : IDisposable
{
    readonly Func<byte[]> _source = DownloadManifest.Source;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-tools-test-" + Guid.NewGuid().ToString("N"));

    public ToolCatalogTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        DownloadManifest.Source = _source;
        DownloadManifest.Reset();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in entries)
            {
                using var s = z.CreateEntry(name).Open();
                if (text.Length > 0) s.Write(Encoding.UTF8.GetBytes(text));
            }
        return ms.ToArray();
    }

    [Fact]
    public void AToolZipIsUnpackedInsideItsFolder()
    {
        var dest = Path.Combine(_dir, "Tool");
        ToolCatalog.ExtractTo(Zip(("sub/", ""), ("sub/a.txt", "a"), ("Tool.exe", "x")), dest);
        Assert.Equal("a", File.ReadAllText(Path.Combine(dest, "sub", "a.txt")));
        Assert.Equal("x", File.ReadAllText(Path.Combine(dest, "Tool.exe")));
    }

    [Theory]
    [InlineData("../escaped.exe")]
    [InlineData("sub/../../escaped.exe")]
    [InlineData("{temp}/escaped.exe")] // an absolute path, inside this test's own temp folder: a broken check writes nowhere else
    public void AnEntryOutsideTheFolderIsRefused_AndNothingLandsOutside(string name)
    {
        var dest = Path.Combine(_dir, "Tool");
        name = name.Replace("{temp}", _dir.Replace('\\', '/'));
        Assert.Throws<InvalidDataException>(() => ToolCatalog.ExtractTo(Zip((name, "evil")), dest));
        Assert.False(File.Exists(Path.Combine(_dir, "escaped.exe")));
    }

    const string Sha = "0000000000000000000000000000000000000000000000000000000000000000";

    static byte[] Manifest(string toolJson) => Encoding.UTF8.GetBytes("{\"entries\":[" + toolJson + "]}");

    static string Entry(string id, string folder, string? exe, bool pinned = true) =>
        $"{{\"id\":\"{id}\",\"name\":\"{id}\",\"url\":{(pinned ? "\"https://example.com/t-1.0.zip\"" : "null")},\"sha256\":{(pinned ? $"\"{Sha}\"" : "null")},\"publisher\":{(pinned ? "\"Pub\"" : "null")}," +
        $"\"tool\":{{\"folder\":\"{folder}\",\"page\":\"https://example.com/\"{(exe is null ? "" : $",\"exe\":\"{exe}\"")}}}}}";

    [Fact]
    public void TheElevatedSideAcceptsOnlyAPinnedToolWithAPlainFolderAndAProgramInsideIt()
    {
        DownloadManifest.Source = () => Manifest(string.Join(",",
            Entry("good", "Good", "bin/Good.exe"), Entry("linkonly", "Link", null), Entry("unpinned", "Un", "Un.exe", pinned: false),
            Entry("dotdot", "..", "x.exe"), Entry("slash", "a\\\\b", "x.exe"), Entry("up", "Up", "../x.exe"), Entry("rooted", "Ro", "C:/x.exe"),
            "{\"id\":\"plain\",\"name\":\"plain\",\"url\":\"https://example.com/p-1.exe\",\"sha256\":\"" + Sha + "\",\"publisher\":\"Pub\"}"));
        DownloadManifest.Reset();
        Assert.Equal("good", ToolCatalog.Validate("good").Id);
        new ElevatedJob { ToolInstall = "good" }.Validate();
        foreach (var id in new[] { "linkonly", "unpinned", "dotdot", "slash", "up", "rooted", "plain", "not-in-the-manifest" })
        {
            Assert.Throws<InvalidOperationException>(() => ToolCatalog.Validate(id));
            Assert.Throws<InvalidOperationException>(() => new ElevatedJob { ToolInstall = id }.Validate());
        }
        Assert.Null(ToolCatalog.Unavailable(DownloadManifest.Find("good")!));
        Assert.NotNull(ToolCatalog.Unavailable(DownloadManifest.Find("linkonly")!));
        Assert.NotNull(ToolCatalog.Unavailable(DownloadManifest.Find("unpinned")!));
    }

    [Fact]
    public void AToolEntryNeedsItsFolderAndItsOfficialPage()
    {
        Assert.Throws<InvalidDataException>(() => DownloadManifest.Parse(Manifest("{\"id\":\"t\",\"tool\":{\"page\":\"https://example.com/\"}}")));
        Assert.Throws<InvalidDataException>(() => DownloadManifest.Parse(Manifest("{\"id\":\"t\",\"tool\":{\"folder\":\"T\"}}")));
        var e = Assert.Single(DownloadManifest.Parse(Manifest(Entry("t", "T", "T.exe"))));
        Assert.Equal(new ToolSpec("T", "https://example.com/", "T.exe"), e.Tool);
    }

    [Fact]
    public void TheShippedToolsHaveAnHttpsPage_AndOnlyThePinnedOnesDownload()
    {
        var offers = ToolCatalog.Offers;
        Assert.True(offers.Count >= 20);
        Assert.All(offers, o => Assert.StartsWith("https://", o.Tool!.Page));
        var downloadable = offers.Where(o => ToolCatalog.Unavailable(o) is null).Select(o => o.Id).Order().ToArray();
        Assert.Equal(new[] { "tool-everything", "tool-systeminformer" }, downloadable);
        foreach (var id in downloadable) ToolCatalog.Validate(id);
        Assert.All(offers.Where(o => o.Url is null), o => Assert.Throws<InvalidOperationException>(() => ToolCatalog.Validate(o.Id)));
    }

    [Fact]
    public void TheBrowsersAndRuntimesTheImageNoLongerShipsArePinnedDownloads()
    {
        foreach (var id in new[] { "firefox", "brave", "librewolf", "directx-jun2010" })
        {
            var app = SetupCatalog.All.Single(a => a.Id == id);
            Assert.Null(app.UnavailableReason);
            Assert.Null(app.Choco);
            Assert.NotNull(DownloadManifest.Find(id)!.Publisher);
        }
        var vc = SetupCatalog.All.Single(a => a.Id == "vcredist");
        Assert.Equal(12, vc.Variants.Length);
        Assert.All(vc.Variants, v =>
        {
            Assert.Null(v.UnavailableReason);
            Assert.Equal("Microsoft Corporation", DownloadManifest.Find(v.Id)!.Publisher);
        });
        Assert.Equal("Game runtimes", SetupCatalog.All.First().Category); // first on the page and in the assistant
    }

    [Fact]
    public async Task AnUnpackedProgramThatIsntSignedByThePublisherIsNotRun_AndItsFolderIsDeleted()
    {
        // The "package" is a script (RunAsync waits for it) that unpacks an unsigned DXSETUP.exe where /T: says, as the real self-extractor does.
        File.WriteAllBytes(Path.Combine(_dir, "inner.bin"), Encoding.ASCII.GetBytes("MZ not a signed program"));
        var package = Path.Combine(_dir, "package.ps1");
        File.WriteAllText(package, "Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'inner.bin') -Destination (Join-Path $args[1].Substring(3) 'DXSETUP.exe')");
        var app = SetupCatalog.All.Single(a => a.Id == "directx-jun2010");
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => Installer.RunExtractedAsync(app, package, CancellationToken.None));
        Assert.Contains("isn't signed by Microsoft Corporation", ex.Message);
        Assert.Empty(Directory.GetDirectories(_dir)); // the unpack folder is gone
    }
}
