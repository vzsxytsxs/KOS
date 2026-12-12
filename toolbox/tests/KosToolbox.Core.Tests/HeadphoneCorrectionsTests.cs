using System.Net;
using System.Security.Cryptography;
using System.Text;
using KosToolbox.Core.Audio;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Equalizer › Find my headphones (Audio\HeadphoneCorrections.cs) and the one import path (EqImport.Accept): the list read from
/// AutoEq's format, the search on the PC, the model's address, every answer the fixed host could give (a fake handler: no network),
/// and fake correction files: valid, too big, malformed, out of the limits, not text.
/// </summary>
public sealed class HeadphoneCorrectionsTests
{
    const string Valid =
        "Preamp: -6.3 dB\n" +
        "Filter 1: ON LSC Fc 105 Hz Gain 6.5 dB Q 0.70\n" +
        "Filter 2: ON PK Fc 125 Hz Gain -2.7 dB Q 0.55\n" +
        "Filter 3: ON PK Fc 5433 Hz Gain -1.2 dB Q 5.70\n" +
        "Filter 4: ON HSC Fc 10000 Hz Gain -3.1 dB Q 0.70\n";

    const string List =
        "# Recommended results\n" +
        "- [Sennheiser HD 600](./oratory1990/over-ear/Sennheiser%20HD%20600) by oratory1990\n" +
        "- [Sennheiser HD 650](./oratory1990/over-ear/Sennheiser%20HD%20650) by oratory1990\n" +
        "- [Sony WH-1000XM4 (ANC on)](./Rtings/over-ear/Sony%20WH-1000XM4%20(ANC%20on)) by Rtings on HMS II.3\n" +
        "- [AKG\u202e K371\u200b](./crinacle/GRAS%2043AG-7%20over-ear/AKG%20K371) by crinacle on GRAS 43AG-7\n" +
        "- [Duplicate](./oratory1990/over-ear/Sennheiser%20HD%20600) by oratory1990\n" +
        "- [Escape](./oratory1990/over-ear/..) by x\n" +
        "- [Deep](./a/b/c/d) by x\n" +
        "- [Slash](./a/b/c%2Fd) by x\n" +
        "not a line\n";

    static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
    static string Read(byte[] b) => Assert.Throws<HeadphoneFetchException>(() => HeadphoneCorrections.ReadList(b, Hash(b))).Message;

    [Fact]
    public void TheListGivesEachModelOnceWithItsSource_AndSkipsWhatCouldLeaveItsFolder()
    {
        var models = HeadphoneCorrections.ParseList(List);
        Assert.Equal(["Sennheiser HD 600", "Sennheiser HD 650", "Sony WH-1000XM4 (ANC on)", "AKG K371"], models.Select(m => m.Name));
        Assert.Equal(new HeadphoneModel("Sony WH-1000XM4 (ANC on)", "Rtings/over-ear/Sony WH-1000XM4 (ANC on)", "Rtings"), models[2]);
        Assert.Equal("AKG K371", models[3].Name); // ordinal: the list comparison above is culture-aware and ignores invisible characters
        Assert.Equal("crinacle", models[3].Source); // the format characters in the name (a right-to-left override, a zero-width space) are gone
        Assert.Equal("Sennheiser HD 600 · oratory1990", models[0].ToString()); // what the list row and a screen reader say
        Assert.Empty(HeadphoneCorrections.ParseList("\0\0- [x](./..)\n- [](./a/b/c)"));
        Assert.Equal("A B", HeadphoneCorrections.ParseList("- [A\u001b\t B\u0007](./x/y/z)")[0].Name); // control characters out of a name
        Assert.Contains("format may have changed", Read(Encoding.UTF8.GetBytes("# nothing here\n")));
        Assert.Contains("Not a text file", Read([0xFF, 0xFE, 0x41]));                                    // not UTF-8
        Assert.Contains("Not a text file", Read(Encoding.UTF8.GetBytes(List + "\0")));                  // a NUL
        var list = Encoding.UTF8.GetBytes(List);
        Assert.Equal(4, HeadphoneCorrections.ReadList(list, Hash(list)).Count);
        Assert.Contains("isn't the one", Assert.Throws<HeadphoneFetchException>(() => HeadphoneCorrections.ReadList(list)).Message); // not the pinned list
        Assert.Matches("^[0-9a-f]{64}$", HeadphoneCorrections.ListSha256);
    }

