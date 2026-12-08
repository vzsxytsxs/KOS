using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// Small JPEGs for the phone (game covers, screenshots) through the GDI+ flat API: plain P/Invoke, no WIC, no COM interop types (the engine is
/// Native AOT). The only COM call, IStream::Seek, goes through the vtable by hand. One lock around each whole operation.
/// </summary>
public static class JpegImages
{
    const long MaxFileBytes = 4 * 1024 * 1024;
    const long MaxDecodedPixels = 40_000_000; // a 4 MB PNG can claim far more; refused before anything is drawn
    const int IconSize = 256; // an icon's side when its frames can't be read
    const uint Background = 0xFF202020; // what transparent pixels (PNG alpha, icon edges) become: the phone's dark card
    static readonly int[] Qualities = [85, 72, 58, 45];
    static readonly object Gate = new();
    static bool _started, _startFailed;

    /// A game's cover for the phone: from imageFile (.jpg/.jpeg/.png, a local file of at most 4 MB) when it decodes, else the icon of
    /// iconSource (an .exe or .ico file: its largest icon); scaled down (never up) to fit maxWidth x maxHeight keeping the aspect ratio,
    /// JPEG of at most maxBytes (quality lowered step by step, then smaller if still too big). Null when neither gives an image.
    public static byte[]? Cover(string? imageFile, string? iconSource, int maxWidth = 240, int maxHeight = 360, int maxBytes = 48 * 1024)
    {
        if (maxWidth <= 0 || maxHeight <= 0 || maxBytes <= 0) return null;
        var bytes = ReadImageFile(imageFile);
        var icon = LocalFile(iconSource, ".exe", ".ico");
        if (bytes == null && icon == null) return null;
        lock (Gate)
        {
            if (!Start()) return null;
            return (bytes != null ? FromBytes(bytes, maxWidth, maxHeight, maxBytes) : null)?.Jpeg
                ?? (icon != null ? FromIcon(icon, maxWidth, maxHeight, maxBytes)?.Jpeg : null);
        }
    }

    /// A screenshot for the phone: 32-bit BGRA pixels (top-down rows, stride bytes per row) scaled down to at most maxWidth wide,
    /// JPEG of at most maxBytes the same way. Null when it can't be made.
    public static unsafe (byte[] Jpeg, int Width, int Height)? FromPixels(ReadOnlySpan<byte> bgra, int width, int height, int stride, int maxWidth = 1600, int maxBytes = 700 * 1024)
    {
        if (width <= 0 || height <= 0 || maxWidth <= 0 || maxBytes <= 0 || stride % 4 != 0 || stride < (long)width * 4
            || bgra.Length < (long)stride * (height - 1) + (long)width * 4) return null;
        lock (Gate)
        {
            if (!Start()) return null;
            fixed (byte* p = bgra)
            {
                // The bitmap borrows the pinned pixels: used and disposed inside this block. 32bppRGB: the screenshot's alpha byte isn't set.
                if (GdipCreateBitmapFromScan0(width, height, stride, PixelFormat32bppRGB, (IntPtr)p, out var src) != 0) return null;
                try { return Encode(src, width, height, maxWidth, int.MaxValue, maxBytes); }
                finally { GdipDisposeImage(src); }
            }
        }
    }

    /// <summary>The screenshot code's pixels (<see cref="ImageFiles"/>: one int per pixel, 0x00RRGGBB, width * height of them).</summary>
    public static (byte[] Jpeg, int Width, int Height)? FromPixels(ReadOnlySpan<int> bgra, int width, int height, int maxWidth = 1600, int maxBytes = 700 * 1024) =>
        width > 0 && height > 0 && (long)width * height == bgra.Length
            ? FromPixels(MemoryMarshal.AsBytes(bgra), width, height, width * 4, maxWidth, maxBytes) : null;

    // ---------- inputs ----------

