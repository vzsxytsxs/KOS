using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The first-boot assistant's elevated job takes ids only, and only the pinned runtimes and browsers, at most one browser, each once.</summary>
[Collection("AppPaths.DataRoot")] // one test replaces the download manifest
public class FirstBootTests
{
    [Fact]
    public void AProgramOfTheInstallPageThatIsPinnedButNotTheAssistantsIsStillRefused()
    {
        var source = DownloadManifest.Source;
        try
        {
            var sha = new string('a', 64);
            DownloadManifest.Source = () => System.Text.Encoding.UTF8.GetBytes(
                "{\"entries\":[{\"id\":\"spotify-stable\",\"name\":\"Spotify\",\"url\":\"https://example.com/spotify-1.exe\",\"sha256\":\"" + sha + "\",\"publisher\":\"Spotify AB\"}]}");
            DownloadManifest.Reset();
            Assert.Null(SetupCatalog.Find("spotify-stable")!.UnavailableReason); // pinned now
            Assert.Throws<InvalidOperationException>(() => FirstBoot.Validate(["spotify-stable"]));
        }
        finally { DownloadManifest.Source = source; DownloadManifest.Reset(); }
    }

    [Fact]
    public void TheElevatedJobAcceptsTheRuntimesAndOneBrowser()
    {
        Assert.Equal(13, FirstBoot.Runtimes.Count); // 12 Visual C++ runtimes and DirectX
        new ElevatedJob { FirstBootApps = [.. FirstBoot.Runtimes, "librewolf"] }.Validate();
        new ElevatedJob { FirstBootApps = ["firefox"] }.Validate();
        Assert.All(FirstBoot.Runtimes.Concat(FirstBoot.Browsers), id => Assert.NotNull(FirstBoot.Allowed(id)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("firefox,brave")]           // two browsers
    [InlineData("vc14-x64,vc14-x64")]       // twice
    [InlineData("chrome")]                     // a browser of the Install page that isn't pinned: it installs through winget, only on a click
    [InlineData("vcredist")]                   // the card, not a runtime
    [InlineData("spotify-stable")]             // a pinned-looking program that isn't the assistant's
    [InlineData("../x")]
    public void AnythingElseIsRefused(string list)
    {
        var ids = list.Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.Throws<InvalidOperationException>(() => FirstBoot.Validate(ids));
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { FirstBootApps = [.. ids] }.Validate());
    }

    [Fact]
    public void EveryBrowserInstallsSilently_RuntimesWithTheirSwitches()
    {
        Assert.Equal(["/S"], FirstBoot.ArgumentsOf(SetupCatalog.Find("firefox")!));
        Assert.Equal(["/S"], FirstBoot.ArgumentsOf(SetupCatalog.Find("librewolf")!));
        Assert.Empty(FirstBoot.ArgumentsOf(SetupCatalog.Find("brave")!));
        Assert.Equal("BraveBrowserStandaloneSilentSetup.exe", SetupCatalog.Find("brave")!.FileName); // silent by itself, and Brave doesn't start when it ends
        Assert.Equal(["/install", "/quiet", "/norestart"], FirstBoot.ArgumentsOf(SetupCatalog.Find("vc14-x64")!));
    }

    // ---------- the elevated run, with its steps replaced (nothing downloaded, checked or run on this PC) ----------

    sealed class Steps : IDisposable
    {
        readonly (Func<SetupApp, CancellationToken, Task<string>>, Func<SetupApp, string, string>, Func<SetupApp, string, string?>, Func<SetupApp, string, CancellationToken, Task<int?>>, Action<string, string?>) _saved =
            (FirstBoot.Fetch, FirstBoot.Check, FirstBoot.SignerOf, FirstBoot.Run, FirstBoot.Cleanup);
        public readonly List<string> Ran = [], Cleaned = [];
        public Steps(Func<string, string?> signer, Func<string, int?>? code = null, string? failFetch = null)
        {
            FirstBoot.Fetch = (app, _) => app.Id == failFetch ? throw new HttpRequestException("offline") : Task.FromResult($"file:{app.Id}");
            FirstBoot.Check = (app, file) => $"target:{app.Id}";
            FirstBoot.SignerOf = (app, _) => signer(app.Id);
            FirstBoot.Run = (app, _, _) => { Ran.Add(app.Id); return Task.FromResult<int?>(code?.Invoke(app.Id) ?? 0); };
            FirstBoot.Cleanup = (file, _) => Cleaned.Add(file);
        }
        public void Dispose() => (FirstBoot.Fetch, FirstBoot.Check, FirstBoot.SignerOf, FirstBoot.Run, FirstBoot.Cleanup) = _saved;
    }

    [Fact]
    public async Task AnInstallerWithoutThePublishersSignatureIsNotRun_TheNextOneStillIs_AndEveryInstallerIsDeleted()
    {
        using var steps = new Steps(id => id == "vc14-x64" ? null : "Microsoft Corporation");
        var code = await FirstBoot.ExecuteAsync(["vc14-x64", "vc14-x86"], CancellationToken.None);
        Assert.Equal(ElevatedJob.ExitPartial, code);
        Assert.Equal(["vc14-x86"], steps.Ran);
        Assert.Equal(["file:vc14-x64", "file:vc14-x86"], steps.Cleaned);
    }

    [Fact]
    public async Task AFailedDownloadDoesntStopTheRest()
    {
        using var steps = new Steps(_ => "Microsoft Corporation", failFetch: "vc14-x64");
        Assert.Equal(ElevatedJob.ExitPartial, await FirstBoot.ExecuteAsync(["vc14-x64", "firefox"], CancellationToken.None));
        Assert.Equal(["firefox"], steps.Ran);
        Assert.Equal(["file:firefox"], steps.Cleaned); // nothing was downloaded for the first
    }

    [Theory]
    [InlineData(0, ElevatedJob.ExitOk)]
    [InlineData(3010, ElevatedJob.ExitOk)]   // installed; a restart finishes it
    [InlineData(1638, ElevatedJob.ExitOk)]   // a newer version is already there
    [InlineData(1603, ElevatedJob.ExitPartial)]
    public async Task OnlyAnInstallerThatSaysItWorkedCountsAsDone(int installerCode, int expected)
    {
        using var steps = new Steps(_ => "Microsoft Corporation", _ => installerCode);
        Assert.Equal(expected, await FirstBoot.ExecuteAsync(["vc14-x64"], CancellationToken.None));
        Assert.Equal(["vc14-x64"], steps.Ran);
    }
}
