using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Setup;

/// <summary>
/// One thing the Toolbox may download and run or install (manifests/downloads.json, embedded). It is available only with an https link that does not
/// move, the SHA-256 of the file and the Authenticode publisher expected on it; <see cref="Problem"/> says what is missing.
/// </summary>
public sealed record DownloadEntry(string Id, string Name, string? Url, string? Version, string? Sha256, long? Size, string? Publisher, string? License, string? Note)
{
    /// <summary>A program the Tools page offers (its folder under the KOS tools folder, the official page, and the program in the zip that must carry <see cref="Publisher"/>'s signature); null for the others.</summary>
    public ToolSpec? Tool { get; init; }

    static readonly string[] Moving = ["/main/", "/master/", "refs/heads/", "/latest", "/nightly", "latest?", "/current/"];

    /// <summary>Null when the entry can be downloaded; otherwise why the download is not offered.</summary>
    public string? Problem =>
        // a Tools page program its developer doesn't sign says so ("unsigned": the pinned SHA-256 is then the check); everything else needs a publisher
        Url is not { Length: > 0 } || Sha256 is not { Length: > 0 } || (Publisher is not { Length: > 0 } && Tool is not { Unsigned: true, Install: null }) ? Txt.DownloadNotPinned(Name)
        : !Uri.TryCreate(Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ? Txt.DownloadNotHttps(Name)
        : Moving.Any(m => Url.Contains(m, StringComparison.OrdinalIgnoreCase)) ? Txt.DownloadMovingLink(Name)
        : Sha256.Length != 64 || !Sha256.All(Uri.IsHexDigit) ? Txt.DownloadBadHash(Name)
        : null;
}

/// <summary>
/// The Tools page part of an entry: the folder under the KOS tools folder it is unpacked into, its official page, and the program inside the zip
/// (a path relative to that folder) that must be signed by the entry's publisher; Exe is null for an entry that only links to its page.
/// </summary>
public sealed record ToolSpec(string Folder, string Page, string? Exe)
{
    /// <summary>The programs that each get a Start menu shortcut; null = only <see cref="Exe"/>, named as the entry.</summary>
    public ToolProgramSpec[]? Programs { get; init; }
    /// <summary>The developer signs nothing: no publisher to check (never for an installer).</summary>
    public bool Unsigned { get; init; }
    /// <summary>Set for a vendor installer: its silent switches. <see cref="Exe"/> and the program paths then start with %ProgramFiles% or %ProgramFiles(x86)%.</summary>
    public string[]? Install { get; init; }
}

public sealed record ToolProgramSpec(string Name, string Path);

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
            ToolSpec? tool = null;
            if (e.TryGetProperty("tool", out var t) && t.ValueKind == JsonValueKind.Object)
                tool = new ToolSpec(Text(t, "folder") ?? throw new InvalidDataException($"{id}: a tool entry needs its folder."),
                    Text(t, "page") ?? throw new InvalidDataException($"{id}: a tool entry needs its official page."), Text(t, "exe"))
                {
                    Unsigned = t.TryGetProperty("unsigned", out var u) && u.ValueKind == JsonValueKind.True,
                    Programs = t.TryGetProperty("programs", out var ps) ? ps.EnumerateArray().Select(p => new ToolProgramSpec(Text(p, "name") ?? "", Text(p, "path") ?? "")).ToArray() : null,
                    Install = t.TryGetProperty("install", out var args) ? args.EnumerateArray().Select(a => a.GetString()!).ToArray() : null,
                };
            list.Add(new DownloadEntry(id, Text(e, "name") ?? id, Text(e, "url"), Text(e, "version"), Text(e, "sha256"),
                e.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : null, Text(e, "publisher"), Text(e, "license"), Text(e, "note")) { Tool = tool });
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