    /// <summary>
    /// The path (with / as \) when it is on a local drive letter (no UNC, no device or stream syntax), has one of the extensions, exists and
    /// isn't a reparse point; null otherwise.
    /// </summary>
    static string? LocalFile(string? path, params string[] extensions)
    {
        path = path?.Replace('/', '\\');
        if (string.IsNullOrEmpty(path) || path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\'
            || path.IndexOf(':', 2) >= 0 || !extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return null;
        try
        {
            if (new DriveInfo(path[..1]).DriveType is not (DriveType.Fixed or DriveType.Removable)) return null;
            var info = new FileInfo(path);
            return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) ? path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; } // unreadable: no cover from it
    }

    /// <summary>The bytes of a local .jpg/.jpeg/.png of at most 4 MB that starts like a JPEG or a PNG; null otherwise.</summary>
    static byte[]? ReadImageFile(string? path)
    {
        path = LocalFile(path, ".jpg", ".jpeg", ".png");
        if (path == null) return null;
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (f.Length is < 8 or > MaxFileBytes) return null; // checked on the open handle, the one that is read
            var bytes = new byte[f.Length];
            f.ReadExactly(bytes);
            var png = bytes.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            var jpeg = bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
            return png || jpeg ? bytes : null; // GDI+ would also decode BMP, GIF, TIFF and metafiles: only the two formats a cover is
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } // gone or locked: the icon instead
    }

    // ---------- sources (called under Gate) ----------

    static (byte[] Jpeg, int Width, int Height)? FromBytes(byte[] bytes, int maxWidth, int maxHeight, int maxBytes)
    {
        var stream = StreamOf(bytes);
        if (stream == IntPtr.Zero) return null;
        try
        {
            if (GdipCreateBitmapFromStream(stream, out var src) != 0) return null;
            try
            {
                if (GdipGetImageWidth(src, out var w) != 0 || GdipGetImageHeight(src, out var h) != 0
                    || w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue || (long)w * h > MaxDecodedPixels) return null;
                return Encode(src, (int)w, (int)h, maxWidth, maxHeight, maxBytes);
            }
            finally { GdipDisposeImage(src); }
        }
        finally { Marshal.Release(stream); } // the bitmap reads the stream until disposed
    }

    /// <summary>The file's largest icon at its own size (never enlarged here), alpha-blended onto the background.</summary>
    static (byte[] Jpeg, int Width, int Height)? FromIcon(string file, int maxWidth, int maxHeight, int maxBytes)
    {
        var side = LargestIconSide(file);
        if (PrivateExtractIconsW(file, 0, side, side, out var icon, IntPtr.Zero, 1, 0) is 0 or uint.MaxValue || icon == IntPtr.Zero) return null;
        try
        {
            // DrawIconEx through the canvas's DC blends the icon's alpha; GdipCreateBitmapFromHICON drops it for 32-bit icons.
            var canvas = Canvas(side, side, out var g);
            if (canvas == IntPtr.Zero) return null;
            try
            {
                var drawn = false;
                if (GdipGetDC(g, out var dc) == 0)
                {
                    drawn = DrawIconEx(dc, 0, 0, icon, side, side, 0, IntPtr.Zero, DiNormal);
                    GdipReleaseDC(g, dc);
                }
                GdipDeleteGraphics(g);
                g = IntPtr.Zero;
                return drawn ? Encode(canvas, side, side, maxWidth, maxHeight, maxBytes) : null;
            }
            finally
            {
                if (g != IntPtr.Zero) GdipDeleteGraphics(g);
                GdipDisposeImage(canvas);
            }
        }
        finally { DestroyIcon(icon); }
    }

    /// <summary>
    /// The side of the largest frame of the file's first icon (the .ico's directory, or the .exe's first RT_GROUP_ICON: the icon
    /// PrivateExtractIcons takes at index 0); 256 when it can't be read (Windows then scales its best frame).
    /// </summary>
    static unsafe int LargestIconSide(string file)
    {
        try
        {
            if (file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                var head = new byte[6 + 16 * 64];
                return Largest(head.AsSpan(0, f.ReadAtLeast(head, head.Length, throwOnEndOfStream: false)), 16);
            }
            var module = LoadLibraryExW(file, IntPtr.Zero, LoadLibraryAsDatafile | LoadLibraryAsImageResource);
            if (module == IntPtr.Zero) return IconSize;
            try
            {
                var side = 0;
                EnumResourceNamesW(module, RtGroupIcon, &FirstGroup, (IntPtr)(&side));
                return side > 0 ? side : IconSize;
            }
            finally { FreeLibrary(module); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return IconSize; } // unreadable header: Windows' pick
    }

    /// <summary>ICONDIR / GRPICONDIR: reserved, type 1, count, then entries (16 bytes in a file, 14 in a resource) that start with width, height (0 = 256).</summary>
    static int Largest(ReadOnlySpan<byte> dir, int entrySize)
    {
        if (dir.Length < 6 || dir[2] != 1 || dir[3] != 0) return IconSize;
        var side = 0;
        for (var i = 0; i < (dir[4] | dir[5] << 8) && 6 + (i + 1) * entrySize <= dir.Length; i++)
        {
            int w = dir[6 + i * entrySize], h = dir[7 + i * entrySize];
            side = Math.Max(side, Math.Max(w == 0 ? 256 : w, h == 0 ? 256 : h));
        }
        return side > 0 ? side : IconSize;
    }

    [UnmanagedCallersOnly]
    static unsafe int FirstGroup(IntPtr module, IntPtr type, IntPtr name, IntPtr state)
    {
        var info = FindResourceW(module, name, RtGroupIcon);
        var data = info == IntPtr.Zero ? IntPtr.Zero : LoadResource(module, info);
        var bytes = data == IntPtr.Zero ? IntPtr.Zero : LockResource(data);
        if (bytes != IntPtr.Zero) *(int*)state = Largest(new ReadOnlySpan<byte>((void*)bytes, (int)SizeofResource(module, info)), 14);
        return 0; // stop: only the first group
    }

    // ---------- scale and encode (called under Gate) ----------

    /// <summary>Fits the source in the box (never larger), then JPEG at falling quality, then smaller, until it fits in maxBytes.</summary>
    static (byte[] Jpeg, int Width, int Height)? Encode(IntPtr src, int srcWidth, int srcHeight, int maxWidth, int maxHeight, int maxBytes)
    {
        var scale = Math.Min(1.0, Math.Min((double)maxWidth / srcWidth, (double)maxHeight / srcHeight));
        for (var attempt = 0; attempt < 12; attempt++, scale *= 0.75)
        {
            int w = Math.Clamp((int)Math.Round(srcWidth * scale), 1, maxWidth), h = Math.Clamp((int)Math.Round(srcHeight * scale), 1, maxHeight);
            var bmp = Scaled(src, srcWidth, srcHeight, w, h);
            if (bmp == IntPtr.Zero) return null;
            try
            {
                foreach (var q in Qualities)
                {
                    var jpeg = Save(bmp, q);
                    if (jpeg == null) return null;
                    if (jpeg.Length <= maxBytes) return (jpeg, w, h);
                }
            }
            finally { GdipDisposeImage(bmp); }
            if (w == 1 && h == 1) break;
        }
        return null;
    }

    /// <summary>A new 24-bit bitmap of w x h with the source drawn on the background (high-quality bicubic; edges mirrored, no dark fringe).</summary>
    static IntPtr Scaled(IntPtr src, int srcWidth, int srcHeight, int w, int h)
    {
        var dst = Canvas(w, h, out var g);
        if (dst == IntPtr.Zero) return IntPtr.Zero;
        var attributes = IntPtr.Zero;
        var ok = false;
        try
        {
            ok = GdipSetInterpolationMode(g, InterpolationModeHighQualityBicubic) == 0
                && GdipSetPixelOffsetMode(g, PixelOffsetModeHighQuality) == 0
                && GdipCreateImageAttributes(out attributes) == 0
                && GdipSetImageAttributesWrapMode(attributes, WrapModeTileFlipXY, 0, 0) == 0
                && GdipDrawImageRectRectI(g, src, 0, 0, w, h, 0, 0, srcWidth, srcHeight, UnitPixel, attributes, IntPtr.Zero, IntPtr.Zero) == 0;
        }
        finally
        {
            if (attributes != IntPtr.Zero) GdipDisposeImageAttributes(attributes);
            GdipDeleteGraphics(g);
            if (!ok) GdipDisposeImage(dst);
        }
        return ok ? dst : IntPtr.Zero;
    }

    /// <summary>A GDI+-owned 24-bit bitmap cleared to the background, and its graphics (the caller deletes both). Zero on failure.</summary>
    static IntPtr Canvas(int w, int h, out IntPtr g)
    {
        g = IntPtr.Zero;
        if (GdipCreateBitmapFromScan0(w, h, 0, PixelFormat24bppRGB, IntPtr.Zero, out var bmp) != 0) return IntPtr.Zero;
        if (GdipGetImageGraphicsContext(bmp, out g) == 0 && GdipGraphicsClear(g, Background) == 0) return bmp;
        if (g != IntPtr.Zero) GdipDeleteGraphics(g);
        g = IntPtr.Zero;
        GdipDisposeImage(bmp);
        return IntPtr.Zero;
    }

    static unsafe byte[]? Save(IntPtr bmp, int quality)
    {
        if (CreateStreamOnHGlobal(IntPtr.Zero, 1, out var stream) != 0) return null;
        try
        {
            var q = (uint)quality;
            var parameters = new EncoderParameters
            {
                Count = 1,
                Parameter = new EncoderParameter { Guid = EncoderQuality, NumberOfValues = 1, Type = EncoderParameterValueTypeLong, Value = (IntPtr)(&q) },
            };
            var clsid = JpegEncoder;
            if (GdipSaveImageToStream(bmp, stream, ref clsid, ref parameters) != 0) return null;
            // The HGLOBAL can be larger than what was written: the length is the stream's end (IStream::Seek, vtable slot 5).
            var seek = (delegate* unmanaged[Stdcall]<IntPtr, long, uint, ulong*, int>)(*(*(void***)stream + 5));
            ulong length;
            if (seek(stream, 0, StreamSeekEnd, &length) != 0 || length == 0 || length > int.MaxValue) return null;
            if (GetHGlobalFromStream(stream, out var hglobal) != 0 || (ulong)GlobalSize(hglobal) < length) return null;
            var data = GlobalLock(hglobal);
            if (data == IntPtr.Zero) return null;
            try
            {
                var bytes = new byte[(int)length];
                Marshal.Copy(data, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { GlobalUnlock(hglobal); }
        }
        finally { Marshal.Release(stream); }
    }

    /// <summary>A stream over a copy of the bytes (an HGLOBAL freed with the stream). Zero on failure.</summary>
    static IntPtr StreamOf(byte[] bytes)
    {
        var hglobal = GlobalAlloc(GmemMoveable, (UIntPtr)(uint)bytes.Length);
        if (hglobal == IntPtr.Zero) return IntPtr.Zero;
        var data = GlobalLock(hglobal);
        if (data == IntPtr.Zero) { GlobalFree(hglobal); return IntPtr.Zero; }
        Marshal.Copy(bytes, 0, data, bytes.Length);
        GlobalUnlock(hglobal);
        if (CreateStreamOnHGlobal(hglobal, 1, out var stream) == 0) return stream;
        GlobalFree(hglobal);
        return IntPtr.Zero;
    }

    /// <summary>GDI+ started once for the process (called under Gate), never shut down: the engine encodes for as long as it runs.</summary>
    static bool Start()
    {
        if (_started || _startFailed) return _started;
        try
        {
            var input = new GdiplusStartupInput { GdiplusVersion = 1 };
            _started = GdiplusStartup(out _, ref input, IntPtr.Zero) == 0;
        }
        catch (DllNotFoundException) { _started = false; } // no GDI+ (a stripped Server Core): no images, the phone shows placeholders
        _startFailed = !_started;
        return _started;
    }

    // ---------- GDI+ flat API, ole32, kernel32, user32 ----------

    const int PixelFormat24bppRGB = 0x00021808, PixelFormat32bppRGB = 0x00022009;
    const int InterpolationModeHighQualityBicubic = 7, PixelOffsetModeHighQuality = 2, WrapModeTileFlipXY = 3, UnitPixel = 2;
    const uint EncoderParameterValueTypeLong = 4, StreamSeekEnd = 2, GmemMoveable = 0x0002, DiNormal = 0x0003;
    static readonly Guid JpegEncoder = new("557CF401-1A04-11D3-9A73-0000F81EF32E");
    static readonly Guid EncoderQuality = new("1D5BE4B5-FA4A-452D-9CDD-5DB35105E7EB");

    [StructLayout(LayoutKind.Sequential)]
    struct GdiplusStartupInput { public uint GdiplusVersion; public IntPtr DebugEventCallback; public int SuppressBackgroundThread, SuppressExternalCodecs; }

    // Nested like the C header: the parameter (it holds a pointer) starts at offset 8 on x64, not 4.
    [StructLayout(LayoutKind.Sequential)]
    struct EncoderParameter { public Guid Guid; public uint NumberOfValues, Type; public IntPtr Value; }

    [StructLayout(LayoutKind.Sequential)]
    struct EncoderParameters { public uint Count; public EncoderParameter Parameter; }

    [DllImport("gdiplus.dll")] static extern int GdiplusStartup(out IntPtr token, ref GdiplusStartupInput input, IntPtr output);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromStream(IntPtr stream, out IntPtr bitmap);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, IntPtr scan0, out IntPtr bitmap);
    [DllImport("gdiplus.dll")] static extern int GdipGetImageWidth(IntPtr image, out uint width);
    [DllImport("gdiplus.dll")] static extern int GdipGetImageHeight(IntPtr image, out uint height);
    [DllImport("gdiplus.dll")] static extern int GdipDisposeImage(IntPtr image);
    [DllImport("gdiplus.dll")] static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteGraphics(IntPtr graphics);
    [DllImport("gdiplus.dll")] static extern int GdipGraphicsClear(IntPtr graphics, uint argb);
    [DllImport("gdiplus.dll")] static extern int GdipSetInterpolationMode(IntPtr graphics, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipSetPixelOffsetMode(IntPtr graphics, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipCreateImageAttributes(out IntPtr attributes);
    [DllImport("gdiplus.dll")] static extern int GdipSetImageAttributesWrapMode(IntPtr attributes, int wrap, uint argb, int clamp);
    [DllImport("gdiplus.dll")] static extern int GdipDisposeImageAttributes(IntPtr attributes);
    [DllImport("gdiplus.dll")]
    static extern int GdipDrawImageRectRectI(IntPtr graphics, IntPtr image, int dstX, int dstY, int dstWidth, int dstHeight,
        int srcX, int srcY, int srcWidth, int srcHeight, int srcUnit, IntPtr attributes, IntPtr callback, IntPtr callbackData);
    [DllImport("gdiplus.dll")] static extern int GdipGetDC(IntPtr graphics, out IntPtr hdc);
    [DllImport("gdiplus.dll")] static extern int GdipReleaseDC(IntPtr graphics, IntPtr hdc);
    [DllImport("gdiplus.dll")] static extern int GdipSaveImageToStream(IntPtr image, IntPtr stream, ref Guid encoder, ref EncoderParameters parameters);

    [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr hglobal, int deleteOnRelease, out IntPtr stream);
    [DllImport("ole32.dll")] static extern int GetHGlobalFromStream(IntPtr stream, out IntPtr hglobal);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr hglobal);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr hglobal);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr hglobal);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr hglobal);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIconsW(string file, int index, int cx, int cy, out IntPtr icon, IntPtr ids, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int cx, int cy, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    const uint LoadLibraryAsDatafile = 0x2, LoadLibraryAsImageResource = 0x20;
    static readonly IntPtr RtGroupIcon = 14;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll")]
    static extern unsafe bool EnumResourceNamesW(IntPtr module, IntPtr type, delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, int> callback, IntPtr state);
    [DllImport("kernel32.dll")] static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module, IntPtr info);
    [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
    [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr module, IntPtr info);
}
