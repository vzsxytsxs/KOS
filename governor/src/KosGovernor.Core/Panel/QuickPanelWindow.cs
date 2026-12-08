using System.Diagnostics;
using System.Runtime.InteropServices;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// The quick panel's window: plain Windows API and GDI on the panel's own thread (<see cref="HotkeyThread"/>), made hidden in advance so
/// a key shows it at once. KOS Start's look: dark, rounded (DWM), hover and a selected row, the open motion only while KOS's animations
/// are on. It never takes the focus (as the engine's notices): a game in full screen loses it when another window is activated, so the game
/// stays the active window and the panel's keys (arrows, Enter, Space, Tab, Home, End, Esc) are registered as hotkeys only while it is open.
/// Mouse: click and wheel. Esc, its key again or another window in front closes it. What it does goes to <see cref="QuickPanelHost"/> as a
/// <see cref="PanelCommand"/>.
/// </summary>
internal sealed class QuickPanelWindow : IDisposable
{
    const string ClassName = "KosQuickPanel";
    // KOS Start's two colors and three shades (BGR for GDI)
    const uint Dark = 0x000B0A0A, S1 = 0x00171515, S2 = 0x00262222, S3 = 0x00938C8C, Light = 0x00F2F2F2;
    static readonly IntPtr TimerMotion = 1, TimerRefresh = 2;
    const int MotionMs = 120, SlidePx = 10;

    readonly WndProc _proc;
    readonly IntPtr _hwnd;
    readonly Action<PanelCommand> _run;
    readonly Action _refresh;
    readonly Action _closed;
    PanelData _data = new();
    IReadOnlyList<string> _items = QuickPanelSettings.AllItems;
    List<PanelRow> _rows = [];
    int _selected = -1, _hover = -1, _first, _count;
    string _title = "";
    bool _tracking, _animate;
    Stopwatch? _motion;
    (int X, int Y, int W, int H) _place;
    int _maxHeight; // logical pixels the monitor allows
    IntPtr _game;
    bool _keyWarned;
    const int KeyId = 0x100;
    const uint ModShift = 0x0004;
    /// <summary>The panel's keys while it is open (no MOD_NOREPEAT: a held arrow repeats).</summary>
    static readonly (uint Mods, uint Vk)[] Keys =
        [(0, 0x1B), (0, 0x26), (0, 0x28), (0, 0x25), (0, 0x27), (0, 0x0D), (0, 0x20), (0, 0x09), (ModShift, 0x09), (0, 0x24), (0, 0x23)];

    /// <summary>The time from the key to the first frame painted, in ms (logged at each open).</summary>
    public double LastOpenMs { get; private set; }
    public bool IsOpen { get; private set; }
    public IntPtr Handle => _hwnd;

