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
        var area = (clip ?? new ShotRect(0, 0, width, height)).Intersect(new ShotRect(0, 0, width, height));
        if (area.IsEmpty) return;
        var thick = m.Tool == ShotTool.Marker ? MarkerWidth : LineWidth;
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

    /// <summary>Which pixels of the clip area a mark covers, so each is colored once.</summary>
    sealed class Mask(int width, ShotRect area)
    {
        readonly bool[] _on = new bool[area.Width * area.Height];
        int _minX = int.MaxValue, _minY = int.MaxValue, _maxX = -1, _maxY = -1;

        public void Disc(int cx, int cy, int r)
        {
            for (var y = Math.Max(area.Top, cy - r); y <= Math.Min(area.Bottom - 1, cy + r); y++)
                for (var x = Math.Max(area.Left, cx - r); x <= Math.Min(area.Right - 1, cx + r); x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r + r)
                    {
                        _on[(y - area.Top) * area.Width + (x - area.Left)] = true;
                        (_minX, _minY, _maxX, _maxY) = (Math.Min(_minX, x), Math.Min(_minY, y), Math.Max(_maxX, x), Math.Max(_maxY, y));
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
            if (_maxX < 0) return;
            int cr = (rgb >> 16) & 0xFF, cg = (rgb >> 8) & 0xFF, cb = rgb & 0xFF;
            for (var y = _minY; y <= _maxY; y++)
                for (var x = _minX; x <= _maxX; x++)
                {
                    if (!_on[(y - area.Top) * area.Width + (x - area.Left)]) continue;
                    var i = y * width + x;
                    var o = px[i];
                    int r = Blend((o >> 16) & 0xFF, cr, alpha), g = Blend((o >> 8) & 0xFF, cg, alpha), b = Blend(o & 0xFF, cb, alpha);
                    px[i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                }
        }

        static int Blend(int under, int over, byte alpha) => (under * (255 - alpha) + over * alpha + 127) / 255;
    }
}

/// <summary>Where the overlay's bar goes and which button is where (pure, so the placement is testable).</summary>
public static class ShotLayout
{
    public enum Button { Pen, Line, Arrow, Rectangle, Marker, Text, Color, Undo, Copy, Save, Close }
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

    /// <summary>The file name a screenshot gets: the time, and a number when that name is taken.</summary>
    public static string FileName(DateTime at, string format, int attempt) =>
        $"Screenshot {at:yyyy-MM-dd HH-mm-ss}{(attempt > 1 ? $" ({attempt})" : "")}.{format}";
}
