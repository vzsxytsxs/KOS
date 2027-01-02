using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

[CollectionDefinition(nameof(TaskMeterAlone), DisableParallelization = true)]
public class TaskMeterAlone;

// TaskMeter's counters are the whole process's: with its clock faked here, a scope another class's test opened on the real one
// would book the difference (seen in CI: a task's bytes off by the process's own size).
[Collection(nameof(TaskMeterAlone))]
public class EngineStatusTests
{
    /// <summary>Runs with a fake cycle counter and a fake private-bytes reading, both advanced by the test.</summary>
    static void WithFakeClock(Action<Action<long, long>> test)
    {
        var (cycles, process, bytes) = (TaskMeter.ThreadCycles, TaskMeter.ProcessCycles, TaskMeter.PrivateBytes);
        long c = 0, b = 0;
        try
        {
            TaskMeter.Reset();
            TaskMeter.ThreadCycles = TaskMeter.ProcessCycles = () => c;
            TaskMeter.PrivateBytes = () => b;
            test((dc, db) => { c += dc; b += db; });
        }
        finally
        {
            (TaskMeter.ThreadCycles, TaskMeter.ProcessCycles, TaskMeter.PrivateBytes) = (cycles, process, bytes);
            TaskMeter.On = false;
            TaskMeter.Reset();
        }
    }

    [Fact]
    public void NestedScopeIsTakenOutOfTheOuterOne() => WithFakeClock(work =>
    {
        TaskMeter.On = true;
        using (TaskMeter.Measure(EngineTask.Rules))
        {
            work(100, 10);
            using (TaskMeter.Measure(EngineTask.GpuProfile)) work(40, 4);
            using (TaskMeter.Measure(EngineTask.Peripherals)) work(25, 2);
            work(10, 1);
        }
        Assert.Equal(110, TaskMeter.TaskCycles(EngineTask.Rules));
        Assert.Equal(40, TaskMeter.TaskCycles(EngineTask.GpuProfile));
        Assert.Equal(25, TaskMeter.TaskCycles(EngineTask.Peripherals));
        Assert.Equal(11, TaskMeter.TaskBytes(EngineTask.Rules));
        Assert.Equal(4, TaskMeter.TaskBytes(EngineTask.GpuProfile));
    });

    [Fact]
    public void AnotherThreadsScopeIsTakenOutOfAnOverlappingOne() => WithFakeClock(work =>
    {
        TaskMeter.On = true;
        using (TaskMeter.Measure(EngineTask.Peripherals)) // the battery scan's slow first round
        {
            work(0, 3);
            var worker = new Thread(() => { using (TaskMeter.Measure(EngineTask.FanCurve)) work(0, 20_000); }); // NVML opening meanwhile
            worker.Start();
            worker.Join();
            work(0, 2);
        }
        Assert.Equal(20_000, TaskMeter.TaskBytes(EngineTask.FanCurve));
        Assert.Equal(5, TaskMeter.TaskBytes(EngineTask.Peripherals));
    });

    [Fact]
    public void ClosedWindowMeasuresOnlyATasksFirstRun() => WithFakeClock(work =>
    {
        using (TaskMeter.Measure(EngineTask.FanCurve)) work(50, 5000); // first run: what starting it took
        using (TaskMeter.Measure(EngineTask.FanCurve)) work(70, 7);
        Assert.Equal(50, TaskMeter.TaskCycles(EngineTask.FanCurve));
        Assert.Equal(5000, TaskMeter.TaskBytes(EngineTask.FanCurve));
        TaskMeter.On = true;
        using (TaskMeter.Measure(EngineTask.FanCurve)) work(30, 3);
        Assert.Equal(80, TaskMeter.TaskCycles(EngineTask.FanCurve));
    });

    [Fact]
    public void SharesSplitTheProcessPercentByCycles()
    {
        var shares = TaskMeter.Shares(new long[] { 500, 250, 0 }, 1000, 2.0);
        Assert.Equal(new[] { 1.0, 0.5, 0.0 }, shares);
        Assert.All(TaskMeter.Shares(new long[] { 5 }, 0, 2.0), s => Assert.Equal(0, s)); // nothing ran
        Assert.Equal(2.0, TaskMeter.Shares(new long[] { 1500 }, 1000, 2.0)[0]); // never above the process itself
    }

    [Fact]
    public void AThreadOfATaskCountsForItWholeExceptAnotherTasksScopes() => WithFakeClock(work =>
    {
        var thread = new Thread(() =>
        {
            using var own = TaskMeter.Own(EngineTask.Phone);
            work(100, 0); // in no scope, with the window closed: counted all the same
            TaskMeter.On = true;
            using (TaskMeter.Measure(EngineTask.Phone)) // its own scope isn't counted twice
            {
                work(30, 0);
                using (TaskMeter.Measure(EngineTask.Peripherals)) work(7, 0);
            }
        });
        thread.Start();
        thread.Join();
        Assert.Equal(130, TaskMeter.TaskCycles(EngineTask.Phone));
        Assert.Equal(7, TaskMeter.TaskCycles(EngineTask.Peripherals));
        using (TaskMeter.Measure(EngineTask.Rules)) work(5, 0); // this thread is nobody's
        Assert.Equal((130L, 5L), (TaskMeter.TaskCycles(EngineTask.Phone), TaskMeter.TaskCycles(EngineTask.Rules)));
    });

