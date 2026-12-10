using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Views;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>Latency › Frames: a timed PresentMon capture of one program, with its FPS, lows, spikes and present mode.</summary>
public sealed partial class FramesViewModel : ObservableObject
{
    string _program = "";
    readonly ILatencyService _svc;
    readonly Func<bool> _isAdmin;
    Choice<int> _duration;
    bool _running;
    string? _status;
    bool _isError;
    IReadOnlyList<string> _programs = Array.Empty<string>();
    IReadOnlyList<InfoRow> _results = Array.Empty<InfoRow>();
    IReadOnlyList<IReadOnlyList<Point>>? _series;

    public FramesViewModel() : this(new RealLatencyService(), () => Elevation.IsAdmin) { }

    /// <summary>PresentMon, the process list and whether the user is an administrator, given so that tests run without them.</summary>
    internal FramesViewModel(ILatencyService service, Func<bool> isAdmin)
    {
        _svc = service;
        _isAdmin = isAdmin;
        _available = service.FrameCaptureExe() is not null;
        Durations = FrameCapture.Durations.Select(s => new Choice<int>($"{s} s", s)).ToList();
        _duration = Durations[1];
        CaptureCommand = new AsyncCommand(CaptureAsync, () => !_running && Available && _isAdmin() && FrameCapture.ValidProgram(_program.Trim()));
        RefreshProgramsCommand = new RelayCommand(RefreshPrograms);
        InitCaptures();
    }

    bool _available;
    public bool Available { get => _available; private set { if (Set(ref _available, value)) Raise(nameof(MissingNote)); } }
    public string? MissingNote => Available ? null : Txt.FramesPresentMonMissing;
    public bool NeedsAdmin => !_isAdmin();
    public IReadOnlyList<Choice<int>> Durations { get; }
    public Choice<int> Duration { get => _duration; set => Set(ref _duration, value ?? _duration); }
    /// <summary>Program file name, typed or picked from the programs with a window.</summary>
    public string Program { get => _program; set { if (Set(ref _program, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    public IReadOnlyList<string> Programs { get => _programs; private set => Set(ref _programs, value); }
    string? _picked;
    /// <summary>A program picked from the open ones: it becomes <see cref="Program"/>.</summary>
    public string? PickedProgram { get => _picked; set { if (Set(ref _picked, value) && value is not null) Program = value; } }
    public ICommand CaptureCommand { get; }
    public ICommand RefreshProgramsCommand { get; }
    public ICommand RestartAsAdminCommand { get; } = new RelayCommand(SettingsViewModel.RestartAsAdmin);
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public IReadOnlyList<InfoRow> Results { get => _results; private set => Set(ref _results, value); }
    /// <summary>The numbers that decide, big: average, the two lows (each with its frame time) and the spikes (with the frame time that counts as one); the rest is in <see cref="Results"/>.</summary>
    public IReadOnlyList<SummaryTile> Tiles { get => _tiles; private set => Set(ref _tiles, value); }
    IReadOnlyList<SummaryTile> _tiles = Array.Empty<SummaryTile>();
    internal static IReadOnlyList<SummaryTile> TilesOf(FrameReport r)
    {
        static string Ms(double fps) => fps > 0 ? $"{1000 / fps:0.0} ms" : "";
        return new SummaryTile[]
        {
            new(Txt.FramesAverage, $"{r.AverageFps:0.0} FPS", Ms(r.AverageFps), ToolTip: Txt.FramesAverageValue(r.AverageFps, r.Frames, r.Seconds)),
            new("1 % low", $"{r.Low1Fps:0.0} FPS", Ms(r.Low1Fps)),
            new("0.1 % low", $"{r.Low01Fps:0.0} FPS", Ms(r.Low01Fps)),
            new(Txt.FramesSpikes, r.Spikes.ToString("N0"), Txt.FramesSpikesOver(2 * r.MedianMs), r.Spikes > 0, Txt.FramesSpikesValue(r.Spikes)),
        };
    }
    public IReadOnlyList<IReadOnlyList<Point>>? Series { get => _series; private set => Set(ref _series, value); }
    public bool HasResults => _results.Count > 0;

    /// <summary>Programs that have a window in this session, by name.</summary>
    public void RefreshPrograms()
    {
        Available = _svc.FrameCaptureExe() is not null;
        var names = _svc.WindowedPrograms();
        Programs = names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    async Task CaptureAsync()
    {
        var program = _program.Trim();
        var seconds = _duration.Value;
        _running = true;
        IsError = false;
        CommandManager.InvalidateRequerySuggested();
        var started = DateTime.Now;
        var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (_, _) => Status = Txt.FramesCapturing(program, Math.Max(0, seconds - (int)(DateTime.Now - started).TotalSeconds));
        tick.Start();
        Status = Txt.FramesCapturing(program, seconds);
        try
        {
            var report = await _svc.CaptureFramesAsync(program, seconds);
            Show(report);
            Captured(report, seconds);
        }
        catch (Exception ex)
        {
            Log.Warn($"Frames: capture of {program} failed: {ex.Message}");
            Status = ex.Message;
            IsError = true;
        }
        finally
        {
            tick.Stop();
            _running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public void Show(FrameReport r)
    {
        Results = Format(r);
        Tiles = TilesOf(r);
        Raise(nameof(HasResults));
        (_shown, _shownTimes) = (r.FrameTimesMs, FrameStats.Cumulative(r.FrameTimesMs));
        Plot();
        Status = r.IndependentFlip
            ? Txt.FramesIndependentFlip(r.Program)
            : Txt.FramesComposed(r.Program, $"{r.PresentModes.FirstOrDefault()?.Mode}");
    }

    internal static IReadOnlyList<InfoRow> Format(FrameReport r)
    {
        var rows = new List<InfoRow>
        {
            new(Txt.FramesAverage, Txt.FramesAverageValue(r.AverageFps, r.Frames, r.Seconds)),
            new("1 % low", $"{r.Low1Fps:0.0} FPS"),
            new("0.1 % low", $"{r.Low01Fps:0.0} FPS"),
            new(Txt.FramesFrameTime, Txt.FramesFrameTimeValue(r.MedianMs, r.MaxMs)),
            new(Txt.FramesSpikes, Txt.FramesSpikesValue(r.Spikes)),
        };
        if (FrameStats.Of(r.FrameTimesMs) is { } s)
            rows.AddRange(new InfoRow[]
            {
                new(Txt.FramesWorstAverage, $"{s.Worst1Fps:0.0} / {s.Worst01Fps:0.0} FPS"),
                new(Txt.FramesPercentile99, $"{s.P99Ms:0.00} / {s.P999Ms:0.00} ms"),
                new(Txt.FramesDeviation, $"{s.StdDevMs:0.00} ms"),
                new(Txt.FramesOver16And8, Txt.FramesShares(s.Over16Share, s.Over8Share)),
            });
        if (r.PresentModes.Count > 0)
        {
            rows.Add(new(Txt.FramesPresentMode, string.Join(" · ", r.PresentModes.Take(3).Select(m => $"{m.Mode} {m.Share:P0}"))));
            rows.Add(new(Txt.FramesTearing, Txt.FramesShareOfFrames(r.TearingShare)));
        }
        return rows;
    }
}
