using System.IO.Compression;
using System.Text;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Interop;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Tools › Get tools and the game runtimes (Phase 9): what the elevated side accepts from a tool id, how a tool zip is unpacked, and that the
/// browsers and runtimes the image no longer ships are offered only through the pinned path.
/// </summary>
[Collection("AppPaths.DataRoot")] // DownloadManifest.Source, AppPaths.TheKosRoot and the ToolCatalog seams are replaced here
public sealed class ToolCatalogTests : IDisposable
{
    readonly Func<byte[]> _source = DownloadManifest.Source;
    readonly string _theKos = KosToolbox.Core.Persistence.AppPaths.TheKosRoot;
    readonly Action<string> _prepare = ToolCatalog.PrepareFolder;
    readonly Func<string, string?> _signer = ToolCatalog.SignerOf;
    readonly Func<string, string[], int> _runInstaller = ToolCatalog.RunInstaller;
    readonly string _shortcuts = ToolShortcuts.Folder;
    readonly Func<string, string?> _trust = ToolCatalog.TrustProblem;
    readonly Func<string, string?> _parent = ToolCatalog.ParentProblem;
    readonly HttpClient _http = Downloader.Http;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-tools-test-" + Guid.NewGuid().ToString("N"));

    public ToolCatalogTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        DownloadManifest.Source = _source;
        DownloadManifest.Reset();
        KosToolbox.Core.Persistence.AppPaths.TheKosRoot = _theKos;
        ToolCatalog.PrepareFolder = _prepare;
        ToolCatalog.SignerOf = _signer;
        ToolCatalog.RunInstaller = _runInstaller;
        ToolShortcuts.Folder = _shortcuts;
        ToolCatalog.TrustProblem = _trust;
        ToolCatalog.ParentProblem = _parent;
        Downloader.Http = _http;
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* a temp folder still in use: the system cleans it later */ }
        catch (UnauthorizedAccessException) { /* same */ }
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
        new ElevatedJob { ToolRemove = "good" }.Validate();
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { ToolRemove = "nope" }.Validate());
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
        Assert.Equal(new[]
        {
            "tool-cpuz", "tool-cru", "tool-dismpp", "tool-everything", "tool-explorerpp", "tool-gointerruptpolicy", "tool-hibit", "tool-memreduct",
            "tool-mvolt", "tool-simplewall", "tool-systeminformer", "tool-wiztree", "tool-ycruncher",
        }, downloadable);
        // every download has its size, and one without a publisher says so in its note
        Assert.All(downloadable.Select(id => DownloadManifest.Find(id)!), e =>
        {
            Assert.True(e.Size > 0, e.Id);
            if (e.Publisher is null) Assert.Contains("Not signed by its developer", e.Note);
        });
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
            Assert.False(app.InstallsThroughWinget); // their winget id only shows them through the KOS list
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
    // ---------- the elevated install, after the download ----------

    static readonly DownloadEntry Tool = new("t", "T", "https://example.com/t-1.zip", "1", Sha, null, "Pub Inc", null, null) { Tool = new ToolSpec("T", "https://example.com/", "bin/T.exe") };

    string Root()
    {
        KosToolbox.Core.Persistence.AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS");
        ToolCatalog.PrepareFolder = d => Directory.CreateDirectory(d); // the real one makes them admin-only, which needs administrator rights
        ToolShortcuts.Folder = Path.Combine(_dir, "Start", "Tools");
        ToolCatalog.TrustProblem = _ => null;
        ToolCatalog.ParentProblem = _ => null;
        return Path.Combine(_dir, "TheKOS", "tools");
    }

    static DownloadEntry Single(string id, string? publisher, ToolSpec spec) => new(id, "Single (portable)", "https://example.com/dl/single-1.exe", "1", Sha, null, publisher, null, null) { Tool = spec };

    sealed class Handler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body), RequestMessage = request });
    }

    [Fact]
    public void ASingleExeLandsInItsFolder_AnUnsignedOneWithoutASignatureCheck_AndGetsAShortcut()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => throw new InvalidOperationException("an unsigned pin asks no signer");
        ToolCatalog.InstallFrom(Single("s", null, new ToolSpec("S", "https://example.com/", "Single.exe") { Unsigned = true }), Encoding.ASCII.GetBytes("MZ"));
        var exe = Path.Combine(tools, "S", "Single.exe");
        Assert.Equal("MZ", File.ReadAllText(exe));
        Assert.Equal(new[] { Path.Combine(tools, "S") }, Directory.GetDirectories(tools)); // no stage left
        var link = Path.Combine(_dir, "Start", "Tools", "Single.lnk");
        Assert.Equal(exe, ShellLink.Read(link).Target);
    }

    [Fact]
    public void ASingleExeSignedBySomeoneElseIsNotKept()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Someone Else";
        Assert.Throws<InvalidDataException>(() => ToolCatalog.InstallFrom(Single("s", "Pub Inc", new ToolSpec("S", "https://example.com/", "Single.exe")), [1]));
        Assert.Empty(Directory.GetDirectories(tools));
        Assert.False(Directory.Exists(Path.Combine(_dir, "Start", "Tools")));
    }

    [Fact]
    public async Task AFileThatIsntThePinnedOneIsRefusedBeforeAnythingIsWritten()
    {
        var tools = Root();
        DownloadManifest.Source = () => Manifest(Entry("good", "Good", "Good.exe"));
        DownloadManifest.Reset();
        Downloader.Http = new HttpClient(new Handler([1, 2, 3]));
        await Assert.ThrowsAsync<DownloadUnavailableException>(() => ToolCatalog.InstallAsync("good", CancellationToken.None));
        Assert.False(Directory.Exists(tools));
    }

    [Fact]
    public void AnInstallerRunsWithItsSilentSwitches_AndOnlyCountsIfItsProgramIsThere()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Pub Inc";
        var spec = new ToolSpec("I", "https://example.com/", "%ProgramFiles%/kos-test-not-there-" + Guid.NewGuid().ToString("N") + "/i.exe") { Install = ["/S"] };
        string[]? args = null;
        ToolCatalog.RunInstaller = (setup, a) => { args = a; Assert.Equal("single-1.exe", Path.GetFileName(setup)); Assert.StartsWith(tools, setup); return 5; };
        var ex = Assert.Throws<InvalidDataException>(() => ToolCatalog.InstallFrom(Single("i", "Pub Inc", spec), [1]));
        Assert.Contains("exit code 5", ex.Message);
        Assert.Equal(["/S"], args);
        Assert.Empty(Directory.GetDirectories(tools)); // the setup and its stage are gone
    }

    [Theory]
    [InlineData("C:/x.exe")]
    [InlineData("%TEMP%/x.exe")]
    [InlineData("%ProgramFiles%/../x.exe")]
    [InlineData("x.exe")]
    public void AnInstalledProgramOutsideProgramFilesIsRefused(string exe)
    {
        DownloadManifest.Source = () => Manifest($"{{\"id\":\"i\",\"url\":\"https://example.com/i-1.exe\",\"publisher\":\"Pub\",\"sha256\":\"{Sha}\",\"tool\":{{\"folder\":\"I\",\"page\":\"https://example.com/\",\"exe\":\"{exe}\",\"install\":[\"/S\"]}}}}");
        DownloadManifest.Reset();
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.Validate("i"));
    }

    [Theory]
    [InlineData("../up.exe")]
    [InlineData("C:/up.exe")]
    public void AProgramShortcutOutsideTheFolderIsRefused(string path)
    {
        DownloadManifest.Source = () => Manifest($"{{\"id\":\"m\",\"url\":\"https://example.com/m-1.zip\",\"sha256\":\"{Sha}\",\"tool\":{{\"folder\":\"M\",\"unsigned\":true,\"page\":\"https://example.com/\",\"exe\":\"a.exe\",\"programs\":[{{\"name\":\"Up\",\"path\":\"{path}\"}}]}}}}");
        DownloadManifest.Reset();
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.Validate("m"));
    }

    [Fact]
    public void AFolderTheToolboxDidntDownloadIsNeverRemoved()
    {
        var tools = Root();
        Directory.CreateDirectory(Path.Combine(tools, "Good"));
        File.WriteAllText(Path.Combine(tools, "Good", "mine.ini"), "mine");
        DownloadManifest.Source = () => Manifest(Entry("good", "Good", "Good.exe"));
        DownloadManifest.Reset();
        Assert.False(ToolCatalog.CanRemove(DownloadManifest.Find("good")!));
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.Remove("good"));
        File.WriteAllText(Path.Combine(tools, "Good", ToolCatalog.Marker), "other 1"); // another tool's download
        Assert.False(ToolCatalog.CanRemove(DownloadManifest.Find("good")!));
        Assert.True(File.Exists(Path.Combine(tools, "Good", "mine.ini")));
    }

    [Fact]
    public void AToolInUseStaysRemovable_WithItsShortcut()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Pub";
        DownloadManifest.Source = () => Manifest(Entry("good", "Good", "Good.exe"));
        DownloadManifest.Reset();
        var entry = DownloadManifest.Find("good")!;
        ToolCatalog.InstallFrom(entry, Zip(("Good.exe", "x"), ("a/b.txt", "b")));
        var link = Directory.GetFiles(ToolShortcuts.Folder, "*.lnk").Single();
        using (new FileStream(Path.Combine(tools, "Good", "Good.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(ElevatedJob.ExitInUse, ElevatedJob.ExitFor(Assert.Throws<ToolInUseException>(() => ToolCatalog.Remove("good"))));
        Assert.Equal(KosToolbox.Core.Text.Txt.ToolInUse, ElevatedJob.ExitProblem(ElevatedJob.ExitInUse)); // what the user reads
        Assert.True(ToolCatalog.CanRemove(entry));
        Assert.True(File.Exists(link));
        ToolCatalog.TrustProblem = p => p.EndsWith("Good", StringComparison.Ordinal) ? "writable by others" : null;
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.Remove("good"));
        Assert.True(File.Exists(Path.Combine(tools, "Good", "Good.exe")));
        ToolCatalog.TrustProblem = _ => null;
        ToolCatalog.ParentProblem = _ => "TheKOS belongs to a user";
        Assert.Equal("TheKOS belongs to a user", Assert.Throws<InvalidOperationException>(() => ToolCatalog.Remove("good")).Message);
        ToolCatalog.ParentProblem = _ => null;
        ToolCatalog.Remove("good");
        Assert.False(Directory.Exists(Path.Combine(tools, "Good")));
        Assert.False(File.Exists(link));
    }

    [Fact]
    public void APackageGetsOneShortcutPerProgram_RemovingItDeletesThemAndTheFolder_AndAnotherProgramsShortcutIsLeft()
    {
        var tools = Root();
        var spec = new ToolSpec("M", "https://example.com/", "a.exe") { Unsigned = true, Programs = [new("Alpha", "a.exe"), new("Beta", "sub/b.exe")] };
        var entry = new DownloadEntry("m", "Pack", "https://example.com/m-1.zip", "1", Sha, null, null, null, null) { Tool = spec };
        var start = Path.Combine(_dir, "Start", "Tools");
        Directory.CreateDirectory(start);
        var other = Path.Combine(_dir, "other.exe");
        File.WriteAllText(other, "o");
        ShellLink.Create(Path.Combine(start, "Beta.lnk"), other, _dir, other); // not ours
        ToolCatalog.InstallFrom(entry, Zip(("a.exe", "a"), ("sub/b.exe", "b")));
        Assert.Equal(Path.Combine(tools, "M", "a.exe"), ShellLink.Read(Path.Combine(start, "Alpha.lnk")).Target);
        Assert.Equal(other, ShellLink.Read(Path.Combine(start, "Beta.lnk")).Target);

        DownloadManifest.Source = () => Manifest($"{{\"id\":\"m\",\"name\":\"Pack\",\"url\":\"https://example.com/m-1.zip\",\"sha256\":\"{Sha}\",\"tool\":{{\"folder\":\"M\",\"unsigned\":true,\"page\":\"https://example.com/\",\"exe\":\"a.exe\",\"programs\":[{{\"name\":\"Alpha\",\"path\":\"a.exe\"}},{{\"name\":\"Beta\",\"path\":\"sub/b.exe\"}}]}}}}");
        DownloadManifest.Reset();
        ToolCatalog.Remove("m");
        Assert.False(Directory.Exists(Path.Combine(tools, "M")));
        Assert.False(File.Exists(Path.Combine(start, "Alpha.lnk")));
        Assert.True(File.Exists(Path.Combine(start, "Beta.lnk")));
    }

    [Fact]
    public void AZipWhoseProgramTheVendorSignedLandsInItsFolder_AndNoStageIsLeft()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Pub Inc";
        ToolCatalog.InstallFrom(Tool, Zip(("bin/T.exe", "x"), ("readme.txt", "r")));
        Assert.Equal("x", File.ReadAllText(Path.Combine(tools, "T", "bin", "T.exe")));
        Assert.Equal(new[] { Path.Combine(tools, "T") }, Directory.GetDirectories(tools));
    }

    [Fact]
    public void TheToolsRootAndTheStageAreMadeAdminOnly_BeforeAnyFileIsWritten()
    {
        var tools = Root();
        var prepared = new List<(string Dir, int FilesUnderTools)>();
        ToolCatalog.PrepareFolder = d =>
        {
            Directory.CreateDirectory(d);
            prepared.Add((d, Directory.GetFiles(tools, "*", SearchOption.AllDirectories).Length));
        };
        ToolCatalog.SignerOf = _ => "Pub Inc";
        ToolCatalog.InstallFrom(Tool, Zip(("bin/T.exe", "x")));
        Assert.Equal(2, prepared.Count);
        Assert.Equal(tools, prepared[0].Dir);
        Assert.StartsWith(Path.Combine(tools, ".T.kos-new-"), prepared[1].Dir);
        Assert.All(prepared, p => Assert.Equal(0, p.FilesUnderTools)); // nothing unpacked before the folder is locked down
    }

    [Theory]
    [InlineData("Someone Else")]
    [InlineData(null)]
    public void AProgramSignedBySomeoneElseOrNotAtAllIsNotInstalled_AndItsStageIsDeleted(string? signer)
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => signer;
        var ex = Assert.Throws<InvalidDataException>(() => ToolCatalog.InstallFrom(Tool, Zip(("bin/T.exe", "x"))));
        Assert.Contains("nothing was installed", ex.Message);
        Assert.Empty(Directory.GetDirectories(tools)); // no T, no stage
    }

    [Fact]
    public void AZipWithoutTheProgramIsNotInstalled_AndItsStageIsDeleted()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Pub Inc";
        Assert.Throws<InvalidDataException>(() => ToolCatalog.InstallFrom(Tool, Zip(("other.exe", "x"))));
        Assert.Empty(Directory.GetDirectories(tools));
    }

    [Fact]
    public void AToolFolderThatIsAlreadyThereIsLeftAlone()
    {
        var tools = Root();
        ToolCatalog.SignerOf = _ => "Pub Inc";
        Directory.CreateDirectory(Path.Combine(tools, "T"));
        File.WriteAllText(Path.Combine(tools, "T", "mine.txt"), "mine");
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.InstallFrom(Tool, Zip(("bin/T.exe", "x"))));
        Assert.Equal(new[] { Path.Combine(tools, "T", "mine.txt") }, Directory.GetFiles(Path.Combine(tools, "T"), "*", SearchOption.AllDirectories));
        Assert.Single(Directory.GetDirectories(tools));
    }

    [Fact]
    public void ThePackageUnpackPathHasNoSpace_OrNothingIsUnpacked()
    {
        Assert.Equal(_dir, Installer.UnpackPath(_dir));
        var spaced = Path.Combine(_dir, "a b");
        Assert.Contains("a folder with a space", Assert.Throws<InvalidDataException>(() => Installer.UnpackPath(spaced)).Message);
    }

    [Theory]
    [InlineData("tool-msiutil", "forums.guru3d.com", "Devices › Interrupts")]
    [InlineData("tool-affinitychecker", "github.com", "Devices › Interrupts")]
    [InlineData("tool-processaffinitychanger", "github.com", "KOS Governor")]
    public void TheAffinityAndMsiTools_OnlyOpenTheirAuthorsPage_AndSayWhatTheToolboxAlreadyDoes(string id, string host, string toolbox)
    {
        var entry = ToolCatalog.Offers.Single(e => e.Id == id);
        Assert.Null(entry.Url);                                   // nothing is downloaded: no stable link, no license, unsigned
        Assert.Null(entry.Tool!.Exe);
        Assert.Equal(KosToolbox.Core.Text.Txt.ToolLinkOnly(entry.Name), ToolCatalog.Unavailable(entry));
        Assert.Throws<InvalidOperationException>(() => ToolCatalog.Validate(id)); // the elevated side refuses it
        var page = new Uri(entry.Tool.Page);
        Assert.Equal(("https", host), (page.Scheme, page.Host));
        Assert.Contains(toolbox, entry.Note);
    }

    [Fact]
    public void VlcIsAnOptionalPinnedDownload_AndAFileWithAnotherHashIsRefused()
    {
        var entry = DownloadManifest.Require("vlc");
        Assert.Equal(("3.0.24", "VideoLAN", "D711E1E1FE52052748C39080C7DCE63F6B7E4C315EFEDF1774A3F1957B782FF3"), (entry.Version, entry.Publisher, entry.Sha256));
        var app = SetupCatalog.Find("vlc")!;
        Assert.Null(app.UnavailableReason);
        Assert.False(app.InstallsThroughWinget);
        Assert.Matches(app.Detect[0], "VLC media player");
        Assert.DoesNotContain("vlc", FirstBoot.Browsers.Concat(FirstBoot.Runtimes)); // never installed by itself
        var other = Path.Combine(_dir, "vlc.exe");
        File.WriteAllBytes(other, new byte[entry.Size!.Value == 0 ? 1 : 3]);
        Assert.Throws<DownloadUnavailableException>(() => Downloader.VerifyFile(entry, other));
    }

    [Fact]
    public void ASevenZipIsUnpackedWithWindowsOwnTar_AndTheArchiveIsDeleted()
    {
        // a 7z made by the same tar.exe the product uses
        var source = Directory.CreateDirectory(Path.Combine(_dir, "src", "64")).FullName;
        File.WriteAllText(Path.Combine(source, "T.exe"), "x");
        var archive = Path.Combine(_dir, "t.7z");
        var made = Execution.ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "tar.exe"),
            $"--format 7zip -cf \"{archive}\" -C \"{Path.Combine(_dir, "src")}\" 64", TimeSpan.FromMinutes(1));
        Assert.Equal(0, made.ExitCode);
        var tools = Root();
        ToolCatalog.InstallFrom(new DownloadEntry("z", "Z", "https://example.com/z-1.7z", "1", Sha, null, null, null, null) { Tool = new ToolSpec("Z", "https://example.com/", "64/T.exe") { Unsigned = true } }, File.ReadAllBytes(archive));
        Assert.Equal("x", File.ReadAllText(Path.Combine(tools, "Z", "64", "T.exe")));
        Assert.Empty(Directory.GetFiles(Path.Combine(tools, "Z"), "*.7z"));
    }

    [Fact]
    public void NotepadPlusPlus_IsAnOptionalPinnedDownload_NeverWinget()
    {
        var entry = DownloadManifest.Find("notepadplusplus")!;
        Assert.Null(entry.Problem);
        Assert.Equal(("8.9.9.1", "NOTEPAD++", "CE3267F5C4E7E42F847E00F4B20234DA6150647203033CDDE34A69593EFC3152"), (entry.Version, entry.Publisher, entry.Sha256));
        Assert.StartsWith("https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.9.9.1/", entry.Url);
        var app = SetupCatalog.Find("notepadplusplus")!;
        Assert.Null(app.UnavailableReason);
        Assert.False(app.InstallsThroughWinget);               // the pin, not winget; its id only matches More programs' results
        Assert.Equal("Notepad++.Notepad++", app.Winget);
        Assert.Matches(app.Detect[0], "Notepad++ (64-bit x64)");
        Assert.DoesNotContain("notepadplusplus", FirstBoot.Browsers.Concat(FirstBoot.Runtimes)); // never installed by itself
    }
}
