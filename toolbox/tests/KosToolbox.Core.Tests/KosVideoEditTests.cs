using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video's cut (shell\video\Edit.cpp: the fast cut, the exact cut, removing the sound), through shell\bin\KosVideoCore.dll.
/// The videos it cuts are written here with Windows' own encoders (EditTestClip.cpp): no video from anyone else is in the repository.
/// Every result is read back with VideoCore, which shares no code with the writer (Windows' Media Foundation).
/// On a PC a Windows that can't write the test video fails these tests. Only on CI (a server image may lack the media parts)
/// they are skipped, and the skip says why.
/// </summary>
public sealed class KosVideoEditTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoEditTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll); // the DllImports below find it by name once it's loaded
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoTestClip(string path, int width, int height, int fps, int frames, int gop, int bFrames, int sound);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoEdit(string from, string to, int kind, long a, long b, int flags, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoCheckEdit(string path, uint frames, long duration, uint sound);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoCheckFailedEdit(string path, uint frames, long duration, uint sound);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoInspect(string path, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoPlanKeep(string path, long from, long to, int exact, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoPlanRemove(string path, long from, long to, int exact, char[] output, int length);

    const int Exact = 1, NoSound = 2, CancelHalfway = 4;
    const int Frames = 90, Fps = 30;

    /// <summary>The videos the tests cut, written once: 3 seconds, a key frame every half second, with sound.</summary>
    sealed class Clips
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "KosVideoEditTests-" + Guid.NewGuid().ToString("N"));
        /// <summary>Frames stored in the order they are shown.</summary>
        public string Plain => Path.Combine(Folder, "plain.mp4");
        /// <summary>Frames stored in another order than they are shown (B-frames).</summary>
        public string Reordered => Path.Combine(Folder, "reordered.mp4");
        /// <summary>0, or why this Windows couldn't write them.</summary>
        public readonly int Error;

        public Clips()
        {
            _ = Dll; // the class's static constructor loads the DLL first
            Directory.CreateDirectory(Folder);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Folder, true); } catch (IOException) { /* a clip still open: it stays in the temp folder */ } };
            // 180 lines: not a multiple of 16, so a decoder pads them (as it does 1080) and the exact cut must not keep the padding.
            Error = KosVideoTestClip(Plain, 320, 180, Fps, Frames, 15, 0, 1);
            if (Error == 0) Error = KosVideoTestClip(Reordered, 320, 180, Fps, Frames, 15, 2, 1);
        }
    }
    static readonly Lazy<Clips> Made = new(() => new Clips());

    sealed class CutFactAttribute : FactAttribute
    {
        public CutFactAttribute()
        {
            // On a PC nothing is ever skipped. And a missing DLL is never a reason to skip: the test runs and says so.
            if (Environment.GetEnvironmentVariable("CI") is null) return;
            try
            {
                if (Made.Value.Error != 0) Skip = $"This runner's Windows can't write the test video (0x{Made.Value.Error:X8}): no Media Foundation or no H.264 encoder.";
            }
            catch (Exception) { /* the DLL is missing: no skip, the test runs and says so */ }
        }
    }

    readonly string _out = Path.Combine(Path.GetTempPath(), "KosVideoEditTests-" + Guid.NewGuid().ToString("N") + ".mp4");
    readonly char[] _buffer = new char[1 << 16];

    public KosVideoEditTests() => Assert.True(Made.Value.Error == 0, $"Windows couldn't write the test video: 0x{Made.Value.Error:X8}");
    public void Dispose() => File.Delete(_out);

    string Text(int n)
    {
        Assert.True(n >= 0, "the answer didn't fit");
        return new string(_buffer, 0, n);
    }
    string Inspect(string path) => Text(KosVideoInspect(path, _buffer, _buffer.Length));
    string Keep(string path, double from, double to, bool exact) => Text(KosVideoPlanKeep(path, Hns(from), Hns(to), exact ? 1 : 0, _buffer, _buffer.Length));
    string Remove(string path, double from, double to, bool exact) => Text(KosVideoPlanRemove(path, Hns(from), Hns(to), exact ? 1 : 0, _buffer, _buffer.Length));
    /// <summary>The cut, written to _out (which no test leaves behind before it).</summary>
    string Edit(string path, int kind, double from, double to, int flags) => Text(KosVideoEdit(path, _out, kind, Hns(from), Hns(to), flags, _buffer, _buffer.Length));

    static long Hns(double seconds) => (long)Math.Round(seconds * 10_000_000);
    static long Field(string text, string name)
    {
        var m = Regex.Match(text, $@"(?<![a-z]){name}=(\d+)");
        Assert.True(m.Success, $"no {name}= in: {text}");
        return long.Parse(m.Groups[1].Value);
    }
    static double Seconds(string track) => (double)Field(track, "duration") / Field(track, "timescale");
    static string[] Tracks(string dump, string kind) => dump.Split('\n').Where(l => l.StartsWith("track=", StringComparison.Ordinal) && l.Contains($";{kind};", StringComparison.Ordinal)).ToArray();

    /// <summary>What a written file must read back as: that many frames in one video track starting on a key frame, that many sound tracks, and nothing the metadata cleaner would still remove.</summary>
    string ReadBack(long frames, int sound)
    {
        var dump = Inspect(_out);
        Assert.StartsWith("ok", dump);
        var video = Assert.Single(Tracks(dump, "video"));
        Assert.Equal(frames, Field(video, "samples"));
        Assert.Contains(";size=320x180", video);
        Assert.Equal(sound, Tracks(dump, "audio").Length);
        // The sound is the sound of the part kept: as long as the video, three sound frames (1024 samples each) more or less.
        foreach (var audio in Tracks(dump, "audio"))
            Assert.InRange((double)Field(audio, "duration") / Field(audio, "timescale"), Seconds(video) - 0.064, Seconds(video) + 0.064);
        Assert.DoesNotContain("\npatch=", dump);
        Assert.DoesNotContain(dump.Split('\n'), l => l.StartsWith("finding=", StringComparison.Ordinal) && l.EndsWith("|1", StringComparison.Ordinal));
        return video;
    }

    [CutFact]
    public void TheVideosTheTestsCutAreRealOnes()
    {
        foreach (var (clip, reordered) in new[] { (Made.Value.Plain, 0), (Made.Value.Reordered, 1) })
        {
            var dump = Inspect(clip);
            Assert.StartsWith("ok", dump);
            Assert.Contains("\ncut=none\n", dump);
            var video = Assert.Single(Tracks(dump, "video"));
            Assert.Equal(Frames, Field(video, "samples"));
            // Several groups of frames, or a cut between key frames would test nothing.
            Assert.InRange(Field(video, "keys"), 4, 10);
            Assert.Equal(reordered, Field(video, "reordered"));
            Assert.Single(Tracks(dump, "audio"));
        }
    }

    [DllImport(D, CharSet = CharSet.Unicode)] static extern long KosVideoStepBack(string path, long now, long least, out long frame);

    /// <summary>The step back seeks into the frame before the one shown, never nearer to now than the player acts on.</summary>
    [CutFact]
    public void OneFrameBackIsTheFrameBeforeWhereverTheClockIsInsideAFrame()
    {
        const long least = 162_000, frameLength = 333_333; // the clips have 30 frames a second
        foreach (var clip in new[] { Made.Value.Plain, Made.Value.Reordered })
            foreach (var start in new[] { 2.0, 2.01, 2.03 }) // at a frame's start, inside it, near its end
            {
                long now = Hns(start), shown = Hns(2.0); // the frame that starts at 2.0 lasts until 2.0333
                for (var step = 0; step < 12; step++)
                {
                    var target = KosVideoStepBack(clip, now, least, out var frame);
                    Assert.InRange(shown - frame, frameLength, frameLength + 1); // exactly one frame back
                    Assert.InRange(target, frame, frame + frameLength - 1);      // the seek is inside that frame
                    Assert.True(now - target >= least, $"a seek of {now - target} would be ignored");
                    (now, shown) = (target, frame); // the player's clock reads the seek's target afterwards
                }
            }
        // at the first frame there is nothing before; a file that can't be read says so
        long first = long.MaxValue;
        for (long now = Hns(0.5); ;)
        {
            var target = KosVideoStepBack(Made.Value.Plain, now, least, out var frame);
            if (target < 0) break;
            Assert.True(frame < first);
            (now, first) = (target, frame);
        }
        Assert.InRange(first, 0, 3 * frameLength);
        Assert.Equal(-2, KosVideoStepBack(Made.Value.Plain + ".missing", 0, least, out _));
    }

    [CutFact]
    public void TheFastCutKeepsThePartThePlanSays()
    {
        foreach (var clip in new[] { Made.Value.Plain, Made.Value.Reordered })
        {
            File.Delete(_out);
            var plan = Keep(clip, 1.2, 2.3, exact: false);
            Assert.StartsWith("ok;", plan);
            long frames = Field(plan, "frames"), length = Field(plan, "end") - Field(plan, "start");
            // The marks are between key frames: the fast cut can't fall on them.
            Assert.NotEqual(33, frames);
            Assert.Equal($"ok;frames={frames};duration={length};sound=1", Edit(clip, 1, 1.2, 2.3, 0));
            var video = ReadBack(frames, sound: 1);
            // Copied, not encoded again: the frames that were key frames still are, and nothing else is.
            Assert.Equal((Field(plan, "until") - Field(plan, "first") + 14) / 15, Field(video, "keys"));
        }
    }

    [CutFact]
    public void TheFastCutRemovesAPartAndJoinsTheRest()
    {
        foreach (var clip in new[] { Made.Value.Plain, Made.Value.Reordered })
        {
            File.Delete(_out);
            var plan = Remove(clip, 1.0, 2.0, exact: false);
            Assert.StartsWith("ok\n", plan);
            var before = plan.Split('\n').Single(l => l.StartsWith("before:", StringComparison.Ordinal));
            var after = plan.Split('\n').Single(l => l.StartsWith("after:", StringComparison.Ordinal));
            long frames = Field(before, "frames") + Field(after, "frames");
            Assert.True(Field(before, "frames") > 0 && Field(after, "frames") > 0, plan);
            Assert.Equal($"ok;frames={frames};duration={Field(plan, "duration")};sound=1", Edit(clip, 2, 1.0, 2.0, 0));
            ReadBack(frames, sound: 1);
        }
    }

    [CutFact]
    public void TheExactCutFallsOnTheFramesAskedFor()
    {
        foreach (var clip in new[] { Made.Value.Plain, Made.Value.Reordered })
        {
            File.Delete(_out);
            // 1.2 s to 2.3 s at 30 frames a second: frames 36 to 68, about 1.1 s.
            var plan = Keep(clip, 1.2, 2.3, exact: true);
            Assert.Equal(33, Field(plan, "frames"));
            long length = Field(plan, "end") - Field(plan, "start");
            Assert.InRange(length, Hns(1.099), Hns(1.101));
            Assert.Equal($"ok;frames=33;duration={length};sound=1", Edit(clip, 1, 1.2, 2.3, Exact));
            ReadBack(33, sound: 1);
            File.Delete(_out);
            // Removing the same part leaves the 36 frames before it and the 21 after.
            Assert.Equal($"ok;frames=57;duration={Field(Remove(clip, 1.2, 2.3, exact: true), "duration")};sound=1", Edit(clip, 2, 1.2, 2.3, Exact));
            ReadBack(57, sound: 1);
        }
    }

    [CutFact]
    public void RemovingTheSoundLeavesTheVideoAsItWas()
    {
        var source = Assert.Single(Tracks(Inspect(Made.Value.Plain), "video"));
        var all = Text(KosVideoPlanKeep(Made.Value.Plain, 0, long.MaxValue, 0, _buffer, _buffer.Length));
        Assert.Equal(Frames, Field(all, "frames"));
        var whole = $"ok;frames={Frames};duration={Field(all, "end") - Field(all, "start")};sound=0";
        Assert.Equal(whole, Edit(Made.Value.Plain, 0, 0, 0, NoSound));
        var video = ReadBack(Frames, sound: 0);
        Assert.Equal(Field(source, "keys"), Field(video, "keys"));
        // Asking for the exact cut changes nothing when nothing is cut: the video is still copied.
        File.Delete(_out);
        Assert.Equal(whole, Edit(Made.Value.Plain, 0, 0, 0, NoSound | Exact));
        Assert.Equal(Field(source, "keys"), Field(ReadBack(Frames, sound: 0), "keys"));
        // With a cut, in the same pass.
        File.Delete(_out);
        var plan = Keep(Made.Value.Plain, 1.2, 2.3, exact: false);
        Assert.Equal($"ok;frames={Field(plan, "frames")};duration={Field(plan, "end") - Field(plan, "start")};sound=0", Edit(Made.Value.Plain, 1, 1.2, 2.3, NoSound));
        ReadBack(Field(plan, "frames"), sound: 0);
    }

    [CutFact]
    public void TheCheckAfterWritingRefusesAFileThatIsNotWhatWasPromised()
    {
        var answer = Edit(Made.Value.Plain, 1, 1.2, 2.3, 0);
        Assert.StartsWith("ok;", answer);
        uint frames = (uint)Field(answer, "frames");
        long length = Field(answer, "duration"), frame = Hns(1.0 / Fps);
        Assert.Equal(1, KosVideoCheckEdit(_out, frames, length, 1));
        // The same good file, with a writer that reported an error: never kept, whatever is on disk.
        Assert.Equal(0, KosVideoCheckFailedEdit(_out, frames, length, 1));
        // A frame more or less, a sound track more or less, or another length: not the file that was promised.
        Assert.Equal(0, KosVideoCheckEdit(_out, frames + 1, length, 1));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames - 1, length, 1));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames, length, 0));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames, length, 2));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames, length + 3 * frame, 1));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames, length - 3 * frame, 1));
        // A file as Windows' writer leaves it (its dates, its version: the test video itself) still has something to remove.
        var whole = Text(KosVideoPlanKeep(Made.Value.Plain, 0, long.MaxValue, 0, _buffer, _buffer.Length));
        Assert.Contains("\npatch=", Inspect(Made.Value.Plain));
        Assert.Equal(0, KosVideoCheckEdit(Made.Value.Plain, Frames, Field(whole, "end") - Field(whole, "start"), 1));
        // Not a video, and nothing at all.
        File.WriteAllText(_out, new string('x', 4096));
        Assert.Equal(0, KosVideoCheckEdit(_out, frames, length, 1));
        Assert.Equal(0, KosVideoCheckEdit(_out + ".missing", frames, length, 1));
    }

    [CutFact]
    public void ACanceledCutLeavesNoFile()
    {
        foreach (var flags in new[] { CancelHalfway, CancelHalfway | Exact })
        {
            Assert.Equal("error=canceled;plan=none;code=00000000", Edit(Made.Value.Plain, 1, 0.5, 2.5, flags));
            Assert.False(File.Exists(_out));
        }
    }

    [CutFact]
    public void AFileThatIsAlreadyThereIsNeverWrittenOver()
    {
        File.WriteAllText(_out, "mine");
        foreach (var flags in new[] { 0, Exact })
        {
            Assert.StartsWith("error=engine;", Edit(Made.Value.Plain, 1, 0.5, 2.5, flags));
            Assert.Equal("mine", File.ReadAllText(_out));
        }
    }

    [CutFact]
    public void ACutThePlanRefusesWritesNothing()
    {
        // Both marks between two key frames, nearer to the second: only the exact cut can do it.
        Assert.Equal("error=source;plan=too-short;code=00000000", Edit(Made.Value.Plain, 1, 0.8, 0.9, 0));
        Assert.False(File.Exists(_out));
        Assert.StartsWith("ok;frames=3;", Edit(Made.Value.Plain, 1, 0.8, 0.9, Exact));
        File.Delete(_out);
        // Not a video at all, and a file that isn't there.
        var other = _out + ".txt";
        File.WriteAllText(other, new string('x', 4096));
        try { Assert.Matches("^error=source;plan=(?!none)", Edit(other, 1, 0.5, 2.5, 0)); }
        finally { File.Delete(other); }
        Assert.False(File.Exists(_out));
        Assert.Equal("error=source;plan=unreadable;code=00000000", Edit(_out + ".missing", 0, 0, 0, NoSound));
        Assert.False(File.Exists(_out));
    }
}
