using KosToolbox.Core.Catalog;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>KOS Start opens the toolbox on a page ("--page kos-state") or on a setting ("--item bluetooth"); anything else opens Home as usual.</summary>
public class OpenFromArgumentsTests
{
    static Task<OperationResult> NoApply(Tweak t, string option, CancellationToken ct, Action? started, bool confirmed) =>
        throw new InvalidOperationException("nothing is applied here");

    static TweakViewModel Card(string id) => new(KosCatalog.Tweaks.Single(t => t.Id == id), null, NoApply);

    static (IReadOnlyList<PageViewModel> Pages, TweakViewModel Bluetooth) Pages()
    {
        var bluetooth = Card("bluetooth");
        var windows = new CatalogPageViewModel("windows", "Windows", "", "", [Card("start-menu"), Card("kos-start-layout"), bluetooth]);
        var state = new CatalogPageViewModel("kos-state", "KOS state", "", "", [Card("windows-search")]);
        return ([new CatalogPageViewModel("home", "Home", "", "", []), windows, state], bluetooth);
    }

    [Fact]
    public void APage_ByItsKey()
    {
        var (pages, _) = Pages();
        var (page, tab) = MainViewModel.Target(pages, ["--page", "kos-state"]);
        Assert.Same(pages[2], page);
        Assert.Null(tab);
    }

    [Fact]
    public void ASetting_ItsPageAndTheTabThatHoldsIt()
    {
        var (pages, bluetooth) = Pages();
        var (page, tab) = MainViewModel.Target(pages, ["--item", "bluetooth"]);
        Assert.Same(pages[1], page);
        Assert.NotNull(tab);
        Assert.Contains(tab!.Groups, g => g.Items.Contains(bluetooth));
        Assert.Equal(bluetooth.Tweak.Tab, tab.Title);
    }

    [Theory]
    [InlineData("--page", "nothing")]
    [InlineData("--item", "nothing")]
    [InlineData("--tab", "kos-state")]
    [InlineData("--page")]
    [InlineData("--page", "kos-state", "extra")]
    [InlineData]
    public void AnythingElse_NamesNoPage(params string[] args)
    {
        var (pages, _) = Pages();
        Assert.Equal((null, null), MainViewModel.Target(pages, args));
    }
}
