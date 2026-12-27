using System.Runtime.InteropServices;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// The engine's own notices in the corner above the tray: every notice of the engine shows here, none through Windows' notifications
/// (they are off on a KOS install, so a tray balloon shows to nobody there). Plain Windows API on the tray's thread, like
/// <see cref="FirewallPopup"/>: never takes the focus, left out of screenshots and the replay, stacked up to three (<see cref="NoticeQueue"/>:
/// the newest at the bottom, more waiting their turn, each going at its own time or on a click), above an open firewall question rather
/// than over it, and never over the open quick panel (above it when there is room; the full-screen panel leaves none, so they are hidden until it
/// closes, their time renewed meanwhile: each is read once it closes).
/// While any is shown or held a slow timer follows the panel and the firewall question opening and closing.
/// </summary>
internal sealed class NoticePopup(Func<IntPtr> firewallWindow, IntPtr icon = default, Action<Notice>? onClick = null)
{
    // Logical pixels at 96 DPI
    const int Width = 360, Pad = 16, IconSize = 20, IconGap = 8, TitleHeight = 24, MinTextHeight = 20, Spacing = 8;
    const uint Background = 0x00141414, Text = 0x00F5F5F5, Secondary = 0x00A0A0A0, Border = 0x00333333, Warning = 0x0033B3FF; // BGR amber
    const string ClassName = "KosNoticePopup", PanelClass = "KosQuickPanel";
    static readonly IntPtr TimerExpire = 1, TimerWatch = 2;
    /// <summary>How long a notice stays: a warning is read, an information only glanced at.</summary>
    internal const uint InfoMs = 5000, WarningMs = 12000;
    /// <summary>While notices are shown or held back (full screen), how often the engine looks again (the panel, the firewall question, the game).</summary>
    const uint WatchMs = 1500;
    internal const int MaxText = 1000;
    /// <summary>A text from outside data (a file or device name) can't grow one window over the whole stack.</summary>
    internal static Notice Clip(Notice n) => n.Text.Length > MaxText ? n with { Text = n.Text[..(MaxText - 1)] + "…" } : n;

    readonly NoticeQueue _queue = new();
    readonly Dictionary<int, (IntPtr Window, int Height)> _windows = new();
    WndProc? _proc;
    bool _registered;
    IntPtr _clock; // a message-only window for the timers, also when no notice is shown
    string _layout = ""; // what was placed last: the watch timer moves the windows only when it changes

    static long Now => Environment.TickCount64;

    /// <summary>Shows a notice (tray thread).</summary>
    public void Show(Notice n)
    {
        n = Clip(n);
        // Over a game in exclusive full screen a topmost window can take it out of full screen: Windows holds its own notices back then too.
        // A warning is shown anyway (it is rare and the user needs it), unless it says it can wait (low battery, killswitch on).
        var state = QueryState();
        var fullscreen = Skip(state);
        if (Hold(n, state))
            Log.Info($"Notice {(n.StillValid is null ? "not shown" : "held until the game leaves full screen")} (a game is in exclusive full screen): {n.Title}: {n.Text}");
        if (_queue.Add(n, Now, fullscreen)) Sync();
        Arm();
    }

    public void Show(string title, string text, bool warning) => Show(new Notice(title, text, warning));

    /// <summary>Closes the notices with this title, shown or held (tray thread).</summary>
    public void End(string title)
    {
        if (_queue.End(title, Now, Skip(QueryState()))) Sync();
        Arm();
    }

    /// <summary>Closes every notice (tray thread, the engine exiting).</summary>
    public void Close()
    {
        _queue.Clear();
        Sync();
        if (_clock != IntPtr.Zero) DestroyWindow(_clock);
        _clock = IntPtr.Zero;
    }

    /// <summary>Held back over an exclusive full-screen game, unless it is a warning that can't wait.</summary>
    internal static bool Hold(Notice n, int state) => n.WaitsForGame && Skip(state);

    /// <summary>SHQueryUserNotificationState: 3 = QUNS_RUNNING_D3D_FULL_SCREEN.</summary>
    internal static bool Skip(int state) => state == 3;

