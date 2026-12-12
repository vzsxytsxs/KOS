using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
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
    /// <summary>Nothing to look at (passed, or skipped): listed only under "Show all".</summary>
    public bool IsQuiet => !IsFail && !IsWarn;
    /// <summary>Segoe Fluent Icons: check mark, warning, error badge, or a dash for a skipped check.</summary>
    public string Glyph => check.Status switch { CheckStatus.Ok => "", CheckStatus.Warn => "", CheckStatus.Fail => "", _ => "" };
}

/// <summary>A build extra as shown: its key, what it does, and whether it is chosen.</summary>
public sealed class ExtraRow(BuildExtra extra) : ObservableObject
{
    bool _on;
    public string Key => extra.Key;
    public string Text => extra.Text;
    public bool IsChecked { get => _on; set => Set(ref _on, value); }
}

/// <summary>A stage of the build as shown: its id, status glyph and log file.</summary>
public sealed class StageRow(StageState stage) : ObservableObject
{
    StageState _stage = stage;
    public string Id => _stage.Id;
    public StageStatus Status => _stage.Status;
    public string? LogFile => _stage.LogFile;
    /// <summary>The stage's log file name; the folder is shown once above the list.</summary>
    public string? LogName => _stage.LogFile is { } f ? Path.GetFileName(f) : null;
    public bool IsFail => _stage.Status == StageStatus.Failed;
    public string Glyph => _stage.Status switch { StageStatus.Done => "", StageStatus.Skipped => "", StageStatus.Failed => "", _ => "" };

    internal void Update(StageState s)
    {
        _stage = s;
        Raise(nameof(Status)); Raise(nameof(Glyph)); Raise(nameof(IsFail)); Raise(nameof(LogFile)); Raise(nameof(LogName));
    }
}

/// <summary>A choice of the build as the shared segments (their items and a command that gets the key); the page's Selected* property stays the source.</summary>
public sealed class ChoiceSegments
{
    public ChoiceSegments(IReadOnlyList<BuilderPageViewModel.Choice> choices, BuilderPageViewModel.Choice chosen, Action<BuilderPageViewModel.Choice> choose)
    {
        Items = choices.Select(c => new OptionItem(c.Value, c.Label)).ToList();
        ChooseCommand = new RelayCommand(key => choose(choices.First(c => c.Value == (string)key!)));
        Show(chosen);
    }

    public IReadOnlyList<OptionItem> Items { get; }
    public ICommand ChooseCommand { get; }
    public void Show(BuilderPageViewModel.Choice chosen) { foreach (var i in Items) i.IsSelected = i.Key == chosen.Value; }
}

/// <summary>
/// KOS Builder's page: the paths of a build, the preflight checks the engine runs on them, and the build with its stages. The app's
/// first page: its window's side bar has this page (Build) and the toolbox's Partitions page.
/// </summary>
public sealed class BuilderPageViewModel : PageViewModel, IAppNav
{
    readonly Engine? _engine;
    readonly IScriptRunner _runner;
    readonly Func<DateTime> _now;
    readonly IRiskConfirmer _confirm;
    readonly Action<Action> _ui;
    string _isoDir, _mountDir, _outIso;
    string? _summary, _buildSummary, _logFolder;
    bool _running, _failed, _building, _buildFailed;

