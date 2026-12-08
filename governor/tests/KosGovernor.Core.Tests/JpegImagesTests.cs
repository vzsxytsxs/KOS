using System.Buffers.Binary;
using System.IO.Compression;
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

    /// <summary>A .ico with a 16 x 16 and a side x side PNG frame (Windows reads PNG frames in .ico files; 256 is written as 0).</summary>
    string Ico(int side = 64)
    {
        var png = ImageFiles.Png(side, side, Gradient(side, side));
        var tiny = ImageFiles.Png(16, 16, Gradient(16, 16));
        var ico = new byte[6 + 2 * 16 + tiny.Length + png.Length];
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(2), 1);   // type: icon
        BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(4), 2);   // two frames, the small one first
        var offset = 6 + 2 * 16;
        foreach (var (frame, size, entry) in new[] { (tiny, 16, 6), (png, side, 22) })
        {
            ico[entry] = ico[entry + 1] = (byte)(size == 256 ? 0 : size);
            BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(entry + 4), 1);  // planes
            BinaryPrimitives.WriteInt16LittleEndian(ico.AsSpan(entry + 6), 32); // bits
            BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(entry + 8), frame.Length);
            BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(entry + 12), offset);
            frame.CopyTo(ico, offset);
            offset += frame.Length;
        }
        return Write($"game{side}.ico", ico);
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
    public void ForwardSlashesAreReadAsBackslashes()
    {
        Assert.Equal((240, 120), JpegSize(JpegImages.Cover(Png("slash.png", 600, 300).Replace('\\', '/'), null)));
        Assert.Equal((64, 64), JpegSize(JpegImages.Cover(null, Ico().Replace('\\', '/'))));
        Assert.Null(JpegImages.Cover("//127.0.0.1/c$/cover.png", "//127.0.0.1/c$/Windows/explorer.exe")); // still a UNC path
    }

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
    public void TheLargestIconFrameIsUsedWithoutAnImageNeverEnlarged()
    {
        Assert.Equal((64, 64), JpegSize(JpegImages.Cover(null, Ico(64))));
        Assert.Equal((32, 32), JpegSize(JpegImages.Cover(null, Ico(64), 32, 100)));
        Assert.Equal((240, 240), JpegSize(JpegImages.Cover(null, Ico(256))));   // a 256 frame (written as 0) fits the box
    }

    [Fact]
    public void AnImageThatDecodesTooLargeIsRefused()
    {
        // 7000 x 6000 (42 MP) of zero rows: about 120 KB on disk, so only the decoded-size cap refuses it.
        const int w = 7000, h = 6000;
        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var row = new byte[1 + w * 3];
            for (var y = 0; y < h; y++) zs.Write(row);
        }
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 2;
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        foreach (var (type, data) in new[] { ("IHDR", ihdr), ("IDAT", z.ToArray()), ("IEND", Array.Empty<byte>()) })
        {
            var typed = new byte[4 + data.Length];
            for (var i = 0; i < 4; i++) typed[i] = (byte)type[i];
            data.CopyTo(typed, 4);
            var len = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            png.Write(len);
            png.Write(typed);
            BinaryPrimitives.WriteUInt32BigEndian(len, ImageFiles.Crc32(typed));
            png.Write(len);
        }
        var file = Write("huge.png", png.ToArray());
        Assert.True(new FileInfo(file).Length < 1024 * 1024);
        Assert.Equal((64, 64), JpegSize(JpegImages.Cover(file, Ico())));
    }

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
        foreach (var image in images) Assert.Equal((64, 64), JpegSize(JpegImages.Cover(image, ico)));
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
        for (var i = 0; i < sizes.Length; i++) Assert.Equal(i % 2 == 0 ? (240, 120) : (64, 64), sizes[i]);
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
