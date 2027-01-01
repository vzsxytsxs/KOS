using System.Diagnostics;
using System.Runtime.InteropServices;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// The screenshot overlay, plain Windows API (the engine is Native AOT): the screen frozen at the hotkey, dimmed outside the selection;
/// drag to select (or the whole monitor for the full-screen key), then a bar: pen, line, arrow, rectangle, marker, text, color, undo, copy,
/// copy text, save, close. Keys: Esc closes (or stops the reading, or drops the text being typed), Ctrl+C or Enter copies, Ctrl+Shift+C
/// copies the text, Ctrl+S saves, Ctrl+Z undoes. One per thread; its
/// thread is per-monitor DPI aware, so coordinates are physical pixels on every monitor.
/// </summary>
internal sealed unsafe class ScreenshotOverlay : IDisposable
{
    const uint WsPopup = 0x80000000, WsExTopmost = 0x8, WsExToolWindow = 0x80;
    const uint WmPaint = 0xF, WmKeyDown = 0x100, WmChar = 0x102, WmMouseMove = 0x200, WmLButtonDown = 0x201, WmLButtonUp = 0x202,
        WmRButtonUp = 0x205, WmSetCursor = 0x20, WmEraseBkgnd = 0x14, WmActivate = 0x6, WmTextRead = 0x8001; // WM_APP + 1
    const uint SrcCopy = 0x00CC0020, CaptureBlt = 0x40000000;

    readonly WndProc _proc;
    readonly Func<ScreenshotSettings> _settings;
    readonly Action<string, string, bool> _notify;
    readonly IntPtr _hwnd;
    Image? _orig, _work, _dim, _frame;
    ShotRect _screen, _selection, _monitor;
    bool _selecting, _editing, _drawing;
    volatile bool _open; // read by other threads (the harness)
    int _startX, _startY, _hover = -1, _colorIndex, _monitorDpi = 96;
    ShotRect _dirty; // what the last paint showed of the selection, its labels and the bar: repainted with what replaces it
    ShotTool _tool = ShotTool.None;
    readonly List<ShotMark> _marks = new();
    List<(int X, int Y)>? _stroke;
    LiveStroke? _live; // a pen or marker stroke being drawn: each move draws and repaints only its new segment
    ShotLayout.Handle _drag; // an edge, corner or the whole selection being dragged after the selection was made
    ShotRect _dragFrom;      // the selection when that drag began
    (int X, int Y) _dragAt, _mouse;
    (int X, int Y)? _textAt;
    string _text = "";
    Stopwatch? _freeze;
    Task<string>? _reading; // Copy text: KosOcr.exe is reading the selection; until it ends only Esc and closing do something
    CancellationTokenSource? _stopReading;

    /// <summary>Milliseconds from the hotkey to the frozen screen painted, for the last capture (log, harness).</summary>
    public double LastFreezeMs { get => Volatile.Read(ref _lastFreezeMs); private set => Volatile.Write(ref _lastFreezeMs, value); }
    double _lastFreezeMs;
    public IntPtr Handle => _hwnd;
    public bool IsOpen => _open;
    public ShotRect Selection => _selection;
    public IReadOnlyList<ShotMark> Marks => _marks;
    /// <summary>For the tests: how many times the whole selection was rebuilt, and the last area asked to be repainted.</summary>
    internal int FullRedraws { get; private set; }
    internal ShotRect LastInvalidated { get; private set; }
    internal Task<string>? Reading => _reading;
    // the tests put their own in: they never touch the user's clipboard
    internal Func<int[], int, int, CancellationToken, string> Read = ScreenTextReader.Read;
    internal Func<uint, byte[], string, string, bool> PutOnClipboard;
    /// <summary>A notice whose text goes to no log.</summary>
    internal Action<string, string> NotifyPrivate = (_, _) => { };

    public ScreenshotOverlay(Func<ScreenshotSettings> settings, Action<string, string, bool> notify, bool window = true)
    {
        _settings = settings;
        _notify = notify;
        _proc = Proc;
        PutOnClipboard = Put;
        if (!window) return;
        var cls = new WndClassEx
        {
            cbSize = Marshal.SizeOf<WndClassEx>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = GetModuleHandle(null),
            lpszClassName = "KosEngine.Screenshot", hCursor = LoadCursor(IntPtr.Zero, (IntPtr)32515), // IDC_CROSS
        };
        RegisterClassEx(ref cls);
        // created hidden ahead of time: at the hotkey only the capture and the first paint stand between the key and the frozen screen
        _hwnd = CreateWindowEx(WsExTopmost | WsExToolWindow, cls.lpszClassName, "KOS screenshot", WsPopup, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, cls.hInstance, IntPtr.Zero);
    }

    // ---------- capture ----------

