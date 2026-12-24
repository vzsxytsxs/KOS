using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The download manifest (manifests/downloads.json): what the Toolbox may download and run is only what is pinned there with a non-moving https
/// link, a SHA-256 and a publisher; the gate checks the file before anything opens it and deletes one that does not match.
/// </summary>
[Collection("AppPaths.DataRoot")] // Downloader.Http and the manifest are statics replaced here
public class DownloadManifestTests : IDisposable
{
    readonly HttpClient _http = Downloader.Http;
    readonly Func<byte[]> _source = DownloadManifest.Source;
    readonly string _folder = Path.Combine(Path.GetTempPath(), "kos-dl-" + Guid.NewGuid().ToString("N"));

    public DownloadManifestTests() => Downloader.DisableAria2 = true;

    public void Dispose()
    {
        Downloader.Http = _http;
        Downloader.DisableAria2 = false;
        DownloadManifest.Source = _source;
        DownloadManifest.Reset();
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { }                    // a temp folder that could not be removed is cleaned by the system later
        catch (UnauthorizedAccessException) { }    // same
    }

    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string HashOf(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static readonly DownloadEntry Pinned = new("x", "X", "https://example.com/x-1.2.exe", "1.2", new string('a', 64), null, "Pub Inc", null, null);

    sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Requests++; return Task.FromResult(respond(request)); }
    }

    static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };

    // ---------- the manifest ----------

    [Fact]
    public void TheEmbeddedManifestIsTheFileInTheManifestsFolderAndParses()
    {
        Assert.Equal(File.ReadAllBytes(Path.Combine(Repo(), "manifests", "downloads.json")), DownloadManifest.Source());
        Assert.NotEmpty(DownloadManifest.Entries);
        Assert.Equal(DownloadManifest.Entries.Count, DownloadManifest.Entries.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void AnEntryIsAvailableOnlyWithAHttpsFixedLinkASha256AndAPublisher()
    {
        Assert.Null(Pinned.Problem);
        foreach (var broken in new[]
                 {
                     Pinned with { Url = null }, Pinned with { Sha256 = null }, Pinned with { Publisher = null }, Pinned with { Publisher = "" },
                     Pinned with { Url = "http://example.com/x.exe" },
                     Pinned with { Url = "https://example.com/latest/x.exe" }, Pinned with { Url = "https://raw.githubusercontent.com/o/r/main/run.ps1" },
                     Pinned with { Url = "https://github.com/o/r/releases/download/nightly/app.asar" }, Pinned with { Url = "https://example.com/dl?latest?x" },
                     Pinned with { Sha256 = "abc" }, Pinned with { Sha256 = new string('g', 64) },
                 })
            Assert.NotNull(broken.Problem);
    }

    [Fact]
    public void NothingInTheShippedManifestIsAvailableUnlessItIsFullyPinned_AndTheUnpinnedOnesSayWhy()
    {
        foreach (var e in DownloadManifest.Entries)
        {
            // only a Tools page program its entry calls unsigned may be pinned without a publisher
            var full = e.Url is { Length: > 0 } && e.Sha256 is { Length: 64 } && (e.Publisher is { Length: > 0 } || e.Tool is { Unsigned: true, Install: null });
            Assert.Equal(full, e.Problem is null);
            if (e.Problem is not null) Assert.Contains("isn't available", e.Problem);
            Assert.Equal(e.Problem, DownloadManifest.Unavailable(e.Id));
        }
        Assert.Throws<DownloadUnavailableException>(() => DownloadManifest.Require("not-in-the-manifest"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(",\"unsigned\":true", true)]
    [InlineData(",\"unsigned\":true,\"install\":[\"/S\"]", false)]
    public void AToolWithoutAPublisherDownloadsOnlyWhenItSaysUnsigned_AndNeverAsAnInstaller(string extra, bool available)
    {
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes($$$"""{"entries":[{"id":"t","url":"https://example.com/t-1.zip","sha256":"{{{new string('c', 64)}}}","tool":{"folder":"T","page":"https://example.com/","exe":"T.exe"{{{extra}}}}}]}""");
        DownloadManifest.Reset();
        Assert.Equal(available, DownloadManifest.Find("t")!.Problem is null);
    }

    [Fact]
    public void EverySetupDownloadHasAnEntry_AndEveryEntryBelongsToSomething()
    {
        var downloads = SetupCatalog.All.Where(a => a.Resolve is not null).Select(a => a.Id).ToList();
        Assert.All(downloads, id => Assert.NotNull(DownloadManifest.Find(id)));
        var others = new[] { "openasar", "vencord-installer-cli", "obs-theme-fluent-dark-grey" }.Concat(KosToolbox.Core.Tools.ToolCatalog.Offers.Select(e => e.Id)).ToArray();
        Assert.All(others, id => Assert.NotNull(DownloadManifest.Find(id)));
        Assert.Empty(DownloadManifest.Entries.Select(e => e.Id).Except(downloads).Except(others)); // nothing listed that nothing uses
    }

    [Fact]
    public void SetupProgramsAreUnavailableUnlessPinned()
    {
        foreach (var a in SetupCatalog.All.Where(a => a.Variants.Length == 0))
        {
            if (a.StoreUrl is not null || a.InstallsThroughWinget) Assert.Null(a.UnavailableReason); // the Store and winget cards install on a click
            else Assert.Equal(DownloadManifest.Unavailable(a.Id), a.UnavailableReason);
        }
        Assert.Equal(Txt.SetupVersionsUnavailable, SetupCatalog.Find("spotify")!.UnavailableReason);
    }

    [Fact]
    public async Task APinnedProgramIsAvailableAndItsLinkAndVersionAreTheManifests()
    {
        var json = $$"""{"schema":1,"entries":[{"id":"vesktop","name":"Vesktop","url":"https://example.com/v/Vesktop-Setup-1.5.exe","version":"1.5","sha256":"{{new string('b', 64)}}","size":null,"publisher":"Pub Inc"}]}""";
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes(json);
        DownloadManifest.Reset();
        var app = SetupCatalog.Find("vesktop")!;
        Assert.Null(app.UnavailableReason);
        Assert.Equal("https://example.com/v/Vesktop-Setup-1.5.exe", await app.Resolve!(Downloader.Http, CancellationToken.None));
        Assert.Equal("1.5", await app.Latest!(Downloader.Http, CancellationToken.None));
        Assert.Equal("Pub Inc", DownloadManifest.Find("vesktop")!.Publisher);
        Assert.NotNull(SetupCatalog.Find("equibop")!.UnavailableReason); // the others stay unavailable
    }

    [Fact]
    public void AMalformedManifestOffersNothing()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => DownloadManifest.Parse(Encoding.UTF8.GetBytes("{ not json")));
        Assert.Throws<InvalidDataException>(() => DownloadManifest.Parse(Encoding.UTF8.GetBytes("""{"entries":[{"name":"no id"}]}""")));
        Assert.Throws<InvalidDataException>(() => DownloadManifest.Parse(Encoding.UTF8.GetBytes("""{"entries":[{"id":"a"},{"id":"a"}]}""")));
    }

    // ---------- the gate ----------

    [Fact]
    public async Task AnUnpinnedEntryIsRefusedBeforeAnyRequest()
    {
        var handler = new FakeHandler(_ => Ok("x"));
        Downloader.Http = new HttpClient(handler);
        foreach (var unpinned in new[] { Pinned with { Sha256 = null }, Pinned with { Publisher = null }, Pinned with { Url = "https://example.com/latest/x.exe" }, Pinned with { Url = "http://example.com/x.exe" } })
        {
            await Assert.ThrowsAsync<DownloadUnavailableException>(() => Downloader.DownloadPinnedAsync(unpinned, "x.exe", _folder, new Progress<DownloadProgress>(), CancellationToken.None));
            await Assert.ThrowsAsync<DownloadUnavailableException>(() => Downloader.GetPinnedBytesAsync(unpinned, 1000, CancellationToken.None));
        }
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task AFileThatMatchesItsPinIsKept()
    {
        Downloader.Http = new HttpClient(new FakeHandler(_ => Ok("the installer")));
        var entry = Pinned with { Sha256 = HashOf("the installer"), Size = 13 };
        var (path, aria2) = await Downloader.DownloadPinnedAsync(entry, "x.exe", _folder, new Progress<DownloadProgress>(), CancellationToken.None);
        Assert.False(aria2);
        Assert.Equal("the installer", File.ReadAllText(path));
        Assert.Equal(Encoding.UTF8.GetBytes("the installer"), await Downloader.GetPinnedBytesAsync(entry, 1000, CancellationToken.None));
    }

    [Fact]
    public async Task AFileThatDoesNotMatchItsPinIsDeletedAndNothingIsReturned()
    {
        Downloader.Http = new HttpClient(new FakeHandler(_ => Ok("something else")));
        var entry = Pinned with { Sha256 = HashOf("the installer") };
        var ex = await Assert.ThrowsAsync<DownloadUnavailableException>(() => Downloader.DownloadPinnedAsync(entry, "x.exe", _folder, new Progress<DownloadProgress>(), CancellationToken.None));
        Assert.Contains("does not match the SHA-256 KOS pinned", ex.Message);
        Assert.Empty(Directory.EnumerateFiles(_folder)); // not even a partial file is left
        await Assert.ThrowsAsync<DownloadUnavailableException>(() => Downloader.GetPinnedBytesAsync(entry, 1000, CancellationToken.None));
        // the right hash but a wrong size is refused too
        var sized = Pinned with { Sha256 = HashOf("something else"), Size = 99 };
        var sizeEx = await Assert.ThrowsAsync<DownloadUnavailableException>(() => Downloader.DownloadPinnedAsync(sized, "x.exe", _folder, new Progress<DownloadProgress>(), CancellationToken.None));
        Assert.Contains("bytes", sizeEx.Message);
        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    [Fact]
    public async Task APinnedDataFileLargerThanTheLimitIsRefused()
    {
        Downloader.Http = new HttpClient(new FakeHandler(_ => Ok("0123456789")));
        await Assert.ThrowsAsync<IOException>(() => Downloader.GetPinnedBytesAsync(Pinned with { Sha256 = HashOf("0123456789") }, 5, CancellationToken.None));
        // a server that does not announce the length: the limit still holds after the read
        Downloader.Http = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NoLengthStream(Encoding.UTF8.GetBytes("0123456789"))) }));
        await Assert.ThrowsAsync<IOException>(() => Downloader.GetPinnedBytesAsync(Pinned with { Sha256 = HashOf("0123456789") }, 5, CancellationToken.None));
    }

    sealed class NoLengthStream(byte[] bytes) : MemoryStream(bytes) { public override bool CanSeek => false; }

    [Fact]
    public void TheCatalogsPublisherOrTheManifestsDecidesWhoMustHaveSignedTheFile()
    {
        // System.Private.CoreLib.dll is signed by Microsoft (Authenticode, embedded).
        var file = typeof(object).Assembly.Location;
        var signer = Installer.Signer(file);
        Assert.NotNull(signer);
        var app = new SetupApp("vesktop", "Vesktop", "x", "x");
        Assert.Equal(signer, Installer.Signer(app, file));                                                   // no publisher named anywhere: any valid signer, as before
        Assert.Equal(signer, Installer.Signer(app with { Publisher = signer }, file));
        Assert.Null(Installer.Signer(app with { Publisher = "Someone Else" }, file));
        var json = $$"""{"entries":[{"id":"vesktop","name":"V","url":"https://example.com/v.exe","sha256":"{{new string('c', 64)}}","publisher":"Someone Else"}]}""";
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes(json);
        DownloadManifest.Reset();
        Assert.Null(Installer.Signer(app, file));                                                            // the manifest's publisher applies
        Assert.Null(Installer.Signer(app with { Publisher = signer }, file));                                // the catalog and the manifest name different publishers: refused
        var agree = $$"""{"entries":[{"id":"vesktop","name":"V","url":"https://example.com/v.exe","sha256":"{{new string('c', 64)}}","publisher":"{{signer}}"}]}""";
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes(agree);
        DownloadManifest.Reset();
        Assert.Equal(signer, Installer.Signer(app with { Publisher = signer }, file));                       // both name the same one
    }

    [Fact]
    public void ARequiredPublisherIsNeverWaivedByTheUnsignedFlag()
    {
        var unsigned = new SetupApp("vesktop", "Vesktop", "x", "x") { Unsigned = true };
        Assert.True(Installer.AllowsUnsigned(unsigned));                                                      // nothing names a publisher: the developer does not sign it
        Assert.False(Installer.AllowsUnsigned(unsigned with { Publisher = "Someone" }));                      // the catalog names one
        var json = $$"""{"entries":[{"id":"vesktop","name":"V","url":"https://example.com/v.exe","sha256":"{{new string('c', 64)}}","publisher":"Someone"}]}""";
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes(json);
        DownloadManifest.Reset();
        Assert.False(Installer.AllowsUnsigned(unsigned));                                                     // the manifest names one
        Assert.False(Installer.AllowsUnsigned(new SetupApp("x", "X", "x", "x")));                              // not marked unsigned at all
        // artifacts the Toolbox cannot check a signature on have no publisher in the shipped manifest (one would be a field nothing checks)
        DownloadManifest.Source = _source;
        DownloadManifest.Reset();
        var unsignedIds = SetupCatalog.All.Where(a => a.Unsigned).Select(a => a.Id).Concat(new[] { "openasar", "obs-theme-fluent-dark-grey", "spotx-new", "spotx-old", "vencord-installer-cli" });
        Assert.All(unsignedIds, id => Assert.Null(DownloadManifest.Find(id)?.Publisher));
    }

    [Fact]
    public void TheFileThatRunsMustBeExactlyThePinnedOne()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "OnboardMemoryManager.exe");
        File.WriteAllText(file, "the program");
        var app = SetupCatalog.Find("logitech-omm")!;                                                         // portable: the file itself runs
        Assert.Throws<DownloadUnavailableException>(() => Installer.CheckPin(app, file));                      // not pinned: nothing opens
        var json = $$"""{"entries":[{"id":"logitech-omm","name":"L","url":"https://example.com/o.exe","sha256":"{{HashOf("the program")}}","publisher":"Logitech Inc"}]}""";
        DownloadManifest.Source = () => Encoding.UTF8.GetBytes(json);
        DownloadManifest.Reset();
        Installer.CheckPin(app, file);                                                                        // the pinned file
        File.WriteAllText(file, "another program swapped in");
        Assert.Throws<DownloadUnavailableException>(() => Installer.CheckPin(app, file));                      // swapped after the download
        Installer.CheckPin(SetupCatalog.Find("afterburner")!, file);                                          // a zip's installer is covered by the zip's hash
    }

    [Fact]
    public async Task APinnedDownloadKeepsTheCatalogsFileNameWhateverTheServerSays()
    {
        Downloader.Http = new HttpClient(new FakeHandler(_ =>
        {
            var r = Ok("the installer");
            r.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileName = "evil.exe" };
            return r;
        }));
        var (path, _) = await Downloader.DownloadPinnedAsync(Pinned with { Sha256 = HashOf("the installer") }, "x.exe", _folder, new Progress<DownloadProgress>(), CancellationToken.None);
        Assert.Equal("x.exe", Path.GetFileName(path));
    }

    // ---------- what may call the network ----------

    static IEnumerable<(string Rel, string Text)> CoreSources() =>
        Directory.EnumerateFiles(Path.Combine(Repo(), "toolbox", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]"))
            .Select(f => (Path.GetRelativePath(Repo(), f).Replace('\\', '/'), File.ReadAllText(f)));

    [Fact]
    public void OnlyTheKnownFlowsDownloadWithoutAPin_AndNoCodeIsFetchedAsRawBytesAnywhereElse()
    {
        // These verify the file another way (publisher signature, the Store's digest, Microsoft's SHA-256): documented in docs/network.md.
        var unpinned = new[] { "toolbox/src/KosToolbox.Core/Drivers/NvidiaDriver.cs", "toolbox/src/KosToolbox.Core/Drivers/BluetoothDriver.cs", "toolbox/src/KosToolbox.Core/Apps/StoreDownloader.cs", "toolbox/src/KosToolbox.Core/Setup/Downloader.cs",
                        "toolbox/src/KosToolbox.Core/Update/UpdateInstaller.cs" }; // the last: KOS Setup, checked against the SHA-256 in the signed release manifest
        var callers = CoreSources().Where(s => s.Text.Contains("DownloadUnverifiedAsync(", StringComparison.Ordinal)).Select(s => s.Rel).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(unpinned.OrderBy(x => x, StringComparer.Ordinal).ToList(), callers);
        // raw bytes or text from the network only in the pinned helper (the metadata lookups use GetStringAsync, which is never run or installed)
        var raw = CoreSources().Where(s => Regex.IsMatch(s.Text, @"Http\.(GetByteArrayAsync|GetStreamAsync)\(")).Select(s => s.Rel).ToList();
        Assert.Empty(raw);
        // the flows that run or install what they download use the pinned gate
        foreach (var (file, needle) in new[] { ("toolbox/src/KosToolbox.Core/Debloat/DiscordDebloat.cs", "GetPinnedBytesAsync"),
                                               ("toolbox/src/KosToolbox.Core/Debloat/DiscordDebloat.cs", "DownloadPinnedAsync"), ("toolbox/src/KosToolbox.Core/Debloat/ObsDebloat.cs", "GetPinnedBytesAsync"),
                                               ("toolbox/src/KosToolbox/ViewModels/SetupPage.cs", "DownloadPinnedAsync"), ("toolbox/src/KosToolbox/ViewModels/SetupPage.cs", "Downloader.PortablePlace"),
                                               ("toolbox/src/KosToolbox/ViewModels/SetupPage.cs", "Installer.CheckPin") })
            Assert.Contains(needle, File.ReadAllText(Path.Combine(Repo(), file.Replace('/', Path.DirectorySeparatorChar))));
        // the three places that open a Setup file check the pin on it: after the download, on "run again" and on a portable already in a folder
        Assert.Equal(3, Regex.Matches(File.ReadAllText(Path.Combine(Repo(), "toolbox", "src", "KosToolbox", "ViewModels", "SetupPage.cs")), @"Installer\.CheckPin\(").Count);
    }
}
