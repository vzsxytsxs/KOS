using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Item 5 of the UI phase: the director's snapshot (decisions and reasons, avoided cores), the engine → governor channel and the session section, with synthetic topologies and threads.</summary>
public sealed class DirectorSnapshotTests
{
    static readonly CpuTopology Plain6 = new(Enumerable.Range(0, 6).Select(i => new LogicalCpu(i, (uint)(256 + i), i, 0)));

    [Theory]
    [InlineData(true, false, false, null, 0.74, "Own core: CPU 3")]
    [InlineData(false, true, false, null, 0.9, "Left alone: can't be changed")]            // refused (an anti-cheat protects it)
    [InlineData(false, false, false, "worker or pool thread", 0.6, "Left alone: worker or pool thread")]
    [InlineData(false, false, false, "pinned by the game", 0.6, "Left alone: pinned by the game")]
    [InlineData(false, false, false, "has a rule", 0.6, "Left alone: has a rule")]
    [InlineData(false, false, true, null, 0.6, "Left alone: spins on a wait")]
    [InlineData(false, false, false, null, 0.2, "Waits: under 40%")]
    [InlineData(false, false, false, null, 0.6, "Waits for a free core")]
    public void EachThreadGetsItsDecisionAndWhy(bool own, bool refused, bool spinner, string? ineligible, double busy, string expected) =>
        Assert.Equal(expected, ThreadDirector.Decision(own, own ? 1UL << 3 : 0, busy, refused, spinner, ineligible).Replace(" %", "%"));

    [Fact]
    public void AvoidedCoresAreTheGamesUnreservedCoresWithInputOrInterruptWork()
    {
        var work = new Dictionary<int, double> { [0] = 0.9, [1] = 3.5, [2] = 0.2 };
        var avoided = ThreadDirector.Avoided(Plain6, Plain6.AllMask, reserved: 1UL << 3 | 1UL << 4, work, new HashSet<int> { 0 });
        Assert.Equal([0, 1], avoided.Keys.Order());
        Assert.Equal("input stack in the last trace", avoided[0]);      // the input stack wins over the (low) interrupt work
        Assert.StartsWith("interrupt work (3.5 ms", avoided[1]);
        Assert.Empty(ThreadDirector.Avoided(Plain6, Plain6.AllMask, 0, null, null));   // no trace: nothing avoided
        Assert.DoesNotContain(3, ThreadDirector.Avoided(Plain6, Plain6.AllMask, 1UL << 3, new Dictionary<int, double> { [3] = 9 }, null).Keys);   // a reserved core isn't "avoided"
    }

    [Fact]
    public void TheChannelRoundTripsThroughTheSourceGeneratedJsonAndAStaleSnapshotReadsInactive()
    {
        var now = new DateTime(2026, 12, 2, 21, 56, 14);
        var s = new DirectorSnapshot
        {
            At = now, Active = true, Game = "portal2.exe", Pid = 14872, GameCores = "0-5", Load = 0.72,
            Cores = [new DirectorCore { Cpu = 3, Role = "Own", Tid = 8812, Thread = "RenderThread", Busy = 0.74 }, new DirectorCore { Cpu = 0, Role = "Avoided", Reason = "input stack in the last trace" }],
            Threads = [new DirectorThread { Tid = 9318, Name = "TaskGraphWorker 3", Busy = 0.28, Switches = 3100, Decision = "Left alone: worker or pool thread" }],
            History = [new DirectorEvent { Time = now, Text = "Thread 9120 got CPU 4" }], Moved = ["discord.exe"], Lowered = ["razer.exe"], LoweredThreads = 3,
        };
        var json = DirectorChannel.Serialize(s);
        var back = DirectorChannel.Parse(json, now.AddSeconds(2))!;
        Assert.True(back.Active);
        Assert.Equal("portal2.exe", back.Game);
        Assert.Equal("RenderThread", back.Cores[0].Thread);
        Assert.Equal("Left alone: worker or pool thread", back.Threads[0].Decision);
        Assert.Equal(3100, back.Threads[0].Switches);
        Assert.Equal(["discord.exe"], back.Moved);
        Assert.False(DirectorChannel.Parse(json, now.AddSeconds(30))!.Active);   // the engine stopped publishing: not "directing" any more
        Assert.Null(DirectorChannel.Parse("{ not json", now));
        Assert.Null(DirectorChannel.Parse("", now));
    }

