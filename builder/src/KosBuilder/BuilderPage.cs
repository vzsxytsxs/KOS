using System.Collections.ObjectModel;
using System.Windows.Input;
using KosBuilder.Core;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;

namespace KosBuilderApp;

/// <summary>A preflight check as shown: its label, status glyph and what the engine said.</summary>
public sealed class CheckRow(PreflightCheck check)
{
    public string Label => check.Label;
    public string Detail => check.Detail;
    public CheckStatus Status => check.Status;
    public bool IsFail => check.Status == CheckStatus.Fail;
    public bool IsWarn => check.Status == CheckStatus.Warn;
    /// <summary>Segoe Fluent Icons: check mark, warning, error badge, or a dash for a skipped check.</summary>
    public string Glyph => check.Status switch { CheckStatus.Ok => "", CheckStatus.Warn => "", CheckStatus.Fail => "", _ => "" };
}

/// <summary>KOS Builder's page: the paths of a build and the preflight checks the engine runs on them.</summary>
public sealed class BuilderPageViewModel : PageViewModel
{
    readonly Engine? _engine;
    readonly IScriptRunner _runner;
    string _isoDir, _mountDir, _outIso;
    string? _summary;
    bool _running, _failed;

    public BuilderPageViewModel(Engine? engine, IScriptRunner runner) : base("builder", Txt.PageBuilder, "", Txt.PageBuilderSubtitle)
    {
        (_engine, _runner) = (engine, runner);
        (_isoDir, _mountDir, _outIso) = BuildPaths.Default;
        if (engine is null) (_summary, _failed) = (Txt.BuilderNoEngine, true);
        RunPreflightCommand = new AsyncCommand(RunPreflightAsync, () => _engine is not null && !_running);
    }

    public string IsoDir { get => _isoDir; set => Set(ref _isoDir, value.Trim()); }
    public string MountDir { get => _mountDir; set => Set(ref _mountDir, value.Trim()); }
    public string OutIso { get => _outIso; set => Set(ref _outIso, value.Trim()); }
    public ObservableCollection<CheckRow> Checks { get; } = [];
    public string? Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool Failed { get => _failed; private set => Set(ref _failed, value); }
    public bool Running { get => _running; private set => Set(ref _running, value); }
    /// <summary>The last report: the build (item 2 on) starts only from one that didn't fail.</summary>
    public PreflightReport? Report { get; private set; }
    public ICommand RunPreflightCommand { get; }

    public async Task RunPreflightAsync()
    {
        if (_engine is null) return;
        Running = true;
        Summary = Txt.BuilderPreflightRunning;
        Checks.Clear();
        try
        {
            Report = await PreflightReport.RunAsync(_engine, new BuildPaths(IsoDir, MountDir, OutIso), _runner);
            foreach (var c in Report.Checks) Checks.Add(new CheckRow(c));
            Failed = Report.Failed;
            Summary = Failed ? Txt.BuilderPreflightFailed : Txt.BuilderPreflightOk;
        }
        finally { Running = false; }
    }
}
