using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The instant replay's settings, when KosReplay.exe runs, its lines and the probe (governor/README.md, Instant replay).</summary>
public sealed class ReplaySettingsTests
{
    static GovernorConfig With(Action<ReplaySettings> change)
    {
        var c = new GovernorConfig();
        change(c.Replay);
        return c;
    }

    static List<string> Problems(Action<ReplaySettings> change) => ReplaySettings.Problems(With(change)).Concat(Hotkeys.Problems(With(change))).ToList();

    [Fact]
    public void TheDefaultsAreOffWithoutAMicrophoneAndValid()
    {
        var d = new ReplaySettings();
        Assert.False(d.Enabled);
        Assert.Null(d.Mic);
        Assert.Equal((ReplayWhen.Gamemode, 1080, 60, "h264", 60), (d.When, d.Height, d.Fps, d.Codec, d.Seconds));
        Assert.Empty(ReplaySettings.Problems(new GovernorConfig()));
        Assert.Empty(Hotkeys.Problems(new GovernorConfig()));
        Assert.Empty(Validation.Problems(new GovernorConfig(), CpuTopology.Current));
    }

    [Fact]
    public void TheResolvedFolderIsNotSavedInTheConfiguration()
    {
        // FolderPath is the folder in use (Videos\KOS Replays when none is chosen); only the user's own choice, Folder, is saved.
        var json = System.Text.Json.JsonSerializer.Serialize(With(r => r.Folder = @"D:\Clips"), GovernorJson.Default.GovernorConfig);
        Assert.Contains("\"Folder\"", json);
        Assert.DoesNotContain("FolderPath", json);
    }

