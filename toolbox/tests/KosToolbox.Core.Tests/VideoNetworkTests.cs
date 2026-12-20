using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video plays and edits local files only: does anything written inside a file make Windows' readers go to the network? (A
/// question of the security review of phase 23b, round 1.) A listener of the test's own on 127.0.0.1 counts every connection while
/// shell\bin\KosVideoCore.dll opens crafted files the way the app does (OpenProbe.cpp): through the player (Windows' Media Engine,
/// Player.cpp) and through the reader the cut uses, each given an open file. The files: an MP4 whose data reference names an
/// http:// address (a "url " entry that isn't the file itself), HLS playlists under .m3u8 and under .mp4, and a DASH manifest.
/// The control: the same DLL handed an http:// address the other way (never the app's) must be counted, so a count of zero means
/// something. On a PC nothing is skipped; only on CI, where a server image may lack Media Foundation, and the skip says why.
/// </summary>
public sealed class VideoNetworkTests(ITestOutputHelper output)
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static VideoNetworkTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoTestClip(string path, int width, int height, int fps, int frames, int gop, int bFrames, int sound);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoOpenProbe(string path, int how, int waitMs, char[] output, int length);

    const int Player = 0, Reader = 1, Address = 2;

    /// <summary>The listener and the files, made once.</summary>
    sealed class Setup
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "VideoNetworkTests-" + Guid.NewGuid().ToString("N"));
        public readonly TcpListener Listener = new(IPAddress.Loopback, 0);
        public int Port => ((IPEndPoint)Listener.LocalEndpoint).Port;
        int _count;
        public int Count => Volatile.Read(ref _count);
        public readonly List<string> Asked = [];
        /// <summary>0, or why this Windows couldn't write the test video.</summary>
        public readonly int Error;

        public Setup()
        {
            Directory.CreateDirectory(Folder);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Folder, true); } catch (IOException) { /* a file still open: it stays in the temp folder */ } };
            Listener.Start();
            // Threads of its own, not the pool: tests that block pool threads (on CI) held back the count and the answer, so a reader
            // that did connect timed out and was counted as never having come ("connections 0").
            new Thread(Serve) { IsBackground = true, Name = "VideoNetworkTests listener" }.Start();
            var plain = Path.Combine(Folder, "plain.mp4");
            Error = KosVideoTestClip(plain, 320, 180, 30, 30, 15, 0, 1);
            if (Error != 0) return;
            var home = $"http://127.0.0.1:{Port}";
            File.WriteAllBytes(Path.Combine(Folder, "reference.mp4"), Grown(File.ReadAllBytes(plain), home + "/reference-data.mp4"));
            File.WriteAllBytes(Path.Combine(Folder, "grown.mp4"), Grown(File.ReadAllBytes(plain), null));
            var media = $"#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:2\n#EXT-X-MEDIA-SEQUENCE:0\n#EXTINF:1.0,\n{home}/segment0.ts\n#EXT-X-ENDLIST\n";
            File.WriteAllText(Path.Combine(Folder, "media.m3u8"), media);
            File.WriteAllText(Path.Combine(Folder, "media-as.mp4"), media);
            File.WriteAllText(Path.Combine(Folder, "master.m3u8"), $"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=200000,RESOLUTION=320x180\n{home}/variant.m3u8\n");
            File.WriteAllText(Path.Combine(Folder, "manifest.mpd"),
                "<?xml version=\"1.0\"?>\n<MPD xmlns=\"urn:mpeg:dash:schema:mpd:2011\" type=\"static\" mediaPresentationDuration=\"PT1S\" minBufferTime=\"PT1S\" " +
                "profiles=\"urn:mpeg:dash:profile:isoff-on-demand:2011\"><Period><AdaptationSet mimeType=\"video/mp4\"><Representation id=\"1\" bandwidth=\"200000\" " +
                $"codecs=\"avc1.42c01e\" width=\"320\" height=\"180\"><BaseURL>{home}/dash.mp4</BaseURL><SegmentBase indexRange=\"0-999\"/></Representation>" +
                "</AdaptationSet></Period></MPD>\n");
        }

        /// <summary>Counts each connection, keeps the first line it sends, answers 404 and closes.</summary>
        void Serve()
        {
            while (true)
            {
                TcpClient client;
                try { client = Listener.AcceptTcpClient(); }
                catch (Exception e) when (e is ObjectDisposedException or SocketException) { return; } // the listener was stopped: the test process ends
                Interlocked.Increment(ref _count);
                new Thread(() =>
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        stream.ReadTimeout = 2000;
                        var buffer = new byte[2048];
                        int n;
                        try { n = stream.Read(buffer); }
                        catch (IOException) { n = 0; } // it sent nothing: counted all the same
                        lock (Asked) Asked.Add(n > 0 ? Encoding.ASCII.GetString(buffer, 0, n).Split('\n')[0].Trim() : "(nothing sent)");
                        var answer = "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
                        try { stream.Write(answer); }
                        catch (IOException) { /* it closed first: nothing to answer */ }
                    }
                }) { IsBackground = true }.Start();
            }
        }
    }
    static readonly Lazy<Setup> Made = new(() => new Setup());

    sealed class NetworkTheoryAttribute : TheoryAttribute
    {
        public NetworkTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("CI") is null) return; // on a PC nothing is skipped
            try
            {
                if (Made.Value.Error != 0) Skip = $"This runner's Windows can't write the test video (0x{Made.Value.Error:X8}): no Media Foundation or no H.264 encoder.";
            }
            catch (Exception) { /* the DLL is missing: no skip, the test runs and says so */ }
        }
    }

    (int Result, string Text) Probe(string path, int how)
    {
        var buffer = new char[64];
        // A probe ends as soon as a frame, a sample or an error comes: the wait only bounds a stuck one. On the CI runner (no GPU) the
        // player's first frame took 2.1-3.7 s in a quiet run and past 5 s beside the busy tests.
        var result = KosVideoOpenProbe(path, how, 30_000, buffer, buffer.Length);
        return (result, new string(buffer, 0, Math.Max(0, Array.IndexOf(buffer, '\0'))));
    }

    /// <summary>The connections counted while a probe ran, after a short wait for late ones.</summary>
    (int Result, string Text, int Connections) Watched(string path, int how)
    {
        var s = Made.Value;
        Assert.True(s.Error == 0, $"Windows couldn't write the test video: 0x{s.Error:X8}");
        var before = s.Count;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (result, text) = Probe(path, how);
        output.WriteLine($"ZZ probe {clock.ElapsedMilliseconds} ms");
        ZzTracker.Write($"VIDEO {Path.GetFileName(path)} how {how}: {result} {text} in {clock.ElapsedMilliseconds} ms");
        Thread.Sleep(500);
        var connections = s.Count - before;
        string asked;
        lock (s.Asked) asked = string.Join(" | ", s.Asked);
        output.WriteLine($"{Path.GetFileName(path)}, {(how == Player ? "player" : how == Reader ? "reader" : "address")}: {result} ({text}), connections {connections}; asked so far: {asked}");
        return (result, text, connections);
    }

    [NetworkTheory]
    [InlineData("reference.mp4", Player)]
    [InlineData("reference.mp4", Reader)]
    [InlineData("media.m3u8", Player)]
    [InlineData("media.m3u8", Reader)]
    [InlineData("media-as.mp4", Player)]
    [InlineData("media-as.mp4", Reader)]
    [InlineData("master.m3u8", Player)]
    [InlineData("master.m3u8", Reader)]
    [InlineData("manifest.mpd", Player)]
    [InlineData("manifest.mpd", Reader)]
    public void NothingInAFileMakesItGoToTheNetwork(string name, int how)
    {
        var (_, _, connections) = Watched(Path.Combine(Made.Value.Folder, name), how);
        Assert.Equal(0, connections);
    }

    /// <summary>
    /// The controls: the listener does see Windows' readers when they do go to it; the plain video plays both ways, and so does one
    /// grown the way reference.mp4 is (the same boxes, the same chunk offsets) with a "free" box instead of the address, so what
    /// refuses reference.mp4 is its reference and not the rewriting.
    /// </summary>
    [NetworkTheory]
    [InlineData(Player)]
    [InlineData(Reader)]
    public void TheControls(int how)
    {
        foreach (var name in new[] { "plain.mp4", "grown.mp4" })
        {
            var (result, text, _) = Watched(Path.Combine(Made.Value.Folder, name), how);
            Assert.Equal((name, 1, "ok"), (name, result, text));
        }
        var (_, _, connections) = Watched($"http://127.0.0.1:{Made.Value.Port}/control-{how}.mp4", Address);
        Assert.True(connections > 0, "the reader given an http:// address didn't reach the listener: a count of zero elsewhere would mean nothing");
    }

    /// <summary>
    /// An MP4 whose every data reference is an address ("url " with that address, not flag 1, "in this file"); url null: each dinf
    /// gets a "free" box instead. The boxes from the moov down grow, and so do the chunk offsets when the moov comes before the media.
    /// </summary>
    static byte[] Grown(byte[] mp4, string? url)
    {
        var grown = Rewrite(mp4, url, 0).Length - mp4.Length;
        var moov = Find(mp4, "moov");
        var mdat = Find(mp4, "mdat");
        return Rewrite(mp4, url, moov >= 0 && mdat >= 0 && moov < mdat ? grown : 0);
    }

    static int Find(byte[] data, string type)
    {
        for (var at = 0; at + 8 <= data.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));
            if (Encoding.ASCII.GetString(data, at + 4, 4) == type) return at;
            if (size < 8) return -1;
            at += size;
        }
        return -1;
    }

    static readonly byte[] Free = [0, 0, 0, 72, (byte)'f', (byte)'r', (byte)'e', (byte)'e', .. new byte[64]];

    static byte[] Rewrite(ReadOnlySpan<byte> boxes, string? url, int shift)
    {
        var result = new List<byte>();
        for (var at = 0; at + 8 <= boxes.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(boxes[at..]);
            Assert.InRange(size, 8, boxes.Length - at); // the test video has no 64-bit sizes
            var type = Encoding.ASCII.GetString(boxes.Slice(at + 4, 4));
            var body = boxes.Slice(at + 8, size - 8);
            byte[] fresh = type switch
            {
                "moov" or "trak" or "mdia" or "minf" => Rewrite(body, url, shift),
                "dinf" => [.. Rewrite(body, url, shift), .. (url is null ? Free : [])],
                "dref" => [.. body[..8], .. Rewrite(body[8..], url, shift)],
                "url " when url is not null => [0, 0, 0, 0, .. Encoding.UTF8.GetBytes(url), 0],
                "stco" => Shifted(body, shift),
                _ => body.ToArray(),
            };
            var header = new byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(header, (uint)(8 + fresh.Length));
            Encoding.ASCII.GetBytes(type, header.AsSpan(4));
            result.AddRange(header);
            result.AddRange(fresh);
            at += size;
        }
        return [.. result];
    }

    static byte[] Shifted(ReadOnlySpan<byte> stco, int shift)
    {
        var copy = stco.ToArray();
        var count = (int)BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var at = 8 + i * 4;
            BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(at), BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(at)) + (uint)shift);
        }
        return copy;
    }
}
