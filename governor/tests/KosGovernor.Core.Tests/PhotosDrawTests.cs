using Xunit;
using static KosGovernor.Core.Tests.PhotosCore;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Photos' drawing mode (shell\photos\Draw.cpp) is the screenshot editor's (ShotDrawing.cs) written again in C++: the same
/// marks must give the same pixels in both, or the two have drifted apart. Then what KOS Photos adds: sizes that follow the photo,
/// the eraser, undo, text.
/// </summary>
public sealed class PhotosDrawTests
{
    const int W = 160, H = 120;

    static int[] Flat(IEnumerable<(int X, int Y)> points) => points.SelectMany(p => new[] { p.X, p.Y }).ToArray();

    static uint[] Native(int tool, uint color, (int X, int Y)[] points, float scale = 1, uint[]? onto = null)
    {
        var px = (uint[])(onto ?? Noise(W, H)).Clone();
        KosPhotosDrawMark(px, W, H, tool, color, Flat(points), points.Length, scale, null);
        return px;
    }

    static uint[] Managed(ShotTool tool, int color, (int X, int Y)[] points)
    {
        var px = Array.ConvertAll(Noise(W, H), p => unchecked((int)p));
        ShotDrawing.Draw(px, W, H, new ShotMark(tool, color, points));
        return Array.ConvertAll(px, p => unchecked((uint)p));
    }

    public static TheoryData<int, int[]> Marks()
    {
        var data = new TheoryData<int, int[]>();
        var random = new Random(7);
        int[][] shapes =
        [
            [10, 10, 150, 110], [150, 10, 10, 110], [80, 5, 80, 115], [5, 60, 155, 60], [40, 40, 40, 40], // both diagonals, straight lines, a dot
            [-30, -20, 200, 140], [140, 100, 300, 90], [-500, 60, 80, 60], [20, 20, 21, 20], [100, 30, 60, 90, 20, 30, 100, 30], // off the picture's edges, a short one, a closed shape
        ];
        foreach (var tool in new[] { Pen, Line, Arrow, Rectangle, Marker })
        {
            foreach (var shape in shapes) data.Add(tool, shape);
            for (var i = 0; i < 6; i++) data.Add(tool, [.. Enumerable.Range(0, 2 * random.Next(1, 12)).Select(_ => random.Next(-20, 180))]);
        }
        return data;
    }

    [Theory, MemberData(nameof(Marks))]
    public void The_same_mark_gives_the_same_pixels_as_the_screenshot_editor(int tool, int[] xy)
    {
        var points = Enumerable.Range(0, xy.Length / 2).Select(i => (xy[i * 2], xy[i * 2 + 1])).ToArray();
        foreach (var color in ShotDrawing.Palette)
            Assert.Equal(Managed((ShotTool)tool, color, points), Native(tool, (uint)color, points));
    }

    [Fact]
    public void The_two_share_their_tools_sizes_and_colors()
    {
        // the numbers PhotosCore.h repeats: the tools' order (the eraser added after), the palette, the widths
        Assert.Equal([Pen, Line, Arrow, Rectangle, Marker, Text], new[] { ShotTool.Pen, ShotTool.Line, ShotTool.Arrow, ShotTool.Rectangle, ShotTool.Marker, ShotTool.Text }.Select(t => (int)t));
        Assert.Equal(ShotDrawing.LineWidth, KosPhotosThickness(Pen, 1));
        Assert.Equal(ShotDrawing.LineWidth, KosPhotosThickness(Arrow, 1));
        Assert.Equal(ShotDrawing.MarkerWidth, KosPhotosThickness(Marker, 1));
        // the marker's opacity: one stroke over white and over black
        var white = Enumerable.Repeat(0xFFFFFFFFu, W * H).ToArray();
        var marked = Native(Marker, 0x000000, [(80, 60)], onto: white);
        var expected = (uint)((255 * (255 - ShotDrawing.MarkerAlpha) + 127) / 255);
        Assert.Equal(0xFF000000u | expected << 16 | expected << 8 | expected, marked[60 * W + 80]);
    }

