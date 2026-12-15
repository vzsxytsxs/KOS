using System.Windows.Input;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>A graphics card the assistant can offer a driver for: NVIDIA, AMD or Intel by PCI vendor id.</summary>
public sealed record GpuFound(string Vendor, string Name);

/// <summary>What the first-boot assistant reads and does. Tests replace it; <see cref="FirstBootServices"/> uses the Toolbox's existing paths.</summary>
public interface IFirstBootServices
{
    /// <summary>"Basic", "Advanced", or null when it can't be read.</summary>
    string? Profile { get; }
    bool AntiCheatOn { get; }
    GpuFound? Gpu { get; }
    /// <summary>Names for the ids (the Install page's catalog).</summary>
    string NameOf(string id);
    /// <summary>Which of these programs "Programs and Features" lists now (the read-back).</summary>
    Task<IReadOnlySet<string>> InstalledAsync(IReadOnlyList<string> ids);
    /// <summary>One elevated job with every id: one UAC prompt. Returns the job's exit code.</summary>
    Task<int> InstallAsync(IReadOnlyList<string> ids, CancellationToken ct);
    /// <summary>NVIDIA's newest Game Ready driver through the GPU page's path; returns the installed version, read back, or throws.</summary>
    Task<string> InstallNvidiaDriverAsync(CancellationToken ct);
    void OpenPage(string url);
    /// <summary>The Toolbox setting the Home card and Settings use (null = not answered).</summary>
    bool? UpdateChecks { get; set; }
    /// <summary>This user finished or closed the assistant: <c>--first-boot</c> doesn't open it again.</summary>
    bool Done { get; set; }
    /// <summary>KOS Start's layout in this user's KOS Start settings ("B5c" when there are none).</summary>
    string StartLayout { get; set; }
    /// <summary>Windows keeps a list of recent files for this user (what B3 shows).</summary>
    bool RecentFilesOn { get; }
    /// <summary>The KOS language (UiLanguage: English unless Portuguese was chosen, never Windows' language). Setting it saves it for this user and switches this process.</summary>
    bool Portuguese { get; set; }
}

/// <summary>One page of the assistant. A page adds lines to the summary and steps to Apply.</summary>
public abstract class FirstBootPage : ObservableObject
{
    public abstract string Heading { get; }
    public virtual IEnumerable<string> Summary => [];
    /// <summary>Programs (Install page ids) this page asks for; they go into the one elevated job.</summary>
    public virtual IEnumerable<string> Programs => [];
    /// <summary>Steps of their own, run after the programs, in page order.</summary>
    public virtual IEnumerable<FirstBootStep> Steps => [];
}

public sealed class WelcomePage(IFirstBootServices s, Action<bool>? setLanguage = null) : FirstBootPage
{
    public override string Heading => Txt.FirstBootWelcomeHeading;
    public string Text => Txt.FirstBootWelcomeText;
    public string ProfileText => Txt.FirstBootProfile(s.Profile);
    public string AntiCheatText => Txt.FirstBootAntiCheat(s.AntiCheatOn);
    public string LanguageLabel => Txt.PrefLanguage;
    /// <summary>KOS Start as it really looks (a VNC shot of KosStart.exe in a test VM, layout B1), beside the welcome text.</summary>
    public string HeroImage => FirstBootChoice.Asset("FirstBoot/start-b1");
    public string HeroCaption => Txt.FirstBootWelcomeHero;
    public string EnglishText => Txt.LanguageEnglish;
    public string PortugueseText => Txt.LanguagePortuguese;
    /// <summary>The language choice: applied at once (saved, and the assistant shows itself again in it).</summary>
    public bool IsPortuguese { get => s.Portuguese; set { if (value != s.Portuguese) setLanguage?.Invoke(value); } }
    public bool IsEnglish { get => !IsPortuguese; set { if (value) IsPortuguese = false; } }
}

public sealed class FirstBootChoice(string id, string name, bool installed, bool isChecked) : ObservableObject
{
    bool _checked = isChecked;
    public string Id { get; } = id;
    public string Name { get; } = name;
    public bool IsInstalled { get; } = installed;
    public string Label => IsInstalled ? $"{Name} ({Txt.FirstBootInstalled})" : Name;
    public bool IsChecked { get => _checked; set => Set(ref _checked, value); }
    /// <summary>A picture on the tile: the program's icon (the Install page's) or a real screenshot; null = text only.</summary>
    public string? Image { get; init; }
    /// <summary>One line under the name on the tile.</summary>
    public string? Detail { get; init; }

