using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Setup;

/// <summary>
/// One thing the Toolbox may download and run or install (manifests/downloads.json, embedded). It is available only with an https link that does not
/// move, the SHA-256 of the file and the Authenticode publisher expected on it; <see cref="Problem"/> says what is missing.
/// </summary>
public sealed record DownloadEntry(string Id, string Name, string? Url, string? Version, string? Sha256, long? Size, string? Publisher, string? License, string? Note)
{
    static readonly string[] Moving = ["/main/", "/master/", "refs/heads/", "/latest", "/nightly", "latest?", "/current/"];

    /// <summary>Null when the entry can be downloaded; otherwise why the download is not offered.</summary>
    public string? Problem =>
        Url is not { Length: > 0 } || Sha256 is not { Length: > 0 } || Publisher is not { Length: > 0 } ? Txt.DownloadNotPinned(Name)
        : !Uri.TryCreate(Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ? Txt.DownloadNotHttps(Name)
        : Moving.Any(m => Url.Contains(m, StringComparison.OrdinalIgnoreCase)) ? Txt.DownloadMovingLink(Name)
        : Sha256.Length != 64 || !Sha256.All(Uri.IsHexDigit) ? Txt.DownloadBadHash(Name)
        : null;
}

/// <summary>Raised when something that must be pinned is not (or its file does not match its pin): nothing is downloaded or run.</summary>
public sealed class DownloadUnavailableException(string message) : InvalidOperationException(message);

/// <summary>The download manifest: the only source of links, hashes and publishers for what the Toolbox downloads and runs.</summary>
public static class DownloadManifest
{
    /// <summary>Test seam: where the manifest's bytes come from. Nothing in the product replaces it.</summary>
    internal static Func<byte[]> Source { get; set; } = () =>
    {
        using var stream = typeof(DownloadManifest).Assembly.GetManifestResourceStream("downloads.json")
            ?? throw new InvalidOperationException("The download manifest is not embedded in this build.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    };

    static IReadOnlyList<DownloadEntry>? _entries;

    public static IReadOnlyList<DownloadEntry> Entries => _entries ??= Parse(Source());

    /// <summary>Tests only: reads the manifest again from <see cref="Source"/>.</summary>
    internal static void Reset() => _entries = null;

    /// <summary>Parses by hand (no reflection: Core is also used by the Native AOT engine). A malformed manifest throws: nothing is offered from it.</summary>
    internal static IReadOnlyList<DownloadEntry> Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var list = new List<DownloadEntry>();
        foreach (var e in doc.RootElement.GetProperty("entries").EnumerateArray())
        {
            var id = Text(e, "id") ?? throw new InvalidDataException("A download manifest entry has no id.");
            if (list.Any(x => x.Id == id)) throw new InvalidDataException($"The download manifest lists {id} twice.");
            list.Add(new DownloadEntry(id, Text(e, "name") ?? id, Text(e, "url"), Text(e, "version"), Text(e, "sha256"),
                e.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : null, Text(e, "publisher"), Text(e, "license"), Text(e, "note")));
        }
        return list;
    }

    public static DownloadEntry? Find(string id) => Entries.FirstOrDefault(e => e.Id == id);

    /// <summary>Why <paramref name="id"/> cannot be downloaded (not in the manifest, or not pinned), or null when it can.</summary>
    public static string? Unavailable(string id) => Find(id) is { } e ? e.Problem : Txt.DownloadNotInManifest(id);

    /// <summary>The pinned entry, or <see cref="DownloadUnavailableException"/> with the reason.</summary>
    public static DownloadEntry Require(string id) =>
        Unavailable(id) is { } reason ? throw new DownloadUnavailableException(reason) : Find(id)!;
}
