using System.Net;
using System.Text.Json;
using KosToolbox.Core.Persistence;

namespace KosGovernor.Core;

/// <summary>
/// Covers for games whose launcher keeps none, from the Steam store (opt-in: the toolbox's Games page, off by default; docs/network.md).
/// A Steam game is asked by its app id; any other game by its name, taken only when the store has a game of exactly that name. The
/// image is checked (a JPEG or a PNG by its first bytes, at most 4 MB) and kept in KOS Engine's own folder; nothing is decoded here.
/// No retry flood: one request at a time with a gap, at most <see cref="MaxGames"/> games per round, a game the store doesn't have is
/// asked again only after <see cref="Retry"/>, and a network failure ends the round and waits <see cref="Backoff"/>.
/// </summary>
public sealed class CoverDownload
{
    public const string Cdn = "shared.cloudflare.steamstatic.com", Store = "store.steampowered.com";
    internal const int MaxGames = 40, MaxJson = 512 * 1024;
    internal static readonly TimeSpan Retry = TimeSpan.FromDays(7), Backoff = TimeSpan.FromHours(1), Timeout = TimeSpan.FromSeconds(20);

    /// <summary>KOS Engine's own (administrators') folder: %ProgramData%\TheKOS\Governor\Covers.</summary>
    public static string Folder => Path.Combine(ConfigStore.Directory, "Covers");

    readonly Func<HttpMessageHandler> _handler;
    readonly string _folder;
    readonly TimeSpan _gap;
    readonly Func<DateTime> _now;
    int _running;
    DateTime _pausedUntil;
    bool _first;

    /// <summary>KOS Engine's: the real folder, the real network.</summary>
    public CoverDownload() : this(null) { }

