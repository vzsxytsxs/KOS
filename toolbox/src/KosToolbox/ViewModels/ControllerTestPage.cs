using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// Latency › Controller: the sticks at rest (drift), round their edge (circularity), the triggers, the buttons and the report rate of one
/// game controller. Reports arrive on the reader's own thread and are only kept there; the screen reads the latest one ten times a second.
/// </summary>
public sealed class ControllerTestViewModel : ObservableObject
{
    enum Mode { Idle, Rest, Test }
    internal const double RestMs = ControllerTest.RestMs;

    readonly ILatencyService _svc;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly object _gate = new();
    List<PadSample> _samples = new();
    PadSample? _latest;
    string? _failure;
    IPadSource? _source;
    Mode _mode;
    IReadOnlyList<Choice<PadDevice>> _devices = Array.Empty<Choice<PadDevice>>();
    Choice<PadDevice>? _device;
    IReadOnlyList<InfoRow> _rest = Array.Empty<InfoRow>(), _results = Array.Empty<InfoRow>();
    IReadOnlyList<IReadOnlyList<Point>>? _paths;
    string _status = Txt.PadIdle, _live = "";

    public ControllerTestViewModel() : this(new RealLatencyService()) { }

    /// <summary>The controllers, given so that tests feed reports without a pad.</summary>
    internal ControllerTestViewModel(ILatencyService service)
    {
        _svc = service;
        RefreshCommand = new RelayCommand(Refresh, () => _mode == Mode.Idle);
        RestCommand = new RelayCommand(() => Begin(Mode.Rest), () => _mode == Mode.Idle && _device is not null);
        TestCommand = new RelayCommand(() => { if (_mode == Mode.Test) Finish(); else Begin(Mode.Test); }, () => _device is not null && _mode != Mode.Rest);
        _timer.Tick += (_, _) => Tick();
    }