    public QuickPanelWindow(Action<PanelCommand> run, Action refresh, Action closed)
    {
        (_run, _refresh, _closed) = (run, refresh, closed);
        _proc = Proc; // kept: Windows calls it while the class exists
        var instance = GetModuleHandle(null);
        var cls = new WndClassEx
        {
            cbSize = Marshal.SizeOf<WndClassEx>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = instance,
            lpszClassName = ClassName, hCursor = LoadCursor(IntPtr.Zero, (IntPtr)32512),
        };
        RegisterClassEx(ref cls);
        const uint exStyle = 0x00000008 | 0x00000080 | 0x00080000 | 0x08000000; // WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE
        _hwnd = CreateWindowEx(exStyle, ClassName, "KOS quick panel", 0x80000000, 0, 0, QuickPanelModel.Width, 200, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero); // WS_POPUP
        if (_hwnd == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        var round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(_hwnd, 33, ref round, sizeof(int));
        SetLayeredWindowAttributes(_hwnd, 0, 255, 2); // LWA_ALPHA
    }

    /// <summary>Shows it over <paramref name="game"/>'s monitor with the data it has (fresh data follows through <see cref="Update"/>).</summary>
    public void Open(IntPtr game, string title, PanelData data, IReadOnlyList<string> items, bool animate, bool inCaptures, Stopwatch sinceKey)
    {
        (_title, _data, _items, _animate) = (title, data, items, animate);
        _rows = QuickPanelModel.Rows(data, items);
        _selected = QuickPanelModel.Move(_rows, -1, PanelKey.Home);
        (_hover, _first) = (-1, 0);
        SetWindowDisplayAffinity(_hwnd, inCaptures ? 0u : 0x11u); // WDA_EXCLUDEFROMCAPTURE: not in screenshots or the replay
        var monitor = MonitorFromWindow(game != IntPtr.Zero ? game : GetForegroundWindow(), 2); // MONITOR_DEFAULTTONEAREST
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        var dpi = GetDpiForMonitor(monitor, 0, out var dx, out _) == 0 ? (int)dx : 96;
        var r = info.rcMonitor;
        _maxHeight = (r.Bottom - r.Top) * 96 / dpi - 48;
        Layout(dpi, r);
        IsOpen = true;
        _game = game;
        _motion = animate ? Stopwatch.StartNew() : null;
        SetLayeredWindowAttributes(_hwnd, 0, animate ? (byte)90 : (byte)255, 2);
        var x = _place.X + (animate ? SlidePx * dpi / 96 : 0);
        SetWindowPos(_hwnd, (IntPtr)(-1), x, _place.Y, _place.W, _place.H, 0x0040 | 0x0010); // HWND_TOPMOST, SWP_SHOWWINDOW | SWP_NOACTIVATE
        for (var i = 0; i < Keys.Length; i++)
            if (!RegisterHotKey(_hwnd, KeyId + i, Keys[i].Mods, Keys[i].Vk) && !_keyWarned)
            {
                _keyWarned = true; // once: another program holds that key, the mouse still works for it
                Log.Warn($"Quick panel: key 0x{Keys[i].Vk:X2} is another program's hotkey ({Native.Win32Message(Marshal.GetLastWin32Error())}).");
            }
        UpdateWindow(_hwnd);
        LastOpenMs = sinceKey.Elapsed.TotalMilliseconds;
        if (animate) SetTimer(_hwnd, TimerMotion, 10, IntPtr.Zero);
        SetTimer(_hwnd, TimerRefresh, 1000, IntPtr.Zero);
    }

    /// <summary>Fresh data (on the panel's thread): the rows follow, the selection stays on the same row when it still exists.</summary>
    public void Update(PanelData data)
    {
        if (!IsOpen) { _data = data; return; }
        var was = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null;
        _data = data;
        var count = _rows.Count;
        _rows = QuickPanelModel.Rows(data, _items);
        if (was is not null)
        {
            var same = _rows.FindIndex(r => r.Item == was.Item && r.Id == was.Id && r.Label == was.Label);
            _selected = same >= 0 ? same : QuickPanelModel.Move(_rows, Math.Min(_selected, _rows.Count - 1), PanelKey.Home);
        }
        if (_rows.Count != count) Relayout();
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    /// <summary>Hides it and gives its keys back to the game.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        for (var i = 0; i < Keys.Length; i++) UnregisterHotKey(_hwnd, KeyId + i);
        KillTimer(_hwnd, TimerMotion);
        KillTimer(_hwnd, TimerRefresh);
        ShowWindow(_hwnd, 0); // SW_HIDE
        _closed();
    }

    void Layout(int dpi, Rect monitor)
    {
        _first = QuickPanelModel.Scroll(_rows, _first, _selected, _maxHeight);
        var (h, n) = QuickPanelModel.Fit(_rows, _first, _maxHeight);
        _count = n;
        int w = QuickPanelModel.Width * dpi / 96, ph = h * dpi / 96, margin = 24 * dpi / 96;
        _place = (monitor.Right - w - margin, monitor.Top + Math.Max(margin, (monitor.Bottom - monitor.Top - ph) / 2), w, ph);
    }

    void Relayout()
    {
        var monitor = MonitorFromWindow(_hwnd, 2);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        Layout((int)GetDpiForWindow(_hwnd), info.rcMonitor);
        SetWindowPos(_hwnd, (IntPtr)(-1), _place.X, _place.Y, _place.W, _place.H, 0x0010); // SWP_NOACTIVATE
    }

    void Select(int row)
    {
        if (row == _selected) return;
        _selected = row;
        var first = QuickPanelModel.Scroll(_rows, _first, _selected, _maxHeight);
        if (first != _first) { _first = first; Relayout(); }
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    void Act(PanelKey key)
    {
        if (_selected < 0 || _selected >= _rows.Count) return;
        if (QuickPanelModel.Key(_rows[_selected], key, _data) is { } command) Do(command);
    }

    void Do(PanelCommand command)
    {
        // The sliders and switches answer at once from the data here; the engine's read-back replaces it a moment later.
        _data = command.Action switch
        {
            PanelAction.Volume => _data with { Volume = command.Value, Muted = false },
            PanelAction.Mute => _data with { Muted = command.Value == 1 },
            PanelAction.AppVolume => _data with { Apps = _data.Apps.Select(a => a.Id == command.Id ? a with { Volume = command.Value, Muted = false } : a).ToArray() },
            PanelAction.AppMute => _data with { Apps = _data.Apps.Select(a => a.Id == command.Id ? a with { Muted = command.Value == 1 } : a).ToArray() },
            _ => _data,
        };
        Update(_data);
        _run(command);
    }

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
                    Paint(mem, r.Right, r.Bottom, (int)GetDpiForWindow(hwnd), _title, _rows, _first, _count, _selected, _hover);
                    BitBlt(hdc, 0, 0, r.Right, r.Bottom, mem, 0, 0, 0x00CC0020); // SRCCOPY
                    SelectObject(mem, old);
                    DeleteObject(bitmap);
                    DeleteDC(mem);
                    EndPaint(hwnd, ref ps);
                }
                return IntPtr.Zero;
            case 0x0014: // WM_ERASEBKGND
                return (IntPtr)1;
            case 0x0021: // WM_MOUSEACTIVATE: a click works without taking the focus from the game
                return (IntPtr)3; // MA_NOACTIVATE
            case 0x0312 when (int)w >= KeyId && (int)w < KeyId + Keys.Length: // WM_HOTKEY: one of the panel's keys
                Key((int)Keys[(int)w - KeyId].Vk, Keys[(int)w - KeyId].Mods == ModShift);
                return IntPtr.Zero;
            case 0x0200: // WM_MOUSEMOVE
                {
                    if (!_tracking)
                    {
                        var t = new TrackMouse { cbSize = Marshal.SizeOf<TrackMouse>(), dwFlags = 2, hwndTrack = hwnd }; // TME_LEAVE
                        _tracking = TrackMouseEvent(ref t);
                    }
                    var (row, _, _) = HitAt(l);
                    if (row != _hover) { _hover = row; InvalidateRect(hwnd, IntPtr.Zero, false); }
                }
                return IntPtr.Zero;
            case 0x02A3: // WM_MOUSELEAVE
                _tracking = false;
                if (_hover != -1) { _hover = -1; InvalidateRect(hwnd, IntPtr.Zero, false); }
                return IntPtr.Zero;
            case 0x0201: // WM_LBUTTONDOWN
                {
                    var (row, part, level) = HitAt(l);
                    if (row < 0 || part == PanelPart.None) return IntPtr.Zero;
                    Select(row);
                    var r = _rows[row];
                    if (part == PanelPart.Bar && level >= 0)
                        Do(r.Item == "volume" ? new PanelCommand(PanelAction.Volume, level) : new PanelCommand(PanelAction.AppVolume, level, r.Id));
                    else Act(part switch { PanelPart.Previous => PanelKey.Left, PanelPart.Next => PanelKey.Right, _ => PanelKey.Enter });
                }
                return IntPtr.Zero;
            case 0x020A: // WM_MOUSEWHEEL: a slider under the mouse moves, otherwise the selection
                {
                    var delta = (short)((long)w >> 16);
                    var screen = new Point { X = (short)((long)l & 0xFFFF), Y = (short)(((long)l >> 16) & 0xFFFF) };
                    ScreenToClient(hwnd, ref screen);
                    var dpi = (int)GetDpiForWindow(hwnd);
                    var (row, _, _) = QuickPanelModel.Hit(_rows, _first, _count, screen.X * 96 / dpi, screen.Y * 96 / dpi);
                    if (row >= 0 && _rows[row].Kind == PanelRowKind.Slider && _rows[row].Interactive) { Select(row); Act(delta > 0 ? PanelKey.Right : PanelKey.Left); }
                    else Select(QuickPanelModel.Move(_rows, _selected, delta > 0 ? PanelKey.Up : PanelKey.Down));
                }
                return IntPtr.Zero;
            case 0x0113 when w == TimerMotion: // WM_TIMER
                {
                    var t = Math.Min(1.0, (_motion?.Elapsed.TotalMilliseconds ?? MotionMs) / MotionMs);
                    var e = 1 - Math.Pow(1 - t, 3); // ease-out, as KOS Start's
                    var dpi = (int)GetDpiForWindow(hwnd);
                    SetLayeredWindowAttributes(hwnd, 0, (byte)(90 + 165 * e), 2);
                    SetWindowPos(hwnd, IntPtr.Zero, _place.X + (int)Math.Round(SlidePx * dpi / 96.0 * (1 - e)), _place.Y, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE | NOZORDER | NOACTIVATE
                    if (t >= 1) KillTimer(hwnd, TimerMotion);
                }
                return IntPtr.Zero;
            case 0x0113 when w == TimerRefresh:
                if (GetForegroundWindow() != _game) { Close(); return IntPtr.Zero; } // the user went to another window
                _refresh();
                return IntPtr.Zero;
            case 0x02E0: // WM_DPICHANGED
                Relayout();
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    (int Row, PanelPart Part, int Level) HitAt(IntPtr l)
    {
        var dpi = (int)GetDpiForWindow(_hwnd);
        int x = (short)((long)l & 0xFFFF), y = (short)(((long)l >> 16) & 0xFFFF);
        return QuickPanelModel.Hit(_rows, _first, _count, x * 96 / dpi, y * 96 / dpi);
    }

    void Key(int vk, bool shift)
    {
        switch (vk)
        {
            case 0x1B: Close(); break; // Esc
            case 0x26: Select(QuickPanelModel.Move(_rows, _selected, PanelKey.Up)); break;
            case 0x28: Select(QuickPanelModel.Move(_rows, _selected, PanelKey.Down)); break;
            case 0x09: Select(QuickPanelModel.Move(_rows, _selected, shift ? PanelKey.Up : PanelKey.Down)); break; // Tab
            case 0x24: Select(QuickPanelModel.Move(_rows, _selected, PanelKey.Home)); break;
            case 0x23: Select(QuickPanelModel.Move(_rows, _selected, PanelKey.End)); break;
            case 0x25: Act(PanelKey.Left); break;
            case 0x27: Act(PanelKey.Right); break;
            case 0x0D: case 0x20: Act(PanelKey.Enter); break; // Enter, Space
        }
    }

    /// <summary>Draws the whole panel (also used to render it to an image without showing it).</summary>
    internal static void Paint(IntPtr hdc, int width, int height, int dpi, string title, IReadOnlyList<PanelRow> rows, int first, int count, int selected, int hover)
    {
        int S(int v) => v * dpi / 96;
        IntPtr Font(int size, int weight) => CreateFont(-S(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        IntPtr label = Font(14, 400), bold = Font(14, 600), small = Font(12, 400), head = Font(18, 600);
        var all = new Rect { Right = width, Bottom = height };
        Fill(hdc, all, Dark);
        SetBkMode(hdc, 1); // TRANSPARENT
        var old = SelectObject(hdc, head);
        Text(hdc, KosToolbox.Core.Text.Txt.PanelHeader, new Rect { Left = S(QuickPanelModel.Pad + 4), Top = 0, Right = S(80), Bottom = S(QuickPanelModel.HeaderHeight) }, Light, 0x0020 | 0x0004);
        SelectObject(hdc, small);
        Text(hdc, title, new Rect { Left = S(64), Top = 0, Right = width - S(56), Bottom = S(QuickPanelModel.HeaderHeight) }, S3, 0x0020 | 0x0004 | 0x8000);
        Text(hdc, KosToolbox.Core.Text.Txt.PanelEscHint, new Rect { Left = width - S(56), Top = 0, Right = width - S(QuickPanelModel.Pad + 4), Bottom = S(QuickPanelModel.HeaderHeight) }, S3, 0x0020 | 0x0004 | 0x0002);
        var top = QuickPanelModel.HeaderHeight + QuickPanelModel.Pad;
        for (var i = first; i < first + count && i < rows.Count; i++)
        {
            var r = rows[i];
            var h = r.Kind == PanelRowKind.Info ? QuickPanelModel.InfoHeight : QuickPanelModel.RowHeight;
            var box = new Rect { Left = S(QuickPanelModel.Pad - 4), Top = S(top), Right = width - S(QuickPanelModel.Pad - 4), Bottom = S(top + h) };
            if (r.Interactive && (i == selected || i == hover)) RoundFill(hdc, box, i == selected ? S2 : S1, S(10));
            var text = new Rect { Left = S(QuickPanelModel.Pad + 4), Top = S(top), Right = S(QuickPanelModel.ValueLeft - 6), Bottom = S(top + h) };
            var value = new Rect { Left = S(QuickPanelModel.ValueLeft), Top = S(top), Right = width - S(QuickPanelModel.Pad + 4), Bottom = S(top + h) };
            SelectObject(hdc, i == selected ? bold : label);
            var fore = r.Interactive || r.Kind == PanelRowKind.Info ? Light : S3;
            switch (r.Kind)
            {
                case PanelRowKind.Info:
                    SelectObject(hdc, small);
                    Text(hdc, r.Value, new Rect { Left = S(QuickPanelModel.Pad + 4), Top = S(top), Right = width - S(QuickPanelModel.Pad + 4), Bottom = S(top + h) }, S3, 0x0020 | 0x0004 | 0x0001 | 0x8000);
                    break;
                case PanelRowKind.Toggle:
                    Text(hdc, r.Label, text, fore, 0x0020 | 0x0004 | 0x8000);
                    {
                        int pw = S(34), ph = S(18), px = value.Right - pw, py = S(top) + (S(h) - ph) / 2;
                        var on = r.Level == 1;
                        RoundFill(hdc, new Rect { Left = px, Top = py, Right = px + pw, Bottom = py + ph }, on ? (r.Enabled ? Light : S3) : i == selected ? S1 : S2, ph);
                        var k = ph - S(6);
                        var kx = on ? px + pw - S(3) - k : px + S(3);
                        RoundFill(hdc, new Rect { Left = kx, Top = py + S(3), Right = kx + k, Bottom = py + S(3) + k }, on ? Dark : S3, k);
                        SelectObject(hdc, small);
                        Text(hdc, r.Value, value with { Right = px - S(8) }, S3, 0x0020 | 0x0004 | 0x0002 | 0x8000);
                    }
                    break;
                case PanelRowKind.Choice:
                    Text(hdc, r.Label, text, fore, 0x0020 | 0x0004 | 0x8000);
                    SelectObject(hdc, small);
                    if (r.Enabled)
                    {
                        Text(hdc, "‹", value with { Right = value.Left + S(QuickPanelModel.ArrowWidth) }, S3, 0x0020 | 0x0004 | 0x0001);
                        Text(hdc, "›", value with { Left = value.Right - S(QuickPanelModel.ArrowWidth) }, S3, 0x0020 | 0x0004 | 0x0001);
                    }
                    Text(hdc, r.Value, new Rect { Left = value.Left + S(QuickPanelModel.ArrowWidth), Top = value.Top, Right = value.Right - S(QuickPanelModel.ArrowWidth), Bottom = value.Bottom },
                        r.Enabled ? Light : S3, 0x0020 | 0x0004 | 0x0001 | 0x8000);
                    break;
                case PanelRowKind.Slider:
                    Text(hdc, r.Label, text, fore, 0x0020 | 0x0004 | 0x8000);
                    {
                        var (bl, br) = QuickPanelModel.Bar();
                        int y = S(top) + S(h) / 2, th = Math.Max(2, S(4));
                        RoundFill(hdc, new Rect { Left = S(bl), Top = y - th / 2, Right = S(br), Bottom = y - th / 2 + th }, i == selected ? S1 : S2, th);
                        var level = Math.Clamp(r.Level, 0, 100);
                        var fill = S(bl) + (S(br) - S(bl)) * level / 100;
                        if (level > 0) RoundFill(hdc, new Rect { Left = S(bl), Top = y - th / 2, Right = fill, Bottom = y - th / 2 + th }, r.Enabled ? Light : S3, th);
                        var knob = S(12);
                        RoundFill(hdc, new Rect { Left = fill - knob / 2, Top = y - knob / 2, Right = fill + knob / 2, Bottom = y + knob / 2 }, r.Enabled ? Light : S3, knob);
                        SelectObject(hdc, small);
                        Text(hdc, r.Value, value with { Left = S(br) + S(8) }, S3, 0x0020 | 0x0004 | 0x0002);
                    }
                    break;
                default: // Button
                    Text(hdc, r.Label, text with { Right = r.Value.Length > 0 ? text.Right : value.Right }, fore, 0x0020 | 0x0004 | 0x8000);
                    SelectObject(hdc, small);
                    if (r.Value.Length > 0) Text(hdc, r.Value, value, S3, 0x0020 | 0x0004 | 0x0002 | 0x8000);
                    break;
            }
            top += h;
        }
        if (first > 0 || first + count < rows.Count)
        {
            SelectObject(hdc, small);
            Text(hdc, KosToolbox.Core.Text.Txt.EngPanelPage(first + 1, first + count, rows.Count), new Rect { Left = 0, Top = height - S(QuickPanelModel.Pad + 2), Right = width - S(QuickPanelModel.Pad), Bottom = height }, S3, 0x0020 | 0x0004 | 0x0002);
        }
        SelectObject(hdc, old);
        foreach (var f in new[] { label, bold, small, head }) DeleteObject(f);
    }

    static void Fill(IntPtr hdc, Rect r, uint color)
    {
        var brush = CreateSolidBrush(color);
        FillRect(hdc, ref r, brush);
        DeleteObject(brush);
    }

    static void RoundFill(IntPtr hdc, Rect r, uint color, int radius)
    {
        var brush = CreateSolidBrush(color);
        var pen = CreatePen(0, 1, color);
        var oldBrush = SelectObject(hdc, brush);
        var oldPen = SelectObject(hdc, pen);
        RoundRect(hdc, r.Left, r.Top, r.Right, r.Bottom, radius, radius);
        SelectObject(hdc, oldBrush);
        SelectObject(hdc, oldPen);
        DeleteObject(brush);
        DeleteObject(pen);
    }

    static void Text(IntPtr hdc, string text, Rect r, uint color, uint format)
    {
        SetTextColor(hdc, color);
        DrawText(hdc, text, text.Length, ref r, format | 0x0800); // NOPREFIX
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int cbSize; public Rect rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }

    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
}
