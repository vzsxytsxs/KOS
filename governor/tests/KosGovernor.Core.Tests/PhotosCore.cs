using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Photos' logic (shell\photos), through shell\bin\KosPhotosCore.dll, built by shell\build.cmd from the same sources the app
/// links (CI builds it before the tests). A missing DLL fails: it is never skipped. Also the picture files the tests need, made
/// here byte by byte or with Windows' own encoders: no photo is stored in the repository.
/// </summary>
static class PhotosCore
{
    static readonly string Dll = FindDll();

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "photos", "PhotosCore.h"))) return Path.Combine(dir.FullName, "shell", "bin", "KosPhotosCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static PhotosCore()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosPhotosCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosPhotosScan(IntPtr data, int size, char[] output, int length);
    [DllImport(D)] static extern int KosPhotosStrip(IntPtr data, int size, byte[] output, int capacity, out int outSize);
    [DllImport("kernel32")] static extern IntPtr VirtualAlloc(IntPtr address, nuint size, uint type, uint protect);
    [DllImport("kernel32")] static extern bool VirtualProtect(IntPtr address, nuint size, uint protect, out uint old);
    [DllImport("kernel32")] static extern bool VirtualFree(IntPtr address, nuint size, uint type);

    /// <summary>
    /// Calls with the file's bytes placed so that the byte after the last one is memory that can't be read: a read past the end of
    /// the file stops the whole test run instead of going unnoticed (a read past the end of an ordinary array usually finds something).
    /// </summary>
    static T AtEndOfMemory<T>(byte[] data, Func<IntPtr, T> call)
    {
        const int page = 4096, commitReserve = 0x3000, readWrite = 0x04, noAccess = 0x01, release = 0x8000;
        var size = (data.Length + page - 1) / page * page;
        var block = VirtualAlloc(IntPtr.Zero, (nuint)(size + page), commitReserve, readWrite);
        Assert.NotEqual(IntPtr.Zero, block);
        try
        {
            Assert.True(VirtualProtect(block + size, page, noAccess, out _));
            var at = block + size - data.Length;
            Marshal.Copy(data, 0, at, data.Length);
            return call(at);
        }
        finally { VirtualFree(block, 0, release); }
    }
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern int KosPhotosDrawMark(uint[] pixels, int width, int height, int tool, uint color, int[] xy, int count, float scale, string? text);
    [DllImport(D)] public static extern void KosPhotosLiveStroke(uint[] pixels, int width, int height, int tool, uint color, int[] xy, int count, float scale);
    [DllImport(D)] public static extern void KosPhotosHead(int fromX, int fromY, int tipX, int tipY, int side, int length, int[] output);
    [DllImport(D)] public static extern int KosPhotosThickness(int tool, float scale);
    /// <summary>Register.cpp against HKEY_CURRENT_USER\testKey (remove 0: register, 1: unregister). 1 when it worked.</summary>
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern int KosPhotosRegister(string testKey, string exe, string programs, int remove);
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern int KosPhotosVerb(string commandLine);
    [DllImport(D)] public static extern float KosPhotosMarkScale(int pictureWidth, int pictureHeight, int viewWidth, int viewHeight);
    [DllImport(D)] public static extern IntPtr KosPhotosCanvasNew(uint[] pixels, int width, int height);
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern void KosPhotosCanvasAdd(IntPtr canvas, int tool, uint color, int[] xy, int count, float scale, string? text);
    [DllImport(D)] public static extern int KosPhotosCanvasUndo(IntPtr canvas);
    [DllImport(D)] public static extern int KosPhotosCanvasMarks(IntPtr canvas);
    [DllImport(D)] public static extern void KosPhotosCanvasCopy(IntPtr canvas, uint[] pixels);
    [DllImport(D)] public static extern void KosPhotosCanvasFree(IntPtr canvas);
    [DllImport(D)] static extern int KosPhotosDecode(byte[] data, int size, int frame, uint[]? pixels, int capacity, int[] info);
    [DllImport(D)] public static extern int KosPhotosPreview(byte[] data, int size, int wantWidth, int wantHeight, int[] info);
    [DllImport(D)] public static extern int KosPhotosEncode(uint[] pixels, int width, int height, int alpha, int format, byte[]? profileFrom, int profileSize, byte[] output, int capacity);
    [DllImport(D)] public static extern int KosPhotosSaveFormat(int format, out int same);
    [DllImport(D)] public static extern int KosPhotosCompose(int orientation, int turns);
    [DllImport(D)] public static extern int KosPhotosOrient(uint[] pixels, int width, int height, int orientation, uint[] output, int[] outSize);
    [DllImport(D)] public static extern void KosPhotosOrientMatrix(int orientation, int width, int height, float[] m);
    [DllImport(D)] public static extern int KosPhotosAnimation(byte[] data, int size, int[] info, uint[]? delays, uint[]? pixels, int capacity);
    [DllImport(D)] public static extern void KosPhotosView(int what, float[] view, float[] args, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern int KosPhotosListed(string name);

    // the enums of PhotosCore.h
    public const int FJpeg = 1, FPng = 2, FGif = 3, FWebp = 4, FBmp = 5, FTiff = 6, FHeif = 7, FAvif = 8, FIco = 9;
    public const int SaveJpeg = 0, SavePng = 1, SaveBmp = 2, SaveTiff = 3;
    public const int StripOk = 0, StripNothing = 1, StripUnsupported = 2, StripDamaged = 3;
    public const int OpenOk = 0, OpenEmpty = 3, OpenNoCodec = 5, OpenDamaged = 6, OpenTooManyPixels = 7;
    public const int Pen = 1, Line = 2, Arrow = 3, Rectangle = 4, Marker = 5, Text = 6, Eraser = 7;

    // ---------- metadata ----------

    public sealed record Item(string Kind, bool Kept, long Bytes, string Value);
    public sealed record Report(string Format, string Support, int Orientation, int More, List<Item> Items)
    {
        public bool Removable => Support == "yes" && (More > 0 || Items.Any(i => !i.Kept));
        public IEnumerable<string> Kinds => Items.Select(i => i.Kind);
        public Item One(string kind) => Assert.Single(Items, i => i.Kind == kind);
    }

    [ThreadStatic] static char[]? _scan;

    public static Report Scan(byte[] data)
    {
        var buffer = _scan ??= new char[256 * 1024];
        var n = AtEndOfMemory(data, at => KosPhotosScan(at, data.Length, buffer, buffer.Length));
        Assert.True(n > 0, "the report didn't fit");
        var lines = new string(buffer, 0, n).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var head = lines[0].Split('|');
        var items = lines.Skip(1).Select(l => l.Split('|', 4)).Select(p => new Item(p[0], p[1] == "kept", long.Parse(p[2]), p[3])).ToList();
        return new Report(head[0], head[1], int.Parse(head[2]), int.Parse(head[3]), items);
    }

    public static (int Result, byte[] Bytes) Strip(byte[] data)
    {
        var output = new byte[data.Length + 64];
        var size = 0;
        var result = AtEndOfMemory(data, at => KosPhotosStrip(at, data.Length, output, output.Length, out size));
        Assert.NotEqual(-1, result);
        return (result, result == StripOk ? output[..size] : []);
    }

    /// <summary>Strips and holds the result to what every strip must give: accepted, nothing left to remove, the same orientation.</summary>
    public static byte[] StripOkay(byte[] data)
    {
        var before = Scan(data);
        var (result, bytes) = Strip(data);
        Assert.Equal(StripOk, result);
        var after = Scan(bytes);
        Assert.Equal("yes", after.Support);
        Assert.False(after.Removable, "left: " + string.Join(", ", after.Items.Where(i => !i.Kept).Select(i => i.Kind)));
        Assert.Equal(Math.Max(1, before.Orientation), Math.Max(1, after.Orientation));
        return bytes;
    }

    // ---------- pictures ----------

    /// <summary>Opaque pixels with no two neighbours alike (0xAARRGGBB), the same for the same seed.</summary>
    public static uint[] Noise(int width, int height, int seed = 1)
    {
        var random = new Random(seed);
        var px = new uint[width * height];
        for (var i = 0; i < px.Length; i++) px[i] = 0xFF000000u | (uint)random.Next(0x1000000);
        return px;
    }

    /// <summary>A smooth picture: what a JPEG keeps almost exactly.</summary>
    public static uint[] Gradient(int width, int height)
    {
        var px = new uint[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                px[y * width + x] = 0xFF000000u | (uint)(x * 255 / Math.Max(1, width - 1)) << 16 | (uint)(y * 255 / Math.Max(1, height - 1)) << 8 | 0x80;
        return px;
    }

    public static byte[] Encode(uint[] pixels, int width, int height, int format, bool alpha = false, byte[]? profileFrom = null)
    {
        var output = new byte[pixels.Length * 4 + (profileFrom?.Length ?? 0) + 64 * 1024];
        var n = KosPhotosEncode(pixels, width, height, alpha ? 1 : 0, format, profileFrom, profileFrom?.Length ?? 0, output, output.Length);
        Assert.True(n > 0, "encoding failed: " + n);
        return output[..n];
    }

    public sealed record Picture(int Error, int Width, int Height, int Frames, bool Alpha, uint[] Pixels);

    public static Picture Decode(byte[] data, int frame = 0)
    {
        var info = new int[4];
        var error = KosPhotosDecode(data, data.Length, frame, null, 0, info);
        var pixels = new uint[error == OpenOk ? info[0] * info[1] : 0];
        if (error == OpenOk) Assert.Equal(OpenOk, KosPhotosDecode(data, data.Length, frame, pixels, pixels.Length, info));
        return new Picture(error, info[0], info[1], info[2], info[3] != 0, pixels);
    }

    // ---------- JPEG ----------

    public static byte[] Segment(byte marker, params byte[][] payload)
    {
        var body = payload.SelectMany(p => p).ToArray();
        return [0xFF, marker, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2), .. body];
    }

    public static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    /// <summary>Where the first segment after JFIF's header starts (Windows' encoder writes that header first).</summary>
    public static int AfterJfif(byte[] jpeg)
    {
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, jpeg[..4]);
        Assert.Equal(Ascii("JFIF\0"), jpeg[6..11]);
        return 4 + (jpeg[4] << 8 | jpeg[5]);
    }

    public static byte[] Insert(byte[] file, int at, params byte[][] parts) => [.. file[..at], .. parts.SelectMany(p => p), .. file[at..]];

    public static byte[] ExifSegment(byte[] tiff) => Segment(0xE1, Ascii("Exif\0\0"), tiff);
    public static byte[] XmpSegment() => Segment(0xE1, Ascii("http://ns.adobe.com/xap/1.0/\0<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:Description dc:creator='Somebody'/></x:xmpmeta>"));
    public static byte[] IptcSegment() => Segment(0xED, Ascii("Photoshop 3.0\08BIM\x04\x04\0\0\0\0\0\x0E\x1C\x02\x50\0\x08Somebody\0"));
    public static byte[] Comment(string text) => Segment(0xFE, Ascii(text));

    // ---------- EXIF (a TIFF block) ----------

    public sealed record Field(int Tag, int Type, int Count, byte[] Data);

    public sealed class TiffWriter(bool little)
    {
        public byte[] U16(int v) => little ? [(byte)v, (byte)(v >> 8)] : [(byte)(v >> 8), (byte)v];
        public byte[] U32(long v) => little ? [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)] : [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
        public Field Text(int tag, string text) => new(tag, 2, text.Length + 1, [.. Ascii(text), 0]);
        public Field Short(int tag, int value) => new(tag, 3, 1, U16(value));
        public Field Long(int tag, long value) => new(tag, 4, 1, U32(value));
        public Field Rationals(int tag, params (int Num, int Den)[] values) => new(tag, 5, values.Length, values.SelectMany(v => U32(v.Num).Concat(U32(v.Den))).ToArray());

        static int Size(List<Field> ifd) => 2 + ifd.Count * 12 + 4 + ifd.Sum(f => f.Data.Length > 4 ? f.Data.Length + (f.Data.Length & 1) : 0);

        /// <summary>The block: the first directory, then (each when given) the EXIF one, the GPS one, the thumbnail's and the thumbnail.</summary>
        public byte[] Build(List<Field> first, List<Field>? exif = null, List<Field>? gps = null, byte[]? thumbnail = null)
        {
            first = [.. first];
            const int pointer = 12; // a pointer field adds one entry and no data
            var at = 8 + Size(first) + (exif is null ? 0 : pointer) + (gps is null ? 0 : pointer);
            int exifAt = at, gpsAt = exifAt + (exif is null ? 0 : Size(exif)), thumbAt = gpsAt + (gps is null ? 0 : Size(gps));
            if (exif is not null) first.Add(Long(0x8769, exifAt));
            if (gps is not null) first.Add(Long(0x8825, gpsAt));
            List<Field>? second = thumbnail is null ? null : [Long(0x0201, thumbAt + 2 + 2 * 12 + 4), Long(0x0202, thumbnail.Length)];
            var bytes = new List<byte>(little ? Ascii("II") : Ascii("MM"));
            bytes.AddRange(U16(42));
            bytes.AddRange(U32(8));
            Directory(bytes, first, second is null ? 0 : thumbAt);
            if (exif is not null) Directory(bytes, exif, 0);
            if (gps is not null) Directory(bytes, gps, 0);
            if (second is not null) { Directory(bytes, second, 0); bytes.AddRange(thumbnail!); }
            return [.. bytes];
        }

        void Directory(List<byte> bytes, List<Field> fields, int next)
        {
            fields = [.. fields.OrderBy(f => f.Tag)];
            var data = bytes.Count + 2 + fields.Count * 12 + 4;
            var tail = new List<byte>();
            bytes.AddRange(U16(fields.Count));
            foreach (var f in fields)
            {
                bytes.AddRange(U16(f.Tag)); bytes.AddRange(U16(f.Type)); bytes.AddRange(U32(f.Count));
                if (f.Data.Length <= 4) bytes.AddRange([.. f.Data, .. new byte[4 - f.Data.Length]]);
                else
                {
                    bytes.AddRange(U32(data + tail.Count));
                    tail.AddRange(f.Data);
                    if ((f.Data.Length & 1) != 0) tail.Add(0);
                }
            }
            bytes.AddRange(U32(next));
            bytes.AddRange(tail);
        }
    }

    /// <summary>What a phone writes: camera, dates, software, author, where the photo was taken and a small copy of it.</summary>
    public static byte[] PhoneExif(int orientation, bool little = true)
    {
        var t = new TiffWriter(little);
        var first = new List<Field> { t.Text(0x010F, "KOSCam"), t.Text(0x0110, "One"), t.Text(0x0131, "Firmware 1.2"), t.Text(0x0132, "2026:01:02 03:04:05"), t.Text(0x013B, "Somebody"), t.Text(0x8298, "All rights") };
        if (orientation > 0) first.Add(t.Short(0x0112, orientation));
        return t.Build(first,
            exif: [t.Text(0x9003, "2025:12:31 23:59:58")],
            gps: [t.Text(1, "S"), t.Rationals(2, (23, 1), (33, 1), (0, 1)), t.Text(3, "W"), t.Rationals(4, (46, 1), (38, 1), (0, 1))],
            thumbnail: new byte[300]);
    }

    /// <summary>The EXIF block Strip leaves: the orientation alone (the same bytes as OrientationExif in Meta.cpp, written out here).</summary>
    public static byte[] BareTiff(int orientation) => [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];

    // ---------- PNG ----------

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n => { var c = (uint)n; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; return c; }).ToArray();

    public static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in bytes) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return ~c;
    }

    public static byte[] Be32(long v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    public static byte[] Le32(long v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)];

    public static byte[] Chunk(string type, params byte[][] data)
    {
        byte[] body = [.. Ascii(type), .. data.SelectMany(d => d)];
        return [.. Be32(body.Length - 4), .. body, .. Be32(Crc(body))];
    }

    /// <summary>Where a PNG's chunk of this type starts.</summary>
    public static int ChunkAt(byte[] png, string type)
    {
        for (var pos = 8; pos + 12 <= png.Length; pos += 12 + (png[pos] << 24 | png[pos + 1] << 16 | png[pos + 2] << 8 | png[pos + 3]))
            if (Encoding.Latin1.GetString(png, pos + 4, 4) == type) return pos;
        throw new Xunit.Sdk.XunitException("no " + type + " chunk");
    }

    // ---------- GIF ----------

    public abstract record GifPart;
    /// <summary>One picture: palette indexes, its place on the canvas, how long it shows (hundredths), what happens after, the transparent index (-1: none).</summary>
    public sealed record GifFrame(int Left, int Top, int Width, int Height, byte[] Indexes, int Delay = 0, int Disposal = 0, int Transparent = -1) : GifPart;
    public sealed record GifComment(string Text) : GifPart;
    public sealed record GifApp(string Id, byte[] Data) : GifPart;

    /// <summary>A GIF with a global palette of four colors (0xRRGGBB).</summary>
    public static byte[] Gif(int width, int height, uint[] palette, params GifPart[] parts)
    {
        Assert.Equal(4, palette.Length);
        var b = new List<byte>(Ascii("GIF89a")) { (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0x81, 0, 0 };
        foreach (var c in palette) b.AddRange([(byte)(c >> 16), (byte)(c >> 8), (byte)c]);
        foreach (var part in parts)
            switch (part)
            {
                case GifComment c: b.AddRange([0x21, 0xFE, .. SubBlocks(Ascii(c.Text))]); break;
                case GifApp a: b.AddRange([0x21, 0xFF, 11, .. Ascii(a.Id), .. SubBlocks(a.Data)]); break;
                case GifFrame f:
                    b.AddRange([0x21, 0xF9, 4, (byte)(f.Disposal << 2 | (f.Transparent >= 0 ? 1 : 0)), (byte)f.Delay, (byte)(f.Delay >> 8), (byte)Math.Max(0, f.Transparent), 0]);
                    b.AddRange([0x2C, (byte)f.Left, (byte)(f.Left >> 8), (byte)f.Top, (byte)(f.Top >> 8), (byte)f.Width, (byte)(f.Width >> 8), (byte)f.Height, (byte)(f.Height >> 8), 0, 2]);
                    b.AddRange(SubBlocks(Lzw(f.Indexes)));
                    break;
            }
        b.Add(0x3B);
        return [.. b];
    }

    static byte[] SubBlocks(byte[] data)
    {
        var b = new List<byte>();
        for (var at = 0; at < data.Length; at += 255) { var n = Math.Min(255, data.Length - at); b.Add((byte)n); b.AddRange(data.AsSpan(at, n).ToArray()); }
        b.Add(0);
        return [.. b];
    }

    /// <summary>GIF's compression at its simplest: three-bit codes, the table cleared every two pixels so the codes never grow.</summary>
    static byte[] Lzw(byte[] indexes)
    {
        const int clear = 4, end = 5;
        var codes = new List<int> { clear };
        for (var i = 0; i < indexes.Length; i++) { if (i > 0 && i % 2 == 0) codes.Add(clear); codes.Add(indexes[i]); }
        codes.Add(end);
        var bytes = new byte[(codes.Count * 3 + 7) / 8];
        for (var i = 0; i < codes.Count; i++)
            for (var bit = 0; bit < 3; bit++)
                if ((codes[i] >> bit & 1) != 0) bytes[(i * 3 + bit) / 8] |= (byte)(1 << ((i * 3 + bit) % 8));
        return bytes;
    }

    // ---------- WebP ----------

    public static byte[] RiffChunk(string type, byte[] data) => [.. Ascii(type), .. Le32(data.Length), .. data, .. new byte[data.Length & 1]];

    public static byte[] Webp(params byte[][] chunks)
    {
        var body = chunks.SelectMany(c => c).ToArray();
        return [.. Ascii("RIFF"), .. Le32(body.Length + 4), .. Ascii("WEBP"), .. body];
    }

    /// <summary>The extended header: its flags (0x20 profile, 0x10 alpha, 0x08 EXIF, 0x04 XMP, 0x02 animation) and a 16 x 16 canvas.</summary>
    public static byte[] Vp8x(byte flags) => RiffChunk("VP8X", [flags, 0, 0, 0, 15, 0, 0, 15, 0, 0]);
}
