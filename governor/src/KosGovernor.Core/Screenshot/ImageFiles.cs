using System.Buffers.Binary;
using System.IO.Compression;

namespace KosGovernor.Core;

/// <summary>
/// Screenshot files from 32-bit BGRA pixels (top row first), with no COM (WIC isn't usable in the Native AOT engine): PNG (RGB, 8 bits,
/// zlib from the runtime) and BMP; and the DIB the clipboard takes.
/// </summary>
public static class ImageFiles
{
    public static byte[] Encode(string format, int width, int height, ReadOnlySpan<int> bgra) =>
        format == "bmp" ? Bmp(width, height, bgra) : Png(width, height, bgra);

    public static byte[] Png(int width, int height, ReadOnlySpan<int> bgra)
    {
        Check(width, height, bgra);
        var raw = new byte[height * (1 + width * 3)];
        for (int y = 0, o = 0; y < height; y++)
        {
            raw[o++] = 0; // filter: none
            foreach (var p in bgra.Slice(y * width, width)) { raw[o++] = (byte)(p >> 16); raw[o++] = (byte)(p >> 8); raw[o++] = (byte)p; }
        }
        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true)) zs.Write(raw);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; ihdr[9] = 2; // 8 bits, truecolor; compression, filter and interlace 0
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A 32-bit top-down BMP file.</summary>
    public static byte[] Bmp(int width, int height, ReadOnlySpan<int> bgra)
    {
        Check(width, height, bgra);
        var dib = Dib(width, height, bgra, topDown: true);
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 14 + 40);
        dib.CopyTo(file, 14);
        return file;
    }

    /// <summary>BITMAPINFOHEADER + 32-bit BI_RGB pixels; the clipboard's CF_DIB is bottom-up (what every program reads).</summary>
    public static byte[] Dib(int width, int height, ReadOnlySpan<int> bgra, bool topDown = false)
    {
        Check(width, height, bgra);
        var dib = new byte[40 + width * height * 4];
        var h = dib.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(h, 40);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], topDown ? -height : height);
        BinaryPrimitives.WriteInt16LittleEndian(h[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(h[14..], 32);
        BinaryPrimitives.WriteInt32LittleEndian(h[20..], width * height * 4);
        for (var y = 0; y < height; y++)
        {
            var row = bgra.Slice((topDown ? y : height - 1 - y) * width, width);
            var dst = h.Slice(40 + y * width * 4, width * 4);
            for (var x = 0; x < width; x++) BinaryPrimitives.WriteInt32LittleEndian(dst[(x * 4)..], row[x] | unchecked((int)0xFF000000));
        }
        return dib;
    }

    static void Check(int width, int height, ReadOnlySpan<int> bgra)
    {
        if (width <= 0 || height <= 0 || (long)width * height != bgra.Length) throw new ArgumentException("The image size doesn't match its pixels.");
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
        s.Write(b);
        var typed = new byte[4 + data.Length];
        for (var i = 0; i < 4; i++) typed[i] = (byte)type[i];
        data.CopyTo(typed, 4);
        s.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(b, Crc32(typed));
        s.Write(b);
    }

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
