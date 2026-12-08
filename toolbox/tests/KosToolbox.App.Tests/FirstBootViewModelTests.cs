using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The first-boot assistant with fake services (no installer, network or registry): it opens by itself once, nothing is preselected but the
/// missing runtimes, Apply sends every program in one elevated job and trusts only the read-back, stopping skips what comes after the running
/// step and says so, closing before Apply changes nothing, and another phase can add a page before the summary.
/// </summary>
[Collection("FirstBoot.ExtraPages")] // a static list one test changes
public sealed class FirstBootViewModelTests
{
    sealed class Fake : IFirstBootServices
    {
        public string? Profile { get; init; } = "Basic";
        public bool AntiCheatOn { get; init; } = true;
        public GpuFound? Gpu { get; init; }
        public HashSet<string> Present { get; } = [];
        public List<List<string>> Jobs { get; } = [];
        public List<string> Opened { get; } = [];
        public int NvidiaInstalls;
        public TaskCompletionSource? Gate;      // holds the programs' job open
        public Action? OnInstall;               // what "installing" makes present
        public bool FailReading;                // Programs and Features can't be read
        public string NameOf(string id) => SetupCatalog.Find(id)?.Name ?? id;
        public Task<IReadOnlySet<string>> InstalledAsync(IReadOnlyList<string> ids) =>
            FailReading ? throw new System.IO.IOException("unreadable") : Task.FromResult<IReadOnlySet<string>>(ids.Where(Present.Contains).ToHashSet());
        public async Task<int> InstallAsync(IReadOnlyList<string> ids, CancellationToken ct)
        {
            Jobs.Add([.. ids]);
            if (Gate is not null) await Gate.Task;
            OnInstall?.Invoke();
            return 0;
        }
        public Task<string> InstallNvidiaDriverAsync(CancellationToken ct) { NvidiaInstalls++; return Task.FromResult("621.47"); }
        public void OpenPage(string url) => Opened.Add(url);
        public bool? UpdateChecks { get; set; }
        public bool Done { get; set; }
        string _layout = "B5c";
        public int LayoutWrites;
        public bool KeepLayout = true;          // false: KOS Start's settings don't keep what is written
        public string StartLayout { get => _layout; set { LayoutWrites++; if (KeepLayout) _layout = value; } }
        public bool RecentFilesOn { get; init; } = true;
        // The language seam: never the registry. A choice is recorded and switches only this test's flow (UiLanguage.Use), not the process.
        bool _portuguese;
        public List<bool> LanguageSaves { get; } = [];
        public bool Portuguese { get => _portuguese; set { _portuguese = value; LanguageSaves.Add(value); UiLanguage.Use(value); } }
    }

    static async Task<FirstBootViewModel> Make(Fake f) => await FirstBootViewModel.CreateAsync(f);

    static T Page<T>(FirstBootViewModel vm) where T : FirstBootPage => vm.Pages.OfType<T>().Single();

    [Fact]
    public void ItOpensByItselfOnlyFromTheSignInEntry_AndOnlyUntilItWasDoneOnce()
    {
        var f = new Fake();
        Assert.True(FirstBootViewModel.ShouldOpen(["--first-boot"], f));
        Assert.False(FirstBootViewModel.ShouldOpen([], f));
        Assert.False(FirstBootViewModel.ShouldOpen(["--first-boot", "x"], f));
        f.Done = true;
        Assert.False(FirstBootViewModel.ShouldOpen(["--first-boot"], f));
    }

    [Fact]
    public async Task WhenItsPagesCantBeBuilt_TheStartGetsNoAssistant_AndNothingIsMarkedDone()
    {
        var f = new Fake { FailReading = true };
        Assert.Null(await FirstBootViewModel.TryCreateAsync(f)); // App.xaml.cs then opens the Toolbox instead of staying without a window
        Assert.False(f.Done);
        f.FailReading = false;
        Assert.NotNull(await FirstBootViewModel.TryCreateAsync(f));
    }

