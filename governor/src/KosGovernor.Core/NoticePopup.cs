using System.Runtime.InteropServices;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// The engine's own notice in the corner above the tray ("Gamemode on", KOS Start's warnings): Windows' notifications are off on a
/// KOS install (the tray's balloons don't show there), so these are drawn by the engine. Plain Windows API on the tray's thread,
/// like <see cref="FirewallPopup"/>: never takes the focus, closes by itself after a few seconds or on a click, one at a time (a new
/// one replaces it), above an open firewall question rather than over it.
/// </summary>
internal sealed class NoticePopup(Func<IntPtr> firewallWindow)
{
    // Logical pixels at 96 DPI
    const int Width = 360, Pad = 16, TitleHeight = 24, MinTextHeight = 20;
    const uint Background = 0x00141414, Text = 0x00F5F5F5, Secondary = 0x00A0A0A0, Border = 0x00333333, Warning = 0x0033B3FF; // BGR amber
    const string ClassName = "KosNoticePopup";
    static readonly IntPtr TimerClose = 1;
    /// <summary>How long a notice stays: a warning is read, an information only glanced at.</summary>
    internal const uint InfoMs = 5000, WarningMs = 12000;

    WndProc? _proc;
    bool _registered;
    IntPtr _hwnd;
    (string Title, string Text, bool Warning) _shown;
    int _height;

    /// <summary>Shows it now, replacing the one shown (tray thread).</summary>
    public void Show(string title, string text, bool warning)
    {
        // Over a game in exclusive full screen a topmost window can take it out of full screen: Windows holds its own notices back then too.
        // A warning (KOS Start's way back to a Start menu) is shown anyway: it is rare and the user needs it.
        if (Hold(warning, QueryState())) { Log.Info($"Notice not shown (a game is in exclusive full screen): {title}: {text}"); return; }
        _shown = (title, text, warning);
        if (_hwnd == IntPtr.Zero && !Open()) { Log.Warn($"The notice window couldn't be created: {title}: {text}"); return; }
        _height = Measure(text);
        Place();
        InvalidateRect(_hwnd, IntPtr.Zero, false);
        ShowWindow(_hwnd, 4); // SW_SHOWNOACTIVATE
        SetTimer(_hwnd, TimerClose, warning ? WarningMs : InfoMs, IntPtr.Zero);
    }

