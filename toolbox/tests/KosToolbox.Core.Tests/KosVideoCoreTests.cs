using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video's own logic (shell\video\VideoCore.cpp: an MP4's boxes, the plan of a cut, the list of what the metadata cleaner removes),
/// through shell\bin\KosVideoCore.dll, which shell\build.cmd builds from the same source as KosVideo.exe (CI runs it before the tests).
/// A missing DLL fails: it is never skipped. Every file is built here, byte by byte: no video from anyone else is in the repository.
/// The hostile files (cut short, sizes and counts that lie, boxes inside boxes, offsets outside the file) must come back as an error,
/// never as a crash: a crash in the DLL ends the whole test run.
/// </summary>
public sealed class KosVideoCoreTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll); // the DllImports below find it by name once it's loaded
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoInspect(string path, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoPlanKeep(string path, long from, long to, int exact, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoPlanRemove(string path, long from, long to, int exact, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoClean(string from, string to, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoIsClean(string before, string path);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoCleanInPlace(string path);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoIsFilePath(string path);

    readonly string _file = Path.Combine(Path.GetTempPath(), "KosVideoCoreTests-" + Guid.NewGuid().ToString("N") + ".mp4");
    readonly char[] _buffer = new char[1 << 21];

    /// <summary>Where the cleaner writes its copy.</summary>
    string Copy => _file + ".clean.mp4";

    public void Dispose()
    {
        File.Delete(_file);
        File.Delete(Copy);
    }

    /// <summary>The cleaner on a file: its answer, and the copy it wrote (null when it left none).</summary>
    (string Answer, byte[]? Written) Clean(byte[] file)
    {
        File.WriteAllBytes(_file, file);
        File.Delete(Copy);
        var answer = Text(KosVideoClean(_file, Copy, _buffer, _buffer.Length));
        return (answer, File.Exists(Copy) ? File.ReadAllBytes(Copy) : null);
    }

    string Text(int n)
    {
        Assert.True(n >= 0, "the answer didn't fit");
        return new string(_buffer, 0, n);
    }
    string Inspect(byte[] file)
    {
        File.WriteAllBytes(_file, file);
        return Text(KosVideoInspect(_file, _buffer, _buffer.Length));
    }
    string Keep(byte[] file, double from, double to, bool exact)
    {
        File.WriteAllBytes(_file, file);
        return Text(KosVideoPlanKeep(_file, Hns(from), Hns(to), exact ? 1 : 0, _buffer, _buffer.Length));
    }
    string Remove(byte[] file, double from, double to, bool exact)
    {
        File.WriteAllBytes(_file, file);
        return Text(KosVideoPlanRemove(_file, Hns(from), Hns(to), exact ? 1 : 0, _buffer, _buffer.Length)).Replace('\n', ' ');
    }
    static long Hns(double seconds) => (long)Math.Round(seconds * 10_000_000);
    static string[] Lines(string dump, string prefix) => dump.Split('\n').Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

    // ---- Building a file ----

    /// <summary>Bytes, big-endian: a string is one byte per character (so "©nam" is A9 6E 61 6D), an int or uint is 4 bytes.</summary>
    static byte[] B(params object[] parts)
    {
        var s = new MemoryStream();
        foreach (var p in parts)
            switch (p)
            {
                case byte[] a: s.Write(a); break;
                case string t: s.Write(Encoding.Latin1.GetBytes(t)); break;
                case byte b: s.WriteByte(b); break;
                case ushort u: s.Write([(byte)(u >> 8), (byte)u]); break;
                case uint u: s.Write([(byte)(u >> 24), (byte)(u >> 16), (byte)(u >> 8), (byte)u]); break;
                case int i: s.Write([(byte)(i >> 24), (byte)(i >> 16), (byte)(i >> 8), (byte)i]); break;
                case ulong u: s.Write(B((uint)(u >> 32), (uint)u)); break;
                default: throw new ArgumentException(p.GetType().Name);
            }
        return s.ToArray();
    }
    static byte[] Box(string type, params object[] parts)
    {
        var body = B(parts);
        return B((uint)(8 + body.Length), type, body);
    }
    /// <summary>The same box with a 64-bit size.</summary>
    static byte[] Box64(string type, params object[] parts)
    {
        var body = B(parts);
        return B(1u, type, (ulong)(16 + body.Length), body);
    }
    static byte[] Zeros(int n) => new byte[n];
    static byte[] Fill(int n, byte value) => Enumerable.Repeat(value, n).ToArray();

    /// <summary>2024-05-06 07:08:09 UTC in the MP4 epoch (seconds since 1904).</summary>
    const uint Created = 3_797_824_089;

    sealed class Spec
    {
        public uint Id;
        public string Handler = "vide", Codec = "avc1", Name = "";
        public uint Timescale = 600, Duration = 20;
        public int Samples = 90, Bytes = 64;
        /// <summary>Per sample: when it is shown, relative to when it is decoded (ticks).</summary>
        public int[]? Offsets;
        /// <summary>Key frames, counted from 1; null = every sample.</summary>
        public uint[]? Keys;
        public byte Value = 0x11;
        /// <summary>The first sample's bytes (the rest are Value).</summary>
        public byte[]? First;
        /// <summary>More boxes inside the track.</summary>
        public byte[] Extra = [];
        /// <summary>A table replaced by these bytes (the whole box), or left out when empty.</summary>
        public Dictionary<string, byte[]> Tables = [];
        /// <summary>Where the track says its data is, when that is a lie.</summary>
        public long? Offset;
        public byte[] Data() { var d = Fill(Samples * Bytes, Value); First?.CopyTo(d, 0); return d; }
    }

    static byte[] Description(Spec t) => t.Handler switch
    {
        // Vendor "FFMP", 1280x720, a Pascal-string encoder name, then avcC saying NAL lengths are 4 bytes.
        "vide" => Box(t.Codec, Zeros(6), (ushort)1, (ushort)0, (ushort)0, "FFMP", Zeros(8), (ushort)1280, (ushort)720, 0x00480000u, 0x00480000u, 0u, (ushort)1,
            (byte)13, "Secret Encode", Zeros(18), (ushort)24, (ushort)0xFFFF, Box("avcC", (byte)1, (byte)100, (byte)0, (byte)31, (byte)0xFF, (byte)0xE0, (byte)0)),
        "soun" => Box(t.Codec, Zeros(6), (ushort)1, (ushort)0, (ushort)0, 0u, (ushort)2, (ushort)16, 0u, 48000u << 16),
        _ => Box(t.Codec, Zeros(6), (ushort)1),
    };

    static byte[] Track(Spec t, long offset)
    {
        byte[] Table(string type, Func<byte[]> make) => t.Tables.TryGetValue(type, out var lie) ? lie : make();
        var stbl = Box("stbl",
            Table("stsd", () => Box("stsd", 0u, 1u, Description(t))),
            Table("stts", () => Box("stts", 0u, 1u, (uint)t.Samples, t.Duration)),
            Table("ctts", () => t.Offsets is null ? [] : Box("ctts", 0u, (uint)t.Offsets.Length, B(t.Offsets.SelectMany(o => new object[] { 1u, o }).ToArray()))),
            Table("stss", () => t.Keys is null ? [] : Box("stss", 0u, (uint)t.Keys.Length, B(t.Keys.Cast<object>().ToArray()))),
            Table("stsc", () => Box("stsc", 0u, 1u, 1u, (uint)t.Samples, 1u)),
            Table("stsz", () => Box("stsz", 0u, (uint)t.Bytes, (uint)t.Samples)),
            Table("stco", () => Box("stco", 0u, 1u, (uint)(t.Offset ?? offset))));
        return Box("trak",
            Box("tkhd", 0u, Created, Created, t.Id, 0u, (uint)t.Samples * t.Duration, Zeros(60)),
            t.Extra,
            Box("mdia",
                Box("mdhd", 0u, Created, Created, t.Timescale, (uint)t.Samples * t.Duration, 0u),
                Box("hdlr", 0u, 0u, t.Handler, Zeros(12), t.Name, (byte)0),
                Box("minf", stbl)));
    }

    /// <summary>ftyp, the media data (each track's samples one after the other), the movie. movieFirst: the movie before the data.</summary>
    static byte[] Movie(IReadOnlyList<Spec> tracks, byte[]? inMovie = null, byte[]? top = null, bool movieFirst = false)
    {
        var ftyp = Box("ftyp", "isom", 0u, "isommp41");
        var data = Box("mdat", tracks.Select(t => (object)t.Data()).ToArray());
        byte[] Moov(long first)
        {
            var parts = new List<object> { Box("mvhd", 0u, Created, Created, 600u, 1800u, Zeros(80)) };
            foreach (var t in tracks) { parts.Add(Track(t, first)); first += t.Samples * t.Bytes; }
            if (inMovie is not null) parts.Add(inMovie);
            return Box("moov", parts.ToArray());
        }
        top ??= [];
        if (!movieFirst) return B(ftyp, data, Moov(ftyp.Length + 8), top);
        // The movie's size doesn't depend on the offsets in it: build it once to measure, once for real.
        var size = Moov(0).Length;
        return B(ftyp, Moov(ftyp.Length + size + 8), data, top);
    }

    /// <summary>3 seconds at 30 frames a second, a key frame each second.</summary>
    static Spec Video() => new() { Id = 1, Keys = [1, 31, 61] };
    static Spec Audio() => new() { Id = 2, Handler = "soun", Codec = "mp4a", Timescale = 48000, Duration = 1024, Samples = 141, Bytes = 8, Value = 0x22 };
    static byte[] Plain() => Movie([Video(), Audio()]);

    // ---- Reading ----

    [Fact]
    public void TheTracksTheDurationAndTheKeyFramesAreRead()
    {
        var dump = Inspect(Plain());
        Assert.StartsWith("ok\nbrand=isom\nduration=30000000\ncut=none\nvideo=0\n", dump);
        Assert.Equal(["track=1;video;avc1;timescale=600;duration=1800;samples=90;keys=3;reordered=0;chunks=1;size=1280x720",
            "track=2;audio;mp4a;timescale=48000;duration=144384;samples=141;keys=141;reordered=0;chunks=1;sound=48000x2"], Lines(dump, "track="));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMovieIsReadBeforeOrAfterTheData(bool movieFirst)
    {
        var dump = Inspect(Movie([Video(), Audio()], movieFirst: movieFirst));
        Assert.Equal(2, Lines(dump, "track=").Length);
    }

    [Fact]
    public void A64BitBoxSizeIsRead()
    {
        // The media data with a 64-bit size, as files over 4 GB have: the offsets move by the 8 bytes more of its header.
        var ftyp = Box("ftyp", "isom", 0u, "isommp41");
        var v = Video();
        var file = B(ftyp, Box64("mdat", v.Data()), Box("moov", Box("mvhd", 0u, 0u, 0u, 600u, 1800u, Zeros(80)), Track(v, ftyp.Length + 16)));
        Assert.Single(Lines(Inspect(file), "track="));
    }

    [Fact]
    public void FramesStoredOutOfOrderAreSeen()
    {
        Assert.Contains(";reordered=1;", Inspect(Movie([Reordered()])));
    }

    [Fact]
    public void WhatCantBeCutSaysWhy()
    {
        Assert.Contains("\ncut=no-video\n", Inspect(Movie([Audio()])));
        var second = Video();
        second.Id = 3;
        Assert.Contains("\ncut=many-videos\n", Inspect(Movie([Video(), second])));
        var flac = Audio();
        flac.Codec = "fLaC";
        Assert.Contains("\ncut=sound-format\n", Inspect(Movie([Video(), flac])));
        Assert.Equal("error=fragmented", Inspect(Movie([Video()], inMovie: Box("mvex", Zeros(8)))));
        Assert.Equal("error=fragmented", Inspect(Movie([Video()], top: Box("moof", Zeros(8)))));
        var encrypted = Video();
        encrypted.Codec = "encv";
        Assert.Equal("error=unsupported", Inspect(Movie([encrypted])));
    }

    // ---- The metadata ----

    const string Gps = "+48.8577+002.2950/";

    /// <summary>A file with every kind of mark: tags, GPS, dates, names, the encoder's name, a cover, XMP, chapters, a GPS data track,
    /// bytes in unused space, a writer's mark at the top, and text inside the first frame.</summary>
    static byte[] Marked()
    {
        var video = Video();
        video.Name = "Secret Handler";
        video.Extra = B(Box("tref", Box("chap", 4u)), Box("udta", Box("©nam", (ushort)12, (ushort)0, "Secret Track")));
        // The first frame: a 4-byte length, then an SEI NAL (type 6) with "user data unregistered" (5): 16 bytes of id and text.
        var mark = B(Zeros(16), "Secret SEI text");
        video.First = B((uint)(3 + mark.Length + 1), (byte)6, (byte)5, (byte)mark.Length, mark, (byte)0x80);
        var subtitle = new Spec { Id = 3, Handler = "sbtl", Codec = "tx3g", Timescale = 1000, Duration = 1000, Samples = 3, Bytes = 16, Value = 0x33 };
        var chapters = new Spec { Id = 4, Handler = "text", Codec = "text", Timescale = 1000, Duration = 1500, Samples = 2, Bytes = 16, Value = 0x44, First = Encoding.ASCII.GetBytes("Secret Chapter 1") };
        var gps = new Spec { Id = 5, Handler = "meta", Codec = "mebx", Timescale = 1000, Duration = 1000, Samples = 3, Bytes = 32, Value = 0x55, First = Encoding.ASCII.GetBytes("GPS " + Gps) };
        var list = Box("ilst",
            Box("©nam", Box("data", 1u, 0u, "Secret Title")),
            Box("©ART", Box("data", 1u, 0u, "Secret Author")),
            Box("©cmt", Box("data", 1u, 0u, "Secret Comment")),
            Box("©too", Box("data", 1u, 0u, "Secret Program")),
            Box("©day", Box("data", 1u, 0u, "2024-05-06")),
            Box("covr", Box("data", 13u, 0u, Fill(40, 0xC0))));
        var userData = Box("udta",
            Box("meta", 0u, Box("hdlr", 0u, 0u, "mdir", "appl", Zeros(9)), list),
            Box("©xyz", (ushort)Gps.Length, (ushort)0, Gps),
            Box("©mak", (ushort)11, (ushort)0, "Secret Make"),
            Box("©mod", (ushort)12, (ushort)0, "Secret Model"),
            Box("chpl", 0u, 0u, (byte)1, 0ul, (byte)14, "Secret Chapter"),
            Box("XMP_", "<x:xmpmeta>Secret XMP</x:xmpmeta>"));
        var top = B(
            Box("uuid", new byte[] { 0xBE, 0x7A, 0xCF, 0xCB, 0x97, 0xA9, 0x42, 0xE8, 0x9C, 0x71, 0x99, 0x94, 0x91, 0xE3, 0xAF, 0xAC }, "<x:xmpmeta>Secret Top XMP</x:xmpmeta>"),
            Box("uuid", Fill(16, 0x5C), 11u, "Secret Mark"),
            Box("free", "Secret Leftover"),
            Box("free", Zeros(12)));
        return Movie([video, Audio(), subtitle, chapters, gps], inMovie: userData, top: top);
    }

    [Fact]
    public void EveryKindOfMetadataIsFound()
    {
        var found = Lines(Inspect(Marked()), "finding=");
        Assert.Equal([
            "finding=title|©nam|Secret Track|1",
            "finding=title|©nam|Secret Title|1",
            "finding=author|©ART|Secret Author|1",
            "finding=comment|©cmt|Secret Comment|1",
            "finding=location|©xyz|" + Gps + "|1",
            "finding=make|©mak|Secret Make|1",
            "finding=model|©mod|Secret Model|1",
            "finding=software|uuid|Secret Mark|1",
            "finding=software|©too|Secret Program|1",
            "finding=date|©day|2024-05-06|1",
            "finding=cover|covr||1",
            "finding=chapters|chpl||1",
            "finding=chapters|text text||1",
            "finding=xmp|uuid||1",
            "finding=xmp|XMP_||1",
            "finding=dates|mvhd|2024-05-06|1",
            "finding=names|hdlr|Secret Handler|1",
            "finding=encoder|stsd|FFMP, Secret Encode|1",
            "finding=data-track|meta mebx||1",
            "finding=leftover|free||1",
            // Inside the compressed video: found, and never offered as removable.
            "finding=in-video|SEI|Secret SEI text|0",
        ], found);
    }

    [Fact]
    public void QuickTimeKeysAreNamed()
    {
        // QuickTime's own metadata: a table of key names, then items numbered by key.
        string[] names = ["com.apple.quicktime.location.ISO6709", "com.apple.quicktime.make", "com.apple.quicktime.model", "com.apple.quicktime.software", "com.apple.quicktime.creationdate"];
        var keys = Box("keys", 0u, (uint)names.Length, B(names.Select(k => (object)B((uint)(8 + k.Length), "mdta", k)).ToArray()));
        var items = Box("ilst", B(names.Select((k, i) => (object)B((uint)(8 + 16 + 3), (uint)(i + 1), Box("data", 1u, 0u, "v" + (i + 1) + "!"))).ToArray()));
        var found = Lines(Inspect(Movie([Video()], inMovie: Box("meta", Box("hdlr", 0u, 0u, "mdta", Zeros(13)), keys, items))), "finding=");
        Assert.Equal([
            "finding=location|com.apple.quicktime.location.ISO6709|v1!|1",
            "finding=make|com.apple.quicktime.make|v2!|1",
            "finding=model|com.apple.quicktime.model|v3!|1",
            "finding=software|com.apple.quicktime.software|v4!|1",
            "finding=date|com.apple.quicktime.creationdate|v5!|1",
        ], found.Take(5));
    }

    /// <summary>What the cleaner does with the list: zero a range, or turn a box into unused space ('free' and zeros).</summary>
    static byte[] Apply(byte[] file, string dump)
    {
        var copy = (byte[])file.Clone();
        foreach (var line in Lines(dump, "patch="))
        {
            var p = line[6..].Split(',').Select(long.Parse).ToArray();
            Assert.True(p[0] >= 0 && p[1] > 0 && p[0] + p[1] <= file.Length, "a patch outside the file: " + line);
            if (p[2] != 0) Encoding.ASCII.GetBytes("free").CopyTo(copy, p[0] + 4);
            Array.Clear(copy, (int)(p[0] + p[2]), (int)(p[1] - p[2]));
        }
        return copy;
    }

    [Fact]
    public void TheListLeavesNothingBehindAndTheTracksAsTheyWere()
    {
        var file = Marked();
        var before = Inspect(file);
        Assert.NotEmpty(Lines(before, "patch="));
        var cleaned = Apply(file, before);
        Assert.Equal(file.Length, cleaned.Length);

        // Read again: nothing left to do, and only what is inside the video itself is still found.
        var after = Inspect(cleaned);
        Assert.Empty(Lines(after, "patch="));
        Assert.Equal(["finding=in-video|SEI|Secret SEI text|0"], Lines(after, "finding="));
        // Video, sound and the subtitle stay, described as before; the chapters and the GPS track are gone.
        Assert.Equal(Lines(before, "track=").Take(3), Lines(after, "track="));
        // Their bytes too: the samples of the three kept tracks, where they were.
        var data = 24 + 8;
        Assert.Equal(file[data..(data + 90 * 64 + 141 * 8 + 3 * 16)], cleaned[data..(data + 90 * 64 + 141 * 8 + 3 * 16)]);
        // The removed tracks' own bytes are zeros (a track taken out of the index with its GPS still in the file isn't removed).
        Assert.All(cleaned[(data + 90 * 64 + 141 * 8 + 3 * 16)..(data + 90 * 64 + 141 * 8 + 3 * 16 + 2 * 16 + 3 * 32)], b => Assert.Equal(0, b));
        // No text of any mark anywhere in the file, but the one inside the video.
        var text = Encoding.Latin1.GetString(cleaned);
        Assert.Equal(text.IndexOf("Secret", StringComparison.Ordinal), text.LastIndexOf("Secret", StringComparison.Ordinal));
        Assert.Contains("Secret SEI text", text);
        Assert.DoesNotContain(Gps, text);
        Assert.DoesNotContain("FFMP", text);
        // The dates: none of the 8 places the creation time was written in.
        Assert.Equal(-1, cleaned.AsSpan().IndexOf(B(Created)));
    }

    [Fact]
    public void ACleanFileHasNothingToRemove()
    {
        var v = Video();
        var file = Movie([v]);
        var dump = Inspect(Apply(file, Inspect(file)));
        Assert.Empty(Lines(dump, "patch="));
        Assert.Empty(Lines(dump, "finding="));
    }

    [Fact]
    public void ADataTrackSharingBytesWithTheVideoIsLeftAndSaidSo()
    {
        // A "GPS" track whose data is said to be where the video's is: zeroing it would destroy the video.
        var video = Video();
        var gps = new Spec { Id = 5, Handler = "meta", Codec = "mebx", Timescale = 1000, Duration = 1000, Samples = 3, Bytes = 32, Offset = 24 + 8 + 100 };
        var file = Movie([video, gps]);
        var dump = Inspect(file);
        Assert.Contains("finding=data-track|meta mebx||0", dump);
        var cleaned = Apply(file, dump);
        Assert.Equal(file[32..(32 + 90 * 64)], cleaned[32..(32 + 90 * 64)]);
        // Read again it is still there: the cleaner must report it, never call the file clean.
        Assert.Contains("finding=data-track|meta mebx||0", Inspect(cleaned));

        // The same when its data is said to be inside the movie box (not media data at all).
        gps.Offset = 24 + 8 + 90 * 64 + 3 * 32 + 40;
        file = Movie([video, gps]);
        dump = Inspect(file);
        Assert.Contains("finding=data-track|meta mebx||0", dump);
        Assert.Equal(Lines(dump, "track="), Lines(Inspect(Apply(file, dump)), "track="));
    }

    [Fact]
    public void AnUnknownBoxInTheMovieIsReportedAndLeft()
    {
        var file = Movie([Video()], inMovie: Box("zzzz", "what is this"));
        var dump = Inspect(file);
        Assert.Contains("finding=other|zzzz||0", dump);
        Assert.Contains("finding=other|zzzz||0", Inspect(Apply(file, dump)));
    }

    // ---- Planning a cut ----

    [Fact]
    public void TheFastCutStartsAtTheNearestKeyFrameAndTheExactOneAtTheFrame()
    {
        var file = Plain();
        // Asked 1.4 s to 2.6 s. Fast: from the key frame at 1 s. Exact: from 1.4 s, decoding from the key frame at 1 s.
        Assert.Equal("ok;start=10000000;end=26000000;frames=48;first=30;until=78;decode=0", Keep(file, 1.4, 2.6, false));
        Assert.Equal("ok;start=14000000;end=26000000;frames=36;first=0;until=0;decode=10000000", Keep(file, 1.4, 2.6, true));
        // Nearer to the next key frame: that one. Halfway: the earlier one.
        Assert.StartsWith("ok;start=20000000;", Keep(file, 1.6, 2.6, false));
        Assert.StartsWith("ok;start=10000000;", Keep(file, 1.5, 2.6, false));
        // To the end and past it.
        Assert.Equal("ok;start=20000000;end=30000000;frames=30;first=60;until=90;decode=0", Keep(file, 2.1, 99, false));
        // Marks that fall between frames: the nearest frame.
        Assert.Equal("ok;start=14000000;end=26000000;frames=36;first=0;until=0;decode=10000000", Keep(file, 1.41, 2.59, true));
    }

    [Fact]
    public void ACutThatCantBeMadeSaysWhy()
    {
        var file = Plain();
        // Both marks between two key frames: the fast cut can't; the exact one can.
        Assert.StartsWith("error=too-short;", Keep(file, 1.6, 1.9, false));
        Assert.Equal("ok;start=16000000;end=19000000;frames=9;first=0;until=0;decode=10000000", Keep(file, 1.6, 1.9, true));
        Assert.StartsWith("error=empty;", Keep(file, 2, 2, false));
        Assert.StartsWith("error=empty;", Keep(file, 2, 1, true));
        Assert.Equal("error=no-video", Keep(Movie([Audio()]), 0, 1, false));
        var none = Video();
        none.Samples = 0;
        none.Keys = null;
        Assert.StartsWith("error=empty;", Keep(Movie([none]), 0, 1, false));
    }

    /// <summary>34 frames with B-frames, key frames at the frames shown 1st, 13th and 25th. Stored: I0 P3 B1 B2 P6 B4 B5 P9 B7 B8, then
    /// I12 B10 B11 P15 ... (the two B-frames stored after each later key frame are shown before it and need the frames before it).</summary>
    static Spec Reordered()
    {
        int[] shown = [0, 3, 1, 2, 6, 4, 5, 9, 7, 8, 12, 10, 11, 15, 13, 14, 18, 16, 17, 21, 19, 20, 24, 22, 23, 27, 25, 26, 30, 28, 29, 33, 31, 32];
        return new Spec { Id = 1, Samples = shown.Length, Keys = [1, 11, 23], Offsets = shown.Select((s, i) => (s + 1 - i) * 20).ToArray() };
    }

    [Fact]
    public void WithBFramesTheFastCutKeepsOnlyFramesThatDecode()
    {
        var file = Movie([Reordered()]);
        // From the key frame shown 13th (stored 11th): the two B-frames stored right after it belong before it and are dropped.
        Assert.Equal("ok;start=4333333;end=11666666;frames=22;first=10;until=34;decode=0", Keep(file, 0.40, 99, false));
        // The end never falls between a B-frame and the later frame it needs: asked 0.2 s, it ends after the 4th frame (I0 P3 B1 B2).
        Assert.Equal("ok;start=333333;end=1666666;frames=4;first=0;until=4;decode=0", Keep(file, 0, 0.2, false));
        // Exact: any frame, decoding from the key frame before it.
        Assert.Equal("ok;start=2000000;end=5000000;frames=9;first=0;until=0;decode=333333", Keep(file, 0.2, 0.5, true));
    }

    [Fact]
    public void RemovingAPartJoinsWhatIsLeft()
    {
        var file = Plain();
        // Fast: the part before ends at the frame nearest to the first mark, the part after starts at the key frame nearest to the second.
        Assert.Equal("ok duration=22000000 before:start=0;end=12000000;frames=36;first=0;until=36;decode=0 after:start=20000000;end=30000000;frames=30;first=60;until=90;decode=0", Remove(file, 1.2, 2.1, false));
        // Exact: frame to frame.
        Assert.Equal("ok duration=21000000 before:start=0;end=12000000;frames=36;first=0;until=36;decode=0 after:start=21000000;end=30000000;frames=27;first=63;until=90;decode=20000000", Remove(file, 1.2, 2.1, true));
        // From the start: nothing before. To the end: nothing after.
        Assert.Equal("ok duration=20000000 before:start=0;end=0;frames=0;first=0;until=0;decode=0 after:start=10000000;end=30000000;frames=60;first=30;until=90;decode=0", Remove(file, 0, 1.1, false));
        Assert.Equal("ok duration=22000000 before:start=0;end=22000000;frames=66;first=0;until=66;decode=0 after:start=30000000;end=30000000;frames=0;first=90;until=90;decode=0", Remove(file, 2.2, 3, false));
        // Everything, and nothing.
        Assert.StartsWith("error=empty ", Remove(file, 0, 3, false));
        Assert.StartsWith("error=empty ", Remove(file, 0, 3, true));
        Assert.StartsWith("error=too-short ", Remove(file, 1.01, 1.02, false));
        Assert.StartsWith("error=too-short ", Remove(file, 1.001, 1.002, true));
        // One frame is enough for the exact one.
        Assert.StartsWith("ok duration=29666667 ", Remove(file, 1.01, 1.02, true));
        Assert.StartsWith("error=empty ", Remove(file, 2, 1, false));
    }

    [Fact]
    public void RemovingAPartWithBFramesKeepsOnlyFramesThatDecode()
    {
        // Before: I0 P3 B1 B2 (ends at 0.1667 s). After: from the key frame shown 13th, without the two B-frames that need what is gone.
        Assert.Equal("ok duration=8666666 before:start=333333;end=1666666;frames=4;first=0;until=4;decode=0 after:start=4333333;end=11666666;frames=22;first=10;until=34;decode=0",
            Remove(Movie([Reordered()]), 0.2, 0.42, false));
    }

    // ---- Hostile files ----

    static void AssertErrorOrSane(string dump, int length)
    {
        if (dump.StartsWith("error=", StringComparison.Ordinal)) return;
        Assert.StartsWith("ok\n", dump);
        foreach (var line in Lines(dump, "patch="))
        {
            var p = line[6..].Split(',').Select(long.Parse).ToArray();
            Assert.True(p[0] >= 0 && p[1] > 0 && p[0] + p[1] <= length && (p[2] == 0 || p[2] == 8 || p[2] == 16) && p[2] <= p[1], "a patch outside the file: " + line);
        }
    }

    [Fact]
    public void AFileCutShortAnywhereIsAnErrorNeverACrash()
    {
        foreach (var movieFirst in new[] { false, true })
        {
            var file = movieFirst ? Movie([Video(), Audio()], inMovie: Box("udta", Box("©nam", (ushort)1, (ushort)0, "x")), movieFirst: true) : Marked();
            // Where the file's top-level boxes end: cut exactly there, after the movie and the data, what is left is a whole file
            // (the boxes after them aren't needed). Anywhere else it must be an error.
            var ends = new List<int>();
            for (var at = 0; at < file.Length;) { at += (file[at] << 24) | (file[at + 1] << 16) | (file[at + 2] << 8) | file[at + 3]; ends.Add(at); }
            var whole = ends[2];
            for (var length = 0; length < file.Length; length += length < 2000 || file.Length - length < 2000 ? 1 : 97)
            {
                var dump = Inspect(file[..length]);
                Assert.True(dump.StartsWith("error=", StringComparison.Ordinal) == !(length >= whole && ends.Contains(length)), $"{length} of {file.Length} bytes (movie first: {movieFirst}): {Lines(dump, "")[0]}");
            }
        }
        Assert.Equal("error=no-movie", Inspect([]));
        // The media data cut short (a download that stopped): the box says more than the file has.
        var download = Movie([Video()], movieFirst: true);
        Assert.Equal("error=truncated", Inspect(download[..^10]));
    }

    [Fact]
    public void BoxSizesThatLieAreErrors()
    {
        var ftyp = Box("ftyp", "isom", 0u, "isommp41");
        var movie = Box("moov", Box("mvhd", 0u, 0u, 0u, 600u, 1800u, Zeros(80)));
        // Not a movie file at all.
        Assert.Equal("error=not-mp4", Inspect(Encoding.ASCII.GetBytes("RIFF....AVI LIST and more bytes here")));
        Assert.Equal("error=not-mp4", Inspect(Fill(64, 0xFF)));
        Assert.Equal("error=no-movie", Inspect(ftyp));
        // A top-level box smaller than its own header, and bigger than the file.
        Assert.Equal("error=bad-box", Inspect(B(ftyp, 4u, "moov")));
        Assert.Equal("error=truncated", Inspect(B(ftyp, 0x7FFFFFFFu, "moov", Zeros(64))));
        // The 64-bit size: all ones, smaller than its header, and not all there.
        Assert.Equal("error=truncated", Inspect(B(ftyp, 1u, "mdat", ulong.MaxValue, Zeros(64))));
        Assert.Equal("error=truncated", Inspect(B(ftyp, 1u, "moov", 0x8000000000000000ul, Zeros(64))));
        Assert.Equal("error=bad-box", Inspect(B(ftyp, 1u, "mdat", 15ul, Zeros(64))));
        Assert.Equal("error=truncated", Inspect(B(ftyp, 1u, "mdat", 0u)));
        // Bytes after the last box that aren't a box.
        Assert.Equal("error=bad-box", Inspect(B(ftyp, movie, Zeros(5))));
        // Two movies.
        Assert.Equal("error=bad-box", Inspect(B(ftyp, movie, movie)));
        // Inside the movie: a child bigger than its parent, smaller than a header, of size zero, with a 64-bit size that lies, and leftover bytes.
        foreach (var child in new[] { B(100u, "trak", Zeros(8)), B(7u, "trak"), B(0u, "trak"), B(1u, "trak", ulong.MaxValue), B(1u, "trak", 8ul), B(1u, "trak"), Zeros(3) })
            Assert.Equal("error=bad-box", Inspect(B(ftyp, Box("moov", Box("mvhd", 0u, 0u, 0u, 600u, 1800u, Zeros(80)), child))));
        // A movie header too short for what it says it is (version 1 needs more bytes), or of a version that doesn't exist.
        Assert.Equal("error=bad-box", Inspect(B(ftyp, Box("moov", Box("mvhd", 0x01000000u, 0u, 0u, 600u)))));
        Assert.Equal("error=bad-box", Inspect(B(ftyp, Box("moov", Box("mvhd", 0x07000000u, Zeros(120))))));
        Assert.Equal("error=bad-box", Inspect(B(ftyp, Box("moov"))));
        // A track without a header or without media.
        Assert.Equal("error=bad-box", Inspect(B(ftyp, Box("moov", Box("mvhd", 0u, 0u, 0u, 600u, 1800u, Zeros(80)), Box("trak", Box("tkhd", 0u, 0u, 0u, 1u))))));
    }

    public static TheoryData<string, string, byte[]> LyingTables() => new()
    {
        // Counts far beyond the bytes of the table.
        { "bad-table", "stsz", Box("stsz", 0u, 0u, 0xFFFFFFFFu) },
        { "bad-table", "stsz", Box("stsz", 0u, 0u, 91u, Zeros(90 * 4)) },
        { "bad-table", "stsz", Box("stsz", 0u) },
        { "bad-table", "stts", Box("stts", 0u, 0xFFFFFFFFu, 90u, 20u) },
        { "bad-table", "stts", Box("stts", 0u, 0x20000000u, 90u, 20u) },
        { "bad-table", "stss", Box("stss", 0u, 0x40000001u, 1u) },
        { "bad-table", "stsc", Box("stsc", 0u, 0x15555556u, 1u, 90u, 1u) },
        { "bad-table", "stco", Box("stco", 0u, 0x40000001u, 32u) },
        { "bad-table", "ctts", Box("ctts", 0u, 0x20000001u, 90u, 0u) },
        // More samples than the limit, with one size for all (no table to be short): too big, before anything is allocated for them.
        { "too-big", "stsz", Box("stsz", 0u, 1u, 0xFFFFFFFFu) },
        { "too-big", "stsz", Box("stsz", 0u, 1u, 4_000_001u) },
        // Tables that contradict each other: the durations cover more samples than there are, or fewer.
        { "bad-table", "stts", Box("stts", 0u, 1u, 0xFFFFFFFFu, 20u) },
        { "bad-table", "stts", Box("stts", 0u, 2u, 90u, 20u, 0xFFFFFFFFu, 20u) },
        { "bad-table", "stts", Box("stts", 0u, 1u, 89u, 20u) },
        { "bad-table", "stts", Box("stts", 0u, 0u) },
        { "bad-table", "ctts", Box("ctts", 0u, 1u, 91u, 0u) },
        // Key frames that aren't samples.
        { "bad-table", "stss", Box("stss", 0u, 1u, 0u) },
        { "bad-table", "stss", Box("stss", 0u, 1u, 91u) },
        // Chunks: none for the samples, more chunks than samples, no samples in a chunk, more samples in the chunks than there are, fewer.
        { "bad-table", "stco", Box("stco", 0u, 0u) },
        { "bad-table", "stco", Box("stco", 0u, 91u, Zeros(91 * 4)) },
        { "bad-table", "stsc", Box("stsc", 0u, 1u, 1u, 0u, 1u) },
        { "bad-table", "stsc", Box("stsc", 0u, 1u, 1u, 91u, 1u) },
        { "bad-table", "stsc", Box("stsc", 0u, 1u, 1u, 89u, 1u) },
        { "bad-table", "stsc", Box("stsc", 0u, 0u) },
        { "bad-table", "stsc", Box("stsc", 0u, 1u, 2u, 90u, 1u) },
        // A table left out.
        { "bad-table", "stsz", [] },
        { "bad-table", "stts", [] },
        { "bad-table", "stsc", [] },
        { "bad-table", "stco", [] },
        { "bad-table", "stsd", [] },
        // Sample descriptions: a count beyond the bytes, an entry bigger than the table, one smaller than its own header.
        { "bad-table", "stsd", Box("stsd", 0u, 2u, Box("avc1", Zeros(8))) },
        { "bad-table", "stsd", Box("stsd", 0u, 1u, 200u, "avc1", Zeros(8)) },
        { "bad-table", "stsd", Box("stsd", 0u, 1u, 8u, "avc1", Zeros(8)) },
        // Offsets outside the file: past the end, a chunk that starts inside and ends outside, and 64-bit ones.
        { "out-of-file", "stco", Box("stco", 0u, 1u, 0x7FFFFFFFu) },
        { "out-of-file", "stco", Box("stco", 0u, 1u, 0xFFFFFFFFu) },
        { "out-of-file", "stco", Box("co64", 0u, 1u, ulong.MaxValue) },
        { "out-of-file", "stco", Box("co64", 0u, 1u, 0x8000000000000000ul) },
        { "out-of-file", "stsz", Box("stsz", 0u, 0x10000000u, 90u) },
        { "out-of-file", "stsz", Box("stz2", 0u, 16u, 90u, Fill(180, 0xFF)) },
    };

    [Theory]
    [MemberData(nameof(LyingTables))]
    public void TablesThatLieAreErrors(string expected, string table, byte[] lie)
    {
        var video = Video();
        video.Tables[table] = lie;
        Assert.Equal("error=" + expected, Inspect(Movie([video, Audio()])));
        // The same lie in the sound track (but the tables only video has: key frames, and when a frame is shown).
        if (table is "stss" or "ctts") return;
        var audio = Audio();
        audio.Tables[table] = lie;
        Assert.StartsWith("error=", Inspect(Movie([Video(), audio])));
    }

    [Fact]
    public void AChunkEndingPastTheFileIsOutOfFile()
    {
        // The last 10 bytes of the track's data are not in the file (the movie comes first, the data is cut).
        var file = Movie([Video()], movieFirst: true);
        var data = file.Length - 90 * 64;
        var video = Video();
        video.Offset = data + 10;
        Assert.Equal("error=out-of-file", Inspect(Movie([video], movieFirst: true)));
    }

    [Fact]
    public void CompactSampleSizesAreRead()
    {
        // 'stz2' with 4, 8 and 16 bits a sample: 90 samples of 4 bytes each (the data is 64 a sample: only its start is used).
        foreach (var (field, sizes) in new[] { (4u, Fill(45, 0x44)), (8u, Fill(90, 4)), (16u, B(Enumerable.Repeat((object)(ushort)4, 90).ToArray())) })
        {
            var video = Video();
            video.Tables["stsz"] = Box("stz2", 0u, field, 90u, sizes);
            Assert.Contains(";samples=90;", Inspect(Movie([video])));
        }
        var bad = Video();
        bad.Tables["stsz"] = Box("stz2", 0u, 5u, 90u, Zeros(90));
        Assert.Equal("error=bad-table", Inspect(Movie([bad])));
    }

    [Fact]
    public void BoxesInsideBoxesWithoutEndAreNotFollowed()
    {
        // 20 000 user data boxes each inside the one before, and the same with 'meta', 'moov' and 'trak'.
        foreach (var type in new[] { "udta", "meta", "moov", "trak", "ilst" })
        {
            var nested = Array.Empty<byte>();
            for (var i = 0; i < 20_000; i++) nested = Box(type, nested);
            var file = Movie([Video()], inMovie: nested);
            var dump = Inspect(file);
            AssertErrorOrSane(dump, file.Length);
            // Read without following them down: one box at the movie's level, removed whole when it is metadata.
            if (type is "udta" or "meta") Assert.Empty(Lines(Inspect(Apply(file, dump)), "patch="));
        }
        // Nested the way real metadata is (user data, meta, list, item, data), then again inside the item.
        var deep = Box("data", 1u, 0u, "x");
        for (var i = 0; i < 5000; i++) deep = Box("udta", Box("meta", 0u, Box("ilst", Box("©nam", deep))));
        AssertErrorOrSane(Inspect(Movie([Video()], inMovie: deep)), int.MaxValue);
    }

    /// <summary>Every track under its own limit, all of them together over the file's: each sample is held in memory while the file
    /// is open, so a small file of many tracks could take gigabytes (security review, round 1).</summary>
    [Fact]
    public void TooManySamplesInAllTheTracksTogetherIsAnError()
    {
        static Spec Sound(uint id, int samples) => new() { Id = id, Handler = "soun", Codec = "mp4a", Timescale = 48000, Duration = 1, Samples = samples, Bytes = 1 };
        Assert.StartsWith("ok", Inspect(Movie([Sound(1, 4_000_000), Sound(2, 4_000_000)])));
        Assert.Equal("error=too-big", Inspect(Movie([Sound(1, 4_000_000), Sound(2, 4_000_000), Sound(3, 1)])));
    }

    /// <summary>A track's references: more reference boxes than a file needs, or more tracks in one than a file can have, is a lie
    /// (cut short, a reference to a kept track could be taken for one to a removed track; and the work grows with each).</summary>
    [Fact]
    public void ATrackThatRefersToMoreThanAFileCanHoldIsAnError()
    {
        static byte[] References(int boxes, int ids) =>
            Box("tref", Enumerable.Range(0, boxes).Select(_ => (object)Box("cdsc", Enumerable.Range(100, ids).Select(i => (object)(uint)i).ToArray())).ToArray());
        static Spec With(byte[] tref) { var v = Video(); v.Extra = tref; return v; }
        Assert.StartsWith("ok", Inspect(Movie([With(References(32, 64)), Audio()])));
        Assert.Equal("error=too-big", Inspect(Movie([With(References(1, 65)), Audio()])));
        Assert.Equal("error=too-big", Inspect(Movie([With(References(33, 1)), Audio()])));
    }

    /// <summary>
    /// A file with several media data boxes: a data track's chunk is its own only when it is wholly inside one of them. The box is
    /// found by halving (the boxes are the file's own, in order), so a file with a hundred thousand of them costs no more.
    /// </summary>
    [Fact]
    public void ADataTrackIsLookedForInTheMediaDataBoxThatCanHoldIt()
    {
        var gps = new Spec { Id = 5, Handler = "meta", Codec = "mebx", Timescale = 1000, Duration = 1000, Samples = 3, Bytes = 32, Offset = 0 };
        var more = B(Box("mdat", Fill(100, 0x33)), Box("mdat", Fill(100, 0x44)), Box("mdat", Fill(96, 0x55)));
        var last = Movie([Video(), gps], top: more).Length - 96; // the last box's bytes
        // Exactly the whole of the last box: the track's own, removed and zeroed.
        gps.Offset = last;
        var file = Movie([Video(), gps], top: more);
        var dump = Inspect(file);
        Assert.Contains("finding=data-track|meta mebx||1", dump);
        Assert.Equal(Zeros(96), Apply(file, dump)[last..]);
        // The middle box's last 50 bytes and on into the next box's header: not inside one box, so left and said so.
        gps.Offset = last - 8 - 50;
        Assert.Contains("finding=data-track|meta mebx||0", Inspect(Movie([Video(), gps], top: more)));
        // Before any media data (in the file type box): left too.
        gps.Offset = 8;
        Assert.Contains("finding=data-track|meta mebx||0", Inspect(Movie([Video(), gps], top: more)));
        // And a file with no media data box at all (its one box renamed): there is none to look in.
        var none = Movie([Video(), gps]);
        Encoding.ASCII.GetBytes("wide").CopyTo(none, 24 + 4);
        Assert.Contains("finding=data-track|meta mebx||0", Inspect(none));
    }

    /// <summary>
    /// What the app opens is a file: not an address, not a device, and not a file's alternate data stream ("a.mp4:name"), whose copy
    /// would be written as a stream of a new empty file (security review, round 1). The drive's colon is the only one.
    /// </summary>
    [Theory]
    [InlineData(@"C:\videos\a.mp4", 1)]
    [InlineData(@"C:a.mp4", 1)]
    [InlineData(@"a.mp4", 1)]
    [InlineData(@"\\server\share\a.mp4", 1)]
    [InlineData(@"\\?\C:\videos\a.mp4", 1)]
    [InlineData(@"\\?\UNC\server\share\a.mp4", 1)]
    [InlineData(@"C:\videos\a.mp4:hidden", 0)]
    [InlineData(@"C:\videos\a.mp4::$DATA", 0)]
    [InlineData(@"\\?\C:\videos\a.mp4:hidden", 0)]
    [InlineData(@"a.mp4:hidden", 0)]
    [InlineData(@"\\server\share\a.mp4:hidden", 0)]
    [InlineData(@"http://example.com/a.mp4", 0)]
    [InlineData(@"file://C:/videos/a.mp4", 0)]
    [InlineData(@"C://videos/a.mp4", 0)]
    [InlineData(@"\\.\C:\videos\a.mp4", 0)]
    [InlineData(@"\\.\PhysicalDrive0", 0)]
    [InlineData(@"1:\a.mp4", 0)]
    [InlineData("", 0)]
    public void OnlyAFileIsOpened_NotAnAddressADeviceOrAHiddenStream(string path, int file) => Assert.Equal(file, KosVideoIsFilePath(path));

    [Fact]
    public void TooManyBoxesIsAnError()
    {
        // 150 000 empty boxes in the user data, and at the top of the file.
        var many = Fill(150_000 * 8, 0);
        for (var i = 0; i < 150_000; i++) { many[i * 8 + 3] = 8; Encoding.ASCII.GetBytes("free").CopyTo(many, i * 8 + 4); }
        Assert.Equal("error=too-many-boxes", Inspect(Movie([Video()], inMovie: Box("udta", many))));
        Assert.Equal("error=too-many-boxes", Inspect(Movie([Video()], top: many)));
        // And too many tracks.
        var tracks = Enumerable.Range(1, 65).Select(i => new Spec { Id = (uint)i, Samples = 1 }).ToArray();
        Assert.Equal("error=too-big", Inspect(Movie(tracks)));
    }

    [Fact]
    public void MetadataThatLiesIsStillRemovedWhole()
    {
        // Items whose sizes run past the list, a key table that says a million keys, a text longer than its box: the list shows what
        // it can, and the cleaner removes the whole container whatever is in it.
        var userData = Box("udta",
            Box("©nam", (ushort)0xFFFF, (ushort)0, "Secret Title"),
            Box("meta", 0u, Box("keys", 0u, 1_000_000u, 0xFFFFFFFFu, "mdta", "Secret Key"), Box("ilst", B(0x7FFFFFFFu, "©cmt", "Secret Comment"))),
            B(0u, "©xyz", "Secret Place"));
        var file = Movie([Video()], inMovie: userData);
        var dump = Inspect(file);
        Assert.Contains("finding=title|©nam|Secret Title|1", dump);
        var cleaned = Apply(file, dump);
        Assert.Empty(Lines(Inspect(cleaned), "patch="));
        Assert.DoesNotContain("Secret T", Encoding.Latin1.GetString(cleaned));
        Assert.DoesNotContain("Secret K", Encoding.Latin1.GetString(cleaned));
        Assert.DoesNotContain("Secret C", Encoding.Latin1.GetString(cleaned));
        Assert.DoesNotContain("Secret P", Encoding.Latin1.GetString(cleaned));
    }

    [Fact]
    public void TextFromTheFileIsMadePrintable()
    {
        // Control characters, the field separator and a text cut in the middle of a character never reach the list as they are.
        var name = "a\u0001b|c\n" + new string('x', 74) + "Ã©Ã©";
        var dump = Inspect(Movie([Video()], inMovie: Box("udta", Box("©nam", (ushort)name.Length, (ushort)0, name))));
        Assert.Contains("finding=title|©nam|a b c " + new string('x', 74) + "|1", dump);
    }

    [Fact]
    public void AFrameThatLiesAboutItsPartsIsOnlyRead()
    {
        // The first frame: NAL lengths past the frame, an SEI whose sizes run past it, and one made of 255s only.
        foreach (var first in new[] { B(0xFFFFFFFFu, (byte)6, (byte)5, (byte)200, Zeros(16), "Secret"), B(20u, (byte)6, Fill(19, 0xFF)), B(8u, (byte)6, (byte)5, (byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0xFF), B(0u, 0u, 0u, 0u) })
        {
            var video = Video();
            video.First = first;
            var file = Movie([video]);
            var dump = Inspect(file);
            AssertErrorOrSane(dump, file.Length);
            // Nothing is made up from bytes that aren't the frame's.
            Assert.DoesNotContain("in-video", dump);
        }
    }

    [Fact]
    public void RandomDamageIsAnErrorOrASaneAnswer()
    {
        // The same damage every run: bytes of a file with every kind of box changed, a few at a time.
        var file = Marked();
        var random = new Random(23);
        var movie = file.AsSpan().IndexOf(Encoding.ASCII.GetBytes("moov")) - 4;
        for (var round = 0; round < 4000; round++)
        {
            var damaged = (byte[])file.Clone();
            var changes = 1 + random.Next(4);
            for (var c = 0; c < changes; c++)
            {
                // Mostly in the movie box (the data is only bytes to copy), sometimes anywhere.
                var at = random.Next(8) == 0 ? random.Next(file.Length) : movie + random.Next(file.Length - movie);
                damaged[at] = random.Next(3) switch { 0 => (byte)0xFF, 1 => (byte)0, _ => (byte)random.Next(256) };
            }
            var dump = Inspect(damaged);
            AssertErrorOrSane(dump, damaged.Length);
            if (dump.StartsWith("ok", StringComparison.Ordinal))
            {
                // What it says can be removed can be: the list applies, inside the file, and a cut can be planned on what was read.
                Apply(damaged, dump);
                File.WriteAllBytes(_file, damaged);
                Assert.True(KosVideoPlanKeep(_file, random.Next(40_000_000), random.Next(40_000_000), random.Next(2), _buffer, _buffer.Length) > 0);
                Assert.True(KosVideoPlanRemove(_file, random.Next(40_000_000), random.Next(40_000_000), random.Next(2), _buffer, _buffer.Length) > 0);
                // And the cleaner writes a copy of the same size that reads back clean, or says it couldn't and leaves nothing.
                var (answer, written) = Clean(damaged);
                if (answer == "ok") Assert.Empty(Lines(Inspect(written!), "patch="));
                else Assert.True(answer == "error=verify" || written == null, answer);
                Assert.True(written == null || written.Length == damaged.Length);
            }
        }
    }

    [Fact]
    public void TheCleanerWritesACopyWithoutTheMetadataAndReadsItBack()
    {
        var file = Marked();
        var (answer, written) = Clean(file);
        Assert.Equal("ok", answer);
        // The original is as it was; the copy has its size, its three tracks and nothing of what was listed.
        Assert.Equal(file, File.ReadAllBytes(_file));
        Assert.Equal(file.Length, written!.Length);
        var before = Inspect(file);
        var after = Inspect(written);
        Assert.Empty(Lines(after, "patch="));
        Assert.Equal(["finding=in-video|SEI|Secret SEI text|0"], Lines(after, "finding="));
        Assert.Equal(Lines(before, "track=").Take(3), Lines(after, "track="));
        var text = Encoding.Latin1.GetString(written);
        Assert.Equal(text.IndexOf("Secret", StringComparison.Ordinal), text.LastIndexOf("Secret", StringComparison.Ordinal));
        // The kept tracks' bytes are the original's.
        var data = 24 + 8;
        Assert.Equal(file[data..(data + 90 * 64 + 141 * 8 + 3 * 16)], written[data..(data + 90 * 64 + 141 * 8 + 3 * 16)]);
    }

    [Fact]
    public void CleaningAFileInPlaceGivesTheBytesOfTheCleanCopy()
    {
        // What the app does to a file it has just written itself: the same patches, without a second copy.
        var file = Marked();
        var (_, written) = Clean(file);
        File.WriteAllBytes(_file, file);
        Assert.Equal(1, KosVideoCleanInPlace(_file));
        Assert.Equal(written, File.ReadAllBytes(_file));
        // A file that can't be cleaned is refused and left as it was.
        var cut = file[..^100];
        File.WriteAllBytes(_file, cut);
        Assert.Equal(0, KosVideoCleanInPlace(_file));
        Assert.Equal(cut, File.ReadAllBytes(_file));
        Assert.Equal(0, KosVideoCleanInPlace(_file + ".missing"));
    }

    [Fact]
    public void TheCleanCopyIsANewFileWithoutTheStreamsOfTheOriginal()
    {
        File.WriteAllBytes(_file, Marked());
        // Where a downloaded file says it came from: a second stream of the same file.
        File.WriteAllText(_file + ":Zone.Identifier", "[ZoneTransfer] ZoneId=3 HostUrl=https://example.invalid/secret");
        Assert.True(File.Exists(_file + ":Zone.Identifier"));
        File.Delete(Copy);
        Assert.Equal("ok", Text(KosVideoClean(_file, Copy, _buffer, _buffer.Length)));
        Assert.False(File.Exists(Copy + ":Zone.Identifier"));

        // Never over a file that exists: it is refused (80 = ERROR_FILE_EXISTS) and the file there is untouched.
        File.WriteAllText(Copy, "mine");
        Assert.Equal("error=write;code=80", Text(KosVideoClean(_file, Copy, _buffer, _buffer.Length)));
        Assert.Equal("mine", File.ReadAllText(Copy));
    }

    [Fact]
    public void VideoStoredInsideWhatWouldBeRemovedLeavesTheFileUncleaned()
    {
        // The video's table points into a top-level box the cleaner would empty (a writer's mark), after the movie: zeroing it
        // would destroy the video while the tables still read the same. Nothing is removable, and no copy is written.
        var video = Video();
        var sound = Audio();
        var mark = Box("uuid", Fill(16, 0x77), Fill(video.Samples * video.Bytes, 0x11));
        var plain = Movie([video, sound]);
        video.Offset = plain.Length + 8 + 16;
        var file = Movie([video, sound], top: mark);
        var dump = Inspect(file);
        Assert.StartsWith("ok", dump);
        Assert.Contains("\nclean=overlap\n", dump);
        Assert.Empty(Lines(dump, "patch="));
        Assert.NotEmpty(Lines(dump, "finding="));
        Assert.All(Lines(dump, "finding="), f => Assert.EndsWith("|0", f));
        var (answer, written) = Clean(file);
        Assert.Equal("error=write;code=13", answer);
        Assert.Null(written);
        // The same file with the video where it belongs is cleaned (the mark goes).
        video.Offset = null;
        var normal = Movie([video, sound], top: mark);
        Assert.Contains("\nclean=none\n", Inspect(normal));
        Assert.Equal("ok", Clean(normal).Answer);
    }

    [Fact]
    public void AFileThatCantBeEditedIsNotCopied()
    {
        // Cut short: nothing is written (13 = ERROR_INVALID_DATA). A file that isn't there: Windows' own error (2).
        var (answer, written) = Clean(Marked()[..^100]);
        Assert.Equal("error=write;code=13", answer);
        Assert.Null(written);
        Assert.Equal("error=write;code=2", Text(KosVideoClean(_file + ".missing", Copy, _buffer, _buffer.Length)));
        Assert.False(File.Exists(Copy));
    }

    [Fact]
    public void TheReadBackRefusesACopyThatIsNotClean()
    {
        var marked = Marked();
        var (_, cleaned) = Clean(marked);
        File.WriteAllBytes(_file, marked);
        // The cleaned copy passes; the original itself doesn't (its metadata is all there); a clean file with other tracks doesn't.
        Assert.Equal(1, KosVideoIsClean(_file, Copy));
        Assert.Equal(0, KosVideoIsClean(_file, _file));
        var (_, other) = Clean(Plain());
        File.WriteAllBytes(Copy, other!);
        File.WriteAllBytes(_file, marked);
        Assert.Equal(0, KosVideoIsClean(_file, Copy));
        // The same kinds of tracks, but the sound is one sample shorter: not the tracks the original had.
        var shorter = Audio();
        shorter.Samples = 140;
        var (_, cut) = Clean(Movie([Video(), shorter]));
        File.WriteAllBytes(Copy, cut!);
        File.WriteAllBytes(_file, Plain());
        Assert.Equal(0, KosVideoIsClean(_file, Copy));
        File.WriteAllBytes(_file, marked);
        // A copy that is no longer a movie file (every byte moved by one), and one that isn't there.
        File.WriteAllBytes(Copy, cleaned!.Concat(new byte[1]).ToArray()[1..]);
        Assert.Equal(0, KosVideoIsClean(_file, Copy));
        Assert.Equal(0, KosVideoIsClean(_file, Copy + ".missing"));
        // Nor when the original had no tracks to compare: a copy that doesn't open is never clean.
        File.WriteAllBytes(_file, Movie([]));
        File.WriteAllBytes(Copy, new byte[64]);
        Assert.Equal(0, KosVideoIsClean(_file, Copy));
    }

    [Fact]
    public void AFileThatCantBeOpenedIsAnError()
    {
        Assert.Equal("error=unreadable", Text(KosVideoInspect(_file + ".missing", _buffer, _buffer.Length)));
        Assert.Equal("error=unreadable", Text(KosVideoPlanKeep(_file + ".missing", 0, 1, 0, _buffer, _buffer.Length)));
        // An answer that doesn't fit is said so, not cut.
        File.WriteAllBytes(_file, Plain());
        Assert.Equal(-1, KosVideoInspect(_file, new char[10], 10));
    }
}