    [Fact]
    public async Task ThePagesComeInOrder_AndOnlyTheMissingRuntimesArePreselected()
    {
        var f = new Fake();
        f.Present.Add("vc14-x64");
        f.Present.Add("firefox");
        var vm = await Make(f);
        Assert.Equal(new[] { "WelcomePage", "RuntimesPage", "BrowserPage", "GpuPage", "UpdatesPage", "StartLayoutPage", "SummaryPage", "ProgressPage", "DonePage" },
            vm.Pages.Select(p => p.GetType().Name));
        var runtimes = Page<RuntimesPage>(vm);
        Assert.Equal(FirstBoot.Runtimes, runtimes.Items.Select(i => i.Id));
        Assert.All(runtimes.Items, i => Assert.Equal(!i.IsInstalled, i.IsChecked));
        Assert.False(runtimes.Items.Single(i => i.Id == "vc14-x64").IsChecked);
        var browser = Page<BrowserPage>(vm);
        Assert.Null(browser.Selected);                                    // no browser preselected
        Assert.Contains("(installed)", browser.Items.Single(i => i.Id == "firefox").Label);
        Assert.False(Page<UpdatesPage>(vm).IsChecked);                    // opt-in
        Assert.False(Page<GpuPage>(vm).HasOption);                        // no card in the fake
        Assert.Contains("Basic", Page<WelcomePage>(vm).ProfileText);
        Assert.Contains("on", Page<WelcomePage>(vm).AntiCheatText);
    }

    [Fact]
    public async Task BackAndNextMoveOnePageAtATime_AndTheSummaryShowsEveryChoice()
    {
        var f = new Fake { Gpu = new GpuFound("NVIDIA", "NVIDIA GeForce RTX 4070") };
        var vm = await Make(f);
        Assert.False(vm.CanGoBack);
        vm.NextCommand.Execute(null);
        Assert.IsType<RuntimesPage>(vm.Current);
        vm.BackCommand.Execute(null);
        Assert.IsType<WelcomePage>(vm.Current);
        Page<BrowserPage>(vm).Items.Single(i => i.Id == "brave").IsChecked = true;
        Page<BrowserPage>(vm).Items.Single(i => i.Id == "").IsChecked = false;
        Page<GpuPage>(vm).IsChecked = true;
        for (var i = 0; i < 6; i++) vm.NextCommand.Execute(null);
        Assert.Same(vm.Summary, vm.Current);
        Assert.Contains("KOS Start layout: B5c", vm.Summary.Lines);
        Assert.Equal("Apply", vm.NextText);
        Assert.Contains("Install Brave", vm.Summary.Lines);
        Assert.Contains(vm.Summary.Lines, l => l.Contains("NVIDIA's newest Game Ready driver"));
        Assert.Contains("KOS update checks: off", vm.Summary.Lines);
        Assert.Empty(f.Jobs); // nothing ran yet
    }

    [Fact]
    public async Task ApplySendsEveryProgramInOneJob_AndCountsOnlyWhatIsReadBack()
    {
        var f = new Fake { Gpu = new GpuFound("NVIDIA", "RTX") };
        f.OnInstall = () => { f.Present.Add("firefox"); f.Present.Add("vc14-x64"); }; // the rest "failed"
        var vm = await Make(f);
        Page<BrowserPage>(vm).Items.Single(i => i.Id == "firefox").IsChecked = true;
        Page<GpuPage>(vm).IsChecked = true;
        Page<UpdatesPage>(vm).IsChecked = true;
        await vm.ApplyAsync();

        var job = Assert.Single(f.Jobs); // one elevated job: one UAC prompt
        Assert.Equal(FirstBoot.Runtimes.Append("firefox").Order(), job.Order());
        var rows = Page<DonePage>(vm).Rows;
        Assert.Equal(StepState.Done, rows.Single(r => r.Name == "Mozilla Firefox").State);
        Assert.Equal(StepState.Done, rows.Single(r => r.Name == f.NameOf("vc14-x64")).State);
        Assert.Equal(StepState.Failed, rows.Single(r => r.Name == f.NameOf("vc2010-x64")).State); // the job said 0, the read-back didn't find it
        Assert.Contains("Not installed", rows.Single(r => r.Name == f.NameOf("vc2010-x64")).Detail);
        Assert.Equal(1, f.NvidiaInstalls);
        Assert.Equal(StepState.Done, rows.Single(r => r.Name == "NVIDIA driver").State);
        Assert.True(f.UpdateChecks);
        Assert.True(f.Done);
        Assert.IsType<DonePage>(vm.Current);
        Assert.Contains("didn't finish", Page<DonePage>(vm).Text);
        await vm.ApplyAsync(); // a second Apply does nothing
        Assert.Single(f.Jobs);
    }