    [Fact]
    public void MemoryTakenWhileOtherThreadsWorkIsNobodys() => WithFakeClock(work =>
    {
        long others = 0;
        var mine = TaskMeter.ThreadCycles;
        TaskMeter.ProcessCycles = () => mine() + others;
        using (TaskMeter.Measure(EngineTask.Shell)) { work(100, 17_000_000); others += 400; } // the engine's start: everything opens at once
        Assert.Equal((100L, 0L), (TaskMeter.TaskCycles(EngineTask.Shell), TaskMeter.TaskBytes(EngineTask.Shell)));
        TaskMeter.On = true;
        using (TaskMeter.Measure(EngineTask.Shell)) { work(100, 2_000_000); others += 10; }
        Assert.Equal(2_000_000, TaskMeter.TaskBytes(EngineTask.Shell));
    });

    [Fact]
    public void AStepThatTakesMemoryIsMeasuredWithTheWindowClosed() => WithFakeClock(work =>
    {
        using (TaskMeter.Measure(EngineTask.Phone)) work(0, 10); // the server's start, its first run
        using (TaskMeter.Measure(EngineTask.Phone, always: true)) work(0, 20_000); // a phone connects: the sensors open
        using (TaskMeter.Measure(EngineTask.Phone)) work(0, 500);
        Assert.Equal(20_010, TaskMeter.TaskBytes(EngineTask.Phone));
    });

    /// <summary>Windows' process times move 15.6 ms at a time: an engine that works for 3 ms read as 0 %, and so did all its tasks.</summary>
    [Fact]
    public void AFewMillisecondsOfWorkAreNotZero()
    {
        TaskMeter.Reset();
        TaskMeter.On = true;
        try
        {
            for (var i = 0; i < 5; i++)
            {
                var meter = TaskMeter.Start();
                var all = System.Diagnostics.Stopwatch.StartNew();
                double worked;
                using (TaskMeter.Measure(EngineTask.Phone))
                {
                    while (all.Elapsed.TotalMilliseconds < 3) { }
                    worked = all.Elapsed.TotalMilliseconds;
                }
                Thread.Sleep(20);
                var sample = meter.Take();
                var most = worked / all.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100;
                var cpu = sample.Tasks[(int)EngineTask.Phone].CpuPercent;
                Assert.InRange(cpu, most / 100, most * 2); // below it when another program took the processor meanwhile
                Assert.True(sample.CpuPercent >= cpu);
            }
        }
        finally { TaskMeter.On = false; TaskMeter.Reset(); }
    }

    [Fact]
    public void CyclesAreAPercentOfAllProcessorsOverTheWallTime()
    {
        long second = System.Diagnostics.Stopwatch.Frequency;
        var one = TaskMeter.Percent(1_000_000_000, second);
        Assert.Equal(one * 2, TaskMeter.Percent(2_000_000_000, second), 6);
        Assert.Equal(one / 10, TaskMeter.Percent(1_000_000_000, second * 10), 6);
        Assert.Equal(0, TaskMeter.Percent(5, 0));
    }

    [Fact]
    public void ATaskWithAProgramOfItsOwnShowsThatProgram()
    {
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        tasks[(int)EngineTask.Bar] = new(0.02, 300_000); // the engine's part: starting it, handing it the readings
        var view = EngineStatus.Build(new EngineFacts { Bar = "On", BarProcess = new(0.10, 60_000_000) }, new TaskMeter.Sample(0.05, 20_000_000, tasks));
        var bar = view.Lines.Single(l => l.Name == "Taskbar widget");
        Assert.Equal(("On · its own process, KosBar.exe", 60_000_000L, false), (bar.State, bar.Bytes, bar.Estimate));
        Assert.Equal(0.12, bar.CpuPercent!.Value, 6);
        var rest = view.Lines.Single(l => l.Name == "Everything else"); // the engine's own total: that program isn't in it
        Assert.Equal((0.03, 19_700_000L), (Math.Round(rest.CpuPercent!.Value, 6), rest.Bytes));
        Assert.Equal(20_000_000, view.PrivateBytes);

        var off = EngineStatus.Build(new EngineFacts(), new TaskMeter.Sample(0.05, 20_000_000, tasks)).Lines.Single(l => l.Name == "Taskbar widget");
        Assert.Equal(("Off", true), (off.State, off.Estimate));
    }

