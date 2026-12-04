using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosGovernor.Core;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>KOS Engine's screenshot files read back by Windows' own decoders (WIC, through WPF), not by the code that wrote them.</summary>
public sealed class ScreenshotFileTests
{
    static int[] Sample(int w, int h) =>
        Enumerable.Range(0, w * h).Select(i => unchecked((int)0xFF000000) | ((i * 37) & 0xFF) << 16 | ((i * 11) & 0xFF) << 8 | ((i * 101) & 0xFF)).ToArray();

    static int[] Decode(byte[] file)
    {
        var frame = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var px = new int[bgra.PixelWidth * bgra.PixelHeight];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return px;
    }

    [Theory]
    [InlineData("png")]
    [InlineData("bmp")]
    public void WindowsReadsBackTheSamePixels(string format)
    {
        const int w = 37, h = 23; // odd sizes: no row padding hides an off-by-one
        var px = Sample(w, h);
        var file = ImageFiles.Encode(format, w, h, px);
        var back = Decode(file);
        Assert.Equal(px.Length, back.Length);
        for (var i = 0; i < px.Length; i++) Assert.True((px[i] & 0xFFFFFF) == (back[i] & 0xFFFFFF), $"pixel {i}: {px[i]:X8} became {back[i]:X8}");
    }
}