    [Theory]
    [InlineData("height", "resolution")]
    [InlineData("fps", "frame rate")]
    [InlineData("codec", "codec")]
    [InlineData("short", "clip length")]
    [InlineData("long", "clip length")]
    [InlineData("kbps", "bitrate")]
    [InlineData("memory", "too much memory")]
    [InlineData("volume", "volumes")]
    [InlineData("mic", "microphone")]
    [InlineData("app", "programs")]
    [InlineData("noapps", "Choose the programs")]
    [InlineData("folder", "clip folder")]
    [InlineData("limit", "limit")]
    [InlineData("savekey", "save clip hotkey")]
    [InlineData("samekey", "same as the gamemode hotkey")]
    [InlineData("when", "Unknown")]
    public void EachSettingOutsideItsLimitsIsSaid(string what, string says)
    {
        var problems = Problems(r =>
        {
            switch (what)
            {
                case "height": r.Height = 900; break;
                case "fps": r.Fps = 144; break;
                case "codec": r.Codec = "vp9"; break;
                case "short": r.Seconds = 14; break;
                case "long": r.Seconds = 301; break;
                case "kbps": (r.Quality, r.Kbps) = (ReplayQuality.Custom, 999); break;
                case "memory": (r.Quality, r.Kbps, r.Seconds) = (ReplayQuality.Custom, 50_000, 300); break;
                case "volume": r.MicVolume = 201; break;
                case "mic": r.Mic = "x\\y"; break;
                case "app": r.Apps = ["..\\game.exe"]; break;
                case "noapps": r.Audio = ReplayAudio.Apps; break;
                case "folder": r.Folder = "\\\\server\\clips"; break;
                case "limit": r.FolderLimitGb = -1; break;
                case "savekey": r.SaveHotkey = new Hotkey { Modifiers = 0, Key = 0x52 }; break; // a plain R in every program
                case "samekey": r.SaveHotkey = new Hotkey(); break; // Ctrl+Alt+G
                case "when": r.When = (ReplayWhen)7; break;
            }
        });
        Assert.Contains(problems, p => p.Contains(says, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void APresetsBitrateFollowsThePictureAndNeverPassesTheMemoryBudget()
    {
        Assert.Equal(14_930, ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 1080, 60, "h264", 60));
        Assert.Equal(9_953, ReplaySettings.EffectiveKbps(ReplayQuality.Medium, 0, 1080, 60, "h264", 60));
        Assert.Equal(9_704, ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 1080, 60, "hevc", 60)); // about two thirds
        Assert.Equal(1_000, ReplaySettings.EffectiveKbps(ReplayQuality.Low, 0, 144, 30, "h264", 60));    // never under the floor
        // 4K 120 FPS for 5 minutes would need ~120 Mbit/s: held to what 1.5 GB of memory holds for 300 s.
        Assert.Equal(ReplaySettings.BudgetKbps(300), ReplaySettings.EffectiveKbps(ReplayQuality.High, 0, 2160, 120, "h264", 300));
        Assert.True((long)ReplaySettings.BudgetKbps(300) * 1000 / 8 * 300 <= ReplaySettings.MaxVideoBytes);
        Assert.Equal(42_000, ReplaySettings.EffectiveKbps(ReplayQuality.Custom, 42_000, 1080, 60, "h264", 60)); // custom: the user's own
    }

    [Theory]
    [InlineData(false, ReplayWhen.Always, true, null, false)]  // off: never
    [InlineData(true, ReplayWhen.Gamemode, false, null, false)] // waits for gamemode
    [InlineData(true, ReplayWhen.Gamemode, true, null, true)]
    [InlineData(true, ReplayWhen.Always, false, null, true)]
    [InlineData(true, ReplayWhen.Gamemode, true, false, false)] // this game is left out
    [InlineData(true, ReplayWhen.Always, true, false, false)]
    [InlineData(true, ReplayWhen.Always, false, false, true)]   // the left-out game only counts while it holds gamemode
    [InlineData(true, ReplayWhen.Gamemode, true, true, true)]
    [InlineData(false, ReplayWhen.Gamemode, true, true, true)]  // this game's own "on": also with the replay off
    [InlineData(false, ReplayWhen.Always, false, true, false)]  // ... only while it holds gamemode
    public void ItRunsOnlyWhenWanted(bool enabled, ReplayWhen when, bool gamemode, bool? game, bool wanted) =>
        Assert.Equal(wanted, ReplayHost.Wanted(new ReplaySettings { Enabled = enabled, When = when }, gamemode, game is null ? null : new PerGameSettings { Name = "cs2", Replay = game }));

    [Fact]
    public void AnOlderConfigGetsTheReplayAndItsKeysMoveAsideFromTakenOnes()
    {
        var c = new GovernorConfig { Replay = null!, Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 } }; // gamemode on Ctrl+Shift+F10
        ReplaySettings.Migrate(c);
        Assert.NotNull(c.Replay);
        Assert.False(c.Replay.Enabled);
        Assert.False(ScreenshotSettings.Same(c.Replay.SaveHotkey, c.Hotkey)); // the gamemode key stays the user's
        Assert.Empty(Hotkeys.Problems(c));
        Assert.Empty(ReplaySettings.Problems(c));
        // A file that left out parts (hand-edited).
        var partial = new GovernorConfig();
        partial.Replay.Apps = null!;
        partial.Replay.SaveHotkey = null!;
        ReplaySettings.Migrate(partial);
        Assert.NotNull(partial.Replay.Apps);
        Assert.True(ScreenshotSettings.Same(new ReplaySettings().SaveHotkey, partial.Replay.SaveHotkey));
    }

    [Fact]
    public void ThePerGameChoiceIsKeptWhenKosGovernorsDialogSavesTheGame()
    {
        var panel = new PerGameSettings { Name = "cs2", Replay = false };
        var dialog = new PerGameSettings { Name = "cs2", Profile = "Competitive" };
        dialog.KeepPanelSettings(panel);
        Assert.False(dialog.Replay);
        Assert.False(new PerGameSettings { Name = "cs2", Replay = false }.IsEmpty); // a replay-only entry is kept
    }

