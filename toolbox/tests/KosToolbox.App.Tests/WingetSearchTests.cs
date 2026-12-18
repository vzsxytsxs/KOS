using System.IO;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Install › More programs and the winget cards (Phase 21 item 2) without winget: where winget is and running it are seams, so nothing
/// is searched, shown or installed for real.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the Winget seams, the toasts' observer): one class at a time
public sealed class WingetSearchTests : IDisposable
{
    readonly Func<(string?, string?)> _locate = Winget.Locate;
    readonly Func<string> _settings = Winget.SettingsFile;
    readonly Func<string, string, TimeSpan, CancellationToken, Task<ProcessResult>> _run = Winget.Run;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-winget-app-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _calls = new();

    const string Search = "Name            Id                Version\n------------------------------------------\n" +
                          "Mozilla Firefox Mozilla.Firefox   162.0.1\nGoogle Chrome   Google.Chrome     159.0\nFoo Bar         Foo.Bar           1.2\n";
    const string Show = "Found Foo Bar [Foo.Bar]\nVersion: 1.2\nPublisher: Foo Inc\nLicense: MIT\nLicense Url: https://foo.example/LICENSE\n";

    public WingetSearchTests()
    {
        Directory.CreateDirectory(_dir);
        Winget.SettingsFile = () => Path.Combine(_dir, "settings.json");
        Winget.Locate = () => (@"C:\x\winget.exe", null);
        Winget.Run = (_, args, _, _) =>
        {
            _calls.Add(args);
            return Task.FromResult(new ProcessResult(0, args.StartsWith("search", StringComparison.Ordinal) ? Search : Show, false));
        };
    }

    public void Dispose()
    {
        Winget.Locate = _locate; Winget.SettingsFile = _settings; Winget.Run = _run;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* a temp folder left behind is harmless */ }
    }

    [Fact]
    public async Task AProgramInTheKosList_ShowsThroughIt_AnotherNeedsItsDetailsBeforeInstall()
    {
        var page = new SetupPageViewModel();
        page.SelectTab("winget");
        Assert.True(page.ShowWinget);
        var w = page.Winget;
        Assert.False(w.SearchCommand.CanExecute(null));          // nothing typed
        w.Query = "browser";
        await w.SearchAsync();
        Assert.Equal(Txt.WingetResults(3), w.Status);
        Assert.False(w.IsError);
        var (firefox, chrome, foo) = (w.Rows[0], w.Rows[1], w.Rows[2]);

        // pinned (Firefox) or a winget card (Chrome): both show through their card, never installed from here
        Assert.Equal(("firefox", "chrome"), (firefox.InList!.Id, chrome.InList!.Id));
        foreach (var row in new[] { firefox, chrome })
        {
            Assert.False(row.CanInstall);
            Assert.False(row.CanLoad);
            Assert.False(w.InstallCommand.CanExecute(row));
            Assert.False(w.DetailsCommand.CanExecute(row));
        }
        w.ShowInListCommand.Execute(firefox);
        Assert.True(page.ShowApps);
        Assert.Equal("Mozilla Firefox", page.SearchText);

        // not in the list: no Install until "winget show" gave its license
        Assert.Null(foo.InList);
        Assert.False(foo.CanInstall);
        Assert.False(w.InstallCommand.CanExecute(foo));
        Assert.Equal(Winget.ManifestUrl("Foo.Bar"), foo.LicenseUrl);
        Assert.True(w.DetailsCommand.CanExecute(foo));
        await w.DetailsAsync(foo);
        Assert.Equal(Winget.ShowArgs("Foo.Bar"), _calls[^1]);
        Assert.Equal(Txt.WingetDetailsLine("Foo Inc", "1.2", "MIT"), foo.DetailsText);
        Assert.Equal("https://foo.example/LICENSE", foo.LicenseUrl);
        Assert.True(foo.CanInstall);
        Assert.True(w.InstallCommand.CanExecute(foo));
        Assert.DoesNotContain(_calls, c => c.StartsWith("install", StringComparison.Ordinal)); // nothing installed by a search or details
    }

    [Fact]
    public async Task WhyTheSearchCantRun_IsShown()
    {
        var page = new SetupPageViewModel();
        Winget.Locate = () => (null, Txt.WingetAppxOff);
        page.Winget.Query = "notepad";
        await page.Winget.SearchAsync();
        Assert.Equal(Txt.WingetAppxOff, page.Winget.Status);
        Assert.True(page.Winget.IsError);
        Assert.Empty(page.Winget.Rows);
        Winget.Locate = () => (@"C:\x\winget.exe", null);
        Winget.Run = (_, _, _, _) => Task.FromResult(new ProcessResult(unchecked((int)0x80072EFD), "", false));
        await page.Winget.SearchAsync();
        Assert.Equal(Txt.WingetNoNetwork, page.Winget.Status);
    }

    [Fact]
    public void WingetCards_SayWhereTheyComeFrom_AndLinkTheirLicense()
    {
        var page = new SetupPageViewModel();
        var cards = page.Categories.SelectMany(c => c.Apps).SelectMany(a => a.Variants.Prepend(a)).ToList();
        var chrome = cards.Single(a => a.App.Id == "chrome");
        Assert.True(chrome.IsWinget);
        Assert.True(chrome.CanSelect);                            // installed from the bar, after the click, like the others
        Assert.Equal(("https://www.google.com/chrome/terms/", Txt.WingetLicense), (chrome.WingetLink, chrome.WingetLinkText));
        var gog = cards.Single(a => a.App.Id == "gog");           // its manifest names no license page: its manifests instead
        Assert.Equal((Winget.ManifestUrl("GOG.Galaxy"), Txt.WingetPackagePage), (gog.WingetLink, gog.WingetLinkText));
        var firefox = cards.Single(a => a.App.Id == "firefox");  // pinned: its id only matches search results
        Assert.False(firefox.IsWinget);
        Assert.Null(firefox.WingetLink);
        Assert.True(page.OpenLinkCommand.CanExecute(chrome.WingetLink));
        Assert.False(page.OpenLinkCommand.CanExecute(null));
    }
}
