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
    readonly List<string> _requests = [];

    public WindowsMediaTests() => Downloader.DisableAria2 = true;

    public void Dispose()
    {
        Downloader.Http = _old;
        WindowsMedia.SignerOf = _oldSigner;
        Directory.Delete(_root, true);
    }

    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    void Serve(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        Downloader.Http = new HttpClient(new Fake(r => { _requests.Add($"{r.Method} {r.RequestUri}"); return answer(r); }));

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
        Serve(r => Ok(Encoding.UTF8.GetBytes(Catalog(false))));
        var list = await WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2, _root);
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
        var json = $$"""{"UpdateIds":["x"],"FileLocations":[{"FileName":"products.cab","Size":{{cab.Length}},"Digest":"{{digest}}","ContentType":"Metadata","Url":"http://{{host}}/filestreamingservice/files/g?P1=1"}]}""";
        Serve(r => r.Method == HttpMethod.Post ? Ok(Encoding.UTF8.GetBytes(json)) : Ok(cab));
    }

    [Fact]
    public async Task TheLatestCatalogIsACabWithWindowsUpdatesHashAndMicrosoftsSignature()
    {
        ServeLatest(Cab(Catalog(true)));
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        var list = await WindowsMedia.ReadCatalogAsync(MediaRelease.Latest, _root);
        Assert.Equal(3, list.Count);
        Assert.Equal("POST " + WindowsMedia.UpdateService, _requests[0]);
        Assert.StartsWith("GET http://tlu.dl.delivery.mp.microsoft.com/", _requests[1]);
    }

    [Fact]
    public async Task ACabThatDoesntMatchWindowsUpdatesHashIsRefused()
    {
        ServeLatest(Cab(Catalog(true)), digest: Convert.ToBase64String(new byte[32]));
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest, _root));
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
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest, _root));
        Assert.Contains("signed by Microsoft", e.Message);
    }

    [Fact]
    public async Task ACabLinkOffMicrosoftsHostsIsNeverFetched()
    {
        ServeLatest(Cab(Catalog(true)), host: "cdn.example.com");
        WindowsMedia.SignerOf = _ => "Microsoft Corporation";
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Latest, _root));
        Assert.Single(_requests); // the query only
    }

    [Fact]
    public async Task AnEsdIsKeptOnlyWhenItsSha256IsTheCatalogs()
    {
        var body = Encoding.UTF8.GetBytes("pretend this is 6 GB of Windows");
        var good = new EsdFile("w_en-us.esd", "en-us", body.Length, Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant(), new Uri("http://dl.delivery.mp.microsoft.com/f/w_en-us.esd"));
        Serve(_ => Ok(body));
        var path = await WindowsMedia.DownloadAsync(good, _root, new Progress<DownloadProgress>());
        Assert.Equal(body, File.ReadAllBytes(path));
        Assert.Equal(Path.Combine(_root, "w_en-us.esd"), path);

        var bad = good with { FileName = "x_en-us.esd", Sha256 = ShaA };
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(bad, _root, new Progress<DownloadProgress>()));
        Assert.Contains("SHA-256", e.Message);
        Assert.False(File.Exists(Path.Combine(_root, "x_en-us.esd"))); // deleted
    }

    [Fact]
    public async Task AnEsdOffMicrosoftsHostsIsNeverDownloaded()
    {
        Serve(_ => Ok([1]));
        var esd = new EsdFile("w_en-us.esd", "en-us", 1, ShaA, new Uri("http://cdn.example.com/w_en-us.esd"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.DownloadAsync(esd, _root, new Progress<DownloadProgress>()));
        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData("""{"FileLocations":[]}""", "no products catalog")]
    [InlineData("""{"FileLocations":[{"FileName":"products.cab","Url":"http://tlu.dl.delivery.mp.microsoft.com/x","Digest":"AAAA"}]}""", "SHA-256")]
    public void AWindowsUpdateAnswerWithoutACatalogOrItsHashIsRefused(string json, string reason) =>
        Assert.Contains(reason, Assert.Throws<InvalidOperationException>(() => WindowsMedia.ParseCatalogLocation(json)).Message);

    [Fact]
    public async Task ATooBigCatalogAnswerIsNotRead()
    {
        Serve(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(new byte[40 * 1024 * 1024])) });
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => WindowsMedia.ReadCatalogAsync(MediaRelease.Release25H2, _root));
        Assert.Contains("larger than expected", e.Message);
    }
}
