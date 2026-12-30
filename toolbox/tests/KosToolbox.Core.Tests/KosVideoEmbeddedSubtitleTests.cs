using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The subtitle tracks inside a video (shell\video\Embedded.cpp): Matroska's and MP4's, built here byte by byte. The file comes
/// from anyone: cut short, lying sizes and damage give what could be read, never a crash.
/// </summary>
public sealed class KosVideoEmbeddedSubtitleTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoEmbeddedSubtitleTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    [DllImport("KosVideoCore.dll", CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleEmbedded(string path, char[] output, int outLength);
    [DllImport("KosVideoCore.dll", CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleBatches(string path, int stopAfter);
    [DllImport("KosVideoCore.dll", CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleOrder(string path, string tag, char[] output, int outLength);

    readonly string _file = Path.Combine(Path.GetTempPath(), "KosVideoEmbedded-" + Guid.NewGuid().ToString("N"));
    readonly char[] _buffer = new char[1 << 21];

    public void Dispose() => File.Delete(_file);

    string[] Read(byte[] file)
    {
        File.WriteAllBytes(_file, file);
        var n = KosVideoSubtitleEmbedded(_file, _buffer, _buffer.Length);
        Assert.True(n >= 0, "the answer didn't fit");
        return new string(_buffer, 0, n).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    static byte[] Be(ulong value, int bytes) => Enumerable.Range(0, bytes).Select(i => (byte)(value >> (8 * (bytes - 1 - i)))).ToArray();
    static byte[] U(string s) => Encoding.UTF8.GetBytes(s);

    // ---- Matroska ----

    /// <summary>An element: its ID, its size (four bytes long) and its content.</summary>
    static byte[] E(uint id, params byte[][] content)
    {
        var body = Join(content);
        return Join(Be(id, id > 0xFFFFFF ? 4 : id > 0xFFFF ? 3 : id > 0xFF ? 2 : 1), Be(0x10000000u | (uint)body.Length, 4), body);
    }
    static byte[] N(uint id, ulong value) => E(id, Be(value, 4));
    static byte[] Entry(uint number, string codec, params byte[][] more) =>
        E(0xAE, Join(N(0xD7, number), N(0x83, 0x11), E(0x86, U(codec))), Join(more));
    static byte[] BlockOf(byte track, short at, string text, byte flags = 0) => Join([(byte)(0x80 | track)], Be((ushort)at, 2), [flags], U(text));
    static byte[] Simple(byte track, short at, string text) => E(0xA3, BlockOf(track, at, text));
    static byte[] Group(byte track, short at, string text, ulong duration) => E(0xA0, E(0xA1, BlockOf(track, at, text)), N(0x9B, duration));
    static byte[] Cluster(ulong time, params byte[][] blocks) => E(0x1F43B675, N(0xE7, time), Join(blocks));
    static byte[] Mkv(byte[] tracks, params byte[][] clusters) =>
        Join(E(0x1A45DFA3, E(0x4282, U("matroska"))), E(0x18538067, E(0x1549A966, N(0x2AD7B1, 1_000_000)), E(0x1654AE6B, tracks), Join(clusters)));

    static readonly byte[] Tracks = Join(
        E(0xAE, N(0xD7, 1), N(0x83, 1), E(0x86, U("V_MPEG4/ISO/AVC"))),
        Entry(2, "S_TEXT/UTF8", E(0x22B59C, U("por")), E(0x536E, U("Completa"))),
        Entry(3, "S_TEXT/ASS", E(0x22B59C, U("eng")), N(0x88, 0)),
        Entry(4, "S_HDMV/PGS"),
        Entry(5, "S_TEXT/UTF8", E(0x6D80, [0])),
        Entry(6, "S_KATE"));

    [Fact]
    public void Matroska_tracks_and_their_lines() =>
        Assert.Equal(
            [
                "#2|por|Completa|1|0",
                "1000-3000|Olá do vídeo|7+5,|",
                "11000-16000|sem duração||",
                "#3|eng||0|0",
                "2000-2500|em¶duas; com, vírgulas||",
                "#4|eng||1|1",
                "#5|eng||1|3",
                "#6|eng||1|2",
            ],
            Read(Mkv(Tracks,
                Cluster(0,
                    Group(2, 1000, "Olá do <i>vídeo</i>", 2000),
                    Simple(1, 1000, "frame"),
                    Group(3, 2000, "1,0,Default,,0,0,0,,{\\an8\\i1}em\\Nduas;{note} com, vírgulas", 500),
                    Group(3, 3000, "2,0,Default,,0,0,0,,{\\p1}m 0 0 l 10 10{\\p0}", 500),
                    Group(4, 3000, "picture", 500)),
                Cluster(10_000, Simple(2, 1000, "sem duração")))));

    [Fact]
    public void A_recording_without_sizes_and_out_of_order_lines()
    {
        var cluster = Join(Be(0x1F43B675, 4), Be(0x01FFFFFFFFFFFFFF, 8), N(0xE7, 0));
        var file = Join(E(0x1A45DFA3), Be(0x18538067, 4), Be(0x01FFFFFFFFFFFFFF, 8), E(0x1654AE6B, Entry(2, "S_TEXT/UTF8")),
            cluster, Group(2, 5000, "depois", 100), cluster, Group(2, 1000, "antes", 100), Group(2, -10, "negativo", 5));
        Assert.Equal(["#2|eng||1|0", "1000-1100|antes||", "5000-5100|depois||"], Read(file));
    }

    [Fact]
    public void The_files_own_time_scale()
    {
        // ticks of a tenth of a millisecond
        var file = Join(E(0x1A45DFA3), E(0x18538067, E(0x1549A966, N(0x2AD7B1, 100_000)), E(0x1654AE6B, Entry(2, "S_TEXT/UTF8")), Cluster(20_000, Group(2, 500, "x", 1000))));
        Assert.Equal(["#2|eng||1|0", "2050-2150|x||"], Read(file));
    }

    [Fact]
    public void A_laced_or_huge_line_is_left_out()
    {
        var file = Mkv(Entry(2, "S_TEXT/UTF8"), Cluster(0, E(0xA3, BlockOf(2, 0, "laced", 0x06)), Simple(2, 100, new string('a', 70_000)), Simple(2, 200, "boa")));
        Assert.Equal(["#2|eng||1|0", "200-5200|boa||"], Read(file));
    }

    // ---- MP4 ----

    static byte[] Box(string type, params byte[][] content)
    {
        var body = Join(content);
        return Join(Be((ulong)body.Length + 8, 4), Encoding.ASCII.GetBytes(type), body);
    }
    static byte[] Full(params byte[][] content) => Join(Be(0, 4), Join(content));
    static byte[] W(uint value) => Be(value, 4);

    /// <summary>An MP4 with one subtitle track of the given codec: the samples in one chunk at the start of 'mdat', a second each.</summary>
    static byte[] Mp4(string codec, string language, params byte[][] samples) => Mp4(codec, language, samples, 0);

    /// <summary>`repeat` above zero: that many samples, each the first one's bytes again (a chunk each, at one offset).</summary>
    static byte[] Mp4(string codec, string language, byte[][] samples, int repeat)
    {
        var count = (uint)(repeat > 0 ? repeat : samples.Length);
        var sizes = repeat > 0 ? Enumerable.Repeat(samples[0], repeat) : samples;
        var ftyp = Box("ftyp", Encoding.ASCII.GetBytes("isom"), W(0));
        var mdat = Box("mdat", Join(samples));
        var lang = (ushort)(((language[0] - 0x60) << 10) | ((language[1] - 0x60) << 5) | (language[2] - 0x60));
        var stbl = Box("stbl",
            Box("stsd", Full(W(1), Box(codec, new byte[8], new byte[38]))),
            Box("stts", Full(W(1), W(count), W(1000))),
            Box("stsz", Full(W(0), W(count), Join(sizes.Select(s => W((uint)s.Length)).ToArray()))),
            Box("stsc", Full(W(1), W(1), W(repeat > 0 ? 1 : count), W(1))),
            Box("stco", Full(W(repeat > 0 ? count : 1), Join(Enumerable.Repeat(W((uint)ftyp.Length + 8), repeat > 0 ? repeat : 1).ToArray()))));
        var trak = Box("trak",
            Box("tkhd", Full(W(0), W(0), W(1), new byte[68])),
            Box("mdia",
                Box("mdhd", Full(W(0), W(0), W(1000), W(count * 1000), Be(lang, 2), Be(0, 2))),
                Box("hdlr", Full(W(0), Encoding.ASCII.GetBytes("sbtl"), new byte[13])),
                Box("minf", stbl)));
        return Join(ftyp, mdat, Box("moov", Box("mvhd", Full(W(0), W(0), W(1000), W(3000), new byte[80])), trak));
    }
    static byte[] Tx(string text, params byte[][] boxes) => Join(Be((ulong)U(text).Length, 2), U(text), Join(boxes));

    [Fact]
    public void Mp4_text_with_its_styles()
    {
        // bold on the first two characters, italic on a range past the end
        var styl = Box("styl", Be(2, 2), Be(0, 2), Be(2, 2), Be(1, 2), [1, 18], W(0), Be(3, 2), Be(99, 2), Be(1, 2), [2, 18], W(0));
        Assert.Equal(["#1|por||0|0", "0-1000|<b>não é tag|3+9,|0+2,", "2000-3000|fim||"],
            Read(Mp4("tx3g", "por", Tx("<b>não é tag", styl), Tx(""), Tx("fim\n"))));
    }

    [Fact]
    public void Mp4_another_format_is_listed_and_not_read() => Assert.Equal(["#1|eng||0|2"], Read(Mp4("wvtt", "eng", Tx("x"))));

    // ---- hostile ----

    [Fact]
    public void Many_braces_in_an_ass_line_do_not_take_forever()
    {
        var line = Simple(2, 0, "0,0,,,,,,," + string.Concat(Enumerable.Repeat("{}", 32_000)) + "fim");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(101, Read(Mkv(Entry(2, "S_TEXT/ASS"), Cluster(0, Enumerable.Repeat(line, 100).ToArray()))).Length);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), watch.Elapsed.ToString());
    }

    [Fact]
    public void The_cues_of_all_tracks_have_one_limit()
    {
        var tracks = Join(Enumerable.Range(2, 4).Select(n => Entry((uint)n, "S_TEXT/UTF8")).ToArray());
        var blocks = Join(Enumerable.Range(2, 4).Select(n => Simple((byte)n, 0, "x")).ToArray());
        var lines = Read(Mkv(tracks, Cluster(0, Enumerable.Repeat(blocks, 30_000).ToArray())));
        Assert.Equal(100_000, lines.Count(l => !l.StartsWith('#')));
    }

    [Fact]
    public void A_table_naming_the_same_bytes_over_and_over_is_cut_off()
    {
        // 2 000 samples that are one and the same 65 000 bytes: 64 MB of them are read
        var sample = Join(Tx("x"), new byte[65_000 - 3]);
        Assert.Equal(1 + 1033, Read(Mp4("tx3g", "por", [sample], repeat: 2000)).Length);
    }

    // ---- in batches (every read of this class also checks that the batches joined are the result: -2 otherwise) ----

    [Fact]
    public void Lines_come_in_many_batches_and_join_by_time()
    {
        // two tracks, the later times first in the file: each batch must be merged, not only appended
        var file = Mkv(Join(Entry(2, "S_TEXT/UTF8"), Entry(3, "S_TEXT/UTF8")),
            Cluster(10_000, Group(2, 0, "c", 100), Group(3, 0, "z", 100)), Cluster(5_000, Group(2, 0, "b", 100)), Cluster(0, Group(2, 0, "a", 100), Group(3, 0, "x", 100)));
        Assert.Equal(["#2|eng||1|0", "0-100|a||", "5000-5100|b||", "10000-10100|c||", "#3|eng||1|0", "0-100|x||", "10000-10100|z||"], Read(file));
        Assert.True(KosVideoSubtitleBatches(_file, 0) > 10);
        Read(Mp4("tx3g", "por", Tx("um"), Tx("dois"), Tx("três")));
        Assert.True(KosVideoSubtitleBatches(_file, 0) >= 3);
    }

    [Fact]
    public void A_stop_is_heard_in_a_file_that_is_only_containers()
    {
        // every element here sends the walk on from the middle of its loop
        var containers = Join(Enumerable.Repeat(E(0xA0), 1000).ToArray());
        File.WriteAllBytes(_file, Mkv(Entry(2, "S_TEXT/UTF8"), Cluster(0, containers)));
        Assert.Equal(1, KosVideoSubtitleBatches(_file, 1));
        Assert.True(KosVideoSubtitleBatches(_file, 0) > 1000);
    }

    [Fact]
    public void Out_of_memory_reaches_the_caller()
    {
        File.WriteAllBytes(_file, Mkv(Entry(2, "S_TEXT/UTF8"), Cluster(0, Simple(2, 0, "x"))));
        Assert.Equal(-3, KosVideoSubtitleBatches(_file, -1));
    }

    // ---- the order in the list ----

    [Theory]
    [InlineData("pt-BR", "4,3,2,5")] // Portuguese though neither first nor default, then the defaults
    [InlineData("en-US", "2,3,4,5")]
    [InlineData("ja-JP", "3,2,4,5")]
    public void Windows_language_first_then_the_default(string windows, string order)
    {
        File.WriteAllBytes(_file, Mkv(Join(
            Entry(2, "S_TEXT/UTF8", N(0x88, 0)),                                  // English (none written)
            Entry(3, "S_TEXT/UTF8", E(0x22B59C, U("fre"))),                       // French, default
            Entry(4, "S_TEXT/UTF8", E(0x22B59C, U("por")), N(0x88, 0)),
            Entry(5, "S_TEXT/UTF8", E(0x22B59C, U("ger")), N(0x88, 0)))));
        var n = KosVideoSubtitleOrder(_file, windows, _buffer, _buffer.Length);
        Assert.Equal(order, new string(_buffer, 0, n));
    }

    // ---- damage ----

    [Fact]
    public void Cut_short_and_damaged_files_never_crash()
    {
        var files = new[]
        {
            Mkv(Tracks, Cluster(0, Group(2, 0, "um", 100), Simple(3, 0, "0,0,a,,0,0,0,,dois"))),
            Mp4("tx3g", "por", Tx("um", Box("styl", Be(9999, 2))), Tx("dois")),
        };
        var random = new Random(7);
        foreach (var file in files)
        {
            for (var length = 0; length < file.Length; length += 3) Read(file[..length]);
            for (var round = 0; round < 1500; round++)
            {
                var broken = (byte[])file.Clone();
                for (var i = random.Next(1, 6); i > 0; i--) broken[random.Next(broken.Length)] = (byte)random.Next(256);
                Read(broken);
            }
        }
    }
}