    [Fact]
    public async Task AnAmdOrIntelCardGetsItsOfficialPageOpened_NotADownload()
    {
        var f = new Fake { Gpu = new GpuFound("AMD", "Radeon") };
        var vm = await Make(f);
        foreach (var i in Page<RuntimesPage>(vm).Items) i.IsChecked = false;
        Page<GpuPage>(vm).IsChecked = true;
        await vm.ApplyAsync();
        Assert.Empty(f.Jobs);
        Assert.Equal(0, f.NvidiaInstalls);
        Assert.Contains("amd.com", Assert.Single(f.Opened));
    }

    [Fact]
    public async Task StoppingLetsTheRunningStepEnd_AndTheRestSaysItWasNotDone()
    {
        var f = new Fake { Gpu = new GpuFound("NVIDIA", "RTX"), Gate = new TaskCompletionSource() };
        var vm = await Make(f);
        Page<GpuPage>(vm).IsChecked = true;
        Page<UpdatesPage>(vm).IsChecked = true;
        var apply = vm.ApplyAsync();
        Assert.True(vm.IsBusy);
        Assert.False(vm.TryClose());   // closing while it runs: stops after this step instead
        Assert.False(f.Done);
        f.Gate.SetResult();
        await apply;
        var rows = Page<DonePage>(vm).Rows;
        Assert.Equal(StepState.Skipped, rows.Single(r => r.Name == "NVIDIA driver").State);
        Assert.Equal(StepState.Skipped, rows.Single(r => r.Name == "KOS updates").State);
        Assert.Contains("stopped", rows.Single(r => r.Name == "KOS updates").Detail);
        Assert.All(rows.Where(r => FirstBoot.Runtimes.Any(id => f.NameOf(id) == r.Name)), r => Assert.Equal(StepState.Failed, r.State)); // ran, nothing read back
        Assert.Equal(0, f.NvidiaInstalls);
        Assert.Null(f.UpdateChecks);   // the skipped step didn't write the setting
        Assert.Equal(StepState.Skipped, rows.Single(r => r.Name == "Start menu").State);
        Assert.Equal(0, f.LayoutWrites);
        Assert.True(f.Done);
        Assert.True(vm.TryClose());
    }

    [Fact]
    public async Task ClosingBeforeApplyChangesNothing_AndItDoesntOpenByItselfAgain()
    {
        var f = new Fake();
        var vm = await Make(f);
        Assert.True(vm.TryClose());
        Assert.Empty(f.Jobs);
        Assert.Null(f.UpdateChecks);
        Assert.True(f.Done);
        Assert.False(FirstBootViewModel.ShouldOpen(["--first-boot"], f));
    }

    [Fact]
    public async Task TheLayoutPage_StartsAtTheUsersLayout_B5cWhenNone_AndApplyWritesTheChoiceAndReadsItBack()
    {
        var f = new Fake();
        var vm = await Make(f);
        var page = Page<StartLayoutPage>(vm);
        Assert.Equal(["B5c", "B1", "B3"], page.Items.Select(i => i.Id));
        Assert.Equal("B5c", page.Chosen);
        page.Items.Single(i => i.Id == "B5c").IsChecked = false;
        page.Items.Single(i => i.Id == "B1").IsChecked = true;
        vm.Summary.Refresh();
        Assert.Contains("KOS Start layout: B1", vm.Summary.Lines);
        foreach (var i in Page<RuntimesPage>(vm).Items) i.IsChecked = false;
        await vm.ApplyAsync();
        Assert.Equal("B1", f.StartLayout);
        Assert.Equal(StepState.Done, Page<DonePage>(vm).Rows.Single(r => r.Name == "Start menu").State);
        var chosenBefore = new Fake();
        chosenBefore.StartLayout = "B3"; // a layout this user already has is where the page starts
        Assert.Equal("B3", Page<StartLayoutPage>(await Make(chosenBefore)).Chosen);
    }