    [Theory]
    [InlineData("ready h264 1920x1080 60\tNVIDIA H.264 Encoder MFT", "ready", "h264 1920x1080 60", "NVIDIA H.264 Encoder MFT")]
    [InlineData("saved 60.0\tD:\\Clips\\KOS Replay 2026-12-08 07-04-05.mp4", "saved", "60.0", "D:\\Clips\\KOS Replay 2026-12-08 07-04-05.mp4")]
    [InlineData("unavailable no-encoder\tThis GPU has no hardware video encoder.", "unavailable", "no-encoder", "This GPU has no hardware video encoder.")]
    [InlineData("end", "end", "", "")]
    [InlineData("app My Game.exe", "app", "My Game.exe", "")]
    public void KosReplaysLinesAreRead(string line, string kind, string code, string text) => Assert.Equal((kind, code, text), ReplayHost.ParseLine(line));

    /// <summary>A pipe nobody reads: a write waits until the pipe breaks (here: until the stuck callback breaks it).</summary>
    sealed class UnreadPipe : Stream
    {
        readonly ManualResetEventSlim _broken = new();
        public readonly ManualResetEventSlim Entered = new();
        public int Writer;
        public bool WriterPooled;
        public void Break() => _broken.Set();
        public override void Write(byte[] buffer, int offset, int count)
        {
            (Writer, WriterPooled) = (Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread);
            Entered.Set();
            _broken.Wait();
            throw new IOException("Pipe is broken.");
        }
        public override void Flush() { }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => 0;
        public override long Position { get => 0; set { } }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
    }

    [Fact]
    public void AKosReplayThatStopsReadingIsEndedInsteadOfWaitedOn()
    {
        var pipe = new UnreadPipe();
        var stuck = 0;
        var sent = true;
        var caller = new Thread(() => sent = ReplayHost.Send(pipe, "save", TimeSpan.FromMilliseconds(300), () => { stuck++; pipe.Break(); })) { IsBackground = true };
        caller.Start();
        var returned = caller.Join(TimeSpan.FromSeconds(2)); // the engine's loop never waits longer
        if (!returned) pipe.Break(); // a Send that waits forever fails here instead of hanging the run
        Assert.True(returned, "Send waited on a pipe nobody reads");
        Assert.False(sent);
        Assert.Equal(1, stuck); // its job is closed
        Assert.True(pipe.Entered.Wait(TimeSpan.FromSeconds(2)));
        // The write runs on a thread of its own: a pool task can be run inline by Wait (a busy pool, as on CI), and then the caller
        // itself blocks on the pipe.
        Assert.NotEqual(caller.ManagedThreadId, pipe.Writer);
        Assert.False(pipe.WriterPooled);

        var ok = new MemoryStream();
        Assert.True(ReplayHost.Send(ok, "save", TimeSpan.FromSeconds(5), () => stuck++));
        Assert.Equal("save\n", System.Text.Encoding.UTF8.GetString(ok.ToArray()));
        Assert.Equal(1, stuck);
    }

