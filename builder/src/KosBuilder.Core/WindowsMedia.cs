using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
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
    /// <summary>The 25H2 catalog Microsoft publishes on its Download Center (products.xml over HTTPS; frozen, so its SHA-256 is pinned here).</summary>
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
/// Everything is written to and read from the admin-only media folder (<see cref="BuilderFolders"/>).
/// </summary>
public static class WindowsMedia
{
    public static readonly IReadOnlyList<string> Languages = ["en-us", "pt-br"];

    /// <summary>Microsoft's Download Center file "products_25H2" (details page id=108396).</summary>
    internal const string Catalog25H2 = "https://download.microsoft.com/download/eb1cc454-1c9a-4c94-adf8-b30c7f3d03d1/products.xml";
    /// <summary>
    /// The SHA-256 of that file as Microsoft published it (read 2026-11-30). It is plain XML, signed by nothing; the catalog is frozen, so a
    /// different file is refused (an HTTPS answer from elsewhere, or a change by Microsoft, which then needs a new pin here).
    /// </summary>
    internal static string Catalog25H2Sha256 { get; set; } = "9a4da97c5b856fbf84850e8a347c16ef22184dfa58aa54e965b2db4143754da3"; // 1,645,708 bytes
    /// <summary>The Windows Update query the Media Creation Tool makes for its catalog (answers with the products.cab link and its SHA-256).</summary>
    internal const string UpdateService = "https://fe3.delivery.mp.microsoft.com/UpdateMetadataService/updates/search/v1/bydeviceinfo";
    internal const string CatalogQuery = """{"Products":"PN=Windows.Products.Cab.amd64&V=26200.0.0.0","DeviceAttributes":"MediaBranch=br_release;App=Setup360;OfflineAttributesOnly=0;AppVer=10.0;CurrentBranch=br_release;OSArchitecture=AMD64;InstallationType=Client;DUInternal=0;FlightRing=Retail;OSSKUId=48;IsoCountryShortCode=US;OSVersion=10.0.26100.1;EditionId=Professional;DUScan=1"}""";
    const long MaxCatalogBytes = 32 * 1024 * 1024;

    /// <summary>Who signed a file (valid Authenticode); tests replace it.</summary>
    internal static Func<string, string?> SignerOf { get; set; } = Installer.Signer;