    /// <summary>A PNG shipped in the Toolbox (Assets/&lt;path&gt;.png).</summary>
    public static string Asset(string path) => $"pack://application:,,,/KosToolbox;component/Assets/{path}.png";
}

public sealed class RuntimesPage : FirstBootPage
{
    public RuntimesPage(IFirstBootServices s, IReadOnlySet<string> installed) =>
        // Every runtime that isn't there is checked: the image used to install all of them, and games rarely say which one they need.
        Items = FirstBoot.Runtimes.Select(id => new FirstBootChoice(id, s.NameOf(id), installed.Contains(id), !installed.Contains(id))).ToList();
    public override string Heading => Txt.FirstBootRuntimesHeading;
    public string Text => Txt.FirstBootRuntimesText;
    public IReadOnlyList<FirstBootChoice> Items { get; }
    public override IEnumerable<string> Programs => Items.Where(i => i.IsChecked).Select(i => i.Id);
    public override IEnumerable<string> Summary => Items.Where(i => i.IsChecked).Select(i => Txt.FirstBootSummaryInstall(i.Name));
}

public sealed class BrowserPage : FirstBootPage
{
    public BrowserPage(IFirstBootServices s, IReadOnlySet<string> installed) =>
        // "None" is the starting choice: no browser is preselected.
        Items = FirstBoot.Browsers.Select(id => new FirstBootChoice(id, s.NameOf(id), installed.Contains(id), false)
            {
                // the icon and line the Install page shows for it
                Image = FirstBootChoice.Asset($"Setup/{SetupCatalog.Find(id)?.Icon ?? id}"),
                Detail = SetupCatalog.Find(id)?.Description,
            })
            .Prepend(new FirstBootChoice("", Txt.FirstBootNoBrowser, false, true) { Detail = Txt.FirstBootNoBrowserDetail }).ToList();
    public override string Heading => Txt.FirstBootBrowserHeading;
    public string Text => Txt.FirstBootBrowserText;
    public IReadOnlyList<FirstBootChoice> Items { get; }
    public FirstBootChoice? Selected => Items.FirstOrDefault(i => i.IsChecked && i.Id.Length > 0);
    public override IEnumerable<string> Programs => Selected is { } b ? [b.Id] : [];
    public override IEnumerable<string> Summary => [Selected is { } b ? Txt.FirstBootSummaryInstall(b.Name) : Txt.FirstBootSummaryNoBrowser];
}

public sealed class GpuPage(IFirstBootServices s) : FirstBootPage
{
    bool _checked;
    public override string Heading => Txt.FirstBootGpuHeading;
    public GpuFound? Gpu { get; } = s.Gpu;
    public string Text => Gpu is { } g ? Txt.FirstBootGpuFound(g.Name) : Txt.FirstBootGpuNone;
    public bool HasOption => Gpu is not null;
    public string? OptionText => Gpu is null ? null : Gpu.Vendor == "NVIDIA" ? Txt.FirstBootNvidiaOption : Txt.FirstBootVendorPageOption(Gpu.Vendor);
    /// <summary>Not checked: the driver is the user's choice (the GPU page offers older ones and Studio drivers too).</summary>
    public bool IsChecked { get => _checked; set => Set(ref _checked, value); }
    public override IEnumerable<string> Summary => IsChecked && OptionText is { } t ? [t] : [];
    public override IEnumerable<FirstBootStep> Steps
    {
        get
        {
            if (!IsChecked || Gpu is not { } g) yield break;
            if (g.Vendor == "NVIDIA")
                yield return new FirstBootStep(Txt.FirstBootNvidiaName, async ct => Txt.FirstBootNvidiaStep(await s.InstallNvidiaDriverAsync(ct)));
            else if (Core.Drivers.DisplayDrivers.DownloadPages.FirstOrDefault(p => p.Vendor.Equals(g.Vendor, StringComparison.OrdinalIgnoreCase)).Url is { } url)
                yield return new FirstBootStep(Txt.FirstBootVendorPageOption(g.Vendor), _ => { s.OpenPage(url); return Task.FromResult(Txt.FirstBootPageOpened); });
        }
    }
}