    [Theory]
    [InlineData(0, 0, 100, 0), InlineData(0, 0, 0, 100), InlineData(50, 50, 10, 90), InlineData(10, 10, 11, 10), InlineData(7, 3, 7, 3), InlineData(-40, 900, 33, -7), InlineData(0, 0, 3, 4)]
    public void The_arrow_head_lands_on_the_same_pixel(int fromX, int fromY, int tipX, int tipY)
    {
        foreach (var side in new[] { -1, 1 })
        {
            var head = new int[2];
            KosPhotosHead(fromX, fromY, tipX, tipY, side, ShotDrawing.ArrowHead, head);
            Assert.Equal(ShotDrawing.Head((fromX, fromY), (tipX, tipY), side), (head[0], head[1]));
        }
    }

    [Fact]
    public void A_stroke_drawn_point_by_point_ends_as_the_whole_stroke()
    {
        var random = new Random(3);
        foreach (var tool in new[] { Pen, Marker, Eraser })
            foreach (var scale in new[] { 1f, 2.5f })
            {
                var points = Enumerable.Range(0, 40).Select(_ => (random.Next(-10, W + 10), random.Next(-10, H + 10))).ToArray();
                var live = Noise(W, H);
                KosPhotosLiveStroke(live, W, H, tool, 0x1E88E5, Flat(points), points.Length, scale);
                Assert.Equal(Native(tool, 0x1E88E5, points, scale), live);
            }
        // and as the screenshot editor's own live stroke
        var shot = Array.ConvertAll(Noise(W, H), p => unchecked((int)p));
        var stroke = new LiveStroke(W, new ShotRect(0, 0, W, H), ShotTool.Marker, 0xFDD835);
        (int X, int Y)[] path = [(10, 10), (60, 80), (120, 20), (60, 80)];
        foreach (var p in path) stroke.Add(shot, p);
        var mine = Noise(W, H);
        KosPhotosLiveStroke(mine, W, H, Marker, 0xFDD835, Flat(path), path.Length, 1);
        Assert.Equal(Array.ConvertAll(shot, p => unchecked((uint)p)), mine);
    }

    // ---------- sizes follow the photo ----------

    [Theory]
    [InlineData(Pen, 1f, 3), InlineData(Line, 2f, 6), InlineData(Pen, 2.5f, 8), InlineData(Marker, 4f, 72), InlineData(Eraser, 1f, 24), InlineData(Eraser, 3f, 72)]
    [InlineData(Pen, 0.2f, 3), InlineData(Pen, 0f, 3), InlineData(Pen, -5f, 3), InlineData(Pen, float.NaN, 3), InlineData(Pen, float.PositiveInfinity, 12288)]
    public void Thickness_is_the_base_width_times_the_marks_scale_and_never_thinner(int tool, float scale, int expected) =>
        Assert.Equal(expected, KosPhotosThickness(tool, scale));

    [Theory]
    [InlineData(4000, 3000, 1000, 1000, 4f)]    // a photo four times the window: a pen stroke is 12 of its pixels, 3 on screen
    [InlineData(4000, 3000, 2000, 500, 6f)]     // the tighter side decides, as the fit does
    [InlineData(800, 600, 1000, 1000, 1f)]      // a picture smaller than the window is drawn on as it is
    [InlineData(1000, 1000, 1000, 1000, 1f)]
    [InlineData(0, 100, 100, 100, 1f), InlineData(100, 100, 0, 100, 1f)]
    public void A_marks_scale_is_the_photos_pixels_per_screen_pixel_when_it_fits_the_window(int pw, int ph, int vw, int vh, float expected) =>
        Assert.Equal(expected, KosPhotosMarkScale(pw, ph, vw, vh), 4);

