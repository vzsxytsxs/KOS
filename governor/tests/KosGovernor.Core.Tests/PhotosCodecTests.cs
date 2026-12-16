using System.Diagnostics;
using Xunit;
using static KosGovernor.Core.Tests.PhotosCore;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Photos opening and writing pictures through Windows' codecs (shell\photos\Codec.cpp): the limits checked before anything
/// is allocated, what a saved drawing carries (the picture and its color profile, nothing else), orientation, an animated GIF's
/// frames, and the arithmetic of the view (fit, zoom around the mouse, no gaps).
/// </summary>
public sealed class PhotosCodecTests
{
    const int W = 40, H = 24;

    // ---------- reading ----------

    [Theory]
    [InlineData(SavePng), InlineData(SaveBmp), InlineData(SaveTiff)]
    public void What_is_written_reads_back_pixel_for_pixel(int format)
    {
        var px = Noise(W, H);
        var back = Decode(Encode(px, W, H, format));
        Assert.Equal((OpenOk, W, H, 1, false), (back.Error, back.Width, back.Height, back.Frames, back.Alpha));
        Assert.Equal(px, back.Pixels);
    }

    [Fact]
    public void A_JPEG_reads_back_close_to_what_was_written()
    {
        var px = Gradient(W, H);
        var back = Decode(Encode(px, W, H, SaveJpeg));
        Assert.Equal((OpenOk, W, H), (back.Error, back.Width, back.Height));
        var worst = px.Zip(back.Pixels, (a, b) => new[] { 16, 8, 0 }.Max(s => Math.Abs((int)(a >> s & 0xFF) - (int)(b >> s & 0xFF)))).Max();
        Assert.True(worst <= 8, "a channel is off by " + worst); // quality 95 of a smooth picture
    }

    [Fact]
    public void Transparency_is_kept_where_the_format_has_it()
    {
        var px = Noise(W, H);
        for (var i = 0; i < px.Length; i += 3) px[i] = 0;                   // clear
        for (var i = 1; i < px.Length; i += 3) px[i] = 0x80402010;          // half there (premultiplied)
        foreach (var format in new[] { SavePng, SaveTiff })
        {
            var back = Decode(Encode(px, W, H, format, alpha: true));
            Assert.True(back.Alpha);
            Assert.Equal(px, back.Pixels);
        }
        Assert.False(Decode(Encode(px, W, H, SavePng)).Alpha);              // asked for none: none is written
        Assert.False(Decode(Encode(px, W, H, SaveJpeg, alpha: true)).Alpha); // a JPEG has nowhere to put it
    }

    [Fact]
    public void A_file_that_is_not_a_picture_or_stops_early_says_which()
    {
        Assert.Equal(OpenEmpty, Decode([]).Error);
        Assert.Equal(OpenNoCodec, Decode(Ascii("just some text, long enough to be looked at by every decoder")).Error);
        var png = Encode(Noise(W, H), W, H, SavePng);
        Assert.Equal(OpenDamaged, Decode(png[..40]).Error);
        Assert.Equal(OpenDamaged, Decode(Encode(Noise(W, H), W, H, SavePng), frame: 1).Error); // a frame the file doesn't have
    }

    [Theory]
    [InlineData(60000, 60000), InlineData(16001, 16001), InlineData(4000, 65000), InlineData(65000, 4000)]
    public void A_small_file_declaring_a_huge_picture_is_refused_before_anything_is_allocated(int width, int height)
    {
        // a real PNG whose header now claims another size (with the checksum that makes the header valid)
        var png = Encode(Noise(4, 4), 4, 4, SavePng);
        var header = Chunk("IHDR", Be32(width), Be32(height), png[24..29]);
        byte[] lying = [.. png[..8], .. header, .. png[33..]];
        var watch = Stopwatch.StartNew();
        var info = new int[4];
        Assert.Equal(OpenTooManyPixels, Decode(lying).Error);
        Assert.True(watch.ElapsedMilliseconds < 2000);
        Assert.Equal(0, KosPhotosPreview(lying, lying.Length, 100, 100, info));
        // sizes Windows' decoder itself won't take never get as far as the limit: refused all the same
        foreach (var (w, h) in new[] { (0x7FFFFFFF, 0x7FFFFFFF), (1, 0x7FFFFFFF), (0, 5) })
        {
            byte[] absurd = [.. png[..8], .. Chunk("IHDR", Be32(w), Be32(h), png[24..29]), .. png[33..]];
            Assert.Contains(Decode(absurd).Error, new[] { OpenTooManyPixels, OpenDamaged });
        }
    }

