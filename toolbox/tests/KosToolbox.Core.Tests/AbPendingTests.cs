using KosToolbox.Core.Catalog;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// An A/B session saved across a restart (<see cref="AbPending"/>): written and read back as it was (a broken DPC run's NaN included),
/// and a file that is missing, unreadable, from another version or with values out of range is never used. Temp folder only.
/// </summary>
[Collection("AppPaths.DataRoot")] // the data folder is a static: classes that point it at a temp folder run one at a time
public sealed class AbPendingTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-abpending-" + Guid.NewGuid().ToString("N"));
    readonly string _oldRoot = AppPaths.DataRoot;

    public AbPendingTests() { Directory.CreateDirectory(_dir); AppPaths.DataRoot = _dir; }

    public void Dispose()
    {
        AppPaths.DataRoot = _oldRoot;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    static AbPending Sample(string source = "dpc", string? program = null, int runs = 5) => AbPending.Create("disable-dynamic-tick", "yes", "Yes", "Windows default",
        source, program, 30, runs, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc),
        new Dictionary<AbMetric, List<double>> { [AbTest.DpcMax] = Enumerable.Range(0, runs).Select(i => i == 2 ? double.NaN : 100.0 + i).ToList() });

    [Fact]
    public void ASavedSessionReadsBackAsItWas_ABrokenRunIncluded()
    {
        var saved = Sample();
        saved.Save();
        var (p, problem) = AbPending.Load();
        Assert.Null(problem);
        Assert.NotNull(p);
        Assert.Equal((saved.TweakId, saved.Option, saved.OptionLabel, saved.Before, saved.Source, saved.Seconds, saved.Runs, saved.AppliedUtc),
            (p!.TweakId, p.Option, p.OptionLabel, p.Before, p.Source, p.Seconds, p.Runs, p.AppliedUtc));
        var runs = p.BaseRunsByMetric()[AbTest.DpcMax];
        Assert.Equal(5, runs.Count);
        Assert.True(double.IsNaN(runs[2]));   // the "NaN" string came back as NaN, not as 0
        Assert.Equal(104.0, runs[4]);
        AbPending.Delete();
        Assert.Equal((null, null), AbPending.Load());
    }

    [Fact]
    public void NoFileIsNoSessionAndNoProblem() => Assert.Equal((null, null), AbPending.Load());

    [Fact]
    public void ACorruptFileIsAProblemNotASession()
    {
        File.WriteAllText(AbPending.FilePath, "{ \"Version\": 1, \"TweakId\": ");
        var (p, problem) = AbPending.Load();
        Assert.Null(p);
        Assert.StartsWith(Txt.AbPendingUnreadable("").Split('(')[0], problem);
    }

    [Theory]
    [InlineData("{ \"Version\": 2, \"TweakId\": \"x\" }")]
    [InlineData("{ \"Version\": \"1\" }")]
    [InlineData("{ \"TweakId\": \"x\" }")]
    [InlineData("[1, 2]")]
    public void AFileFromAnotherVersionIsNeverRead(string json)
    {
        File.WriteAllText(AbPending.FilePath, json);
        Assert.Equal((null, Txt.AbPendingOtherVersion), AbPending.Load());
    }

    public static TheoryData<string, Func<AbPending, AbPending>> Broken => new()
    {
        { "unknown metric", p => p with { BaseRuns = new() { ["fps-of-the-future"] = new() { 1, 2, 3, 4, 5 } } } },
        { "values for", p => p with { BaseRuns = new() { ["dpc-max"] = new() { 1, 2, 3 } } } },
        { "no runs before", p => p with { BaseRuns = new() } },
        { "number of runs", p => p with { Runs = 2 } },
        { "number of runs", p => p with { Runs = 31 } },
        { "run length", p => p with { Seconds = 0 } },
        { "unknown measurement", p => p with { Source = "cmd /c calc" } },
        { "unknown measurement", p => p with { Source = "Wake" } },
        { "no valid program", p => p with { Source = "frames", Program = @"..\evil.exe" } },
        { "no tweak or option", p => p with { TweakId = "" } },
        { "apply time not valid", p => p with { AppliedUtc = default } },   // a file without it
        { "apply time not valid", p => p with { AppliedUtc = DateTime.UtcNow.AddHours(1) } },   // saved while the clock was ahead
        { "apply time not valid", p => p with { AppliedUtc = DateTime.SpecifyKind(p.AppliedUtc, DateTimeKind.Local) } },   // written with an offset, not "Z"
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void ValuesOutOfRangeAreAProblem(string why, Func<AbPending, AbPending> breakIt)
    {
        breakIt(Sample()).Save();
        var (p, problem) = AbPending.Load();
        Assert.Null(p);
        Assert.Contains(why, problem);
    }

    [Fact]
    public void AThreadWakeSessionReadsBackWithItsTwoMetrics()
    {
        AbPending.Create("disable-dynamic-tick", "yes", "Yes", "Windows default", "wake", null, 30, 5, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc),
            new Dictionary<AbMetric, List<double>> { [AbTest.WakeP99] = new() { 30, 31, 29, 30, 32 }, [AbTest.WakeMean] = new() { 12, 12, 13, 11, 12 } }).Save();
        var (p, problem) = AbPending.Load();
        Assert.Null(problem);
        Assert.Equal("wake", p!.Source);
        Assert.Equal(new[] { AbTest.WakeP99, AbTest.WakeMean }, p.BaseRunsByMetric().Keys.OrderBy(m => m.Key, StringComparer.Ordinal).Reverse());
    }

    [Fact]
    public void AFrameSessionKeepsItsProgram()
    {
        AbPending.Create("hags", "on", "On", "Off", "frames", "game.exe", 10, 5, DateTime.UtcNow,
            new Dictionary<AbMetric, List<double>> { [AbTest.AverageFps] = new() { 1, 2, 3, 4, 5 } }).Save();
        Assert.Equal("game.exe", AbPending.Load().Session!.Program);
    }

    [Fact]
    public void ItWaitsUntilWindowsRestartsAfterTheApply()
    {
        var p = Sample();
        var applied = p.AppliedUtc;
        Assert.True(p.WaitsForRestart(bootUtc: applied.AddHours(-1), nowUtc: applied.AddMinutes(1)));    // booted before the apply
        Assert.False(p.WaitsForRestart(bootUtc: applied.AddMinutes(3), nowUtc: applied.AddMinutes(4)));  // booted after it
        // with Windows' boot counter saved, a restart needs both: another counter and a boot after the apply
        var counted = p with { AppliedBootId = 41 };
        Assert.True(counted.WaitsForRestart(bootUtc: applied.AddMinutes(3), nowUtc: applied.AddMinutes(4), bootId: 41));   // the clock was set forward: same boot
        Assert.False(counted.WaitsForRestart(bootUtc: applied.AddMinutes(3), nowUtc: applied.AddMinutes(4), bootId: 42));
        Assert.True(counted.WaitsForRestart(bootUtc: applied.AddHours(-1), nowUtc: applied.AddMinutes(1), bootId: 42));   // uptime kept running (Fast Startup): held back
        Assert.False(counted.WaitsForRestart(bootUtc: applied.AddMinutes(3), nowUtc: applied.AddMinutes(4), bootId: null));   // not readable now: the times
    }

    [Fact]
    public void OnlyMeasurableEntriesAreOffered_AndTheListIsTheReviewedOne()
    {
        // the catalog's "measurable" (data\tweaks): what Latency › A/B offers. A change to this list is a change to the catalog on purpose.
        string[] expected =
        [
            "amd-ppm", "background-apps", "cache-aware-scheduling", "cfg", "core-parking", "disable-dynamic-tick", "fullscreen-mode", "game-bar",
            "global-timer-resolution", "hags", "hags-experimental", "hvci", "hypervisor", "intel-ppm", "interrupt-steering", "kernel-shadow-stacks",
            "lazy-mode-timeout", "mmcss", "mmcss-preset", "mpo", "network-power-management", "network-throttling", "no-lazy-mode", "per-cpu-clock-tick",
            "power-savings", "power-throttling", "process-mitigations", "processor-idle", "serialize-timer-expiration", "skip-tick-override",
            "small-processor-mask", "spectre-meltdown", "system-responsiveness", "thread-dpc", "tick-accumulation", "transparency", "tsc-sync-policy",
            "usb-power-saving", "use-platform-clock", "use-platform-tick", "variable-refresh-rate", "vbs", "visual-effects", "win32-priority-separation",
            "windowed-optimizations", "windows-search", "xhci-imod",
        ];
        var gpu = new[] { "nv-pstate", "nv-msi", "nv-write-combining", "nv-registry-tweaks", "amd-radeon-tweaks" };
        var measurable = KosCatalog.Tweaks.Where(t => t.Measurable).Select(t => t.Id).ToList();
        Assert.Equal(expected, measurable.Where(id => !gpu.Contains(id)).Order(StringComparer.Ordinal));
        Assert.All(KosCatalog.Tweaks.Where(t => gpu.Contains(t.Id)), t => Assert.True(t.Measurable, t.Id));   // built from the GPUs found: only when present
        Assert.DoesNotContain("first-day-of-week", measurable);
        Assert.DoesNotContain("short-date", measurable);
    }
}
