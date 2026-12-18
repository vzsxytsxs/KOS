using System.Diagnostics;
using Xunit;
using static KosGovernor.Core.Tests.PhotosCore;

namespace KosGovernor.Core.Tests;

/// <summary>
/// "Remove all metadata" (shell\photos\Meta.cpp): what is found, what is left after, and that the picture's own bytes are not
/// touched. Then the same code against files made to break it: cut short, with sizes that lie, offsets outside the file and
/// blocks repeated to the limit. None may crash or hang, and a file that can't be followed is refused, never guessed at.
/// </summary>
public sealed class PhotosMetaTests
{
    const int W = 48, H = 32;
    static readonly byte[] BaseJpeg = Encode(Gradient(W, H), W, H, SaveJpeg);
    static readonly byte[] BasePng = Encode(Noise(W, H), W, H, SavePng);
    static readonly byte[] Icc = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "spool", "drivers", "color", "sRGB Color Space Profile.icm"));

    static byte[] IccSegment() => Segment(0xE2, Ascii("ICC_PROFILE\0"), [1, 1], Icc);

    /// <summary>A photo as a phone leaves it: EXIF (camera, dates, place, thumbnail), XMP, IPTC, a comment, a maker's block, a second picture after the end.</summary>
    static byte[] PhoneJpeg(int orientation, bool profile = false, bool little = true) =>
        [.. Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(PhoneExif(orientation, little)), XmpSegment(), profile ? IccSegment() : [], IptcSegment(),
            Segment(0xE2, Ascii("MPF\0"), new byte[40]), Comment("shot at home"), Segment(0xEB, Ascii("Maker"), new byte[20])),
         .. BaseJpeg]; // a second picture after the first one's end, as motion and depth photos have

    [Fact]
    public void What_the_encoder_writes_has_nothing_to_remove()
    {
        // the files the other tests start from: if Windows' encoders began writing metadata, every "nothing left" below would be about that
        foreach (var file in new[] { BaseJpeg, BasePng })
        {
            var report = Scan(file);
            Assert.Equal("yes", report.Support);
            Assert.False(report.Removable);
            Assert.Equal(StripNothing, Strip(file).Result);
        }
    }

    [Fact]
    public void A_phone_photo_lists_what_it_carries()
    {
        var report = Scan(PhoneJpeg(6));
        Assert.Equal("JPEG", report.Format);
        Assert.Equal("yes", report.Support);
        Assert.Equal(6, report.Orientation);
        Assert.Equal("KOSCam One", report.One("camera").Value);
        Assert.Equal("2025:12:31 23:59:58", report.One("date").Value); // when it was taken, not when the file was last changed
        Assert.Equal("-23.55000, -46.63333", report.One("gps").Value);
        Assert.Equal("Firmware 1.2", report.One("software").Value);
        Assert.Equal("Somebody, All rights", report.One("author").Value);
        Assert.Equal(300, report.One("thumbnail").Bytes);
        Assert.Equal("shot at home", report.One("comment").Value);
        Assert.Contains("xmp", report.Kinds);
        Assert.Contains("iptc", report.Kinds);
        Assert.Equal(BaseJpeg.Length, report.One("trailing").Bytes);
        Assert.Equal(["APP2 MPF", "APP11 Maker"], report.Items.Where(i => i.Kind == "other").Select(i => i.Value));
        Assert.True(report.Removable);
        Assert.DoesNotContain(report.Items, i => i.Kept);
    }

    [Theory]
    [InlineData(0), InlineData(1)]
    public void A_stripped_JPEG_is_the_picture_byte_for_byte(int orientation)
    {
        // the phone photo is the encoder's file plus metadata: without the metadata it is the encoder's file again, every byte
        Assert.Equal(BaseJpeg, StripOkay(PhoneJpeg(orientation)));
    }

    [Theory]
    [InlineData(3, true), InlineData(6, true), InlineData(8, false), InlineData(2, true), InlineData(5, false)]
    public void A_turned_JPEG_keeps_its_orientation_and_nothing_else(int orientation, bool little)
    {
        var stripped = StripOkay(PhoneJpeg(orientation, little: little));
        // the encoder's file with one block added after JFIF's header: the orientation alone
        Assert.Equal(Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(BareTiff(orientation))), stripped);
        var after = Scan(stripped);
        Assert.Equal(orientation, after.Orientation);
        var kept = Assert.Single(after.Items);
        Assert.Equal(("orientation", true, orientation.ToString()), (kept.Kind, kept.Kept, kept.Value));
        Assert.Equal(StripNothing, Strip(stripped).Result); // and a second pass finds nothing to do
    }

    [Fact]
    public void A_stripped_JPEG_decodes_to_the_same_pixels()
    {
        var phone = PhoneJpeg(6, profile: true);
        Assert.Equal(Decode(phone).Pixels, Decode(StripOkay(phone)).Pixels);
    }

    [Fact]
    public void The_color_profile_stays()
    {
        var phone = PhoneJpeg(1, profile: true);
        Assert.True(Scan(phone).One("colorprofile").Kept);
        var stripped = StripOkay(phone);
        Assert.Equal(Insert(BaseJpeg, AfterJfif(BaseJpeg), IccSegment()), stripped);
        Assert.Equal(["colorprofile"], Scan(stripped).Kinds);
    }

    [Fact]
    public void The_thumbnail_inside_JFIFs_header_goes_and_the_header_stays()
    {
        // JFIF's header may carry a small copy of the picture: 2 x 1 pixels here, six bytes after the two sizes
        var at = AfterJfif(BaseJpeg);
        byte[] header = [.. BaseJpeg[6..18], 2, 1, 1, 2, 3, 4, 5, 6];
        byte[] withThumbnail = [0xFF, 0xD8, .. Segment(0xE0, header), .. BaseJpeg[at..]];
        Assert.Equal(6, Scan(withThumbnail).One("thumbnail").Bytes);
        Assert.Equal(BaseJpeg, StripOkay(withThumbnail));
        // the extension segment that carries a thumbnail of its own goes whole
        Assert.Equal(BaseJpeg, StripOkay(Insert(BaseJpeg, at, Segment(0xE0, Ascii("JFXX\0"), [0x13, 1, 1, 9, 9, 9]))));
    }

    [Fact]
    public void Only_the_first_EXIF_blocks_orientation_counts_and_a_second_bare_block_goes()
    {
        var at = AfterJfif(BaseJpeg);
        // a bare block (kept as it is) followed by a full one: the full one goes, the picture stays turned the way the first says
        var two = Insert(BaseJpeg, at, ExifSegment(BareTiff(6)), ExifSegment(PhoneExif(3)));
        Assert.Equal(Insert(BaseJpeg, at, ExifSegment(BareTiff(6))), StripOkay(two));
        // a bare block that isn't the first isn't the one viewers read: it goes like any other
        foreach (var firstSays in new[] { 0, 1 })
        {
            var late = Insert(BaseJpeg, at, ExifSegment(PhoneExif(firstSays)), ExifSegment(BareTiff(6)));
            Assert.Equal(firstSays, Scan(late).Orientation);
            Assert.Equal(BaseJpeg, StripOkay(late));
        }
    }

    [Fact]
    public void A_block_with_only_the_orientation_1_is_removed()
    {
        // "as stored" needs no block: one that says so is metadata like the rest
        Assert.Equal(BaseJpeg, StripOkay(Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(BareTiff(1)))));
    }

    [Fact]
    public void A_JPEG_with_a_marker_outside_the_everyday_set_is_refused()
    {
        var odd = Insert(PhoneJpeg(1), AfterJfif(BaseJpeg), Segment(0xF7, new byte[8])); // JPEG-LS's frame marker
        Assert.Equal("unsupported", Scan(odd).Support);
        Assert.Empty(Scan(odd).Items);
        Assert.Equal(StripUnsupported, Strip(odd).Result);
    }

    // ---------- PNG ----------

    static byte[] RichPng(int orientation = 0)
    {
        var idat = ChunkAt(BasePng, "IDAT");
        var png = Insert(BasePng, idat,
            Chunk("tEXt", Ascii("Author\0Somebody")), Chunk("zTXt", Ascii("Comment\0\0"), [0x78, 0x9C, 3, 0, 0, 0, 0, 1]), Chunk("iTXt", Ascii("XML:com.adobe.xmp\0\0\0\0\0<x:xmpmeta/>")),
            Chunk("tIME", [0x07, 0xEA, 12, 15, 10, 30, 59]), Chunk("eXIf", PhoneExif(orientation)), Chunk("prVt", [1, 2, 3]));
        return [.. png, .. Ascii("something after the end")];
    }

    [Fact]
    public void A_PNG_lists_its_text_time_and_EXIF()
    {
        var report = Scan(RichPng());
        Assert.Equal(("PNG", "yes"), (report.Format, report.Support));
        Assert.Equal(["Author: Somebody", "Comment"], report.Items.Where(i => i.Kind == "text").Select(i => i.Value)); // a compressed text shows its keyword only
        Assert.Equal("2026-12-15 10:30:59", report.One("time").Value);
        Assert.Equal("KOSCam One", report.One("camera").Value);
        Assert.Equal("prVt", report.One("other").Value);
        Assert.Contains("xmp", report.Kinds);
        Assert.Contains("gps", report.Kinds);
        Assert.Equal(23, report.One("trailing").Bytes);
    }

    [Fact]
    public void A_stripped_PNG_is_the_picture_byte_for_byte()
    {
        Assert.Equal(BasePng, StripOkay(RichPng()));
        Assert.Equal(BasePng, StripOkay(RichPng(1)));
    }

    [Fact]
    public void A_turned_PNG_keeps_its_orientation_in_a_chunk_that_checks_out()
    {
        var stripped = StripOkay(RichPng(8));
        var bare = Chunk("eXIf", BareTiff(8)); // the test's own checksum: the chunk Strip wrote must carry the same one
        Assert.Equal(Insert(BasePng, ChunkAt(BasePng, "IDAT") , bare), stripped);
        Assert.Equal(8, Scan(stripped).Orientation);
        Assert.Equal(StripNothing, Strip(stripped).Result);
        Assert.Equal(Decode(BasePng).Pixels, Decode(stripped).Pixels); // and Windows' decoder still takes the file
    }

    // ---------- GIF ----------

    static readonly uint[] FourColors = [0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF];
    static readonly GifPart Loop = new GifApp("NETSCAPE2.0", [1, 0, 0]);
    static readonly GifPart[] TwoFrames = [new GifFrame(0, 0, 2, 2, [0, 1, 2, 3], Delay: 5), new GifFrame(0, 0, 2, 2, [3, 2, 1, 0], Delay: 7)];

    [Fact]
    public void A_stripped_GIF_keeps_its_frames_timing_and_loop()
    {
        var clean = Gif(2, 2, FourColors, [Loop, .. TwoFrames]);
        byte[] rich = [.. Gif(2, 2, FourColors, Loop, new GifComment("made by somebody"), TwoFrames[0], new GifApp("XMP DataXMP", Ascii("<x:xmpmeta/>")), new GifApp("SomeTool1.0", [1, 2, 3]), TwoFrames[1]), 1, 2, 3];
        var report = Scan(rich);
        Assert.Equal(("GIF", "yes"), (report.Format, report.Support));
        Assert.Equal("made by somebody", report.One("comment").Value);
        Assert.Equal("SomeTool1.0", report.One("other").Value);
        Assert.Contains("xmp", report.Kinds);
        Assert.Equal(3, report.One("trailing").Bytes);
        Assert.Equal(clean, StripOkay(rich));
        Assert.Equal(StripNothing, Strip(clean).Result);
    }

    // ---------- WebP ----------

    static readonly byte[] Vp8 = RiffChunk("VP8 ", [.. Enumerable.Range(0, 41).Select(i => (byte)(i * 7))]); // an odd size: a padding byte follows

    [Fact]
    public void A_stripped_WebP_keeps_the_picture_and_corrects_its_header()
    {
        var profile = RiffChunk("ICCP", Icc);
        byte[] rich = [.. Webp(Vp8x(0x2C), profile, Vp8, RiffChunk("EXIF", PhoneExif(1)), RiffChunk("XMP ", Ascii("<x:xmpmeta/>")), RiffChunk("MadE", [1, 2, 3])), 9, 9, 9, 9];
        var report = Scan(rich);
        Assert.Equal(("WebP", "yes"), (report.Format, report.Support));
        Assert.Equal("KOSCam One", report.One("camera").Value);
        Assert.Equal("MadE", report.One("other").Value);
        Assert.Contains("xmp", report.Kinds);
        Assert.Equal(4, report.One("trailing").Bytes);
        Assert.True(report.One("colorprofile").Kept);
        // the flags that said "EXIF and XMP inside" are cleared, the container's size is the new one, the picture's chunk is untouched
        Assert.Equal(Webp(Vp8x(0x20), profile, Vp8), StripOkay(rich));
    }

    [Fact]
    public void A_turned_WebP_keeps_its_orientation()
    {
        var rich = Webp(Vp8x(0x0C), Vp8, RiffChunk("EXIF", [.. Ascii("Exif\0\0"), .. PhoneExif(6)]), RiffChunk("XMP ", [1]));
        Assert.Equal(6, Scan(rich).Orientation);
        Assert.Equal(Webp(Vp8x(0x08), Vp8, RiffChunk("EXIF", BareTiff(6))), StripOkay(rich));
    }

    // ---------- formats nothing is removed from ----------

    [Fact]
    public void Formats_it_cannot_take_apart_are_refused_and_say_so()
    {
        var px = Noise(8, 8);
        Assert.Equal(("BMP", "nometadata"), (Scan(Encode(px, 8, 8, SaveBmp)).Format, Scan(Encode(px, 8, 8, SaveBmp)).Support));
        var tiff = PhoneExif(6);
        var report = Scan(tiff);
        Assert.Equal(("TIFF", "unsupported", 6), (report.Format, report.Support, report.Orientation));
        Assert.Equal("KOSCam One", report.One("camera").Value); // it still says what is there
        Assert.False(report.Removable);
        byte[] heif = [0, 0, 0, 24, .. Ascii("ftypheic"), .. new byte[40]], avif = [0, 0, 0, 24, .. Ascii("ftypavif"), .. new byte[40]], ico = [0, 0, 1, 0, 1, 0, .. new byte[40]];
        Assert.Equal(["HEIF", "AVIF", "ICO", "unknown"], new[] { heif, avif, ico, Ascii("not a picture at all") }.Select(f => Scan(f).Format));
        foreach (var file in new[] { Encode(px, 8, 8, SaveBmp), tiff, heif, avif, ico, Ascii("not a picture at all"), Array.Empty<byte>() })
            Assert.Equal(StripUnsupported, Strip(file).Result);
    }

    [Fact]
    public void The_format_is_what_the_bytes_say()
    {
        // the name plays no part: a PNG is a PNG whatever it is called (the functions never see a name)
        Assert.Equal("PNG", Scan(BasePng).Format);
        Assert.Equal("JPEG", Scan(BaseJpeg).Format);
    }

    [Fact]
    public void Text_from_a_file_is_shown_without_control_or_reordering_characters()
    {
        var report = Scan(Insert(BaseJpeg, AfterJfif(BaseJpeg), Segment(0xFE, [.. Ascii("a\r\nb\x1B[31m"), 0xE2, 0x80, 0xAE, .. Ascii("gpj.exe"), .. new byte[500]])));
        Assert.Equal("a  b [31m gpj.exe", report.One("comment").Value);
        var longText = Scan(Insert(BaseJpeg, AfterJfif(BaseJpeg), Comment(new string('x', 5000)))).One("comment").Value;
        Assert.Equal(120, longText.Length);
    }

    // ---------- hostile files ----------

    static byte[] RichGif() => [.. Gif(2, 2, FourColors, Loop, new GifComment("made by somebody"), TwoFrames[0], new GifApp("XMP DataXMP", Ascii("<x:xmpmeta/>")), TwoFrames[1]), 1, 2, 3];
    static byte[] RichWebp() => [.. Webp(Vp8x(0x2C), RiffChunk("ICCP", new byte[9]), Vp8, RiffChunk("EXIF", PhoneExif(6)), RiffChunk("XMP ", Ascii("<x:xmpmeta/>"))), 9, 9];

    public static TheoryData<string> Parsers => new() { "jpeg", "png", "gif", "webp", "tiff" };
    static byte[] Rich(string parser) => parser switch { "jpeg" => PhoneJpeg(6, profile: true)[..^BaseJpeg.Length], "png" => RichPng(8), "gif" => RichGif(), "webp" => RichWebp(), _ => PhoneExif(6) };

    /// <summary>Whatever the bytes: a report, and a strip that is either refused or leaves nothing to remove.</summary>
    static void Survives(byte[] file)
    {
        var report = Scan(file);
        var (result, bytes) = Strip(file);
        if (result == StripOk)
        {
            var after = Scan(bytes);
            Assert.Equal("yes", after.Support);
            Assert.False(after.Removable);
            Assert.True(bytes.Length < file.Length + 64);
        }
        else Assert.Empty(bytes);
        // a file it could follow and found something in is always stripped: Strip's own check of its result never fails
        Assert.Equal(report.Removable, result == StripOk);
    }

    [Theory, MemberData(nameof(Parsers))]
    public void Cut_short_at_every_length_it_is_refused_or_still_right(string parser)
    {
        var file = Rich(parser);
        Assert.Equal(parser == "tiff" ? "unsupported" : "yes", Scan(file).Support);
        for (var length = 0; length < file.Length; length++) Survives(file[..length]);
        if (parser is "jpeg" or "png")
        {
            // cut anywhere before its end mark, the file is never taken for a whole one
            var whole = parser == "jpeg" ? PhoneJpeg(0)[..^(BaseJpeg.Length + 1)] : RichPng()[..^24];
            for (var length = 0; length < whole.Length; length += 7) Assert.NotEqual(StripOk, Strip(whole[..length]).Result);
        }
    }

    [Theory, MemberData(nameof(Parsers))]
    public void With_any_byte_changed_it_is_refused_or_still_right(string parser)
    {
        var file = Rich(parser);
        var random = new Random(23);
        for (var round = 0; round < 3000; round++)
        {
            var broken = (byte[])file.Clone();
            for (var n = random.Next(1, 4); n > 0; n--) broken[random.Next(broken.Length)] = (byte)(random.Next(4) switch { 0 => 0x00, 1 => 0xFF, 2 => 0x7F, _ => random.Next(256) });
            Survives(broken);
        }
    }

    [Fact]
    public void Sizes_that_lie_are_refused()
    {
        var at = AfterJfif(BaseJpeg);
        // JPEG: a segment longer than what is left of the file; one shorter than its own length field
        var segment = Comment("x");
        Refused(Insert(BaseJpeg, at, [0xFF, 0xFE, 0xFF, 0xFF]), "damaged");
        Refused(Insert(BaseJpeg, at, [0xFF, 0xFE, 0x00, 0x01]), "damaged");
        Refused([.. BaseJpeg[..at], .. segment[..3]], "damaged");
        // PNG: a chunk as long as four gigabytes, one a byte longer than the file, a header of the wrong size
        var idat = ChunkAt(BasePng, "IDAT");
        Refused(Insert(BasePng, idat, [0xFF, 0xFF, 0xFF, 0xFF, .. Ascii("tEXt")]), "damaged");
        Refused(Insert(BasePng, idat, [0x7F, 0xFF, 0xFF, 0xFF, .. Ascii("tEXt")]), "damaged");
        Refused([.. BasePng[..idat], .. Be32(BasePng.Length), .. BasePng[(idat + 4)..]], "damaged");
        Refused([.. BasePng[..8], .. Chunk("IHDR", new byte[12]), .. BasePng[33..]], "damaged");
        // GIF: a sub-block that runs past the end, a color table bigger than the file
        var gif = RichGif();
        Refused([.. gif[..^6], 200, 1, 2], "damaged");
        Refused([.. gif[..10], 0x87, .. gif[11..40]], "damaged");
        // WebP: a container that says it is bigger than the file, a chunk bigger than its container, an extended header that is too short
        var webp = RichWebp();
        Refused([.. webp[..4], .. Le32(webp.Length), .. webp[8..]], "damaged");
        Refused(Webp(Vp8x(0), [.. Ascii("EXIF"), .. Le32(5000), 1, 2, 3, 4]), "damaged");
        Refused(Webp(RiffChunk("VP8X", [0, 0, 0, 0]), Vp8), "damaged");
        Refused(Webp(Vp8, Vp8x(0)), "damaged");
    }

    static void Refused(byte[] file, string support)
    {
        Assert.Equal(support, Scan(file).Support);
        Assert.Empty(Scan(file).Items);
        Assert.NotEqual(StripOk, Strip(file).Result);
    }

    [Fact]
    public void EXIF_offsets_outside_the_block_read_nothing_and_remove_everything()
    {
        var t = new TiffWriter(true);
        // a text 60000 bytes long in a block of a few dozen; a text at an offset past the end; a count that wraps 32 bits
        var lying = t.Build([new Field(0x010F, 2, 60000, [1, 2, 3, 4, 5]), new Field(0x0110, 2, 8, t.U32(0xFFFFFFF0)), new Field(0x0131, 5, 0x20000001, t.U32(16)), t.Short(0x0112, 6)]);
        var file = Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(lying));
        var report = Scan(file);
        Assert.Equal("yes", report.Support);
        Assert.Equal(6, report.Orientation); // the one honest field is still read
        Assert.DoesNotContain("camera", report.Kinds);
        Assert.DoesNotContain("software", report.Kinds);
        Assert.Equal(Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(BareTiff(6))), StripOkay(file));
    }

    [Fact]
    public void EXIF_directories_that_point_at_themselves_end()
    {
        var t = new TiffWriter(false);
        // the EXIF and GPS directories are the first directory again, and so is the "next" one
        byte[] loop = [.. Ascii("MM"), 0, 42, 0, 0, 0, 8, 0, 3,
            .. t.U16(0x8769), .. t.U16(4), .. t.U32(1), .. t.U32(8),
            .. t.U16(0x8825), .. t.U16(4), .. t.U32(1), .. t.U32(8),
            .. t.U16(0x0112), .. t.U16(3), .. t.U32(1), 0, 3, 0, 0,
            .. t.U32(8)];
        var file = Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment(loop));
        var watch = Stopwatch.StartNew();
        Assert.Equal(3, Scan(file).Orientation);
        Assert.Equal(9, int.Parse(Scan(file).One("exif").Value)); // each of the three directories read once
        StripOkay(file);
        Assert.True(watch.ElapsedMilliseconds < 2000);
        // a directory that claims 65535 entries in a block of 20 bytes
        Survives(Insert(BaseJpeg, AfterJfif(BaseJpeg), ExifSegment([.. Ascii("II"), 42, 0, 8, 0, 0, 0, 0xFF, 0xFF, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10])));
    }

    [Fact]
    public void Blocks_repeated_to_the_limit_are_counted_not_listed_and_never_hang()
    {
        var at = AfterJfif(BaseJpeg);
        var watch = Stopwatch.StartNew();
        // sixty thousand comments: 128 are listed, the rest counted, all removed
        var comments = Insert(BaseJpeg, at, [.. Enumerable.Repeat(Comment("again"), 60000)]);
        var report = Scan(comments);
        Assert.Equal(("yes", 128, 60000 - 128), (report.Support, report.Items.Count, report.More));
        Assert.Equal(BaseJpeg, StripOkay(comments));
        // a hundred thousand kept and dropped blocks in turn can't be joined into few pieces: the walk gives up at its limit
        var table = BaseJpeg[at..(at + 4 + (BaseJpeg[at + 2] << 8 | BaseJpeg[at + 3]) - 2)];
        Assert.Equal(0xDB, table[1]); // the quantization table the encoder wrote: a block that is kept
        var mixed = Insert(BaseJpeg, at, [.. Enumerable.Range(0, 100000).Select(i => i % 2 == 0 ? Comment("x") : table)]);
        Refused(mixed, "damaged");
        // the same in the other containers: chunks and blocks by the tens of thousands
        Survives(Insert(BasePng, ChunkAt(BasePng, "IDAT"), [.. Enumerable.Repeat(Chunk("tEXt", Ascii("k\0v")), 50000)]));
        Survives(Insert(BasePng, ChunkAt(BasePng, "IDAT"), [.. Enumerable.Range(0, 140000).Select(i => i % 2 == 0 ? Chunk("tEXt", Ascii("k\0v")) : Chunk("gAMA", Be32(45455)))]));
        Survives(Gif(2, 2, FourColors, [.. Enumerable.Range(0, 140000).Select(i => i % 2 == 0 ? new GifComment("x") : TwoFrames[0])]));
        Survives(Webp([Vp8x(0), .. Enumerable.Range(0, 140000).Select(i => i % 2 == 0 ? RiffChunk("XMP ", [1, 2]) : Vp8)]));
        // megabytes of nothing but marker bytes, and of zeros after a start that looks right
        Survives([0xFF, 0xD8, .. Enumerable.Repeat((byte)0xFF, 4 << 20)]);
        Survives([.. BaseJpeg[..at], .. new byte[4 << 20]]);
        Survives([.. Ascii("GIF89a"), .. Enumerable.Repeat((byte)0x21, 2 << 20)]);
        Assert.True(watch.ElapsedMilliseconds < 20000, "took " + watch.ElapsedMilliseconds + " ms");
    }
}
