using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosBuilder.Core;

/// <summary>Which Microsoft catalog the media comes from (decision 0010).</summary>
public enum MediaRelease
{
    /// <summary>The Media Creation Tool's current catalog, from Windows Update: a .cab signed by Microsoft.</summary>
    Latest,
    /// <summary>The 25H2 catalog Microsoft publishes on its Download Center (products.xml over HTTPS; frozen at its release).</summary>
    Release25H2,
}

/// <summary>A Windows 11 Pro x64 ESD from a Microsoft catalog: its SHA-256 comes from the catalog, its link is Microsoft's.</summary>
public sealed record EsdFile(string FileName, string Language, long Size, string Sha256, Uri Url)
{
    /// <summary>The build in the file name ("26300.9974.261109-1159.26h2_..." → "26300.9974"); the catalog has no build field.</summary>
    public string? Build => FileName.Split('.') is [var a, var b, ..] && a.All(char.IsAsciiDigit) && b.All(char.IsAsciiDigit) ? $"{a}.{b}" : null;
}

/// <summary>
/// Windows 11 media from Microsoft's own catalogs (the Media Creation Tool's products.xml), never from the download page (it has an
/// anti-automation step). Every network call is listed in docs/network.md. Only Pro x64 in en-US and pt-BR, only with a SHA-256.
/// </summary>
public static class WindowsMedia
{
    public static readonly IReadOnlyList<string> Languages = ["en-us", "pt-br"];

    /// <summary>Microsoft's Download Center file "products_25H2" (details page id=108396).</summary>
    internal const string Catalog25H2 = "https://download.microsoft.com/download/eb1cc454-1c9a-4c94-adf8-b30c7f3d03d1/products.xml";
    /// <summary>The Windows Update query the Media Creation Tool makes for its catalog (answers with the products.cab link and its SHA-256).</summary>
    internal const string UpdateService = "https://fe3.delivery.mp.microsoft.com/UpdateMetadataService/updates/search/v1/bydeviceinfo";
    internal const string CatalogQuery = """{"Products":"PN=Windows.Products.Cab.amd64&V=26200.0.0.0","DeviceAttributes":"MediaBranch=br_release;App=Setup360;OfflineAttributesOnly=0;AppVer=10.0;CurrentBranch=br_release;OSArchitecture=AMD64;InstallationType=Client;DUInternal=0;FlightRing=Retail;OSSKUId=48;IsoCountryShortCode=US;OSVersion=10.0.26100.1;EditionId=Professional;DUScan=1"}""";
    const long MaxCatalogBytes = 32 * 1024 * 1024;

    /// <summary>Who signed a file (valid Authenticode); tests replace it.</summary>
    internal static Func<string, string?> SignerOf { get; set; } = Installer.Signer;

