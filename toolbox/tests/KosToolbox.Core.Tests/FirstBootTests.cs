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
    [InlineData("chrome")]                     // a browser of the Install page that isn't pinned (Chocolatey)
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
    public void FirefoxAndLibreWolfInstallSilently_BraveWithItsOwnWindow_RuntimesWithTheirSwitches()
    {
        Assert.Equal(["/S"], FirstBoot.ArgumentsOf(SetupCatalog.Find("firefox")!));
        Assert.Equal(["/S"], FirstBoot.ArgumentsOf(SetupCatalog.Find("librewolf")!));
        Assert.Empty(FirstBoot.ArgumentsOf(SetupCatalog.Find("brave")!));
        Assert.Equal(["/install", "/quiet", "/norestart"], FirstBoot.ArgumentsOf(SetupCatalog.Find("vc14-x64")!));
    }
}
