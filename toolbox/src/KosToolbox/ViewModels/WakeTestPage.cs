using System.Windows.Input;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>Latency › Timer › Thread wake latency: thousands of timed wakes on each processor, with the average, the percentiles and the worst.</summary>
public sealed class WakeTestViewModel : ObservableObject
{
    readonly ILatencyService _svc;
    Choice<int> _count;
    bool _running;
    string _status = "";
    IReadOnlyList<InfoRow> _summary = Array.Empty<InfoRow>(), _cpus = Array.Empty<InfoRow>();

    public WakeTestViewModel() : this(new RealLatencyService()) { }

    /// <summary>The measurement, given so that tests run without pinning threads.</summary>
    internal WakeTestViewModel(ILatencyService service)
    {
        _svc = service;
        Counts = new[] { 500, 1000, 2000, 5000 }.Select(n => new Choice<int>(Txt.WakeCount(n), n)).ToList();
        _count = Counts[1];
        RunCommand = new AsyncCommand(RunAsync, () => !_running);
    }

    public IReadOnlyList<Choice<int>> Counts { get; }
    public Choice<int> Count { get => _count; set => Set(ref _count, value ?? _count); }
    public ICommand RunCommand { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public IReadOnlyList<InfoRow> Summary { get => _summary; private set => Set(ref _summary, value); }
    public IReadOnlyList<InfoRow> Cpus { get => _cpus; private set => Set(ref _cpus, value); }

    async Task RunAsync()
    {
        _running = true;
        Status = Txt.WakeRunning;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            var count = _count.Value;
            var run = await Task.Factory.StartNew(() => _svc.RunWake(count, CancellationToken.None), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Show(run);
            Status = Txt.WakeDone(run.PerCpu.Sum(c => c.LatenessUs.Length), run.PerCpu.Count);
            if (run.All is { } all) Log.Info($"Thread wake: {count} per processor on {run.PerCpu.Count}: mean {all.MeanUs:0.0} µs, 99 % {all.P99Us:0.0} µs, 99.9 % {all.P999Us:0.0} µs, worst {all.MaxUs:0.0} µs.");
        }
        catch (Exception ex)
        {
            Log.Warn($"Thread wake: {ex.Message}");
            Status = Txt.WakeFailed(ex.Message);
        }
        finally
        {
            _running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>The summary and one row per processor (the ui-shot probe calls it with a sample run).</summary>
    internal void Show(WakeRun run)
    {
        var rows = new List<InfoRow>();
        if (run.All is { } all) rows.Add(new InfoRow(Txt.WakeAll, Txt.WakeValue(all)));
        if (run.Cpus.MaxBy(c => c.Stats.P99Us) is { Stats: not null } worst && run.PerCpu.Count > 1) rows.Add(new InfoRow(Txt.WakeWorst, Txt.WakeWorstValue(worst.Cpu, worst.Stats)));
        Summary = rows;
        Cpus = run.Cpus.Select(c => new InfoRow(Txt.WakeCpu(c.Cpu), Txt.WakeValue(c.Stats))).ToList();
    }
}
