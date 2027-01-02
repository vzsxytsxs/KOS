using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Replay's own logic (shell\replay\ReplayCore.cpp: the command line, the video and audio rings, the audio timeline, the MP4's
/// parameter sets, the clip names and the folder limit), through shell\bin\KosReplayCore.dll, built by shell\build.cmd from the same
/// source as KosReplay.exe (CI builds it before the tests). A missing DLL fails: it is never skipped. Also the engine's command line for
/// it (<see cref="ReplayHost.Arguments"/>) read back by that parser, so the two can't drift apart.
/// </summary>
public sealed class ReplayCoreTests
{
    static readonly string Dll = FindDll();

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "replay", "ReplayCore.cpp"))) return Path.Combine(dir.FullName, "shell", "bin", "KosReplayCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static ReplayCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosReplayCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosReplayParse(string commandLine, char[] output, int length);
    [DllImport(D)] static extern IntPtr KosReplayRingNew(long windowHns, long maxBytes);
    [DllImport(D)] static extern void KosReplayRingPush(IntPtr ring, long pts, long duration, int key, int bytes);
    [DllImport(D)] static extern int KosReplayRingSnapshot(IntPtr ring, out long firstPts, out long end, out int firstKey);
    [DllImport(D)] static extern long KosReplayRingBytes(IntPtr ring);
    [DllImport(D)] static extern void KosReplayRingFree(IntPtr ring);
    [DllImport(D)] static extern IntPtr KosReplayAudioNew(long capacityFrames);
    [DllImport(D)] static extern void KosReplayAudioAppend(IntPtr ring, short[] samples, long frames);
    [DllImport(D)] static extern void KosReplayAudioCopy(IntPtr ring, long from, long to, short[] output);
    [DllImport(D)] static extern long KosReplayAudioBegin(IntPtr ring);
    [DllImport(D)] static extern void KosReplayAudioFree(IntPtr ring);
    [DllImport(D)] static extern void KosReplayPlace(long expected, long at, long count, long tolerance, out long silence, out long skip);
    [DllImport(D)] static extern long KosReplayFrameAt(long hns);
    [DllImport(D)] static extern long KosReplayHnsSince(long counter, long start, long frequency);
    [DllImport(D)] static extern void KosReplayToPcm16(float[] input, short[] output, int count);
    [DllImport(D)] static extern int KosReplayParameterSets(byte[] data, int size, int hevc, byte[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosReplayClipName(int y, int mo, int d, int h, int mi, int s, string? label, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosReplayIsClipName(string name);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosReplayToDelete(string names, ulong[] bytes, ulong[] times, ulong limit, string keep, char[] output, int length);

    static string Parse(string line)
    {
        var buffer = new char[4096];
        var n = KosReplayParse(line, buffer, buffer.Length);
        Assert.True(n >= 0);
        return new string(buffer, 0, n);
    }

    const string Pipes = " --pipe-in KOS-replay-aa-in --pipe-out KOS-replay-aa-out";
    const long Second = 10_000_000;

    [Fact]
    public void TheEnginesCommandLineIsReadBackAsMeant()
    {
        var s = new ReplaySettings
        {
            Enabled = true, Height = 720, Fps = 120, Codec = "hevc", Quality = ReplayQuality.Custom, Kbps = 30_000, Seconds = 90, Audio = ReplayAudio.Apps,
            Apps = ["Game One.exe", "voice.exe"], Mic = "{0.0.1.00000000}.{3680b14f-8e2a-4488-a630-68efc715f3fe}", OutVolume = 150, MicVolume = 40,
            SeparateTracks = true, Folder = @"D:\My Clips", FolderLimitGb = 3,
        };
        Assert.Equal(@"ok;monitor;fps=120;height=720;codec=hevc;kbps=30000;seconds=90;audio=apps;apps=Game One.exe|voice.exe;mic={0.0.1.00000000}.{3680b14f-8e2a-4488-a630-68efc715f3fe};out=150;micvol=40;split=1;folder=D:\My Clips;maxmb=3072",
            Parse(ReplayHost.Arguments(s, 1440, IntPtr.Zero, "KOS-replay-aa-in", "KOS-replay-aa-out")));
        // Only the game: its window; the defaults otherwise (no microphone, the whole sound, one track).
        var d = new ReplaySettings { OnlyGame = true, Folder = @"E:\" };
        Assert.Equal(@"ok;window=1234;fps=60;height=1080;codec=h264;kbps=14930;seconds=60;audio=system;apps=;mic=;out=100;micvol=100;split=0;folder=E:\;maxmb=10240",
            Parse(ReplayHost.Arguments(d, 1080, 1234, "KOS-replay-aa-in", "KOS-replay-aa-out")));
        // Only the game, but no game window in front: the monitor.
        Assert.StartsWith("ok;monitor;", Parse(ReplayHost.Arguments(d, 1080, IntPtr.Zero, "KOS-replay-aa-in", "KOS-replay-aa-out")));
        // Trailing backslashes, one or more, come back as they are and leave the closing quote (and what follows) alone.
        foreach (var folder in new[] { @"D:\", @"D:\Clips\", @"D:\Clips\\", @"D:\Clips\\\" })
            Assert.EndsWith($";folder={folder};maxmb=10240", Parse(ReplayHost.Arguments(new ReplaySettings { Folder = folder }, 1080, IntPtr.Zero, "KOS-replay-aa-in", "KOS-replay-aa-out")));
    }

    [Theory]
    [InlineData("--monitor --fps 50 --folder C:\\Clips" + Pipes, "--fps")]
    [InlineData("--monitor --height 900 --folder C:\\Clips" + Pipes, "--height")]
    [InlineData("--monitor --codec vp9 --folder C:\\Clips" + Pipes, "--codec")]
    [InlineData("--monitor --kbps 999 --folder C:\\Clips" + Pipes, "--kbps")]
    [InlineData("--monitor --seconds 301 --folder C:\\Clips" + Pipes, "--seconds")]
    [InlineData("--monitor --seconds 300 --kbps 50000 --folder C:\\Clips" + Pipes, "memory")]
    [InlineData("--monitor --folder \\\\server\\share" + Pipes, "--folder")]
    [InlineData("--monitor --folder C:\\a\\..\\b" + Pipes, "--folder")]
    [InlineData("--monitor --folder Clips" + Pipes, "--folder")]
    [InlineData("--monitor --audio apps --folder C:\\Clips" + Pipes, "--apps")]
    [InlineData("--monitor --audio apps --apps \"a.exe|..\\b.exe\" --folder C:\\Clips" + Pipes, "--apps")]
    [InlineData("--monitor --apps a.exe --folder C:\\Clips" + Pipes, "--apps")]
    [InlineData("--monitor --mic \"x y\" --folder C:\\Clips" + Pipes, "--mic")]
    [InlineData("--monitor --out-volume 201 --folder C:\\Clips" + Pipes, "--out-volume")]
    [InlineData("--monitor --window 5 --folder C:\\Clips" + Pipes, "--monitor or --window")]
    [InlineData("--folder C:\\Clips" + Pipes, "--monitor or --window")]
    [InlineData("--monitor --pipe-in a/b --folder C:\\Clips", "--pipe-in")]
    [InlineData("--monitor --folder C:\\Clips", "--pipe-in")]
    [InlineData("--monitor --unknown" + Pipes, "Unknown")]
    public void AnythingOutsideTheLimitsIsRefused(string line, string says)
    {
        var r = Parse(line);
        Assert.StartsWith("error;", r);
        Assert.Contains(says, r);
    }

    [Fact]
    public void TheProbeNeedsNothingElse() => Assert.StartsWith("ok;", Parse("--probe"));

    [Fact]
    public void TheVideoRingKeepsTheWindowFromAKeyFrame()
    {
        var ring = KosReplayRingNew(10 * Second, long.MaxValue);
        try
        {
            // 25 FPS, a key frame every second, 25 s of video, after two frames that came before any key frame.
            const long frame = Second / 25;
            KosReplayRingPush(ring, -2 * frame, frame, 0, 100);
            KosReplayRingPush(ring, -frame, frame, 0, 100);
            for (var i = 0; i < 25 * 25; i++) KosReplayRingPush(ring, i * frame, frame, i % 25 == 0 ? 1 : 0, 1000);
            var count = KosReplayRingSnapshot(ring, out var first, out var end, out var key);
            Assert.Equal(1, key);
            Assert.Equal(25 * Second, end); // ends with the last frame
            // At least the window, and less than a group of pictures more: from the key frame at 15 s.
            Assert.Equal(15 * Second, first);
            Assert.Equal(10 * 25, count);
            Assert.Equal(10 * 25 * 1000, KosReplayRingBytes(ring)); // what left is no longer counted
        }
        finally { KosReplayRingFree(ring); }
    }

    [Fact]
    public void TheVideoRingDropsWholeGroupsWhenOverItsBytes()
    {
        var ring = KosReplayRingNew(60 * Second, 50_000);
        try
        {
            for (var i = 0; i < 300; i++) KosReplayRingPush(ring, i * Second / 30, Second / 30, i % 30 == 0 ? 1 : 0, 1000);
            var count = KosReplayRingSnapshot(ring, out var first, out _, out var key);
            Assert.Equal(1, key);
            Assert.True(KosReplayRingBytes(ring) <= 50_000 + 30 * 1000); // over by at most the group being written
            Assert.Equal(0, first / (Second / 30) % 30); // still starts at a key frame
            Assert.True(count >= 30);
        }
        finally { KosReplayRingFree(ring); }
    }

    [Fact]
    public void TheAudioRingKeepsTheLastFramesAndCopiesSilenceOutsideThem()
    {
        var ring = KosReplayAudioNew(4);
        try
        {
            KosReplayAudioAppend(ring, [1, -1, 2, -2, 3, -3], 3);
            KosReplayAudioAppend(ring, [4, -4, 5, -5, 6, -6], 3); // 6 frames into 4: frames 0 and 1 are gone
            Assert.Equal(2, KosReplayAudioBegin(ring));
            var out1 = new short[7 * 2];
            KosReplayAudioCopy(ring, 1, 8, out1);
            Assert.Equal(new short[] { 0, 0, 3, -3, 4, -4, 5, -5, 6, -6, 0, 0, 0, 0 }, out1);
        }
        finally { KosReplayAudioFree(ring); }
    }

    [Theory]
    [InlineData(1000, 1010, 480, 960, 0, 0)]     // 10 ms late: jitter, it just follows
    [InlineData(1000, 1000 - 900, 480, 960, 0, 0)]
    [InlineData(1000, 5800, 480, 960, 4800, 0)]  // 100 ms gap (nothing played): silence first
    [InlineData(1000, 0, 480, 960, 0, 480)]      // its clock ran ahead by 1000 frames: the whole packet overlaps
    [InlineData(1000, 500, 480, 300, 0, 480)]
    [InlineData(1000, 800, 480, 100, 0, 200)]    // partly
    public void AnAudioPacketGoesWhereItsTimeSays(long expected, long at, long count, long tolerance, long silence, long skip)
    {
        KosReplayPlace(expected, at, count, tolerance, out var s, out var k);
        Assert.Equal((silence, skip), (s, k));
    }

    [Fact]
    public void TimesConvertWithoutDriftOrOverflow()
    {
        Assert.Equal(48_000, KosReplayFrameAt(Second));
        Assert.Equal(0, KosReplayFrameAt(-5));
        Assert.Equal(47_999, KosReplayFrameAt(Second - 200)); // rounded down
        Assert.Equal(48_000L * 86_400 * 365, KosReplayFrameAt(Second * 86_400 * 365)); // a year: no overflow
        Assert.Equal(Second, KosReplayHnsSince(13_000_000, 3_000_000, 10_000_000));
        Assert.Equal(Second / 2, KosReplayHnsSince(5_000_000 + 1_500_000_000_000_000, 1_500_000_000_000_000, 10_000_000)); // a counter years in
        Assert.Equal(0, KosReplayHnsSince(5, 10, 10_000_000)); // before the start
    }

    [Fact]
    public void SamplesAreClippedTo16Bits()
    {
        var output = new short[5];
        KosReplayToPcm16([0f, 1f, -1f, 2.5f, -0.5f], output, 5);
        Assert.Equal(new short[] { 0, 32767, -32767, 32767, -16384 }, output);
    }

    [Fact]
    public void TheParameterSetsComeOutOfAKeyFrame()
    {
        // H.264: AUD (9), SPS (7), PPS (8), IDR (5): only SPS and PPS, each with a 4-byte start code.
        byte[] h264 = [0, 0, 0, 1, 0x09, 0xF0, 0, 0, 0, 1, 0x67, 0x64, 0x00, 0x28, 0, 0, 1, 0x68, 0xEE, 0x3C, 0x80, 0, 0, 0, 1, 0x65, 0x88, 0x84];
        var output = new byte[64];
        var n = KosReplayParameterSets(h264, h264.Length, 0, output, output.Length);
        Assert.Equal(new byte[] { 0, 0, 0, 1, 0x67, 0x64, 0x00, 0x28, 0, 0, 0, 1, 0x68, 0xEE, 0x3C, 0x80 }, output[..n]);
        // HEVC: VPS (32), SPS (33), PPS (34), IDR_W_RADL (19).
        byte[] hevc = [0, 0, 0, 1, 0x40, 0x01, 0x0C, 0, 0, 0, 1, 0x42, 0x01, 0x01, 0, 0, 0, 1, 0x44, 0x01, 0xC1, 0, 0, 0, 1, 0x26, 0x01, 0xAF];
        n = KosReplayParameterSets(hevc, hevc.Length, 1, output, output.Length);
        Assert.Equal(new byte[] { 0, 0, 0, 1, 0x40, 0x01, 0x0C, 0, 0, 0, 1, 0x42, 0x01, 0x01, 0, 0, 0, 1, 0x44, 0x01, 0xC1 }, output[..n]);
        Assert.Equal(0, KosReplayParameterSets([0, 0, 1, 0x65, 1, 2], 6, 0, output, output.Length)); // a frame without them
    }

    [Fact]
    public void ClipNamesAndOnlyThemAreTheProgramsOwn()
    {
        var buffer = new char[64];
        string Name(string? label) => new(buffer, 0, KosReplayClipName(2026, 12, 8, 7, 4, 5, label, buffer, buffer.Length));
        Assert.Equal("KOS Replay 2026-12-08 07-04-05.mp4", Name(null));
        // An automatic clip's label is in the name, counts for the folder's limit, and is the engine's own pattern (AutoClipName).
        foreach (var label in new[] { "CS2 3 kills", "CS2 12 abates", "LoL 5 kills win", "LoL vitória", "CS2 win" })
        {
            Assert.Equal($"KOS Replay 2026-12-08 07-04-05 {label}.mp4", Name(label));
            Assert.True(AutoClipName.IsAuto(Name(label)));
            Assert.Equal(1, KosReplayIsClipName($"KOS Replay 2026-12-08 07-04-05 {label} (2).mp4"));
        }
        foreach (var label in new[] { "..\\x", "CS2", "CS2 best", "CS2 3 kills best", "Dota 3 kills", "CS2 123 kills" })
        {
            Assert.Equal("KOS Replay 2026-12-08 07-04-05.mp4", Name(label)); // no such label: left out, never a path
            Assert.Equal(0, KosReplayIsClipName($"KOS Replay 2026-12-08 07-04-05 {label}.mp4")); // a name the user gave: never deleted
        }
        Assert.Equal(1, KosReplayIsClipName("KOS Replay 2026-12-08 07-04-05.mp4"));
        Assert.Equal(1, KosReplayIsClipName("KOS Replay 2026-12-08 07-04-05 (2).mp4"));
        foreach (var other in new[] { "KOS Replay 2026-12-08 07-04-05.mp4.part", "KOS Replay 2026-12-08 07-04-05 (x).mp4", "KOS Replay holiday.mp4",
                     "kos replay 2026-12-08 07-04-05.mp4", "KOS Replay 2026-12-08 07-04-05 copy.mp4", "KOS Replay 2026-12-08 07-04-05 x12y.mp4", "KOS Replay 2026-12-08 07-04-05 (12.mp4", "My clip.mp4", "KOS Replay 2026-12-08 07:04:05.mp4" })
            Assert.Equal(0, KosReplayIsClipName(other));
    }

    [Fact]
    public void OverTheLimitTheOldestClipsGoAndNeverAnyOtherFile()
    {
        const ulong Mb = 1024 * 1024;
        string[] names = ["KOS Replay 2026-12-01 10-00-00.mp4", "my video.mp4", "KOS Replay 2026-12-02 10-00-00.mp4", "KOS Replay 2026-12-03 10-00-00.mp4", "KOS Replay 2026-12-04 10-00-00.mp4"];
        ulong[] bytes = [300 * Mb, 900 * Mb, 300 * Mb, 300 * Mb, 300 * Mb];
        ulong[] times = [1, 0, 2, 3, 4]; // "my video" is the oldest file, but not a clip
        var output = new char[1024];
        var n = KosReplayToDelete(string.Join('|', names), bytes, times, 700 * Mb, names[4], output, output.Length); // the clips hold 1200 MB
        Assert.Equal("KOS Replay 2026-12-01 10-00-00.mp4|KOS Replay 2026-12-02 10-00-00.mp4", new string(output, 0, n)); // "my video" neither counts nor goes
        // The clip just saved stays even when it alone is over the limit.
        n = KosReplayToDelete(names[4], [5000 * Mb], [9], 1000 * Mb, names[4], output, output.Length);
        Assert.Equal("", new string(output, 0, n));
        // An automatic clip goes before any the user asked for, however new it is; with none left, the oldest of the others go.
        string[] mixed = ["KOS Replay 2026-12-01 10-00-00.mp4", "KOS Replay 2026-12-02 10-00-00 CS2 3 kills.mp4", "KOS Replay 2026-12-03 10-00-00.mp4", "KOS Replay 2026-12-04 10-00-00 LoL win (2).mp4"];
        ulong[] sizes = [300 * Mb, 300 * Mb, 300 * Mb, 300 * Mb], order = [1, 2, 3, 4];
        n = KosReplayToDelete(string.Join('|', mixed), sizes, order, 600 * Mb, "", output, output.Length);
        Assert.Equal($"{mixed[1]}|{mixed[3]}", new string(output, 0, n));
        n = KosReplayToDelete(string.Join('|', mixed), sizes, order, 300 * Mb, "", output, output.Length);
        Assert.Equal($"{mixed[1]}|{mixed[3]}|{mixed[0]}", new string(output, 0, n));
        // For an automatic clip just saved, none the user asked for goes, even with the folder over its limit; for one asked for, the oldest does.
        n = KosReplayToDelete(string.Join('|', mixed), sizes, order, 100 * Mb, mixed[3], output, output.Length);
        Assert.Equal(mixed[1], new string(output, 0, n));
        n = KosReplayToDelete(string.Join('|', mixed), sizes, order, 300 * Mb, mixed[2], output, output.Length);
        Assert.Equal($"{mixed[1]}|{mixed[3]}|{mixed[0]}", new string(output, 0, n));
        // Under the limit: nothing.
        n = KosReplayToDelete(string.Join('|', names), bytes, times, 1200 * Mb, names[4], output, output.Length);
        Assert.Equal(0, n);
    }
}
