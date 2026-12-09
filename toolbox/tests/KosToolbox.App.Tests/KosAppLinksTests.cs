using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The sidebar's KOS Apps group: one entry per installed KOS app, each opening its exe in its folder under Program Files\KOS.</summary>
public sealed class KosAppLinksTests
{
    [Fact]
    public void TheKosAppsGroupOpensGovernorFirewallAndBuilder_EachFromItsOwnFolder()
    {
        // the equalizer is a tab of the Audio page since Phase 17, not an app of its own
        var links = MainViewModel.KosAppLinks();
        Assert.Equal(["app-governor", "app-firewall", "app-builder"], links.Select(l => l.Key));
        Assert.Equal(["governor/KosGovernor.exe", "firewall/KosFirewall.exe", "builder/KosBuilder.exe"], links.Select(l => $"{l.Folder}/{l.Exe}"));
        var builder = links[^1];
        Assert.Equal(Txt.AppBuilderLink, builder.Title);
        Assert.Equal(Txt.AppBuilderSubtitle, builder.Subtitle);
        Assert.False(string.IsNullOrEmpty(builder.Glyph));
        Assert.NotNull(builder.OpenCommand);
    }
}