public sealed class UpdatesPage(IFirstBootServices s) : FirstBootPage
{
    bool _checked = s.UpdateChecks == true; // opt-in: unchecked unless the user already turned it on
    public override string Heading => Txt.FirstBootUpdatesHeading;
    public string Text => Txt.UpdateAskText;
    public string OptionText => Txt.FirstBootUpdatesOption;
    public bool IsChecked { get => _checked; set => Set(ref _checked, value); }
    public override IEnumerable<string> Summary => [IsChecked ? Txt.FirstBootSummaryUpdatesOn : Txt.FirstBootSummaryUpdatesOff];
    public override IEnumerable<FirstBootStep> Steps =>
    [
        new FirstBootStep(Txt.FirstBootUpdatesHeading, _ =>
        {
            s.UpdateChecks = IsChecked;
            // read back what the setting holds now
            return s.UpdateChecks == IsChecked ? Task.FromResult(IsChecked ? Txt.FirstBootSummaryUpdatesOn : Txt.FirstBootSummaryUpdatesOff)
                : throw new InvalidOperationException(Txt.FirstBootSettingNotKept);
        }),
    ];
}

public sealed class StartLayoutPage : FirstBootPage
{
    static (string Key, string Label)[] Layouts => [("B5c", Txt.FirstBootLayoutB5c), ("B1", Txt.FirstBootLayoutB1), ("B3", Txt.FirstBootLayoutB3)];
    readonly IFirstBootServices _s;

    public StartLayoutPage(IFirstBootServices s)
    {
        _s = s;
        // The layout this user has now (B5c, KOS Start's default, when nothing was chosen).
        var now = Layouts.Any(l => l.Key == s.StartLayout) ? s.StartLayout : "B5c";
        // each tile shows the real menu in that layout (KosStart.exe in a test VM)
        Items = Layouts.Select(l => new FirstBootChoice(l.Key, l.Label, false, l.Key == now) { Image = FirstBootChoice.Asset($"FirstBoot/start-{l.Key.ToLowerInvariant()}") }).ToList();
        foreach (var item in Items) item.PropertyChanged += (_, _) => Raise(nameof(ShowRecentWarning));
    }

    public override string Heading => Txt.FirstBootStartHeading;
    public string Text => Txt.FirstBootStartText;
    public IReadOnlyList<FirstBootChoice> Items { get; }
    public string Chosen => Items.FirstOrDefault(i => i.IsChecked)?.Id ?? "B5c";
    /// <summary>B3 chosen while Windows keeps no recent files: its list would be hidden, so the page says so.</summary>
    public bool ShowRecentWarning => Chosen == "B3" && !_s.RecentFilesOn;
    public string RecentWarning => Txt.FirstBootLayoutRecentOff;
    public override IEnumerable<string> Summary => [Txt.FirstBootSummaryLayout(Chosen)];
    public override IEnumerable<FirstBootStep> Steps =>
    [
        new FirstBootStep(Txt.FirstBootStartHeading, _ =>
        {
            var want = Chosen;
            _s.StartLayout = want;
            // read back what KOS Start's settings hold now
            return _s.StartLayout == want ? Task.FromResult(Txt.FirstBootSummaryLayout(want)) : throw new InvalidOperationException(Txt.FirstBootSettingNotKept);
        }),
    ];
}

public sealed class SummaryPage(Func<IReadOnlyList<string>> lines) : FirstBootPage
{
    public override string Heading => Txt.FirstBootSummaryHeading;
    public IReadOnlyList<string> Lines => lines() is { Count: > 0 } l ? l : [Txt.FirstBootSummaryEmpty];
    public void Refresh() => Raise(nameof(Lines));
}

public enum StepState { Waiting, Running, Done, Failed, Skipped }

/// <summary>A row of the progress page: what it is, and what happened, read back where the step can be read back.</summary>
public sealed class FirstBootStep(string name, Func<CancellationToken, Task<string>>? run = null) : ObservableObject
{
    StepState _state;
    string _detail = Txt.FirstBootStepWaiting;
    public string Name { get; } = name;
    internal Func<CancellationToken, Task<string>>? Run { get; } = run;
    public StepState State { get => _state; set { if (Set(ref _state, value)) Raise(nameof(Failed)); } }
    public bool Failed => State is StepState.Failed or StepState.Skipped;
    public string Detail { get => _detail; set => Set(ref _detail, value); }
}