    public BuilderPageViewModel(Engine? engine, IScriptRunner runner, Func<DateTime>? now = null, Action<Action>? ui = null, IRiskConfirmer? confirm = null)
        : base("builder", Txt.PageBuilder, "", Txt.PageBuilderSubtitle)
    {
        (_engine, _runner, _now, _confirm) = (engine, runner, now ?? (() => DateTime.Now), confirm ?? new DialogRiskConfirmer());
        // Stage changes come from the build's reading threads: shown on the UI thread (tests pass a direct call).
        _ui = ui ?? (a => { if (Application.Current?.Dispatcher is { } d && !d.CheckAccess()) d.Invoke(a); else a(); });
        (_isoDir, _mountDir, _outIso) = BuildPaths.Default;
        if (engine is null) (_summary, _failed) = (Txt.BuilderNoEngine, true);
        Extras = engine is null ? [] : engine.Extras().Select(e => new ExtraRow(e)).ToList();
        _buildSummary = Txt.BuilderBuildIdle;
        RunPreflightCommand = new AsyncCommand(RunPreflightAsync, () => _engine is not null && !_running && !_building);
        StartTestBuildCommand = new AsyncCommand(() => BuildAsync(resume: false), () => CanStart);
        ResumeCommand = new AsyncCommand(() => BuildAsync(resume: true), () => CanResume);

        Entries = [new("build", Txt.BuilderBuild, "\uE90F", this), new("partitions", Txt.PagePartitions, "\uEDA2", Partitions)];
        _selected = Entries[0];
        Steps = new[] { Txt.BuilderFromIso, Txt.BuilderPreflight, Txt.BuilderOptions, Txt.BuilderBuild }.Select((t, i) => new StepItem($"{i + 1}. {t}")).ToList();
        ToggleIsoCommand = new RelayCommand(() => IsoOpen = !IsoOpen);
        ToggleChecksCommand = new RelayCommand(() => ShowAllChecks = !ShowAllChecks);
        Checks.CollectionChanged += (_, _) => { Raise(nameof(ChecksLine)); Raise(nameof(HasQuietChecks)); };
        Stages.CollectionChanged += (_, _) => MarkSteps();
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Running) or nameof(Building) or nameof(Report)) MarkSteps(); };
        MarkSteps();
    }

    // The window's side bar: this page, and the toolbox's Partitions page (read as its entry opens, as a page of the toolbox is).
    AppNavEntry _selected;
    public IReadOnlyList<AppNavEntry> Entries { get; }
    public AppNavEntry Selected { get => _selected; set { if (value is not null) Set(ref _selected, value); } }

    /// <summary>The four steps in order, on top of the page.</summary>
    public IReadOnlyList<StepItem> Steps { get; }
    /// <summary>
    /// The step in hand, from what the page already knows: 0 the Windows ISO (nothing checked yet), 1 the checks (running, or one
    /// failed), 2 the options (the checks passed: choose and build), 3 the build (running, or its stages are listed).
    /// </summary>
    public int Step => _building ? 3 : Report is { Failed: false } ? 2 : _running || Report is not null ? 1 : Stages.Count > 0 ? 3 : 0;
    void MarkSteps() => StepItem.Mark(Steps, Step);

    // The Windows ISO card shows the three paths; "Change" opens their fields and the two ways to get a base folder.
    bool _isoOpen;
    public bool IsoOpen { get => _isoOpen; set { if (Set(ref _isoOpen, value)) Raise(nameof(IsoLinkText)); } }
    public string IsoLinkText => _isoOpen ? Txt.Close : Txt.BuilderChange;
    public ICommand ToggleIsoCommand { get; }

    // The checks list only what needs a look (a warning, a failure) until "Show all".
    bool _showAllChecks;
    public bool ShowAllChecks { get => _showAllChecks; set { if (Set(ref _showAllChecks, value)) Raise(nameof(ChecksLinkText)); } }
    public string ChecksLinkText => _showAllChecks ? Txt.BuilderShowLess : Txt.BuilderShowAll;
    public bool HasQuietChecks => Checks.Any(c => c.IsQuiet);
    /// <summary>"12 passed, 1 to look at"; null before the checks ran.</summary>
    public string? ChecksLine => Checks.Count == 0 ? null
        : Txt.BuilderChecksLine(Checks.Count(c => c.Status == CheckStatus.Ok), Checks.Count(c => !c.IsQuiet), Checks.Count(c => c.Status == CheckStatus.Skip));
    public ICommand ToggleChecksCommand { get; }

    // A base folder from an ISO file the user has.
    string _isoFile = "", _baseDestination = "";
    string? _prepareSummary;
    bool _preparing, _prepareFailed, _fromIso;
    public string IsoFile { get => _isoFile; set => Set(ref _isoFile, value.Trim()); }
    public string BaseDestination { get => _baseDestination; set => Set(ref _baseDestination, value.Trim()); }
    public string? PrepareSummary { get => _prepareSummary; private set => Set(ref _prepareSummary, value); }
    public bool PrepareFailed { get => _prepareFailed; private set => Set(ref _prepareFailed, value); }
    public bool Preparing { get => _preparing; private set => Set(ref _preparing, value); }
    /// <summary>The base folder in use came straight from an ISO: it hasn't been through the image preset step, the page says so.</summary>
    public bool FromIso { get => _fromIso; private set => Set(ref _fromIso, value); }
    public ICommand PrepareCommand => _prepare ??= new AsyncCommand(PrepareAsync, () => _engine is not null && !_preparing && !_building && !_running);
    ICommand? _prepare;

    public async Task PrepareAsync()
    {
        if (_engine is null) return;
        Preparing = true;
        PrepareFailed = false;
        PrepareSummary = Txt.BuilderPreparing;
        try
        {
            var r = await BaseIso.PrepareAsync(_engine, IsoFile, BaseDestination, _runner);
            PrepareFailed = !r.Succeeded;
            PrepareSummary = r.Succeeded ? Txt.BuilderPrepared(r.Sha256!, r.Files) : r.Error;
            if (r.Succeeded)
            {
                IsoDir = r.Destination!;
                FromIso = true;
            }
        }
        finally { Preparing = false; }
    }

    // Build options (item 4): recorded in the image by the engine.
    public sealed record Choice(string Value, string Label);
    public IReadOnlyList<Choice> ProfileChoices { get; } =
        [new("ask", Txt.BuilderProfileAsk), new("basic", Txt.BuilderProfileBasic), new("advanced", Txt.BuilderProfileAdvanced)];
    public IReadOnlyList<Choice> AntiCheatChoices { get; } =
        [new("default", Txt.BuilderAntiCheatDefault), new("on", Txt.BuilderAntiCheatOn), new("off", Txt.BuilderAntiCheatOff)];
    public IReadOnlyList<Choice> UtilmanChoices { get; } = [new("off", Txt.BuilderUtilmanOff), new("on", Txt.BuilderUtilmanOn)];
    Choice? _profile, _antiCheat, _utilman;
    public Choice SelectedUtilman { get => _utilman ??= UtilmanChoices[0]; set { if (Set(ref _utilman, value)) _utilmanSegments?.Show(value); } }
    public Choice SelectedProfile { get => _profile ??= ProfileChoices[0]; set { if (Set(ref _profile, value)) _profileSegments?.Show(value); } }
    public Choice SelectedAntiCheat { get => _antiCheat ??= AntiCheatChoices[0]; set { if (Set(ref _antiCheat, value)) _antiCheatSegments?.Show(value); } }
    ChoiceSegments? _profileSegments, _antiCheatSegments, _utilmanSegments;
    public ChoiceSegments ProfileSegments => _profileSegments ??= new(ProfileChoices, SelectedProfile, c => SelectedProfile = c);
    public ChoiceSegments AntiCheatSegments => _antiCheatSegments ??= new(AntiCheatChoices, SelectedAntiCheat, c => SelectedAntiCheat = c);
    public ChoiceSegments UtilmanSegments => _utilmanSegments ??= new(UtilmanChoices, SelectedUtilman, c => SelectedUtilman = c);
    // A base folder from Microsoft's catalogs (decision 0010).
    public sealed record ReleaseChoice(MediaRelease Release, string Label);
    public IReadOnlyList<ReleaseChoice> Releases { get; } = [new(MediaRelease.Latest, Txt.BuilderReleaseLatest), new(MediaRelease.Release25H2, Txt.BuilderRelease25H2)];
    public IReadOnlyList<string> MediaLanguages => WindowsMedia.Languages;
    ReleaseChoice? _release;
    string _mediaLanguage = "en-us";
    public ReleaseChoice SelectedRelease { get => _release ??= Releases[0]; set => Set(ref _release, value); }
    public string MediaLanguage { get => _mediaLanguage; set => Set(ref _mediaLanguage, value); }
    public ICommand DownloadMediaCommand => _download ??= new AsyncCommand(DownloadMediaAsync, () => _engine is not null && !_preparing && !_building && !_running);
    ICommand? _download;

    public async Task DownloadMediaAsync()
    {
        if (_engine is null) return;
        Preparing = true;
        PrepareFailed = false;
        try
        {
            var status = new Progress<string>(s => PrepareSummary = s);
            var progress = new Progress<KosToolbox.Core.Setup.DownloadProgress>(p => PrepareSummary = Txt.BuilderMediaDownloadingEsd(p.Received, p.Total ?? 0));
            var (r, _) = await WindowsMedia.PrepareBaseAsync(_engine, SelectedRelease.Release, MediaLanguage, BaseDestination, _runner, status, progress);
            PrepareFailed = !r.Succeeded;
            PrepareSummary = r.Succeeded ? Txt.BuilderMediaDone(r.Build ?? "?", r.Destination!) : r.Error;
            if (r.Succeeded)
            {
                IsoDir = r.Destination!;
                FromIso = true;
            }
        }
        // The network, a full disk, or a catalog or file that doesn't check out: said on the page.
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or IOException or InvalidOperationException or UnauthorizedAccessException
                                      or System.Text.Json.JsonException or System.Xml.XmlException or FormatException or TaskCanceledException
                                      or KeyNotFoundException or TimeoutException)
        {
            PrepareFailed = true;
            PrepareSummary = e.Message;
        }
        finally { Preparing = false; }
    }

    public string IsoDir { get => _isoDir; set { if (Set(ref _isoDir, value.Trim())) { FromIso = false; PathsChanged(); } } }
    public string MountDir { get => _mountDir; set { if (Set(ref _mountDir, value.Trim())) PathsChanged(); } }
    public string OutIso { get => _outIso; set { if (Set(ref _outIso, value.Trim())) PathsChanged(); } }
    public ObservableCollection<CheckRow> Checks { get; } = [];
    public ObservableCollection<StageRow> Stages { get; } = [];
    /// <summary>The engine's extras (steps\extras) and ESD; none chosen by default.</summary>
    public IReadOnlyList<ExtraRow> Extras { get; }
    public string? Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool Failed { get => _failed; private set => Set(ref _failed, value); }
    public bool Running { get => _running; private set => Set(ref _running, value); }
    public string? BuildSummary { get => _buildSummary; private set => Set(ref _buildSummary, value); }
    public bool BuildFailed { get => _buildFailed; private set => Set(ref _buildFailed, value); }
    public bool Building { get => _building; private set => Set(ref _building, value); }
    public string? LogFolder { get => _logFolder; private set => Set(ref _logFolder, value); }
    /// <summary>The last report: a build starts only from one that didn't fail, for these paths.</summary>
    public PreflightReport? Report { get; private set; }
    public ICommand RunPreflightCommand { get; }

    /// <summary>The toolbox's partitioner and Windows install (DISM apply, USB stick), for the image just built: the side bar's second entry, which reads the disks as it opens.</summary>
    public PartitionsPageViewModel Partitions { get; } = new();
    public ICommand StartTestBuildCommand { get; }
    public ICommand ResumeCommand { get; }

    BuildPaths Paths => new(IsoDir, MountDir, OutIso);

    /// <summary>
    /// A new build needs a passing preflight of these paths and a verified Windows build (the typed confirmation for others comes with
    /// the ISO selection); nothing else may run.
    /// </summary>
    public bool CanStart => _engine is not null && !_running && !_building && Report is { } r && r.Allows(TypedConfirmation);

    /// <summary>The checked build needs its build number typed (not verified, or not in a supported language).</summary>
    public bool NeedsConfirmation => Report is { Failed: false, NeedsConfirmation: true };
    public string? ConfirmationPrompt => Report is { Build: { } b } r && NeedsConfirmation
        ? (r.Validated is null ? Txt.BuilderConfirmBuild(b) : Txt.BuilderConfirmLanguage(b)) : null;
    /// <summary>What the user typed to confirm; cleared with every new check and every path change.</summary>
    public string TypedConfirmation { get => _typed; set { if (Set(ref _typed, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    string _typed = "";

    /// <summary>A stopped build of these paths can go on (the engine checks again that nothing changed since).</summary>
    public bool CanResume
    {
        get
        {
            if (_engine is null || _running || _building || Paths.Problem() is not null) return false;
            // The work folder refused (a link or a foreign owner): no resume offered; the build itself says why when it starts.
            try { return File.Exists(BuildRun.StateFile(Paths)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
        }
    }

    void PathsChanged()
    {
        // A report is for the paths it checked.
        TypedConfirmation = "";
        if (Report is null) return;
        SetReport(null);
        Checks.Clear();
        Summary = null;
        BuildSummary = Txt.BuilderBuildIdle;
    }

    void SetReport(PreflightReport? r)
    {
        Report = r;
        Raise(nameof(Report)); Raise(nameof(NeedsConfirmation)); Raise(nameof(ConfirmationPrompt));
    }

    public async Task RunPreflightAsync()
    {
        if (_engine is null) return;
        Running = true;
        Summary = Txt.BuilderPreflightRunning;
        Checks.Clear();
        TypedConfirmation = "";
        try
        {
            var report = await PreflightReport.RunAsync(_engine, Paths, _runner);
            SetReport(report);
            foreach (var c in report.Checks) Checks.Add(new CheckRow(c));
            Failed = report.Failed;
            Summary = Failed ? Txt.BuilderPreflightFailed : Txt.BuilderPreflightOk;
            BuildSummary = Failed ? Txt.BuilderBuildIdle : null;
        }
        finally { Running = false; }
    }

    public async Task BuildAsync(bool resume)
    {
        if (_engine is null || (resume ? !CanResume : !CanStart)) return;
        // High risk (CLAUDE.md): one confirmation stating the consequence, Cancel focused, for a resume too (the options go to the engine again).
        if (SelectedUtilman.Value == "on" && !_confirm.Confirm(Txt.RiskTitle(Txt.BuilderOptionUtilman), Txt.BuilderUtilmanRisk, Txt.BuilderBuildAnyway))
        {
            BuildSummary = Txt.BuilderNotConfirmed;
            return;
        }
        Building = true;
        BuildFailed = false;
        BuildSummary = Txt.BuilderBuildRunning;
        Stages.Clear();
        var folder = BuildRun.NewLogFolder(Paths, _now());
        LogFolder = folder;
        try
        {
            using var log = new BuildLog(folder);
            log.StageChanged += s => _ui(() =>
            {
                if (Stages.FirstOrDefault(r => r.Id == s.Id) is { } row) row.Update(s);
                else Stages.Add(new StageRow(s));
            });
            var result = await BuildRun.RunAsync(_engine, new BuildRequest(Paths, Release: false, Extras: Extras.Where(x => x.IsChecked).Select(x => x.Key).ToList(), Resume: resume, new BuildOptions(SelectedProfile.Value, SelectedAntiCheat.Value, SelectedUtilman.Value)), _runner, log);
            BuildFailed = !result.Succeeded;
            BuildSummary = result.Succeeded ? Txt.BuilderBuildDone : result.TimedOut ? Txt.BuilderBuildTimedOut : Txt.BuilderBuildFailed(result.ExitCode);
        }
        // The log folder can't be written, or PowerShell can't start: said on the page, not left as "Building…".
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            BuildFailed = true;
            BuildSummary = Txt.BuilderBuildCouldNotStart(e.Message);
        }
        finally
        {
            Building = false;
            // The checks were for the state before the build: a new build needs them again.
            SetReport(null);
            TypedConfirmation = "";
            Summary = Txt.BuilderCheckAgain;
        }
    }
}
