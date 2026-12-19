using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's Captures tab, the engine's side (phase 26c): which files are KOS's clips and screenshots, their order, a clip's
/// length read from sample MP4 bytes (files that lie included), the lines the app is sent, and what the app may ask to open.
/// </summary>
public sealed class CouchCapturesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-couch-captures-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    static CouchCapture Clip(string name) => CouchCaptures.Of(@"C:\Users\me\Videos\KOS Replays\" + name, true) ?? throw new Xunit.Sdk.XunitException(name + " isn't a clip's name");
    static CouchCapture Shot(string name) => CouchCaptures.Of(@"C:\Users\me\Pictures\Screenshots\" + name, false) ?? throw new Xunit.Sdk.XunitException(name + " isn't a screenshot's name");

    // ---- which files, in which order ----

    [Fact]
    public void TheNewestComeFirst_ClipsAndScreenshotsTogether()
    {
        var order = CouchCaptures.Order(
        [
            Shot("Screenshot 2026-12-18 21-03-07.png"), Clip("KOS Replay 2026-12-18 21-03-08.mp4"), Shot("Screenshot 2026-12-18 21-03-07 (2).png"),
            Clip("KOS Replay 2026-12-17 10-00-00.mp4"), Clip("KOS Replay 2026-12-18 21-03-07.mp4"), Shot("Screenshot 2026-12-18 21-03-07 (10).png"),
            Shot("Screenshot 2026-12-19 00-00-00.bmp"),
        ]).Select(c => c.Name);
        Assert.Equal(
        [
            "Screenshot 2026-12-19 00-00-00.bmp",        // the next day
            "KOS Replay 2026-12-18 21-03-08.mp4",        // a second after the others
            "Screenshot 2026-12-18 21-03-07 (10).png",   // of one second, the one saved last (the tenth, after the second: by number, not by text)
            "Screenshot 2026-12-18 21-03-07 (2).png",
            "KOS Replay 2026-12-18 21-03-07.mp4",        // the same second and number: the clip first
            "Screenshot 2026-12-18 21-03-07.png",
            "KOS Replay 2026-12-17 10-00-00.mp4",
        ], order);
    }

    [Fact]
    public void OfTwoWithTheSameSecondAndNumber_TheNameSaysWhichComesFirst()
    {
        // a PNG and a BMP of one second (the format was changed in between): always in the same order, whichever the folder gave first
        string[] expected = ["Screenshot 2026-12-18 21-03-07.bmp", "Screenshot 2026-12-18 21-03-07.png"];
        Assert.Equal(expected, CouchCaptures.Order([Shot("Screenshot 2026-12-18 21-03-07.png"), Shot("Screenshot 2026-12-18 21-03-07.bmp")]).Select(c => c.Name));
        Assert.Equal(expected, CouchCaptures.Order([Shot("Screenshot 2026-12-18 21-03-07.bmp"), Shot("Screenshot 2026-12-18 21-03-07.png")]).Select(c => c.Name));
    }

    [Fact]
    public void NoMoreThanTheNewestTwoHundred_AreListed()
    {
        var day = new DateTime(2026, 1, 1);
        var many = Enumerable.Range(0, CouchCaptures.Max + 50).Select(i => Clip($"KOS Replay {day.AddMinutes(i):yyyy-MM-dd HH-mm-ss}.mp4")).ToList();
        var order = CouchCaptures.Order(many);
        Assert.Equal(CouchCaptures.Max, order.Count);
        Assert.Equal(many[^1].Name, order[0].Name);
        Assert.Equal(many[50].Name, order[^1].Name); // the fifty oldest are the ones left out
    }

    [Theory]
    [InlineData("KOS Replay 2026-12-18 21-03-07.mp4", true, 1)]
    [InlineData("KOS Replay 2026-12-18 21-03-07 (2).mp4", true, 2)]
    [InlineData("kos replay 2026-12-18 21-03-07 (9999).MP4", true, 9999)] // a file name's case is Windows'
    [InlineData("Screenshot 2026-12-18 21-03-07.png", false, 1)]
    [InlineData("Screenshot 2026-12-18 21-03-07 (3).bmp", false, 3)]
    public void AFileKosSaved_IsACapture(string name, bool clip, int number)
    {
        var capture = CouchCaptures.Of(@"D:\Any Folder\" + name, clip);
        Assert.NotNull(capture);
        Assert.Equal((name, clip, number, new DateTime(2026, 12, 18, 21, 3, 7), -1), (capture.Name, capture.Clip, capture.Number, capture.At, capture.Seconds));
    }

    [Theory]
    [InlineData("KOS Replay 2026-12-18 21-03-07.mkv", true)]
    [InlineData("KOS Replay 2026-12-18 21-03-07.mp4.exe", true)]
    [InlineData("KOS Replay 2026-12-18 21-03-07 (12345).mp4", true)]
    [InlineData("KOS Replay 2026-12-18 21-03-07 copy.mp4", true)]
    [InlineData(" KOS Replay 2026-12-18 21-03-07.mp4", true)]
    [InlineData("KOS Replay 2026-13-18 21-03-07.mp4", true)]              // no such month
    [InlineData("KOS Replay 2026-12-18 24-03-07.mp4", true)]              // no such hour
    [InlineData("KOS Replay \u0662\u0660\u0662\u0666-12-18 21-03-07.mp4", true)] // other digits than 0 to 9
    [InlineData("holiday.mp4", true)]
    [InlineData("Screenshot 2026-12-18 21-03-07.png", true)]              // a screenshot isn't a clip
    [InlineData("KOS Replay 2026-12-18 21-03-07.mp4", false)]             // and a clip isn't a screenshot
    [InlineData("Screenshot 2026-12-18 21-03-07.jpg", false)]
    [InlineData("Screenshot (3).png", false)]
    [InlineData("My Screenshot 2026-12-18 21-03-07.png", false)]          // the name begins with the word
    [InlineData("Screenshot 2026-12-18 21-03-07.png.lnk", false)]
    public void AnyOtherFile_IsNot(string name, bool clip) => Assert.Null(CouchCaptures.Of(@"D:\Any Folder\" + name, clip));

    [Fact]
    public void APathTheAppsLineCantCarry_IsLeftOut()
    {
        const string name = "KOS Replay 2026-12-18 21-03-07.mp4";
        Assert.NotNull(CouchCaptures.Of(@"D:\" + new string('a', CouchCaptures.MaxPath - 3 - name.Length - 1) + @"\" + name, true));
        Assert.Null(CouchCaptures.Of(@"D:\" + new string('a', CouchCaptures.MaxPath - 3 - name.Length) + @"\" + name, true)); // one character too long
        Assert.Null(CouchCaptures.Of("D:\\a\tb\\" + name, true)); // a tab would split the line's fields
    }

    [Fact]
    public void TheList_IsWhatTheTwoFoldersHoldNow()
    {
        string clips = Path.Combine(_root, "clips"), shots = Path.Combine(_root, "shots");
        Directory.CreateDirectory(clips);
        Directory.CreateDirectory(shots);
        foreach (var name in new[] { "KOS Replay 2026-12-18 21-03-07.mp4", "KOS Replay 2026-12-18 20-00-00 (2).mp4", "holiday.mp4", "KOS Replay 2026-12-18 21-03-07.txt",
                     "Screenshot 2026-12-18 23-00-00.png" }) // a screenshot's name among the clips is none of them
            File.WriteAllBytes(Path.Combine(clips, name), []);
        Directory.CreateDirectory(Path.Combine(clips, "KOS Replay 2026-12-18 22-00-00.mp4")); // a folder is no clip, whatever its name
        foreach (var name in new[] { "Screenshot 2026-12-18 21-03-09.png", "Screenshot 2026-12-18 19-00-00.bmp", "Screenshot 2026-12-18 19-00-00.jpg", "KOS Replay 2026-12-18 23-30-00.mp4" })
            File.WriteAllBytes(Path.Combine(shots, name), []);

        var asked = new List<string>();
        var list = CouchCaptures.List(clips, shots, path => { asked.Add(Path.GetFileName(path)); return 42; });
        Assert.Equal(
        [
            ("Screenshot 2026-12-18 21-03-09.png", false, -1), ("KOS Replay 2026-12-18 21-03-07.mp4", true, 42),
            ("KOS Replay 2026-12-18 20-00-00 (2).mp4", true, 42), ("Screenshot 2026-12-18 19-00-00.bmp", false, -1),
        ], list.Select(c => (c.Name, c.Clip, c.Seconds)));
        Assert.Equal(Path.Combine(clips, "KOS Replay 2026-12-18 21-03-07.mp4"), list[1].Path); // the whole path: the app makes the thumbnail from it
        Assert.Equal(["KOS Replay 2026-12-18 21-03-07.mp4", "KOS Replay 2026-12-18 20-00-00 (2).mp4"], asked); // only a clip is opened for its length

        Assert.Empty(CouchCaptures.List(Path.Combine(_root, "none"), Path.Combine(_root, "none either")));
        Assert.Equal(2, CouchCaptures.List(clips, Path.Combine(_root, "none"), _ => -1).Count); // one folder missing: the other's still listed
        // both kinds saved to one folder: each file once
        Assert.Equal(["Screenshot 2026-12-18 23-00-00.png", "KOS Replay 2026-12-18 21-03-07.mp4", "KOS Replay 2026-12-18 20-00-00 (2).mp4"],
            CouchCaptures.List(clips, clips, _ => -1).Select(c => c.Name));
    }

    [Fact]
    public void AListedClip_HasTheLengthItsFileSays()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, "KOS Replay 2026-12-18 21-03-07.mp4"), [.. Box("ftyp", new byte[16]), .. Box("moov", Mvhd(1000, 30_000))]);
        File.WriteAllBytes(Path.Combine(_root, "KOS Replay 2026-12-18 21-03-06.mp4"), "not a video"u8.ToArray());
        Assert.Equal([30, -1], CouchCaptures.List(_root, _root).Select(c => c.Seconds));
        Assert.Equal(-1, CouchCaptures.Mp4Seconds(Path.Combine(_root, "gone.mp4")));
    }

    [Fact]
    public void TheLines_AreOneBlock_WithEachCapturesKindLengthAndFile()
    {
        var clip = Clip("KOS Replay 2026-12-18 21-03-07.mp4") with { Seconds = 754 };
        var shot = Shot("Screenshot 2026-12-18 21-03-06.png");
        Assert.Equal("captures-begin\ncapture\tc\t754\t" + clip.Path + "\ncapture\ts\t-1\t" + shot.Path + "\ncaptures-end", CouchCaptures.Lines([clip, shot]));
        Assert.Equal("captures-begin\ncaptures-end", CouchCaptures.Lines([]));
    }

    // ---- a clip's length, from sample bytes ----

    static byte[] Box(string type, params byte[][] inside)
    {
        var body = inside.SelectMany(b => b).ToArray();
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type, box.AsSpan(4));
        body.CopyTo(box, 8);
        return box;
    }

    /// A movie header, version 0: the version and flags, two dates, the units in a second, the length; the rest doesn't matter here.
    static byte[] Mvhd(uint scale, uint length)
    {
        var body = new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(12), scale);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(16), length);
        return Box("mvhd", body);
    }

    /// Version 1: the two dates and the length are 64 bits.
    static byte[] Mvhd1(uint scale, ulong length)
    {
        var body = new byte[112];
        body[0] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(20), scale);
        BinaryPrimitives.WriteUInt64BigEndian(body.AsSpan(24), length);
        return Box("mvhd", body);
    }

    /// What a box holds when only its first byte (a movie header's version) and its size matter.
    static byte[] Body(byte version, int length)
    {
        var body = new byte[length];
        body[0] = version;
        return body;
    }

    static int Seconds(params byte[][] boxes) => CouchCaptures.Mp4Seconds(new MemoryStream(boxes.SelectMany(b => b).ToArray()));

    [Fact]
    public void AClipsLength_IsItsMovieHeaders()
    {
        var ftyp = Box("ftyp", new byte[16]);
        Assert.Equal(30, Seconds(ftyp, Box("moov", Mvhd(1000, 30_000))));
        Assert.Equal(30, Seconds(ftyp, Box("mdat", new byte[5000]), Box("moov", Mvhd(1000, 30_000))));           // the picture and sound first, as KOS Replay writes
        Assert.Equal(30, Seconds(ftyp, Box("moov", Box("udta", new byte[40]), Mvhd(1000, 30_000), Box("trak", new byte[64])))); // not the first thing in it
        Assert.Equal(30, Seconds(ftyp, Box("moof", new byte[24]), Box("moov", Mvhd(1000, 30_000))));               // a box's type is all four letters
        Assert.Equal(125, Seconds(ftyp, Box("moov", Mvhd(90_000, 90_000 * 125))));                                // the units are the file's own
        Assert.Equal(30, Seconds(Box("moov", Mvhd(1000, 30_499))));                                               // to the nearest second
        Assert.Equal(31, Seconds(Box("moov", Mvhd(1000, 30_500))));
        Assert.Equal(1, Seconds(Box("moov", Mvhd(1000, 600))));
        Assert.Equal(3723, Seconds(ftyp, Box("moov", Mvhd1(48_000, 48_000UL * 3723))));                           // version 1
        Assert.Equal(CouchCaptures.MaxSeconds, Seconds(Box("moov", Mvhd(1, CouchCaptures.MaxSeconds))));
    }

    [Fact]
    public void ABoxMayGiveItsSizeIn64Bits_OrRunToTheEnd()
    {
        // size 1: the real size follows the type
        var big = new byte[16 + 300];
        BinaryPrimitives.WriteUInt32BigEndian(big, 1);
        "mdat"u8.CopyTo(big.AsSpan(4));
        BinaryPrimitives.WriteUInt64BigEndian(big.AsSpan(8), (ulong)big.Length);
        Assert.Equal(30, Seconds(big, Box("moov", Mvhd(1000, 30_000))));
        var moov64 = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(moov64, 1);
        "moov"u8.CopyTo(moov64.AsSpan(4));
        var header = Mvhd(1000, 12_000);
        BinaryPrimitives.WriteUInt64BigEndian(moov64.AsSpan(8), (ulong)(16 + header.Length));
        Assert.Equal(12, Seconds(moov64, header));
        // size 0: the last box, to the end of the file
        var last = Box("moov", Mvhd(1000, 7_000));
        BinaryPrimitives.WriteUInt32BigEndian(last, 0);
        Assert.Equal(7, Seconds(Box("ftyp", new byte[8]), last));
    }

    [Fact]
    public void AFileThatLies_SaysNothing()
    {
        Assert.Equal(-1, Seconds());
        Assert.Equal(-1, Seconds(Box("ftyp", new byte[16]), Box("mdat", new byte[64])));       // no movie header at all
        Assert.Equal(-1, Seconds(Box("moov", Box("trak", new byte[64]))));
        Assert.Equal(-1, Seconds(Box("moov", Mvhd(0, 30_000))));                              // no units in a second
        Assert.Equal(-1, Seconds(Box("moov", Mvhd(1000, 0))));                                // no length (a file written in pieces)
        Assert.Equal(-1, Seconds(Box("moov", Mvhd(1, CouchCaptures.MaxSeconds + 1))));        // longer than anything shown
        Assert.Equal(-1, Seconds(Box("moov", Mvhd1(1, ulong.MaxValue))));

        var past = Box("moov", Mvhd(1000, 30_000));
        BinaryPrimitives.WriteUInt32BigEndian(past, (uint)past.Length + 1);                   // a box that says it runs past the file
        Assert.Equal(-1, Seconds(past));
        var inner = Box("moov", Mvhd(1000, 30_000));
        BinaryPrimitives.WriteUInt32BigEndian(inner.AsSpan(8), (uint)inner.Length);           // the header says it runs past the box that holds it
        Assert.Equal(-1, Seconds(inner));
        var tiny = Box("moov", Mvhd(1000, 30_000));
        BinaryPrimitives.WriteUInt32BigEndian(tiny, 4);                                       // smaller than its own first eight bytes
        Assert.Equal(-1, Seconds(tiny));
        var first = Box("free", new byte[8]);
        BinaryPrimitives.WriteUInt32BigEndian(first, 7);                                      // a box before it that never moves on
        Assert.Equal(-1, Seconds(first, Box("moov", Mvhd(1000, 30_000))));
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", new byte[12]))));                    // a header cut before its length
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", Body(2, 100)))));            // a version nobody wrote
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", Body(1, 24)))));            // version 1 needs more than version 0's bytes
        // The same three with bytes where a careless reader would look: a version nobody wrote laid out as version 1, a version 1
        // cut inside its length, a version 0 cut inside its length.
        var unknown = Mvhd1(1000, 30_000)[8..];
        unknown[0] = 2;
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", unknown))));
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", Mvhd1(uint.MaxValue, 1UL << 32)[8..36])))); // 28 bytes
        Assert.Equal(-1, Seconds(Box("moov", Box("mvhd", Mvhd(1, 0x0001_0000)[8..26]))));            // 18 bytes
        // A size smaller than a box's own first eight bytes is never stepped by: a movie that starts inside such a box isn't found.
        Assert.Equal(-1, Seconds([0, 0, 0, 4], Box("moov", Mvhd(1000, 30_000))));

        var huge = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(huge, 1);
        "mdat"u8.CopyTo(huge.AsSpan(4));
        BinaryPrimitives.WriteUInt64BigEndian(huge.AsSpan(8), ulong.MaxValue);
        Assert.Equal(-1, Seconds(huge, Box("moov", Mvhd(1000, 30_000))));
        Assert.Equal(-1, Seconds(new byte[] { 0, 0, 0, 1, (byte)'m', (byte)'d', (byte)'a', (byte)'t', 0, 0 }));  // the 64-bit size itself is cut

        // Only so many boxes are looked at on a level: a file made of thousands of empty ones costs 64 short reads, no more.
        var free = Box("free");
        Assert.Equal(5, Seconds([.. Enumerable.Repeat(free, 63), Box("moov", Mvhd(1000, 5_000))]));
        Assert.Equal(-1, Seconds([.. Enumerable.Repeat(free, 64), Box("moov", Mvhd(1000, 5_000))]));
    }

    // ---- what the app may ask for ----

    [Fact]
    public void TheApp_AsksForTheList_AndForOneOfItsFilesByName()
    {
        Assert.Equal(new CouchVerb(CouchVerbKind.Captures), CouchVerb.Parse("captures"));
        Assert.Equal(new CouchVerb(CouchVerbKind.CaptureOpen, "KOS Replay 2026-12-18 21-03-07.mp4"), CouchVerb.Parse("capture\tKOS Replay 2026-12-18 21-03-07.mp4"));
        foreach (var line in new[] { "captures\t1", "capture", "capture\t", "capture\ta\tb", "capture\t" + new string('a', CouchVerb.MaxId + 1), "capture\ta\u0001b", "Captures" })
            Assert.Null(CouchVerb.Parse(line));
        // neither is acted on while couch mode isn't open
        Assert.False(CouchVerb.Parse("captures")!.Value.AllowedWhen(false));
        Assert.False(CouchVerb.Parse("capture\tx.mp4")!.Value.AllowedWhen(false));
        Assert.True(CouchVerb.Parse("capture\tx.mp4")!.Value.AllowedWhen(true));
    }

    [Fact]
    public void OnlyAFileOfTheListTheAppWasSent_IsOpened()
    {
        var clip = Clip("KOS Replay 2026-12-18 21-03-07.mp4");
        var shot = Shot("Screenshot 2026-12-18 21-03-06.png");
        List<CouchCapture> sent = [clip, shot];
        Assert.Same(clip, CouchCaptures.Named(sent, "KOS Replay 2026-12-18 21-03-07.mp4"));
        Assert.Same(shot, CouchCaptures.Named(sent, "screenshot 2026-12-18 21-03-06.PNG")); // as Windows compares file names
        Assert.Null(CouchCaptures.Named(sent, "KOS Replay 2026-12-18 21-03-08.mp4"));        // a name it was never told
        Assert.Null(CouchCaptures.Named(sent, clip.Path));                                    // a path is no name
        Assert.Null(CouchCaptures.Named(sent, @"..\Screenshots\Screenshot 2026-12-18 21-03-06.png"));
        Assert.Null(CouchCaptures.Named(sent, @"C:\Windows\System32\cmd.exe"));
        Assert.Null(CouchCaptures.Named(sent, ""));
        Assert.Null(CouchCaptures.Named(null, clip.Name));                                    // nothing was listed yet
        Assert.Null(CouchCaptures.Named([], clip.Name));
    }

    [Fact]
    public void AClipOpensInKosVideo_AScreenshotInKosPhotos_ElseInWindowsOwnProgram()
    {
        const string video = @"C:\Program Files\KOS\video\KosVideo.exe", photos = @"C:\Program Files\KOS\photos\KosPhotos.exe", explorer = @"C:\Windows\explorer.exe";
        var clip = Clip("KOS Replay 2026-12-18 21-03-07.mp4");
        var shot = Shot("Screenshot 2026-12-18 21-03-06.png");
        Assert.Equal(new LaunchCommand(video, $"\"{clip.Path}\""), CouchCaptures.Open(clip, video, photos, explorer));
        Assert.Equal(new LaunchCommand(photos, $"\"{shot.Path}\""), CouchCaptures.Open(shot, video, photos, explorer));
        // not installed: Explorer hands the file to the program Windows opens such a file with
        Assert.Equal(new LaunchCommand(explorer, $"\"{clip.Path}\""), CouchCaptures.Open(clip, null, photos, explorer));
        Assert.Equal(new LaunchCommand(explorer, $"\"{shot.Path}\""), CouchCaptures.Open(shot, video, null, explorer));
    }

    // ---- the list is read off the couch's thread ----

    [Fact]
    public void AFolderThatDoesntAnswer_HoldsItsOwnThread_NotTheOneThatAsked()
    {
        using var folder = new ManualResetEventSlim(); // answers when set
        var arrived = new SemaphoreSlim(0); // never disposed: a read that ends after an assert failed still tells it, on its own thread
        var listing = new CaptureListing(() => arrived.Release());
        var app = new object();
        var reader = 0;
        try
        {
            listing.Ask(app, () =>
            {
                reader = Environment.CurrentManagedThreadId;
                folder.Wait(TimeSpan.FromSeconds(5));
                return [Clip("KOS Replay 2026-12-18 21-03-07.mp4")];
            });
            Assert.Null(listing.Take(app)); // back at once, with nothing yet
        }
        finally { folder.Set(); }
        Assert.True(arrived.Wait(10_000));
        Assert.NotEqual(Environment.CurrentManagedThreadId, Volatile.Read(ref reader));
        Assert.Equal("KOS Replay 2026-12-18 21-03-07.mp4", Assert.Single(listing.Take(app)!).Name);
        Assert.Null(listing.Take(app)); // handed over once
    }

    [Fact]
    public void WhileOneReadIsOut_AnotherIsntStarted_AndTheLastAskedIsReadOnceItCame()
    {
        using var folder = new ManualResetEventSlim();
        using var started = new SemaphoreSlim(0);
        var arrived = new SemaphoreSlim(0); // never disposed: a read that ends after an assert failed still tells it, on its own thread
        var listing = new CaptureListing(() => arrived.Release());
        var reads = 0;
        List<CouchCapture> Read(string name)
        {
            Interlocked.Increment(ref reads);
            started.Release();
            folder.Wait(TimeSpan.FromSeconds(5));
            return [Clip(name)];
        }
        try
        {
            listing.Ask(this, () => Read("KOS Replay 2026-12-18 21-03-00.mp4"));
            Assert.True(started.Wait(10_000));
            // the tab opened again and again meanwhile: one thread waits, not six, and of those that asked only the last is still owed
            for (var i = 1; i <= 5; i++) { var name = $"KOS Replay 2026-12-18 21-03-0{i}.mp4"; listing.Ask(this, () => Read(name)); }
            Assert.False(started.Wait(300));
            Assert.Equal(1, Volatile.Read(ref reads));
        }
        finally { folder.Set(); }
        Assert.True(arrived.Wait(10_000));
        Assert.True(arrived.Wait(10_000)); // the one that waited: what was saved while the first was out is in the list
        Assert.Equal("KOS Replay 2026-12-18 21-03-05.mp4", Assert.Single(listing.Take(this)!).Name);
        Assert.False(arrived.Wait(300));
        Assert.Equal(2, Volatile.Read(ref reads));
    }

    [Fact]
    public void AskedWhileAnothersReadIsOut_TheNewAppStillGetsItsList_AndNeverTheOthers()
    {
        using var first = new ManualResetEventSlim();
        using var second = new ManualResetEventSlim();
        using var started = new SemaphoreSlim(0);
        var arrived = new SemaphoreSlim(0); // never disposed: a read that ends after an assert failed still tells it, on its own thread
        var listing = new CaptureListing(() => arrived.Release());
        object gone = new(), app = new();
        try
        {
            listing.Ask(gone, () => { started.Release(); first.Wait(TimeSpan.FromSeconds(5)); return [Clip("KOS Replay 2026-12-18 21-03-07.mp4")]; });
            Assert.True(started.Wait(10_000));
            // the app ended and the one started in its place opened the tab, with the first one's read still out
            listing.Ask(app, () => { second.Wait(TimeSpan.FromSeconds(5)); return [Clip("KOS Replay 2026-12-18 21-03-08.mp4")]; });
            first.Set();
            Assert.True(arrived.Wait(10_000));
            Assert.Null(listing.Take(app)); // read for the app that is gone: not this one's, whatever it holds
            Assert.Null(listing.Take(gone)); // and dropped, not kept for later
        }
        finally { first.Set(); second.Set(); }
        Assert.True(arrived.Wait(10_000));
        Assert.Equal("KOS Replay 2026-12-18 21-03-08.mp4", Assert.Single(listing.Take(app)!).Name);
    }

    [Fact]
    public void AListIsNobodysButTheOneItWasReadFor()
    {
        var arrived = new SemaphoreSlim(0); // never disposed: a read that ends after an assert failed still tells it, on its own thread
        var listing = new CaptureListing(() => arrived.Release());
        listing.Ask(this, () => [Clip("KOS Replay 2026-12-18 21-03-07.mp4")]);
        Assert.True(arrived.Wait(10_000));
        Assert.Null(listing.Take(null)); // no app at all
        listing.Ask(this, () => [Clip("KOS Replay 2026-12-18 21-03-07.mp4")]);
        Assert.True(arrived.Wait(10_000));
        Assert.NotNull(listing.Take(this));
    }

    [Fact]
    public void AReadThatFails_ComesBackEmpty_AndTheNextOneIsStillRead()
    {
        var arrived = new SemaphoreSlim(0); // never disposed: a read that ends after an assert failed still tells it, on its own thread
        var listing = new CaptureListing(() => arrived.Release());
        var app = new object();
        listing.Ask(app, () => throw new InvalidOperationException("no Explorer to take the user from"));
        Assert.True(arrived.Wait(10_000));
        Assert.Empty(listing.Take(app)!); // the tab shows there is none, rather than the list of before
        listing.Ask(app, () => [Clip("KOS Replay 2026-12-18 21-03-07.mp4")]);
        Assert.True(arrived.Wait(10_000));
        Assert.Single(listing.Take(app)!);
    }
}
