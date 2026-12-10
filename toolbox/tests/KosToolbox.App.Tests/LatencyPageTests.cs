using System.Diagnostics;
using System.IO;
using System.Net;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using KosToolbox.Views;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Latency page and its tabs (DPC/ISR trace, Mouse, Timer, Frames, Ping) against a fake system: no kernel trace, no raw input, no
/// PresentMon, no network echo and no timer-resolution change. The captures list uses the real <see cref="FrameStore"/> in a temp folder
/// (the data root points there). The "Save CSV"/"Load CSV"/Export/Import buttons (Windows file dialogs) and Open folder (starts
/// explorer) are not covered.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, AppPaths, AppSettings.Current): one class at a time
public sealed class LatencyPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-latency-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot;

    public LatencyPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = Path.Combine(_dir, "data"); // the captures folder lives under it
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
        AppSettings.Current.SaveFramesAutomatically = false;
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- fakes ----------

    sealed class FakeTrace(LatencyReport report, int modules) : ILatencyTrace
    {
        public LatencyReport Current { get; set; } = report;
        public int Modules => modules;
        public int Reports, Disposals;
        public LatencyReport Report() { Interlocked.Increment(ref Reports); return Current; }
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }

    sealed class FakeMouse : IRawMouseSource
    {
        public event Action<long, int, int, ushort>? Report;
        public event Action? F2;
        public bool Disposed;
        public void Send(double ms, int dx, int dy, ushort buttons = 0) => Report?.Invoke((long)(ms * Stopwatch.Frequency / 1000), dx, dy, buttons);
        public void PressF2() => F2?.Invoke();
        public void Dispose() => Disposed = true;
    }

    sealed class FakePad : IPadSource
    {
        public event Action<PadSample>? Sample;
        public event Action<string>? Failed;
        public bool Disposed;
        public void Send(PadSample s) => Sample?.Invoke(s);
        public void Fail(string error) => Failed?.Invoke(error);
        public void Dispose() => Disposed = true;
    }

    sealed class FakeProbe(FakeLatency owner) : IPingProbe
    {
        public async Task<double?> ProbeAsync(IPAddress address)
        {
            int n;
            lock (owner.Probed) { owner.Probed.Add(address); n = owner.Probed.Count; }
            if (owner.HoldFrom is { } from && n >= from && owner.Hold is { } hold) await hold.Task; // a reply that is slow to come
            if (owner.ReplyFor is { } reply) return reply(address);
            return owner.Replies.Count > 0 ? owner.Replies.Dequeue() : 5.0;
        }
        public void Dispose() => owner.ProbesDisposed++;
    }

    sealed class FakeLatency : ILatencyService
    {
        public FakeTrace? Trace { get; set; }
        public Exception? StartError { get; set; }
        public int TraceStarts;
        public List<FakeMouse> Mice { get; } = new();
        public Exception? RawError { get; set; }
        public List<PadDevice> Pads { get; } = new() { new PadDevice("DualShock 4", PadKind.DualShock4, Path: "hid-path") };
        public List<FakePad> PadSources { get; } = new();
        public Exception? PadError { get; set; }
        public (double, double, double)? Timer { get; set; } = (15.6, 0.5, 15.6);
        public List<(uint Requested, int Count)> TimerRuns { get; } = new();
        public Exception? TimerError { get; set; }
        /// <summary>The n-th run's Sleep(1) mean (from 1), for the A/B tab; null: always 1.98 ms.</summary>
        public Func<int, double>? TimerMean { get; set; }
        /// <summary>The n-th thread wake run (from 1); null: two processors at ~20 µs with one 400 µs wake on CPU 1.</summary>
        public Func<int, WakeRun>? Wake { get; set; }
        public List<int> WakeRuns { get; } = new();
        public Exception? WakeError { get; set; }
        public string? Exe { get; set; } = @"C:\KOS\PresentMon.exe";
        public List<(string Program, int Seconds)> Captures { get; } = new();
        public Func<string, FrameReport> Report { get; set; } = p => Frames(p);
        public Exception? CaptureError { get; set; }
        public List<string> Windowed { get; } = new();
        public List<IPAddress> Gates { get; } = new() { IPAddress.Parse("192.168.1.1") };
        public Exception? ResolveError { get; set; }
        public List<string> Resolved { get; } = new();
        public Queue<double?> Replies { get; } = new();
        public List<IPAddress> Probed { get; } = new();
        public int? HoldFrom { get; set; }
        public TaskCompletionSource? Hold { get; set; }
        public int ProbesDisposed;
        /// <summary>The reply per address (the bufferbloat tab pings two at once); null: the shared Replies queue.</summary>
        public Func<IPAddress, double?>? ReplyFor { get; set; }
        /// <summary>The byte counters each read returns (received, sent), in order; the last one repeats.</summary>
        public Queue<(long, long)> Bytes { get; } = new();
        (long, long) _lastBytes;
        public (long Received, long Sent) Traffic() => _lastBytes = Bytes.Count > 0 ? Bytes.Dequeue() : _lastBytes;

        public bool TraceRunning { get; set; }
        public ILatencyTrace StartTrace()
        {
            Interlocked.Increment(ref TraceStarts);
            if (StartError is not null) throw StartError;
            return Trace!;
        }

        public IRawMouseSource StartRawMouse()
        {
            if (RawError is not null) throw RawError;
            var m = new FakeMouse();
            lock (Mice) Mice.Add(m);
            return m;
        }

        public IReadOnlyList<PadDevice> Gamepads() => Pads.ToList();

        public IPadSource StartPad(PadDevice device)
        {
            if (PadError is not null) throw PadError;
            var p = new FakePad();
            PadSources.Add(p);
            return p;
        }

        public (double CoarsestMs, double FinestMs, double CurrentMs)? QueryTimer() => Timer;

        public SleepRun RunTimer(uint requested, int count, CancellationToken ct)
        {
            int n;
            lock (TimerRuns) { TimerRuns.Add((requested, count)); n = TimerRuns.Count; }
            if (TimerError is not null) throw TimerError;
            return new SleepRun(requested, requested == 0 ? 15.6 : requested / 10000.0, TimerMean?.Invoke(n) ?? 1.98, 1.5, 2.6, 0.2, new[] { 1.9, 2.0, 2.1 });
        }

        public WakeRun RunWake(int wakesPerCpu, CancellationToken ct)
        {
            int n;
            lock (WakeRuns) { WakeRuns.Add(wakesPerCpu); n = WakeRuns.Count; }
            if (WakeError is not null) throw WakeError;
            return Wake?.Invoke(n) ?? new WakeRun(new[] { (0, new[] { 20.0, 21, 19, 22 }), (1, new[] { 18.0, 400, 20, 19 }) });
        }

        public string? FrameCaptureExe() => Exe;

        public Task<FrameReport> CaptureFramesAsync(string program, int seconds, CancellationToken ct = default)
        {
            lock (Captures) Captures.Add((program, seconds));
            return CaptureError is not null ? Task.FromException<FrameReport>(CaptureError) : Task.FromResult(Report(program));
        }

        public IReadOnlyList<string> WindowedPrograms() => Windowed.ToList();
        public IReadOnlyList<IPAddress> Gateways() => Gates.ToList();

        public Task<IPAddress> ResolveAsync(string host, CancellationToken ct)
        {
            lock (Resolved) Resolved.Add(host);
            return ResolveError is not null ? Task.FromException<IPAddress>(ResolveError) : Task.FromResult(IPAddress.TryParse(host, out var ip) ? ip : IPAddress.Parse("10.0.0.7"));
        }

        public IPingProbe CreateProbe() => new FakeProbe(this);
    }

    static FrameReport Frames(string program, bool flip = true)
    {
        var times = Enumerable.Range(0, 300).Select(i => i % 50 == 0 ? 40.0 : 16.7).ToList();
        return new FrameReport(program, times.Count, times.Sum() / 1000, 58.2, 40.1, 30.0, 16.7, 40.0, 6,
            new[] { new PresentModeShare(flip ? "Hardware: Independent Flip" : "Composed: Flip", 1.0) }, 0.0, times);
    }

    static RunTimes Runs(long count, double maxUs, double totalMs = 1) => new(count, maxUs, totalMs);

    static LatencyReport Report(TimeSpan? elapsed = null, double driverMaxUs = 200, double timerMaxUs = 300, long timerSamples = 50, long faults = 0) => new(
        elapsed ?? TimeSpan.FromMinutes(2), timerSamples, timerMaxUs, 120,
        new[]
        {
            new LatencyRow("fast.sys", Runs(10, 50), Runs(10, driverMaxUs), new[] { new CpuShare(3, 62), new CpuShare(4, 30), new CpuShare(5, 4), new CpuShare(6, 2), new CpuShare(7, 1), new CpuShare(8, 1) }),
            new LatencyRow("isr.sys", Runs(5, 900), Runs(0, 0), new[] { new CpuShare(2, 5) }),
            new LatencyRow("small.sys", Runs(0, 0), Runs(3, 100), new[] { new CpuShare(1, 3) }),
        }.OrderByDescending(r => r.MaxUs).ToList(),
        new[] { new LatencyRow("CPU 0", Runs(100, 80), Runs(100, 120)) },
        faults, faults == 0 ? Array.Empty<FaultRow>() : Enumerable.Range(0, 20).Select(i => new FaultRow($"proc{i}", 100 - i)).ToList());

    static LatencyPageViewModel NewPage(FakeLatency svc, bool admin = true) => new(svc, () => admin);

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    static async Task Toggle(LatencyPageViewModel page)
    {
        var running = page.IsRunning;
        page.ToggleCommand.Execute(null);
        await WaitUntil(() => page.IsRunning != running);
        await Task.Delay(30);
    }

    // ---------- the page: the trace ----------

    [Fact]
    public void ANewPageMeasuresNothingAndOnlyOffersTheMeasurementToAnAdministrator()
    {
        var svc = new FakeLatency();
        var admin = NewPage(svc);
        var user = NewPage(svc, admin: false);

        Assert.False(admin.IsRunning);
        Assert.Equal(Txt.LatencyStart, admin.ToggleText);
        Assert.Equal("", admin.Verdict);
        Assert.False(admin.HasReport);
        Assert.True(admin.IsDpcTab);
        Assert.Equal(0, svc.TraceStarts);
        Assert.True(admin.ToggleCommand.CanExecute(null));
        Assert.False(admin.NeedsAdmin);
        Assert.False(user.ToggleCommand.CanExecute(null));
        Assert.True(user.NeedsAdmin);
    }

    [Fact]
    public async Task StartingTheMeasurementReadsTheFirstReportAtOnceAndStopsItWhenToggledAgain()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(), modules: 120) };
        var page = NewPage(svc);

        await Toggle(page);

        Assert.True(page.IsRunning);
        Assert.Equal(Txt.LatencyStop, page.ToggleText);
        Assert.True(page.HasReport);
        Assert.Null(page.NoDriverNames);
        Assert.Equal(Txt.LatencyElapsed(TimeSpan.FromMinutes(2), true), page.Elapsed);
        Assert.False(page.IsRefreshing); // the page is not shown: no refresh timer

        await Toggle(page);

        Assert.False(page.IsRunning);
        Assert.Equal(1, svc.Trace.Disposals);
        Assert.Equal(Txt.LatencyElapsed(TimeSpan.FromMinutes(2), false), page.Elapsed);
        Assert.True(page.HasReport); // the last figures stay
    }

    [Fact]
    public async Task WhenWindowsHidesTheDriverAddressesThePageSaysSo()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(), modules: 0) };
        var page = NewPage(svc);

        await Toggle(page);

        Assert.Equal(Txt.LatencyNoDriverNames, page.NoDriverNames);
    }

    [Fact]
    public async Task AMeasurementThatCannotStartIsAnErrorToastAndNotRunning()
    {
        var svc = new FakeLatency { StartError = new InvalidOperationException("access denied") };
        var page = NewPage(svc);

        page.ToggleCommand.Execute(null);
        await WaitUntil(() => svc.TraceStarts == 1 && Toasted().Count > 0);

        var toast = Assert.Single(Toasted());
        Assert.Equal(Txt.LatencyStartFailed("access denied"), toast.Message);
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.False(page.IsRunning);
        Assert.Equal(Txt.LatencyStart, page.ToggleText);
    }

    [Fact]
    public async Task TheRefreshTimerRunsOnlyWhileTheMeasurementRunsAndThePageIsShown()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(), 120) };
        var page = NewPage(svc);
        page.OnShown(true);
        Assert.False(page.IsRefreshing); // nothing running yet

        await Toggle(page);
        Assert.True(page.IsRefreshing);

        page.OnShown(false);
        Assert.False(page.IsRefreshing);
        var reports = svc.Trace.Reports;
        page.OnShown(true); // coming back reads the totals again at once
        Assert.True(page.IsRefreshing);
        Assert.True(svc.Trace.Reports > reports);

        await Toggle(page);
        Assert.False(page.IsRefreshing);
    }

    [Fact]
    public async Task UpdateReadsTheTraceAgainAndAHiddenPageStopsTheMouseAndThePing()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(), 120) };
        var page = NewPage(svc);
        await Toggle(page);

        svc.Trace.Current = Report(elapsed: TimeSpan.FromMinutes(5), driverMaxUs: 1500);
        page.Update();
        Assert.Equal(Txt.LatencyElapsed(TimeSpan.FromMinutes(5), true), page.Elapsed);

        page.Mouse.LogCommand.Execute(null);
        page.OnShown(false);
        Assert.True(svc.Mice[0].Disposed); // raw input only while the page is open
    }

    [Fact]
    public async Task TheVerdictNamesASlowDriverThenASlowTimerThenAShortRunThenAllClear()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(driverMaxUs: 1500), 120) };
        var page = NewPage(svc);
        await Toggle(page);
        Assert.Equal(Txt.LatencySlowDriver("fast.sys", 1500), page.Verdict);
        Assert.True(page.VerdictIsWarning);

        svc.Trace.Current = Report(driverMaxUs: 200, timerMaxUs: 1200);
        page.Update();
        Assert.Equal(Txt.LatencySlowTimer(1200), page.Verdict);
        Assert.True(page.VerdictIsWarning);

        svc.Trace.Current = Report(elapsed: TimeSpan.FromSeconds(10));
        page.Update();
        Assert.Equal(Txt.LatencyTooShort, page.Verdict);
        Assert.False(page.VerdictIsWarning);

        svc.Trace.Current = Report(elapsed: TimeSpan.FromSeconds(30));
        page.Update();
        Assert.Equal(Txt.LatencyGood, page.Verdict);
    }

    [Fact]
    public async Task TheTilesShowTheWorstDpcIsrTimerAndFaultsWithTheirDrivers()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(driverMaxUs: 400, timerMaxUs: 700, faults: 30), 120) };
        var page = NewPage(svc);

        await Toggle(page);

        Assert.Equal(Txt.Microseconds(700), page.TimerValue);
        Assert.Equal(Txt.LatencyAverage(120), page.TimerDetail);
        Assert.Equal(700, page.TimerUs);
        Assert.Equal(Txt.Microseconds(400), page.DpcValue);
        Assert.Equal("fast.sys", page.DpcDetail);
        Assert.Equal(400, page.DpcUs);
        Assert.Equal(Txt.Microseconds(900), page.IsrValue);
        Assert.Equal("isr.sys", page.IsrDetail);
        Assert.Equal("30", page.FaultsValue);
        Assert.Equal(Txt.LatencyFaultsTop("proc0"), page.FaultsDetail);
        Assert.Equal(15, page.Faults.Count);                       // the top 15 processes
        Assert.False(page.NoFaults);
        Assert.Equal(new[] { "isr.sys", "fast.sys", "small.sys" }.OrderBy(x => x), page.Drivers.Select(d => d.Name).OrderBy(x => x));
        Assert.Equal(new[] { "CPU 0" }, page.Cpus.Select(c => c.Name));
    }

    [Fact]
    public async Task WithoutTimerSamplesAndFaultsTheTilesShowDashesAndNoFaultsIsTrue()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(timerSamples: 0), 120) };
        var page = NewPage(svc);

        await Toggle(page);

        Assert.Equal("–", page.TimerValue);
        Assert.Equal("", page.TimerDetail);
        Assert.Equal(0, page.TimerUs);
        Assert.Equal("0", page.FaultsValue);
        Assert.True(page.NoFaults);
        Assert.Equal("", page.FaultsDetail);
    }

    [Fact]
    public void ADriverRowShowsItsCountsTimesAndTheProcessorsItRanOn()
    {
        var row = Report().Drivers.First(d => d.Name == "fast.sys");
        var vm = new LatencyRowViewModel(row);

        Assert.Equal("fast.sys", vm.Name);
        Assert.Equal("10", vm.Isrs);
        Assert.Equal(Txt.Microseconds(50), vm.IsrMax);
        Assert.Equal(Txt.Milliseconds(1), vm.DpcTotal);
        Assert.Equal("3 (62 %) · 4 (30 %) · 5 (4 %) · 6 (2 %) · +2", vm.RunsOn);
        Assert.Contains("CPU 3: 62 routines", vm.RunsOnTip);
        Assert.False(vm.IsSlow);
        var isr = new LatencyRowViewModel(Report().Drivers.First(d => d.Name == "isr.sys"));
        Assert.Equal("", isr.DpcMax);       // no DPCs: nothing shown
        Assert.Equal("2", isr.RunsOn);      // one processor: just its number
        Assert.False(isr.IsSlow);
        Assert.True(new LatencyRowViewModel(Report(driverMaxUs: 1000).Drivers.First(d => d.Name == "fast.sys")).IsSlow);
        Assert.Equal("", new LatencyRowViewModel(Report().Cpus[0]).RunsOn);
    }

    // ---------- tabs ----------

    [Fact]
    public async Task SelectingATabShowsItAndRefreshesWhatThatTabNeeds()
    {
        var svc = new FakeLatency();
        svc.Windowed.Add("game.exe");
        var page = NewPage(svc);

        page.SelectTabCommand.Execute("timer");
        Assert.True(page.IsTimerTab);
        Assert.False(page.IsDpcTab);
        Assert.False(page.Tabs[0].IsSelected);
        svc.Timer = (15.6, 0.5, 0.5);
        var raised = new List<string?>();
        page.Timer.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        page.SelectTabCommand.Execute("timer");
        Assert.Contains(nameof(TimerBenchViewModel.Resolution), raised); // the tab asks the timer line to be read again
        Assert.Equal(Txt.TimerNow(0.5, 0.5, 15.6), page.Timer.Resolution);

        page.SelectTabCommand.Execute("frames");
        Assert.True(page.IsFramesTab);
        Assert.Equal(new[] { "game.exe" }, page.Frames.Programs);

        svc.Gates.Clear();
        page.SelectTabCommand.Execute("ping");
        Assert.True(page.IsPingTab);
        Assert.DoesNotContain(page.Ping.Hosts, h => h.Label.StartsWith(Txt.PingRouter, StringComparison.Ordinal));

        page.SelectTabCommand.Execute("mouse");
        Assert.True(page.IsMouseTab);
        await Task.Yield();
    }

    [Fact]
    public async Task LeavingTheMouseTabStopsTheRecordingAndLeavingThePingTabStopsThePing()
    {
        var svc = new FakeLatency();
        var page = NewPage(svc);
        page.SelectTabCommand.Execute("mouse");
        page.Mouse.LogCommand.Execute(null);
        Assert.False(svc.Mice[0].Disposed);

        page.SelectTabCommand.Execute("dpc");
        Assert.True(svc.Mice[0].Disposed);

        page.SelectTabCommand.Execute("ping");
        page.Ping.Duration = new Choice<int>("30 s", 30);
        page.Ping.Interval = page.Ping.Intervals[0];
        page.Ping.ToggleCommand.Execute(null);
        await WaitUntil(() => page.Ping.IsRunning && svc.Probed.Count > 0);
        page.SelectTabCommand.Execute("timer");
        await WaitUntil(() => !page.Ping.IsRunning);
        Assert.Equal(1, svc.ProbesDisposed);
    }

    // ---------- Ping ----------

    [Fact]
    public void PingOffersTheRouterAndThreePublicHostsAndValidatesWhatIsTyped()
    {
        var svc = new FakeLatency();
        svc.Gates.Add(IPAddress.Parse("fe80::1"));
        var ping = new PingTestViewModel(svc);

        Assert.Equal(new[] { Txt.PingRouter + " · 192.168.1.1", Txt.PingRouter + " · fe80::1", "Cloudflare · 1.1.1.1", "Google · 8.8.8.8", "Quad9 · 9.9.9.9" },
            ping.Hosts.Select(h => h.Label));
        Assert.Equal("192.168.1.1", ping.Host);   // the router first
        Assert.True(ping.ToggleCommand.CanExecute(null));
        Assert.True(ping.IsIdle);
        Assert.Equal(Txt.PingStart, ping.ToggleText);

        ping.Host = "not a host!";
        Assert.Equal(Txt.PingInvalidHost, ping.HostError);
        Assert.False(ping.ToggleCommand.CanExecute(null));
        ping.Host = "  ";
        Assert.Null(ping.HostError); // empty: no message, but nothing to start
        Assert.False(ping.ToggleCommand.CanExecute(null));
        ping.PickedHost = ping.Hosts.First(h => h.Value == "8.8.8.8");
        Assert.Equal("8.8.8.8", ping.Host);
        Assert.True(ping.ToggleCommand.CanExecute(null));

        svc.Gates.Clear();
        ping.RefreshHosts();
        Assert.Equal(3, ping.Hosts.Count);
    }

    [Fact]
    public async Task APingRunResolvesTheHostProbesOnceUncountedThenTheScheduledNumberAndShowsTheStatistics()
    {
        var svc = new FakeLatency();
        foreach (var r in new double?[] { 99, 10, 12, null, 14 }) svc.Replies.Enqueue(r); // the first is the warm-up and not counted
        var ping = new PingTestViewModel(svc) { Host = " 8.8.8.8 ", Duration = new Choice<int>("1 s", 1) };
        ping.Interval = ping.Intervals[0]; // 250 ms: 4 pings in 1 s

        ping.ToggleCommand.Execute(null);
        await WaitUntil(() => ping.IsRunning);
        Assert.Equal(Txt.PingStop, ping.ToggleText);
        await WaitUntil(() => ping.IsIdle);

        Assert.Equal(new[] { "8.8.8.8" }, svc.Resolved);                        // trimmed
        Assert.Equal(5, svc.Probed.Count);                                      // warm-up + 4
        Assert.Equal(Txt.PingDone("8.8.8.8", 4), ping.Status);
        Assert.False(ping.IsError);
        Assert.True(ping.HasStats);
        Assert.Contains(ping.Stats, r => r.Label == Txt.PingRepliesLabel && r.Value == Txt.PingReplies(3, 4, 25));
        Assert.Contains(ping.Stats, r => r.Label == Txt.PingRoundTripLabel && r.Value == Txt.PingRoundTrip(10, 12, 14));
        Assert.Equal(3, ping.Series![0].Count);   // the lost reply has no point
        Assert.Single(ping.Marks!);               // and a mark
        Assert.Equal(1, svc.ProbesDisposed);
    }

    [Fact]
    public async Task AHostThatCannotBeResolvedIsAnErrorAndNothingIsProbed()
    {
        var svc = new FakeLatency { ResolveError = new InvalidOperationException("nope has no address.") };
        var ping = new PingTestViewModel(svc) { Host = "nope.example" };

        ping.ToggleCommand.Execute(null);
        await WaitUntil(() => ping.IsError);
        await WaitUntil(() => ping.IsIdle);

        Assert.Equal(Txt.PingResolveFailed("nope.example", "nope has no address."), ping.Status);
        Assert.Empty(svc.Probed);
    }

    [Fact]
    public async Task StoppingAPingRunSaysHowManyWereSent()
    {
        var svc = new FakeLatency();
        var ping = new PingTestViewModel(svc) { Host = "1.1.1.1", Duration = new Choice<int>("30 s", 30) };
        ping.Interval = ping.Intervals[0];

        ping.ToggleCommand.Execute(null);
        await WaitUntil(() => ping.IsRunning && svc.Probed.Count >= 3);
        ping.ToggleCommand.Execute(null); // the same button stops it
        await WaitUntil(() => ping.IsIdle);

        Assert.Matches(@"^Stopped after \d+ pings\.$", ping.Status);
        Assert.False(ping.IsError);
        ping.Stop(); // nothing running: harmless
    }

    [Fact]
    public async Task StoppingWhileAReplyIsStillComingStopsAfterItInsteadOfSayingDone()
    {
        var svc = new FakeLatency { HoldFrom = 2, Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var ping = new PingTestViewModel(svc) { Host = "1.1.1.1", Duration = new Choice<int>("30 s", 30) };
        ping.Interval = ping.Intervals[0];

        ping.ToggleCommand.Execute(null);
        await WaitUntil(() => svc.Probed.Count >= 2); // the warm-up came back, the first counted probe is waiting
        ping.Stop();
        svc.Hold.SetResult();
        await WaitUntil(() => ping.IsIdle);

        Assert.Equal(Txt.PingStopped(1), ping.Status);
    }

    // ---------- Timer ----------

    [Fact]
    public async Task TheTimerBenchRunsTheChosenRequestAndCountAndKeepsTheRuns()
    {
        var svc = new FakeLatency();
        var bench = new TimerBenchViewModel(svc);
        Assert.Equal(Txt.TimerNow(15.6, 0.5, 15.6), bench.Resolution);
        Assert.Equal(0u, bench.Request.Value);
        Assert.Equal(200, bench.Count.Value);

        bench.Request = bench.Requests.First(r => r.Value == 5000);
        bench.Count = bench.Counts.First(c => c.Value == 500);
        bench.RunCommand.Execute(null);
        await WaitUntil(() => bench.Runs.Count == 1 && bench.RunCommand.CanExecute(null));

        Assert.Equal((5000u, 500), Assert.Single(svc.TimerRuns));
        Assert.Equal(Txt.TimerRunLabel(bench.Request.Label, 0.5), bench.Runs[0].Label);
        Assert.Equal(Txt.TimerRunValue(1.98, 1.5, 2.6, 0.2), bench.Runs[0].Value);
        Assert.Equal(3, bench.Series![0].Count);

        bench.Request = bench.Requests[0];
        bench.RunCommand.Execute(null);
        await WaitUntil(() => bench.Runs.Count == 2 && bench.RunCommand.CanExecute(null));
        Assert.Contains("As it is now", bench.Runs[0].Label); // the newest first
    }

    [Fact]
    public async Task ATimerRunThatFailsIsAToastAndTheButtonComesBack()
    {
        var svc = new FakeLatency { TimerError = new InvalidOperationException("no timer") };
        var bench = new TimerBenchViewModel(svc);

        bench.RunCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1 && bench.RunCommand.CanExecute(null));

        Assert.Equal("no timer", Toasted()[0].Message);
        Assert.Equal(ToastKind.Error, Toasted()[0].Kind);
        Assert.Empty(bench.Runs);
        svc.Timer = null;
        bench.Refresh();
        Assert.Equal("", bench.Resolution);
    }

    // ---------- Bufferbloat ----------

    static BufferbloatViewModel NewBloat(FakeLatency svc) => new(svc) { Pings = 20, Interval = TimeSpan.FromMilliseconds(1) };

    static async Task Step(BufferbloatViewModel bloat, System.Windows.Input.ICommand command)
    {
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        await WaitUntil(() => bloat.IsIdle);
    }

    [Fact]
    public async Task BufferbloatGradesEachLoadedStepAgainstIdleAndSaysWhatToDo()
    {
        var svc = new FakeLatency();
        var router = svc.Gates[0];
        var load = 0.0;  // ms the load adds on the internet path
        svc.ReplyFor = a => a.Equals(router) ? 1.0 : 15.0 + load;
        var bloat = NewBloat(svc);
        Assert.False(bloat.HasRows);

        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((1_000, 1_000)); // idle: nothing moves
        await Step(bloat, bloat.IdleCommand);
        Assert.Equal(Txt.BloatPhaseDone(BloatPhase.Idle), bloat.Status);
        Assert.Equal("1.1.1.1", Assert.Single(svc.Resolved));
        Assert.Contains(svc.Probed, p => p.Equals(router));   // both hosts pinged
        Assert.Contains(svc.Probed, p => p.Equals(IPAddress.Parse("1.1.1.1")));
        Assert.StartsWith("Internet 15.0 ms", bloat.Rows.Single().Value);

        load = 45;
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((1_000_000_000, 0)); // a big download during the step
        await Step(bloat, bloat.DownloadCommand);
        var grade = bloat.Rows.Single(r => r.Label == Txt.BloatGradeLabel(BloatPhase.Download));
        Assert.Equal(Txt.BloatGradeValue(BloatGrade.B, 45), grade.Value);
        Assert.Contains(Txt.BloatFix, bloat.Advice);
        Assert.DoesNotContain(Txt.BloatLocal, bloat.Advice); // the router stayed at 1 ms

        // an upload that never loaded the link says so instead of grading
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((0, 0));
        await Step(bloat, bloat.UploadCommand);
        Assert.Equal("–", bloat.Rows.Single(r => r.Label == Txt.BloatGradeLabel(BloatPhase.Upload)).Value);
        Assert.Contains("wasn't loaded", bloat.Advice);
        Assert.Equal(6, svc.ProbesDisposed); // two probes per step, every one disposed
    }

    [Fact]
    public async Task BufferbloatSeesALocalQueueAndAGoodLinkAndANewIdleClearsOldSteps()
    {
        var svc = new FakeLatency();
        var router = svc.Gates[0];
        var load = 0.0;
        svc.ReplyFor = a => (a.Equals(router) ? 1.0 : 15.0) + load;
        var bloat = NewBloat(svc);
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((0, 0));
        await Step(bloat, bloat.IdleCommand);
        load = 3;  // A+: a good link
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((500_000_000, 0));
        await Step(bloat, bloat.DownloadCommand);
        Assert.Equal(Txt.BloatGood, bloat.Advice);
        load = 80; // the router rises as much: the queue is on the local link
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((500_000_000, 0));
        await Step(bloat, bloat.DownloadCommand);
        Assert.Contains(Txt.BloatLocal, bloat.Advice);
        Assert.Contains(Txt.BloatFix, bloat.Advice);

        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((0, 0));
        await Step(bloat, bloat.IdleCommand);
        Assert.Single(bloat.Rows);    // the loaded step belonged to the old baseline
        Assert.Equal("", bloat.Advice);
    }

    [Fact]
    public async Task BufferbloatNeedsIdleFirstRefusesABadHostAndStopsOnLeavingTheTab()
    {
        var svc = new FakeLatency();
        var bloat = NewBloat(svc);
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((900_000_000, 0));
        await Step(bloat, bloat.DownloadCommand);
        Assert.Equal(Txt.BloatNeedIdle, bloat.Status);
        Assert.DoesNotContain(bloat.Rows, r => r.Label.StartsWith("Grade", StringComparison.Ordinal));

        svc.ReplyFor = _ => null; // a firewall eats every echo
        svc.Bytes.Enqueue((0, 0)); svc.Bytes.Enqueue((0, 0));
        await Step(bloat, bloat.IdleCommand);
        Assert.True(bloat.IsError);
        Assert.Equal(Txt.BloatNoReply("1.1.1.1"), bloat.Status);
        svc.ReplyFor = null;

        bloat.Host = "not a host!";
        Assert.Equal(Txt.PingInvalidHost, bloat.HostError);
        Assert.False(bloat.IdleCommand.CanExecute(null));
        bloat.Host = "example.org";
        svc.ResolveError = new System.Net.Sockets.SocketException(11001);
        await Step(bloat, bloat.IdleCommand);
        Assert.True(bloat.IsError);
        svc.ResolveError = null;

        var page = NewPage(svc);
        page.SelectTabCommand.Execute("bufferbloat");
        Assert.True(page.IsBloatTab);
        page.Bloat.Interval = TimeSpan.FromMilliseconds(200);
        page.Bloat.IdleCommand.Execute(null);
        await WaitUntil(() => page.Bloat.IsRunning && svc.Probed.Count > 4);
        page.SelectTabCommand.Execute("ping");
        await WaitUntil(() => page.Bloat.IsIdle);
        Assert.False(page.Bloat.IsRunning);
        Assert.Equal(Txt.BloatStopped, page.Bloat.Status);
        Assert.False(page.Bloat.HasRows); // a stopped step isn't kept
    }

    // ---------- Controller ----------

    static PadSample Pad(double ms, double lx = 0, double ly = 0, double rx = 0, double ry = 0, double l2 = 0, double r2 = 0, PadButtons b = PadButtons.None) =>
        new(ms, lx, ly, rx, ry, l2, r2, b);

    [Fact]
    public void TheControllerTabListsPadsAndLeavingItStopsReading()
    {
        var svc = new FakeLatency();
        var page = NewPage(svc);
        page.SelectTabCommand.Execute("controller");
        Assert.True(page.IsControllerTab);
        Assert.False(page.IsMouseTab);
        var pad = page.Controller;
        Assert.Equal("DualShock 4", pad.Device!.Label);
        Assert.Equal(Txt.PadIdle, pad.Status);
        pad.TestCommand.Execute(null);
        Assert.False(svc.PadSources[0].Disposed);
        page.SelectTabCommand.Execute("timer");
        Assert.True(svc.PadSources[0].Disposed);
        Assert.True(pad.IsIdle);

        svc.Pads.Clear();
        page.SelectTabCommand.Execute("controller");
        Assert.Null(pad.Device);
        Assert.Equal(Txt.PadNone, pad.Status);
        Assert.False(pad.TestCommand.CanExecute(null));
        Assert.False(pad.RestCommand.CanExecute(null));
    }

    [Fact]
    public void RestStopsByItselfAfterThreeSecondsAndShowsTheDrift()
    {
        var svc = new FakeLatency();
        var pad = new ControllerTestViewModel(svc);
        pad.Refresh();
        pad.RestCommand.Execute(null);
        Assert.Equal(Txt.PadResting, pad.Status);
        Assert.False(pad.TestCommand.CanExecute(null)); // busy resting
        var source = Assert.Single(svc.PadSources);
        for (var ms = 0; ms < 2000; ms += 4) source.Send(Pad(ms, lx: 0.08, ly: 0.06, rx: 0.01));
        pad.Tick();
        Assert.False(source.Disposed); // 2 s: not done yet
        Assert.StartsWith("Left", pad.Live);
        for (var ms = 2000; ms <= 3000; ms += 4) source.Send(Pad(ms, lx: 0.08, ly: 0.06, rx: 0.01));
        pad.Tick();
        Assert.True(source.Disposed);
        Assert.Equal(Txt.PadDone(751), pad.Status);
        Assert.Equal(Txt.PadRestValue(ControllerTest.Rest(new[] { (0.08, 0.06) })), pad.RestRows[0].Value);
        Assert.StartsWith("Drifts", pad.RestRows[0].Value);
        Assert.StartsWith("Steady", pad.RestRows[1].Value);
    }

    [Fact]
    public void TestRecordsUntilStopThenShowsCirclesTriggersButtonsAndRate()
    {
        var svc = new FakeLatency();
        var pad = new ControllerTestViewModel(svc);
        pad.Refresh();
        pad.TestCommand.Execute(null);
        Assert.Equal(Txt.PadStop, pad.TestText);
        var source = Assert.Single(svc.PadSources);
        for (var i = 0; i < 720; i++)
        {
            var a = i * Math.PI / 180;
            var b = i is > 100 and < 110 ? PadButtons.A : i is > 200 and < 210 ? PadButtons.Home : PadButtons.None;
            source.Send(Pad(i * 4, Math.Cos(a), Math.Sin(a), 0.9 * Math.Cos(a), 0.9 * Math.Sin(a), l2: i < 360 ? i / 359.0 : 0, r2: Math.Min(i / 720.0, 0.5), b: b));
        }
        pad.TestCommand.Execute(null);
        Assert.True(source.Disposed);
        Assert.Equal(Txt.PadTest, pad.TestText);
        var rows = pad.Results.ToDictionary(r => r.Label, r => r.Value);
        Assert.StartsWith("0.0 % off a circle", rows[Txt.PadLeftStick]);
        Assert.StartsWith("10.0 % off a circle", rows[Txt.PadRightStick]);
        Assert.StartsWith("Full travel", rows[Txt.PadLeftTrigger]);
        Assert.Contains("never reached the end", rows[Txt.PadRightTrigger]);
        Assert.Equal("Cross ×1, PS ×1", rows[Txt.PadButtonsLabel]); // PlayStation names on a DualShock 4
        Assert.Equal(Txt.PadRateValue(250, 4), rows[Txt.PadRate]);
        Assert.Equal(2, pad.Paths!.Count);
        Assert.Equal(720, pad.Paths[0].Count);
    }

    [Fact]
    public void ATestWithTooFewReportsHasNoRateAndAFailureStopsReading()
    {
        var svc = new FakeLatency();
        var pad = new ControllerTestViewModel(svc);
        pad.Refresh();
        pad.TestCommand.Execute(null);
        for (var i = 0; i < 5; i++) svc.PadSources[0].Send(Pad(i * 8));
        pad.TestCommand.Execute(null);
        Assert.Equal(Txt.PadNoRate, pad.Results.Single(r => r.Label == Txt.PadRate).Value);

        pad.TestCommand.Execute(null);
        svc.PadSources[1].Fail("gone");
        pad.Tick();
        Assert.True(svc.PadSources[1].Disposed);
        Assert.Equal(Txt.PadFailed("gone"), pad.Status);
        Assert.True(pad.IsIdle);

        pad.TestCommand.Execute(null);
        pad.TestCommand.Execute(null); // nothing arrived
        Assert.Equal(Txt.PadNothing, pad.Status);

        svc.PadError = new System.ComponentModel.Win32Exception(5);
        pad.RestCommand.Execute(null);
        Assert.StartsWith(Txt.PadFailed("")[..10], pad.Status);
        Assert.True(pad.IsIdle);
    }

    // ---------- Mouse ----------

    [Fact]
    public void LoggingRecordsReportsUntilF2ThenShowsTheStatisticsAndTheGraph()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);
        Assert.Equal(Txt.MouseIdle, mouse.Status);
        Assert.False(mouse.SaveCommand.CanExecute(null));

        mouse.LogCommand.Execute(null);
        var raw = Assert.Single(svc.Mice);
        Assert.Equal(Txt.MouseRecordingNoLive, mouse.Status);
        Assert.Equal(Txt.MouseLogStop, mouse.LogText);
        Assert.False(mouse.MeasureCommand.CanExecute(null));    // busy
        Assert.True(mouse.LogCommand.CanExecute(null));          // the same button stops
        for (var i = 0; i < 50; i++) raw.Send(5000 + i * 1.0, 3, 1);    // 1 kHz, the clock does not start at zero
        raw.Send(5060, 0, 0);                                    // no movement: not a sample
        Assert.Empty(mouse.Stats);                               // nothing computed while recording
        mouse.RangeStart = "2";                                  // typing a range meanwhile does not compute either
        Assert.Empty(mouse.Stats);
        mouse.RangeStart = "";

        raw.PressF2();

        Assert.True(raw.Disposed);
        Assert.Equal(Txt.MouseDone(50), mouse.Status);
        Assert.Equal(Txt.MouseLog, mouse.LogText);
        Assert.Contains(mouse.Stats, r => r.Label == "Report rate" && r.Value == "1,000 Hz");
        Assert.Contains(mouse.Stats, r => r.Label == "Reports" && r.Value.Contains(" in 0.0", StringComparison.Ordinal)); // time counts from the first report
        Assert.NotEmpty(mouse.Series![0]);
        Assert.All(mouse.Series[0], p => Assert.True(p.X < 100, $"x = {p.X}")); // the graph's time starts at the first report
        Assert.True(mouse.SaveCommand.CanExecute(null));
        Assert.True(mouse.MeasureCommand.CanExecute(null));
    }

    [Fact]
    public void ASecondRecordingStartsEmptyInsteadOfAddingToTheFirst()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);
        mouse.LogCommand.Execute(null);
        for (var i = 0; i < 40; i++) svc.Mice[0].Send(i, 2, 1);
        mouse.LogCommand.Execute(null);
        Assert.Equal(Txt.MouseDone(40), mouse.Status);

        mouse.LogCommand.Execute(null);
        for (var i = 0; i < 10; i++) svc.Mice[1].Send(i, 2, 1);
        mouse.LogCommand.Execute(null);

        Assert.Equal(Txt.MouseDone(10), mouse.Status);
    }

    [Fact]
    public void CollectingStartsWithTheLeftButtonAndStopsWhenItIsReleased()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);

        mouse.CollectCommand.Execute(null);
        var raw = Assert.Single(svc.Mice);
        Assert.Equal(Txt.MouseArmedCollect, mouse.Status);
        raw.Send(0, 5, 0);                 // before the button: ignored
        raw.Send(1, 5, 0, 0x0001);         // left down: starts, this report counts
        Assert.Equal(Txt.MouseRecordingNoLive, mouse.Status);
        for (var i = 2; i < 30; i++) raw.Send(i, 5, 2);
        raw.Send(30, 5, 2, 0x0002);        // left up: finishes

        Assert.True(raw.Disposed);
        Assert.Equal(Txt.MouseDone(30), mouse.Status); // the report that releases the button counts too
        Assert.NotEmpty(mouse.Stats);
    }

    [Fact]
    public void MeasuringNeedsADistanceInRangeAndThenGivesTheCpi()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);

        foreach (var bad in new[] { "abc", "0", "-3", "201" })
        {
            mouse.Distance = bad;
            mouse.MeasureCommand.Execute(null);
            Assert.Equal(Txt.MouseDistanceInvalid, mouse.Status);
        }
        Assert.Empty(svc.Mice); // raw input was never started

        mouse.Distance = "10";
        mouse.MeasureCommand.Execute(null);
        var raw = Assert.Single(svc.Mice);
        Assert.Equal(Txt.MouseArmedMeasure("10"), mouse.Status);
        raw.Send(0, 0, 0, 0x0001);         // left down, no movement yet
        Assert.Equal(Txt.MouseMeasuring, mouse.Status);
        for (var i = 1; i <= 100; i++) raw.Send(i, 10, 0);   // 1000 counts along X
        raw.Send(101, 0, 0, 0x0002);

        Assert.StartsWith("About ", mouse.Status);
        Assert.NotEqual("—", mouse.Cpi);
        Assert.Equal(Txt.MouseMeasured(double.Parse(mouse.Cpi, System.Globalization.CultureInfo.CurrentCulture)), mouse.Status);
        Assert.Contains(mouse.Stats, r => r.Label == "CPI" && r.Value == mouse.Cpi);
    }

    [Fact]
    public void CancelDisarmsAndRawInputThatCannotBeRegisteredIsAMessageNotACrash()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);
        mouse.CollectCommand.Execute(null);
        Assert.True(mouse.CancelCommand.CanExecute(null));

        mouse.CancelCommand.Execute(null);

        Assert.True(svc.Mice[0].Disposed);
        Assert.Equal(Txt.MouseIdle, mouse.Status);
        Assert.False(mouse.CancelCommand.CanExecute(null));
        Assert.True(mouse.CollectCommand.CanExecute(null));

        svc.RawError = new InvalidOperationException("The window has no handle yet.");
        mouse.CollectCommand.Execute(null);
        Assert.Equal("The window has no handle yet.", mouse.Status);
        Assert.True(mouse.CollectCommand.CanExecute(null)); // still idle
    }

    [Fact]
    public void AnEndedRecordingWithTooFewReportsSaysNothingWasRecorded()
    {
        var svc = new FakeLatency();
        var mouse = new MouseTestViewModel(svc);
        mouse.LogCommand.Execute(null);
        svc.Mice[0].Send(0, 1, 1);

        mouse.LogCommand.Execute(null); // stop

        Assert.Equal(Txt.MouseNothing, mouse.Status);
    }

    [Fact]
    public void ARangeLimitsTheStatisticsAndSaysWhichPointsAreShown()
    {
        var mouse = new MouseTestViewModel(new FakeLatency());
        var samples = Enumerable.Range(0, 100).Select(i => new MouseSample(i * 1.0, 3, 1)).ToList();
        mouse.Show(samples, null, "file.csv");
        Assert.Equal(Txt.MouseLoaded(100, "file.csv"), mouse.Status);
        Assert.Contains(mouse.Stats, r => r.Label == "Reports" && r.Value.StartsWith("100 ", StringComparison.Ordinal));

        mouse.RangeStart = "11";
        mouse.RangeEnd = "30";

        Assert.Contains(mouse.Stats, r => r.Label == "Reports" && r.Value.StartsWith("20 ", StringComparison.Ordinal));
        Assert.StartsWith(Txt.MouseRangeNote(11, 30, 100), mouse.RangeNote);

        mouse.RangeStart = "";
        mouse.RangeEnd = "";
        Assert.Contains(mouse.Stats, r => r.Label == "Reports" && r.Value.StartsWith("100 ", StringComparison.Ordinal));
    }

    [Fact]
    public void TheGraphChoiceChangesTheAxesAndOnlyIntervalAndFrequencyCanHideStrayPoints()
    {
        var mouse = new MouseTestViewModel(new FakeLatency());
        mouse.Show(Enumerable.Range(0, 60).Select(i => new MouseSample(i * 1.0, 3, 1)).ToList(), null, "x");

        Assert.True(mouse.CanHideOutliers);                          // frequency is the first graph
        mouse.Graph = mouse.Graphs.First(g => g.Value == MouseGraph.XvsY);
        Assert.False(mouse.CanHideOutliers);
        Assert.Equal("X (counts)", mouse.XTitle);
        Assert.Equal("Y (counts)", mouse.YTitle);
        mouse.Graph = mouse.Graphs.First(g => g.Value == MouseGraph.XVelocity);
        Assert.Equal("Velocity (counts/ms)", mouse.YTitle);
        Assert.Equal("Time (ms)", mouse.XTitle);
        mouse.Style = mouse.Styles.First(s => s.Label == "Lines");
        Assert.Equal(PlotStyle.Lines, mouse.PlotStyle);
    }

    // ---------- Frames ----------

    [Fact]
    public void FramesNeedsPresentMonAnAdministratorAndAValidProgramName()
    {
        var svc = new FakeLatency();
        var ok = new FramesViewModel(svc, () => true);
        ok.Program = "game";
        Assert.False(ok.CaptureCommand.CanExecute(null)); // not an .exe name
        ok.Program = " game.exe ";
        Assert.True(ok.CaptureCommand.CanExecute(null));
        Assert.True(ok.Available);
        Assert.Null(ok.MissingNote);
        Assert.False(ok.NeedsAdmin);

        var user = new FramesViewModel(svc, () => false) { Program = "game.exe" };
        Assert.False(user.CaptureCommand.CanExecute(null));
        Assert.True(user.NeedsAdmin);

        svc.Exe = null;
        var missing = new FramesViewModel(svc, () => true) { Program = "game.exe" };
        Assert.False(missing.Available);
        Assert.NotNull(missing.MissingNote);
        Assert.False(missing.CaptureCommand.CanExecute(null));
        svc.Exe = @"C:\KOS\PresentMon.exe";
        missing.RefreshPrograms(); // PresentMon was installed meanwhile
        Assert.True(missing.Available);
        Assert.Null(missing.MissingNote);
    }

    [Fact]
    public void TheProgramsListHasEachWindowedProgramOnceInOrderAndPickingOneFillsTheName()
    {
        var svc = new FakeLatency();
        svc.Windowed.AddRange(new[] { "zeta.exe", "Alpha.exe", "alpha.exe", "mid.exe" });
        var frames = new FramesViewModel(svc, () => true);

        frames.RefreshPrograms();

        Assert.Equal(new[] { "Alpha.exe", "mid.exe", "zeta.exe" }, frames.Programs);
        frames.PickedProgram = "mid.exe";
        Assert.Equal("mid.exe", frames.Program);
    }

    [Fact]
    public async Task ACaptureAsksForTheTrimmedProgramAndDurationAndShowsTheResults()
    {
        var svc = new FakeLatency();
        var frames = new FramesViewModel(svc, () => true) { Program = " game.exe " };
        frames.Duration = frames.Durations[2]; // 60 s

        frames.CaptureCommand.Execute(null);
        await WaitUntil(() => frames.HasResults && frames.CaptureCommand.CanExecute(null));

        Assert.Equal(("game.exe", 60), Assert.Single(svc.Captures));
        Assert.False(frames.IsError);
        Assert.Contains(frames.Results, r => r.Label == "Average" && r.Value.StartsWith("58.2 FPS", StringComparison.Ordinal));
        Assert.Contains(frames.Results, r => r.Label == "Present mode");
        Assert.StartsWith("game.exe presents with independent flip", frames.Status);
        Assert.NotNull(frames.Series);
        Assert.True(frames.CanSave);
    }

    [Fact]
    public async Task AComposedPresentModeExplainsHowToGetIndependentFlip()
    {
        var svc = new FakeLatency { Report = p => Frames(p, flip: false) };
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };

        frames.CaptureCommand.Execute(null);
        await WaitUntil(() => frames.HasResults && frames.CaptureCommand.CanExecute(null));

        Assert.Contains("through the desktop compositor (Composed: Flip)", frames.Status);
    }

    [Fact]
    public async Task AFailedCaptureShowsTheReasonAndAllowsAnotherTry()
    {
        var svc = new FakeLatency { CaptureError = new InvalidOperationException("PresentMon wrote nothing.") };
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };

        frames.CaptureCommand.Execute(null);
        await WaitUntil(() => frames.IsError && frames.CaptureCommand.CanExecute(null));

        Assert.Equal("PresentMon wrote nothing.", frames.Status);
        Assert.False(frames.HasResults);
        Assert.False(frames.CanSave);
    }

    [Fact]
    public async Task ACaptureCanBeSavedListedRenamedAndDeleted()
    {
        var svc = new FakeLatency();
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };
        frames.CaptureCommand.Execute(null);
        await WaitUntil(() => frames.CanSave && frames.CaptureCommand.CanExecute(null));

        frames.SaveCaptureCommand.Execute(null);

        Assert.False(frames.CanSave);
        var row = Assert.Single(frames.Captures);
        Assert.True(frames.HasCaptures);
        Assert.StartsWith("game ·", row.Name);
        Assert.Equal("game.exe", row.Program);
        Assert.Contains(Toasted(), t => t.Message == Txt.FramesSaved(row.Name) && t.Kind == ToastKind.Success);

        frames.RenameCommand.Execute(row);          // first press: edit
        Assert.True(row.IsRenaming);
        Assert.Equal(row.Name, row.EditName);
        row.EditName = "Boss fight";
        frames.RenameCommand.Execute(row);          // second press: rename
        Assert.False(row.IsRenaming);
        Assert.Equal("Boss fight", row.Name);
        frames.ReloadCaptures();
        Assert.Equal("Boss fight", Assert.Single(frames.Captures).Name);

        frames.DeleteCommand.Execute(frames.Captures[0]);
        Assert.Empty(frames.Captures);
        Assert.False(frames.HasCaptures);
        Assert.Contains(Toasted(), t => t.Message == Txt.FramesDeleted("Boss fight"));
    }

    [Fact]
    public async Task LoadingASavedCaptureReplacesTheUnsavedOneSoItCannotBeSavedAnymore()
    {
        var svc = new FakeLatency();
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };
        frames.CaptureCommand.Execute(null);
        await WaitUntil(() => frames.CanSave && frames.CaptureCommand.CanExecute(null));
        frames.SaveCaptureCommand.Execute(null);
        frames.CaptureCommand.Execute(null);                       // a second capture, not saved yet
        await WaitUntil(() => frames.CanSave && frames.CaptureCommand.CanExecute(null));
        Assert.True(frames.SaveCaptureCommand.CanExecute(null));

        frames.LoadCaptureCommand.Execute(frames.Captures[0]);

        Assert.False(frames.CanSave);
        Assert.False(frames.SaveCaptureCommand.CanExecute(null));
    }

    [Fact]
    public async Task ASavedCaptureIsLoadedBackAndTwoToFourCapturesCanBeCompared()
    {
        var svc = new FakeLatency();
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };
        for (var i = 0; i < 3; i++)
        {
            frames.CaptureCommand.Execute(null);
            await WaitUntil(() => frames.CanSave && frames.CaptureCommand.CanExecute(null));
            frames.SaveCaptureCommand.Execute(null);
            await Task.Delay(1100); // the default name has the minute and the id the second: keep them apart
        }
        Assert.Equal(3, frames.Captures.Count);

        frames.LoadCaptureCommand.Execute(frames.Captures[0]);
        Assert.StartsWith("game ·", frames.Status);
        Assert.False(frames.CanSave);

        Assert.False(frames.CompareCommand.CanExecute(null));    // none ticked
        frames.Captures[0].IsPicked = true;
        Assert.False(frames.CompareCommand.CanExecute(null));    // one is not enough
        frames.Captures[1].IsPicked = true;
        frames.Captures[2].IsPicked = true;
        Assert.True(frames.CompareCommand.CanExecute(null));
        Assert.Equal(Txt.FramesPicked(3), frames.CapturesNote);

        frames.CompareCommand.Execute(null);

        Assert.True(frames.IsComparing);
        Assert.Equal(3, frames.CompareNames.Count);
        Assert.Contains(Txt.FramesReference, frames.CompareNames[0]);
        Assert.NotEmpty(frames.CompareRows);
        Assert.All(frames.CompareRows, r => Assert.Equal(3, r.Cells.Count));
        frames.CloseCompareCommand.Execute(null);
        Assert.False(frames.IsComparing);

        frames.ReloadCaptures(); // the ticks survive a reload
        Assert.Equal(3, frames.Captures.Count(r => r.IsPicked));
        Assert.True(frames.CompareCommand.CanExecute(null));
        frames.Captures[0].IsPicked = false;
        frames.Captures[1].IsPicked = false;
        Assert.False(frames.CompareCommand.CanExecute(null)); // unticking is tracked too
        Assert.Equal(Txt.FramesPicked(1), frames.CapturesNote);
    }

    [Fact]
    public void ComparingNeedsBetweenTwoAndFourCapturesWhoeverCallsIt()
    {
        var frames = new FramesViewModel(new FakeLatency(), () => true);
        SavedCapture One(int i) => FrameStore.FromReport(Frames("g" + i + ".exe"), 10, DateTime.Now.AddMinutes(i));

        frames.Compare(new[] { One(1) });
        Assert.False(frames.IsComparing);
        frames.Compare(Enumerable.Range(1, 5).Select(One).ToList());
        Assert.False(frames.IsComparing);
        frames.Compare(Enumerable.Range(1, 4).Select(One).ToList());
        Assert.True(frames.IsComparing);
    }

    [Fact]
    public async Task AutomaticSavingSavesRightAfterTheCaptureEnds()
    {
        var svc = new FakeLatency();
        var frames = new FramesViewModel(svc, () => true) { Program = "game.exe" };
        frames.AutoSave = true;
        try
        {
            frames.CaptureCommand.Execute(null);
            await WaitUntil(() => frames.Captures.Count == 1);
            Assert.False(frames.CanSave); // already saved
        }
        finally { frames.AutoSave = false; }
    }

    // ---------- the real wiring ----------

    [Fact]
    public void TheDefaultConstructorsUseTheRealServiceAndStillMeasureNothing()
    {
        Assert.Equal("latency", new LatencyPageViewModel().Key);
        Assert.False(new LatencyPageViewModel().IsRunning);
        Assert.Equal(Txt.MouseIdle, new MouseTestViewModel().Status);
    }
    // ---------- A/B (measure → apply → measure) ----------

    // ---------- Phase 18: where things are on the page ----------

    [Fact]
    public void TheTabsAreInTheDesignsOrder_AndDpcIsTheOneOpen()
    {
        var page = NewPage(new FakeLatency());
        Assert.Equal(new[] { "dpc", "frames", "mouse", "controller", "timer", "ping", "bufferbloat", "ab" }, page.Tabs.Select(t => t.Key));
        Assert.Equal("dpc", Assert.Single(page.Tabs, t => t.IsSelected).Key);
    }

    [Fact]
    public async Task TheStateCardSaysNothingWasMeasuredYet_ThenTheVerdict()
    {
        var svc = new FakeLatency { Trace = new FakeTrace(Report(driverMaxUs: 1500), 120) };
        var page = NewPage(svc);
        Assert.Equal(Txt.LatencyNothingYet, page.Headline);
        Assert.Equal("", page.Elapsed);
        await Toggle(page);
        Assert.NotEqual("", page.Elapsed);
        // the sentence is the verdict's first one and its advice is the line under it: nothing of the verdict is lost
        var (first, rest) = LatencyPageViewModel.Sentences(Txt.LatencySlowDriver("fast.sys", 1500));
        Assert.Equal((first, rest), (page.Headline, page.VerdictMore));
        Assert.EndsWith(".", first);
        Assert.NotEqual("", rest);
        Assert.Equal(page.Verdict, first + " " + rest);
        Assert.Equal(("a.sys ran 1,5 ms.", "Then more. And more."), LatencyPageViewModel.Sentences("a.sys ran 1,5 ms. Then more. And more."));
        Assert.Equal(("One sentence: no advice.", ""), LatencyPageViewModel.Sentences("One sentence: no advice."));

        // the card in the template: the sentence, how long, the (i) with the paragraph, and the dot that follows the verdict
        var xaml = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        Assert.Contains("<TextBlock Style=\"{StaticResource StateTitle}\" Text=\"{Binding Headline}\" />", xaml);
        Assert.Contains("Text=\"{Binding VerdictMore}\"", xaml);
        Assert.Contains("<DataTrigger Binding=\"{Binding HasReport}\" Value=\"True\"><Setter TargetName=\"dpcDot\" Property=\"Fill\" Value=\"{StaticResource TextBrush}\" /></DataTrigger>", xaml);
        Assert.Contains("<DataTrigger Binding=\"{Binding VerdictIsWarning}\" Value=\"True\"><Setter TargetName=\"dpcDot\" Property=\"Fill\" Value=\"{StaticResource WarningBrush}\" /></DataTrigger>", xaml);
        Assert.True(xaml.IndexOf("Binding HasReport}\" Value=\"True\"><Setter TargetName=\"dpcDot\"", StringComparison.Ordinal)
            < xaml.IndexOf("Binding VerdictIsWarning}\" Value=\"True\"><Setter TargetName=\"dpcDot\"", StringComparison.Ordinal)); // the later trigger wins: a warning stays a warning
    }

    [Fact]
    public void TheTablesShowTheColumnsThatDecide_UntilAllColumnsIsAsked()
    {
        var page = NewPage(new FakeLatency());
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.False(page.AllColumns);
        Assert.Equal(Txt.LatencyAllColumns, page.ColumnsText);
        page.ToggleColumnsCommand.Execute(null);
        Assert.True(page.AllColumns);
        Assert.Equal(Txt.LatencyFewerColumns, page.ColumnsText);
        Assert.Contains(nameof(page.AllColumns), raised);
        Assert.Contains(nameof(page.ColumnsText), raised);
        page.ToggleColumnsCommand.Execute(null);
        Assert.False(page.AllColumns);
        Assert.NotEqual(Txt.LatencyAllColumns, Txt.LatencyFewerColumns);

        // the two headers and the row hide the same three columns (the counts and the ISR total) while it is off
        var xaml = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        Assert.Equal(2, Count(xaml, "<DataTrigger Binding=\"{Binding DataContext.AllColumns, RelativeSource={RelativeSource AncestorType=StackPanel}}\" Value=\"False\">"));
        Assert.Equal(1, Count(xaml, "<DataTrigger Binding=\"{Binding DataContext.AllColumns, RelativeSource={RelativeSource AncestorType=ItemsControl}}\" Value=\"False\">"));
        foreach (var column in new[] { "Isrs", "IsrTotal", "Dpcs" })
        {
            Assert.Equal(3, Count(xaml, $"<ColumnDefinition x:Name=\"c{column}\" "));
            Assert.Equal(3, Count(xaml, $"<Setter TargetName=\"c{column}\" Property=\"Width\" Value=\"0\" />"));
            Assert.Equal(3, Count(xaml, $"<Setter TargetName=\"t{column}\" Property=\"Visibility\" Value=\"Collapsed\" />"));
        }
        Assert.Contains("Text=\"{Binding Isrs}\"", xaml);          // still there for All columns
        Assert.Contains("Text=\"{Binding IsrTotal}\"", xaml);
        Assert.Contains("Text=\"{Binding Dpcs}\"", xaml);
        Assert.Contains("Content=\"{Binding ColumnsText}\" Command=\"{Binding ToggleColumnsCommand}\"", xaml);
        // the processors and the processes are groups that start closed (no IsExpanded on them)
        Assert.Contains("<Expander Style=\"{StaticResource GroupCard}\" Header=\"{x:Static t:Txt.LatencyCpus}\" Padding=\"14,0,14,14\" Margin=\"0,0,0,10\">", xaml);
        Assert.Contains("<Expander Style=\"{StaticResource GroupCard}\" Header=\"{x:Static t:Txt.LatencyProcesses}\" Tag=\"{Binding FaultsValue}\" Padding=\"14,0,14,14\">", xaml);
    }

    static int Count(string text, string what) => text.Split(what).Length - 1;

    [Fact]
    public void NoTabHasItsParagraphOpen_EachIsBehindTheInfoIconOfItsControls()
    {
        var pages = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        var frames = AntiCheatViewModelTests.Source("Views", "FramesTemplates.xaml");
        foreach (var (note, xaml) in new[] { ("LatencyNote", pages), ("MouseNote", pages), ("PadNote", pages), ("TimerNote", pages), ("WakeNote", pages), ("PingNote", pages),
                     ("BloatNote", pages), ("AbNote", pages), ("FramesIntro", frames) })
        {
            Assert.Equal(1, Count(xaml, $"<ContentControl Content=\"{{x:Static t:Txt.{note}}}\" ContentTemplate=\"{{StaticResource NoteIcon}}\" Focusable=\"False\""));
            Assert.DoesNotContain($"Text=\"{{x:Static t:Txt.{note}}}\"", xaml);
        }
        // the icon: the whole text as its tooltip and as what a screen reader reads, reachable with Tab (InfoIcon)
        var icon = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        var at = icon.IndexOf("<DataTemplate x:Key=\"NoteIcon\">", StringComparison.Ordinal);
        Assert.True(at > 0);
        var template = icon[at..icon.IndexOf("</DataTemplate>", at, StringComparison.Ordinal)];
        Assert.Contains("Style=\"{StaticResource InfoIcon}\"", template);
        Assert.Contains("AutomationProperties.HelpText=\"{Binding}\"", template);
        Assert.Contains("<ToolTip MaxWidth=\"520\"><TextBlock Text=\"{Binding}\" TextWrapping=\"Wrap\" /></ToolTip>", template);
        // A/B: the icon is in the row of buttons, not in the rows the page disables while it runs (a disabled control shows no tooltip)
        var ab = pages[pages.IndexOf("Txt.AbCopy}", StringComparison.Ordinal)..];
        Assert.True(ab.IndexOf("Txt.AbNote}", StringComparison.Ordinal) < ab.IndexOf("</WrapPanel>", StringComparison.Ordinal));
        foreach (var note in new[] { Txt.LatencyNote, Txt.MouseNote, Txt.PadNote, Txt.TimerNote, Txt.WakeNote, Txt.PingNote, Txt.BloatNote, Txt.AbNote, Txt.FramesIntro })
            Assert.True(note.Length > 80); // the paragraphs themselves were not shortened into the icon
    }

    [Fact]
    public void ACapturesFourFiguresAreTiles_TheRestIsInDetails()
    {
        var tiles = FramesViewModel.TilesOf(Frames("game.exe"));
        Assert.Equal(new[] { Txt.FramesAverage, "1 % low", "0.1 % low", Txt.FramesSpikes }, tiles.Select(t => t.Key));
        Assert.Equal(new[] { "58.2 FPS", "40.1 FPS", "30.0 FPS", "6" }, tiles.Select(t => t.Value));
        Assert.Equal(new[] { $"{1000 / 58.2:0.0} ms", $"{1000 / 40.1:0.0} ms", $"{1000 / 30.0:0.0} ms", Txt.FramesSpikesOver(33.4) }, tiles.Select(t => t.Detail));
        Assert.Equal(new[] { false, false, false, true }, tiles.Select(t => t.Warning));               // spikes: the warning colour
        Assert.Equal(Txt.FramesSpikesValue(6), tiles[3].ToolTip);
        var calm = FramesViewModel.TilesOf(Frames("game.exe") with { Spikes = 0, AverageFps = 0 });
        Assert.False(calm[3].Warning);
        Assert.Equal("", calm[0].Detail);                                                               // no frame time for 0 FPS (no division by zero shown)

        var frames = new FramesViewModel(new FakeLatency(), () => true);
        Assert.Empty(frames.Tiles);
        frames.Show(Frames("game.exe"));
        Assert.Equal(4, frames.Tiles.Count);
        Assert.Equal(FramesViewModel.Format(Frames("game.exe")).Count, frames.Results.Count);           // Details still has every figure

        var xaml = AntiCheatViewModelTests.Source("Views", "FramesTemplates.xaml");
        Assert.Contains("<ItemsControl ItemsSource=\"{Binding Tiles}\" Focusable=\"False\"", xaml);
        var details = xaml[xaml.IndexOf("<Expander Style=\"{StaticResource GroupCard}\" Header=\"{x:Static t:Txt.Details}\"", StringComparison.Ordinal)..];
        details = details[..details.IndexOf("</Expander>", StringComparison.Ordinal)];
        Assert.Contains("ItemsSource=\"{Binding Results}\"", details);
        Assert.Contains("Text=\"{x:Static t:Txt.FramesLowsNote}\"", details);
        // the saved captures: 300 px at the right, the whole width while no capture is shown
        Assert.Contains("<Border x:Name=\"captures\" Grid.Column=\"1\" Width=\"300\"", xaml);
        var trigger = xaml[xaml.IndexOf("<DataTrigger Binding=\"{Binding HasResults}\" Value=\"False\">", StringComparison.Ordinal)..];
        Assert.Contains("<Setter TargetName=\"captures\" Property=\"Grid.ColumnSpan\" Value=\"2\" />", trigger);
        Assert.Contains("<Setter TargetName=\"captures\" Property=\"Width\" Value=\"Auto\" />", trigger);
    }

    [Fact]
    public void ASelectedCaptureOpensTheDrawer_OnTheFramesTabOnly_AndClosingItLetsTheRowGo()
    {
        var page = NewPage(new FakeLatency());
        SavedCapture One(int i) => FrameStore.FromReport(Frames("g" + i + ".exe"), 10, DateTime.Now.AddMinutes(i));
        page.SelectTabCommand.Execute("frames");
        var first = new CaptureRowViewModel(One(1));
        var second = new CaptureRowViewModel(One(2));
        page.Frames.Captures.Add(first);
        page.Frames.Captures.Add(second);
        Assert.Equal(first.Name, first.ToString());                 // what UI Automation reads for the row
        Assert.Null(page.Drawer);

        page.Frames.SelectedCapture = second;
        var drawer = Assert.IsType<CaptureDrawer>(page.Drawer);
        Assert.Same(second, drawer.Row);
        Assert.Same(page.Frames, drawer.Frames);
        page.Frames.SelectedCapture = first;                         // another row: the drawer is that row's
        Assert.Same(first, Assert.IsType<CaptureDrawer>(page.Drawer).Row);

        page.Drawer = null;                                          // Esc: the row is no longer the selected one, so a click on it opens the drawer again
        Assert.Null(page.Frames.SelectedCapture);
        page.Frames.SelectedCapture = first;
        Assert.NotNull(page.Drawer);

        page.Frames.Captures.Remove(first);                          // the capture left the list (deleted): nothing is selected, the drawer closes
        Assert.Null(page.Frames.SelectedCapture);
        Assert.Null(page.Drawer);
        page.Frames.SelectedCapture = second;
        Assert.NotNull(page.Drawer);
        page.Frames.Captures.Remove(first);                          // another row leaving changes nothing
        Assert.Same(second, page.Frames.SelectedCapture);

        page.SelectTabCommand.Execute("mouse");                      // the drawer belongs to the Frames tab
        Assert.Null(page.Drawer);
        Assert.Null(page.Frames.SelectedCapture);
        page.Frames.SelectedCapture = second;                        // (the list is not on screen; were it set, no drawer opens on another tab)
        Assert.Null(page.Drawer);

        // the drawer has the four things a row could do, each given the row; the list hands its selection to the page
        var xaml = AntiCheatViewModelTests.Source("Views", "FramesTemplates.xaml");
        var template = xaml[xaml.IndexOf("<DataTemplate DataType=\"{x:Type vm:CaptureDrawer}\">", StringComparison.Ordinal)..];
        template = template[..template.IndexOf("<DataTemplate DataType=\"{x:Type vm:CompareRowViewModel}\">", StringComparison.Ordinal)];
        foreach (var command in new[] { "LoadCaptureCommand", "RenameCommand", "ExportCommand", "DeleteCommand" })
            Assert.Contains($"Command=\"{{Binding Frames.{command}}}\" CommandParameter=\"{{Binding Row}}\"", template);
        Assert.Contains("<KeyBinding Key=\"Return\" Command=\"{Binding Frames.RenameCommand}\" CommandParameter=\"{Binding Row}\" />", template);
        Assert.Contains("Text=\"{Binding Row.EditName, UpdateSourceTrigger=PropertyChanged}\"", template);
        Assert.Contains("Text=\"{Binding Row.Program}\"", template);
        Assert.Contains("Text=\"{Binding Row.Low1}\"", template);
        Assert.Contains("ItemsSource=\"{Binding Captures}\" SelectedItem=\"{Binding SelectedCapture, Mode=TwoWay}\"", xaml);
        var row = xaml[xaml.IndexOf("<DataTemplate DataType=\"{x:Type vm:CaptureRowViewModel}\">", StringComparison.Ordinal)..xaml.IndexOf("<DataTemplate DataType=\"{x:Type vm:CaptureDrawer}\">", StringComparison.Ordinal)];
        Assert.DoesNotContain("<Button", row);                       // no button on a row
        Assert.Contains("IsChecked=\"{Binding IsPicked}\"", row);
    }

    [Fact]
    public void WhatsSlowAndStability_TheNoteIsATooltipAndASessionsLinesStayOneLine()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        Assert.Contains("<StackPanel Orientation=\"Horizontal\" Margin=\"2,12,0,0\" ToolTip=\"{x:Static t:Txt.SlowMore}\">", xaml);
        Assert.DoesNotContain("Text=\"{x:Static t:Txt.SlowMore}\"", xaml);
        Assert.Contains("Command=\"{Binding OpenLatencyCommand}\"", xaml);
        Assert.Contains("Command=\"{Binding OpenStabilityCommand}\"", xaml);
        Assert.Contains("<w:AutoColumns MinColumnWidth=\"460\" MaxColumns=\"2\" />", xaml);      // the two cards side by side in a normal window
        Assert.Contains("<w:AutoColumns MinColumnWidth=\"400\" Spacing=\"10\" MaxColumns=\"2\" />", xaml);
        Assert.Contains("<TextBlock Style=\"{StaticResource OneLine}\" Text=\"{Binding Label}\" Margin=\"0,0,12,0\" />", xaml);
        Assert.Contains("<TextBlock Grid.Column=\"1\" FontSize=\"12\" Text=\"{Binding Value}\" TextTrimming=\"CharacterEllipsis\" ToolTip=\"{Binding Value}\">", xaml);
    }

    [Fact]
    public void TheAbResultsFiguresAndVerdictAreNeverCut_OnlyTheMetricsNameGivesWay()
    {
        // star columns cut the verdict ("Nenhuma diferença mensurável") in a normal window in Portuguese
        var xaml = AntiCheatViewModelTests.Source("Views", "PageTemplates.xaml");
        var card = xaml[xaml.IndexOf("Txt.AbResults}", StringComparison.Ordinal)..xaml.IndexOf("{Binding Evidence}", StringComparison.Ordinal)];
        Assert.Matches("<StackPanel Grid.IsSharedSizeScope=\"True\">\\s*<TextBlock Style=\"\\{StaticResource CardTitle\\}\" Text=\"\\{x:Static t:Txt.AbResults\\}\"", xaml);
        // the four columns of figures are as wide as their widest text, header and rows together; the name takes what is left
        for (var i = 1; i < 5; i++) Assert.Equal(2, Count(card, $"<ColumnDefinition Width=\"Auto\" SharedSizeGroup=\"ab{i}\" />"));
        Assert.Equal(2, Count(card, "<ColumnDefinition Width=\"*\" /><ColumnDefinition Width=\"Auto\" SharedSizeGroup=\"ab1\" />"));
        Assert.Equal(2, Count(card, "*\""));
        Assert.Contains("<TextBlock Text=\"{Binding Metric}\" TextTrimming=\"CharacterEllipsis\" ToolTip=\"{Binding Metric}\" Margin=\"0,0,24,0\" />", card);
        Assert.Equal(1, Count(card, "TextTrimming"));
    }

    sealed class FakeAbTweaks : IAbTweaks
    {
        public AbApplied Applies { get; set; } = AbApplied.Applied;
        public string? Refused { get; set; }
        public List<string> Calls { get; } = new();
        public Task<(string? Problem, string Before)> CheckAsync(Tweak tweak, string option) { Calls.Add($"check {tweak.Id} {option}"); return Task.FromResult((Refused, "Off")); }
        public Task<(AbApplied Result, string Now)> ApplyAsync(Tweak tweak, string option) { Calls.Add($"apply {tweak.Id} {option}"); return Task.FromResult((Applies, "Partly")); }
        public Task<string> RestoreAsync(Tweak tweak) { Calls.Add($"restore {tweak.Id}"); return Task.FromResult("Off"); }
        public bool ReadsAsOption { get; set; } = true;
        public Task<(bool IsOption, string Now)> ReadAsync(Tweak tweak, string option) { Calls.Add($"read {tweak.Id} {option}"); return Task.FromResult((ReadsAsOption, ReadsAsOption ? "Applied" : "Off")); }
        public int Ended;
        public void EndSession() => Ended++;
    }

    /// <summary>The saved A/B session in a file of its own (the real JSON round trip: what is saved is what a restart reads), and when Windows started.</summary>
    sealed class MemoryAbStore : IAbPendingStore
    {
        readonly string _file = Path.Combine(Path.GetTempPath(), "kos-abstore-" + Guid.NewGuid().ToString("N") + ".json");
        public string? Json
        {
            get => File.Exists(_file) ? File.ReadAllText(_file) : null;
            set { if (value is null) File.Delete(_file); else File.WriteAllText(_file, value); }
        }
        public DateTime BootUtc { get; set; } = DateTime.UtcNow.AddHours(-1);
        public long? BootId { get; set; }
        public int Saves;
        public (AbPending? Session, string? Problem) Load() => AbPending.Load(_file);
        public void Save(AbPending session) { Saves++; session.Save(_file); }
        public void Delete() => AbPending.Delete(_file);
    }

    static (AbViewModel Ab, FakeAbTweaks Tweaks, List<string> Copied) NewAb(FakeLatency svc, bool admin = true, MemoryAbStore? store = null, Action? restart = null,
        Func<Tweak, bool>? pick = null)
    {
        var tweaks = new FakeAbTweaks();
        var copied = new List<string>();
        var ab = new AbViewModel(svc, () => admin, tweaks, KosToolbox.Core.Catalog.KosCatalog.Tweaks, copied.Add, store ?? new MemoryAbStore(), restart ?? (() => { }));
        ab.Tweak = ab.Tweaks.First(t => (pick ?? (x => x.Kind == TweakKind.Toggle && !x.RequiresReboot))(t.Value));
        return (ab, tweaks, copied);
    }

    [Fact]
    public void AbListsTheMeasurableTweaks_RestartOnesIncluded_NotTheOthers()
    {
        var (ab, _, _) = NewAb(new FakeLatency());
        Assert.NotEmpty(ab.Tweaks);
        Assert.All(ab.Tweaks, t => Assert.True(t.Value.Measurable && t.Value.Restorable && t.Value.Options.Count >= 2, t.Value.Id));
        var ids = ab.Tweaks.Select(t => t.Value.Id).ToList();
        Assert.Contains("disable-dynamic-tick", ids);   // a BCD entry: needs a restart, measured across it
        Assert.DoesNotContain("first-day-of-week", ids);   // can't change latency or FPS
        Assert.DoesNotContain("xhci-imod", ids);   // measurable, but no way back
        Assert.Equal(ab.Tweak!.Value.Options.Select(o => o.Key), ab.Options.Select(o => o.Value));
        Assert.Equal(ab.Options[0], ab.Option);
    }

    static Func<Tweak, bool> DynamicTick => t => t.Id == "disable-dynamic-tick";

    [Fact]
    public async Task AbOfATweakThatNeedsARestartSavesTheRunsBeforeAndAsksForTheRestart()
    {
        var svc = new FakeLatency { TimerMean = n => 2.0 + (n % 3) * 0.01 };
        var store = new MemoryAbStore();
        var restarts = 0;
        var (ab, tweaks, _) = NewAb(svc, store: store, restart: () => restarts++, pick: DynamicTick);
        ab.Option = ab.Options.First(o => o.Value == "Yes");
        ab.Runs = ab.RunsChoices.First(r => r.Value == 5);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasPending);
        Assert.Equal(5, svc.TimerRuns.Count);   // only the runs before: the after half needs the restart
        Assert.Equal(new[] { "check disable-dynamic-tick Yes", "apply disable-dynamic-tick Yes" }, tweaks.Calls);
        Assert.Equal(1, store.Saves);
        Assert.False(ab.HasResult);
        Assert.Equal(Txt.AbRestartToContinue(ab.Tweak!.Value.Name, ab.Option!.Label), ab.Status);
        Assert.True(ab.NeedsRestart);
        Assert.False(ab.StartCommand.CanExecute(null));   // another session would overwrite these runs
        Assert.True(ab.RestoreCommand.CanExecute(null));   // the change can still be undone
        ab.RestartCommand.Execute(null);
        Assert.Equal(1, restarts);

        // continuing before the restart measures nothing
        ab.ContinueCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.IsError);
        Assert.Equal(Txt.AbPendingNotRestarted, ab.Status);
        Assert.Equal(5, svc.TimerRuns.Count);
        var saved = store.Load().Session!;
        Assert.Equal(("disable-dynamic-tick", "Yes", "Off", "timer", 5), (saved.TweakId, saved.Option, saved.Before, saved.Source, saved.Runs));
        Assert.Equal(5, saved.BaseRuns["sleep1"].Count);

        // restoring before the restart leaves nothing to measure after: the saved session goes with it
        ab.RestoreCommand.Execute(null);
        await WaitUntil(() => tweaks.Calls.Count == 3 && !ab.HasPending);
        Assert.Null(store.Json);
        Assert.True(ab.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task WindowsBootCounterSaysWhetherItRestarted_NotTheClock()
    {
        var store = new MemoryAbStore { BootId = 7 };
        var first = NewAb(new FakeLatency(), store: store, pick: DynamicTick);
        first.Ab.Option = first.Ab.Options.First(o => o.Value == "Yes");
        first.Ab.Runs = first.Ab.RunsChoices.First(r => r.Value == 5);
        first.Ab.StartCommand.Execute(null);
        await WaitUntil(() => first.Ab.IsIdle && first.Ab.HasPending);
        Assert.Equal(7, store.Load().Session!.AppliedBootId);
        store.BootUtc = DateTime.UtcNow.AddMinutes(5);   // the clock was set forward: by the times alone, a restart
        var same = NewAb(new FakeLatency(), store: store).Ab;
        Assert.True(same.NeedsRestart);   // the same boot
        same.ContinueCommand.Execute(null);   // and nothing is measured
        await WaitUntil(() => same.IsIdle && same.IsError);
        Assert.Equal(Txt.AbPendingNotRestarted, same.Status);
        store.BootId = 8;
        Assert.False(NewAb(new FakeLatency(), store: store).Ab.NeedsRestart);   // another boot, after the apply
        store.BootUtc = DateTime.UtcNow.AddHours(-1);   // another counter but uptime from before the apply (a Fast Startup boot)
        Assert.True(NewAb(new FakeLatency(), store: store).Ab.NeedsRestart);   // held back: no BCD change applied then
    }

    [Fact]
    public async Task AfterTheRestartTheToolboxReadsTheTweakAgainAndMeasuresAfter()
    {
        // the session the first Toolbox saved; this one starts after a restart (Windows booted after the apply)
        var store = new MemoryAbStore();
        var first = NewAb(new FakeLatency { TimerMean = n => 2.0 + (n % 3) * 0.01 }, store: store, pick: DynamicTick);
        first.Ab.Option = first.Ab.Options.First(o => o.Value == "Yes");
        first.Ab.Runs = first.Ab.RunsChoices.First(r => r.Value == 8);
        first.Ab.StartCommand.Execute(null);
        await WaitUntil(() => first.Ab.IsIdle && first.Ab.HasPending);
        store.BootUtc = DateTime.UtcNow.AddMinutes(5);

        var svc = new FakeLatency { TimerMean = n => 1.5 + (n % 3) * 0.01 };   // lower after: better
        var (ab, tweaks, copied) = NewAb(svc, store: store);
        Assert.True(ab.HasPending);
        Assert.False(ab.NeedsRestart);
        Assert.Contains("\"Off\" → \"Yes (KOS)\"", ab.PendingText);
        Assert.True(ab.ContinueCommand.CanExecute(null));
        ab.ContinueCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasResult);
        Assert.Equal(new[] { "read disable-dynamic-tick Yes" }, tweaks.Calls);   // read back, never applied again
        Assert.Equal(8, svc.TimerRuns.Count);   // the runs after, with the saved settings
        var row = Assert.Single(ab.Rows);
        Assert.Equal(Txt.AbVerdict(AbVerdict.Better), row.Verdict);
        Assert.Equal(Txt.AbEvidence(Evidence.Proven), ab.Evidence);
        Assert.False(ab.HasPending);
        Assert.Null(store.Json);   // finished: the saved session is gone
        ab.CopyCommand.Execute(null);
        Assert.Contains("(was \\\"Off\\\")", Assert.Single(copied));
        Assert.True(ab.RestoreCommand.CanExecute(null));
        ab.RestoreCommand.Execute(null);
        await WaitUntil(() => tweaks.Calls.Count == 2);
        await WaitUntil(() => ab.Status == Txt.AbRestoredRestart(ab.Tweaks.First(t => t.Value.Id == "disable-dynamic-tick").Value.Name, "Off"));   // a restore that needs a restart says so
    }

    [Fact]
    public async Task AfterTheRestartATweakThatNoLongerReadsAsTheOptionMeasuresNothing()
    {
        var store = new MemoryAbStore();
        var first = NewAb(new FakeLatency(), store: store, pick: DynamicTick);
        first.Ab.Option = first.Ab.Options.First(o => o.Value == "Yes");
        first.Ab.Runs = first.Ab.RunsChoices.First(r => r.Value == 5);
        first.Ab.StartCommand.Execute(null);
        await WaitUntil(() => first.Ab.IsIdle && first.Ab.HasPending);
        store.BootUtc = DateTime.UtcNow.AddMinutes(5);

        var svc = new FakeLatency();
        var (ab, tweaks, _) = NewAb(svc, store: store);
        tweaks.ReadsAsOption = false;
        ab.ContinueCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.IsError);
        Assert.Equal(Txt.AbPendingNotApplied("Off"), ab.Status);
        Assert.Empty(svc.TimerRuns);
        Assert.True(ab.HasPending);   // kept until discarded
        Assert.True(ab.RestoreCommand.CanExecute(null));
        ab.DiscardCommand.Execute(null);
        Assert.False(ab.HasPending);
        Assert.Null(store.Json);
        Assert.Equal(Txt.AbDiscarded, ab.Status);
        Assert.True(ab.StartCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("{ \"Version\": 99 }")]
    public void AnUnusableSavedSessionCanOnlyBeDiscarded(string json)
    {
        var store = new MemoryAbStore { Json = json };
        var (ab, tweaks, _) = NewAb(new FakeLatency(), store: store);
        Assert.True(ab.HasPending);
        Assert.False(ab.ContinueCommand.CanExecute(null));
        Assert.False(ab.StartCommand.CanExecute(null));
        Assert.Equal(store.Load().Problem, ab.PendingText);
        ab.DiscardCommand.Execute(null);
        Assert.False(ab.HasPending);
        Assert.Null(store.Json);
        Assert.Empty(tweaks.Calls);
    }

    [Fact]
    public async Task ASavedSessionOfATweakThisToolboxDoesNotHaveIsNotMeasured()
    {
        var store = new MemoryAbStore { BootUtc = DateTime.UtcNow.AddMinutes(5) };
        store.Save(AbPending.Create("no-such-tweak", "on", "On", "Off", "timer", null, 30, 5, DateTime.UtcNow.AddHours(-1),
            new Dictionary<AbMetric, List<double>> { [AbTest.Sleep1] = new() { 1, 2, 3, 4, 5 } }));
        var svc = new FakeLatency();
        var (ab, tweaks, _) = NewAb(svc, store: store);
        ab.ContinueCommand.Execute(null);
        await WaitUntil(() => ab.IsError);
        Assert.Equal(Txt.AbPendingUnknownTweak("no-such-tweak"), ab.Status);
        Assert.Empty(tweaks.Calls);
        Assert.Empty(svc.TimerRuns);
    }

    [Fact]
    public async Task AbMeasuresAppliesOnceMeasuresAgainAndThenRestoresOrCopiesTheEvidence()
    {
        // Sleep(1) runs 1-8 before at ~2 ms, 9-16 after at ~1.5 ms: lower is better
        var svc = new FakeLatency { TimerMean = n => (n <= 8 ? 2.0 : 1.5) + (n % 3) * 0.01 };
        var (ab, tweaks, copied) = NewAb(svc);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasResult);
        Assert.Equal(16, svc.TimerRuns.Count);
        Assert.All(svc.TimerRuns, r => Assert.Equal((0u, 1000), r));   // as a program that asks for nothing
        Assert.Equal(new[] { $"check {ab.Tweak!.Value.Id} {ab.Option!.Value}", $"apply {ab.Tweak.Value.Id} {ab.Option.Value}" }, tweaks.Calls);
        var row = Assert.Single(ab.Rows);
        Assert.Equal(Txt.AbVerdict(AbVerdict.Better), row.Verdict);
        Assert.True(row.IsBetter);
        Assert.Equal(Txt.AbEvidence(Evidence.Proven), ab.Evidence);
        Assert.Equal(Txt.AbDone(ab.Tweak.Value.Name, ab.Option.Label), ab.Status);

        ab.CopyCommand.Execute(null);
        var line = Assert.Single(copied);
        Assert.StartsWith("\"evidence\": {\"level\":\"proven\"", line);
        Assert.Contains($"option \\\"{ab.Option.Label}\\\" (was \\\"Off\\\")", line);   // what was applied over what, both as labels (quotes escaped in the JSON)
        Assert.Equal(1, tweaks.Ended);
        Assert.Contains(Toasted(), t => t.Message == Txt.AbCopied);

        Assert.True(ab.RestoreCommand.CanExecute(null));
        ab.RestoreCommand.Execute(null);
        await WaitUntil(() => tweaks.Calls.Count == 3);
        Assert.Equal($"restore {ab.Tweak.Value.Id}", tweaks.Calls[2]);
        await WaitUntil(() => !ab.RestoreCommand.CanExecute(null));   // restored once: nothing left to restore
    }

    [Fact]
    public async Task AbMeasuresThreadWakeLatencyAsTwoMetrics()
    {
        // wakes 1-8 before at ~30 µs (p99), 9-16 after at ~12 µs: lower is better
        static double[] At(double us, int n) => Enumerable.Range(0, 100).Select(i => us + (i % 7) + (n % 3)).ToArray();
        var svc = new FakeLatency { Wake = n => new WakeRun(new[] { (0, At(n <= 8 ? 30 : 12, n)), (1, At(n <= 8 ? 31 : 13, n)) }) };
        var (ab, _, _) = NewAb(svc);
        ab.Source = ab.Sources.First(s => s.Value == "wake");
        Assert.False(ab.UsesSeconds);
        Assert.False(ab.UsesProgram);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasResult);
        Assert.Equal(16, svc.WakeRuns.Count);
        Assert.All(svc.WakeRuns, w => Assert.Equal(AbViewModel.AbWakes, w));
        Assert.Empty(svc.TimerRuns);
        Assert.Equal(2, ab.Rows.Count);
        Assert.All(ab.Rows, r => Assert.True(r.IsBetter));
        Assert.StartsWith(Txt.AbMetricWakeP99, ab.Rows[0].Metric);
    }

    [Fact]
    public async Task WakeTabShowsAllProcessorsTheWorstOneAndEachProcessor()
    {
        var svc = new FakeLatency();
        var page = NewPage(svc);
        var wake = page.Wake;
        wake.Count = wake.Counts.First(c => c.Value == 2000);
        wake.RunCommand.Execute(null);
        await WaitUntil(() => wake.Cpus.Count == 2 && wake.RunCommand.CanExecute(null));
        Assert.Equal(2000, Assert.Single(svc.WakeRuns));
        Assert.Equal(Txt.WakeDone(8, 2), wake.Status);
        Assert.Equal(Txt.WakeAll, wake.Summary[0].Label);
        Assert.Contains("worst 400.0 µs", wake.Summary[0].Value);
        Assert.Equal(Txt.WakeWorstValue(1, WakeLatency.Stats(new[] { 18.0, 400, 20, 19 })!), wake.Summary[1].Value);
        Assert.Equal(new[] { Txt.WakeCpu(0), Txt.WakeCpu(1) }, wake.Cpus.Select(c => c.Label));

        svc.WakeError = new InvalidOperationException("Windows refused a high-resolution timer.");
        wake.RunCommand.Execute(null);
        await WaitUntil(() => wake.Status.StartsWith("The measurement stopped", StringComparison.Ordinal) && wake.RunCommand.CanExecute(null));
        Assert.Equal(Txt.WakeFailed("Windows refused a high-resolution timer."), wake.Status);
    }

    [Fact]
    public async Task AbStopsWhenNothingWasAppliedAndOffersNoRestore()
    {
        var svc = new FakeLatency();
        var (ab, tweaks, _) = NewAb(svc);
        tweaks.Applies = AbApplied.NotApplied;
        ab.Runs = ab.RunsChoices.First(r => r.Value == 5);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.Status == Txt.AbNotApplied);
        await WaitUntil(() => ab.IsIdle);
        Assert.Equal(5, svc.TimerRuns.Count);   // only the runs before
        Assert.False(ab.HasResult);
        Assert.True(ab.IsError);
        Assert.False(ab.RestoreCommand.CanExecute(null));
        Assert.False(ab.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task AbWithNothingMeasuredHasNoEvidenceToCopy()
    {
        var svc = new FakeLatency { TimerMean = _ => double.NaN };   // every run broken
        var (ab, _, copied) = NewAb(svc);
        ab.Runs = ab.RunsChoices.First(r => r.Value == 5);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasResult);
        Assert.Equal(Txt.AbEvidence(Evidence.NotMeasured), ab.Evidence);
        Assert.False(ab.CopyCommand.CanExecute(null));   // no "placebo" line for a run that measured nothing
        ab.CopyCommand.Execute(null);
        Assert.Empty(copied);
    }

    [Fact]
    public async Task AbThatChangedSomethingElseStopsButOffersRestore()
    {
        // written, but it doesn't read back as the option: no "nothing was applied", and the change can be undone
        var svc = new FakeLatency();
        var (ab, tweaks, _) = NewAb(svc);
        tweaks.Applies = AbApplied.Changed;
        ab.Runs = ab.RunsChoices.First(r => r.Value == 5);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.Status == Txt.AbNotConfirmed("Partly"));
        Assert.True(ab.IsError);
        Assert.Equal(5, svc.TimerRuns.Count);
        Assert.True(ab.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task AbRefusedByTheTweakCheckRunsNothing()
    {
        // e.g. the option is already set: refused before the first run, nothing measured or applied
        var svc = new FakeLatency();
        var (ab, tweaks, _) = NewAb(svc);
        tweaks.Refused = Txt.AbAlreadySet("On");
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.IsError);
        Assert.Equal(Txt.AbAlreadySet("On"), ab.Status);
        Assert.Empty(svc.TimerRuns);
        Assert.Equal(new[] { $"check {ab.Tweak!.Value.Id} {ab.Option!.Value}" }, tweaks.Calls);
        Assert.False(ab.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task AbDpcWaitsForTheOtherTraceToStop()
    {
        // the trace session is shared with the DPC/ISR tab: a running one is never stopped by an A/B run
        var svc = new FakeLatency { TraceRunning = true };
        var (ab, tweaks, _) = NewAb(svc);
        ab.Source = ab.Sources.First(s => s.Value == "dpc");
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsError);
        Assert.Equal(Txt.LatencyTraceBusy, ab.Status);
        Assert.Empty(tweaks.Calls);
        Assert.Equal(0, svc.TraceStarts);
    }

    [Theory]
    [InlineData("dpc", false, null)]       // a DPC trace needs administrator
    [InlineData("frames", true, null)]     // no game chosen
    [InlineData("frames", true, "game.exe")]   // PresentMon missing
    public async Task AbRefusesAMeasurementThatCannotRunBeforeApplyingAnything(string source, bool admin, string? program)
    {
        var svc = new FakeLatency { Exe = program is null ? @"C:\KOS\PresentMon.exe" : null };
        if (program is not null) svc.Windowed.Add(program);
        var (ab, tweaks, _) = NewAb(svc, admin);
        ab.Source = ab.Sources.First(s => s.Value == source);
        ab.RefreshPrograms();
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsError);
        Assert.Equal(source == "dpc" ? Txt.AbNeedsAdmin : program is null ? Txt.AbNoProgram : Txt.AbNoPresentMon, ab.Status);
        Assert.Empty(tweaks.Calls);
        Assert.Equal(0, svc.TraceStarts);
        Assert.Empty(svc.Captures);
    }

    [Fact]
    public async Task AbMeasuresAGameWithFrameCaptures()
    {
        var svc = new FakeLatency();
        svc.Windowed.Add("game.exe");
        var (ab, tweaks, _) = NewAb(svc);
        ab.Source = ab.Sources.First(s => s.Value == "frames");
        ab.RefreshPrograms();
        ab.Seconds = ab.SecondsChoices.First(s => s.Value == 10);
        ab.Runs = ab.RunsChoices.First(r => r.Value == 5);
        ab.StartCommand.Execute(null);
        await WaitUntil(() => ab.IsIdle && ab.HasResult);
        Assert.Equal(Enumerable.Repeat(("game.exe", 10), 10), svc.Captures);
        Assert.Equal(4, ab.Rows.Count);
        Assert.All(ab.Rows, r => Assert.Equal(Txt.AbVerdict(AbVerdict.NoDifference), r.Verdict));   // the same capture every time
        Assert.Equal(Txt.AbEvidence(Evidence.Placebo), ab.Evidence);
    }
}