    /// <summary>Tests only (internal): another folder gets only the link check (<see cref="FolderProblem"/>), a fake handler, no gap, a clock.</summary>
    internal CoverDownload(string? folder, Func<HttpMessageHandler>? handler = null, TimeSpan? gap = null, Func<DateTime>? now = null)
    {
        _folder = folder ?? Folder;
        _handler = handler ?? (() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15) });
        _gap = gap ?? TimeSpan.FromSeconds(1.5);
        _now = now ?? (() => DateTime.UtcNow);
    }

    // ---------- the scan's side: no network ----------

    /// <summary>The cover downloaded before for <paramref name="gameId"/>, or null.</summary>
    internal static string? Cached(string folder, string gameId)
    {
        var key = GameCovers.Key(gameId);
        return GameLibrary.CoverFile(Path.Combine(folder, key + ".jpg"), folder) ?? GameLibrary.CoverFile(Path.Combine(folder, key + ".png"), folder);
    }

    /// <summary>Games still without a cover (no launcher's, no user's) show the one downloaded before (null folder: the option is off).</summary>
    internal static void Apply(GameLibraryFile file, string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        if (FolderProblem(folder) is { } problem) { Log.Warn($"Covers: the downloaded ones aren't used ({problem})."); return; }
        foreach (var g in file.Games)
            if (g.Cover is null && Cached(folder, g.Id) is { } cover) g.Cover = cover;
    }

    // ---------- a round ----------

    enum Answer { Ok, None, Failed }

    /// <summary>
    /// Asks the store for the games without a cover (one round at a time; none while paused after a failure). Returns how many covers it
    /// saved (the caller reads the library again then).
    /// </summary>
    public async Task<int> RunAsync(IReadOnlyList<LibraryGame> games, CancellationToken cancel = default)
    {
        if (_now() < _pausedUntil || Interlocked.Exchange(ref _running, 1) == 1) return 0;
        try
        {
            // the folder is checked before it is read (Cached, Missed), and made only when a game needs a cover
            if (Directory.Exists(_folder) && FolderProblem(_folder) is { } bad) { Log.Warn($"Covers: not downloaded ({bad})."); return 0; }
            var todo = games.Where(g => g.Cover is null && Cached(_folder, g.Id) is null && !Missed(g.Id)).Take(MaxGames).ToList();
            if (todo.Count == 0) return 0;
            if (Prepare() is { } problem) { Log.Warn($"Covers: not downloaded ({problem})."); return 0; }
            using var http = new HttpClient(_handler(), disposeHandler: true) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            _first = true;
            var saved = 0;
            foreach (var g in todo)
            {
                var (answer, image) = await CoverFor(http, g, cancel);
                if (answer == Answer.Failed) { _pausedUntil = _now() + Backoff; Log.Warn($"Covers: the Steam store didn't answer; trying again in {Backoff.TotalMinutes:0} minutes at the earliest."); break; }
                // a file that can't be written ends the round and pauses too: the next read wouldn't find it and would ask again at once
                if (!(answer == Answer.None || image is null ? Mark(g.Id) : Save(g.Id, image)))
                { _pausedUntil = _now() + Backoff; Log.Warn($"Covers: the folder can't be written; trying again in {Backoff.TotalMinutes:0} minutes at the earliest."); break; }
                if (answer == Answer.Ok && image is not null) saved++;
            }
            if (saved > 0) Log.Info($"Covers: {saved} downloaded from the Steam store.");
            return saved;
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    async Task<(Answer, byte[]?)> CoverFor(HttpClient http, LibraryGame g, CancellationToken cancel)
    {
        int appId;
        if (g.Id.StartsWith("steam:", StringComparison.Ordinal)) { if (!int.TryParse(g.Id[6..], System.Globalization.NumberStyles.None, null, out appId) || appId <= 0) return (Answer.None, null); }
        else
        {
            var (a, json) = await Get(http, new Uri($"https://{Store}/api/storesearch/?term={Uri.EscapeDataString(g.Name)}&l=english&cc=US"), MaxJson, image: false, cancel);
            if (a != Answer.Ok) return (a, null);
            if (Match(json!, g.Name) is not { } found) return (Answer.None, null);
            appId = found;
        }
        var (portrait, bytes) = await Get(http, new Uri($"https://{Cdn}/store_item_assets/steam/apps/{appId}/library_600x900.jpg"), GameLibrary.MaxCoverBytes, image: true, cancel);
        if (portrait != Answer.None) return (portrait, bytes);
        // newer games keep their pictures under a hashed folder: the store's details name the wide one
        var (d, details) = await Get(http, new Uri($"https://{Store}/api/appdetails?appids={appId}&filters=basic"), MaxJson, image: false, cancel);
        if (d != Answer.Ok) return (d, null);
        if (HeaderImage(details!, appId) is not { } header) return (Answer.None, null);
        return await Get(http, header, GameLibrary.MaxCoverBytes, image: true, cancel);
    }

    /// <summary>The store's app whose name is exactly <paramref name="name"/> (ignoring case, ™ ® © and extra spaces), from a storesearch answer.</summary>
    internal static int? Match(byte[] json, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return null;
            var want = Plain(name);
            foreach (var i in items.EnumerateArray())
                if (i.ValueKind == JsonValueKind.Object && i.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && Plain(n.GetString()!) == want
                    && i.TryGetProperty("id", out var id) && id.TryGetInt32(out var app) && app > 0) return app;
            return null;
        }
        catch (JsonException) { return null; }
    }

    static string Plain(string s) =>
        string.Join(' ', s.Replace("™", "").Replace("®", "").Replace("©", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>The header picture an appdetails answer names: https on a steamstatic.com host only (anything else is not asked).</summary>
    internal static Uri? HeaderImage(byte[] json, int appId)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (!doc.RootElement.TryGetProperty(appId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var app) || app.ValueKind != JsonValueKind.Object
                || !app.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("header_image", out var h) || h.ValueKind != JsonValueKind.String
                || !Uri.TryCreate(h.GetString(), UriKind.Absolute, out var url)) return null;
            return Allowed(url) && url.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) ? url : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>https, the default port, the store or a steamstatic.com host.</summary>
    internal static bool Allowed(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && string.IsNullOrEmpty(url.UserInfo)
        && (url.Host.Equals(Store, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>One request: no redirect followed, 200 only, at most <paramref name="max"/> bytes (reading stops past it), <see cref="Timeout"/>
    /// for the whole answer. A 404, a redirect, a wrong type or size, or an image that isn't a JPEG or a PNG = None; no answer, 429 or 5xx = Failed.</summary>
    async Task<(Answer, byte[]?)> Get(HttpClient http, Uri url, int max, bool image, CancellationToken cancel)
    {
        if (!Allowed(url)) return (Answer.None, null);
        if (!_first) await Task.Delay(_gap, cancel);
        _first = false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("KOS");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var status = (int)response.StatusCode;
            if (status == 429 || status >= 500) return (Answer.Failed, null);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > max) return (Answer.None, null);
            await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, limit.Token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > max) return (Answer.None, null);
            }
            var bytes = buffer.ToArray();
            return !image || Picture(bytes) is not null ? (Answer.Ok, bytes) : (Answer.None, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !cancel.IsCancellationRequested) { return (Answer.Failed, null); }
    }

    /// <summary>".jpg" or ".png" by the first bytes; null for anything else.</summary>
    internal static string? Picture(byte[] b) =>
        b.Length > 8 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? ".jpg"
        : b.Length > 8 && b.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? ".png" : null;

    // ---------- the folder ----------

    /// <summary>
    /// Why the folder can't be trusted (null = it can): the real one must be KOS Engine's (Governor not a link and administrators', Covers not a
    /// link and owned by SYSTEM, Administrators or TrustedInstaller), checked before every read and write: whoever owned it could swap it for a
    /// link between two writes of the elevated engine.
    /// </summary>
    internal static string? FolderProblem(string folder) => folder == Folder
        ? ConfigStore.FolderProblem() ?? AdminFolder.Problem(ConfigStore.Directory, folder)
        : AdminFolder.IsLink(folder) ? "the folder is a link" : null; // shortcut: a test's temp folder can't be the administrators'; only the link is checked there

    /// <summary>The folder ready to write: the real one made protected (<see cref="AdminFolder.Prepare"/>, a foreign owner refused); null, else why not.</summary>
    string? Prepare()
    {
        try
        {
            if (_folder == Folder) { ConfigStore.PrepareDirectory(); AdminFolder.Prepare(ConfigStore.Directory, _folder); }
            else Directory.CreateDirectory(_folder);
            return FolderProblem(_folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return ex.Message; }
    }

    bool Missed(string gameId)
    {
        var mark = new FileInfo(Path.Combine(_folder, GameCovers.Key(gameId) + ".miss"));
        return mark.Exists && _now() - mark.LastWriteTimeUtc < Retry;
    }

    bool Mark(string gameId) => Write(Path.Combine(_folder, GameCovers.Key(gameId) + ".miss"), []);

    /// <summary>Writes the game's cover; whether it was written.</summary>
    bool Save(string gameId, byte[] image)
    {
        var key = GameCovers.Key(gameId);
        if (!Write(Path.Combine(_folder, key + Picture(image)), image)) return false;
        try
        {
            File.Delete(Path.Combine(_folder, key + (Picture(image) == ".jpg" ? ".png" : ".jpg"))); // one cover per game
            File.Delete(Path.Combine(_folder, key + ".miss"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Covers: an old file of {key} not removed ({ex.Message})."); }
        return true;
    }

    /// <summary>Writes the file through a .tmp in the folder, checked again first; whether it was written.</summary>
    bool Write(string path, byte[] bytes)
    {
        try
        {
            if (FolderProblem(_folder) is { } problem) { Log.Warn($"Covers: {Path.GetFileName(path)} not written ({problem})."); return false; }
            File.Delete(path + ".tmp"); // an old .tmp could be a hard link to another file
            using (var tmp = new FileStream(path + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None)) tmp.Write(bytes); // a .tmp planted after the delete fails it
            File.Move(path + ".tmp", path, overwrite: true);
            File.SetLastWriteTimeUtc(path, _now());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Covers: {Path.GetFileName(path)} not written ({ex.Message})."); return false; }
    }
}