    [Fact]
    public void TheChannelReadsAFileAndToleratesAMissingOne()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-director-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "director.json");
            Assert.Null(DirectorChannel.Read(path));
            File.WriteAllText(path, DirectorChannel.Serialize(new DirectorSnapshot { At = DateTime.Now, Active = true, Game = "g.exe" }));
            Assert.Equal("g.exe", DirectorChannel.Read(path)!.Game);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Phase 17b, A4 (c): the Governor polls every 500 ms and opened director.json twice each time, written at most once a second.</summary>
    [Fact]
    public void ThePollingReaderOpensTheFileOnlyWhenItChangedAndStillAgesTheSnapshot()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-director-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "director.json");
            var reader = new DirectorChannel.Reader(path);
            var now = DateTime.Now;
            var at = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
            void Write(string game, int second)
            {
                File.WriteAllText(path, DirectorChannel.Serialize(new DirectorSnapshot { At = now, Active = true, Game = game }));
                File.SetLastWriteTimeUtc(path, at.AddSeconds(second));
            }
            FileStream Lock() => new(path, FileMode.Open, FileAccess.Read, FileShare.None); // opening it now fails, as during the engine's replace

            Assert.Null(reader.Read(now));
            Write("a.exe", 1);
            Assert.Equal("a.exe", reader.Read(now)!.Game);
            using (Lock()) Assert.Equal("a.exe", reader.Read(now)!.Game); // unchanged: not opened again
            Assert.False(reader.Read(now.AddSeconds(30))!.Active);         // but the engine stopped publishing: no longer "directing"
            Assert.True(reader.Read(now)!.Active);                         // each call parses its own copy

            Write("b.exe", 2);
            using (Lock()) Assert.Null(reader.Read(now));                  // changed but unreadable right now (as before: null)
            Assert.Equal("b.exe", reader.Read(now)!.Game);                 // and read on the next call

            Write("c.exe!", 2);                                            // same time, another size
            Assert.Equal("c.exe!", reader.Read(now)!.Game);

            File.Delete(path);
            Assert.Null(reader.Read(now));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheSessionSectionSumsUpWhatTheDirectorDid()
    {
        var sum = new DirectorSummary();
        Assert.Null(sum.Section());                                    // never directed a game: no section
        DirectorSnapshot Snap(bool wide, params DirectorCore[] cores) => new()
            { Active = true, Game = "portal2.exe", GameCores = "0-5", Widened = wide, Cores = cores.ToList(), Moved = ["discord.exe", "obs64.exe"], Lowered = ["razer.exe"], LoweredThreads = 3 };
        sum.Observe(Snap(false, new DirectorCore { Cpu = 3, Role = "Own", Tid = 8812, Thread = "RenderThread" }), 1);
        sum.Observe(Snap(true), 1);
        sum.Observe(Snap(true), 20);
        sum.Observe(Snap(false, new DirectorCore { Cpu = 4, Role = "Own", Tid = 9120 }), 1);
        sum.Observe(Snap(true), 19);
        sum.Observe(new DirectorSnapshot { Active = false }, 1);
        var lines = sum.Section()!.Lines.ToDictionary(l => l.Label, l => l.Value);
        Assert.Equal("Director", sum.Section()!.Title);
        Assert.Equal("CPU 0-5", lines["Game cores"]);
        Assert.Equal("2 thread(s): 8812 RenderThread → CPU 3, 9120 → CPU 4", lines["Own core"]);
        Assert.Equal("2× · 40 s in total", lines["Widened"]);
        Assert.Equal("2 program(s): discord.exe, obs64.exe", lines["Moved"]);
        Assert.Equal("razer.exe (3 time-critical thread(s))", lines["Lowered"]);
    }

    [Theory]
    [InlineData(true, false, false, 999, false)]     // directing: once a second
    [InlineData(true, false, false, 1000, true)]
    [InlineData(false, false, false, 5, true)]        // stopped directing: once, right away
    [InlineData(false, true, false, 60_000, false)]   // ... and not again
    [InlineData(true, false, true, 1000, false)]      // after a failure (a refused folder): not every tick
    [InlineData(false, false, true, 1000, false)]     //   idle included
    [InlineData(false, false, true, 30_000, true)]    //   but tried again after 30 s
    public void TheEngineWritesOnceASecondOnceWhenItStopsAndRetriesSlowlyAfterAFailure(bool active, bool idlePublished, bool failed, long sinceMs, bool due) =>
        Assert.Equal(due, DirectorChannel.Due(active, idlePublished, failed, sinceMs));

    [Fact]
    public void TheProcessesColumnAndTheGamePanelSayWhatTheDirectorDidToEachProcess()
    {
        var s = new DirectorSnapshot
        {
            Active = true, Game = "portal2.exe", Pid = 100, Moved = ["discord.exe"], Lowered = ["razer.exe"],
            Cores = [new DirectorCore { Cpu = 3, Role = "Own", Tid = 8812, Thread = "RenderThread" }, new DirectorCore { Cpu = 4, Role = "Own", Tid = 9120 }, new DirectorCore { Cpu = 0, Role = "Game" }],
        };
        Assert.Equal("Game · 2 own cores", s.ColumnFor(100, "portal2.exe"));
        Assert.Equal("Moved off game cores", s.ColumnFor(7, "Discord.exe"));     // names compare without case
        Assert.Equal("Realtime lowered", s.ColumnFor(8, "razer.exe"));
        Assert.Equal("", s.ColumnFor(9, "explorer.exe"));
        Assert.Equal($"8812 RenderThread → CPU 3{Environment.NewLine}9120 → CPU 4", s.OwnCoresFor(100));
        Assert.Equal("", s.OwnCoresFor(7));
        s.Active = false;                                                          // stale or stopped: nothing is claimed any more
        Assert.Equal("", s.ColumnFor(100, "portal2.exe"));
        Assert.Equal("", s.ColumnFor(7, "discord.exe"));
        Assert.Equal("", s.OwnCoresFor(100));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

    [Fact]
    public void ThePublishNeverWritesThroughAPlantedTmpHardLink()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-director-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var victim = Path.Combine(dir, "victim.txt");
            var path = Path.Combine(dir, "director.json");
            File.WriteAllText(victim, "untouched");
            Assert.True(CreateHardLink(path + ".tmp", victim, IntPtr.Zero));   // planted before the engine writes
            DirectorChannel.Write(path, "{}");
            Assert.Equal("untouched", File.ReadAllText(victim));
            Assert.Equal("{}", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
