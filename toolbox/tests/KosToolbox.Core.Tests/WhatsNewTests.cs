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

    /// <summary>
    /// Each screenshot (What's new's and the first-boot assistant's) is a real PNG of a useful size, and not a blank frame: its compressed pixel data
    /// is far larger than what one flat colour compresses to.
    /// </summary>
    [Fact]
    public void EveryScreenshotIsAPngOfAUsefulSize_NotABlankFrame()
    {
        var files = Directory.GetFiles(AssetFolder(), "*.png").Concat(Directory.GetFiles(Path.Combine(AssetFolder(), "..", "FirstBoot"), "*.png")).ToList();
        Assert.Equal(WhatsNew.Areas.Count + 3, files.Count); // one per area, three Start layouts
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            Assert.True(b.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }), f);
            int Be(int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
            var (w, h) = (Be(16), Be(20)); // IHDR
            Assert.True(w >= 400 && h >= 100 && w <= 2000 && h <= 1200, $"{Path.GetFileName(f)}: {w}x{h}");
            // bytes per 1000 pixels: one flat colour compresses to under 5, these screenshots (256 colours) to 14 or more
            Assert.True(b.Length * 1000L / ((long)w * h) >= 10, $"{Path.GetFileName(f)}: {b.Length} bytes for {w}x{h}, a blank frame?");
        }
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
