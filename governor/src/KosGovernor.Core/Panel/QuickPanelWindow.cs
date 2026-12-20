using System.Diagnostics;
using System.Runtime.InteropServices;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// The quick panel's window: plain Windows API and GDI on the panel's own thread (<see cref="HotkeyThread"/>), made hidden in advance so
/// a key shows it at once. It covers the game's monitor: the game dimmed, the readings in big numbers, the blocks Game, Sound and Capture
/// (<see cref="QuickPanelModel.Layout"/>, drawn by <see cref="QuickPanelPaint"/> into a 32-bit surface with per-pixel alpha). It fades in
/// only while KOS's animations are on. Opened by its key it never takes the focus (as the engine's notices): a game in full screen
/// loses it when another window is activated, so the game stays the active window and the panel's keys (arrows, Enter, Space, Tab,
/// Shift+Tab, Home, End, Esc) are registered as hotkeys only while it is open. Mouse: click, wheel, and a click off the blocks closes it.
/// Esc, its key again or another window in front closes it. What it does goes to <see cref="QuickPanelHost"/> as a <see cref="PanelCommand"/>.
/// Opened by the controller (couch mode's hold of the logo button) it does take the focus, since many games stop reading the
/// controller without it, and gives it back to the game when it closes; the controller's buttons come through <see cref="Pad"/> and
/// the hints are theirs.
/// </summary>
internal sealed unsafe class QuickPanelWindow : IDisposable
{
    const string ClassName = "KosQuickPanel";
    static readonly IntPtr TimerMotion = 1, TimerRefresh = 2;
    const int MotionMs = 120;

    readonly WndProc _proc;
    readonly IntPtr _hwnd;
    readonly Action<PanelCommand> _run;
    readonly Action _refresh;
    readonly Action _closed;
    PanelData _data = new();
    IReadOnlyList<string> _items = QuickPanelSettings.AllItems;
    List<PanelRow> _rows = [];
    PanelLayout _layout = new(1, default, [], [], default);
    int _selected = -1, _hover = -1, _dpi = 96;
    string _title = "";
    bool _tracking;
    Stopwatch? _motion;
    byte _alpha = 255;
    (int X, int Y, int W, int H) _screen; // the monitor, in pixels
    IntPtr _game;
    int _gamePid; // whose window _game was when the panel opened
    bool _keyWarned, _byPad, _playStation;
    /// <summary>The controller took the selected row (a slider or a choice): Left and Right change it until it is let go.</summary>
    bool _held;
    /// <summary>The controller's hints as last drawn (null: the keys' hints): they are on the part drawn only whole.</summary>
    PadFoot? _hint;
    const int KeyId = 0x100;
    const uint ModShift = 0x0004;
    /// <summary>The panel's keys while it is open (no MOD_NOREPEAT: a held arrow repeats).</summary>
    static readonly (uint Mods, uint Vk)[] Keys =
        [(0, 0x1B), (0, 0x26), (0, 0x28), (0, 0x25), (0, 0x27), (0, 0x0D), (0, 0x20), (0, 0x09), (ModShift, 0x09), (0, 0x24), (0, 0x23)];