    /// <summary>Freezes the screen: every monitor into one image; <paramref name="full"/> selects the monitor under the mouse at once.</summary>
    public void Begin(bool full, Stopwatch? since = null)
    {
        _freeze = since ?? Stopwatch.StartNew();
        _screen = new ShotRect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(76) + GetSystemMetrics(78), GetSystemMetrics(77) + GetSystemMetrics(79));
        Ensure(ref _orig, _screen.Width, _screen.Height);
        var screenDc = GetDC(IntPtr.Zero);
        try { BitBlt(_orig!.Dc, 0, 0, _screen.Width, _screen.Height, screenDc, _screen.Left, _screen.Top, SrcCopy | CaptureBlt); }
        finally { ReleaseDC(IntPtr.Zero, screenDc); }
        Prepare(_screen);
        GetCursorPos(out var cursor);
        _monitor = MonitorAt(cursor.X, cursor.Y);
        if (full) Select(_monitor);
        Show();
    }

    /// <summary>Starts from given pixels instead of the screen (the probe and the frame renders).</summary>
    public void Load(int[] pixels, ShotRect screen)
    {
        Ensure(ref _orig, screen.Width, screen.Height);
        if (pixels.Length != _orig!.Pixels.Length) throw new ArgumentException("The pixels don't match the screen size.");
        pixels.CopyTo(_orig.Pixels);
        Prepare(screen);
    }

    /// <summary>The dimmed copy and a clean state, from the frozen pixels in the original image.</summary>
    void Prepare(ShotRect screen)
    {
        _screen = screen;
        Ensure(ref _work, screen.Width, screen.Height);
        Ensure(ref _dim, screen.Width, screen.Height);
        Ensure(ref _frame, screen.Width, screen.Height);
        var dim = _dim!.Pixels;
        var src = _orig!.Pixels;
        for (var i = 0; i < src.Length; i++)
        {
            var p = src[i];
            dim[i] = unchecked((int)0xFF000000) | ((((p >> 16) & 0xFF) * 9 / 20) << 16) | ((((p >> 8) & 0xFF) * 9 / 20) << 8) | ((p & 0xFF) * 9 / 20);
        }
        StopReading();
        _marks.Clear();
        (_selection, _selecting, _editing, _drawing, _stroke, _live, _textAt, _text, _tool, _hover) = (default, false, false, false, null, null, null, "", ShotTool.None, -1);
        _drag = ShotLayout.Handle.None;
        _monitor = screen with { Left = 0, Top = 0, Right = screen.Width, Bottom = screen.Height };
        Redraw();
    }

    void Show()
    {
        if (_hwnd == IntPtr.Zero) return;
        _open = true;
        SetWindowPos(_hwnd, (IntPtr)(-1), _screen.Left, _screen.Top, _screen.Width, _screen.Height, 0x0040); // HWND_TOPMOST, SWP_SHOWWINDOW
        SetForegroundWindow(_hwnd); // a hotkey's thread may take the foreground
        _dirty = Visual();
        InvalidateRect(_hwnd, IntPtr.Zero, false);
        UpdateWindow(_hwnd);       // paints now: the frozen screen is up when this returns
        if (_freeze is { } sw)
        {
            LastFreezeMs = sw.Elapsed.TotalMilliseconds;
            Log.Info($"Screenshot: the screen froze {LastFreezeMs:F0} ms after the hotkey ({_screen.Width}×{_screen.Height}).");
            _freeze = null;
        }
    }

    public void Close()
    {
        _open = false;
        StopReading();
        (_stroke, _live, _textAt, _selecting, _drawing, _drag) = (null, null, null, false, false, ShotLayout.Handle.None);
        if (_hwnd == IntPtr.Zero) return;
        (_editing, _selection) = (false, default); // the windowless probe keeps its images for the frame renders
        ShowWindow(_hwnd, 0);
        ReleaseCapture();
        FreeImages(); // four screen-sized images: the engine doesn't keep them between screenshots
    }

    void FreeImages()
    {
        foreach (var i in new[] { _orig, _work, _dim, _frame }) i?.Dispose();
        (_orig, _work, _dim, _frame) = (null, null, null, null);
    }

    ShotRect MonitorAt(int x, int y)
    {
        var m = MonitorFromPoint(new Point { X = x, Y = y }, 2);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (m == IntPtr.Zero || !GetMonitorInfo(m, ref info)) return new ShotRect(0, 0, _screen.Width, _screen.Height);
        // the bar and labels are sized for the monitor they're on, not for the window, which spans every monitor
        _monitorDpi = GetDpiForMonitor(m, 0, out var dpi, out _) == 0 && dpi >= 96 ? (int)dpi : 96;
        return new ShotRect(info.rcMonitor.Left - _screen.Left, info.rcMonitor.Top - _screen.Top, info.rcMonitor.Right - _screen.Left, info.rcMonitor.Bottom - _screen.Top);
    }

    // ---------- editing ----------

    public void Select(ShotRect r)
    {
        _selection = r.Intersect(new ShotRect(0, 0, _screen.Width, _screen.Height));
        _editing = !_selection.IsEmpty;
        var center = (_selection.Left + _selection.Width / 2, _selection.Top + _selection.Height / 2);
        if (_hwnd != IntPtr.Zero) _monitor = MonitorAt(center.Item1 + _screen.Left, center.Item2 + _screen.Top);
        Redraw();
    }

    public void Add(ShotMark m) { _marks.Add(m); Redraw(); }

    public int Color => ShotDrawing.Palette[_colorIndex];

    /// <summary>Rebuilds the selection in the work image: the frozen screen, then every mark (and the one being drawn). Only the
    /// selection: nothing else of the work image is ever shown, copied or saved.</summary>
    void Redraw()
    {
        if (_orig is null || _work is null || _selection.IsEmpty) return;
        FullRedraws++;
        var (s, w) = (_selection, _work.Width);
        for (var y = s.Top; y < s.Bottom; y++) _orig.Pixels.Slice(y * w + s.Left, s.Width).CopyTo(_work.Pixels.Slice(y * w + s.Left, s.Width));
        foreach (var m in Pending()) DrawMark(m, s);
    }

    IEnumerable<ShotMark> Pending()
    {
        foreach (var m in _marks) yield return m;
        if (_stroke is { Count: > 0 } s) yield return new ShotMark(_tool, Color, s);
        if (_textAt is { } at) yield return new ShotMark(ShotTool.Text, Color, [at], _text + "|");
    }

    void DrawMark(ShotMark m, ShotRect clip)
    {
        if (m.Tool != ShotTool.Text) { ShotDrawing.Draw(_work!.Pixels, _work.Width, _work.Height, m, clip); return; }
        if (string.IsNullOrEmpty(m.Text)) return;
        var font = CreateFont(-Scale(22), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        var old = SelectObject(_work!.Dc, font);
        SetBkMode(_work.Dc, 1);
        SetTextColor(_work.Dc, ColorRef(m.Color));
        var r = new Rect { Left = m.Points[0].X, Top = m.Points[0].Y, Right = clip.Right, Bottom = clip.Bottom };
        DrawText(_work.Dc, m.Text, -1, ref r, 0x10); // DT_WORDBREAK, clipped to the rest of the selection
        SelectObject(_work.Dc, old);
        DeleteObject(font);
        // GDI leaves the alpha byte at 0 where it wrote: the files and the clipboard take the color only, so that's harmless
    }

    /// <summary>The selection with its marks, as pixels (what is copied and saved).</summary>
    public (int Width, int Height, int[] Pixels) Result()
    {
        Commit();
        return (_selection.Width, _selection.Height, Cut(_work!));
    }

    /// <summary>The selection's pixels of an image.</summary>
    int[] Cut(Image from)
    {
        var s = _selection;
        var px = new int[s.Width * s.Height];
        for (var y = 0; y < s.Height; y++) from.Pixels.Slice((s.Top + y) * from.Width + s.Left, s.Width).CopyTo(px.AsSpan(y * s.Width, s.Width));
        return px;
    }

    void Commit()
    {
        if (_textAt is { } at && _text.Length > 0) _marks.Add(new ShotMark(ShotTool.Text, Color, [at], _text));
        (_textAt, _text) = (null, "");
        Redraw();
    }

    public void Undo()
    {
        if (_textAt is not null) { (_textAt, _text) = (null, ""); }
        else if (_marks.Count > 0) _marks.RemoveAt(_marks.Count - 1);
        Redraw();
    }

    public bool Copy()
    {
        EngineMemory.TrimSoon(); // the pixels and the DIB are large arrays an idle engine would keep
        var (w, h, px) = Result();
        return PutOnClipboard(8, ImageFiles.Dib(w, h, px), KosToolbox.Core.Text.Txt.EngShotNotCopied, KosToolbox.Core.Text.Txt.EngShotClipboardRefused); // CF_DIB
    }

    /// <summary>Puts one format on the clipboard; what can't be put is said with <paramref name="title"/>.</summary>
    bool Put(uint format, byte[] data, string title, string refused)
    {
        // The memory first: a failure here leaves the user's clipboard as it was
        var mem = GlobalAlloc(0x0002, (UIntPtr)data.Length); // GMEM_MOVEABLE
        if (mem == IntPtr.Zero) { _notify(title, KosToolbox.Core.Text.Txt.EngShotNoMemory, true); return false; }
        var p = GlobalLock(mem);
        if (p == IntPtr.Zero) { GlobalFree(mem); _notify(title, KosToolbox.Core.Text.Txt.EngShotNoMemory, true); return false; }
        Marshal.Copy(data, 0, p, data.Length);
        GlobalUnlock(mem);
        if (!OpenClipboard(_hwnd)) { GlobalFree(mem); _notify(title, KosToolbox.Core.Text.Txt.EngShotClipboardBusy, true); return false; }
        try
        {
            EmptyClipboard();
            if (SetClipboardData(format, mem) == IntPtr.Zero) { GlobalFree(mem); _notify(title, refused, true); return false; } // the clipboard owns it when this succeeds
            return true;
        }
        finally { CloseClipboard(); }
    }

    // ---------- copy text ----------

    /// <summary>Starts reading the text of the selection, from the frozen screen without the drawings; <see cref="TextRead"/> ends it.</summary>
    void CopyText()
    {
        if (_reading is not null) return;
        var (w, h) = (_selection.Width, _selection.Height);
        if (ScreenTextReader.TooLarge(w, h))
        {
            _notify(KosToolbox.Core.Text.Txt.EngShotTextNotCopied, KosToolbox.Core.Text.Txt.EngShotTextTooLarge, true);
            return;
        }
        var (px, stop, since) = (Cut(_orig!), new CancellationTokenSource(), Stopwatch.StartNew());
        _stopReading = stop;
        _reading = Task.Run(() =>
        {
            var text = Read(px, w, h, stop.Token);
            Log.Info($"Screenshot: {w}×{h} read in {since.ElapsedMilliseconds} ms."); // never the text
            return text;
        });
        if (_hwnd != IntPtr.Zero) _reading.ContinueWith(_ => PostMessage(_hwnd, WmTextRead, IntPtr.Zero, IntPtr.Zero), TaskScheduler.Default);
    }

    /// <summary>The reading ended (on the overlay's thread): the text goes to the clipboard and the overlay closes. With no text, a failure
    /// or no time left the clipboard isn't touched and the overlay stays, for another try or another area.</summary>
    internal void TextRead()
    {
        if (_reading is not { IsCompleted: true } read) return; // stopped meanwhile, or a newer one is running
        StopReading();
        Invalidate();
        string text, problem = KosToolbox.Core.Text.Txt.EngShotNoText;
        try { text = read.GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            Log.Warn($"Screenshot: the text wasn't read: {ex.Message}");
            (text, problem) = ("", ex is TimeoutException ? KosToolbox.Core.Text.Txt.EngShotTextTooLong : KosToolbox.Core.Text.Txt.EngShotTextFailed);
        }
        if (text.Length == 0) { _notify(KosToolbox.Core.Text.Txt.EngShotTextNotCopied, problem, true); return; }
        var data = System.Text.Encoding.Unicode.GetBytes(text.Replace("\n", "\r\n") + "\0");
        if (!PutOnClipboard(13, data, KosToolbox.Core.Text.Txt.EngShotTextNotCopied, KosToolbox.Core.Text.Txt.EngShotTextRefused)) return; // CF_UNICODETEXT
        Close();
        NotifyPrivate(KosToolbox.Core.Text.Txt.EngShotTextCopied, Start(text));
    }

    /// <summary>Ends a reading, its process too; what it still answers is dropped.</summary>
    void StopReading()
    {
        if (_reading is null) return;
        _stopReading!.Cancel();
        (_reading, _stopReading) = (null, null);
        EngineMemory.TrimSoon(); // the pixels
    }

    /// <summary>The start of the text, on one line, for the notice.</summary>
    internal static string Start(string text)
    {
        const int most = 80;
        var line = text.Replace('\n', ' ');
        return line.Length <= most ? line : line[..(char.IsHighSurrogate(line[most - 1]) ? most - 1 : most)].TrimEnd() + "…";
    }

    /// <summary>Saves as the signed-in user (impersonating Explorer's token): the file is theirs, and a link planted in their folder can't
    /// turn this elevated process's write into a write somewhere else. A new file every time, never one that exists.</summary>
    public string? Save(Func<Func<string>, string>? asUser = null)
    {
        EngineMemory.TrimSoon(); // the pixels and the PNG are large arrays an idle engine would keep
        var (w, h, px) = Result();
        var s = _settings();
        var format = Array.IndexOf(ScreenshotSettings.Formats, s.Format) >= 0 ? s.Format : "png";
        var bytes = ImageFiles.Encode(format, w, h, px);
        try
        {
            return (asUser ?? UserLaunch.AsShellUser)(() => Write(s.Folder, format, bytes, DateTime.Now));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warn($"Screenshot: not saved: {ex.Message}");
            _notify(KosToolbox.Core.Text.Txt.EngShotNotSaved, ex.Message, true);
            return null;
        }
    }

    /// <summary>Where screenshots go when no folder was chosen: the user's Pictures\Screenshots (read as the user).</summary>
    internal static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    /// <summary>Writes the file in the folder (created if needed), under the first free name. Runs as the user.</summary>
    internal static string Write(string? folder, string format, byte[] bytes, DateTime at)
    {
        var dir = folder ?? DefaultFolder;
        if (ScreenshotSettings.FolderProblem(dir) is { } problem) throw new InvalidOperationException(problem);
        Directory.CreateDirectory(dir);
        for (var attempt = 1; attempt <= 100; attempt++)
        {
            var path = Path.Combine(dir, ShotLayout.FileName(at, format, attempt));
            try
            {
                using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                f.Write(bytes);
                return path;
            }
            catch (IOException) when (File.Exists(path)) { /* that name is taken: the next number */ }
        }
        throw new IOException(KosToolbox.Core.Text.Txt.EngShotNoFileName);
    }

    // ---------- window ----------

    IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        try
        {
            switch (msg)
            {
                case WmEraseBkgnd: return (IntPtr)1;
                case WmPaint:
                    var dc = BeginPaint(hwnd, out var ps);
                    Paint(dc, new ShotRect(ps.rcPaint.Left, ps.rcPaint.Top, ps.rcPaint.Right, ps.rcPaint.Bottom));
                    EndPaint(hwnd, ref ps);
                    return IntPtr.Zero;
                case WmActivate when (w.ToInt64() & 0xFFFF) == 0 && _open && !_drawing:
                    return IntPtr.Zero; // stays up when another window takes the focus; Esc or the bar closes it
                case WmLButtonDown: Down(X(l), Y(l)); return IntPtr.Zero;
                case WmMouseMove: Move(X(l), Y(l)); return IntPtr.Zero;
                case WmLButtonUp: Up(X(l), Y(l)); return IntPtr.Zero;
                case WmRButtonUp: Close(); return IntPtr.Zero;
                case WmKeyDown: Key((int)w); return IntPtr.Zero;
                case WmChar: Char((char)w); return IntPtr.Zero;
                case WmTextRead: TextRead(); return IntPtr.Zero;
                case WmSetCursor:
                    SetCursor(LoadCursor(IntPtr.Zero, (IntPtr)CursorId()));
                    return (IntPtr)1;
            }
        }
        catch (Exception ex) { Log.Warn($"Screenshot: {ex.Message}"); Close(); } // a screenshot problem never takes the engine down
        return DefWindowProc(hwnd, msg, w, l);
    }

    static int X(IntPtr l) => (short)(l.ToInt64() & 0xFFFF);
    static int Y(IntPtr l) => (short)((l.ToInt64() >> 16) & 0xFFFF);

    // internal: the tests drive the windowless overlay with them
    internal void Down(int x, int y)
    {
        if (_editing && Bar().FirstOrDefault(b => b.Rect.Contains(x, y)) is { Rect.IsEmpty: false } hit)
        {
            if (_reading is null || hit.Button == ShotLayout.Button.Close) Press(hit.Button);
            return;
        }
        if (_reading is not null) return;
        SetCapture(_hwnd);
        // a press while a stroke is still open (its button-up never came: capture lost) drops that stroke before anything redraws
        if (_drawing) (_drawing, _stroke, _live) = (false, null, null);
        // the selection, once made, behaves like a window: its border resizes it, and with no drawing tool on a drag inside moves it
        if (_editing && ShotLayout.HandleAt(_selection, x, y, ShotLayout.Grip(Dpi), moveInside: _tool == ShotTool.None) is var handle and not ShotLayout.Handle.None)
        {
            Commit();
            (_drag, _dragFrom, _dragAt) = (handle, _selection, (x, y));
            Invalidate(); // what Commit redrew (a typed text, a dropped open stroke) shows now, not at the first drag move
            return;
        }
        if (_editing && _tool != ShotTool.None && _selection.Contains(x, y))
        {
            if (_tool == ShotTool.Text) { Commit(); (_textAt, _text) = ((x, y), ""); Redraw(); Invalidate(); return; }
            Commit();
            (_drawing, _stroke) = (true, [(x, y)]);
            if (_tool is ShotTool.Pen or ShotTool.Marker && _work is not null)
            {
                _live = new LiveStroke(_work.Width, _selection, _tool, Color);
                _live.Add(_work.Pixels, (x, y));   // the work image holds the committed marks (Commit redrew it): the stroke goes on top
            }
            else Redraw();
            Invalidate();
            return;
        }
        Commit();
        (_selecting, _editing, _startX, _startY) = (true, false, x, y);
        _selection = ShotRect.FromPoints(x, y, x, y);
        Redraw(); Invalidate();
    }

    internal void Move(int x, int y)
    {
        _mouse = (x, y);
        var hover = _editing ? Bar().FindIndex(b => b.Rect.Contains(x, y)) : -1;
        if (hover != _hover) { _hover = hover; Invalidate(); }
        if (_hwnd != IntPtr.Zero) SetCursor(LoadCursor(IntPtr.Zero, (IntPtr)CursorId()));
        if (_reading is not null) return; // a drag already under way waits too
        if (_drag != ShotLayout.Handle.None) DragTo(x, y);
        else if (_selecting) { _selection = ShotRect.FromPoints(_startX, _startY, x, y).Intersect(new ShotRect(0, 0, _screen.Width, _screen.Height)); Redraw(); Invalidate(); }
        else if (_drawing && _stroke is { } s)
        {
            (int, int) p = (Math.Clamp(x, _selection.Left, _selection.Right - 1), Math.Clamp(y, _selection.Top, _selection.Bottom - 1));
            if (_live is not null) { s.Add(p); InvalidateOnly(_live.Add(_work!.Pixels, p)); return; }
            if (s.Count == 1) s.Add(p); else s[^1] = p;
            Redraw(); Invalidate();
        }
    }

    /// <summary>Resizes or moves the selection with the drag; a move takes the drawings along, so they keep their place inside the area
    /// (a resize leaves them where they are on the screen: it only changes what is cut out). The bar follows to the selection's monitor.</summary>
    void DragTo(int x, int y)
    {
        var to = ShotLayout.Drag(_dragFrom, _drag, x - _dragAt.X, y - _dragAt.Y, new ShotRect(0, 0, _screen.Width, _screen.Height), ShotLayout.MinSize(Dpi));
        if (to == _selection) return;
        if (_drag == ShotLayout.Handle.Move)
        {
            var (dx, dy) = (to.Left - _selection.Left, to.Top - _selection.Top);
            for (var i = 0; i < _marks.Count; i++) _marks[i] = ShotLayout.Offset(_marks[i], dx, dy);
        }
        _selection = to;
        FollowMonitor();
        Redraw(); Invalidate();
    }

    /// <summary>The monitor under the selection's center: the bar and its sizes go there.</summary>
    void FollowMonitor()
    {
        if (_hwnd != IntPtr.Zero && !_selection.IsEmpty) _monitor = MonitorAt(_selection.Left + _selection.Width / 2 + _screen.Left, _selection.Top + _selection.Height / 2 + _screen.Top);
    }

    /// <summary>The bar's arrow, a handle's resize or move arrows, the text I-beam or the drawing cross.</summary>
    int CursorId()
    {
        if (_hover >= 0) return 32512; // IDC_ARROW
        var h = _drag != ShotLayout.Handle.None ? _drag
            : _editing && !_drawing && !_selecting ? ShotLayout.HandleAt(_selection, _mouse.X, _mouse.Y, ShotLayout.Grip(Dpi), _tool == ShotTool.None) : ShotLayout.Handle.None;
        return ShotLayout.CursorFor(h) is var c and not 0 ? c : _tool == ShotTool.Text && _editing ? 32513 : 32515; // I-beam, cross
    }

    /// <summary>Repaints just <paramref name="r"/> (a stroke's new segment: the selection's border, label and bar don't move).</summary>
    void InvalidateOnly(ShotRect r)
    {
        LastInvalidated = r;
        if (_hwnd == IntPtr.Zero || r.IsEmpty) return;
        var u = new Rect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        InvalidateArea(_hwnd, ref u, false);
    }

    internal void Up(int x, int y)
    {
        ReleaseCapture();
        if (_drag != ShotLayout.Handle.None)
        {
            _drag = ShotLayout.Handle.None;
            Select(_selection);
            Invalidate();
        }
        else if (_selecting)
        {
            _selecting = false;
            Select(_selection.Width < 4 || _selection.Height < 4 ? _monitor : _selection); // a click selects the whole monitor
            Redraw(); Invalidate();
        }
        else if (_drawing)
        {
            _drawing = false;
            if (_stroke is { Count: > 0 } s) _marks.Add(new ShotMark(_tool, Color, s));
            (_stroke, _live) = (null, null);
            Redraw(); Invalidate();
        }
    }

    void Key(int vk) => Key(vk, ctrl: GetKeyState(0x11) < 0, shift: GetKeyState(0x10) < 0);

    internal void Key(int vk, bool ctrl, bool shift)
    {
        if (_reading is not null) { if (vk == 0x1B) { StopReading(); Invalidate(); } return; }
        if (vk == 0x1B) { if (_textAt is not null) { (_textAt, _text) = (null, ""); Redraw(); Invalidate(); } else Close(); }
        else if (ctrl && vk == 0x43 && _editing) Press(shift ? ShotLayout.Button.CopyText : ShotLayout.Button.Copy);
        else if (ctrl && vk == 0x53 && _editing) Press(ShotLayout.Button.Save);
        else if (ctrl && vk == 0x5A) { Undo(); Invalidate(); }
        else if (vk == 0x0D && _textAt is null && _editing) Press(ShotLayout.Button.Copy);
    }

    void Char(char c)
    {
        if (_textAt is null || _reading is not null) return;
        if (c == '\r') { Commit(); Invalidate(); return; }
        if (c == '\b') { if (_text.Length > 0) _text = _text[..^1]; }
        else if (c >= ' ' && _text.Length < 500) _text += c;
        else return;
        Redraw(); Invalidate();
    }

    void Press(ShotLayout.Button b)
    {
        switch (b)
        {
            case ShotLayout.Button.Color: Commit(); _colorIndex = (_colorIndex + 1) % ShotDrawing.Palette.Length; break;
            case ShotLayout.Button.Undo: Undo(); break;
            case ShotLayout.Button.Copy: if (Copy()) Close(); return;
            case ShotLayout.Button.CopyText: CopyText(); break;
            case ShotLayout.Button.Save:
                if (Save() is { } path) { Close(); _notify(KosToolbox.Core.Text.Txt.PanelScreenshotSaved, path, false); }
                return;
            case ShotLayout.Button.Close: Close(); return;
            default: Commit(); var t = ShotLayout.ToolOf(b); _tool = _tool == t ? ShotTool.None : t; break;
        }
        Invalidate();
    }

    /// <summary>Repaints only what changed: what the last paint showed of the selection, its labels and the bar, and what shows now
    /// (a whole-screen repaint per mouse move is slow on several 4K monitors).</summary>
    void Invalidate()
    {
        LastInvalidated = Visual();
        if (_hwnd == IntPtr.Zero) return;
        var now = Visual();
        var u = new Rect { Left = Math.Min(_dirty.Left, now.Left), Top = Math.Min(_dirty.Top, now.Top), Right = Math.Max(_dirty.Right, now.Right), Bottom = Math.Max(_dirty.Bottom, now.Bottom) };
        if (_dirty.IsEmpty) u = new Rect { Left = now.Left, Top = now.Top, Right = now.Right, Bottom = now.Bottom };
        _dirty = now;
        InvalidateArea(_hwnd, ref u, false);
    }

    /// <summary>Where the selection, its border and size label, the hint and the bar with its tooltip are drawn.</summary>
    ShotRect Visual()
    {
        var m = Scale(40);
        if (_selection.IsEmpty) return new ShotRect(_monitor.Left, _monitor.Top, _monitor.Left + Scale(640), _monitor.Top + Scale(64));
        var s = _selection;
        var r = new ShotRect(s.Left - m, s.Top - m, Math.Max(s.Right, s.Left + Scale(160)) + m, s.Bottom + m);
        if (Bar() is { Count: > 0 } b)
            r = new ShotRect(Math.Min(r.Left, b[0].Rect.Left - m), Math.Min(r.Top, b[0].Rect.Top - m), Math.Max(r.Right, b[^1].Rect.Right + Scale(120)), Math.Max(r.Bottom, b[0].Rect.Bottom + m));
        return r;
    }

    // ---------- painting ----------

    int Dpi => _hwnd != IntPtr.Zero ? _monitorDpi : _renderDpi;
    int _renderDpi = 96;
    int Scale(int px) => px * Dpi / 96;
    int BarButton => Scale(34);
    int BarPad => Scale(4);

    List<(ShotLayout.Button Button, ShotRect Rect)> Bar()
    {
        if (!_editing) return new();
        var (bw, bh) = (ShotLayout.BarWidth(BarButton, BarPad), ShotLayout.BarHeight(BarButton, BarPad));
        var (x, y) = ShotLayout.BarPosition(_selection, _monitor, bw, bh, Scale(8));
        return ShotLayout.ButtonRects(x, y, BarButton, BarPad);
    }

    /// <summary>One frame: the dimmed screen, the selection with its marks, its border and size, the bar; into <paramref name="dc"/>,
    /// only the <paramref name="area"/> that needs it (outside it the frame image may be stale: it is never shown there).</summary>
    void Paint(IntPtr dc, ShotRect area)
    {
        if (_frame is null || _dim is null || _work is null) return;
        var f = _frame.Dc;
        var a = area.Intersect(new ShotRect(0, 0, _frame.Width, _frame.Height));
        if (a.IsEmpty) return;
        BitBlt(f, a.Left, a.Top, a.Width, a.Height, _dim.Dc, a.Left, a.Top, SrcCopy);
        if (!_selection.IsEmpty)
        {
            var s = _selection;
            if (s.Intersect(a) is { IsEmpty: false } shown) BitBlt(f, shown.Left, shown.Top, shown.Width, shown.Height, _work.Dc, shown.Left, shown.Top, SrcCopy);
            Box(f, s, 0xFFFFFF, Math.Max(1, Scale(1)));
            if (_editing) // the squares that say the border can be dragged
                foreach (var q in ShotLayout.HandleSquares(s, Scale(7))) { Fill(f, q, 0xFFFFFF); Box(f, q, 0x202020, 1); }
            Label(f, $"{s.Width} × {s.Height}", s.Left, Math.Max(0, s.Top - Scale(24)), Scale(13), 0xFFFFFF, 0x202020);
        }
        else Label(f, KosToolbox.Core.Text.Txt.EngShotHint, _monitor.Left + Scale(16), _monitor.Top + Scale(16), Scale(14), 0xFFFFFF, 0x202020);
        if (_editing) PaintBar(f);
        BitBlt(dc, a.Left, a.Top, a.Width, a.Height, f, a.Left, a.Top, SrcCopy);
    }

    void PaintBar(IntPtr f)
    {
        var buttons = Bar();
        var first = buttons[0].Rect;
        var last = buttons[^1].Rect;
        var bar = new ShotRect(first.Left - BarPad, first.Top - BarPad, last.Right + BarPad, last.Bottom + BarPad);
        Fill(f, bar, 0x202020);
        Box(f, bar, 0x505050, 1);
        var glyphs = CreateFont(-Scale(16), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe MDL2 Assets");
        for (var i = 0; i < buttons.Count; i++)
        {
            var (b, r) = buttons[i];
            var active = _reading is not null ? b == ShotLayout.Button.CopyText : ShotLayout.ToolOf(b) is var t && t != ShotTool.None && t == _tool;
            if (active || i == _hover) Fill(f, r, active ? 0x3A5A8A : 0x3A3A3A);
            if (b == ShotLayout.Button.Color)
            {
                var inset = Scale(9);
                Fill(f, new ShotRect(r.Left + inset, r.Top + inset, r.Right - inset, r.Bottom - inset), Color);
                Box(f, new ShotRect(r.Left + inset, r.Top + inset, r.Right - inset, r.Bottom - inset), 0xC0C0C0, 1);
                continue;
            }
            var old = SelectObject(f, glyphs);
            SetBkMode(f, 1);
            SetTextColor(f, ColorRef(0xF0F0F0));
            var rr = new Rect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
            DrawText(f, Glyph(b), -1, ref rr, 0x1 | 0x4 | 0x20); // DT_CENTER | DT_VCENTER | DT_SINGLELINE
            SelectObject(f, old);
        }
        DeleteObject(glyphs);
        var tip = _reading is not null ? buttons.FindIndex(b => b.Button == ShotLayout.Button.CopyText) : _hover; // working: said all the while
        if (tip >= 0 && tip < buttons.Count)
        {
            var (b, r) = buttons[tip];
            var above = bar.Top - Scale(26) >= _monitor.Top;
            Label(f, _reading is not null ? KosToolbox.Core.Text.Txt.EngShotReading : Tip(b), r.Left, above ? bar.Top - Scale(26) : bar.Bottom + Scale(4), Scale(13), 0xFFFFFF, 0x202020, _monitor.Right);
        }
    }

    static string Glyph(ShotLayout.Button b) => b switch
    {
        ShotLayout.Button.Pen => "", ShotLayout.Button.Line => "", ShotLayout.Button.Arrow => "", ShotLayout.Button.Rectangle => "",
        ShotLayout.Button.Marker => "", ShotLayout.Button.Text => "", ShotLayout.Button.Undo => "", ShotLayout.Button.Copy => "",
        ShotLayout.Button.CopyText => "", // GenericScan
        ShotLayout.Button.Save => "", _ => "",
    };

    internal static string Tip(ShotLayout.Button b) => b switch
    {
        ShotLayout.Button.Pen => KosToolbox.Core.Text.Txt.EngShotPen, ShotLayout.Button.Line => KosToolbox.Core.Text.Txt.EngShotLine, ShotLayout.Button.Arrow => KosToolbox.Core.Text.Txt.EngShotArrow, ShotLayout.Button.Rectangle => KosToolbox.Core.Text.Txt.EngShotRectangle,
        ShotLayout.Button.Marker => KosToolbox.Core.Text.Txt.EngShotMarker, ShotLayout.Button.Text => KosToolbox.Core.Text.Txt.EngShotText, ShotLayout.Button.Color => KosToolbox.Core.Text.Txt.EngShotColor,
        ShotLayout.Button.Undo => KosToolbox.Core.Text.Txt.EngShotUndo, ShotLayout.Button.Copy => KosToolbox.Core.Text.Txt.EngShotCopy, ShotLayout.Button.CopyText => KosToolbox.Core.Text.Txt.EngShotCopyText, ShotLayout.Button.Save => KosToolbox.Core.Text.Txt.EngShotSave, _ => KosToolbox.Core.Text.Txt.EngShotClose,
    };

    void Label(IntPtr dc, string text, int x, int y, int size, int fg, int bg, int right = int.MaxValue)
    {
        var font = CreateFont(-size, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        var old = SelectObject(dc, font);
        var measure = new Rect { Left = 0, Top = 0, Right = 2000, Bottom = 200 };
        DrawText(dc, text, -1, ref measure, 0x400 | 0x20); // DT_CALCRECT | DT_SINGLELINE
        var pad = Scale(5);
        x = Math.Min(x, right - measure.Right - pad * 2); // a long tip at the monitor's edge stays on it
        var box = new ShotRect(x, y, x + measure.Right + pad * 2, y + measure.Bottom + pad);
        Fill(dc, box, bg);
        SetBkMode(dc, 1);
        SetTextColor(dc, ColorRef(fg));
        var r = new Rect { Left = box.Left + pad, Top = box.Top + pad / 2, Right = box.Right, Bottom = box.Bottom };
        DrawText(dc, text, -1, ref r, 0x20);
        SelectObject(dc, old);
        DeleteObject(font);
    }

    static void Fill(IntPtr dc, ShotRect r, int rgb)
    {
        var brush = CreateSolidBrush(ColorRef(rgb));
        var rr = new Rect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        FillRect(dc, ref rr, brush);
        DeleteObject(brush);
    }

    static void Box(IntPtr dc, ShotRect r, int rgb, int t)
    {
        Fill(dc, r with { Bottom = r.Top + t }, rgb);
        Fill(dc, r with { Top = r.Bottom - t }, rgb);
        Fill(dc, r with { Right = r.Left + t }, rgb);
        Fill(dc, r with { Left = r.Right - t }, rgb);
    }

    static uint ColorRef(int rgb) => (uint)(((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF));

    /// <summary>The overlay's frame as pixels, painted by the real routine without a window (the probe's screenshots of the overlay).</summary>
    public int[] RenderFrame(int dpi, int hover = -1)
    {
        if (dpi != _renderDpi) { _renderDpi = dpi; Redraw(); } // the text marks' size follows the DPI
        _hover = hover;
        Paint(_frame!.Dc, new ShotRect(0, 0, _frame.Width, _frame.Height));
        return _frame.Pixels.ToArray();
    }

    public void SetTool(ShotTool tool) => _tool = tool;

    // ---------- 32-bit top-down DIB sections, each in its own memory DC ----------

    sealed class Image(int width, int height, IntPtr dc, IntPtr bitmap, IntPtr old, IntPtr bits) : IDisposable
    {
        public int Width => width;
        public int Height => height;
        public IntPtr Dc => dc;
        public Span<int> Pixels => new((void*)bits, width * height);
        public void Dispose() { SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); }
    }

    static void Ensure(ref Image? img, int w, int h)
    {
        if (img is { } i && i.Width == w && i.Height == h) return;
        img?.Dispose();
        var info = new BitmapInfoHeader { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bmp = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { DeleteDC(dc); throw new InvalidOperationException($"No memory for a {w}×{h} screenshot."); }
        img = new Image(w, h, dc, bmp, SelectObject(dc, bmp), bits);
    }

    public void Dispose()
    {
        Close();
        FreeImages();
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int bmiColors; // one RGBQUAD: unused for 32-bit BI_RGB
    }

    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int cbSize; public Rect rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr mem);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr mem);
    [DllImport("user32.dll", EntryPoint = "InvalidateRect")] static extern bool InvalidateArea(IntPtr hwnd, ref Rect rect, bool erase);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
