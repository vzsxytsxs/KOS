using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Audio;

/// <summary>One model in the AutoEq project's list: its name, its folder under <c>results/</c> and who measured it.</summary>
public sealed record HeadphoneModel(string Name, string Path, string Source)
{
    public override string ToString() => $"{Name} · {Source}";
}

/// <summary>
/// Equalizer › Find my headphones: a ready-made correction for a headphone model, from the AutoEq project's published results
/// (decision 0057; docs/network.md). Only on the user's clicks: the list of models once, then the chosen model's file, each from
/// one fixed host over HTTPS, nothing about the PC or the user sent, no redirect followed, a size limit, text only. The search
/// runs on the PC. The file goes through the same importer and limits as a file the user imports (<see cref="EqImport.Accept"/>).
/// </summary>
public static partial class HeadphoneCorrections
{
    public const string Host = "raw.githubusercontent.com";
    /// <summary>The project at one commit (the last on its default branch, 2025-07-20), not the branch: what is fetched cannot change
    /// under the Toolbox. A newer commit comes with a Toolbox update.</summary>
    public const string Commit = "7ae0f56d53074872b028649617a22bbb4232feb7";
    const string Results = "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/" + Commit + "/results/";
    /// <summary>One recommended result per model (about 0.5 MB).</summary>
    public static readonly Uri ListUrl = new(Results + "README.md");
    public const int MaxListBytes = 4 << 20, MaxFileBytes = 64 << 10, MaxResults = 50;
    /// <summary>The list at <see cref="Commit"/>, byte for byte (485,942 bytes): anything else is refused, whoever answers.</summary>
    public const string ListSha256 = "3efd4a0876bc9422eea633970ca08cfd3eb222c5f7d85ca1706826b593455ffd";
    /// <summary>
    /// A model's file can't be pinned one by one (6032 of them), so a downloaded correction may not make anything louder: its curve,
    /// preamp included, peaks at most this many dB (the project's own files are at or below 0 dB). A file the user imports keeps the
    /// equalizer's own limit.
    /// </summary>
    public const double MaxPeak = 0.5;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // "- [Sennheiser HD 600](./oratory1990/over-ear/Sennheiser%20HD%20600) by oratory1990" (crinacle and Rtings end with "on <rig>").
    [GeneratedRegex(@"^\s*-\s*\[(?<name>[^\]\r\n]{1,120})\]\(\./(?<path>[^()\s]+(?:\([^()\s]*\)[^()\s]*)*)\)")]
    private static partial Regex Line();