    /// <summary>The time from the key to the first frame painted, in ms (logged at each open).</summary>
    public double LastOpenMs { get; private set; }
    public bool IsOpen { get; private set; }
    /// <summary>Open by the controller: it has the focus, and the controller's buttons are its own.</summary>
    public bool ByPad => IsOpen && _byPad;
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
        _hwnd = CreateWindowEx(exStyle, ClassName, "KOS quick panel", 0x80000000, 0, 0, 200, 200, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero); // WS_POPUP
        if (_hwnd == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>Shows it over <paramref name="game"/>'s monitor with the data it has (fresh data follows through <see cref="Update"/>).
    /// <paramref name="byPad"/>: opened by the controller, so it takes the focus from the game; its hints show a PlayStation controller's signs
    /// when <paramref name="playStation"/>.</summary>
    public void Open(IntPtr game, string title, PanelData data, IReadOnlyList<string> items, bool animate, bool inCaptures, Stopwatch sinceKey, bool byPad = false, bool playStation = false)
    {
        (_title, _data, _items, _byPad, _playStation, _held) = (title, data, items, byPad, playStation, false);
        _rows = QuickPanelModel.Rows(data, items);
        _hover = -1;
        SetWindowDisplayAffinity(_hwnd, inCaptures ? 0u : 0x11u); // WDA_EXCLUDEFROMCAPTURE: not in screenshots or the replay
        var monitor = MonitorFromWindow(game != IntPtr.Zero ? game : GetForegroundWindow(), 2); // MONITOR_DEFAULTTONEAREST
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        _dpi = GetDpiForMonitor(monitor, 0, out var dx, out _) == 0 ? (int)dx : 96;
        var r = info.rcMonitor;
        _screen = (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        Relayout();
        _selected = QuickPanelModel.Move(_layout, _rows, -1, PanelKey.Home);
        IsOpen = true;
        _game = game;
        GetWindowThreadProcessId(game, out _gamePid);
        _motion = animate ? Stopwatch.StartNew() : null;
        _alpha = animate ? (byte)0 : (byte)255;
        Render(all: true);
        SetWindowPos(_hwnd, (IntPtr)(-1), r.Left, r.Top, _screen.W, _screen.H, 0x0040 | 0x0010); // HWND_TOPMOST, SWP_SHOWWINDOW | SWP_NOACTIVATE
        if (animate) SetTimer(_hwnd, TimerMotion, 15, IntPtr.Zero);
        // Without the focus the panel still works, but the game goes on reading the controller too
        if (byPad && !CouchHost.ToFront(_hwnd)) Log.Warn("Quick panel: Windows didn't give it the focus; the game may still read the controller.");
        for (var i = 0; i < Keys.Length; i++)
            if (!RegisterHotKey(_hwnd, KeyId + i, Keys[i].Mods, Keys[i].Vk) && !_keyWarned)
            {
                _keyWarned = true; // once: another program holds that key, the mouse still works for it
                Log.Warn($"Quick panel: key 0x{Keys[i].Vk:X2} is another program's hotkey ({Native.Win32Message(Marshal.GetLastWin32Error())}).");
            }
        LastOpenMs = sinceKey.Elapsed.TotalMilliseconds;
        SetTimer(_hwnd, TimerRefresh, 1000, IntPtr.Zero);
    }

    /// <summary>Fresh data (on the panel's thread): the rows follow, the selection stays on the same row when it still exists.</summary>
    public void Update(PanelData data)
    {
        if (!IsOpen) { _data = data; return; }
        var was = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null;
        _data = data;
        _rows = QuickPanelModel.Rows(data, _items);
        var before = Shape(_layout);
        Relayout();
        _selected = was is null ? -1 : QuickPanelModel.Find(_rows, was);
        // a taken row that is gone or can't be used any more is let go: the selection is another row's now
        if (_selected < 0 || !_rows[_selected].Interactive) (_selected, _held) = (QuickPanelModel.Move(_layout, _rows, -1, PanelKey.Home), false);
        if (_hover >= _rows.Count) _hover = -1;
        Render(all: Shape(_layout) != before); // the same places: only the cards are drawn again
    }

    /// <summary>Hides it and gives its keys back to the game; the focus too, when it took it and still has it.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        for (var i = 0; i < Keys.Length; i++) UnregisterHotKey(_hwnd, KeyId + i);
        KillTimer(_hwnd, TimerMotion);
        KillTimer(_hwnd, TimerRefresh);
        // Before it hides: the game gets the focus from this window, not whichever window Windows would pick next
        GetWindowThreadProcessId(_game, out var pid);
        if (QuickPanelModel.GivesFocusBack(_byPad, GetForegroundWindow() == _hwnd, _gamePid, pid)) CouchHost.ToFront(_game);
        ShowWindow(_hwnd, 0); // SW_HIDE
        Free();
        _closed();
    }

    /// <summary>Where everything is on this monitor (its size in logical pixels); the fonts follow the scale.</summary>
    void Relayout()
    {
        var layout = QuickPanelModel.Layout(_rows, _data, _screen.W * 96 / _dpi, _screen.H * 96 / _dpi);
        if (_fonts is null || layout.Scale != _layout.Scale || _fontsDpi != _dpi) { _fonts?.Dispose(); _fonts = new QuickPanelPaint.Fonts(layout.Scale, _dpi); _fontsDpi = _dpi; }
        _layout = layout;
    }

    /// <summary>A text of every box: when it changes the whole surface is drawn again, otherwise only the cards.</summary>
    static string Shape(PanelLayout l) => string.Join(";", l.Stats.Select(s => s.Box).Concat(l.Blocks.Select(b => b.Box)).Concat(l.Cells.Select(c => c.Box)));

    void Select(int row)
    {
        if (row == _selected) return;
        (_selected, _held) = (row, false); // another row (a key, the mouse): the one the controller took is let go
        Render(all: false);
    }

    void Act(PanelKey key)
    {
        if (_selected < 0 || _selected >= _rows.Count) return;
        if (QuickPanelModel.Key(_rows[_selected], key, _data) is { } command) Do(command);
    }

    /// <summary>A controller button (on the panel's thread), while it is open by the controller.</summary>
    public void Pad(PadKey key)
    {
        if (!ByPad) return;
        var step = QuickPanelModel.Pad(_layout, _rows, _selected, key, _data, _held);
        if (step.Close) { Close(); return; }
        if ((step.Selected, step.Held) != (_selected, _held))
        {
            // moved, taken or let go: the row's look and the foot's hints change with it (Render draws the whole when the hints differ)
            (_selected, _held) = (step.Selected, step.Held);
            Render(all: false);
        }
        if (step.Command is { } command) Do(command);
    }

    /// <summary>The controller in use is another (on the panel's thread): the hints show a PlayStation controller's signs, or Xbox's.</summary>
    public void PadSigns(bool playStation)
    {
        if (playStation == _playStation) return;
        _playStation = playStation;
        if (ByPad) Render(all: true);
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
            case 0x0014: // WM_ERASEBKGND: a layered window with its own surface draws nothing here
                return (IntPtr)1;
            case 0x0021: // WM_MOUSEACTIVATE: a click works without taking the focus from the game
                return (IntPtr)3; // MA_NOACTIVATE
            case 0x0010: // WM_CLOSE (Alt+F4 while it has the focus): it closes as Esc does; left to Windows the window would be destroyed, and the panel gone until the engine starts again
                Close();
                return IntPtr.Zero;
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
                    var (row, _, _) = HitAt((short)((long)l & 0xFFFF), (short)(((long)l >> 16) & 0xFFFF));
                    var hover = row >= 0 && _rows[row].Interactive ? row : -1;
                    if (hover != _hover) { _hover = hover; Render(all: false); }
                }
                return IntPtr.Zero;
            case 0x02A3: // WM_MOUSELEAVE
                _tracking = false;
                if (_hover != -1) { _hover = -1; Render(all: false); }
                return IntPtr.Zero;
            case 0x0201: // WM_LBUTTONDOWN
                {
                    var (row, part, level) = HitAt((short)((long)l & 0xFFFF), (short)(((long)l >> 16) & 0xFFFF));
                    if (part == PanelPart.Outside) { Close(); return IntPtr.Zero; } // off the blocks: the game again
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
                    var (row, _, _) = HitAt(screen.X, screen.Y);
                    if (row >= 0 && _rows[row].Kind == PanelRowKind.Slider && _rows[row].Interactive) { Select(row); Act(delta > 0 ? PanelKey.Right : PanelKey.Left); }
                    else Select(QuickPanelModel.Move(_layout, _rows, _selected, delta > 0 ? PanelKey.Up : PanelKey.Down));
                }
                return IntPtr.Zero;
            case 0x0113 when w == TimerMotion: // WM_TIMER: the fade in, through the whole surface's own alpha
                {
                    var t = Math.Min(1.0, (_motion?.Elapsed.TotalMilliseconds ?? MotionMs) / MotionMs);
                    _alpha = (byte)Math.Round(255 * (1 - Math.Pow(1 - t, 3))); // ease-out, as KOS Start's
                    Fade();
                    if (t >= 1) KillTimer(hwnd, TimerMotion);
                }
                return IntPtr.Zero;
            case 0x0113 when w == TimerRefresh:
                if (QuickPanelModel.ClosesFor(GetForegroundWindow(), _game, _hwnd, _byPad)) { Close(); return IntPtr.Zero; } // the user went to another window
                _refresh();
                return IntPtr.Zero;
            case 0x02E0: // WM_DPICHANGED
                _dpi = (int)((long)w & 0xFFFF);
                Relayout();
                Render(all: true);
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    /// <summary>The part under a point of the window (pixels from its top left, which is the monitor's).</summary>
    (int Row, PanelPart Part, int Level) HitAt(int x, int y) => QuickPanelModel.Hit(_layout, _rows, x * 96 / _dpi, y * 96 / _dpi);

    void Key(int vk, bool shift)
    {
        var selected = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null;
        switch (vk)
        {
            case 0x1B: Close(); break; // Esc
            case 0x26: Select(QuickPanelModel.Move(_layout, _rows, _selected, PanelKey.Up)); break;
            case 0x28: Select(QuickPanelModel.Move(_layout, _rows, _selected, PanelKey.Down)); break;
            case 0x09: Select(QuickPanelModel.Move(_layout, _rows, _selected, shift ? PanelKey.BackTab : PanelKey.Tab)); break;
            case 0x24: Select(QuickPanelModel.Move(_layout, _rows, _selected, PanelKey.Home)); break;
            case 0x23: Select(QuickPanelModel.Move(_layout, _rows, _selected, PanelKey.End)); break;
            // Left and Right change a slider or a choice; on a switch or a button they go to the tile beside it
            case 0x25 or 0x27:
                var key = vk == 0x25 ? PanelKey.Left : PanelKey.Right;
                if (selected is { Steps: true }) Act(key);
                else Select(QuickPanelModel.Move(_layout, _rows, _selected, key));
                break;
            case 0x0D: case 0x20: Act(PanelKey.Enter); break; // Enter, Space
        }
    }

    // The surface: the monitor's size, 32 bits with alpha, made at open and freed at close.
    QuickPanelPaint.Fonts? _fonts;
    int _fontsDpi;
    IntPtr _dc, _bitmap, _oldBitmap, _bits;
    (int W, int H) _dib;

    void Free()
    {
        _fonts?.Dispose();
        _fonts = null;
        if (_dc == IntPtr.Zero) return;
        SelectObject(_dc, _oldBitmap); DeleteObject(_bitmap); DeleteDC(_dc);
        (_dc, _bitmap, _bits, _dib) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, (0, 0));
    }

