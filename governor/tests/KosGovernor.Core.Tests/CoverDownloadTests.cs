using System.Net;
using System.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Covers from the Steam store (L1, a fake HTTP handler, a temp folder; no network): what is asked for which game, what is kept, and the
/// limits that keep it from flooding the store (misses remembered, a failure ends the round, a round's cap).
/// </summary>
public sealed class CoverDownloadTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-covers-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* a file still open: the temp folder is left */ } }

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    sealed class Fake(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            lock (Asked) Asked.Add(request.RequestUri!.AbsoluteUri); // as sent (escaped)
            Assert.Equal("KOS", request.Headers.UserAgent.ToString());
            return Task.FromResult(answer(request.RequestUri!));
        }
    }

    static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
    static HttpResponseMessage Ok(string json) => Ok(Encoding.UTF8.GetBytes(json));
    static HttpResponseMessage Status(HttpStatusCode s) => new(s) { Content = new ByteArrayContent([]) };

    DateTime _now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
    CoverDownload Make(Fake fake) => new(_dir, () => fake, TimeSpan.Zero, () => _now);

    static LibraryGame Game(string id, string name, string? cover = null) => new() { Id = id, Name = name, Launcher = id.Split(':')[0], Folder = @"C:\nowhere", Cover = cover };
    const string Portrait = "https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/";

    [Fact]
    public async Task A_steam_game_gets_its_portrait_by_app_id_and_a_game_with_a_cover_asks_nothing()
    {
        var fake = new Fake(u => u.AbsolutePath.EndsWith("/730/library_600x900.jpg") ? Ok(Jpeg) : Status(HttpStatusCode.NotFound));
        var saved = await Make(fake).RunAsync([Game("steam:730", "Counter-Strike 2"), Game("steam:620", "Portal 2", cover: @"C:\steam\620.jpg")]);
        Assert.Equal(1, saved);
        Assert.Equal([Portrait + "730/library_600x900.jpg"], fake.Asked);
        var cached = CoverDownload.Cached(_dir, "steam:730");
        Assert.Equal(Path.Combine(_dir, GameCovers.Key("steam:730") + ".jpg"), cached);
        Assert.Equal(Jpeg, File.ReadAllBytes(cached!));

        var file = new GameLibraryFile { Games = [Game("steam:730", "Counter-Strike 2"), Game("steam:620", "Portal 2", cover: @"C:\steam\620.jpg")] };
        CoverDownload.Apply(file, _dir);
        Assert.Equal(cached, file.Games[0].Cover);
        Assert.Equal(@"C:\steam\620.jpg", file.Games[1].Cover);                        // the launcher's own stays
        file = new GameLibraryFile { Games = [Game("steam:730", "Counter-Strike 2")] };
        CoverDownload.Apply(file, null);                                               // the option off: not shown
        Assert.Null(file.Games[0].Cover);

        fake.Asked.Clear();
        Assert.Equal(0, await Make(fake).RunAsync([Game("steam:730", "Counter-Strike 2")])); // kept: not asked again
        Assert.Empty(fake.Asked);
    }

    [Fact]
    public async Task Without_a_portrait_the_stores_details_name_the_header_and_only_a_steamstatic_address_is_asked()
    {
        var fake = new Fake(u => u.Host switch
        {
            "store.steampowered.com" when u.Query.Contains("appids=10") => Ok("""{"10":{"success":true,"data":{"header_image":"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/10/abc/header.jpg?t=1"}}}"""),
            "store.steampowered.com" => Ok("""{"20":{"success":true,"data":{"header_image":"https://evil.example/x.jpg"}}}"""),
            "shared.akamai.steamstatic.com" => Ok(Png),
            _ => Status(HttpStatusCode.NotFound),
        });
        Assert.Equal(1, await Make(fake).RunAsync([Game("steam:10", "New game"), Game("steam:20", "Other")]));
        Assert.EndsWith(".png", CoverDownload.Cached(_dir, "steam:10"));                // named by what it is, not by the address
        Assert.DoesNotContain(fake.Asked, a => a.Contains("evil.example"));
        Assert.Null(CoverDownload.Cached(_dir, "steam:20"));
        Assert.True(File.Exists(Path.Combine(_dir, GameCovers.Key("steam:20") + ".miss")));
        Assert.Null(CoverDownload.HeaderImage("""{"20":{"data":{"header_image":"https://evil.example/x.jpg"}}}"""u8.ToArray(), 20));
        Assert.Null(CoverDownload.HeaderImage("""{"20":{"data":{"header_image":"http://cdn.akamai.steamstatic.com/x.jpg"}}}"""u8.ToArray(), 20));
        Assert.Null(CoverDownload.HeaderImage("""{"21":{"data":{"header_image":"https://cdn.akamai.steamstatic.com/x.jpg"}}}"""u8.ToArray(), 20)); // another app's
    }

    [Fact]
    public async Task Another_launchers_game_is_searched_by_its_name_and_only_an_exact_name_is_taken()
    {
        var fake = new Fake(u => u.Host switch
        {
            "store.steampowered.com" when u.AbsolutePath == "/api/storesearch/" =>
                Ok("""{"total":2,"items":[{"type":"app","name":"Alan Wake 2 Deluxe","id":1},{"type":"app","name":"ALAN WAKE™ 2","id":2}]}"""),
            "shared.cloudflare.steamstatic.com" when u.AbsolutePath.Contains("/apps/2/") => Ok(Jpeg),
            _ => Status(HttpStatusCode.NotFound),
        });
        Assert.Equal(1, await Make(fake).RunAsync([Game("epic:abc", "Alan Wake 2")]));
        Assert.Equal("https://store.steampowered.com/api/storesearch/?term=Alan%20Wake%202&l=english&cc=US", fake.Asked[0]);
        Assert.Equal(Portrait + "2/library_600x900.jpg", fake.Asked[1]);

        fake.Asked.Clear();
        Assert.Equal(0, await Make(fake).RunAsync([Game("riot:valorant.live", "Alan Wake")])); // only a near name: nothing downloaded
        Assert.Single(fake.Asked);                                                          // the search, no picture
        Assert.Null(CoverDownload.Match("""{"items":[{"name":"Alan Wake 2","id":0}]}"""u8.ToArray(), "Alan Wake 2"));
        Assert.Null(CoverDownload.Match("not json"u8.ToArray(), "x"));
    }

    [Fact]
    public async Task A_miss_waits_seven_days_a_failure_ends_the_round_and_pauses_and_a_round_has_a_cap()
    {
        var fake = new Fake(_ => Status(HttpStatusCode.NotFound));
        var d = Make(fake);
        Assert.Equal(0, await d.RunAsync([Game("steam:1", "A")]));
        Assert.Equal(2, fake.Asked.Count);                                                 // portrait, then details
        fake.Asked.Clear();
        _now += TimeSpan.FromDays(6);
        await d.RunAsync([Game("steam:1", "A")]);
        Assert.Empty(fake.Asked);                                                          // remembered
        _now += TimeSpan.FromDays(2);
        File.SetLastWriteTimeUtc(Path.Combine(_dir, GameCovers.Key("steam:1") + ".miss"), _now - TimeSpan.FromDays(8));
        await d.RunAsync([Game("steam:1", "A")]);
        Assert.Equal(2, fake.Asked.Count);                                                 // after 7 days: asked again

        var busy = new Fake(_ => Status(HttpStatusCode.TooManyRequests));
        var b = Make(busy);
        Assert.Equal(0, await b.RunAsync([Game("steam:2", "B"), Game("steam:3", "C")]));
        Assert.Single(busy.Asked);                                                         // the round stops at the first failure
        Assert.False(File.Exists(Path.Combine(_dir, GameCovers.Key("steam:2") + ".miss"))); // a failure isn't a miss
        await b.RunAsync([Game("steam:2", "B")]);
        Assert.Single(busy.Asked);                                                         // paused
        _now += TimeSpan.FromMinutes(61);
        await b.RunAsync([Game("steam:2", "B")]);
        Assert.Equal(2, busy.Asked.Count);

        var down = new Fake(_ => throw new HttpRequestException("no network"));
        Assert.Equal(0, await Make(down).RunAsync([Game("steam:4", "D"), Game("steam:5", "E")]));
        Assert.Single(down.Asked);

        var many = new Fake(_ => Ok(Jpeg));
        var games = Enumerable.Range(100, CoverDownload.MaxGames + 5).Select(i => Game("steam:" + i, "G" + i)).ToList();
        Assert.Equal(CoverDownload.MaxGames, await Make(many).RunAsync(games));
        Assert.Equal(CoverDownload.MaxGames, many.Asked.Count);
    }

    [Fact]
    public async Task A_cover_that_cant_be_written_ends_the_round_and_pauses_instead_of_asking_again()
    {
        var fake = new Fake(_ => Ok(Jpeg));
        Directory.CreateDirectory(Path.Combine(_dir, GameCovers.Key("steam:1") + ".jpg.tmp"));      // the write fails (a folder where its .tmp goes)
        var d = Make(fake);
        Assert.Equal(0, await d.RunAsync([Game("steam:1", "A"), Game("steam:2", "B")]));         // not counted: the library isn't read again
        Assert.Single(fake.Asked);                                                                 // the round ended there
        Assert.Equal(0, await d.RunAsync([Game("steam:1", "A"), Game("steam:2", "B")]));
        Assert.Single(fake.Asked);                                                                 // paused: nothing asked again at once
        Assert.Null(CoverDownload.Cached(_dir, "steam:1"));
    }

    [Fact]
    public void The_real_folder_must_be_KOS_Engines_and_a_link_is_refused_anywhere()
    {
        var target = Directory.CreateTempSubdirectory("kos-covers-target-").FullName;
        var link = Path.Combine(_dir, "link");
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Directory.Delete(target); return; } // no right to make a link here: nothing to test
        try
        {
            Assert.NotNull(CoverDownload.FolderProblem(link));
            File.WriteAllBytes(Path.Combine(target, GameCovers.Key("steam:1") + ".jpg"), Jpeg);
            var file = new GameLibraryFile { Games = [Game("steam:1", "A")] };
            CoverDownload.Apply(file, link);
            Assert.Null(file.Games[0].Cover);                                                     // never read through a link
            Assert.Null(CoverDownload.FolderProblem(_dir));
        }
        finally { Directory.Delete(link); Directory.Delete(target, true); }
    }

    [Fact]
    public async Task What_isnt_a_jpeg_or_png_a_redirect_or_too_big_is_not_kept()
    {
        var fake = new Fake(u => u.AbsolutePath switch
        {
            var p when p.Contains("/apps/1/library") => Ok("<html>not a picture</html>"),
            var p when p.Contains("/apps/2/library") => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://elsewhere.example/a.jpg") } },
            var p when p.Contains("/apps/3/library") => Ok(Jpeg.Concat(new byte[GameLibrary.MaxCoverBytes]).ToArray()),
            _ => Status(HttpStatusCode.NotFound),
        });
        Assert.Equal(0, await Make(fake).RunAsync([Game("steam:1", "A"), Game("steam:2", "B"), Game("steam:3", "C"), Game("steam:abc", "Bad id")]));
        Assert.DoesNotContain(fake.Asked, a => a.Contains("elsewhere.example"));          // a redirect isn't followed
        Assert.DoesNotContain(fake.Asked, a => a.Contains("abc"));
        Assert.Empty(Directory.GetFiles(_dir, "*.jpg").Concat(Directory.GetFiles(_dir, "*.png")));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));

        Assert.False(CoverDownload.Allowed(new Uri("http://shared.cloudflare.steamstatic.com/a.jpg")));
        Assert.False(CoverDownload.Allowed(new Uri("https://steamstatic.com.evil.example/a.jpg")));
        Assert.False(CoverDownload.Allowed(new Uri("https://store.steampowered.com:8443/a")));
        Assert.True(CoverDownload.Allowed(new Uri("https://cdn.akamai.steamstatic.com/a.jpg")));
    }
}
