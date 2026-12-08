using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// GPU › Overclock › VRAM test: memtest_vulkan (downloaded and verified on the first click) runs for the chosen time or until Stop, its output
/// is read as it comes, and the result goes to the card and a toast. Leaving the page stops it; the toolbox closing ends it through its job.
/// </summary>
public sealed class GpuVramTestViewModel : ObservableObject
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Stopwatch _clock = new();
    MemtestRun? _run;
    MemtestProgress _progress = new();
    OptionItem _duration;
    string? _status, _device;
    bool _busy, _isError, _stoppedByUser;

    public GpuVramTestViewModel()
    {
        Durations = new[] { 1, 5, 15, 30, 60 }.Select(m => new OptionItem(m.ToString(System.Globalization.CultureInfo.InvariantCulture), Txt.VramTestMinutes(m))).ToList();
        _duration = Durations[1];
        StartCommand = new AsyncCommand(RunAsync, () => !_busy && Elevation.IsAdmin);
        StopCommand = new RelayCommand(() => Stop(byUser: true), () => _run is not null);
        _timer.Tick += (_, _) =>
        {
            if (_clock.Elapsed >= Total) Stop(byUser: false);
            else ShowProgress();
        };
    }

    public IReadOnlyList<OptionItem> Durations { get; }
    public OptionItem SelectedDuration { get => _duration; set { if (value is not null) Set(ref _duration, value); } }
    TimeSpan Total => TimeSpan.FromMinutes(int.Parse(_duration.Key, System.Globalization.CultureInfo.InvariantCulture));
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public bool NeedsAdmin => !Elevation.IsAdmin;
    public bool IsRunning => _run is not null;
    public bool IsIdle => !_busy;
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public string? Device { get => _device; private set => Set(ref _device, value); }

    async Task RunAsync()
    {
        SetBusy(true);
        IsError = false;
        Device = null;
        _progress = new MemtestProgress();
        _stoppedByUser = false;
        try
        {
            Status = Txt.VramTestDownloading;
            var exe = await Task.Run(MemtestVulkan.Prepare);
            Status = Txt.VramTestStarting;
            _run = MemtestRun.Start(exe);
            Raise(nameof(IsRunning));
            CommandManager.InvalidateRequerySuggested();
            Log.Info($"VRAM test: memtest_vulkan started for {Total}");
            _clock.Restart();
            _timer.Start();
            string? line;
            while ((line = await _run.Output.ReadLineAsync()) is not null)
            {
                if (!MemtestOutput.Read(line, _progress)) continue;
                if (_progress.Device is { } d) Device = Txt.VramTestDevice(d);
                ShowProgress();
            }
            await Task.Run(() => SpinWait.SpinUntil(() => _run.ExitCode is not null, 2000));
            Finish();
        }
        catch (Exception ex) when (ex is DownloadUnavailableException or InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"VRAM test: {ex.Message}");
            Status = Txt.VramTestFailed(ex.Message);
            IsError = true;
            Toasts.Show(Status, ToastKind.Error);
        }
        finally
        {
            _timer.Stop();
            _clock.Stop();
            _run?.Dispose();
            _run = null;
            Raise(nameof(IsRunning));
            SetBusy(false);
        }
    }

    void ShowProgress() => Status = Txt.VramTestRunning(_clock.Elapsed, Total, _progress.Iterations, _progress.WriteGBps, _progress.CheckGBps, _progress.Errors);

    void Finish()
    {
        var p = _progress;
        var elapsed = _clock.Elapsed;
        (Status, IsError) = p.ErrorsFound ? (Txt.VramTestErrors(p.Errors, elapsed), true)
            : p.Failure is { } f ? (Txt.VramTestFailed(f), true)
            : p.Iterations == 0 ? (Txt.VramTestFailed(_run?.LastError ?? $"memtest_vulkan ended (exit code {_run?.ExitCode})"), true)
            : (Txt.VramTestPassed(elapsed, p.Iterations, p.WriteGBps, p.CheckGBps, p.StandardPassed, _stoppedByUser), false);
        Log.Info($"VRAM test: {Status}");
        Toasts.Show(Status, IsError ? ToastKind.Error : ToastKind.Success);
    }

    /// <summary>Ends a running test (its output then ends and the result is shown); nothing when none runs.</summary>
    public void Stop(bool byUser)
    {
        if (_run is null) return;
        _stoppedByUser = byUser;
        _timer.Stop();
        _run.Stop();
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        Raise(nameof(IsIdle));
        CommandManager.InvalidateRequerySuggested();
    }
}