    [Fact]
    public void TheSearchRunsOnThePc_EveryWordMustMatch_BestFirst()
    {
        var models = HeadphoneCorrections.ParseList(List);
        Assert.Equal(["Sennheiser HD 600", "Sennheiser HD 650"], HeadphoneCorrections.Search(models, "senn hd").Select(m => m.Name));
        Assert.Equal(["Sennheiser HD 650"], HeadphoneCorrections.Search(models, "650 SENNHEISER").Select(m => m.Name));
        Assert.Empty(HeadphoneCorrections.Search(models, "  "));
        Assert.Empty(HeadphoneCorrections.Search(models, "hd 999"));
        var many = Enumerable.Range(0, 80).Select(i => new HeadphoneModel($"Model {i}", $"s/k/Model {i}", "s")).Append(new("Mo", "s/k/Mo", "s")).ToList();
        var found = HeadphoneCorrections.Search(many, "mo");
        Assert.Equal(HeadphoneCorrections.MaxResults, found.Count);
        Assert.Equal("Mo", found[0].Name); // the shortest name that starts with the first word
        List<HeadphoneModel> three = [new("Pro HD", "s/k/Pro HD", "s"), new("HD 100x", "s/k/HD 100x", "s"), new("HD 99", "s/k/HD 99", "s")];
        Assert.Equal(["HD 99", "HD 100x", "Pro HD"], HeadphoneCorrections.Search(three, "hd").Select(m => m.Name)); // starts with the word, then shorter
    }

    [Fact]
    public void TheFileAddressIsTheModelsFolderOnTheFixedHost_EachPartEscaped()
    {
        var sony = HeadphoneCorrections.ParseList(List)[2];
        var url = HeadphoneCorrections.FileUrl(sony);
        Assert.Equal("https", url.Scheme);
        Assert.Equal(HeadphoneCorrections.Host, url.Host);
        Assert.Equal("/jaakkopasanen/AutoEq/7ae0f56d53074872b028649617a22bbb4232feb7/results/Rtings/over-ear/Sony%20WH-1000XM4%20%28ANC%20on%29/Sony%20WH-1000XM4%20%28ANC%20on%29%20ParametricEQ.txt", url.AbsolutePath);
        Assert.Throws<ArgumentException>(() => HeadphoneCorrections.FileUrl(new("x", "a/../b", "a")));
        Assert.Throws<ArgumentException>(() => HeadphoneCorrections.FileUrl(new("x", "a/b", "a")));
        Assert.Equal("https://raw.githubusercontent.com/jaakkopasanen/AutoEq/7ae0f56d53074872b028649617a22bbb4232feb7/results/README.md", HeadphoneCorrections.ListUrl.ToString());
    }