    /// <summary>The models of the list: each line that names a model and a folder three levels deep; anything else is skipped.</summary>
    public static List<HeadphoneModel> ParseList(string text)
    {
        var models = new List<HeadphoneModel>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var m = Line().Match(raw);
            if (!m.Success) continue;
            var name = Clean(new string(m.Groups["name"].Value.Where(c => !char.IsControl(c)).ToArray()));
            var segments = m.Groups["path"].Value.Split('/');
            if (name.Length == 0 || segments.Length != 3) continue;
            var parts = new string[3];
            var ok = true;
            for (var i = 0; i < 3 && ok; i++)
            {
                parts[i] = Clean(Uri.UnescapeDataString(segments[i]));
                ok = SafeSegment(parts[i]);
            }
            if (!ok || !seen.Add(string.Join('/', parts))) continue;
            models.Add(new HeadphoneModel(name, string.Join('/', parts), parts[0]));
        }
        return models;
    }

    /// <summary>A folder name that stays one folder: no separator, no "." or "..", no control character.</summary>
    static bool SafeSegment(string s) =>
        s.Length is > 0 and <= 120 && s != "." && s != ".." && s.IndexOfAny(['/', '\\', '?', '#', ':', '%']) < 0 && !s.Any(char.IsControl);

    /// <summary>Without zero-width and other format characters, trimmed (one name in the list ends in a zero-width space).</summary>
    static string Clean(string s) => new string(s.Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray()).Trim();

    /// <summary>The models whose name has every word of the query, best first (the name starting with it, then shorter names).</summary>
    public static List<HeadphoneModel> Search(IReadOnlyList<HeadphoneModel> models, string query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        return models.Where(m => words.All(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(m => m.Name.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(m => m.Name.Length).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxResults).ToList();
    }

    /// <summary>The model's file: its folder, then the folder's last name + " ParametricEQ.txt", each part escaped.</summary>
    public static Uri FileUrl(HeadphoneModel model)
    {
        var parts = model.Path.Split('/');
        if (parts.Length != 3 || !parts.All(SafeSegment)) throw new ArgumentException("Not a model folder.", nameof(model));
        return new Uri(Results + string.Join('/', parts.Select(Uri.EscapeDataString)) + "/" + Uri.EscapeDataString(parts[2] + " ParametricEQ.txt"));
    }

    /// <summary>
    /// Reads one answer of the fixed host: https only, that host only, no redirect followed, status 200, a text type, at most
    /// <paramref name="max"/> bytes (read stops past it). A refusal throws <see cref="HeadphoneFetchException"/> with the reason.
    /// </summary>
    public static async Task<byte[]> FetchAsync(HttpMessageHandler handler, Uri url, int max, CancellationToken cancel, TimeSpan? timeout = null)
    {
        if (url.Scheme != Uri.UriSchemeHttps || !string.Equals(url.Host, Host, StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort)
            throw new HeadphoneFetchException(Txt.EqFindWrongHost(url.Host));
        // one limit for the whole answer, body included (HttpClient's own timeout stops at the headers)
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout ?? Timeout);
        try { return await ReadAsync(handler, url, max, limit.Token); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !cancel.IsCancellationRequested)
        {
            throw new HeadphoneFetchException(Txt.EqFindNoAnswer(Host, ex is OperationCanceledException ? Txt.EqFindTimedOut((int)(timeout ?? Timeout).TotalSeconds) : ex.Message));
        }
    }

    static async Task<byte[]> ReadAsync(HttpMessageHandler handler, Uri url, int max, CancellationToken cancel)
    {
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("KOS-Toolbox");
        using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var where = response.Headers.Location is { IsAbsoluteUri: true } to ? to.Host : response.Headers.Location?.OriginalString ?? "?";
                throw new HeadphoneFetchException(Txt.EqFindRedirect(where.Length > 200 ? where[..200] + "…" : where)); // the server's text, kept short
            }
            if (response.StatusCode == HttpStatusCode.NotFound) throw new HeadphoneFetchException(Txt.EqFindGone);
            if (response.StatusCode != HttpStatusCode.OK) throw new HeadphoneFetchException(Txt.EqFindStatus((int)response.StatusCode));
            var type = response.Content.Headers.ContentType?.MediaType;
            if (type is null || !type.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) throw new HeadphoneFetchException(Txt.EqFindNotText(type ?? "?"));
            if (response.Content.Headers.ContentLength is { } length && length > max) throw new HeadphoneFetchException(Txt.EqFindTooBig(max / 1024));
            await using var stream = await response.Content.ReadAsStreamAsync(cancel);
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancel)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > max) throw new HeadphoneFetchException(Txt.EqFindTooBig(max / 1024)); // never read past the limit
            }
            return buffer.ToArray();
        }
    }

    /// <summary>The handler the Toolbox uses: redirects are answers to refuse, not to follow.</summary>
    public static HttpMessageHandler NewHandler() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) };

    /// <summary>The list, read from its bytes (strict UTF-8; a list with no model is refused).</summary>
    public static List<HeadphoneModel> ReadList(byte[] bytes, string sha256 = ListSha256)
    {
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), sha256, StringComparison.OrdinalIgnoreCase)) throw new HeadphoneFetchException(Txt.EqFindListChanged);
        if (bytes.Contains((byte)0)) throw new HeadphoneFetchException(Txt.EqImportNotText);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw new HeadphoneFetchException(Txt.EqImportNotText); }
        var models = ParseList(text);
        if (models.Count == 0) throw new HeadphoneFetchException(Txt.EqFindListEmpty);
        return models;
    }

    /// <summary>Null when a downloaded correction may be added; otherwise why not (it would make something louder: <see cref="MaxPeak"/>).</summary>
    public static string? TooLoud(EqProfile profile)
    {
        // nothing where the check doesn't look: a band outside the audible range (a shelf or a resonance below 20 Hz) or one that arrives switched off
        if (profile.Bands.Any(b => !b.Enabled || b.Frequency is < 20 or > 20000)) return Txt.EqFindOddBand;
        // the device may run at any of these rates; and a shelf at 20 Hz still rises below it, where Peak doesn't look
        var peak = Rates.Max(rate => Math.Max(EqSettingsFile.Peak(profile, rate), Infrasonic.Max(f => Equalizer.Response(profile, f, rate))));
        return peak > MaxPeak ? Txt.EqFindTooLoud($"{peak:0.#}") : null;
    }

    static readonly int[] Rates = [44100, 48000, 96000, 192000];
    static readonly double[] Infrasonic = [1, 2, 5, 10, 15];
}

/// <summary>Why Find my headphones refused an answer (the message is the user's text).</summary>
public sealed class HeadphoneFetchException(string message) : Exception(message);
