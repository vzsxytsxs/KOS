using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Windows.Input;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// Latency › Bufferbloat: the router and a public server pinged while the link is idle, then while the user's own download and upload
/// run (KOS starts no transfer: decision 0026). Each loaded step is graded by the latency it added over the idle one.
/// </summary>
public sealed class BufferbloatViewModel : ObservableObject
{
    sealed record PhaseResult(BloatStats Internet, BloatStats? Router, double DownMbps, double UpMbps);

    readonly ILatencyService _svc;
    readonly Dictionary<BloatPhase, PhaseResult> _results = new();
    CancellationTokenSource? _cts;
    string _host = "1.1.1.1", _status = Txt.BloatWaiting, _advice = "";
    bool _isError;
    IReadOnlyList<InfoRow> _rows = Array.Empty<InfoRow>();

    public BufferbloatViewModel() : this(new RealLatencyService()) { }

    /// <summary>The network, given so that tests run without sending an echo.</summary>
    internal BufferbloatViewModel(ILatencyService service)
    {
        _svc = service;
        IdleCommand = new AsyncCommand(() => MeasureAsync(BloatPhase.Idle), CanStart);
        DownloadCommand = new AsyncCommand(() => MeasureAsync(BloatPhase.Download), CanStart);
        UploadCommand = new AsyncCommand(() => MeasureAsync(BloatPhase.Upload), CanStart);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
    }

    /// <summary>Pings per host per step and the time between them (20 s at 250 ms); tests shorten them.</summary>
    internal int Pings { get; set; } = 80;
    internal TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(250);

    public ICommand IdleCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand UploadCommand { get; }
    public ICommand StopCommand { get; }
    public bool IsRunning => _cts is not null;
    public bool IsIdle => _cts is null;
    public string Host
    {
        get => _host;
        set
        {
            if (!Set(ref _host, value ?? "")) return;
            Raise(nameof(HostError));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public string? HostError => _host.Trim().Length == 0 || PingTest.ValidHost(_host.Trim()) ? null : Txt.PingInvalidHost;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public IReadOnlyList<InfoRow> Rows { get => _rows; private set { Set(ref _rows, value); Raise(nameof(HasRows)); } }
    public bool HasRows => _rows.Count > 0;
    public string Advice { get => _advice; private set => Set(ref _advice, value); }

    bool CanStart() => IsIdle && PingTest.ValidHost(_host.Trim());

    /// <summary>Stops a step (Stop, the tab or the page left); a stopped step isn't kept.</summary>
    public void Stop() => _cts?.Cancel();

    async Task MeasureAsync(BloatPhase phase)
    {
        var host = _host.Trim();
        using var cts = new CancellationTokenSource();
        _cts = cts;
        IsError = false;
        RaiseRunning();
        try
        {
            IPAddress address;
            try { address = await _svc.ResolveAsync(host, cts.Token); }
            catch (Exception ex) when (ex is SocketException or InvalidOperationException or ArgumentException)
            {
                Show(Txt.BloatResolveFailed(host, ex.Message), true);
                return;
            }
            var router = _svc.Gateways().FirstOrDefault();
            using var internetProbe = _svc.CreateProbe();
            using var routerProbe = router is null ? null : _svc.CreateProbe();
            // not counted: the first send loads the ICMP code and reads several ms slower
            await Task.WhenAll(internetProbe.ProbeAsync(address), routerProbe?.ProbeAsync(router!) ?? Task.FromResult<double?>(null));
            var internet = new List<double?>();
            var local = new List<double?>();
            var before = _svc.Traffic();
            var clock = Stopwatch.StartNew();
            var next = TimeSpan.Zero;
            for (var i = 0; i < Pings; i++)
            {
                var wait = next - clock.Elapsed;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                next = clock.Elapsed + Interval;
                var a = internetProbe.ProbeAsync(address);
                var b = routerProbe?.ProbeAsync(router!);
                internet.Add(await a);
                if (b is not null) local.Add(await b);
                Status = Txt.BloatRunning(phase, i + 1, Pings);
            }
            var after = _svc.Traffic();
            var seconds = clock.Elapsed.TotalSeconds;
            var result = new PhaseResult(Bufferbloat.Stats(internet), router is null ? null : Bufferbloat.Stats(local),
                Bufferbloat.Mbps(before.Received, after.Received, seconds), Bufferbloat.Mbps(before.Sent, after.Sent, seconds));
            _results[phase] = result;
            if (phase == BloatPhase.Idle) { _results.Remove(BloatPhase.Download); _results.Remove(BloatPhase.Upload); } // a new idle baseline: older loaded steps compared with another one
            if (result.Internet.Received == 0) Show(Txt.BloatNoReply(host), true);
            else Show(phase != BloatPhase.Idle && !_results.ContainsKey(BloatPhase.Idle) ? Txt.BloatNeedIdle : Txt.BloatPhaseDone(phase), false);
            ShowResults();
            Log.Info($"Bufferbloat {phase}: internet {result.Internet.MedianMs:0.0}/{result.Internet.P95Ms:0.0} ms, {result.Internet.LossPercent:0.#} % lost; router {result.Router?.MedianMs:0.0} ms; "
                + $"{result.DownMbps:0.#} Mbps down, {result.UpMbps:0.#} Mbps up.");
        }
        catch (OperationCanceledException) { Show(Txt.BloatStopped, false); }
        finally
        {
            _cts = null;
            RaiseRunning();
        }
    }

    void ShowResults()
    {
        var rows = new List<InfoRow>();
        var advice = new List<string>();
        foreach (var phase in new[] { BloatPhase.Idle, BloatPhase.Download, BloatPhase.Upload })
            if (_results.TryGetValue(phase, out var r)) rows.Add(new InfoRow(Txt.BloatPhaseName(phase), Txt.BloatPhaseValue(r.Internet, r.Router, r.DownMbps, r.UpMbps)));
        var grades = new List<BloatGrade>();
        var local = false;
        if (_results.TryGetValue(BloatPhase.Idle, out var idle))
            foreach (var phase in new[] { BloatPhase.Download, BloatPhase.Upload })
            {
                if (!_results.TryGetValue(phase, out var loaded)) continue;
                var mbps = phase == BloatPhase.Download ? loaded.DownMbps : loaded.UpMbps;
                if (mbps < Bufferbloat.LoadedMbps) { rows.Add(new InfoRow(Txt.BloatGradeLabel(phase), "–")); advice.Add(Txt.BloatNotLoaded(phase, mbps)); continue; }
                var grade = Bufferbloat.GradeOf(idle.Internet, loaded.Internet);
                grades.Add(grade);
                rows.Add(new InfoRow(Txt.BloatGradeLabel(phase), Txt.BloatGradeValue(grade, Bufferbloat.Added(idle.Internet, loaded.Internet))));
                local |= idle.Router is { } ri && loaded.Router is { } rl && Bufferbloat.LocalLinkQueues(ri, rl);
            }
        if (grades.Count > 0) advice.Add(grades.Max() <= BloatGrade.A ? Txt.BloatGood : Txt.BloatFix);
        if (local) advice.Add(Txt.BloatLocal);
        if (_results.ContainsKey(BloatPhase.Idle) && _svc.Gateways().Count == 0) advice.Add(Txt.BloatNoRouter);
        Rows = rows;
        Advice = string.Join(Environment.NewLine + Environment.NewLine, advice);
    }

    void Show(string text, bool error) { Status = text; IsError = error; }

    void RaiseRunning()
    {
        Raise(nameof(IsRunning));
        Raise(nameof(IsIdle));
        CommandManager.InvalidateRequerySuggested();
    }
}
