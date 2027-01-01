namespace KosGovernor.Core;

public enum ShotTool { None, Pen, Line, Arrow, Rectangle, Marker, Text }

/// <summary>A rectangle in screen pixels (Right and Bottom exclusive).</summary>
public readonly record struct ShotRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    /// <summary>The rectangle two drag points span, whichever way the mouse went.</summary>
    public static ShotRect FromPoints(int x1, int y1, int x2, int y2) => new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2) + 1, Math.Max(y1, y2) + 1);
    public ShotRect Intersect(ShotRect o) => new(Math.Max(Left, o.Left), Math.Max(Top, o.Top), Math.Min(Right, o.Right), Math.Min(Bottom, o.Bottom));
}

/// <summary>One drawing on a screenshot: points in image pixels, a 0xRRGGBB color; text only for <see cref="ShotTool.Text"/>.</summary>
public sealed record ShotMark(ShotTool Tool, int Color, IReadOnlyList<(int X, int Y)> Points, string? Text = null);

/// <summary>Draws the marks onto BGRA pixels in software (the marker blends once per pixel, so its strokes don't darken where they cross).</summary>
public static class ShotDrawing
{
    public const int LineWidth = 3, MarkerWidth = 18, ArrowHead = 18;
    public const byte MarkerAlpha = 110;
    public static readonly int[] Palette = [0xE53935, 0xFDD835, 0x43A047, 0x1E88E5, 0xFFFFFF, 0x000000];

    /// <summary>Draws every mark except text (text needs a font: the overlay draws it with GDI), only inside <paramref name="clip"/>
    /// (the whole image when it's null).</summary>
    public static void Draw(Span<int> px, int width, int height, ShotMark m, ShotRect? clip = null)
    {
        if (m.Tool is ShotTool.None or ShotTool.Text || m.Points.Count == 0) return;
        var thick = m.Tool == ShotTool.Marker ? MarkerWidth : LineWidth;
        // the mask covers the mark, not the whole clip: a big selection with many marks would allocate a screen-sized mask per mark
        var area = (clip ?? new ShotRect(0, 0, width, height)).Intersect(new ShotRect(0, 0, width, height)).Intersect(Bounds(m.Points, thick / 2 + ArrowHead + 1));
        if (area.IsEmpty) return;
        var mask = new Mask(width, area);
        var p = m.Points;
        switch (m.Tool)
        {
            case ShotTool.Pen or ShotTool.Marker:
                if (p.Count == 1) mask.Disc(p[0].X, p[0].Y, thick / 2);
                for (var i = 1; i < p.Count; i++) mask.Line(p[i - 1], p[i], thick);
                break;
            case ShotTool.Line:
                mask.Line(p[0], p[^1], thick);
                break;
            case ShotTool.Arrow:
                mask.Line(p[0], p[^1], thick);
                foreach (var side in new[] { -1, 1 }) mask.Line(p[^1], Head(p[0], p[^1], side), thick);
                break;
            case ShotTool.Rectangle:
                var r = ShotRect.FromPoints(p[0].X, p[0].Y, p[^1].X, p[^1].Y);
                (int, int) a = (r.Left, r.Top), b = (r.Right - 1, r.Top), c = (r.Right - 1, r.Bottom - 1), d = (r.Left, r.Bottom - 1);
                mask.Line(a, b, thick); mask.Line(b, c, thick); mask.Line(c, d, thick); mask.Line(d, a, thick);
                break;
        }
        mask.Apply(px, m.Color, m.Tool == ShotTool.Marker ? MarkerAlpha : (byte)255);
    }