    /// <summary>Answers every request with <paramref name="answer"/> and keeps what was asked.</summary>
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<Uri> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    static HttpResponseMessage Text(string body, string type = "text/plain") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) { Headers = { ContentType = new(type) } } };

    static Task<byte[]> Fetch(Fake fake, string url = "https://raw.githubusercontent.com/x/y.txt", int max = 1024) =>
        HeadphoneCorrections.FetchAsync(fake, new Uri(url), max, CancellationToken.None);

    static async Task<string> Refused(Fake fake, string url = "https://raw.githubusercontent.com/x/y.txt", int max = 1024) =>
        (await Assert.ThrowsAsync<HeadphoneFetchException>(() => Fetch(fake, url, max))).Message;

    [Fact]
    public async Task OnlyTheFixedHostIsAsked_AndOnlyATextAnswerWithinTheLimitIsRead()
    {
        var ok = new Fake(_ => Text(Valid));
        Assert.Equal(Valid, Encoding.UTF8.GetString(await Fetch(ok)));
        Assert.Single(ok.Asked);

        // another host, plain http or another port: refused before any request
        var never = new Fake(_ => Text(Valid));
        Assert.Contains("example.com", await Refused(never, "https://example.com/x.txt"));
        await Refused(never, "http://raw.githubusercontent.com/x.txt");
        await Refused(never, "https://raw.githubusercontent.com:8443/x.txt");
        Assert.Contains("raw.githubusercontent.com.evil.net", await Refused(never, "https://raw.githubusercontent.com.evil.net/x.txt"));
        Assert.Empty(never.Asked);

        // a redirect is refused and says where it pointed (the handler never follows it)
        var moved = new Fake(_ => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/x.txt") } });
        Assert.Contains("evil.example", await Refused(moved));
        Assert.Single(moved.Asked);

        Assert.Contains("isn't there", await Refused(new Fake(_ => new HttpResponseMessage(HttpStatusCode.NotFound))));
        Assert.Contains("503", await Refused(new Fake(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        Assert.Contains("application/octet-stream", await Refused(new Fake(_ => Text(Valid, "application/octet-stream")))); // not text
        Assert.Contains("isn't text", await Refused(new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) })));
        Assert.Contains("1 KB", await Refused(new Fake(_ => Text(new string('x', 1025)))));          // announced too big
        var unannounced = new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(new byte[5000])) { Headers = { ContentType = new("text/plain"), ContentLength = null } } });
        Assert.Contains("1 KB", await Refused(unannounced)); // no length given: the read stops past the limit
        Assert.Equal(1024, (await Fetch(new Fake(_ => Text(new string('x', 1024))))).Length); // exactly the limit is read
        Assert.Contains("didn't answer", await Refused(new Fake(_ => throw new HttpRequestException("no route"))));
        // a relative redirect says where it pointed; a body that breaks or never ends is "no answer", never an unexpected error
        var far = "/" + new string('a', 400);
        var cut = await Refused(new Fake(_ => new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(far, UriKind.Relative) } }));
        Assert.DoesNotContain(far, cut);                                          // the server's text is kept short
        Assert.Contains("…", cut);
        Assert.Contains("/elsewhere.txt", await Refused(new Fake(_ => new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri("/elsewhere.txt", UriKind.Relative) } })));
        Assert.Contains("didn't answer", await Refused(new Fake(_ => Body(new Broken()))));
        var slow = await Assert.ThrowsAsync<HeadphoneFetchException>(() => HeadphoneCorrections.FetchAsync(new Fake(_ => Body(new Endless())), new Uri("https://raw.githubusercontent.com/x/y.txt"), 1024, CancellationToken.None, TimeSpan.FromMilliseconds(300)));
        Assert.Contains("no complete answer", slow.Message);
    }

    static HttpResponseMessage Body(Stream body) => new(HttpStatusCode.OK) { Content = new StreamContent(body) { Headers = { ContentType = new("text/plain"), ContentLength = null } } };

    /// <summary>A body that breaks after the headers (a reset connection).</summary>
    sealed class Broken : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default) => throw new IOException("connection reset");
    }

    /// <summary>A body that sends one byte, then nothing, forever.</summary>
    sealed class Endless : MemoryStream
    {
        bool _sent;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            if (!_sent) { _sent = true; buffer.Span[0] = (byte)'x'; return 1; }
            await Task.Delay(Timeout.Infinite, cancel);
            return 0;
        }
    }

    [Fact]
    public void ADownloadedCorrectionMayOnlyLower()
    {
        Assert.Null(HeadphoneCorrections.TooLoud(Accept(Valid).Profile!));                                     // the project's shape: a preamp below the boosts
        Assert.Contains("louder", HeadphoneCorrections.TooLoud(Accept("Filter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!));
        Assert.Contains("+6", HeadphoneCorrections.TooLoud(Accept("Filter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!));
        Assert.Null(HeadphoneCorrections.TooLoud(Accept("Preamp: -6 dB\nFilter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!));
        Assert.NotNull(HeadphoneCorrections.TooLoud(Accept("Preamp: -5 dB\nFilter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!)); // +1 dB: over the 0.5
        Assert.Null(HeadphoneCorrections.TooLoud(Accept("Preamp: -5.6 dB\nFilter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!));    // +0.4 dB: within
        Assert.NotNull(HeadphoneCorrections.TooLoud(Accept("Preamp: -5.4 dB\nFilter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1").Profile!)); // +0.6 dB: over
        // where a check at 48 kHz from 20 Hz doesn't look: a shelf below 20 Hz (+37 dB at 5 Hz behind -15 dB), a band switched off
        Assert.Contains("20 Hz to 20 kHz", HeadphoneCorrections.TooLoud(Accept("Preamp: -15 dB\nFilter 1: ON LSC Fc 10 Hz Gain 30 dB Q 10").Profile!));
        Assert.Contains("20 Hz to 20 kHz", HeadphoneCorrections.TooLoud(Accept("Preamp: -1 dB\nFilter 1: OFF PK Fc 1000 Hz Gain 6 dB Q 1").Profile!));
        // a bass shelf at 20 Hz, within the range, still rises below it (about +12 dB at 5 Hz behind -12 dB)
        var bass = Accept("Preamp: -12 dB\nFilter 1: ON LSC Fc 20 Hz Gain 24 dB Q 0.7").Profile!;
        Assert.True(Equalizer.Response(bass, 5) > EqSettingsFile.Peak(bass) + 3, "the case needs a curve louder below 20 Hz than from 20 Hz up");
        Assert.Contains("louder", HeadphoneCorrections.TooLoud(bass));
        // a treble shelf that 48 kHz hides and a 192 kHz device plays
        var shelf = new EqProfile { Bands = [new EqBand { Type = EqFilterType.HighShelf, Frequency = 20000, Gain = 24, Q = 0.1 }] };
        shelf.Preamp = -EqSettingsFile.Peak(shelf, 48000);
        Assert.True(EqSettingsFile.Peak(shelf, 192000) > HeadphoneCorrections.MaxPeak, "the case needs a curve louder at 192 kHz");
        Assert.Contains("louder", HeadphoneCorrections.TooLoud(shelf));
    }

    [Fact]
    public void ARealHandlerFollowsNoRedirect() =>
        Assert.False(((SocketsHttpHandler)HeadphoneCorrections.NewHandler()).AllowAutoRedirect);

    static EqAccepted Accept(string text, int max = 64 << 10) => EqImport.Accept(Encoding.UTF8.GetBytes(text), max);

    [Fact]
    public void AValidCorrectionBecomesAProfileWithItsPreamp()
    {
        var r = Accept(Valid);
        Assert.Null(r.Refused);
        Assert.Empty(r.Ignored);
        Assert.Equal(-6.3, r.Profile!.Preamp);
        Assert.Equal([EqFilterType.LowShelf, EqFilterType.Peak, EqFilterType.Peak, EqFilterType.HighShelf], r.Profile.Bands.Select(b => b.Type));
        Assert.Equal(5.7, r.Profile.Bands[2].Q);
        Assert.Equal(r.Profile.Bands.Count, EqImport.Accept(Valid).Profile!.Bands.Count); // pasted text: the same path
    }

    [Theory]
    [InlineData("Filter 1: ON PK Fc 50000 Hz Gain 3 dB Q 1", "Band 1")]   // frequency
    [InlineData("Filter 1: ON PK Fc 1000 Hz Gain 40 dB Q 1", "Band 1")]   // gain
    [InlineData("Filter 1: ON PK Fc 1000 Hz Gain 3 dB Q 100", "Band 1")]  // Q
    [InlineData("Preamp: -45 dB\nFilter 1: ON PK Fc 1000 Hz Gain 3 dB Q 1", "reamp")]
    [InlineData("Filter 1: ON PK Fc 1000 Hz Gain 20 dB Q 1\nFilter 2: ON PK Fc 1000 Hz Gain 20 dB Q 1", "boosts more")] // within each band, too loud together
    public void ACorrectionOutOfTheLimitsIsRefusedWithTheReason(string text, string says)
    {
        var r = Accept(text);
        Assert.Null(r.Profile);
        Assert.StartsWith("Not imported:", r.Refused);
        Assert.Contains(says, r.Refused, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TooBigMalformedOrNotTextIsRefused_AndTheReasonStaysShort()
    {
        var big = Accept(Valid + new string('#', 64 << 10));
        Assert.Null(big.Profile);
        Assert.Contains("64 KB", big.Refused);
        Assert.Contains("Not a text file", EqImport.Accept([0x50, 0x72, 0x65, 0x00, 0x61], 1024).Refused); // a NUL: not text
        Assert.Contains("Not a text file", EqImport.Accept([0xC3, 0x28], 1024).Refused);                 // invalid UTF-8
        Assert.Contains("Not a text file", EqImport.Accept("Preamp: -1 dB\0").Refused);
        Assert.Contains("Nothing to import", Accept("<html><body>404</body></html>").Refused);
        var many = EqImport.Accept(string.Join('\n', Enumerable.Range(0, 70).Select(_ => "Filter: ON PK Fc 1000 Hz Gain 0 dB Q 1")));
        Assert.Equal((64, 6), (many.Profile!.Bands.Count, many.Ignored.Count)); // the band limit: the rest is left out and said
        // a malformed huge line is quoted short, so the warning stays a sentence
        var junk = Accept(Valid + "Filter 5: ON PK Fc " + new string('9', 40000) + " Hz\n");
        Assert.NotNull(junk.Profile);
        Assert.Single(junk.Ignored);
        Assert.True(junk.Ignored[0].Length < 120, junk.Ignored[0].Length.ToString());
    }
}