    [Fact]
    public void A_picture_just_under_the_limit_is_not_refused_for_its_size()
    {
        // 16000 x 16000 is exactly the limit of 256 million pixels: the header passes (the data behind it is 4 x 4, so decoding fails later)
        var png = Encode(Noise(4, 4), 4, 4, SavePng);
        byte[] big = [.. png[..8], .. Chunk("IHDR", Be32(16000), Be32(16000), png[24..29]), .. png[33..]];
        Assert.NotEqual(OpenTooManyPixels, Decode(big).Error);
    }

    [Fact]
    public void A_big_JPEG_has_a_quick_smaller_decode_for_the_first_paint()
    {
        const int w = 1600, h = 1200;
        var jpeg = Encode(Gradient(w, h), w, h, SaveJpeg);
        var info = new int[4];
        Assert.Equal(1, KosPhotosPreview(jpeg, jpeg.Length, 300, 200, info));
        Assert.Equal((w, h), (info[2], info[3]));
        Assert.True(info[0] >= 266 && info[1] >= 200 && info[0] <= w / 2, $"{info[0]} x {info[1]}"); // no smaller than the picture fit to the window (267 x 200), at most half its size
        Assert.Equal(info[0] * h, info[1] * w);                                                        // the same shape
        Assert.Equal(0, KosPhotosPreview(jpeg, jpeg.Length, 1000, 1000, info));                        // less than half saved: not worth a second decode
        Assert.Equal(0, KosPhotosPreview(jpeg, 0, 300, 200, info));
    }

    // ---------- what a saved drawing carries ----------

