using System.Net;
using System.Text;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Update;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS updates: the signed release manifest (ISSig v2 from Inno Setup's own tool, with a throwaway test key), its strict parser, the check, and the
/// installer that runs only after the user's click. A manifest that was altered, signed by another key, or for another file is rejected and nothing
/// of it is used.
/// </summary>
[Collection("AppPaths.DataRoot")] // Downloader.Http and the update seams are statics replaced here
public class UpdateTests : IDisposable
{
    static string Fixtures() => Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "tests", "KosToolbox.Core.Tests", "Fixtures", "issig");
    static byte[] Ini() => File.ReadAllBytes(Path.Combine(Fixtures(), "kos-release.ini"));
    static string Sig() => File.ReadAllText(Path.Combine(Fixtures(), "kos-release.ini.issig"));
    static IssigPublicKey TestKey() => IssigPublicKey.Parse(File.ReadAllText(Path.Combine(Fixtures(), "test.ispublickey")));
    static IssigPublicKey[] Keys => [TestKey()];

    readonly HttpClient _http = Downloader.Http;
    readonly Func<byte[]> _manifestSource = DownloadManifest.Source;
    readonly Action<string> _launch = UpdateInstaller.Launch;
    readonly Func<CancellationToken, Task<UpdateResult>> _check = UpdateInstaller.Check;
    readonly Func<string> _downloadFolder = UpdateInstaller.DownloadFolder;
    readonly TimeSpan _timeout = UpdateChecker.Timeout;
    readonly Func<DateOnly> _today = UpdateChecker.Today;
    readonly string _folder = Path.Combine(Path.GetTempPath(), "kos-up-" + Guid.NewGuid().ToString("N"));

    public UpdateTests() => Downloader.DisableAria2 = true;

    public void Dispose()
    {
        Downloader.Http = _http;
        Downloader.DisableAria2 = false;
        UpdateInstaller.Launch = _launch;
        UpdateInstaller.Check = _check;
        UpdateInstaller.DownloadFolder = _downloadFolder;
        UpdateChecker.Timeout = _timeout;
        UpdateChecker.Today = _today;
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { }                    // a temp folder that could not be removed is cleaned by the system later
        catch (UnauthorizedAccessException) { }    // same
    }

    sealed class Fake(Func<string, byte[]?> serve) : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            return Task.FromResult(serve(url) is { } body ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) } : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    const string Source = "https://example.test/release/";

    static HttpClient Serving(byte[] ini, string sig, byte[]? installer = null, List<string>? log = null)
    {
        var fake = new Fake(url => url switch
        {
            Source + "kos-release.ini" => ini,
            Source + "kos-release.ini.issig" => Encoding.UTF8.GetBytes(sig),
            Source + "KOS-Setup.exe" => installer,
            _ => null,
        });
        return new HttpClient(fake);
    }

    // ---------- the signature ----------

    [Fact]
    public void ASignatureMadeByInnosOwnToolVerifies()
    {
        Assert.Equal(IssigResult.Valid, IssigSignature.Verify(Ini(), "kos-release.ini", Sig(), Keys));
        Assert.Equal(IssigResult.Valid, IssigSignature.Verify(Ini(), "kos-release.ini", Sig().Replace("\r\n", "\n"), Keys)); // the reader accepts LF too
    }

    [Fact]
    public void AnAlteredManifestIsRejected()
    {
        var ini = Ini();
        ini[^20] ^= 1;                                                                                    // one bit, same length
        Assert.Equal(IssigResult.ContentDiffers, IssigSignature.Verify(ini, "kos-release.ini", Sig(), Keys));
        Assert.Equal(IssigResult.ContentDiffers, IssigSignature.Verify([.. Ini(), (byte)' '], "kos-release.ini", Sig(), Keys)); // longer
        Assert.Equal(IssigResult.ContentDiffers, IssigSignature.Verify(Ini()[..^1], "kos-release.ini", Sig(), Keys));            // shorter
        // the attacker also rewrites the size and hash lines to match the altered file: the signature no longer covers them
        var newSig = Sig().Replace("file-hash " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Ini())).ToLowerInvariant(),
                                   "file-hash " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ini)).ToLowerInvariant());
        Assert.Equal(IssigResult.BadSignature, IssigSignature.Verify(ini, "kos-release.ini", newSig, Keys));
    }

    [Fact]
    public void AnAlteredOrBorrowedSignatureIsRejected()
    {
        var sig = Sig();
        var flipped = sig.Replace("sig-s 1e", "sig-s 1f");
        Assert.NotEqual(sig, flipped);
        Assert.Equal(IssigResult.BadSignature, IssigSignature.Verify(Ini(), "kos-release.ini", flipped, Keys));
        Assert.Equal(IssigResult.WrongFile, IssigSignature.Verify(Ini(), "other.ini", sig, Keys));          // signed for another file name
        Assert.Equal(IssigResult.KeyNotAllowed, IssigSignature.Verify(Ini(), "kos-release.ini", sig, []));  // not a key we trust
        Assert.Equal(IssigResult.KeyNotAllowed, IssigSignature.Verify(Ini(), "kos-release.ini", sig, [UpdateChecker.TrustedKeys()[0]])); // the KOS release key does not trust the test key
        Assert.Equal(IssigResult.ContentDiffers, IssigSignature.Verify(Encoding.ASCII.GetBytes("[release]\r\nversion=9999.1.1\r\n"), "kos-release.ini", sig, Keys));
    }

    [Theory]
    [InlineData("format issig-v1")]
    [InlineData("")]
    [InlineData("not a signature at all")]
    public void ASignatureFileThatIsNotV2IsRejected(string replacement)
    {
        var bad = replacement.Length == 0 ? "" : Sig().Replace("format issig-v2", replacement);
        Assert.Equal(IssigResult.BadFormat, IssigSignature.Verify(Ini(), "kos-release.ini", bad, Keys));
        Assert.Equal(IssigResult.BadFormat, IssigSignature.Verify(Ini(), "kos-release.ini", Sig().Replace("sig-r ", "sig-r 0"), Keys));       // wrong length
        Assert.Equal(IssigResult.BadFormat, IssigSignature.Verify(Ini(), "kos-release.ini", Sig().ToUpperInvariant(), Keys));                 // hex must be lowercase (and the rest of the format)
        Assert.Equal(IssigResult.BadFormat, IssigSignature.Verify(Ini(), "kos-release.ini", Sig() + "sig-r " + new string('0', 64) + "\r\n", Keys)); // a field twice
        Assert.Equal(IssigResult.BadFormat, IssigSignature.Verify(Ini(), "kos-release.ini", Sig() + new string('x', 3000), Keys));                  // longer than Inno allows
    }

    [Fact]
    public void TheProductTrustsOnlyTheEmbeddedKosReleaseKey_NotTheTestKey()
    {
        var keys = UpdateChecker.TrustedKeys();
        var file = IssigPublicKey.Parse(File.ReadAllText(Path.Combine(Fixtures(), "..", "..", "..", "..", "..", "installer", "kos-release.ispublickey")));
        Assert.Equal(file.KeyId, Assert.Single(keys).KeyId);                 // the copy in the Toolbox is the installer's key file
        Assert.NotEqual(TestKey().KeyId, keys[0].KeyId);
        Assert.Throws<FormatException>(() => IssigPublicKey.Parse(File.ReadAllText(Path.Combine(Fixtures(), "test.ispublickey")).Replace("public-x ", "public-x 0")));
        Assert.Throws<FormatException>(() => IssigPublicKey.Parse(File.ReadAllText(Path.Combine(Fixtures(), "test.ispublickey")).Replace("key-id 0235", "key-id 0236"))); // the id must be the key's hash
    }

    // ---------- the manifest ----------

    [Fact]
    public void TheManifestParsesWithItsNotesInstallerRuntimeAndParts()
    {
        var m = ReleaseManifest.Parse(Ini());
        Assert.Equal("2026.12.1", m.Version);
        Assert.Equal(3, m.Notes.Count);
        Assert.Contains("opt-in", m.Notes[1]);
        Assert.Equal(("KOS-Setup.exe", 4194304L), (m.Installer.File, m.Installer.Size));
        Assert.Equal(new string('a', 1) + "b", m.Installer.Sha256[..2]);
        Assert.Equal("Microsoft Corporation", m.Runtime!.Signer);
        Assert.Equal(["scripts", "toolbox"], m.Parts.Keys.Order().ToArray());
    }

    [Fact]
    public void TheManifestReadsEveryPartKosSetupKnows_TheBuilderIncluded()
    {
        var iss = File.ReadAllText(Path.Combine(Fixtures(), "..", "..", "..", "..", "..", "installer", "KOS-Setup.iss"));
        var zips = System.Text.RegularExpressions.Regex.Matches(
                System.Text.RegularExpressions.Regex.Match(iss, @"function PartFile\(Part: String\): String;.*?end;\s*end;", System.Text.RegularExpressions.RegexOptions.Singleline).Value,
                @"'(\w+)': Result := '([\w-]+\.zip)'")
            .ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value);
        Assert.Contains("builder", zips.Keys);
        var ini = System.Text.Encoding.UTF8.GetString(Ini()) + string.Concat(zips.Where(z => z.Key is not ("scripts" or "toolbox"))
            .Select(z => $"\n[{z.Key}]\nfile={z.Value}\nsha256={new string('c', 64)}\nsize=10\n"));
        Assert.Equal(zips.Keys.Order(), ReleaseManifest.Parse(System.Text.Encoding.UTF8.GetBytes(ini)).Parts.Keys.Order());
    }

    [Theory]
    [InlineData("version=2026.12.1", "version=latest")]
    [InlineData("file=KOS-Setup.exe", "file=evil.exe")]
    [InlineData("size=4194304", "size=-1")]
    [InlineData("signer=Microsoft Corporation", "signer=")]
    [InlineData("[runtime]", "[installer]")]                          // a section twice
    [InlineData("https://builds.dotnet.microsoft.com", "http://builds.dotnet.microsoft.com")]
    [InlineData("https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.32/windowsdesktop-runtime-8.0.32-win-x64.exe", "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe")]
    [InlineData("1=KOS Updater", "x=KOS Updater")]                    // a note that is not numbered
    [InlineData("expires=2099-12-31", "expiry=2099-12-31")]           // no expiry date
    [InlineData("expires=2099-12-31", "expires=2099-13-01")]
    [InlineData("expires=2099-12-31", "expires=31/12/2099")]
    [InlineData("expires=2099-12-31", "expires=2099-12-31x")]
    public void AManifestThatIsNotWhatItShouldBeIsRejectedWholly(string from, string to)
    {
        var text = Encoding.ASCII.GetString(Ini());
        Assert.Contains(from, text);
        Assert.Throws<FormatException>(() => ReleaseManifest.Parse(Encoding.ASCII.GetBytes(text.Replace(from, to))));
        Assert.Throws<FormatException>(() => ReleaseManifest.Parse([]));
        Assert.Throws<FormatException>(() => ReleaseManifest.Parse(new byte[ReleaseManifest.MaxBytes + 1]));
    }

    // ---------- the check ----------

    [Fact]
    public async Task ANewerSignedReleaseIsOffered_AnOlderOrEqualOneIsNot()
    {
        var offered = await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, "2026.11.22", CancellationToken.None);
        Assert.Equal(UpdateStatus.Available, offered.Status);
        Assert.Equal("2026.12.1", offered.Release!.Version);
        Assert.Equal(UpdateStatus.UpToDate, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, "2026.12.1", CancellationToken.None)).Status);
        Assert.Equal(UpdateStatus.UpToDate, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, "2027.1.5", CancellationToken.None)).Status); // a replayed old manifest never offers a downgrade
    }

    [Fact]
    public async Task ASignedManifestPastItsExpiryIsRejected_ItsLastDayStillCounts()
    {
        UpdateChecker.Today = () => new DateOnly(2099, 12, 31);
        Assert.Equal(UpdateStatus.Available, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, "2026.11.22", CancellationToken.None)).Status);
        UpdateChecker.Today = () => new DateOnly(2100, 1, 1);
        var r = await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, "2026.11.22", CancellationToken.None);
        Assert.Equal(UpdateStatus.Rejected, r.Status);
        Assert.Null(r.Release);
        Assert.Contains("expired on 2099-12-31", r.Message);
    }

    [Fact]
    public async Task ATamperedOrForeignManifestIsRejectedAndNothingOfItIsUsed()
    {
        var tampered = Ini();
        tampered[^15] ^= 1;
        var r = await UpdateChecker.CheckAsync(Serving(tampered, Sig()), Source, Keys, "2026.11.22", CancellationToken.None);
        Assert.Equal(UpdateStatus.Rejected, r.Status);
        Assert.Null(r.Release);
        Assert.Equal(UpdateStatus.Rejected, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, [], "2026.11.22", CancellationToken.None)).Status);           // another key
        Assert.Equal(UpdateStatus.Rejected, (await UpdateChecker.CheckAsync(Serving(Ini(), "format issig-v2\r\n"), Source, Keys, "2026.11.22", CancellationToken.None)).Status); // no real signature
        // a validly signed file that is not a manifest: refused by the parser (sign a different content is not possible here: use a bad-name signature)
        Assert.Equal(UpdateStatus.Rejected, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig().Replace("kos-release.ini", "other.ini")), Source, Keys, "2026.11.22", CancellationToken.None)).Status);
    }

    [Fact]
    public async Task NothingHappensWithoutAnInstalledReleaseAnHttpsSourceOrAnAnswer()
    {
        Assert.Equal(UpdateStatus.Failed, (await UpdateChecker.CheckAsync(Serving(Ini(), Sig()), Source, Keys, null, CancellationToken.None)).Status);
        var fake = new Fake(_ => Ini());
        Assert.Equal(UpdateStatus.Failed, (await UpdateChecker.CheckAsync(new HttpClient(fake), "http://example.test/release/", Keys, "2026.11.22", CancellationToken.None)).Status);
        Assert.Empty(fake.Requests);                                                                       // not even asked
        Assert.Equal(UpdateStatus.Failed, (await UpdateChecker.CheckAsync(new HttpClient(new Fake(_ => null)), Source, Keys, "2026.11.22", CancellationToken.None)).Status); // 404
        var big = new byte[ReleaseManifest.MaxBytes + 10];
        Assert.Equal(UpdateStatus.Failed, (await UpdateChecker.CheckAsync(new HttpClient(new Fake(_ => big)), Source, Keys, "2026.11.22", CancellationToken.None)).Status);   // larger than allowed
        // a server that does not announce the length: the limit still holds while the body is read
        var streaming = new HttpClient(new StreamingFake(_ => new NoLengthStream(big)));
        Assert.Equal(UpdateStatus.Failed, (await UpdateChecker.CheckAsync(streaming, Source, Keys, "2026.11.22", CancellationToken.None)).Status);
    }

    sealed class NoLengthStream(byte[] bytes) : MemoryStream(bytes) { public override bool CanSeek => false; }

    sealed class StreamingFake(Func<string, Stream> serve) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(serve(request.RequestUri!.AbsoluteUri)) });
    }

    // ---------- the installer ----------

    [Fact]
    public async Task TheInstallerIsDownloadedAndCheckedAgainstTheSignedManifestsHash()
    {
        var installer = Encoding.UTF8.GetBytes("the installer");
        var release = ReleaseManifest.Parse(Ini()) with { Installer = new ReleaseFile("KOS-Setup.exe", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(installer)).ToLowerInvariant(), installer.Length) };
        Downloader.Http = Serving(Ini(), Sig(), installer);
        var path = await UpdateInstaller.DownloadAsync(release, Source, _folder, CancellationToken.None);
        Assert.Equal("KOS-Setup.exe", Path.GetFileName(path));
        Assert.Equal(installer, File.ReadAllBytes(path));
        // a different file on the server (a swapped installer): deleted, refused
        Downloader.Http = Serving(Ini(), Sig(), Encoding.UTF8.GetBytes("another file!"));
        await Assert.ThrowsAsync<DownloadUnavailableException>(() => UpdateInstaller.DownloadAsync(release, Source, _folder, CancellationToken.None));
        Assert.False(File.Exists(path));
        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateInstaller.DownloadAsync(release, "http://example.test/release/", _folder, CancellationToken.None));
    }

    [Fact]
    public async Task OnlyTheVersionTheUserWasShownIsInstalled_AndOnlyAfterTheSignedCheck()
    {
        var installer = Encoding.UTF8.GetBytes("the installer");
        var release = ReleaseManifest.Parse(Ini()) with { Installer = new ReleaseFile("KOS-Setup.exe", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(installer)).ToLowerInvariant(), installer.Length) };
        var launched = new List<string>();
        var heldWhenStarted = false;
        UpdateInstaller.DownloadFolder = () => { Directory.CreateDirectory(_folder); return _folder; };
        UpdateInstaller.Launch = path =>
        {
            launched.Add(path);
            // the file that was checked is held (nobody can write to it) until the installer has started
            try { using var w = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None); }
            catch (IOException) { heldWhenStarted = true; }
        };
        var fake = new Fake(url => url.EndsWith("KOS-Setup.exe") ? installer : null);
        Downloader.Http = new HttpClient(fake);
        // a rejected check: nothing is requested, nothing starts
        UpdateInstaller.Check = _ => Task.FromResult(new UpdateResult(UpdateStatus.Rejected, null, "refused"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateInstaller.ExecuteAsync(new UpdateJob { Version = "2026.12.1" }));
        Assert.Empty(fake.Requests);
        Assert.Empty(launched);
        // the release changed since the user looked: refused
        UpdateInstaller.Check = _ => Task.FromResult(new UpdateResult(UpdateStatus.Available, release with { Version = "2026.12.2" }, "available"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateInstaller.ExecuteAsync(new UpdateJob { Version = "2026.12.1" }));
        Assert.Contains("changed", ex.Message);
        Assert.Empty(launched);
        // the right version: downloaded into the downloads folder and started
        UpdateInstaller.Check = _ => Task.FromResult(new UpdateResult(UpdateStatus.Available, release, "available"));
        await UpdateInstaller.ExecuteAsync(new UpdateJob { Version = "2026.12.1" });
        Assert.Equal("KOS-Setup.exe", Path.GetFileName(Assert.Single(launched)));
        Assert.StartsWith(_folder, launched[0]);
        Assert.True(heldWhenStarted);
    }

    [Fact]
    public void ReleaseVersionsAreComparedPartByPart()
    {
        Assert.True(ReleaseManifest.IsNewer("2026.12.1.1", "2026.12.1"));    // a four-part hotfix is newer
        Assert.False(ReleaseManifest.IsNewer("2026.12.1", "2026.12.1.0"));   // a missing part counts as 0
        Assert.True(ReleaseManifest.IsNewer("2026.12.10", "2026.12.9"));     // numbers, not text
        Assert.False(ReleaseManifest.IsNewer("2026.11.30", "2026.12.1"));
        Assert.False(ReleaseManifest.IsNewer("2026.12.1", "2026.12.1"));
        Assert.True(ReleaseManifest.IsVersion("2026.12.1.2"));
        Assert.False(ReleaseManifest.IsVersion("1"));
        Assert.False(ReleaseManifest.IsVersion("1.2.3.4.5"));
        Assert.False(ReleaseManifest.IsVersion("\u0662\u0660\u0662\u0666.12.1")); // Arabic-Indic digits are not accepted
        Assert.False(ReleaseManifest.IsVersion("2026.12.1; calc"));
    }

    [Theory]
    [InlineData("signer=Microsoft Corporation", "signer=Microsoft 'Corporation'")]
    [InlineData("signer=Microsoft Corporation", "signer=Microsoft \u2018Corporation\u2019")]
    [InlineData("signer=Microsoft Corporation", "signer=Microsoft $(calc)")]
    [InlineData("signer=Microsoft Corporation", "signer=Microsoft`\"Corporation")]
    [InlineData("windowsdesktop-runtime-8.0.32-win-x64.exe", "windowsdesktop runtime.exe")]
    public void ARuntimeNameOrLinkThatCouldBeInjectedIsRejected(string from, string to)
    {
        var text = Encoding.UTF8.GetString(Ini());
        Assert.Contains(from, text);
        Assert.Throws<FormatException>(() => ReleaseManifest.Parse(Encoding.UTF8.GetBytes(text.Replace(from, to))));
    }

    [Fact]
    public async Task AServerThatStopsAnsweringEndsTheCheckInTime()
    {
        UpdateChecker.Timeout = TimeSpan.FromMilliseconds(150);
        var slow = new HttpClient(new SlowFake());
        var r = await UpdateChecker.CheckAsync(slow, Source, Keys, "2026.11.22", CancellationToken.None);
        Assert.Equal(UpdateStatus.Failed, r.Status);
        Assert.Contains("no answer in time", r.Message);
    }

    sealed class SlowFake : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public void AnUpdateRequestIsOneKindOfJobAndOnlyAVersion()
    {
        new ElevatedJob { Update = new UpdateJob { Version = "2026.12.1" } }.Validate();
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { Update = new UpdateJob { Version = "latest" } }.Validate());
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { Update = new UpdateJob { Version = "1.2.3; calc" } }.Validate());
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { Update = new UpdateJob { Version = "2026.12.1" }, TweakId = "any-other-kind" }.Validate());
    }
}