    public ICommand RefreshCommand { get; }
    public ICommand RestCommand { get; }
    public ICommand TestCommand { get; }
    public IReadOnlyList<Choice<PadDevice>> Devices { get => _devices; private set { Set(ref _devices, value); Raise(nameof(HasDevices)); } }
    public bool HasDevices => _devices.Count > 0;
    public Choice<PadDevice>? Device { get => _device; set { if (Set(ref _device, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string TestText => _mode == Mode.Test ? Txt.PadStop : Txt.PadTest;
    public bool IsIdle => _mode == Mode.Idle;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Live { get => _live; private set => Set(ref _live, value); }
    public IReadOnlyList<InfoRow> RestRows { get => _rest; private set => Set(ref _rest, value); }
    public IReadOnlyList<InfoRow> Results { get => _results; private set => Set(ref _results, value); }
    public IReadOnlyList<IReadOnlyList<Point>>? Paths { get => _paths; private set => Set(ref _paths, value); }
    public IReadOnlyList<string> PathNames { get; } = new[] { Txt.PadLeftStick, Txt.PadRightStick };

    /// <summary>Lists the controllers again (the tab was opened, or Refresh); keeps the one chosen when it is still there.</summary>
    public void Refresh()
    {
        try { Devices = _svc.Gamepads().Select(d => new Choice<PadDevice>(d.Name, d)).ToList(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or DllNotFoundException)
        {
            Log.Warn($"Controller test: listing controllers failed: {ex.Message}");
            Devices = Array.Empty<Choice<PadDevice>>();
        }
        Device = _devices.FirstOrDefault(d => d.Value == _device?.Value) ?? _devices.FirstOrDefault();
        if (_mode == Mode.Idle) Status = HasDevices ? Txt.PadIdle : Txt.PadNone;
    }

    void Begin(Mode mode)
    {
        lock (_gate) { _samples = new List<PadSample>(1 << 16); _latest = null; _failure = null; }
        try
        {
            _source = _svc.StartPad(_device!.Value);
            _source.Sample += OnSample;
            _source.Failed += e => { lock (_gate) _failure = e; };
        }
        catch (Exception ex)
        {
            Log.Warn($"Controller test: the controller couldn't be opened: {ex.Message}");
            Status = Txt.PadFailed(ex.Message);
            return;
        }
        _mode = mode;
        Status = mode == Mode.Rest ? Txt.PadResting : Txt.PadTesting;
        _timer.Start();
        Changed();
    }

    void OnSample(PadSample s)
    {
        lock (_gate) { _samples.Add(s); _latest = s; }
    }

    /// <summary>The timer's tick (tests call it): the live values, the end of a rest measurement, a controller that stopped answering.</summary>
    internal void Tick()
    {
        string? failure;
        PadSample? latest;
        double span;
        lock (_gate) { (failure, latest) = (_failure, _latest); span = _samples.Count > 1 ? _samples[^1].Ms - _samples[0].Ms : 0; }
        if (failure is not null)
        {
            Stop();
            Status = Txt.PadFailed(failure);
            return;
        }
        if (latest is { } l) Live = Txt.PadLive(l);
        if (_mode == Mode.Rest && span >= RestMs) Finish();
    }

    void Finish()
    {
        var rest = _mode == Mode.Rest;
        Stop();
        List<PadSample> s;
        lock (_gate) s = _samples;
        if (s.Count == 0) { Status = Txt.PadNothing; return; }
        var playStation = _device?.Value.Kind is PadKind.DualShock4 or PadKind.DualSense;
        if (rest)
        {
            RestRows = new InfoRow[]
            {
                new(Txt.PadLeftStick, Txt.PadRestValue(ControllerTest.Rest(s.Select(p => (p.Lx, p.Ly)).ToList()))),
                new(Txt.PadRightStick, Txt.PadRestValue(ControllerTest.Rest(s.Select(p => (p.Rx, p.Ry)).ToList()))),
            };
            Log.Info($"Controller test ({_device?.Value.Kind}): rest, {s.Count} reports.");
        }
        else
        {
            var rows = new List<InfoRow>
            {
                new(Txt.PadLeftStick, Txt.PadCircleValue(ControllerTest.Circle(s.Select(p => (p.Lx, p.Ly)).ToList()))),
                new(Txt.PadRightStick, Txt.PadCircleValue(ControllerTest.Circle(s.Select(p => (p.Rx, p.Ry)).ToList()))),
                new(Txt.PadLeftTrigger, Txt.PadTriggerValue(ControllerTest.Trigger(s.Select(p => p.L2)))),
                new(Txt.PadRightTrigger, Txt.PadTriggerValue(ControllerTest.Trigger(s.Select(p => p.R2)))),
            };
            var buttons = ControllerTest.Buttons(s);
            rows.Add(new(Txt.PadButtonsLabel, buttons.Count == 0 ? Txt.PadNoButtons : string.Join(", ", buttons.Select(b => $"{Txt.PadButtonName(b.Button, playStation)} ×{b.Presses}"))));
            // a clocked pad reports at rest too; one that reports on change only needs movement, and a handful of reports is no rate
            if (s.Count >= 20 && ControllerTest.Rate(s) is { } r)
            {
                rows.Add(new(Txt.PadRate, Txt.PadRateValue(r.RateHz, r.MedianMs)));
                rows.Add(new(Txt.PadStable, Txt.PadStableValue(r.StablePercent)));
                rows.Add(new(Txt.PadWorst, $"{r.MinMs:0.000} / {r.MaxMs:0.000} ms"));
            }
            else rows.Add(new(Txt.PadRate, Txt.PadNoRate));
            Results = rows;
            Paths = new IReadOnlyList<Point>[] { s.Select(p => new Point(p.Lx, p.Ly)).ToList(), s.Select(p => new Point(p.Rx, p.Ry)).ToList() };
            Log.Info($"Controller test ({_device?.Value.Kind}): {s.Count} reports; " + string.Join("; ", rows.Select(x => $"{x.Label}: {x.Value}")));
        }
        Status = Txt.PadDone(s.Count);
    }

    /// <summary>Stops reading (tab or page left, a finished measurement, a failure).</summary>
    public void Stop()
    {
        _timer.Stop();
        var source = _source;
        _source = null;
        source?.Dispose();
        if (_mode != Mode.Idle && source is not null) Status = Txt.PadIdle;
        _mode = Mode.Idle;
        Changed();
    }

    void Changed()
    {
        Raise(nameof(TestText));
        Raise(nameof(IsIdle));
        CommandManager.InvalidateRequerySuggested();
    }
}