    [Fact]
    public void KosReplaysLinesAreBoundedAndALongerOneEndsTheReading()
    {
        static (bool Fits, List<string> Lines) Read(string text)
        {
            var lines = new List<string>();
            var fits = ReplayHost.ReadLines(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), lines.Add);
            return (fits, lines);
        }
        var (fits, lines) = Read("ready h264 1920x1080 60\tNVIDIA\r\nsaved 15.0\tD:\\Clips\\é.mp4\n" + new string('x', ReplayHost.MaxLine) + "\n");
        Assert.True(fits);
        Assert.Equal(["ready h264 1920x1080 60\tNVIDIA", "saved 15.0\tD:\\Clips\\é.mp4", new string('x', ReplayHost.MaxLine)], lines);
        (fits, lines) = Read("ready x\n" + new string('x', ReplayHost.MaxLine + 1) + "\nsaved 1\tD:\\a.mp4\n");
        Assert.False(fits);
        Assert.Equal(["ready x"], lines); // nothing after the long line is read
        (fits, lines) = Read(new string('y', 100_000)); // no newline at all: stops at the limit, not at the end
        Assert.False(fits);
        Assert.Empty(lines);
    }

    [Fact]
    public void TheProbeListsOnlyWhatItCanUse()
    {
        var p = ReplayProbe.Parse([
            "encoder h264\tNVIDIA H.264 Encoder MFT", "encoder hevc\tNVIDIA HEVC Encoder MFT", "encoder vp9\tSomething", "encoder h264\tA second one",
            "mic {0.0.1.00000000}.{3680b14f-8e2a-4488-a630-68efc715f3fe}\tMicrophone (USB Audio CODEC )", "mic bad id\tX",
            "app game.exe", "app GAME.exe", "app ..\\x.exe", "noise", "end"]);
        Assert.Equal([("h264", "NVIDIA H.264 Encoder MFT"), ("hevc", "NVIDIA HEVC Encoder MFT")], p.Encoders);
        Assert.Single(p.Mics);
        Assert.Equal(["game.exe"], p.Apps);
        Assert.Null(p.Unavailable);
        // No hardware encoder: unavailable, and says why (never a CPU encoder).
        var none = ReplayProbe.Parse(["mic {0.0.1.00000000}.{x}\tMic", "end"]);
        Assert.Contains("no hardware video encoder", none.Unavailable);
        Assert.Contains("never encodes on the CPU", none.Unavailable);
        Assert.Equal("the GPU failed", ReplayProbe.Parse(["error gpu\tthe GPU failed", "end"]).Unavailable);
        Assert.Contains("isn't installed", ReplayProbe.Run(null).Unavailable);
    }

    static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    [Fact]
    public void AChildThatEndsWithoutOpeningItsPipesNeverHoldsTheCallerForTheWholeTimeout()
    {
        using var pipe = PhoneTerminalProcess.Pipe("KOS-test-" + Guid.NewGuid().ToString("N"), System.IO.Pipes.PipeDirection.In,
            System.Security.Principal.WindowsIdentity.GetCurrent().User!);
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Cmd, "/d /c exit 3") { CreateNoWindow = true })!;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var e = Assert.Throws<InvalidOperationException>(() => PhoneTerminalProcess.Accept(pipe, child.Id));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"waited {clock.Elapsed}"); // the timeout is 10 s
        Assert.Contains("ended before opening its pipes", e.Message);
    }

    [Fact]
    public void KosReplaysStartNeverHoldsTheEnginesLoopAndStartsOnceAtATime()
    {
        var config = With(r => { r.Enabled = true; r.When = ReplayWhen.Always; r.SaveHotkey = null!; r.ToggleHotkey = null!; }); // no hotkeys taken in a test
        using var gate = new ManualResetEventSlim();
        var starts = 0;
        ReplayHost.StartGate = () => { Interlocked.Increment(ref starts); gate.Wait(TimeSpan.FromSeconds(10)); };
        try
        {
            using var host = new ReplayHost(() => config, () => false, () => null, () => IntPtr.Zero, (_, _, _) => { });
            var tick = new Thread(host.Sync) { IsBackground = true };
            tick.Start();
            Assert.True(tick.Join(TimeSpan.FromSeconds(2)), "the engine's loop waited on KosReplay's start");
            Assert.Equal("Starting", host.State);
            host.Sync(); // the next tick while it starts: no second KosReplay
            gate.Set();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!host.State.StartsWith("Couldn't start") && clock.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(20);
            Assert.StartsWith("Couldn't start", host.State); // no KosReplay.exe beside the tests
            Assert.Equal(1, starts);
        }
        finally { ReplayHost.StartGate = null; }
    }

    [Fact]
    public void AKosReplayThatStopsReadingIsAbandonedWithTheEnginesPipeEnds()
    {
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var name = "KOS-test-" + Guid.NewGuid().ToString("N");
        var input = PhoneTerminalProcess.Pipe(name + "-in", System.IO.Pipes.PipeDirection.Out, user);
        var output = PhoneTerminalProcess.Pipe(name + "-out", System.IO.Pipes.PipeDirection.In, user);
        using var reader = new System.IO.Pipes.NamedPipeClientStream(".", name + "-in", System.IO.Pipes.PipeDirection.In); // connected, never reads
        using var writer = new System.IO.Pipes.NamedPipeClientStream(".", name + "-out", System.IO.Pipes.PipeDirection.Out);
        reader.Connect(2000);
        writer.Connect(2000);
        input.WaitForConnection();
        output.WaitForConnection();
        var r = new ReplayHost.Running { Job = new Microsoft.Win32.SafeHandles.SafeFileHandle(IntPtr.Zero, true), Input = input, Output = output, Signature = "", Pid = 0, Ready = true };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(ReplayHost.Send(r, "save" + new string(' ', 1 << 20))); // more than the pipe holds: the write waits on a reader that never reads
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"waited {clock.Elapsed}");
        Assert.False(r.Ready); // never "recording" again
        Assert.True(r.Ended);
        Assert.Throws<ObjectDisposedException>(() => input.SafePipeHandle); // the engine's ends are closed, whoever holds a copy of the other
        Assert.Throws<ObjectDisposedException>(() => output.SafePipeHandle);
    }

    [Fact]
    public void AFailingStopIsLoggedNeverThrownOnItsThread()
    {
        var name = "KOS-test-" + Guid.NewGuid().ToString("N");
        var input = PhoneTerminalProcess.Pipe(name, System.IO.Pipes.PipeDirection.Out, System.Security.Principal.WindowsIdentity.GetCurrent().User!);
        input.Dispose(); // "quit" can't be written: said, not thrown
        var r = new ReplayHost.Running { Job = new Microsoft.Win32.SafeHandles.SafeFileHandle(IntPtr.Zero, true), Input = input, Output = null!, Signature = "", Pid = 0 };
        r.Gone.Set();
        ReplayHost.StopLogged(r); // Stop throws (no output pipe): on a pool thread that would end the elevated engine
    }

    [Fact]
    public void TheProbeRunsAsTheEngineRunsKosReplayAndNeverWaitsPastItsLimit()
    {
        static string To(string pipe) => $@"\\.\pipe\{pipe}";
        Assert.Equal("KosReplay.exe couldn't run: odd", ReplayProbe.Run(Cmd, _ => throw new FormatException("odd"), TimeSpan.FromSeconds(1)).Error); // any failure
        var answered = ReplayProbe.Run(Cmd, pipe => $"cmd.exe /d /c (echo encoder h264	NVIDIA H.264&echo end) > {To(pipe)}", TimeSpan.FromSeconds(10));
        if (UserLaunch.ShellSession() is null)
        {
            Assert.StartsWith("KosReplay.exe couldn't run", answered.Error); // a CI runner: no user to run it as, said and not thrown
            return;
        }
        Assert.Null(answered.Error);
        Assert.Equal([("h264", "NVIDIA H.264")], answered.Encoders);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var mute = ReplayProbe.Run(Cmd, pipe => $"cmd.exe /d /c (ping -n 30 127.0.0.1 >nul) > {To(pipe)}", TimeSpan.FromSeconds(1));
        Assert.Equal("KosReplay.exe didn't answer.", mute.Error);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"waited {clock.Elapsed}");

        clock.Restart();
        var gone = ReplayProbe.Run(Cmd, _ => "cmd.exe /d /c exit 3", TimeSpan.FromSeconds(10));
        Assert.Contains("ended before opening its pipes", gone.Error);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"waited {clock.Elapsed}"); // not the 10 s connection timeout
    }
}
