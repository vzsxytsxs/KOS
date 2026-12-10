using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>What the window's drawer shows for the selected capture of the Frames tab.</summary>
public sealed record CaptureDrawer(FramesViewModel Frames, CaptureRowViewModel Row);

public sealed class LatencyRowViewModel(LatencyRow row)
{
    public string Name => row.Name;
    public string Isrs => row.Isr.Count.ToString("N0");
    public string IsrMax => row.Isr.Count == 0 ? "" : Txt.Microseconds(row.Isr.MaxUs);
    public string IsrTotal => row.Isr.Count == 0 ? "" : Txt.Milliseconds(row.Isr.TotalMs);
    public string Dpcs => row.Dpc.Count.ToString("N0");
    public string DpcMax => row.Dpc.Count == 0 ? "" : Txt.Microseconds(row.Dpc.MaxUs);
    public string DpcTotal => row.Dpc.Count == 0 ? "" : Txt.Milliseconds(row.Dpc.TotalMs);
    public bool IsSlow => row.MaxUs >= LatencyPageViewModel.SlowUs;

    /// <summary>The processors a driver's routines ran on, most first with their share ("3 (62 %) · 4 (30 %) · +2"); empty for a processor row.</summary>
    public string RunsOn
    {
        get
        {
            if (row.OnCpus is not { Count: > 0 } on) return "";
            var total = (double)on.Sum(c => c.Count);
            var shown = on.Take(4).Select(c => on.Count == 1 ? $"{c.Cpu}" : $"{c.Cpu} ({100 * c.Count / total:0} %)");
            return string.Join(" · ", shown) + (on.Count > 4 ? $" · +{on.Count - 4}" : "");
        }
    }

    public string RunsOnTip => row.OnCpus is { Count: > 0 } on ? string.Join(Environment.NewLine, on.Select(c => Txt.LatencyRoutinesOnCpu(c.Cpu, c.Count))) : "";
}

/// <summary>
/// Latency, like LatencyMon: a kernel trace (<see cref="LatencyTrace"/>) started and stopped here, with its totals read
/// every second while the page is shown. The measurement goes on while other pages are open.
/// </summary>
public sealed class LatencyPageViewModel : PageViewModel
{
    /// <summary>From 1 ms a DPC, an ISR or a thread's wait after its interrupt can cause audio dropouts and stutter.</summary>
    public const double SlowUs = StutterReport.SlowUs;
    static readonly TimeSpan Settled = TimeSpan.FromSeconds(30);

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    ILatencyTrace? _trace;
    readonly ILatencyService _svc;
    readonly Func<bool> _isAdmin;
    LatencyReport? _report;
    bool _shown, _namesHidden, _allColumns;

    public LatencyPageViewModel() : this(new RealLatencyService(), () => Elevation.IsAdmin) { }

