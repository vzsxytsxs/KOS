using KosToolbox.Core.Peripherals;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The color picker's math: HSV places the marks, the RGB is what's written, and every RGB survives the trip through HSV.</summary>
public class HsvTests
{
    [Fact]
    public void EveryRgbComesBackFromItsHsv()
    {
        for (var rgb = 0; rgb <= 0xFFFFFF; rgb++)
            if (Hsv.FromRgb(rgb).ToRgb() != rgb) Assert.Fail($"#{rgb:X6} came back as #{Hsv.FromRgb(rgb).ToRgb():X6}");
    }

    [Theory]
    [InlineData(0, 1, 1, 0xFF0000)]
    [InlineData(60, 1, 1, 0xFFFF00)]
    [InlineData(120, 1, 1, 0x00FF00)]
    [InlineData(180, 1, 1, 0x00FFFF)]
    [InlineData(240, 1, 1, 0x0000FF)]
    [InlineData(300, 1, 1, 0xFF00FF)]
    [InlineData(360, 1, 1, 0xFF0000)]   // the hue wraps
    [InlineData(-60, 1, 1, 0xFF00FF)]
    [InlineData(30, 1, 1, 0xFF8000)]
    [InlineData(200, 0, 1, 0xFFFFFF)]   // no saturation: white whatever the hue
    [InlineData(200, 1, 0, 0x000000)]   // no value: black
    [InlineData(0, 0, 0.5, 0x808080)]
    [InlineData(210, 0.5, 0.8, 0x6699CC)]
    [InlineData(90, 2, -1, 0x000000)]   // out of range: clamped
    public void HsvToRgb(double h, double s, double v, int rgb) => Assert.Equal(rgb, new Hsv(h, s, v).ToRgb());

    [Fact]
    public void RgbToHsv()
    {
        Assert.Equal(new Hsv(210, 0.5, 0.8), Round(Hsv.FromRgb(0x6699CC)));
        Assert.Equal(new Hsv(300, 1, 1), Round(Hsv.FromRgb(0xFF00FF)));  // red max with blue over green: the hue is not negative
        Assert.Equal(new Hsv(120, 1, 1), Round(Hsv.FromRgb(0x00FF00)));
        Assert.Equal(new Hsv(240, 1, 1), Round(Hsv.FromRgb(0x0000FF)));
    }

    [Fact]
    public void GreyKeepsTheHueAndBlackTheSaturationToo()
    {
        var was = new Hsv(200, 0.7, 0.9);
        Assert.Equal(new Hsv(200, 0, 0.6), Round(Hsv.FromRgb(0x999999, was)));
        Assert.Equal(new Hsv(200, 0.7, 0), Hsv.FromRgb(0x000000, was));
        Assert.Equal(new Hsv(0, 0, 0), Hsv.FromRgb(0x000000));
        Assert.Equal(new Hsv(210, 0.5, 0.8), Round(Hsv.FromRgb(0x6699CC, was))); // a color has its own hue
    }

    [Theory]
    [InlineData("#00FF7f", 0x00FF7F)]
    [InlineData("00ff7f", 0x00FF7F)]
    [InlineData("  #FFFFFF ", 0xFFFFFF)]
    [InlineData("#000000", 0)]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("#FFF", null)]
    [InlineData("#FFFFFFF", null)]
    [InlineData("#GG0000", null)]
    [InlineData("#-12345", null)]
    [InlineData("#+12345", null)]
    [InlineData("# 12345", null)]
    [InlineData("##123456", 0x123456)]  // the # is trimmed, however many
    public void Hex(string? text, int? rgb) => Assert.Equal(rgb, Hsv.ParseHex(text));

    [Fact]
    public void HexText() => Assert.Equal(["#00FF7F", "#000000", "#123456"], new[] { 0x00FF7F, 0, 0x7F123456 }.Select(Hsv.Hex));

    static Hsv Round(Hsv c) => new(Math.Round(c.H, 6), Math.Round(c.S, 6), Math.Round(c.V, 6));
}