    [Fact]
    public void A_line_at_a_scale_is_that_many_times_thicker()
    {
        var black = new uint[W * H];
        Array.Fill(black, 0xFF000000u);
        foreach (var (scale, rows) in new[] { (1f, 3), (2f, 7), (4f, 13) }) // a width of 3, 6, 12: discs of radius 1, 3, 6
        {
            var px = Native(Line, 0xFFFFFF, [(20, 60), (140, 60)], scale, black);
            Assert.Equal(rows, Enumerable.Range(0, H).Count(y => px[y * W + 80] == 0xFFFFFFFFu));
        }
    }

    // ---------- eraser and undo ----------

    static uint[] Copy(IntPtr canvas)
    {
        var px = new uint[W * H];
        KosPhotosCanvasCopy(canvas, px);
        return px;
    }

    [Fact]
    public void The_eraser_paints_white_over_the_photo_and_the_marks_and_undo_takes_one_mark_at_a_time()
    {
        var photo = Noise(W, H, 5);
        var canvas = KosPhotosCanvasNew(photo, W, H);
        Assert.NotEqual(IntPtr.Zero, canvas);
        try
        {
            (int X, int Y)[] pen = [(20, 60), (140, 60)], rub = [(80, 20), (80, 100)];
            KosPhotosCanvasAdd(canvas, Pen, 0xE53935, Flat(pen), 2, 1, null);
            var withPen = Copy(canvas);
            Assert.Equal(Native(Pen, 0xE53935, pen, onto: photo), withPen);
            Assert.Equal(0xFFE53935u, withPen[60 * W + 80]);

            // the eraser ignores the color it is given: it is white
            KosPhotosCanvasAdd(canvas, Eraser, 0x000000, Flat(rub), 2, 1, null);
            var erased = Copy(canvas);
            Assert.Equal(2, KosPhotosCanvasMarks(canvas));
            Assert.Equal(0xFFFFFFFFu, erased[60 * W + 80]);  // over the pen's line
            Assert.Equal(0xFFFFFFFFu, erased[30 * W + 80]);  // over the photo
            Assert.Equal(0xFFFFFFFFu, erased[30 * W + 91]);  // 24 wide: 12 to each side of its path
            Assert.Equal(photo[30 * W + 94], erased[30 * W + 94]);
            Assert.Equal(withPen[60 * W + 30], erased[60 * W + 30]); // the line away from the eraser is still there

            // undo brings back what the eraser covered, the photo and the line alike; then the line goes; then there is nothing to undo
            Assert.Equal(1, KosPhotosCanvasUndo(canvas));
            Assert.Equal(withPen, Copy(canvas));
            Assert.Equal(1, KosPhotosCanvasUndo(canvas));
            Assert.Equal(photo, Copy(canvas));
            Assert.Equal(0, KosPhotosCanvasMarks(canvas));
            Assert.Equal(0, KosPhotosCanvasUndo(canvas));
            Assert.Equal(photo, Copy(canvas));
        }
        finally { KosPhotosCanvasFree(canvas); }
    }

    [Fact]
    public void Undo_redraws_the_marks_that_stay_in_their_order()
    {
        var photo = Noise(W, H, 9);
        var canvas = KosPhotosCanvasNew(photo, W, H);
        try
        {
            // three marks that cross: the order they were made in shows in the pixels
            (int Tool, uint Color, (int, int)[] Points, float Scale)[] marks =
            [
                (Marker, 0xFDD835, [(10, 60), (150, 60)], 2), (Rectangle, 0x1E88E5, [(40, 30), (120, 90)], 1), (Eraser, 0, [(80, 10), (80, 110)], 1), (Arrow, 0x43A047, [(20, 100), (140, 20)], 1.5f),
            ];
            var states = new List<uint[]> { photo };
            foreach (var m in marks)
            {
                KosPhotosCanvasAdd(canvas, m.Tool, m.Color, Flat(m.Points), m.Points.Length, m.Scale, null);
                states.Add(Native(m.Tool, m.Color, m.Points, m.Scale, states[^1]));
                Assert.Equal(states[^1], Copy(canvas));
            }
            for (var left = marks.Length - 1; left >= 0; left--)
            {
                Assert.Equal(1, KosPhotosCanvasUndo(canvas));
                Assert.Equal(states[left], Copy(canvas));
            }
        }
        finally { KosPhotosCanvasFree(canvas); }
    }

