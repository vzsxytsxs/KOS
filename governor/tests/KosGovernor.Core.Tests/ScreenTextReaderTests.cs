using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The text reader end to end: the engine's side (<see cref="ScreenTextReader"/>) with the real shell\bin\ocr\KosOcr.exe, its library and
/// its models, built by shell\build.cmd (CI builds it before the tests). A missing one fails: it is never skipped. The pictures are drawn
/// here with Windows' own text.
/// </summary>
public sealed class ScreenTextReaderTests
{
    static readonly string Exe = FindExe();
    static readonly TimeSpan Long = TimeSpan.FromSeconds(90); // a busy CI runner

    static string FindExe([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "ocr", "KosOcr.cpp")))
                {
                    var exe = Path.Combine(dir.FullName, "shell", "bin", "ocr", "KosOcr.exe");
                    Assert.True(File.Exists(exe), $"{exe} is missing: run shell\\build.cmd first.");
                    return exe;
                }
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static string Read(int[] pixels, int width, int height) => ScreenTextReader.Read(Exe, pixels, width, height, Long, CancellationToken.None);

    [Fact]
    public void ReadsTheLinesInOrder_WithPortugueseAccents()
    {
        var p = Picture(700, 140, 0x202020, 0xFFFFFF, ("Às vezes a solução é mais fácil.", 20, 15), ("Restart required", 20, 55), ("Código do erro: 80070005", 20, 95));
        Assert.Equal("Às vezes a solução é mais fácil.\nRestart required\nCódigo do erro: 80070005", Read(p, 700, 140));
    }

    [Fact]
    public void TextSideBySide_IsOneLine_FromTheLeft()
    {
        // The right one a little higher: still the same line, and still second.
        Assert.Equal("Memory 16 GB\nProcessor 6 cores", Read(Picture(900, 110, 0xFFFFFF, 0, ("16 GB", 600, 17), ("Memory", 20, 20), ("Processor", 20, 65), ("6 cores", 600, 62)), 900, 110));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 4)]
    [InlineData(1, 900)]
    [InlineData(900, 1)]
    [InlineData(300, 200)]
    public void NoText_IsEmpty_AtAnySize(int width, int height) => Assert.Equal("", Read(Picture(width, height, 0x3050A0, 0), width, height));

    [Fact]
    public void AWholeScreen_IsReadInTiles_ALineAcrossThemToo()
    {
        // Two 4K monitors side by side is about the largest; this one is 4K, wider than several tiles.
        const string across = "The quick brown fox jumps over the lazy dog while the small gray cat sleeps on the warm window near the garden";
        var p = Picture(3840, 2160, 0xF3F3F3, 0x1A1A1A, ("Top left", 10, 10), (across, 500, 590), ("Bottom right", 3600, 2110));
        Assert.Equal($"Top left\n{across}\nBottom right", Read(p, 3840, 2160));
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(10, -1, 10)]
    [InlineData(10, 10, 99)]
    [InlineData(8000, 5001, 0)] // one row over the limit
    [InlineData(65536, 65536, 0)] // an int product would wrap to 0
    public void AWrongSize_IsRefused_BeforeAnythingStarts(int width, int height, int length)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ScreenTextReader.Read(@"C:\none\KosOcr.exe", new int[length], width, height, Long, CancellationToken.None));
        Assert.Contains($"{width} x {height}", ex.Message);
    }

    [Fact]
    public void OverItsTime_ItIsEnded()
    {
        var p = Picture(3840, 2160, 0xFFFFFF, 0, ("Something to read", 20, 20));
        var since = Stopwatch.StartNew();
        Assert.Throws<TimeoutException>(() => ScreenTextReader.Read(Exe, p, 3840, 2160, TimeSpan.FromMilliseconds(150), CancellationToken.None));
        Assert.True(since.Elapsed < TimeSpan.FromSeconds(8), $"it took {since.Elapsed}");
        NoneLeft();
    }

    [Fact]
    public void Cancelled_ItIsEnded_AndSaysCancelled()
    {
        var p = Picture(3840, 2160, 0xFFFFFF, 0, ("Something to read", 20, 20));
        using var cancel = new CancellationTokenSource(150);
        Assert.ThrowsAny<OperationCanceledException>(() => ScreenTextReader.Read(Exe, p, 3840, 2160, Long, cancel.Token));
        NoneLeft();
    }

    [Fact]
    public void WithoutItsLibrary_ItFails_AndNeverLooksLikeNoText()
    {
        var folder = Directory.CreateTempSubdirectory("kos-ocr-test-");
        try
        {
            var alone = Path.Combine(folder.FullName, "KosOcr.exe");
            File.Copy(Exe, alone);
            var ex = Assert.Throws<InvalidOperationException>(() => ScreenTextReader.Read(alone, Picture(100, 40, 0xFFFFFF, 0), 100, 40, Long, CancellationToken.None));
            Assert.Contains("couldn't read", ex.Message);
        }
        finally
        {
            for (var i = 0; ; i++) // the exe is free a moment after its process ends
                try { folder.Delete(true); break; }
                catch (Exception e) when (i < 40 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(50); }
        }
    }

    /// <summary>Closing the job ends the process at once, but Windows may list it for a moment more.</summary>
    static void NoneLeft() => Assert.True(SpinWait.SpinUntil(() =>
    {
        var left = Process.GetProcessesByName("KosOcr");
        foreach (var p in left) p.Dispose();
        return left.Length == 0;
    }, 3000), "KosOcr.exe is still running");

    /// <summary>A picture with text drawn by Windows (GDI, Segoe UI, 20 pixels), as 0x00RRGGBB pixels.</summary>
    static int[] Picture(int width, int height, int back, int ink, params (string Text, int X, int Y)[] texts)
    {
        var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        var font = CreateFont(-20, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        try
        {
            Assert.NotEqual(IntPtr.Zero, bitmap);
            var pixels = new int[width * height];
            Array.Fill(pixels, back);
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            SelectObject(dc, bitmap);
            SelectObject(dc, font);
            SetBkMode(dc, 1); // TRANSPARENT
            SetTextColor(dc, (uint)((ink & 0xFF) << 16 | ink & 0xFF00 | ink >> 16 & 0xFF));
            foreach (var (text, x, y) in texts) Assert.True(TextOut(dc, x, y, text, text.Length));
            GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return pixels;
        }
        finally { DeleteDC(dc); DeleteObject(bitmap); DeleteObject(font); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Color; }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOut(IntPtr dc, int x, int y, string text, int length);
}