    /// <summary>A Microsoft download host: every link, and every answer's final address after redirects, must be one.</summary>
    internal static bool MicrosoftHost(Uri u) => u.Scheme is "http" or "https" && (u.Host.EndsWith(".delivery.mp.microsoft.com", StringComparison.OrdinalIgnoreCase)
        || u.Host.Equals("download.microsoft.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>XML from the network: no DTD (no entity expansion), nothing resolved.</summary>
    static XDocument ParseXml(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }

    /// <summary>
    /// The Pro x64 ESDs in en-US and pt-BR from a products.xml (both of Microsoft's layouts: //File). An entry without a 64-digit SHA-256,
    /// or with a link off Microsoft's download hosts, is left out: the plain-http link is trusted only through that hash.
    /// </summary>
    internal static IReadOnlyList<EsdFile> ParseCatalog(string xml)
    {
        var doc = ParseXml(xml);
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
        try
        {
            using var doc = JsonDocument.Parse(json);
            // Windows Update answers with a list of updates (seen 2026-12-01: [{ "UpdateIds": [...], "FileLocations": [...] }]); one object is read the same way.
            var updates = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
            foreach (var f in updates.Where(u => u.ValueKind == JsonValueKind.Object && u.TryGetProperty("FileLocations", out var l) && l.ValueKind == JsonValueKind.Array)
                         .SelectMany(u => u.GetProperty("FileLocations").EnumerateArray()))
            {
                if (f.ValueKind != JsonValueKind.Object || f.GetProperty("FileName").GetString() is not { } name || !name.Equals("products.cab", StringComparison.OrdinalIgnoreCase)) continue;
                if (f.GetProperty("Url").GetString() is not { } link || f.GetProperty("Digest").GetString() is not { } digest) throw new InvalidOperationException(Txt.BuilderMediaNoCatalog);
                var url = new Uri(link);
                if (!MicrosoftHost(url)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(url.Host));
                if (Convert.FromBase64String(digest).Length != 32) throw new InvalidOperationException(Txt.BuilderMediaNoHash);
                return (url, digest);
            }
        }
        catch (Exception e) when (e is KeyNotFoundException or JsonException or FormatException or UriFormatException or InvalidCastException)
        {
            throw new InvalidOperationException(Txt.BuilderMediaNoCatalog, e);
        }
        throw new InvalidOperationException(Txt.BuilderMediaNoCatalog);
    }

    /// <summary>
    /// Reads a catalog into the media folder: the 25H2 products.xml over HTTPS (its pinned SHA-256 checked), or the current products.cab (its
    /// SHA-256 from Windows Update and Microsoft's signature checked, then expanded with expand.exe). Nothing is used from anywhere else.
    /// </summary>
    public static async Task<IReadOnlyList<EsdFile>> ReadCatalogAsync(MediaRelease release, CancellationToken ct = default)
    {
        var media = BuilderFolders.Media;
        if (release == MediaRelease.Release25H2)
        {
            var bytes = await GetLimitedAsync(new HttpRequestMessage(HttpMethod.Get, Catalog25H2), ct).ConfigureAwait(false);
            if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != Catalog25H2Sha256) throw new InvalidOperationException(Txt.BuilderMedia25H2Changed);
            return ParseCatalog(Encoding.UTF8.GetString(bytes));
        }

        var query = new HttpRequestMessage(HttpMethod.Post, UpdateService) { Content = new StringContent(CatalogQuery, Encoding.UTF8, "application/json") };
        var (cabUrl, digest) = ParseCatalogLocation(Encoding.UTF8.GetString(await GetLimitedAsync(query, ct).ConfigureAwait(false)));
        var cabBytes = await GetLimitedAsync(new HttpRequestMessage(HttpMethod.Get, cabUrl), ct).ConfigureAwait(false);
        if (Convert.ToBase64String(SHA256.HashData(cabBytes)) != digest) throw new InvalidOperationException(Txt.BuilderMediaHashMismatch("products.cab"));
        var cab = Path.Combine(media, "products.cab");
        await File.WriteAllBytesAsync(cab, cabBytes, ct).ConfigureAwait(false);
        if (SignerOf(cab) is not "Microsoft Corporation") throw new InvalidOperationException(Txt.BuilderMediaNotSigned("products.cab"));
        var xml = Path.Combine(media, "products.xml");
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
        // After any redirect the answer must still come from Microsoft.
        if (response.RequestMessage?.RequestUri is not { } final || !MicrosoftHost(final)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(response.RequestMessage?.RequestUri?.Host ?? "?"));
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
    /// The whole way from a catalog to a base folder: read the catalog, pick the Pro ESD for the language, download it into the media folder,
    /// check its size and SHA-256, and let the engine's esd-to-base.ps1 make the folder (it checks the SHA-256 again right before DISM).
    /// </summary>
    public static async Task<(BaseIsoResult Result, EsdFile? Esd)> PrepareBaseAsync(Engine engine, MediaRelease release, string language, string destination,
        IScriptRunner runner, IProgress<string> status, IProgress<DownloadProgress> progress, CancellationToken ct = default)
    {
        if (BaseIso.DestinationProblem(destination) is { } problem) return (new(null, null, 0, problem), null);
        if (!Languages.Contains(language)) return (new(null, null, 0, Txt.BuilderMediaNotFound), null);
        status.Report(Txt.BuilderMediaReading);
        var esd = (await ReadCatalogAsync(release, ct).ConfigureAwait(false)).FirstOrDefault(e => e.Language == language);
        if (esd is null) return (new(null, null, 0, Txt.BuilderMediaNotFound), null);
        status.Report(Txt.BuilderMediaFound(esd.FileName, esd.Build, esd.Size));
        var file = await DownloadAsync(esd, progress, ct).ConfigureAwait(false);
        status.Report(Txt.BuilderMediaConverting);
        return (await BaseIso.FromEsdAsync(engine, file, esd.Sha256, destination, runner, ct).ConfigureAwait(false), esd);
    }

    /// <summary>
    /// Downloads an ESD into the media folder under the catalog's own name: never more than the catalog's size, and kept only when the size
    /// and SHA-256 are the catalog's (otherwise deleted).
    /// </summary>
    public static async Task<string> DownloadAsync(EsdFile esd, IProgress<DownloadProgress> progress, CancellationToken ct = default)
    {
        if (!MicrosoftHost(esd.Url)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(esd.Url.Host));
        var media = BuilderFolders.Media;
        var path = Path.Combine(media, Path.GetFileName(esd.FileName));
        var part = path + ".part";
        File.Delete(part);
        try
        {
            using (var response = await Downloader.Http.GetAsync(esd.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                if (response.RequestMessage?.RequestUri is not { } final || !MicrosoftHost(final)) throw new InvalidOperationException(Txt.BuilderMediaBadHost(response.RequestMessage?.RequestUri?.Host ?? "?"));
                await using var s = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var f = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
                var buffer = new byte[1 << 20];
                long received = 0, lastReport = 0;
                int n;
                while ((n = await s.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    received += n;
                    // A server that sends more than the catalog says is cut off before it fills the disk.
                    if (received > esd.Size) throw new InvalidOperationException(Txt.BuilderMediaWrongSize(esd.FileName));
                    await f.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    if (received - lastReport >= 64 << 20 || received == esd.Size) { progress.Report(new DownloadProgress(received, esd.Size, 0)); lastReport = received; }
                }
                if (received != esd.Size) throw new InvalidOperationException(Txt.BuilderMediaWrongSize(esd.FileName));
            }
            string hash;
            await using (var r = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true))
                hash = Convert.ToHexString(await SHA256.HashDataAsync(r, ct).ConfigureAwait(false)).ToLowerInvariant();
            if (hash != esd.Sha256) throw new InvalidOperationException(Txt.BuilderMediaHashMismatch(esd.FileName));
            File.Move(part, path, overwrite: true);
            return path;
        }
        finally
        {
            try { File.Delete(part); }
            catch (IOException) { /* nothing more to do: the next download starts by deleting it */ }
        }
    }
}