    static readonly byte[] Icc = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "spool", "drivers", "color", "sRGB Color Space Profile.icm"));

    [Theory]
    [InlineData(SaveJpeg), InlineData(SavePng), InlineData(SaveBmp), InlineData(SaveTiff)]
    public void A_saved_drawing_has_the_originals_color_profile_and_none_of_its_metadata(int format)
    {
        var plain = Encode(Gradient(W, H), W, H, SaveJpeg);
        // (the XMP here isn't well formed: Windows then gives no profile for the file, which is why the profile is read from a stripped copy)
        var original = Insert(plain, AfterJfif(plain), ExifSegment(PhoneExif(6)), XmpSegment(), Segment(0xE2, Ascii("ICC_PROFILE\0"), [1, 1], Icc), Comment("mine"));
        Assert.True(Scan(original).Removable);
        var saved = Encode(Decode(original).Pixels, W, H, format, profileFrom: original);
        var report = Scan(saved);
        if (format is SaveJpeg or SavePng)
        {
            Assert.Equal("yes", report.Support);
            Assert.Equal(["colorprofile"], report.Kinds);
            Assert.Equal(StripNothing, Strip(saved).Result);
        }
        // whatever the format: the place, the camera and the author's name are nowhere in the bytes, and the profile is (but for a BMP, which has no room for one)
        foreach (var secret in new[] { "KOSCam", "Somebody", "Firmware", "xmpmeta", "mine" }) Assert.Equal(-1, saved.AsSpan().IndexOf(Ascii(secret)));
        if (format is SaveJpeg or SaveTiff) Assert.True(saved.AsSpan().IndexOf(Icc.AsSpan(128, 64)) >= 0, "the profile's tag table isn't in the file"); // a PNG compresses it
        // and without an original to take a profile from, nothing at all is added
        var bare = Encode(Noise(W, H), W, H, format);
        if (format is SaveJpeg or SavePng) Assert.False(Scan(bare).Removable);
        Assert.Equal(-1, bare.AsSpan().IndexOf(Icc.AsSpan(128, 64)));
    }

    [Theory]
    [InlineData(FJpeg, SaveJpeg, true), InlineData(FPng, SavePng, true), InlineData(FBmp, SaveBmp, true), InlineData(FTiff, SaveTiff, true)]
    [InlineData(FGif, SavePng, false), InlineData(FWebp, SavePng, false), InlineData(FHeif, SavePng, false), InlineData(FAvif, SavePng, false), InlineData(FIco, SavePng, false), InlineData(0, SavePng, false), InlineData(77, SavePng, false)]
    public void A_drawing_is_saved_in_the_originals_format_when_Windows_can_write_it_whole_else_as_PNG(int original, int expected, bool same)
    {
        Assert.Equal(expected, KosPhotosSaveFormat(original, out var isSame));
        Assert.Equal(same, isSame != 0);
    }

    [Fact]
    public void Encoding_refuses_sizes_that_are_not_a_picture()
    {
        var output = new byte[1024];
        var px = Noise(4, 4);
        Assert.Equal(0, KosPhotosEncode(px, 0, 4, 0, SavePng, null, 0, output, output.Length));
        Assert.Equal(0, KosPhotosEncode(px, -4, 4, 0, SavePng, null, 0, output, output.Length));
        Assert.Equal(0, KosPhotosEncode(px, 4, 4, 0, 9, null, 0, output, output.Length));
        Assert.Equal(-1, KosPhotosEncode(px, 4, 4, 0, SavePng, null, 0, output, 10));
        // a profile source that isn't a picture is ignored, not an error
        Assert.True(KosPhotosEncode(px, 4, 4, 0, SavePng, Ascii("not a picture"), 13, output, output.Length) > 0);
    }

    // ---------- orientation ----------

    static (uint[] Pixels, int Width, int Height) Orient(uint[] px, int w, int h, int orientation)
    {
        var output = new uint[px.Length];
        var size = new int[2];
        Assert.Equal(1, KosPhotosOrient(px, w, h, orientation, output, size));
        return (output, size[0], size[1]);
    }

    [Theory]
    [InlineData(1, 3, "abc def")]
    [InlineData(2, 3, "cba fed")]  // mirrored left to right
    [InlineData(3, 3, "fed cba")]  // upside down
    [InlineData(4, 3, "def abc")]  // mirrored top to bottom
    [InlineData(5, 2, "ad be cf")] // mirrored along the diagonal
    [InlineData(6, 2, "da eb fc")] // a quarter turn clockwise: what a phone held upright stores
    [InlineData(7, 2, "fc eb da")]
    [InlineData(8, 2, "cf be ad")] // a quarter turn the other way
    [InlineData(0, 3, "abc def"), InlineData(9, 3, "abc def"), InlineData(-3, 3, "abc def")] // not an orientation: as stored
    public void Each_EXIF_orientation_puts_the_pixels_where_the_standard_says(int orientation, int width, string rows)
    {
        var (px, w, h) = Orient([.. "abcdef".Select(c => (uint)c)], 3, 2, orientation);
        Assert.Equal((width, 6 / width), (w, h));
        Assert.Equal(rows.Replace(" ", ""), new string([.. px.Select(p => (char)p)]));
    }

    [Fact]
    public void Turning_a_quarter_at_a_time_composes_with_every_orientation()
    {
        var px = Noise(5, 3);
        for (var orientation = 1; orientation <= 8; orientation++)
        {
            var (start, w, h) = Orient(px, 5, 3, orientation);
            for (var turns = -4; turns <= 5; turns++)
            {
                // turning the oriented picture by hand...
                var (expected, ew, eh) = (start, w, h);
                for (var i = ((turns % 4) + 4) % 4; i > 0; i--) (expected, ew, eh) = Orient(expected, ew, eh, 6);
                // ...is one orientation applied to the stored one
                var (composed, cw, ch) = Orient(px, 5, 3, KosPhotosCompose(orientation, turns));
                Assert.Equal((ew, eh), (cw, ch));
                Assert.Equal(expected, composed);
            }
        }
        Assert.Equal([6, 3, 8, 1], new[] { 1, 2, 3, 4 }.Select(turns => KosPhotosCompose(1, turns)));
        Assert.Equal(8, KosPhotosCompose(1, -1));
        Assert.Equal(6, KosPhotosCompose(0, 1)); // no orientation is "as stored"
    }

    [Fact]
    public void The_matrix_the_window_draws_with_moves_each_pixel_where_the_copy_does()
    {
        const int w = 5, h = 3;
        var px = Enumerable.Range(0, w * h).Select(i => (uint)i).ToArray();
        var m = new float[6];
        for (var orientation = 1; orientation <= 8; orientation++)
        {
            var (turned, tw, _) = Orient(px, w, h, orientation);
            KosPhotosOrientMatrix(orientation, w, h, m);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    // the pixel's center through the matrix lands in the center of the pixel the copy wrote
                    float cx = m[0] * (x + .5f) + m[2] * (y + .5f) + m[4], cy = m[1] * (x + .5f) + m[3] * (y + .5f) + m[5];
                    Assert.Equal(px[y * w + x], turned[(int)cy * tw + (int)cx]);
                    Assert.Equal(.5f, cx - (int)cx, 3);
                }
        }
    }

    // ---------- an animated GIF ----------

    static readonly uint[] Colors = [0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF];
    const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, Clear = 0;

    static (int Width, int Height, uint[] Delays, uint[][] Frames)? Animate(byte[] gif)
    {
        var info = new int[3];
        if (KosPhotosAnimation(gif, gif.Length, info, null, null, 0) == 0) return null;
        var delays = new uint[info[2]];
        var pixels = new uint[info[0] * info[1] * info[2]];
        Assert.Equal(1, KosPhotosAnimation(gif, gif.Length, info, delays, pixels, pixels.Length));
        return (info[0], info[1], delays, [.. pixels.Chunk(info[0] * info[1])]);
    }

    static byte[] Solid(int count, byte index) => [.. Enumerable.Repeat(index, count)];

    [Fact]
    public void An_animated_GIFs_frames_are_composed_as_each_one_asks()
    {
        var gif = Gif(4, 4, Colors,
            new GifFrame(0, 0, 4, 4, Solid(16, 0), Delay: 5),                                    // red everywhere
            new GifFrame(1, 1, 2, 2, Solid(4, 1), Delay: 0, Disposal: 2),                        // a green square, cleared when its time is up
            new GifFrame(2, 2, 2, 2, [2, 3, 3, 2], Delay: 20, Disposal: 3, Transparent: 3),      // blue with holes, put back to what was under it
            new GifFrame(0, 0, 1, 1, [2], Delay: 1));                                            // one blue pixel
        var animation = Animate(gif);
        Assert.NotNull(animation);
        var (w, h, delays, frames) = animation.Value;
        Assert.Equal((4, 4, 4), (w, h, frames.Length));
        Assert.Equal([50u, 100u, 200u, 100u], delays); // hundredths of a second; 0 and 1 are shown at a tenth

        uint[] first = [.. Enumerable.Repeat(Red, 16)];
        Assert.Equal(first, frames[0]);
        uint[] second = [.. first];
        foreach (var i in new[] { 5, 6, 9, 10 }) second[i] = Green;
        Assert.Equal(second, frames[1]);
        uint[] cleared = [.. first];
        foreach (var i in new[] { 5, 6, 9, 10 }) cleared[i] = Clear;                  // the green square's place is empty now
        uint[] third = [.. cleared];
        third[10] = Blue; third[15] = Blue;                                           // the holes show what is under: nothing at 11 and 14's red
        Assert.Equal(third, frames[2]);
        uint[] fourth = [.. cleared];                                                 // frame three is gone without a trace
        fourth[0] = Blue;
        Assert.Equal(fourth, frames[3]);
        Assert.Equal(4, Decode(gif).Frames);
    }

    [Fact]
    public void A_frame_reaching_outside_the_canvas_is_cut_and_a_single_picture_is_not_an_animation()
    {
        var gif = Gif(2, 2, Colors, new GifFrame(0, 0, 2, 2, Solid(4, 0)), new GifFrame(1, 1, 3, 3, Solid(9, 2), Delay: 3));
        var animation = Animate(gif);
        Assert.NotNull(animation);
        Assert.Equal([Red, Red, Red, Blue], animation.Value.Frames[1]);
        // a frame wider than what is left of its rows: the pixels past the right edge don't spill into the rows below
        var wide = Animate(Gif(4, 4, Colors, new GifFrame(0, 0, 4, 4, Solid(16, 0)), new GifFrame(2, 0, 4, 2, Solid(8, 2), Delay: 3)));
        Assert.NotNull(wide);
        Assert.Equal([Red, Red, Blue, Blue, Red, Red, Blue, Blue, Red, Red, Red, Red, Red, Red, Red, Red], wide.Value.Frames[1]);
        Assert.Null(Animate(Gif(2, 2, Colors, new GifFrame(0, 0, 2, 2, Solid(4, 0)))));
        Assert.Null(Animate(Encode(Noise(4, 4), 4, 4, SavePng)));
        Assert.Null(Animate([]));
        // a canvas of 65535 x 65535 for two tiny frames: refused by its size, not by running out of memory
        var huge = Gif(2, 2, Colors, new GifFrame(0, 0, 2, 2, Solid(4, 0)), new GifFrame(0, 0, 2, 2, Solid(4, 1)));
        huge[6] = huge[7] = huge[8] = huge[9] = 0xFF;
        Assert.Null(Animate(huge));
    }

    // ---------- the view ----------

    static (float Scale, float X, float Y) View(int what, (float Scale, float X, float Y) view, int pw, int ph, float vw, float vh, float factor = 1, float atX = 0, float atY = 0)
    {
        float[] v = [view.Scale, view.X, view.Y];
        KosPhotosView(what, v, [factor, atX, atY], pw, ph, vw, vh);
        return (v[0], v[1], v[2]);
    }
    static (float Scale, float X, float Y) Fit(int pw, int ph, float vw, float vh) => View(0, default, pw, ph, vw, vh);
    static (float Scale, float X, float Y) Zoom((float, float, float) view, float factor, float atX, float atY, int pw, int ph, float vw, float vh) => View(2, view, pw, ph, vw, vh, factor, atX, atY);

    [Fact]
    public void A_picture_opens_fit_to_the_window_centered_and_never_enlarged()
    {
        Assert.Equal((0.25f, 0f, 125f), Fit(4000, 3000, 1000, 1000));   // wider than tall: bars above and below
        Assert.Equal((0.25f, 250f, 0f), Fit(2000, 4000, 1000, 1000));
        Assert.Equal((1f, 450f, 460f), Fit(100, 80, 1000, 1000));       // a small picture stays its size
        Assert.Equal((1f, 0f, 0f), Fit(1000, 1000, 1000, 1000));
        Assert.Equal(1f, Fit(0, 0, 1000, 1000).Scale);                  // nothing to fit: nothing divides by zero
        Assert.Equal(1f, Fit(100, 100, 0, 0).Scale);
    }

    [Fact]
    public void Zoom_keeps_the_point_under_the_mouse_and_stays_between_fit_and_the_limit()
    {
        const int pw = 4000, ph = 3000;
        const float vw = 1000, vh = 800;
        var view = Fit(pw, ph, vw, vh);
        // the picture's point under the mouse before and after
        static (float, float) Under((float Scale, float X, float Y) v, float x, float y) => ((x - v.X) / v.Scale, (y - v.Y) / v.Scale);
        var zoomed = Zoom(Zoom(view, 2, 300, 500, pw, ph, vw, vh), 1.5f, 300, 500, pw, ph, vw, vh);
        Assert.Equal(0.75f, zoomed.Scale, 4);
        var (bx, by) = Under(Zoom(view, 2, 300, 500, pw, ph, vw, vh), 300, 500);
        var (ax, ay) = Under(zoomed, 300, 500);
        Assert.Equal(bx, ax, 0);
        Assert.Equal(by, ay, 0);
        // out past the fit: back to the fit, centered
        Assert.Equal(view, Zoom(zoomed, 0.01f, 300, 500, pw, ph, vw, vh));
        // in past the limit: the limit
        var most = view;
        for (var i = 0; i < 40; i++) most = Zoom(most, 2, 500, 400, pw, ph, vw, vh);
        Assert.Equal(32f, most.Scale);
        // the wheel stops at the real size on its way through, in both directions
        Assert.Equal(1f, Zoom((0.8f, 0, 0), 2, 500, 400, pw, ph, vw, vh).Scale);
        Assert.Equal(1f, Zoom((1.6f, 0, 0), 0.5f, 500, 400, pw, ph, vw, vh).Scale);
        Assert.Equal(2f, Zoom((1f, 0, 0), 2, 500, 400, pw, ph, vw, vh).Scale);
        // a small picture can't be made smaller than itself
        Assert.Equal(1f, Zoom(Fit(100, 80, vw, vh), 0.5f, 10, 10, 100, 80, vw, vh).Scale);
        // a factor that isn't one changes nothing
        Assert.Equal(view, Zoom(view, 0, 1, 1, pw, ph, vw, vh));
        Assert.Equal(view, Zoom(view, float.NaN, 1, 1, pw, ph, vw, vh));
    }

    [Theory]
    [InlineData(500f, 300f, 0f, 0f)]            // dragged right and down past the edge: no gap at the left or the top
    [InlineData(-5000f, -5000f, -1000f, -700f)] // dragged past the other edge: no gap at the right or the bottom
    [InlineData(-200f, -100f, -200f, -100f)]    // inside: where it was put
    public void Dragging_never_leaves_a_gap_beside_a_picture_bigger_than_the_window(float x, float y, float expectedX, float expectedY)
    {
        var view = View(1, (1, x, y), 2000, 1500, 1000, 800);
        Assert.Equal((1f, expectedX, expectedY), view);
    }

    [Fact]
    public void A_picture_smaller_than_the_window_on_one_side_stays_centered_on_it()
    {
        Assert.Equal((1f, -300f, 250f), View(1, (1, -300, 999), 2000, 300, 1000, 800));
    }

    [Theory]
    [InlineData("photo.jpg", true), InlineData("PHOTO.JPG", true), InlineData("a.b.Png", true), InlineData("x.jpeg", true), InlineData("x.jfif", true), InlineData("x.webp", true)]
    [InlineData("x.heic", true), InlineData("x.avif", true), InlineData("x.gif", true), InlineData("x.bmp", true), InlineData("x.tiff", true), InlineData("x.ico", true)]
    [InlineData("notes.txt", false), InlineData("jpg", false), InlineData("", false), InlineData("folder.jpg\\file", false), InlineData("movie.mp4", false), InlineData("x.jpgx", false), InlineData("x.", false)]
    public void The_folder_walk_lists_pictures_by_their_extension(string name, bool listed) =>
        Assert.Equal(listed, KosPhotosListed(name) != 0);
}