    [Fact]
    public void AnotherProcessIsReadAndAGoneOneIsNothing()
    {
        var other = new TaskMeter.OtherProcess();
        Assert.Null(other.Read(0));
        Assert.Equal(0, other.Read(Environment.ProcessId)!.Value.CpuPercent); // from here
        for (var spin = System.Diagnostics.Stopwatch.StartNew(); spin.ElapsedMilliseconds < 20;) { }
        var read = other.Read(Environment.ProcessId)!.Value;
        Assert.True(read.CpuPercent > 0);
        Assert.InRange(read.Bytes, 1_000_000, 50_000_000_000);
        Assert.Null(other.Read(0));
    }

    [Fact]
    public void AMemoryThatCantBeToldApartIsNotShownAsZero()
    {
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        tasks[(int)EngineTask.Phone] = new(0.01, 0); // what it uses came from memory the engine already had
        tasks[(int)EngineTask.Rules] = new(0.01, 2_000_000);
        var view = EngineStatus.Build(new EngineFacts { PhoneApi = true, PhoneClients = 1 }, new TaskMeter.Sample(0.1, 20_000_000, tasks));
        Assert.Null(view.Lines.Single(l => l.Name == "Phone API").Bytes);
        Assert.Equal(2_000_000, view.Lines.Single(l => l.Name == "Process rules").Bytes);
    }

    [Fact]
    public void LinesFollowTheFactsAndTheRestIsWhatNoTaskTook()
    {
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        tasks[(int)EngineTask.Rules] = new(0.30, 6_000_000);
        tasks[(int)EngineTask.Peripherals] = new(0.10, 1_000_000);
        var view = EngineStatus.Build(new EngineFacts
        {
            Profile = "Profile 1", Rules = 45, Gamemode = true, GamemodeGame = "Valorant", Batteries = 1, PeripheralProfiles = 2,
            PeripheralProfilesApplied = true, TimerHeld = 5070, FanCurveRunning = true,
        }, new TaskMeter.Sample(0.5, 20_000_000, tasks));

        StatusLine L(string name) => view.Lines.Single(l => l.Name == name);
        Assert.Equal("45 rules · Profile 1", L("Process rules").State);
        Assert.Equal("On · Valorant", L("Gamemode").State);
        Assert.Null(L("Gamemode").CpuPercent); // its work is in the rules' tick
        Assert.Equal("1 battery · gamemode profile applied (2 devices)", L("Peripherals").State);
        Assert.Equal("0.507 ms held", L("Timer resolution").State);
        Assert.True(L("GPU fan curve").Active);
        Assert.False(L("RTSS overlay").Active);
        Assert.Equal(0.10, L("Everything else").CpuPercent!.Value, 6);
        Assert.Equal(13_000_000, L("Everything else").Bytes);
    }

    [Fact]
    public void EstimatesNeverTakeMoreThanTheProcessHoldsAboveItsBase()
    {
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        tasks[(int)EngineTask.FanCurve] = new(0, 30_000_000);  // took 30 MB at start, gave most of it back
        tasks[(int)EngineTask.Peripherals] = new(0, 10_000_000);
        var view = EngineStatus.Build(new EngineFacts(), new TaskMeter.Sample(0, 25_000_000, tasks, BaseBytes: 5_000_000));
        Assert.Equal(15_000_000, view.Lines.Single(l => l.Name == "GPU fan curve").Bytes);
        Assert.Equal(5_000_000, view.Lines.Single(l => l.Name == "Peripherals").Bytes);
        Assert.Equal(5_000_000, view.Lines.Single(l => l.Name == "Everything else").Bytes); // the base is left alone
    }

    [Fact]
    public void TheTaskbarWidgetsStateIsALine()
    {
        var sample = new TaskMeter.Sample(0, 0, new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length]);
        var gaveUp = EngineStatus.Build(new EngineFacts { Bar = "KosBar.exe kept closing; turn the widget off and on to try again." }, sample)
            .Lines.Single(l => l.Name == "Taskbar widget");
        Assert.Equal(("KosBar.exe kept closing; turn the widget off and on to try again.", false), (gaveUp.State, gaveUp.Active));
        Assert.True(EngineStatus.Build(new EngineFacts { Bar = "On" }, sample).Lines.Single(l => l.Name == "Taskbar widget").Active);
        Assert.Equal("Off", EngineStatus.Build(new EngineFacts(), sample).Lines.Single(l => l.Name == "Taskbar widget").State);
    }

    [Fact]
    public void Formats()
    {
        Assert.Equal("0 %", EngineStatus.Cpu(0));
        Assert.Equal("< 0.01 %", EngineStatus.Cpu(0.001));
        Assert.Equal("0.03 %", EngineStatus.Cpu(0.031));
        Assert.Equal("≈ 512 KB", EngineStatus.Memory(512 * 1024, true));
        Assert.Equal("21.4 MB", EngineStatus.Memory(22_439_526, false));
        Assert.Equal("Off · turns on when a game starts", EngineStatus.Build(new EngineFacts { AutoGamemode = true },
            new TaskMeter.Sample(0, 0, new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length])).Lines[1].State);
    }
}
