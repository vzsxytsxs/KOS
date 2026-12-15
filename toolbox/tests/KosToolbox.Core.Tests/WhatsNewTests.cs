using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>What's new's content: each area has its screenshot shipped in the Toolbox, the same changes in both languages, and the mark compares versions.</summary>
public sealed class WhatsNewTests
{
    static string AssetFolder() => Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "toolbox", "src", "KosToolbox", "Assets", "WhatsNew");

    [Fact]
    public void EveryAreaHasItsScreenshot_AndNoScreenshotIsLeftOver()
    {
        var keys = WhatsNew.Areas.Select(a => a.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        var files = Directory.GetFiles(AssetFolder(), "*.png").Select(Path.GetFileNameWithoutExtension).ToHashSet();
        Assert.Empty(keys.Where(k => !files.Contains(k))); // the window would show an empty frame
        Assert.Empty(files.Where(f => !keys.Contains(f!)));  // an image in the exe nothing shows
        // shipped as a WPF resource (the window loads it with a pack URI)
        Assert.Contains(@"<Resource Include=""Assets\WhatsNew\*.png"" />", File.ReadAllText(Path.Combine(AssetFolder(), "..", "..", "KosToolbox.csproj")));
    }

    [Fact]
    public void EachAreaHasTheSameNumberOfChangesInBothLanguages_NoneEmpty()
    {
        List<WhatsNew.Area> In(bool pt) { using var _ = UiLanguage.Use(pt); return WhatsNew.Areas.ToList(); }
        var en = In(false);
        var pt = In(true);
        Assert.Equal(en.Count, pt.Count);
        for (var i = 0; i < en.Count; i++)
        {
            Assert.Equal(en[i].Key, pt[i].Key);
            Assert.True(en[i].Items.Count >= 3, en[i].Key);
            Assert.Equal(en[i].Items.Count, pt[i].Items.Count);
            Assert.All(en[i].Items.Concat(pt[i].Items), item => Assert.False(string.IsNullOrWhiteSpace(item)));
            Assert.NotEqual(en[i].Text, pt[i].Text);
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("garbage", true)]
    [InlineData("4.0.0", true)]
    [InlineData(WhatsNew.Release, false)]
    [InlineData("9999.12.31", false)]
    public void IsNewFor(string? seen, bool expected) => Assert.Equal(expected, WhatsNew.IsNewFor(seen));
}