    /// <summary>
    /// Draws into the surface and hands it to Windows. <paramref name="all"/>: everything (at open, or when the places changed); otherwise
    /// only the reading cards and the blocks are cleared, drawn and given their alpha again (a selection, a hover, a new reading).
    /// </summary>
    void Render(bool all)
    {
        if (!IsOpen && !all) return;
        int w = _screen.W, h = _screen.H;
        if (w <= 0 || h <= 0) return;
        if (_dib != (w, h))
        {
            Free();
            var info = new QuickPanelPaint.BitmapInfoHeader { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            _dc = CreateCompatibleDC(IntPtr.Zero);
            _bitmap = QuickPanelPaint.CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero) { Log.Warn($"Quick panel: no surface of {w}x{h} ({Native.Win32Message(Marshal.GetLastWin32Error())})."); DeleteDC(_dc); _dc = IntPtr.Zero; return; }
            _oldBitmap = SelectObject(_dc, _bitmap);
            _dib = (w, h);
            all = true;
        }
        if (_fonts is null) { _fonts = new QuickPanelPaint.Fonts(_layout.Scale, _dpi); _fontsDpi = _dpi; }
        var hint = _byPad ? QuickPanelModel.Foot(_layout, _rows, _selected, _held) : (PadFoot?)null;
        if (hint != _hint) { _hint = hint; all = true; } // what A and Y do follows the selected row, and whether it is taken
        var px = new Span<uint>((void*)_bits, w * h);
        var cards = QuickPanelPaint.Cards(_layout, _dpi).ToList();
        if (all)
        {
            px.Clear();
            QuickPanelPaint.Paint(_dc, _layout, _dpi, _title, _rows, _selected, _hover, _fonts, partsOnly: false, _hint, _playStation);
            QuickPanelPaint.Alpha(px, w, new Rect { Right = w, Bottom = h }, cards);
        }
        else
        {
            foreach (var c in cards)
                for (var y = Math.Max(0, c.Top); y < Math.Min(h, c.Bottom); y++)
                {
                    int left = Math.Clamp(c.Left, 0, w), right = Math.Clamp(c.Right, 0, w);
                    px.Slice(y * w + left, right - left).Clear();
                }
            QuickPanelPaint.Paint(_dc, _layout, _dpi, _title, _rows, _selected, _hover, _fonts, partsOnly: true, _hint); // a taken row keeps its look
            foreach (var c in cards) QuickPanelPaint.Alpha(px, w, c, [c]);
        }
        var at = new Point { X = _screen.X, Y = _screen.Y };
        var size = new Point { X = w, Y = h };
        var zero = new Point();
        var blend = new Blend { Op = 0, Flags = 0, Alpha = _alpha, Format = 1 }; // AC_SRC_OVER, AC_SRC_ALPHA
        if (!UpdateLayeredWindow(_hwnd, IntPtr.Zero, &at, &size, _dc, &zero, 0, &blend, 2)) // ULW_ALPHA
            Log.Warn($"Quick panel: UpdateLayeredWindow failed ({Native.Win32Message(Marshal.GetLastWin32Error())}).");
    }

    /// <summary>The fade: the same surface, only its overall alpha changes.</summary>
    void Fade()
    {
        var blend = new Blend { Op = 0, Flags = 0, Alpha = _alpha, Format = 1 };
        UpdateLayeredWindow(_hwnd, IntPtr.Zero, null, null, IntPtr.Zero, null, 0, &blend, 2);
    }

    public void Dispose()
    {
        Free();
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int cbSize; public Rect rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Blend { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, Point* at, Point* size, IntPtr src, Point* from, uint key, Blend* blend, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
}
