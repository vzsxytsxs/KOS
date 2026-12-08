using System.Buffers.Binary;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The phone's JPEGs (GDI+): a cover from a PNG or the icon fallback, fitted in the box and never enlarged, the byte cap, the file checks
/// (missing, corrupt, over 4 MB, not a local drive path) and the screenshot's pixels. Sizes are read from the JPEG's SOF marker.
/// </summary>
public sealed class JpegImagesTests : IDisposable
{
    readonly string _dir = Path.Combine(TestSandbox.Root, "jpeg-" + Guid.NewGuid().ToString("N"));
    public JpegImagesTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: TestSandbox removes the root at exit */ } }

    static int[] Gradient(int w, int h)
    {
        var px = new int[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++) px[y * w + x] = (x * 255 / w << 16) | (y * 255 / h << 8) | 0x40;
        return px;
    }

    static int[] Noise(int w, int h, int seed = 7)
    {
        var r = new Random(seed);
        var px = new int[w * h];
        for (var i = 0; i < px.Length; i++) px[i] = r.Next(0x1000000);
        return px;
    }

    string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    string Png(string name, int w, int h, int[]? px = null) => Write(name, ImageFiles.Png(w, h, px ?? Gradient(w, h)));

    /// <summary>A .ico with one 64 x 64 PNG frame (Windows reads PNG frames in .ico files).</summary>
    string Ico()
    {
        var png = ImageFiles.Png(64, 64, Gradient(64, 64));
        var ico = new byte[22 + png.Length];
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(2), 1);   // type: icon
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(4), 1);   // one frame
        ico[6] = 64; ico[7] = 64;
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(10), 1);  // planes
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(12), 32); // bits
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(14), png.Length);
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(18), 22);
        png.CopyTo(ico, 22);
        return Write("game.ico", ico);
    }

    /// <summary>Width and height from the first SOF0/SOF2 segment, walking the segments by their lengths; asserts SOI first and EOI last.</summary>
    static (int Width, int Height) JpegSize(byte[]? jpeg)
    {
        Assert.NotNull(jpeg);
        Assert.True(jpeg!.Length > 4 && jpeg[0] == 0xFF && jpeg[1] == 0xD8 && jpeg[^2] == 0xFF && jpeg[^1] == 0xD9, "not a whole JPEG");
        for (var i = 2; i + 9 < jpeg.Length;)
        {
            Assert.Equal(0xFF, jpeg[i]);
            var marker = jpeg[i + 1];
            if (marker is 0xC0 or 0xC2) return (BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(i + 7)), BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(i + 5)));
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(i + 2));
        }
        Assert.Fail("no SOF marker");
        return default;
    }

    // ---------- covers ----------

    [Fact]
    public void AWidePngIsScaledDownToTheBoxKeepingItsAspect() =>
        Assert.Equal((240, 120), JpegSize(JpegImages.Cover(Png("wide.png", 600, 300), null)));

    [Fact]
    public void ATallPngFitsTheBoxHeight() =>
        Assert.Equal((120, 360), JpegSize(JpegImages.Cover(Png("tall.png", 300, 900), null)));

    [Fact]
    public void ASmallImageIsNotScaledUp() =>
        Assert.Equal((100, 50), JpegSize(JpegImages.Cover(Png("small.png", 100, 50), Ico())));

    [Fact]
    public void AJpegFileIsReadToo()
    {
        var jpeg = JpegImages.Cover(Png("source.png", 600, 900), null, 600, 900)!;
        Assert.Equal((600, 900), JpegSize(jpeg));
        Assert.Equal((200, 300), JpegSize(JpegImages.Cover(Write("cover.jpg", jpeg), null, 200, 400)));
    }

    [Fact]
    public void TheIconIsUsedWithoutAnImage() =>
        Assert.Equal((240, 240), JpegSize(JpegImages.Cover(null, Ico())));

    [Fact]
    public void AMissingCorruptOversizedOrForeignImageFallsBackToTheIcon()
    {
        var ico = Ico();
        var big = Png("big.png", 1500, 1000, Noise(1500, 1000)); // a real wide PNG over 4 MB: only the size check refuses it
        Assert.True(new FileInfo(big).Length > 4 * 1024 * 1024);
        var notPng = Write("broken.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8]);
        var junk = Write("junk.jpg", Enumerable.Repeat((byte)0x42, 4096).ToArray());
        var bmpExtension = Png("cover.bmp", 600, 300);
        var bmpInside = Write("bmp-inside.png", ImageFiles.Bmp(600, 300, Gradient(600, 300))); // GDI+ would decode it: only JPEG and PNG content is read
        var host = Write("host.txt", [1]);
        File.WriteAllBytes(host + ":cover.png", ImageFiles.Png(600, 300, Gradient(600, 300))); // a real PNG in an NTFS stream
        var link = Path.Combine(_dir, "link.png");
        File.CreateSymbolicLink(link, Png("target.png", 600, 300));                            // CI runs as admin; this PC has developer mode
        string[] images = [Path.Combine(_dir, "missing.png"), notPng, junk, big, bmpExtension, bmpInside, @"\\127.0.0.1\c$\cover.png", "relative.png",
            host + ":cover.png", link];
        foreach (var image in images) Assert.Equal((240, 240), JpegSize(JpegImages.Cover(image, ico)));
    }

    [Fact]
    public void NoImageAndNoIconIsNull()
    {
        var fakeExe = Write("game.exe", Enumerable.Repeat((byte)0, 2048).ToArray());
        Assert.Null(JpegImages.Cover(null, null));
        Assert.Null(JpegImages.Cover(Path.Combine(_dir, "missing.png"), Path.Combine(_dir, "missing.exe")));
        Assert.Null(JpegImages.Cover(null, fakeExe));                                    // no icon inside
        Assert.Null(JpegImages.Cover(null, @"\\127.0.0.1\c$\Windows\explorer.exe"));     // not a local drive path: never opened
        Assert.Null(JpegImages.Cover(null, Write("icon.png", File.ReadAllBytes(Ico()))));  // an icon inside, but only .exe and .ico are asked
        Assert.Null(JpegImages.Cover(Png("p.png", 10, 10), null, 0, 100));
        Assert.Null(JpegImages.Cover(Png("q.png", 10, 10), null, 100, 100, 0));
    }

    [Fact]
    public void TheByteCapHoldsByLoweringQualityThenSize()
    {
        var noisy = Png("noisy.png", 240, 360, Noise(240, 360));
        var full = JpegImages.Cover(noisy, null, maxBytes: 1024 * 1024)!;
        Assert.Equal((240, 360), JpegSize(full));
        var lower = JpegImages.Cover(noisy, null, maxBytes: full.Length - 1)!;                 // quality first: same size, fewer bytes
        Assert.Equal((240, 360), JpegSize(lower));
        Assert.True(lower.Length < full.Length);
        var tiny = JpegImages.Cover(noisy, null, maxBytes: 4000)!;                             // then smaller
        Assert.True(tiny.Length <= 4000, $"{tiny.Length} bytes");
        var (w, h) = JpegSize(tiny);
        Assert.True(w < 240 && h < 360 && Math.Abs(w * 3 - h * 2) <= 3, $"{w}x{h}");
        Assert.Null(JpegImages.Cover(noisy, null, maxBytes: 100));                            // below a JPEG's own headers: nothing
    }

    [Fact]
    public void CoversCanBeMadeFromSeveralThreads()
    {
        var png = Png("shared.png", 600, 300);
        var ico = Ico();
        var sizes = new (int, int)[32];
        Parallel.For(0, sizes.Length, i => sizes[i] = JpegSize(i % 2 == 0 ? JpegImages.Cover(png, null) : JpegImages.Cover(null, ico)));
        for (var i = 0; i < sizes.Length; i++) Assert.Equal(i % 2 == 0 ? (240, 120) : (240, 240), sizes[i]);
    }

    // ---------- screenshots ----------

    [Fact]
    public void AScreenFrameIsScaledTo1600Wide()
    {
        var shot = JpegImages.FromPixels(Gradient(2560, 1440), 2560, 1440);
        Assert.NotNull(shot);
        Assert.Equal((1600, 900), (shot!.Value.Width, shot.Value.Height));
        Assert.Equal((1600, 900), JpegSize(shot.Value.Jpeg));
        Assert.True(shot.Value.Jpeg.Length <= 700 * 1024);
    }

    [Fact]
    public void BytePixelsWithAPaddedStrideWork()
    {
        const int w = 300, h = 200, stride = w * 4 + 16;
        var bytes = new byte[stride * h];
        var shot = JpegImages.FromPixels(bytes, w, h, stride);
        Assert.Equal((300, 200), (shot!.Value.Width, shot.Value.Height));
        Assert.Equal((300, 200), JpegSize(shot.Value.Jpeg));
        Assert.NotNull(JpegImages.FromPixels(bytes.AsSpan(0, stride * (h - 1) + w * 4), w, h, stride)); // the last row needs no padding
    }

    [Fact]
    public void BadPixelInputsAreNull()
    {
        const int w = 300, h = 200;
        var bytes = new byte[w * 4 * h];
        Assert.Null(JpegImages.FromPixels(bytes, w, h, w * 4 - 4));       // stride shorter than a row
        Assert.Null(JpegImages.FromPixels(bytes, w, h, w * 4 + 2));       // stride not a multiple of 4
        Assert.Null(JpegImages.FromPixels(bytes, w, h, -w * 4));
        Assert.Null(JpegImages.FromPixels(bytes.AsSpan(0, bytes.Length - 1), w, h, w * 4));
        Assert.Null(JpegImages.FromPixels(bytes, w, h, w * 8));           // the span is shorter than the stride says
        Assert.Null(JpegImages.FromPixels(bytes, 0, h, w * 4));
        Assert.Null(JpegImages.FromPixels(bytes, w, 0, w * 4));
        Assert.Null(JpegImages.FromPixels(bytes, w, h, w * 4, maxWidth: 0));
        Assert.Null(JpegImages.FromPixels(new int[w * h - 1], w, h));
        Assert.Null(JpegImages.FromPixels(new int[w * h], w, h, maxBytes: 0));
    }
}