    /// <summary>A Microsoft download host: the ESD and catalog links must point to one.</summary>
    internal static bool MicrosoftHost(Uri u) => u.Scheme is "http" or "https" && (u.Host.EndsWith(".delivery.mp.microsoft.com", StringComparison.OrdinalIgnoreCase)
        || u.Host.Equals("download.microsoft.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The Pro x64 ESDs in en-US and pt-BR from a products.xml (both of Microsoft's layouts: //File). An entry without a 64-digit SHA-256,
    /// or with a link off Microsoft's download hosts, is left out: the plain-http link is trusted only through that hash.
    /// </summary>
    internal static IReadOnlyList<EsdFile> ParseCatalog(string xml)
    {
        var doc = XDocument.Parse(xml, LoadOptions.None);
        string V(XElement f, string name) => f.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";
        var list = new List<EsdFile>();
        foreach (var f in doc.Descendants().Where(e => e.Name.LocalName == "File"))
        {
            var lang = V(f, "LanguageCode").ToLowerInvariant();
            var sha = V(f, "Sha256").ToLowerInvariant();
            if (V(f, "Edition") != "Professional" || V(f, "Architecture") != "x64" || !Languages.Contains(lang)) continue;
            if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower)) continue;
            if (!Uri.TryCreate(V(f, "FilePath"), UriKind.Absolute, out var url) || !MicrosoftHost(url)) continue;
            if (!long.TryParse(V(f, "Size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) || size <= 0) continue;
            var name = V(f, "FileName");
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !name.EndsWith(".esd", StringComparison.OrdinalIgnoreCase)) continue;
            // One ESD is listed once per edition it holds: keep it once.
            if (!list.Any(e => e.FileName == name)) list.Add(new EsdFile(name, lang, size, sha, url));
        }
        return list;
    }

    /// <summary>The products.cab link and its SHA-256 (base64) from the Windows Update answer.</summary>
    internal static (Uri Url, string Sha256Base64) ParseCatalogLocation(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var f in doc.RootElement.GetProperty("FileLocations").EnumerateArray())
        {
            if (f.GetProperty("FileName").GetString() is not { } name || !name.Equals("products.cab", StringComparison.OrdinalIgnoreCase)) continue;
            var url = new Uri(f.GetProperty("Url").GetString()!);
            var digest = f.GetProperty("Digest").GetString()!;
            if (!MicrosoftHost(url)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(url.Host));
            if (Convert.FromBase64String(digest).Length != 32) throw new InvalidOperationException(Txt.BuilderMediaNoHash);
            return (url, digest);
        }
        throw new InvalidOperationException(Txt.BuilderMediaNoCatalog);
    }

    /// <summary>Reads a catalog: the 25H2 products.xml over HTTPS, or the current products.cab (its SHA-256 from Windows Update and Microsoft's signature checked, then expanded).</summary>
    public static async Task<IReadOnlyList<EsdFile>> ReadCatalogAsync(MediaRelease release, string workFolder, CancellationToken ct = default)
    {
        Directory.CreateDirectory(workFolder);
        if (release == MediaRelease.Release25H2)
            return ParseCatalog(Encoding.UTF8.GetString(await GetLimitedAsync(new HttpRequestMessage(HttpMethod.Get, Catalog25H2), ct).ConfigureAwait(false)));

        var query = new HttpRequestMessage(HttpMethod.Post, UpdateService) { Content = new StringContent(CatalogQuery, Encoding.UTF8, "application/json") };
        var (cabUrl, digest) = ParseCatalogLocation(Encoding.UTF8.GetString(await GetLimitedAsync(query, ct).ConfigureAwait(false)));
        var cab = Path.Combine(workFolder, "products.cab");
        await File.WriteAllBytesAsync(cab, await GetLimitedAsync(new HttpRequestMessage(HttpMethod.Get, cabUrl), ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        await using (var s = File.OpenRead(cab))
            if (Convert.ToBase64String(await SHA256.HashDataAsync(s, ct).ConfigureAwait(false)) != digest) throw new InvalidOperationException(Txt.BuilderMediaHashMismatch("products.cab"));
        if (SignerOf(cab) is not "Microsoft Corporation") throw new InvalidOperationException(Txt.BuilderMediaNotSigned("products.cab"));
        var outDir = Directory.CreateDirectory(Path.Combine(workFolder, "catalog")).FullName;
        var xml = Path.Combine(outDir, "products.xml");
        File.Delete(xml);
        // The output named as a file: given only a folder, expand.exe names a single-file cab's content after the cab.
        var expand = await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, "expand.exe"), $"\"{cab}\" -F:products.xml \"{xml}\"", ct: ct).ConfigureAwait(false);
        if (expand.ExitCode != 0 || !File.Exists(xml)) throw new InvalidOperationException(Txt.BuilderMediaNoCatalog);
        return ParseCatalog(await File.ReadAllTextAsync(xml, ct).ConfigureAwait(false));
    }

    static async Task<byte[]> GetLimitedAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await Downloader.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxCatalogBytes) throw new InvalidOperationException(Txt.BuilderMediaTooBig);
        await using var s = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var m = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = await s.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            m.Write(buffer, 0, n);
            if (m.Length > MaxCatalogBytes) throw new InvalidOperationException(Txt.BuilderMediaTooBig);
        }
        return m.ToArray();
    }

    /// <summary>
    /// The whole way from a catalog to a base folder: read the catalog, pick the Pro ESD for the language, download it next to the new base
    /// (kos-media), check its SHA-256, and let the engine's esd-to-base.ps1 make the folder. The ESD is kept (a second base needs no download).
    /// </summary>
    public static async Task<(BaseIsoResult Result, EsdFile? Esd)> PrepareBaseAsync(Engine engine, MediaRelease release, string language, string destination,
        IScriptRunner runner, IProgress<string> status, IProgress<DownloadProgress> progress, CancellationToken ct = default)
    {
        if (BaseIso.DestinationProblem(destination) is { } problem) return (new(null, null, 0, problem), null);
        if (!Languages.Contains(language)) return (new(null, null, 0, Txt.BuilderMediaNotFound), null);
        var media = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!, "kos-media");
        status.Report(Txt.BuilderMediaReading);
        var esd = (await ReadCatalogAsync(release, media, ct).ConfigureAwait(false)).FirstOrDefault(e => e.Language == language);
        if (esd is null) return (new(null, null, 0, Txt.BuilderMediaNotFound), null);
        status.Report(Txt.BuilderMediaFound(esd.FileName, esd.Build, esd.Size));
        var file = await DownloadAsync(esd, media, progress, ct).ConfigureAwait(false);
        status.Report(Txt.BuilderMediaConverting);
        return (await BaseIso.FromEsdAsync(engine, file, destination, runner, ct).ConfigureAwait(false), esd);
    }

    /// <summary>Downloads an ESD into <paramref name="folder"/> under the catalog's own name and keeps it only when its SHA-256 is the catalog's.</summary>
    public static async Task<string> DownloadAsync(EsdFile esd, string folder, IProgress<DownloadProgress> progress, CancellationToken ct = default)
    {
        if (!MicrosoftHost(esd.Url)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(esd.Url.Host));
        var (path, _) = await Downloader.DownloadUnverifiedAsync(esd.Url.AbsoluteUri, esd.FileName, folder, progress, ct, fixedName: true).ConfigureAwait(false);
        string hash;
        await using (var s = File.OpenRead(path)) hash = Convert.ToHexString(await SHA256.HashDataAsync(s, ct).ConfigureAwait(false)).ToLowerInvariant();
        if (hash != esd.Sha256)
        {
            File.Delete(path);
            throw new InvalidOperationException(Txt.BuilderMediaHashMismatch(esd.FileName));
        }
        return path;
    }
}
