using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosToolbox.Core.Phone;

namespace KosToolbox.ViewModels;

/// <summary>
/// The Stream Deck's icons, made on the PC (the phone gets a small PNG, never a file): a program's own icon, or a chosen image, drawn into
/// <see cref="Size"/> px and kept under <see cref="PhoneDeck.MaxIconBytes"/>.
/// </summary>
static class DeckIcons
{
    const int Size = 64;

    /// <summary>The program's first icon at 64 px as PNG (base64); null when it has none.</summary>
    public static string? FromProgram(string exe)
    {
        var icons = new IntPtr[1];
        if (PrivateExtractIcons(exe, 0, Size, Size, icons, null, 1, 0) != 1 || icons[0] == IntPtr.Zero) return null;
        try { return Png(Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(Size, Size))); }
        finally { DestroyIcon(icons[0]); }
    }

    /// <summary>A chosen image (PNG, JPEG, BMP, ICO) or program, fitted into 64 px; null when it can't be read.</summary>
    public static string? FromFile(string path)
    {
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return FromProgram(path);
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // the file isn't kept open
            image.UriSource = new Uri(path);
            image.EndInit();
            var scale = Math.Min((double)Size / image.PixelWidth, (double)Size / image.PixelHeight);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var (w, h) = (image.PixelWidth * scale, image.PixelHeight * scale);
                dc.DrawImage(image, new Rect((Size - w) / 2, (Size - h) / 2, w, h));
            }
            var target = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            return Png(target);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public static ImageSource? ToImage(string? icon)
    {
        if (icon is null || PhoneDeck.IconBytes(icon) is not { } bytes) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit();
        image.Freeze();
        return image;
    }

    static string? Png(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.Length <= PhoneDeck.MaxIconBytes ? Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length) : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[]? ids, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
}