    static int QueryState()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 ? state : 0; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return 0; } // no shell32 export: shown
    }

    void Register()
    {
        if (_registered) return;
        _proc = Proc; // kept: Windows calls it while the class exists
        var cls = new WndClassEx
        {
            cbSize = Marshal.SizeOf<WndClassEx>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = GetModuleHandle(null),
            lpszClassName = ClassName, hCursor = LoadCursor(IntPtr.Zero, (IntPtr)32512),
        };
        RegisterClassEx(ref cls);
        _registered = true;
    }

    IntPtr Open()
    {
        Register();
        const uint exStyle = 0x00000008 | 0x00000080 | 0x08000000; // WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
        var hwnd = CreateWindowEx(exStyle, ClassName, "KOS Engine", 0x80000000, 0, 0, Width, 100, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero); // WS_POPUP
        if (hwnd == IntPtr.Zero) return hwnd;
        var round = 2; // DWMWCP_ROUND (Windows 11; ignored before)
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        SetWindowDisplayAffinity(hwnd, 0x11); // WDA_EXCLUDEFROMCAPTURE: not in screenshots or the replay
        return hwnd;
    }

    /// <summary>The windows follow the queue: gone ones closed, new ones made, all stacked again.</summary>
    void Sync()
    {
        var ids = _queue.Shown.Select(e => e.Id).ToHashSet();
        foreach (var gone in _windows.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            var w = _windows[gone].Window;
            _windows.Remove(gone);
            DestroyWindow(w);
        }
        foreach (var e in _queue.Shown.Where(e => !_windows.ContainsKey(e.Id)))
        {
            var hwnd = Open();
            if (hwnd == IntPtr.Zero) { Log.Warn($"The notice window couldn't be created: {e.Notice.Title}: {e.Notice.Text}"); continue; }
            _windows[e.Id] = (hwnd, Measure(e.Notice.Text));
        }
        Place();
    }

    /// <summary>Stacked from the corner above the tray (or above the firewall question, or the quick panel) upwards, the newest lowest.</summary>
    void Place(bool force = true)
    {
        var shown = _queue.Shown.Where(e => _windows.ContainsKey(e.Id)).ToList();
        if (shown.Count == 0) { _layout = ""; return; }
        var dpi = (int)GetDpiForWindow(_windows[shown[0].Id].Window);
        var work = new Rect();
        SystemParametersInfo(0x30, 0, ref work, 0); // SPI_GETWORKAREA
        int w = Width * dpi / 96, margin = 12 * dpi / 96, spacing = Spacing * dpi / 96;
        var left = work.Right - w - margin;
        var heights = shown.Select(e => _windows[e.Id].Height * dpi / 96).ToList();
        var bottom = Bottom(work.Bottom, left, left + w, Above(firewallWindow()), Above(Panel()));
        var tops = Stack(bottom, heights, margin, spacing);
        // No room above the open quick panel (it covers the whole monitor): hidden until it closes, never over it, their time renewed
        // meanwhile so a notice the panel itself raised (a control that failed) is still read after it
        var hidden = tops[0] < work.Top;
        if (hidden) { _queue.Renew(Now); Arm(); }
        var layout = $"{hidden}|{left}|{string.Join(",", shown.Select(e => e.Id))}|{string.Join(",", tops)}";
        if (!force && layout == _layout) return;
        _layout = layout;
        for (var i = 0; i < shown.Count; i++)
        {
            var hwnd = _windows[shown[i].Id].Window;
            if (hidden) { ShowWindow(hwnd, 0); continue; }
            SetWindowPos(hwnd, (IntPtr)(-1), left, tops[i], w, heights[i], 0x0010); // HWND_TOPMOST; NOACTIVATE
            InvalidateRect(hwnd, IntPtr.Zero, false);
            ShowWindow(hwnd, 4); // SW_SHOWNOACTIVATE
        }
    }

    static (int Left, int Right, int Top)? Above(IntPtr window) =>
        window != IntPtr.Zero && IsWindowVisible(window) && GetWindowRect(window, out var r) ? (r.Left, r.Right, r.Top) : null;

    /// <summary>The engine's own quick panel: a window of that class made by another program is ignored (it could hide every notice).</summary>
    static IntPtr Panel()
    {
        var w = FindWindow(PanelClass, null);
        return w != IntPtr.Zero && GetWindowThreadProcessId(w, out var pid) != 0 && pid == (uint)Environment.ProcessId ? w : IntPtr.Zero;
    }

    /// <summary>Where the stack ends: the work area's bottom, or the top of an open firewall question or quick panel in the notices' column.</summary>
    internal static int Bottom(int workBottom, int left, int right, params (int Left, int Right, int Top)?[] obstacles) =>
        obstacles.Where(o => o is { } b && b.Left < right && b.Right > left).Select(o => o!.Value.Top).Append(workBottom).Min();

    /// <summary>Each notice's top, oldest first, the newest right above <paramref name="bottom"/>.</summary>
    internal static int[] Stack(int bottom, IReadOnlyList<int> heights, int margin, int spacing)
    {
        var tops = new int[heights.Count];
        var y = bottom - margin;
        for (var i = heights.Count - 1; i >= 0; i--)
        {
            tops[i] = y - heights[i];
            y = tops[i] - spacing;
        }
        return tops;
    }

    /// <summary>One timer for the next notice to go, and a slower one while some are shown or held (full screen).</summary>
    void Arm()
    {
        if (_clock == IntPtr.Zero)
        {
            Register();
            _clock = CreateWindowEx(0, ClassName, "KOS Engine notices", 0, 0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero); // HWND_MESSAGE
            if (_clock == IntPtr.Zero) return;
        }
        if (_queue.NextExpiry is { } next) SetTimer(_clock, TimerExpire, (uint)Math.Clamp(next - Now, 10, uint.MaxValue), IntPtr.Zero);
        else KillTimer(_clock, TimerExpire);
        if (_queue.Held.Count > 0 || _queue.Shown.Count > 0) SetTimer(_clock, TimerWatch, WatchMs, IntPtr.Zero);
        else KillTimer(_clock, TimerWatch);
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

    NoticeQueue.Entry? EntryOf(IntPtr hwnd)
    {
        foreach (var (id, w) in _windows)
            if (w.Window == hwnd) return _queue.Shown.FirstOrDefault(e => e.Id == id);
        return null;
    }

    IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x0113 when hwnd == _clock: // WM_TIMER
                if (w == TimerExpire && _queue.Expire(Now, Skip(QueryState()))) Sync();
                if (w == TimerWatch)
                {
                    if (_queue.Held.Count > 0 && !Skip(QueryState()) && _queue.Release(Now)) Sync();
                    else Place(force: false);
                }
                Arm();
                return IntPtr.Zero;
            case 0x000F: // WM_PAINT
                {
                    var hdc = BeginPaint(hwnd, out var ps);
                    GetClientRect(hwnd, out var r);
                    var mem = CreateCompatibleDC(hdc);
                    var bitmap = CreateCompatibleBitmap(hdc, r.Right, r.Bottom);
                    var old = SelectObject(mem, bitmap);
                    if (EntryOf(hwnd) is { } e) Paint(mem, r.Right, r.Bottom, (int)GetDpiForWindow(hwnd), e.Notice.Title, e.Notice.Text, e.Notice.Warning, icon);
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
            case 0x0202: // WM_LBUTTONUP: a click closes it, and runs its action if it has one
                if (EntryOf(hwnd) is { } clicked && _queue.Clicked(clicked.Id, Now, Skip(QueryState())) is { } entry)
                {
                    Sync();
                    Arm();
                    onClick?.Invoke(entry.Notice);
                    try { entry.Notice.Click?.Invoke(); }
                    catch (Exception ex) { Log.Warn($"Notice \"{entry.Notice.Title}\": its click failed ({ex.Message})."); }
                }
                return IntPtr.Zero;
            case 0x02E0: // WM_DPICHANGED
                Place();
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    /// <summary>Draws the whole notice (also used to render it to an image without showing it).</summary>
    internal static void Paint(IntPtr hdc, int width, int height, int dpi, string title, string text, bool warning, IntPtr icon = default)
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
        var beside = icon == IntPtr.Zero ? 0 : S(IconSize + IconGap);
        if (icon != IntPtr.Zero) DrawIconEx(hdc, S(Pad), S(Pad + (TitleHeight - IconSize) / 2), icon, S(IconSize), S(IconSize), 0, IntPtr.Zero, 3); // DI_NORMAL
        var t = new Rect { Left = S(Pad) + beside, Top = S(Pad), Right = width - S(Pad), Bottom = S(Pad + TitleHeight) };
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

    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int width, int height, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