    // ---------- text ----------

    [Fact]
    public void Text_is_drawn_in_its_color_at_its_place_and_nowhere_else()
    {
        var white = Enumerable.Repeat(0xFFFFFFFFu, W * H).ToArray();
        var px = (uint[])white.Clone();
        var area = KosPhotosDrawMark(px, W, H, Text, 0xE53935, [30, 40], 1, 2, "KOS");
        Assert.True(area > 0);
        var changed = Enumerable.Range(0, W * H).Where(i => px[i] != white[i]).ToList();
        Assert.Contains(0xFFE53935u, px);                               // the letters' insides are the color itself
        Assert.All(changed, i => Assert.Equal(0xFFu, px[i] >> 24));     // and every pixel written is opaque
        Assert.All(changed, i => Assert.True(i % W >= 30 && i / W >= 40, $"a pixel changed at {i % W},{i / W}"));
        Assert.True(changed.Max(i => i / W) - changed.Min(i => i / W) is > 20 and < 60, "44 pixels a line at twice the size"); // capital letters: about 0.7 of it

        // at the picture's edge the text is cut, outside it nothing is drawn, and neither writes out of bounds
        var edge = (uint[])white.Clone();
        KosPhotosDrawMark(edge, W, H, Text, 0, [W - 40, H - 60], 1, 2, "cut off by the corner");
        Assert.Contains(edge, p => p != 0xFFFFFFFFu);
        Assert.All(Enumerable.Range(0, W * H).Where(i => edge[i] != 0xFFFFFFFFu), i => Assert.True(i % W >= W - 40 && i / W >= H - 60));
        foreach (var (x, y) in new[] { (-1, 10), (10, -1), (W, 10), (10, H), (int.MaxValue, int.MinValue) })
        {
            var outside = (uint[])white.Clone();
            Assert.Equal(0, KosPhotosDrawMark(outside, W, H, Text, 0, [x, y], 1, 1, "nothing"));
            Assert.Equal(white, outside);
        }
        // long text wraps inside the picture instead of running off its right side
        var wrapped = (uint[])white.Clone();
        KosPhotosDrawMark(wrapped, W, H, Text, 0, [100, 10], 1, 1, "several words that do not fit in sixty pixels");
        Assert.True(Enumerable.Range(0, W * H).Where(i => wrapped[i] != white[i]).Max(i => i / W) > 60, "the text went down, not right");
    }

    [Fact]
    public void Marks_far_outside_the_picture_or_absurdly_big_change_nothing_and_return()
    {
        var before = Noise(W, H);
        foreach (var tool in new[] { Pen, Line, Arrow, Rectangle, Marker, Eraser })
        {
            Assert.Equal(before, Native(tool, 0xFF0000, [(int.MaxValue, int.MaxValue), (int.MaxValue - 5, int.MaxValue)]));
            Assert.Equal(before, Native(tool, 0xFF0000, [(int.MinValue, int.MinValue), (int.MinValue + 5, int.MinValue)]));
            Native(tool, 0xFF0000, [(int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue)]); // a line across everything: it ends
            if (tool != Arrow) Native(tool, 0xFF0000, [(80, 60), (81, 60)], scale: 1e9f);           // a scale beyond any photo (an arrow's head would be long, not wrong)
        }
        Assert.Equal(before, Native(0, 0xFF0000, [(80, 60)]));
        Assert.Equal(before, Native(99, 0xFF0000, [(80, 60)]));
        Assert.Equal(before, Native(Pen, 0xFF0000, []));
    }
}
