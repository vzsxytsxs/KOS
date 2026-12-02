using System.Net;
using System.Security.Cryptography;
using System.Text;
using KosBuilder.Core;
using KosToolbox.Core.Setup;

namespace KosBuilder.Core.Tests;

/// <summary>Tests that swap the toolbox's shared HTTP client: never in parallel with each other.</summary>
[CollectionDefinition("Downloader", DisableParallelization = true)]
public sealed class DownloaderCollection;

/// <summary>
/// L1: Microsoft's catalogs and the ESD download against a fake HTTP server (no network): which entries are used, the SHA-256 and
/// signature checks, and that nothing off Microsoft's hosts is fetched. The Windows Update path uses a real .cab made with makecab.
/// </summary>
[Collection("Downloader")]
public class WindowsMediaTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("kos-media-").FullName;
    readonly HttpClient _old = Downloader.Http;
    readonly Func<string, string?> _oldSigner = WindowsMedia.SignerOf;
    readonly string _oldPin = WindowsMedia.Catalog25H2Sha256;
    readonly List<string> _requests = [];

    string Media => Path.Combine(TestFolders.Root, "media");

    public void Dispose()
    {
        Downloader.Http = _old;
        WindowsMedia.SignerOf = _oldSigner;
        WindowsMedia.Catalog25H2Sha256 = _oldPin;
        Directory.Delete(_root, true);
    }

    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    void Serve(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        Downloader.Http = new HttpClient(new Fake(r => { _requests.Add($"{r.Method} {r.RequestUri}"); var a = answer(r); a.RequestMessage ??= r; return a; }));

    static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    static string Entry(string file, string lang, string edition = "Professional", string arch = "x64", string? sha256 = null, string host = "dl.delivery.mp.microsoft.com", string size = "6355576165") =>
        $"<File id=\"\"><FileName>{file}</FileName><LanguageCode>{lang}</LanguageCode><Edition>{edition}</Edition><Architecture>{arch}</Architecture><Size>{size}</Size>"
        + (sha256 is null ? "<Sha1>0123456789012345678901234567890123456789</Sha1>" : $"<Sha256>{sha256}</Sha256>")
        + $"<FilePath>http://{host}/filestreamingservice/files/guid/{file}</FilePath></File>";

    const string ShaA = "a810305fa5388890b6ff45e6b4950721ad863a5b7aaf1c8f94bbebfb1d8560c1", ShaB = "c18aba3983181c122ed5ed1c92d00201bfad046be8f6849e5bf106435b47fb38";
    const string EnUs = "26300.9974.261109-1159.26h2_ge_release_svc_refresh_CLIENTCONSUMER_RET_x64FRE_en-us.esd";
    const string PtBr = "26300.9974.261109-1159.26h2_ge_release_svc_refresh_CLIENTCONSUMER_RET_x64FRE_pt-br.esd";

    static string Catalog(bool mctLayout) {
        var files = string.Concat(
            Entry(EnUs, "en-us", sha256: ShaA), Entry(EnUs, "en-us", edition: "Professional", sha256: ShaA), // listed twice: kept once
            Entry(EnUs, "en-us", edition: "Core", sha256: ShaA), Entry(PtBr, "pt-br", sha256: ShaB),
            Entry("x_de-de.esd", "de-de", sha256: ShaA), Entry("x_arm.esd", "en-us", arch: "ARM64", sha256: ShaA),
            Entry("sha1only_en-us.esd", "en-us"), Entry("evil_en-us.esd", "en-us", sha256: ShaA, host: "delivery.mp.microsoft.com.evil.example"),
            Entry("bad_en-us.esd", "en-us", sha256: "XYZ"), Entry("upper_en-us.esd", "en-us", sha256: ShaA.ToUpperInvariant()));
        return mctLayout
            ? $"<?xml version=\"1.0\"?><MCT><Catalogs><Catalog version=\"2.1\"><PublishedMedia><Files>{files}</Files></PublishedMedia></Catalog></Catalogs></MCT>"
            : $"<?xml version=\"1.0\" encoding=\"utf-8\" ?><PublishedMedia id=\"\" release=\"\"><Files>{files}</Files></PublishedMedia>";
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyProX64InEnUsAndPtBrWithASha256OnMicrosoftsHostsIsUsed(bool mctLayout)
    {
        var list = WindowsMedia.ParseCatalog(Catalog(mctLayout));
        Assert.Equal([(EnUs, "en-us", ShaA), (PtBr, "pt-br", ShaB), ("upper_en-us.esd", "en-us", ShaA)], list.Select(e => (e.FileName, e.Language, e.Sha256)));
        Assert.Equal("26300.9974", list[0].Build);
        Assert.Equal(6355576165, list[0].Size);
    }

    [Theory]
    [InlineData("http://dl.delivery.mp.microsoft.com/x", true)]
    [InlineData("http://tlu.dl.delivery.mp.microsoft.com/x", true)]
    [InlineData("https://download.microsoft.com/x", true)]
    [InlineData("http://delivery.mp.microsoft.com.evil.example/x", false)]
    [InlineData("http://evildelivery.mp.microsoft.com/x", false)]
    [InlineData("ftp://dl.delivery.mp.microsoft.com/x", false)]
    [InlineData("file://dl.delivery.mp.microsoft.com/x", false)]
    public void OnlyMicrosoftsDownloadHostsAreTrusted(string url, bool ok) => Assert.Equal(ok, WindowsMedia.MicrosoftHost(new Uri(url)));

    [Fact]
    public async Task The25H2CatalogIsReadOverHttpsFromTheDownloadCenter()
    {
        var xml = Encoding.UTF8.GetBytes(Catalog(false));
        WindowsMedia.Catalog25H2Sha256 = Convert.ToHexString(SHA256.HashData(xml)).ToLowerInvariant();
        Serve(r => Ok(xml));
        var list = await WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2);
        Assert.Equal(["GET " + WindowsMedia.Catalog25H2], _requests);
        Assert.StartsWith("https://download.microsoft.com/", WindowsMedia.Catalog25H2);
        Assert.Equal(3, list.Count);
    }

    /// <summary>A real products.cab holding <paramref name="xml"/> (makecab is in Windows).</summary>
    byte[] Cab(string xml)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "cabsrc")).FullName;
        File.WriteAllText(Path.Combine(dir, "products.xml"), xml);
        var r = KosToolbox.Core.Execution.ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, "makecab.exe"),
            $"\"{Path.Combine(dir, "products.xml")}\" \"{Path.Combine(dir, "products.cab")}\"").GetAwaiter().GetResult();
        Assert.True(r.ExitCode == 0, r.Output);
        return File.ReadAllBytes(Path.Combine(dir, "products.cab"));
    }

    void ServeLatest(byte[] cab, string? digest = null, string host = "tlu.dl.delivery.mp.microsoft.com")
    {
        digest ??= Convert.ToBase64String(SHA256.HashData(cab));
        // The shape Windows Update really answers with (2026-12-01): a list holding the update.
        var json = $$"""[{"UpdateIds":["x"],"FileLocations":[{"FileName":"products.cab","Size":{{cab.Length}},"Language":null,"Digest":"{{digest}}","ContentType":"Metadata","Url":"http://{{host}}/filestreamingservice/files/g?P1=1"}]}]""";
        Serve(r => r.Method == HttpMethod.Post ? Ok(Encoding.UTF8.GetBytes(json)) : Ok(cab));
    }

    [Fact]
    public async Task TheLatestCatalogIsACabWithWindowsUpdatesHashAndMicrosoftsSignature()
    {
        ServeLatest(Cab(Catalog(true)));
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        var list = await WindowsMedia.ReadCatalogAsync(MediaRelease.Latest);
        Assert.Equal(3, list.Count);
        Assert.Equal("POST " + WindowsMedia.UpdateService, _requests[0]);
        Assert.StartsWith("GET http://tlu.dl.delivery.mp.microsoft.com/", _requests[1]);
    }

    [Fact]
    public async Task ACabThatDoesntMatchWindowsUpdatesHashIsRefused()
    {
        ServeLatest(Cab(Catalog(true)), digest: Convert.ToBase64String(new byte[32]));
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest));
        Assert.Contains("SHA-256", e.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Microsoft Windows")] // another Microsoft certificate is not the catalog's signer
    [InlineData("Contoso")]
    public async Task ACabNotSignedByMicrosoftCorporationIsRefused(string? signer)
    {
        ServeLatest(Cab(Catalog(true)));
        WindowsMedia.SignerOf = _ => signer;
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest));
        Assert.Contains("signed by Microsoft", e.Message);
    }

    [Fact]
    public async Task ACabLinkOffMicrosoftsHostsIsNeverFetched()
    {
        ServeLatest(Cab(Catalog(true)), host: "cdn.example.com");
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest));
        Assert.Single(_requests); // the query only
    }

    [Fact]
    public async Task AnEsdIsKeptOnlyWhenItsSha256IsTheCatalogs()
    {
        var body = Encoding.UTF8.GetBytes("pretend this is 6 GB of Windows");
        var good = new EsdFile("w_en-us.esd", "en-us", body.Length, Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant(), new Uri("http://dl.delivery.mp.microsoft.com/f/w_en-us.esd"));
        Serve(_ => Ok(body));
        var path = await WindowsMedia.DownloadAsync(good, new Progress<DownloadProgress>());
        Assert.Equal(body, File.ReadAllBytes(path));
        Assert.Equal(Path.Combine(Media, "w_en-us.esd"), path);

        var bad = good with { FileName = "x_en-us.esd", Sha256 = ShaA };
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(bad, new Progress<DownloadProgress>()));
        Assert.Contains("SHA-256", e.Message);
        Assert.False(File.Exists(Path.Combine(Media, "x_en-us.esd"))); // deleted
        Assert.False(File.Exists(Path.Combine(Media, "x_en-us.esd.part")));
    }

    [Fact]
    public async Task AnEsdOffMicrosoftsHostsIsNeverDownloaded()
    {
        Serve(_ => Ok([1]));
        var esd = new EsdFile("w_en-us.esd", "en-us", 1, ShaA, new Uri("http://cdn.example.com/w_en-us.esd"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(esd, new Progress<DownloadProgress>()));
        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData("""{"FileLocations":[]}""", "no products catalog")]
    [InlineData("""[]""", "no products catalog")]
    [InlineData("""[{"UpdateIds":[]}]""", "no products catalog")]
    [InlineData("""[{"FileLocations":[{"FileName":"products.cab","Url":null,"Digest":"AAAA"}]}]""", "no products catalog")]
    [InlineData("""[1, "x"]""", "no products catalog")]
    [InlineData("""{"FileLocations":[{"FileName":"products.cab","Url":"http://tlu.dl.delivery.mp.microsoft.com/x","Digest":"AAAA"}]}""", "SHA-256")]
    public void AWindowsUpdateAnswerWithoutACatalogOrItsHashIsRefused(string json, string reason) =>
        // Every malformed answer becomes the page's InvalidOperationException, never another exception type that would crash the app.
        Assert.Contains(reason, Assert.Throws<InvalidOperationException>(() => WindowsMedia.ParseCatalogLocation(json)).Message);

    [Fact]
    public void TheRealAnswerShapeIsRead()
    {
        var (url, digest) = WindowsMedia.ParseCatalogLocation("""[{"UpdateIds":["7c564c1d"],"FileLocations":[{"FileName":"products.cab","Size":43535,"Language":null,"Digest":"4YZJZyI22DOUVU5s5jOi84mDR7clHjpmDCU/yft71vI=","ContentType":"Metadata","Url":"http://tlu.dl.delivery.mp.microsoft.com/filestreamingservice/files/3c17de4b?P1=1&P2=404"}]}]""");
        Assert.Equal("tlu.dl.delivery.mp.microsoft.com", url.Host);
        Assert.Equal("4YZJZyI22DOUVU5s5jOi84mDR7clHjpmDCU/yft71vI=", digest);
    }

    [Fact]
    public async Task The25H2CatalogIsPinnedAndAnotherFileIsRefused()
    {
        Serve(_ => Ok(Encoding.UTF8.GetBytes(Catalog(false))));
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2));
        Assert.Contains("25H2 catalog", e.Message);
        Assert.Matches("^[0-9a-f]{64}$", _oldPin); // the shipped pin
    }

    [Fact]
    public async Task AnAnswerRedirectedOffMicrosoftsHostsIsRefused()
    {
        var xml = Encoding.UTF8.GetBytes(Catalog(false));
        WindowsMedia.Catalog25H2Sha256 = Convert.ToHexString(SHA256.HashData(xml)).ToLowerInvariant();
        // As HttpClient reports a followed redirect: the final request is elsewhere.
        Serve(r => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(xml), RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://cdn.example.com/products.xml") });
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2));
        Assert.Contains("cdn.example.com", e.Message);
    }

    [Fact]
    public void ACatalogWithADtdIsNotParsed()
    {
        const string laughs = """<?xml version="1.0"?><!DOCTYPE l [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;">]><PublishedMedia><Files>&b;</Files></PublishedMedia>""";
        Assert.Throws<System.Xml.XmlException>(() => WindowsMedia.ParseCatalog(laughs));
    }

    [Theory]
    [InlineData(1)]   // more than the catalog says: cut off
    [InlineData(-1)]  // less: not the file
    public async Task AnEsdOfAnotherSizeThanTheCatalogsIsRefusedAndRemoved(int delta)
    {
        var body = Encoding.UTF8.GetBytes("pretend this is 6 GB of Windows");
        var esd = new EsdFile("s_en-us.esd", "en-us", body.Length - delta, Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant(), new Uri("http://dl.delivery.mp.microsoft.com/f/s_en-us.esd"));
        Serve(_ => Ok(body));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(esd, new Progress<DownloadProgress>()));
        Assert.False(File.Exists(Path.Combine(Media, "s_en-us.esd")));
        Assert.False(File.Exists(Path.Combine(Media, "s_en-us.esd.part")));
    }

    /// <summary>A body of <paramref name="length"/> zero bytes that counts how much was read from it.</summary>
    sealed class CountingStream(long length) : Stream
    {
        public long BytesRead { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, length - BytesRead);
            Array.Clear(buffer, offset, n);
            BytesRead += n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AServerThatSendsMoreThanTheCatalogsSizeIsCutOffEarly()
    {
        // 256 MB offered for a 10-byte ESD (no Content-Length): reading stops right after the catalog's size, it never fills the disk.
        var body = new CountingStream(256L << 20);
        Serve(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
        var esd = new EsdFile("big_en-us.esd", "en-us", 10, ShaA, new Uri("http://dl.delivery.mp.microsoft.com/f/big_en-us.esd"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(esd, new Progress<DownloadProgress>()));
        Assert.True(body.BytesRead <= 4L << 20, $"read {body.BytesRead} bytes");
        Assert.False(File.Exists(Path.Combine(Media, "big_en-us.esd.part")));
    }

    /// <summary>Records what the engine was asked and answers as esd-to-base.ps1 would.</summary>
    sealed class EngineFake : IScriptRunner
    {
        public IReadOnlyList<string>? Args { get; private set; }
        public Task<KosToolbox.Core.Execution.ProcessResult> RunAsync(string script, IReadOnlyList<string> a, Action<string>? onLine, TimeSpan timeout, CancellationToken ct)
        {
            Args = a;
            File.WriteAllText(a[a.ToList().IndexOf("-ResultFile") + 1], $$"""{ "destination": {{System.Text.Json.JsonSerializer.Serialize(a[a.ToList().IndexOf("-Destination") + 1])}}, "build": "26200.6584", "error": null }""");
            return Task.FromResult(new KosToolbox.Core.Execution.ProcessResult(0, "", false));
        }
    }

    [Fact]
    public async Task TheWholeWayFromTheCatalogToABaseFolder()
    {
        var esdBody = Encoding.UTF8.GetBytes("pretend this is the 25H2 ESD");
        var sha = Convert.ToHexString(SHA256.HashData(esdBody)).ToLowerInvariant();
        var xml = Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><PublishedMedia><Files>{Entry("26200.6584.x_pt-br.esd", "pt-br", sha256: sha, size: esdBody.Length.ToString())}</Files></PublishedMedia>");
        WindowsMedia.Catalog25H2Sha256 = Convert.ToHexString(SHA256.HashData(xml)).ToLowerInvariant();
        Serve(r => r.RequestUri!.AbsoluteUri == WindowsMedia.Catalog25H2 ? Ok(xml) : Ok(esdBody));
        var engine = new EngineFake();
        var said = new List<string>();
        var dest = Path.Combine(_root, "new base");
        var (r, esd) = await WindowsMedia.PrepareBaseAsync(new Engine(@"C:\eng"), MediaRelease.Release25H2, "pt-br", dest, engine, new SyncProgress<string>(said.Add), new Progress<DownloadProgress>());
        Assert.True(r.Succeeded, r.Error);
        Assert.Equal((dest, "26200.6584"), (r.Destination, r.Build));
        Assert.Equal("26200.6584.x_pt-br.esd", esd!.FileName);
        // The ESD the engine converts is the checked one, in the admin-only media folder, with its catalog SHA-256.
        Assert.Equal(["-Esd", Path.Combine(Media, "26200.6584.x_pt-br.esd"), "-Sha256", sha], engine.Args!.Take(4));
        Assert.Equal(esdBody, File.ReadAllBytes(Path.Combine(Media, "26200.6584.x_pt-br.esd")));
        Assert.Equal(3, said.Count); // reading, found, converting
    }

    [Theory]
    [InlineData("de-de")]   // not a language KOS is built in: nothing is asked of the network
    [InlineData("en-us")]   // the catalog lists none for it
    public async Task ALanguageWithoutAnEsdStopsBeforeAnyDownload(string language)
    {
        var xml = Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><PublishedMedia><Files>{Entry(PtBr, "pt-br", sha256: ShaB)}</Files></PublishedMedia>");
        WindowsMedia.Catalog25H2Sha256 = Convert.ToHexString(SHA256.HashData(xml)).ToLowerInvariant();
        Serve(_ => Ok(xml));
        var engine = new EngineFake();
        var (r, esd) = await WindowsMedia.PrepareBaseAsync(new Engine(@"C:\eng"), MediaRelease.Release25H2, language, Path.Combine(_root, "b"), engine, new Progress<string>(), new Progress<DownloadProgress>());
        Assert.False(r.Succeeded);
        Assert.Null(esd);
        Assert.Null(engine.Args);
        Assert.True(_requests.Count <= 1); // at most the catalog
        if (language == "de-de") Assert.Empty(_requests);
    }

    sealed class SyncProgress<T>(Action<T> report) : IProgress<T> { public void Report(T value) => report(value); }

    [Fact]
    public async Task ATooBigCatalogAnswerIsNotRead()
    {
        Serve(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(new byte[40 * 1024 * 1024])) });
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2));
        Assert.Contains("larger than expected", e.Message);
    }
}