public sealed class ProgressPage : FirstBootPage
{
    public override string Heading => Txt.FirstBootProgressHeading;
    public List<FirstBootStep> Rows { get; } = [];
}

public sealed class DonePage(ProgressPage progress) : FirstBootPage
{
    public override string Heading => Txt.FirstBootDoneHeading;
    public string Text => progress.Rows.All(r => r.State == StepState.Done) ? Txt.FirstBootDoneAll : Txt.FirstBootDoneSome;
    public IReadOnlyList<FirstBootStep> Rows => progress.Rows;
}

/// <summary>
/// The first-boot assistant: one choice per page, Back/Next, a summary, then Apply runs every step and shows what happened to each one (programs
/// are read back from "Programs and Features"). It opens by itself once (<see cref="ShouldOpen"/>) and again from KOS Toolbox › Settings. Stopping
/// lets the running step end (an installer can't be stopped halfway) and marks the rest as not done; nothing is left without saying so.
/// </summary>
public sealed class FirstBootViewModel : ObservableObject
{
    /// <summary>Pages added from outside (tests): inserted after the built-in choices, before the summary.</summary>
    public static readonly List<Func<IFirstBootServices, FirstBootPage>> ExtraPages = [];

    readonly IFirstBootServices _s;
    readonly IReadOnlySet<string> _installed;
    readonly ProgressPage _progress = new();
    int _index;
    bool _busy, _applied;
    CancellationTokenSource? _cts;

    public static bool ShouldOpen(string[] args, IFirstBootServices s) => args.Length == 1 && args[0] == "--first-boot" && !s.Done;

    FirstBootViewModel(IFirstBootServices s, IReadOnlySet<string> installed)
    {
        (_s, _installed) = (s, installed);
        var choices = new List<FirstBootPage> { new WelcomePage(s, SetLanguage), new RuntimesPage(s, installed), new BrowserPage(s, installed), new GpuPage(s), new UpdatesPage(s), new StartLayoutPage(s) };
        choices.AddRange(ExtraPages.Select(f => f(s)));
        Summary = new SummaryPage(() => choices.SelectMany(p => p.Summary).ToList());
        Pages = [.. choices, Summary, _progress, new DonePage(_progress)];
        // The line of steps: the pages of choices after the welcome, and the summary. None is in hand on the welcome page.
        Steps = Pages.Skip(1).TakeWhile(p => p is not ProgressPage).Select(p => new StepItem(p.Heading)).ToList();
        BackCommand = new RelayCommand(() => Go(_index - 1), () => CanGoBack);
        NextCommand = new AsyncCommand(NextAsync, () => CanGoNext);
        CancelCommand = new RelayCommand(Cancel, () => _busy && _cts is { IsCancellationRequested: false });
    }

    public static async Task<FirstBootViewModel> CreateAsync(IFirstBootServices s) =>
        new(s, await s.InstalledAsync([.. FirstBoot.Runtimes, .. FirstBoot.Browsers]));

    /// <summary><see cref="CreateAsync"/>, or null when it fails (logged).</summary>
    public static async Task<FirstBootViewModel?> TryCreateAsync(IFirstBootServices s)
    {
        try { return await CreateAsync(s); }
        catch (Exception ex) { Log.Error("First-boot assistant: its pages couldn't be built", ex); return null; }
    }

    /// <summary>The language was changed on the welcome page: the window shows this new assistant (its texts in the new language) in place of this one.</summary>
    public event Action<FirstBootViewModel>? Replaced;

    void SetLanguage(bool portuguese)
    {
        _s.Portuguese = portuguese;
        // Every text is built again in the new language; only the welcome page was seen, so nothing chosen is lost.
        Replaced?.Invoke(new FirstBootViewModel(_s, _installed));
    }

    public string Title => Txt.FirstBootTitle;
    public string SkipText => Txt.FirstBootSkip;
    public string CancelText => Txt.FirstBootCancel;
    public string BackText => Txt.FirstBootBack;
    public string OpenToolboxText => Txt.FirstBootOpenToolbox;
    public string CloseText => Txt.FirstBootClose;
    public IReadOnlyList<FirstBootPage> Pages { get; }
    /// <summary>How much is left, on top of every page: behind, in hand, ahead (all behind once Apply ran).</summary>
    public IReadOnlyList<StepItem> Steps { get; }
    public SummaryPage Summary { get; }
    public FirstBootPage Current => Pages[_index];
    public int Index => _index;
    bool OnChoices => Current is not ProgressPage and not DonePage;
    public bool CanGoBack => _index > 0 && OnChoices;
    public bool CanGoNext => !_busy && Current is not ProgressPage and not DonePage;
    public string NextText => Current == Summary ? Txt.FirstBootApply : Txt.FirstBootNext;
    public bool ShowNavigation => OnChoices;
    public bool IsBusy => _busy;
    public bool IsFinished => Current is DonePage;
    public ICommand BackCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand CancelCommand { get; }

