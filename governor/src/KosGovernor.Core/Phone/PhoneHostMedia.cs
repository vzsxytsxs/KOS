using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>The engine side of the phone API's sound, covers and screenshot (version 2).</summary>
internal sealed partial class EnginePhoneHost
{
    IEngineAudio? _audio;
    IEngineAudio Sound => _audio ??= new EngineAudio();

    public PhoneMessage? Audio()
    {
        try
        {
            var a = Sound.Read();
            return new PhoneMessage
            {
                Volume = a.Volume, Muted = a.Muted,
                Outputs = a.Outputs.Select(o => new PhoneAudioOutput { Id = o.Id, Name = o.Name, Default = o.Default }).ToArray(),
                Apps = a.Apps.Select(x => new PhoneAudioApp { Id = x.Id, Name = x.Name, Volume = x.Volume, Muted = x.Muted }).ToArray(),
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Phone API: the sound can't be read ({ex.Message})."); return null; }
    }

    public string? SetVolume(string? app, int value) => SoundChange(() => Sound.SetVolume(app, value), $"volume {value} %");
    public string? SetMute(string? app, bool muted) => SoundChange(() => Sound.SetMute(app, muted), muted ? "mute" : "unmute");
    public string? SetOutput(string id) => SoundChange(() => Sound.SetDefault(id), "default output");

    static string? SoundChange(Func<string?> change, string what)
    {
        try { return change(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Phone API: {what} failed ({ex.Message})."); return "audio-failed"; }
    }

    public byte[]? Cover(string id, out string error)
    {
        if (Find(id) is not { } game) { error = "game-unknown"; return null; }
        error = "cover-none";
        try { return JpegImages.Cover(game.Cover, game.Icon ?? game.Exe); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Phone API: {game.Name}'s cover failed ({ex.Message})."); return null; }
    }

    /// <summary>The monitor of the game in front (else the main one), saved where and as screenshots are saved, and as a JPEG for the phone.</summary>
    public PhoneShot? Shot(out string error)
    {
        error = "shot-failed";
        try
        {
            var (path, w, h, px) = SaveShot();
            if (JpegImages.FromPixels(px, w, h) is not { } jpeg) { Log.Warn("Phone API: the screenshot couldn't be made a JPEG."); return null; }
            Log.Info($"Phone API: screenshot saved to {path}.");
            return new PhoneShot(jpeg.Jpeg, jpeg.Width, jpeg.Height, Path.GetFileName(path));
        }
        catch (Exception ex) when (ShotFailure(ex))
        {
            Log.Warn($"Phone API: screenshot failed ({ex.Message}).");
            return null;
        }
    }

    /// <summary>The quick panel's screenshot: saved as the phone's is; the file's path, or null when it failed (logged).</summary>
    internal string? Screenshot()
    {
        try { return SaveShot().Path; }
        catch (Exception ex) when (ShotFailure(ex)) { Log.Warn($"Quick panel: screenshot failed ({ex.Message})."); return null; }
    }

    static bool ShotFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException;

    (string Path, int Width, int Height, int[] Pixels) SaveShot()
    {
        EngineMemory.TrimSoon(); // first: a failed screenshot leaves its arrays too
        var (w, h, px) = PhoneScreenshot.Capture(hwnd => ProcessControl.ImagePath(PhoneScreenshot.WindowPid(hwnd)) is { } path && engine.IsGame(Path.GetFileName(path)));
        var s = screenshots();
        var format = Array.IndexOf(ScreenshotSettings.Formats, s.Format) >= 0 ? s.Format : "png";
        var bytes = ImageFiles.Encode(format, w, h, px);
        return (UserLaunch.AsShellUser(() => ScreenshotOverlay.Write(s.Folder, format, bytes, DateTime.Now)), w, h, px);
    }
}

/// <summary>One monitor's pixels for the phone's screenshot (GDI, physical pixels).</summary>
internal static class PhoneScreenshot
{
    /// <summary>The monitor of the window in front when <paramref name="isGame"/> says it's a game's, else the main monitor: its size and BGRA pixels (opaque).</summary>
    public static (int Width, int Height, int[] Pixels) Capture(Func<IntPtr, bool> isGame)
    {
        var old = SetThreadDpiAwarenessContext((IntPtr)(-4)); // PER_MONITOR_AWARE_V2: physical pixels on every monitor
        try
        {
            var front = GetForegroundWindow();
            var monitor = front != IntPtr.Zero && isGame(front) ? MonitorFromWindow(front, 1) : MonitorFromPoint(default, 1); // MONITOR_DEFAULTTOPRIMARY
            var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info)) throw new InvalidOperationException("the monitor can't be read");
            var r = info.rcMonitor;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0 || (long)w * h > 64_000_000) throw new InvalidOperationException($"unexpected monitor size {w}×{h}");
            var screen = GetDC(IntPtr.Zero);
            var dc = CreateCompatibleDC(screen);
            var bmi = new BitmapInfo { biSize = Marshal.SizeOf<BitmapInfo>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var dib = CreateDIBSection(screen, ref bmi, 0, out var bits, IntPtr.Zero, 0);
            try
            {
                if (dib == IntPtr.Zero || dc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                var previous = SelectObject(dc, dib);
                var ok = BitBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, 0x00CC0020 | 0x40000000); // SRCCOPY | CAPTUREBLT
                SelectObject(dc, previous);
                if (!ok) throw new System.ComponentModel.Win32Exception();
                var px = new int[w * h];
                Marshal.Copy(bits, px, 0, px.Length);
                for (var i = 0; i < px.Length; i++) px[i] |= unchecked((int)0xFF000000); // GDI leaves alpha at 0
                return (w, h, px);
            }
            finally
            {
                if (dib != IntPtr.Zero) DeleteObject(dib);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
        finally { SetThreadDpiAwarenessContext(old); }
    }

    public static int WindowPid(IntPtr hwnd) => GetWindowThreadProcessId(hwnd, out var pid) == 0 ? 0 : pid;

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int cbSize; public Rect rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", SetLastError = true)] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
}