    /// <summary>Closes it if it is shown (tray thread).</summary>
    public void Close()
    {
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    /// <summary>The title shown now, or null (the gamemode-off close only closes its own notice).</summary>
    public string? ShownTitle => _hwnd == IntPtr.Zero ? null : _shown.Title;

    /// <summary>Held back over an exclusive full-screen game, unless it is a warning.</summary>
    internal static bool Hold(bool warning, int state) => !warning && Skip(state);

    /// <summary>SHQueryUserNotificationState: 3 = QUNS_RUNNING_D3D_FULL_SCREEN.</summary>
    internal static bool Skip(int state) => state == 3;

    static int QueryState()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 ? state : 0; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return 0; } // no shell32 export: shown
    }

    bool Open()
    {
        var instance = GetModuleHandle(null);
        if (!_registered)
        {
            _proc = Proc; // kept: Windows calls it while the class exists
            var cls = new WndClassEx
            {
                cbSize = Marshal.SizeOf<WndClassEx>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = instance,
                lpszClassName = ClassName, hCursor = LoadCursor(IntPtr.Zero, (IntPtr)32512),
            };
            RegisterClassEx(ref cls);
            _registered = true;
        }
        const uint exStyle = 0x00000008 | 0x00000080 | 0x08000000; // WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
        _hwnd = CreateWindowEx(exStyle, ClassName, "KOS Engine", 0x80000000, 0, 0, Width, 100, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero); // WS_POPUP
        if (_hwnd == IntPtr.Zero) return false;
        var round = 2; // DWMWCP_ROUND (Windows 11; ignored before)
        DwmSetWindowAttribute(_hwnd, 33, ref round, sizeof(int));
        return true;
    }

    /// <summary>The window's height in logical pixels for this text (wrapped to the width).</summary>
    static int Measure(string text)
    {
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var font = CreateFont(-13, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        var old = SelectObject(dc, font);
        var r = new Rect { Right = Width - 2 * Pad };
        DrawText(dc, text, text.Length, ref r, 0x0010 | 0x0400 | 0x0800); // WORDBREAK | CALCRECT | NOPREFIX
        SelectObject(dc, old);
        DeleteObject(font);
        DeleteDC(dc);
        return Height(r.Bottom);
    }

    internal static int Height(int textHeight) => Pad + TitleHeight + 4 + Math.Max(MinTextHeight, textHeight) + Pad;

    void Place()
    {
        var dpi = (int)GetDpiForWindow(_hwnd);
        var work = new Rect();
        SystemParametersInfo(0x30, 0, ref work, 0); // SPI_GETWORKAREA
        var firewall = firewallWindow();
        int? firewallTop = firewall != IntPtr.Zero && GetWindowRect(firewall, out var f) ? f.Top : null;
        int w = Width * dpi / 96, h = _height * dpi / 96, margin = 12 * dpi / 96;
        SetWindowPos(_hwnd, (IntPtr)(-1), work.Right - w - margin, Top(work.Bottom, h, margin, firewallTop), w, h, 0x0010); // HWND_TOPMOST; NOACTIVATE
    }

    /// <summary>Its top edge: in the corner above the tray, or above the firewall question when one is open there.</summary>
    internal static int Top(int workBottom, int height, int margin, int? firewallTop) => (firewallTop ?? workBottom) - height - margin;

    IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x000F: // WM_PAINT
                {
                    var hdc = BeginPaint(hwnd, out var ps);
                    GetClientRect(hwnd, out var r);
                    var mem = CreateCompatibleDC(hdc);
                    var bitmap = CreateCompatibleBitmap(hdc, r.Right, r.Bottom);
                    var old = SelectObject(mem, bitmap);
                    Paint(mem, r.Right, r.Bottom, (int)GetDpiForWindow(hwnd), _shown.Title, _shown.Text, _shown.Warning);
                    BitBlt(hdc, 0, 0, r.Right, r.Bottom, mem, 0, 0, 0x00CC0020); // SRCCOPY
                    SelectObject(mem, old);
                    DeleteObject(bitmap);
                    DeleteDC(mem);
                    EndPaint(hwnd, ref ps);
                }
                return IntPtr.Zero;
            case 0x0014: // WM_ERASEBKGND
                return (IntPtr)1;
            case 0x0021: // WM_MOUSEACTIVATE: clicks don't activate it
                return (IntPtr)3; // MA_NOACTIVATE
            case 0x0202: // WM_LBUTTONUP: a click closes it
            case 0x0113 when w == TimerClose: // WM_TIMER
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case 0x02E0: // WM_DPICHANGED
                Place();
                return IntPtr.Zero;
            case 0x0002: // WM_DESTROY
                KillTimer(hwnd, TimerClose);
                _hwnd = IntPtr.Zero;
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    /// <summary>Draws the whole notice (also used to render it to an image without showing it).</summary>
    internal static void Paint(IntPtr hdc, int width, int height, int dpi, string title, string text, bool warning)
    {
        int S(int v) => v * dpi / 96;
        IntPtr Font(int size, int weight) => CreateFont(-S(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        IntPtr label = Font(11, 600), body = Font(13, 400);
        var background = CreateSolidBrush(Background);
        var all = new Rect { Right = width, Bottom = height };
        FillRect(hdc, ref all, background);
        DeleteObject(background);
        SetBkMode(hdc, 1); // TRANSPARENT
        var frame = CreatePen(0, 1, Border);
        var oldFrame = SelectObject(hdc, frame);
        var hollow = SelectObject(hdc, GetStockObject(5)); // NULL_BRUSH
        RoundRect(hdc, 0, 0, width, height, S(16), S(16));
        SelectObject(hdc, oldFrame);
        SelectObject(hdc, hollow);
        DeleteObject(frame);

        var old = SelectObject(hdc, label);
        SetTextColor(hdc, warning ? Warning : Secondary);
        var t = new Rect { Left = S(Pad), Top = S(Pad), Right = width - S(Pad), Bottom = S(Pad + TitleHeight) };
        var upper = title.ToUpperInvariant();
        DrawText(hdc, upper, upper.Length, ref t, 0x0020 | 0x0004 | 0x8000 | 0x0800); // SINGLELINE | VCENTER | END_ELLIPSIS | NOPREFIX
        SelectObject(hdc, body);
        SetTextColor(hdc, Text);
        var b = new Rect { Left = S(Pad), Top = S(Pad + TitleHeight + 4), Right = width - S(Pad), Bottom = height - S(Pad) };
        DrawText(hdc, text, text.Length, ref b, 0x0010 | 0x0800); // WORDBREAK | NOPREFIX
        SelectObject(hdc, old);
        DeleteObject(label);
        DeleteObject(body);
    }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