    [Theory]
    [InlineData("B3", false, true)]  // B3 while Windows keeps no recent files: the page warns
    [InlineData("B3", true, false)]
    [InlineData("B5c", false, false)]
    [InlineData("B1", false, false)]
    public async Task ChoosingB3_WarnsOnlyWhileWindowsKeepsNoRecentFiles(string layout, bool recentOn, bool warns)
    {
        var page = Page<StartLayoutPage>(await Make(new Fake { RecentFilesOn = recentOn }));
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        foreach (var i in page.Items) i.IsChecked = i.Id == layout;
        Assert.Equal(warns, page.ShowRecentWarning);
        if (layout != "B5c") Assert.Contains(nameof(StartLayoutPage.ShowRecentWarning), raised); // the view hears about it
    }

    [Fact]
    public async Task ALayoutKosStartsSettingsDontKeep_FailsItsStep()
    {
        var f = new Fake { KeepLayout = false };
        var vm = await Make(f);
        foreach (var i in Page<RuntimesPage>(vm).Items) i.IsChecked = false;
        foreach (var i in Page<StartLayoutPage>(vm).Items) i.IsChecked = i.Id == "B3";
        await vm.ApplyAsync();
        var row = Page<DonePage>(vm).Rows.Single(r => r.Name == "Start menu");
        Assert.Equal(StepState.Failed, row.State);
        Assert.Contains("didn't keep", row.Detail);
    }

    [Fact]
    public async Task ChoosingPortugueseOnTheWelcomePage_SavesIt_AndTheAssistantIsBuiltAgainInPortuguese()
    {
        using var english = UiLanguage.Use(false); // whatever this PC chose: the assistant starts in English unless Portuguese was saved
        string ptNone, ptLayout, ptFirefox, enFirefox;
        using (UiLanguage.Use(true)) (ptNone, ptLayout, ptFirefox) = (Txt.FirstBootNoBrowser, Txt.FirstBootLayoutB5c, Txt.SetupDescFirefox);
        enFirefox = Txt.SetupDescFirefox;
        var f = new Fake();
        var vm = await Make(f);
        var welcome = Page<WelcomePage>(vm);
        Assert.True(welcome.IsEnglish);
        FirstBootViewModel? next = null;
        vm.Replaced += n => next = n;

        welcome.IsEnglish = true; // the language it already shows: nothing saved, nothing rebuilt
        Assert.Empty(f.LanguageSaves);
        Assert.Null(next);

        welcome.IsPortuguese = true;
        Assert.Equal([true], f.LanguageSaves);
        Assert.NotNull(next);
        Assert.NotSame(vm, next);
        Assert.Same(next!.Pages[0], next.Current); // still on the welcome page
        Assert.True(Page<WelcomePage>(next).IsPortuguese);
        // texts fixed when the pages were built are in Portuguese in the new assistant (the old one kept its English)
        Assert.Equal(ptNone, Page<BrowserPage>(next).Items[0].Name);
        Assert.Equal(ptLayout, Page<StartLayoutPage>(next).Items[0].Name);
        Assert.NotEqual(ptNone, Page<BrowserPage>(vm).Items[0].Name);
        // the Install page's catalog, read while the assistant was in English, follows too (the Toolbox it opens next shows it)
        Assert.Equal(ptFirefox, SetupCatalog.Find("firefox")!.Description);
        Assert.NotEqual(enFirefox, ptFirefox);
        Assert.False(f.Done); // changing the language doesn't finish the assistant
    }

    sealed class StartMenuPage : FirstBootPage
    {
        public override string Heading => "Start menu";
        public override IEnumerable<string> Summary => ["Start menu: test"];
    }

    [Fact]
    public async Task AnotherPhaseCanAddAPageBeforeTheSummary()
    {
        FirstBootViewModel.ExtraPages.Add(_ => new StartMenuPage());
        try
        {
            var vm = await Make(new Fake());
            var names = vm.Pages.Select(p => p.GetType().Name).ToList();
            Assert.Equal(names.IndexOf("SummaryPage") - 1, names.IndexOf("StartMenuPage"));
            Assert.Contains("Start menu: test", vm.Summary.Lines);
        }
        finally { FirstBootViewModel.ExtraPages.Clear(); }
    }
}