    /// <summary>One side of an arrow head: 25° off the shaft, back from the tip.</summary>
    internal static (int X, int Y) Head((int X, int Y) from, (int X, int Y) tip, int side)
    {
        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X) + Math.PI + side * 25 * Math.PI / 180;
        return ((int)Math.Round(tip.X + ArrowHead * Math.Cos(angle)), (int)Math.Round(tip.Y + ArrowHead * Math.Sin(angle)));
    }

    static ShotRect Bounds(IReadOnlyList<(int X, int Y)> points, int margin)
    {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var (x, y) in points) (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
        return new ShotRect(l - margin, t - margin, r + margin + 1, b + margin + 1);
    }

    /// <summary>Which pixels of the clip area a mark covers, so each is colored once: <see cref="Apply"/> colors the pixels covered
    /// since its last call, never one twice.</summary>
    internal sealed class Mask(int width, ShotRect area)
    {
        readonly bool[] _on = new bool[area.Width * area.Height];
        readonly List<int> _fresh = new();

        public void Disc(int cx, int cy, int r)
        {
            for (var y = Math.Max(area.Top, cy - r); y <= Math.Min(area.Bottom - 1, cy + r); y++)
                for (var x = Math.Max(area.Left, cx - r); x <= Math.Min(area.Right - 1, cx + r); x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r + r)
                    {
                        var k = (y - area.Top) * area.Width + (x - area.Left);
                        if (_on[k]) continue;
                        _on[k] = true;
                        _fresh.Add(y * width + x);
                    }
        }

        /// <summary>Bresenham, a disc at each step.</summary>
        public void Line((int X, int Y) a, (int X, int Y) b, int thick)
        {
            var r = Math.Max(0, thick / 2);
            int x = a.X, y = a.Y, dx = Math.Abs(b.X - a.X), dy = -Math.Abs(b.Y - a.Y), sx = a.X < b.X ? 1 : -1, sy = a.Y < b.Y ? 1 : -1, err = dx + dy;
            for (var guard = 0; guard < 100_000; guard++)
            {
                Disc(x, y, r);
                if (x == b.X && y == b.Y) break;
                var e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
        }

        public void Apply(Span<int> px, int rgb, byte alpha)
        {
            int cr = (rgb >> 16) & 0xFF, cg = (rgb >> 8) & 0xFF, cb = rgb & 0xFF;
            foreach (var i in _fresh)
            {
                var o = px[i];
                int r = Blend((o >> 16) & 0xFF, cr, alpha), g = Blend((o >> 8) & 0xFF, cg, alpha), b = Blend(o & 0xFF, cb, alpha);
                px[i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
            _fresh.Clear();
        }

        static int Blend(int under, int over, byte alpha) => (under * (255 - alpha) + over * alpha + 127) / 255;
    }
}

/// <summary>
/// A pen or marker stroke while it is drawn: each mouse move adds its segment and colors only the pixels the segment newly covers, so
/// a move costs the segment, not the whole stroke (redrawing the stroke on every move made the marker lag behind the mouse). The
/// pixels end up exactly as <see cref="ShotDrawing.Draw"/> of the whole stroke, the marker still blended once per pixel.
/// </summary>
public sealed class LiveStroke
{
    readonly ShotDrawing.Mask _mask;
    readonly ShotRect _area;
    readonly int _color, _radius;
    readonly byte _alpha;
    (int X, int Y)? _last;

    public LiveStroke(int width, ShotRect area, ShotTool tool, int color)
    {
        (_area, _color) = (area, color);
        _mask = new ShotDrawing.Mask(width, area);
        _radius = (tool == ShotTool.Marker ? ShotDrawing.MarkerWidth : ShotDrawing.LineWidth) / 2;
        _alpha = tool == ShotTool.Marker ? ShotDrawing.MarkerAlpha : (byte)255;
    }

    /// <summary>Adds the next point (the first one is a dot), draws it into <paramref name="px"/> and returns the rectangle that changed.</summary>
    public ShotRect Add(Span<int> px, (int X, int Y) p)
    {
        if (_last is { } from) _mask.Line(from, p, _radius * 2); else _mask.Disc(p.X, p.Y, _radius);
        var start = _last ?? p;
        _last = p;
        _mask.Apply(px, _color, _alpha);
        var r = ShotRect.FromPoints(start.X, start.Y, p.X, p.Y);
        return new ShotRect(r.Left - _radius - 1, r.Top - _radius - 1, r.Right + _radius + 1, r.Bottom + _radius + 1).Intersect(_area);
    }
}

/// <summary>Where the overlay's bar goes and which button is where (pure, so the placement is testable).</summary>
public static class ShotLayout
{
    public enum Button { Pen, Line, Arrow, Rectangle, Marker, Text, Color, Undo, Copy, CopyText, Save, Close }
    public static readonly Button[] Buttons = Enum.GetValues<Button>();

    /// <summary>The bar's top-left: under the selection, right-aligned with it; above it when there's no room below; inside its bottom
    /// edge when there's room neither below nor above; always inside the monitor.</summary>
    public static (int X, int Y) BarPosition(ShotRect selection, ShotRect monitor, int barWidth, int barHeight, int gap)
    {
        var x = Math.Clamp(selection.Right - barWidth, monitor.Left, Math.Max(monitor.Left, monitor.Right - barWidth));
        int y;
        if (selection.Bottom + gap + barHeight <= monitor.Bottom) y = selection.Bottom + gap;
        else if (selection.Top - gap - barHeight >= monitor.Top) y = selection.Top - gap - barHeight;
        else y = selection.Bottom - gap - barHeight;
        return (x, Math.Clamp(y, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - barHeight)));
    }

    /// <summary>Each button's rectangle in a bar at (x, y): square buttons of <paramref name="size"/>, a separator gap before Color and Copy.</summary>
    public static List<(Button Button, ShotRect Rect)> ButtonRects(int x, int y, int size, int pad)
    {
        var list = new List<(Button, ShotRect)>();
        var left = x + pad;
        foreach (var b in Buttons)
        {
            if (b is Button.Color or Button.Copy) left += pad * 2;
            list.Add((b, new ShotRect(left, y + pad, left + size, y + pad + size)));
            left += size;
        }
        return list;
    }

    public static int BarWidth(int size, int pad) => pad * 2 + Buttons.Length * size + pad * 4;
    public static int BarHeight(int size, int pad) => size + pad * 2;

    public static ShotTool ToolOf(Button b) => b switch
    {
        Button.Pen => ShotTool.Pen, Button.Line => ShotTool.Line, Button.Arrow => ShotTool.Arrow, Button.Rectangle => ShotTool.Rectangle,
        Button.Marker => ShotTool.Marker, Button.Text => ShotTool.Text, _ => ShotTool.None,
    };

    // ---------- the selection after it is made: handles to resize it, a drag inside to move it ----------

    /// <summary>What a press on the selection grabs: an edge, a corner, or the whole area.</summary>
    public enum Handle { None, Move, N, S, W, E, NW, NE, SW, SE }

    /// <summary>How far from an edge a press still grabs it, in physical pixels: 6 at 96 DPI, scaled with the monitor's DPI.</summary>
    public static int Grip(int dpi) => Math.Max(1, 6 * dpi / 96);

    /// <summary>The smallest selection a resize leaves, in physical pixels (scaled like <see cref="Grip"/>).</summary>
    public static int MinSize(int dpi) => Math.Max(1, 16 * dpi / 96);

    /// <summary>What a press at (x, y) grabs: a corner or an edge within <paramref name="grip"/> of the selection's border, else the
    /// inside (only when <paramref name="moveInside"/>: with a drawing tool on, the inside is for drawing), else nothing.</summary>
    public static Handle HandleAt(ShotRect s, int x, int y, int grip, bool moveInside)
    {
        if (s.IsEmpty || x < s.Left - grip || x > s.Right - 1 + grip || y < s.Top - grip || y > s.Bottom - 1 + grip) return Handle.None;
        bool w = Math.Abs(x - s.Left) <= grip, e = Math.Abs(x - (s.Right - 1)) <= grip, n = Math.Abs(y - s.Top) <= grip, so = Math.Abs(y - (s.Bottom - 1)) <= grip;
        if (w && e) (w, e) = (x - s.Left <= s.Right - 1 - x, x - s.Left > s.Right - 1 - x);   // a narrow selection: the nearer edge
        if (n && so) (n, so) = (y - s.Top <= s.Bottom - 1 - y, y - s.Top > s.Bottom - 1 - y);
        return (n, so, w, e) switch
        {
            (true, _, true, _) => Handle.NW, (true, _, _, true) => Handle.NE, (_, true, true, _) => Handle.SW, (_, true, _, true) => Handle.SE,
            (true, _, _, _) => Handle.N, (_, true, _, _) => Handle.S, (_, _, true, _) => Handle.W, (_, _, _, true) => Handle.E,
            _ => moveInside && s.Contains(x, y) ? Handle.Move : Handle.None,
        };
    }

    /// <summary>
    /// The selection after dragging <paramref name="h"/> by (dx, dy) from where it was when the press began: a move keeps the size, an
    /// edge stops <paramref name="min"/> pixels from the opposite one, and nothing leaves <paramref name="bounds"/> (the captured screen).
    /// </summary>
    public static ShotRect Drag(ShotRect from, Handle h, int dx, int dy, ShotRect bounds, int min)
    {
        if (h == Handle.Move)
        {
            var left = Clamp(from.Left + dx, bounds.Left, bounds.Right - from.Width);
            var top = Clamp(from.Top + dy, bounds.Top, bounds.Bottom - from.Height);
            return new ShotRect(left, top, left + from.Width, top + from.Height);
        }
        var (l, t, r, b) = (from.Left, from.Top, from.Right, from.Bottom);
        // a selection already smaller than the minimum keeps its size as the floor (a press alone never grows it), and the floor never
        // reaches past the screen: an edge pushed off it would close the overlay and lose the screenshot
        var (minW, minH) = (Math.Min(min, from.Width), Math.Min(min, from.Height));
        if (h is Handle.W or Handle.NW or Handle.SW) l = Clamp(l + dx, bounds.Left, Math.Max(bounds.Left, r - minW));
        if (h is Handle.E or Handle.NE or Handle.SE) r = Clamp(r + dx, Math.Min(bounds.Right, l + minW), bounds.Right);
        if (h is Handle.N or Handle.NW or Handle.NE) t = Clamp(t + dy, bounds.Top, Math.Max(bounds.Top, b - minH));
        if (h is Handle.S or Handle.SW or Handle.SE) b = Clamp(b + dy, Math.Min(bounds.Bottom, t + minH), bounds.Bottom);
        return new ShotRect(l, t, r, b);
    }

    static int Clamp(int v, int lo, int hi) => hi < lo ? lo : Math.Clamp(v, lo, hi);

    /// <summary>The cursor a handle shows (IDC_* ids): the resize arrows along its axis, the four-way arrow for a move.</summary>
    public static int CursorFor(Handle h) => h switch
    {
        Handle.N or Handle.S => 32645,     // IDC_SIZENS
        Handle.W or Handle.E => 32644,     // IDC_SIZEWE
        Handle.NW or Handle.SE => 32642,   // IDC_SIZENWSE
        Handle.NE or Handle.SW => 32643,   // IDC_SIZENESW
        Handle.Move => 32646,              // IDC_SIZEALL
        _ => 0,
    };

    /// <summary>The small squares drawn on the border (corners and edge middles), <paramref name="size"/> pixels wide.</summary>
    public static IEnumerable<ShotRect> HandleSquares(ShotRect s, int size)
    {
        var h = size / 2;
        int[] xs = [s.Left, s.Left + s.Width / 2, s.Right - 1], ys = [s.Top, s.Top + s.Height / 2, s.Bottom - 1];
        foreach (var y in ys)
            foreach (var x in xs)
                if (x != xs[1] || y != ys[1]) yield return new ShotRect(x - h, y - h, x - h + size, y - h + size);
    }

    /// <summary>A mark moved with the selection: the drawings keep their place inside the area when the area moves.</summary>
    public static ShotMark Offset(ShotMark m, int dx, int dy) => m with { Points = m.Points.Select(p => (p.X + dx, p.Y + dy)).ToList() };

    /// <summary>The file name a screenshot gets: the time, and a number when that name is taken.</summary>
    public static string FileName(DateTime at, string format, int attempt) =>
        $"Screenshot {at:yyyy-MM-dd HH-mm-ss}{(attempt > 1 ? $" ({attempt})" : "")}.{format}";
}