    /// <summary>What the page and its tabs use, given so that tests run them without the kernel trace, raw input, PresentMon or the network.</summary>
    internal LatencyPageViewModel(ILatencyService service, Func<bool> isAdmin, AbViewModel? ab = null) : base("latency", Txt.PageLatency, "", Txt.PageLatencySubtitle) // Stopwatch
    {
        _svc = service;
        _isAdmin = isAdmin;
        Frames = new FramesViewModel(service, isAdmin);
        Mouse = new MouseTestViewModel(service);
        Controller = new ControllerTestViewModel(service);
        Timer = new TimerBenchViewModel(service);
        Wake = new WakeTestViewModel(service);
        Ping = new PingTestViewModel(service);
        Bloat = new BufferbloatViewModel(service);
        Ab = ab ?? new AbViewModel(service, isAdmin, new RealAbTweaks(), KosToolbox.Core.Catalog.KosCatalog.Tweaks, t => System.Windows.Clipboard.SetText(t), new RealAbPendingStore(), AbViewModel.RestartWindows);
        Tabs = new[] { new GpuTab("dpc", "DPC / ISR", "") { IsSelected = true }, new GpuTab("frames", Txt.LatencyTabFrames, ""), new GpuTab("mouse", "Mouse", ""), new GpuTab("controller", Txt.PadDeviceLabel, ""), new GpuTab("timer", Txt.LatencyTabTimer, ""), new GpuTab("ping", "Ping", ""), new GpuTab("bufferbloat", "Bufferbloat", ""), new GpuTab("ab", "A/B", "") };
        SelectTabCommand = new RelayCommand(p => SelectTab((string)p!));
        ToggleColumnsCommand = new RelayCommand(() => { AllColumns = !AllColumns; Raise(nameof(ColumnsText)); });
        // A selected capture of the Frames tab opens the window's drawer with what can be done with it; closing the drawer (Esc) lets the row go.
        Frames.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FramesViewModel.SelectedCapture)) ShowDrawer(); };
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Drawer) && Drawer is null) Frames.SelectedCapture = null; };
        ToggleCommand = new AsyncCommand(ToggleAsync, () => _isAdmin());
        RestartAsAdminCommand = new RelayCommand(SettingsViewModel.RestartAsAdmin);
        SaveReportCommand = new AsyncCommand(SaveReportAsync, () => _report is not null);
        _timer.Tick += (_, _) => Update();
    }

    public ICommand ToggleCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    /// <summary>The "why does it stutter" file: this measurement plus a fresh What's slow sample, personal data taken out.</summary>
    public ICommand SaveReportCommand { get; }
    public IReadOnlyList<GpuTab> Tabs { get; }
    public ICommand SelectTabCommand { get; }
    /// <summary>The driver and processor tables show the columns that decide (the highest times, the DPC total, where it ran); the counts and the ISR total with this on.</summary>
    public bool AllColumns { get => _allColumns; private set => Set(ref _allColumns, value); }
    public string ColumnsText => AllColumns ? Txt.LatencyFewerColumns : Txt.LatencyAllColumns;
    public ICommand ToggleColumnsCommand { get; }
    void ShowDrawer() => Drawer = IsFramesTab && Frames.SelectedCapture is { } row ? new CaptureDrawer(Frames, row) : null;
    bool Shown(string key) => Tabs.First(t => t.Key == key).IsSelected;
    public bool IsDpcTab => Shown("dpc");
    public bool IsMouseTab => Shown("mouse");
    public bool IsControllerTab => Shown("controller");
    public bool IsTimerTab => Shown("timer");
    public bool IsFramesTab => Shown("frames");
    public bool IsPingTab => Shown("ping");
    public bool IsBloatTab => Shown("bufferbloat");
    public bool IsAbTab => Shown("ab");
    public FramesViewModel Frames { get; }
    public MouseTestViewModel Mouse { get; }
    public ControllerTestViewModel Controller { get; }
    public TimerBenchViewModel Timer { get; }
    public WakeTestViewModel Wake { get; }
    public PingTestViewModel Ping { get; }
    public BufferbloatViewModel Bloat { get; }
    public AbViewModel Ab { get; }
    /// <summary>The once-a-second refresh is running (tests read it: the timer is never pumped).</summary>
    internal bool IsRefreshing => _timer.IsEnabled;

    /// <summary>Opens the A/B tab (the Toolbox does at startup when an A/B session waits for its runs after a restart).</summary>
    internal void ShowAbTab() => SelectTab("ab");

    void SelectTab(string key)
    {
        foreach (var t in Tabs) t.IsSelected = t.Key == key;
        if (!IsMouseTab) Mouse.Stop();
        if (!IsControllerTab) Controller.Stop();
        if (!IsPingTab) Ping.Stop();
        if (!IsBloatTab) Bloat.Stop();
        Raise(nameof(IsDpcTab));
        Raise(nameof(IsMouseTab));
        Raise(nameof(IsControllerTab));
        Raise(nameof(IsTimerTab));
        Raise(nameof(IsFramesTab));
        Raise(nameof(IsPingTab));
        Raise(nameof(IsBloatTab));
        Raise(nameof(IsAbTab));
        if (IsControllerTab) Controller.Refresh();
        if (IsTimerTab) Timer.Refresh();
        if (IsFramesTab) { Frames.RefreshPrograms(); Frames.ReloadCaptures(); }
        if (IsPingTab) Ping.RefreshHosts();
        if (IsAbTab) Ab.RefreshPrograms();
        ShowDrawer();
    }
    public bool NeedsAdmin => !_isAdmin();
    public bool IsRunning => _trace is not null;
    public string ToggleText => IsRunning ? Txt.LatencyStop : Txt.LatencyStart;
    public bool HasReport => _report is not null;

    public string Elapsed => _report is null ? "" : Txt.LatencyElapsed(_report.Elapsed, IsRunning);
    /// <summary>The state card's sentence: the verdict's first sentence, or that nothing was measured yet. The verdict's advice is the line under it.</summary>
    public string Headline => _report is null ? Txt.LatencyNothingYet : Sentences(Verdict).First;
    public string VerdictMore => Sentences(Verdict).More;
    internal static (string First, string More) Sentences(string text) => text.IndexOf(". ", StringComparison.Ordinal) is var i and >= 0 ? (text[..(i + 1)], text[(i + 2)..]) : (text, "");
    public string TimerValue => _report is { TimerSamples: > 0 } r ? Txt.Microseconds(r.TimerMaxUs) : "–";
    public string TimerDetail => _report is { TimerSamples: > 0 } r ? Txt.LatencyAverage(r.TimerAverageUs) : "";
    LatencyRow? TopDpc => _report?.Drivers.Where(d => d.Dpc.Count > 0).MaxBy(d => d.Dpc.MaxUs);
    LatencyRow? TopIsr => _report?.Drivers.Where(d => d.Isr.Count > 0).MaxBy(d => d.Isr.MaxUs);
    public string DpcValue => TopDpc is { } d ? Txt.Microseconds(d.Dpc.MaxUs) : "–";
    public string DpcDetail => TopDpc?.Name ?? "";
    public string IsrValue => TopIsr is { } d ? Txt.Microseconds(d.Isr.MaxUs) : "–";
    public string IsrDetail => TopIsr?.Name ?? "";
    // The same figures in µs for the bars under the tiles.
    public double TimerUs => _report is { TimerSamples: > 0 } r ? r.TimerMaxUs : 0;
    public double DpcUs => TopDpc?.Dpc.MaxUs ?? 0;
    public double IsrUs => TopIsr?.Isr.MaxUs ?? 0;
    public string FaultsValue => (_report?.HardFaults ?? 0).ToString("N0");
    public string FaultsDetail => _report?.Faults.FirstOrDefault() is { } f ? Txt.LatencyFaultsTop(f.Process) : "";

    public IReadOnlyList<LatencyRowViewModel> Drivers => _report?.Drivers.Select(d => new LatencyRowViewModel(d)).ToList() ?? new();
    public IReadOnlyList<LatencyRowViewModel> Cpus => _report?.Cpus.Select(c => new LatencyRowViewModel(c)).ToList() ?? new();
    public IReadOnlyList<FaultRow> Faults => _report?.Faults.Take(15).ToList() ?? new();
    public bool NoFaults => _report is { HardFaults: 0 };
    public string? NoDriverNames => _namesHidden ? Txt.LatencyNoDriverNames : null;

    /// <summary>The worst driver from 1 ms, else a slow interrupt to thread, else all clear (after enough time to mean something).</summary>
    public string Verdict => _report is not { } r ? ""
        : r.Drivers.FirstOrDefault() is { } worst && worst.MaxUs >= SlowUs ? Txt.LatencySlowDriver(worst.Name, worst.MaxUs)
        : r.TimerMaxUs >= SlowUs ? Txt.LatencySlowTimer(r.TimerMaxUs)
        : r.Elapsed < Settled ? Txt.LatencyTooShort : Txt.LatencyGood;
    public bool VerdictIsWarning => _report is { } r && (r.Drivers.FirstOrDefault()?.MaxUs >= SlowUs || r.TimerMaxUs >= SlowUs);

    public override void OnShown(bool shown)
    {
        _shown = shown;
        if (shown && _trace is not null) { _timer.Start(); Update(); }
        else _timer.Stop();
        if (!shown) { Mouse.Stop(); Controller.Stop(); Ping.Stop(); Bloat.Stop(); } // raw input, controllers and pings only while the page is open
    }

    async Task ToggleAsync()
    {
        if (_trace is { } running)
        {
            _timer.Stop();
            Update();
            _trace = null;
            await Task.Run(running.Dispose);
            Raise(nameof(Elapsed));
        }
        else
        {
            try
            {
                _trace = await Task.Run(_svc.StartTrace);
                _namesHidden = _trace.Modules == 0;
                Raise(nameof(NoDriverNames));
                Update();
                if (_shown) _timer.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Latency: the measurement couldn't start", ex);
                Toasts.Show(Txt.LatencyStartFailed(ex.Message), ToastKind.Error);
            }
        }
        Raise(nameof(IsRunning));
        Raise(nameof(ToggleText));
    }

    async Task SaveReportAsync()
    {
        Update(); // the latest totals while it still measures
        if (_report is not { } report) return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = Txt.StutterSaveFilter, FileName = $"stutter-report-{DateTime.Now:yyyyMMdd-HHmmss}.md", Title = Txt.StutterSave };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var text = await Task.Run(() => StutterReport.ForThisPc(report));
            await System.IO.File.WriteAllTextAsync(dialog.FileName, text);
            Toasts.Show(Txt.StutterSaved(dialog.FileName), ToastKind.Success);
        }
        catch (Exception ex)
        {
            Log.Error("Latency: the stutter report couldn't be saved", ex);
            Toasts.Show(ex.Message, ToastKind.Error);
        }
    }

    /// <summary>Reads the trace's totals and refreshes every figure. The timer's tick; tests call it directly.</summary>
    internal void Update()
    {
        if (_trace is null) return;
        _report = _trace.Report();
        Raise(null); // every figure on the page comes from the report
    }
}