    void Go(int index)
    {
        _index = Math.Clamp(index, 0, Pages.Count - 1);
        if (Current == Summary) Summary.Refresh();
        StepItem.Mark(Steps, _index - 1);
        Raise(nameof(Current)); Raise(nameof(Index)); Raise(nameof(CanGoBack)); Raise(nameof(CanGoNext)); Raise(nameof(NextText)); Raise(nameof(ShowNavigation)); Raise(nameof(IsFinished));
        CommandManager.InvalidateRequerySuggested();
    }

    Task NextAsync() => Current == Summary ? ApplyAsync() : Go2(_index + 1);
    Task Go2(int i) { Go(i); return Task.CompletedTask; }

    /// <summary>Runs every step in order, then shows the results. Called once; the summary's Apply.</summary>
    public async Task ApplyAsync()
    {
        if (_applied) return;
        _applied = true;
        _busy = true; Raise(nameof(IsBusy));
        _cts = new CancellationTokenSource();
        var choices = Pages.TakeWhile(p => p != Summary).ToList();
        var programs = choices.SelectMany(p => p.Programs).Distinct().ToList();
        var programRows = programs.Select(id => new FirstBootStep(_s.NameOf(id))).ToList();
        _progress.Rows.AddRange(programRows);
        var own = choices.SelectMany(p => p.Steps).ToList();
        _progress.Rows.AddRange(own);
        Go(Pages.Count - 2);
        try
        {
            if (programs.Count > 0) await InstallProgramsAsync(programs, programRows);
            foreach (var step in own)
            {
                if (_cts.IsCancellationRequested) { Skip(step); continue; }
                step.State = StepState.Running; step.Detail = Txt.FirstBootStepRunning;
                try { step.Detail = await step.Run!(_cts.Token); step.State = StepState.Done; }
                catch (OperationCanceledException) { Skip(step); }
                catch (Exception ex) { step.State = StepState.Failed; step.Detail = Txt.FirstBootStepFailed(ex.Message); Core.Persistence.Log.Error($"First boot: {step.Name}", ex); }
            }
        }
        finally
        {
            _s.Done = true;
            _busy = false; Raise(nameof(IsBusy));
            Go(Pages.Count - 1);
        }
    }

    async Task InstallProgramsAsync(List<string> programs, List<FirstBootStep> rows)
    {
        foreach (var r in rows) { r.State = StepState.Running; r.Detail = Txt.FirstBootStepRunning; }
        string? error = null;
        try { await _s.InstallAsync(programs, CancellationToken.None); } // the job runs to its end: its installers can't be stopped halfway
        catch (Exception ex) when (ex is not OperationCanceledException) { error = ex.Message; Core.Persistence.Log.Error("First boot: the programs' job", ex); }
        // Whatever the job said, each program counts only if Programs and Features lists it now.
        var installed = await _s.InstalledAsync(programs);
        for (var i = 0; i < programs.Count; i++)
        {
            var ok = installed.Contains(programs[i]);
            rows[i].State = ok ? StepState.Done : StepState.Failed;
            rows[i].Detail = ok ? Txt.FirstBootStepInstalled : error is null ? Txt.FirstBootStepNotInstalled : Txt.FirstBootStepFailed(error);
        }
    }

    static void Skip(FirstBootStep step) { step.State = StepState.Skipped; step.Detail = Txt.FirstBootStepSkipped; }

    /// <summary>Stop: the running step ends on its own (an installer can't be stopped halfway); the steps after it don't run and say so.</summary>
    public void Cancel() => _cts?.Cancel();

    /// <summary>
    /// The window asks before closing. Before Apply: closing is the same as skipping (nothing changed, and it won't open by itself again). While
    /// applying: no, it stops after the running step instead. After: yes.
    /// </summary>
    public bool TryClose()
    {
        if (_busy) { Cancel(); return false; }
        _s.Done = true;
        return true;
    }
}
