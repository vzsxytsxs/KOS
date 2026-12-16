using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Services;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Services page (snapshots) against a fake snapshot store, a fake confirmation, a fake prompt and a fake elevated process: nothing
/// reads or writes a service's registry key, shows a dialog or starts an elevated process. The log folder points at a temp folder.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (AppPaths, the toasts' observer): one class at a time
public sealed class ServicesPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-svc-" + Guid.NewGuid().ToString("N"));
    readonly string _oldRoot = AppPaths.TheKosRoot;
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public ServicesPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS"); // the snapshot folder and the log live under it
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        AppPaths.TheKosRoot = _oldRoot;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    // ---------- fakes ----------

    static ServiceState Svc(string name, int start) => new(name, start, null, new Dictionary<string, int>());
    static ServiceSnapshot Snap(string name, params ServiceState[] services) => new(name, DateTimeOffset.Now, "PC", services);
    static SnapshotInfo Info(string name, string? problem = null) => new(name, DateTime.Now, DateTimeOffset.Now, "PC", 3, false, problem);

    sealed class FakeStore : IServiceSnapshotStore
    {
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_calls) return _calls.ToList(); } }
        public List<SnapshotInfo> Infos { get; } = new();
        public int Legacy { get; set; }
        /// <summary>Snapshots by name; "Current" is the state of the services now.</summary>
        public Dictionary<string, ServiceSnapshot> Data { get; } = new();
        public Exception? LoadError { get; set; }
        public Exception? CaptureError { get; set; }
        public Exception? OrganizeError { get; set; }
        /// <summary>The capture finds the baseline already there and keeps it.</summary>
        public bool CaptureKeepsBaseline { get; set; }
        public ManualResetEventSlim? RestoreGate { get; set; }
        public Func<IReadOnlyList<string>, RestoreResult> RestoreResult { get; set; } =
            names => new RestoreResult("PreRestore.test", names.Select(n => new ServiceRestoreItem(n, true, null)).ToList());
        /// <summary>What reading the registry back says about each name.</summary>
        public Func<IEnumerable<string>, List<ServiceRestoreItem>> VerifyResult { get; set; } =
            names => names.Select(n => new ServiceRestoreItem(n, true, null)).ToList();
        void Record(string call) { lock (_calls) _calls.Add(call); }
        public void ForgetCalls() { lock (_calls) _calls.Clear(); }

        public List<SnapshotInfo> List() { Record("List"); return Infos.ToList(); }
        public int LegacyCount() => Legacy;

        public ServiceSnapshot Load(string name)
        {
            Record("Load " + name);
            if (LoadError is not null) throw LoadError;
            return Data[name];
        }

        public CaptureResult Capture(string name, bool full, bool force, IProgress<(int Done, int Total)>? progress)
        {
            Record($"Capture {name} full={full} force={force}");
            if (CaptureError is not null) throw CaptureError;
            Infos.Add(Info(name));
            Data[name] = Snap(name, Svc("SvcA", 2));
            return new CaptureResult(name, 1, CaptureKeepsBaseline, 0);
        }

        public RestoreResult Restore(string snapshot, IReadOnlyList<string> services)
        {
            Record($"Restore {snapshot}: {string.Join(",", services)}");
            RestoreGate?.Wait();
            return RestoreResult(services);
        }

        public List<ServiceRestoreItem> Verify(ServiceSnapshot snapshot, IEnumerable<string> names)
        {
            var list = names.ToList();
            Record($"Verify {snapshot.Name}: {string.Join(",", list)}");
            return VerifyResult(list);
        }

        public int Organize()
        {
            Record("Organize");
            if (OrganizeError is not null) throw OrganizeError;
            return 4;
        }
    }

    sealed class FakeConfirmer(bool answer) : IRiskConfirmer
    {
        public List<(string Title, string Message, string Button)> Asked { get; } = new();
        public bool Confirm(string title, string consequence, string applyText) { Asked.Add((title, consequence, applyText)); return answer; }
    }

    /// <summary>A page wired to fakes, and what they saw.</summary>
    sealed class Rig
    {
        public required ServicesPageViewModel Page { get; init; }
        public required FakeStore Store { get; init; }
        public required FakeConfirmer Confirmer { get; init; }
        public List<ElevatedJob> Elevated { get; } = new();
        public List<string?> PromptValidations { get; } = new();
        public Exception? ElevatedError { get; set; }
        /// <summary>The prompt's answer: (ok, name, full export).</summary>
        public (bool Ok, string Text, bool Checked) PromptAnswer { get; set; } = (false, "", false);
        public bool Admin { get; set; } = true;
    }

    /// <summary>"Snap1" differs from the live state in SvcB (changed), SvcC (deleted since) and SvcD (not in the snapshot); SvcA is equal.</summary>
    static Rig NewRig(bool admin = true, bool confirm = true, params string[] riskyServices)
    {
        var store = new FakeStore { Legacy = 0 };
        store.Infos.Add(Info("Snap1"));
        store.Data["Snap1"] = Snap("Snap1", Svc("SvcA", 2), Svc("SvcB", 3), Svc("SvcC", 4), Svc("wuauserv", 3));
        store.Data[ServiceSnapshots.Current] = Snap(ServiceSnapshots.Current, Svc("SvcA", 2), Svc("SvcB", 4), Svc("SvcD", 3), Svc("wuauserv", 4));
        var confirmer = new FakeConfirmer(confirm);
        Rig? rig = null;
        var page = new ServicesPageViewModel(Array.Empty<ICatalogItem>(), store, confirmer, () => rig!.Admin,
            (title, message, initial, validate, checkText) =>
            {
                rig!.PromptValidations.Add(validate("Current"));
                rig.PromptValidations.Add(validate("bad name!"));
                rig.PromptValidations.Add(validate("Custom.one"));
                return rig.PromptAnswer;
            },
            job =>
            {
                rig!.Elevated.Add(job);
                return rig.ElevatedError is null ? Task.CompletedTask : Task.FromException(rig.ElevatedError);
            });
        rig = new Rig { Page = page, Store = store, Confirmer = confirmer, Admin = admin };
        return rig;
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    /// <summary>Waits until the page is idle (a command ends with a refresh that compares again): twice, with a pause between.</summary>
    static async Task Settle(ServicesPageViewModel page)
    {
        await WaitUntil(() => !page.IsBusy);
        await Task.Delay(60);
        await WaitUntil(() => !page.IsBusy);
    }

    static async Task Run(ServicesPageViewModel page, ICommand command)
    {
        command.Execute(null);
        await Settle(page);
    }

    static List<ServiceDiffRow> Rows(ServicesPageViewModel page) => page.View.Cast<ServiceDiffRow>().ToList();

    /// <summary>Shown, with Snap1 selected and compared (four differences: SvcB, SvcC, SvcD and wuauserv).</summary>
    static async Task<Rig> Shown(bool admin = true, bool confirm = true)
    {
        var rig = NewRig(admin, confirm);
        await rig.Page.RefreshAsync();
        await WaitUntil(() => Rows(rig.Page).Count == 4);
        rig.Store.ForgetCalls();
        return rig;
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- nothing happens on its own ----------

    [Fact]
    public void ConstructingThePageReadsNoSnapshotAndEnablesOnlyNewSnapshot()
    {
        var rig = NewRig();

        Assert.Empty(rig.Store.Calls);
        Assert.True(rig.Page.NewSnapshotCommand.CanExecute(null));
        Assert.False(rig.Page.RestoreCommand.CanExecute(null));
        Assert.False(rig.Page.CheckAllCommand.CanExecute(null));
        Assert.False(rig.Page.UncheckAllCommand.CanExecute(null));
        Assert.False(rig.Page.ExportCommand.CanExecute(null));
        Assert.False(rig.Page.OrganizeCommand.CanExecute(null));
        Assert.True(rig.Page.ShowOptions);
        Assert.False(rig.Page.ShowSnapshots);
        Assert.Empty(rig.Elevated);
        Assert.Empty(Toasted());
    }

    [Fact]
    public void TheTabsSwitchBetweenOptionsAndSnapshots()
    {
        var rig = NewRig();

        rig.Page.SelectTabCommand.Execute("snapshots");
        Assert.True(rig.Page.ShowSnapshots);
        Assert.False(rig.Page.ShowOptions);

        rig.Page.SelectTabCommand.Execute("options");
        Assert.True(rig.Page.ShowOptions);
    }

    // ---------- refresh and compare (reads only) ----------

    [Fact]
    public async Task ShowingThePageListsTheSnapshotsAndComparesTheFirstOneWithTheLiveState_WritingNothing()
    {
        var rig = NewRig();

        await rig.Page.RefreshAsync();
        await WaitUntil(() => Rows(rig.Page).Count == 4);

        Assert.Single(rig.Page.Snapshots);
        Assert.Equal("Snap1", rig.Page.Selected!.Name);
        Assert.Equal(["SvcB", "SvcC", "SvcD", "wuauserv"], Rows(rig.Page).Select(r => r.Name).Where(n => n != "SvcA").ToList());
        Assert.DoesNotContain(Rows(rig.Page), r => r.Name == "SvcA"); // equal in both: not a difference
        Assert.All(rig.Store.Calls, c => Assert.True(c is "List" || c.StartsWith("Load "), c)); // only reads
        Assert.Contains("Load Snap1", rig.Store.Calls);
        Assert.Contains("Load Current", rig.Store.Calls);
        Assert.Empty(rig.Elevated);
        Assert.Empty(Toasted());
        Assert.False(rig.Page.IsEmpty);
        Assert.False(rig.Page.HasLegacy);
    }

    [Fact]
    public async Task OnlyAServiceInBothStatesCanBeRestored_TheOthersExplainWhy()
    {
        var rig = await Shown();

        var rows = Rows(rig.Page).ToDictionary(r => r.Name);

        Assert.True(rows["SvcB"].Restorable);
        Assert.False(rows["SvcC"].Restorable); // removed since
        Assert.False(rows["SvcD"].Restorable); // not in the snapshot
        Assert.Equal(Txt.ServiceDeleted("SvcC"), rows["SvcC"].Reason);
        Assert.Equal(Txt.NotInSnapshot, rows["SvcD"].Reason);
        rows["SvcC"].IsChecked = true;
        rows["SvcD"].IsChecked = true;
        Assert.False(rows["SvcC"].IsChecked); // it can't be checked
        Assert.False(rows["SvcD"].IsChecked);
        Assert.False(rig.Page.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckAllChecksOnlyTheVisibleRestorableRows_AndUncheckAllClears()
    {
        var rig = await Shown();
        rig.Page.FilterText = "svcb";

        rig.Page.CheckAllCommand.Execute(null);

        Assert.Equal(["SvcB"], Rows(rig.Page).Where(r => r.IsChecked).Select(r => r.Name).ToList()); // filtered view: SvcB only
        Assert.True(rig.Page.RestoreCommand.CanExecute(null));
        Assert.Contains("Checked: 1", rig.Page.Stats);

        rig.Page.FilterText = "";
        rig.Page.UncheckAllCommand.Execute(null);

        Assert.DoesNotContain(Rows(rig.Page), r => r.IsChecked);
        Assert.False(rig.Page.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task ASnapshotThatIsNotValidIsNotLoaded_AndSaysWhy()
    {
        var rig = NewRig();
        rig.Store.Infos.Clear();
        rig.Store.Infos.Add(Info("Broken", problem: "Not a snapshot file."));

        await rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.HasLoadError);

        Assert.Equal("Not a snapshot file.", rig.Page.LoadError);
        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Load "));
        Assert.Empty(Rows(rig.Page));
    }

    [Fact]
    public async Task AFailedCompareShowsTheErrorAndNoRows()
    {
        var rig = NewRig();
        rig.Store.LoadError = new IOException("The snapshot file is locked.");

        await rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.HasLoadError);

        Assert.Equal("The snapshot file is locked.", rig.Page.LoadError);
        Assert.Empty(Rows(rig.Page));
        Assert.False(rig.Page.NoDifferences);
    }

    [Fact]
    public async Task ReloadingTheSameSnapshotKeepsTheCheckmarks()
    {
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;

        await rig.Page.RefreshAsync(); // F5, or coming back to the page
        await WaitUntil(() => Rows(rig.Page).Count == 4 && Rows(rig.Page).Any(r => r.IsChecked));

        Assert.Equal(["SvcB"], Rows(rig.Page).Where(r => r.IsChecked).Select(r => r.Name).ToList());
    }

    [Fact]
    public async Task EqualStatesShowNoDifferences()
    {
        var rig = NewRig();
        rig.Store.Data[ServiceSnapshots.Current] = rig.Store.Data["Snap1"];

        await rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.NoDifferences);

        Assert.Empty(Rows(rig.Page));
    }

    // ---------- restore ----------

    [Fact]
    public async Task RestoreSendsOnlyTheCheckedServices_ThenReadsTheRegistryBack()
    {
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.Equal(["Restore Snap1: SvcB", "Verify Snap1: SvcB"], rig.Store.Calls.Where(c => c.StartsWith("Restore") || c.StartsWith("Verify")).ToList());
        Assert.False(rig.Page.IsError);
        Assert.Equal(Txt.RestoreSummary(1, 1), rig.Page.Message);
        Assert.Empty(rig.Elevated); // already elevated: no second process
        Assert.Empty(rig.Confirmer.Asked); // an ordinary service asks nothing
        Assert.Empty(Toasted()); // all went well: the summary is the message
    }

    [Fact]
    public async Task ARestoreTheRegistryDoesNotConfirmIsAFailure_EvenWhenTheWriteSaidOk()
    {
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.Store.VerifyResult = names => names.Select(n => new ServiceRestoreItem(n, false, "still Manual in the registry")).ToList();

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.True(rig.Page.IsError);
        Assert.Equal(Txt.RestoreSummary(0, 1), rig.Page.Message);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains("still Manual in the registry", toast.Message);
        Assert.Contains("PreRestore.test", toast.Message); // where the safety snapshot is
    }

    [Fact]
    public async Task ASkippedServiceIsReportedAsNotRestored_WithTheReason()
    {
        // The Display Policy Service disabled in an old snapshot: Restore and Verify both answer "skipped" (ServiceSnapshots.RestoreSkipped).
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.Store.RestoreResult = names => new RestoreResult("PreRestore.test", names.Select(n => new ServiceRestoreItem(n, false, Txt.RestoreSkippedDisplayPolicy)).ToList());
        rig.Store.VerifyResult = names => names.Select(n => new ServiceRestoreItem(n, false, Txt.RestoreSkippedDisplayPolicy)).ToList();

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.True(rig.Page.IsError);
        Assert.Equal(Txt.RestoreSummary(0, 1), rig.Page.Message);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains($"SvcB: {Txt.RestoreSkippedDisplayPolicy}", toast.Message);
    }

    [Fact]
    public async Task AServiceTheWriteRefusedStaysAFailureEvenIfTheRegistryLooksRight()
    {
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.Store.RestoreResult = names => new RestoreResult("PreRestore.test", names.Select(n => new ServiceRestoreItem(n, false, "refused by KOS Firewall")).ToList());

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.True(rig.Page.IsError);
        Assert.Contains("refused by KOS Firewall", Assert.Single(Toasted()).Message);
    }

    [Fact]
    public async Task RestoringAHighRiskServiceAsksFirst_AndDecliningRestoresNothing()
    {
        var rig = await Shown(confirm: false);
        Rows(rig.Page).Single(r => r.Name == "wuauserv").IsChecked = true;

        await Run(rig.Page, rig.Page.RestoreCommand);

        var asked = Assert.Single(rig.Confirmer.Asked);
        Assert.Equal(Txt.RiskRestore, asked.Button);
        Assert.Contains("Windows Update", asked.Message); // the consequence of the entry that owns the service
        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Restore") || c.StartsWith("Verify"));
        Assert.Empty(rig.Elevated);
    }

    [Fact]
    public async Task WithoutAdministratorADeclinedHighRiskRestoreSendsNoElevatedJob()
    {
        // The gate is before the choice between this process and the elevated one: declining must stop both.
        var rig = await Shown(admin: false, confirm: false);
        Rows(rig.Page).Single(r => r.Name == "wuauserv").IsChecked = true;

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.Single(rig.Confirmer.Asked);
        Assert.Empty(rig.Elevated);
        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Restore") || c.StartsWith("Verify"));
    }

    [Fact]
    public async Task RestoringAHighRiskServiceConfirmedGoesAhead()
    {
        var rig = await Shown(confirm: true);
        Rows(rig.Page).Single(r => r.Name == "wuauserv").IsChecked = true;

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.Single(rig.Confirmer.Asked);
        Assert.Contains("Restore Snap1: wuauserv", rig.Store.Calls);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task WithoutAdministratorTheRestoreGoesThroughTheElevatedProcess_AndIsStillReadBack()
    {
        var rig = await Shown(admin: false);
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;

        await Run(rig.Page, rig.Page.RestoreCommand);

        var job = Assert.Single(rig.Elevated).Snapshot!;
        Assert.Equal(SnapshotJob.Restore, job.Mode);
        Assert.Equal("Snap1", job.Name);
        Assert.Equal(["SvcB"], job.Services);
        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Restore")); // this process writes nothing itself
        Assert.Contains("Verify Snap1: SvcB", rig.Store.Calls); // but reads the registry back
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task DecliningTheAdministratorPromptShowsItsMessageAndChangesNothing()
    {
        var rig = await Shown(admin: false);
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.ElevatedError = new ElevationCancelledException();

        await Run(rig.Page, rig.Page.RestoreCommand);

        Assert.Single(rig.Elevated);
        Assert.False(rig.Page.IsBusy);
        Assert.False(rig.Page.IsError); // cancelling is not an error
        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Restore") || c.StartsWith("Verify"));
    }

    [Fact]
    public async Task EveryButtonIsOffWhileARestoreRuns()
    {
        var rig = await Shown();
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.Store.RestoreGate = new ManualResetEventSlim(false);
        rig.Page.RestoreCommand.Execute(null);
        try
        {
            await WaitUntil(() => rig.Store.Calls.Any(c => c.StartsWith("Restore")));

            Assert.True(rig.Page.IsBusy);
            Assert.False(rig.Page.RestoreCommand.CanExecute(null));
            Assert.False(rig.Page.NewSnapshotCommand.CanExecute(null));
            Assert.False(rig.Page.CheckAllCommand.CanExecute(null));
            Assert.False(rig.Page.OrganizeCommand.CanExecute(null));
            Assert.Equal(Txt.Restoring, rig.Page.Message);
        }
        finally { rig.Store.RestoreGate.Set(); }
        await Settle(rig.Page);
        Assert.Single(rig.Store.Calls, c => c.StartsWith("Restore"));
    }

    // ---------- Phase 18: the window's bar ----------

    [Fact]
    public async Task TheWindowsBarCountsTheCheckedServicesOnTheSnapshotsTabOnly_RestoresThem_AndDiscardUnchecksEveryOne()
    {
        var rig = await Shown();
        var bar = rig.Page.PendingBar!;
        Assert.Equal(Txt.RestoreChecked, bar.ApplyText);
        Assert.Equal(Txt.RestoreBarNote, bar.Note);
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        Rows(rig.Page).Single(r => r.Name == "wuauserv").IsChecked = true;
        Assert.False(bar.IsVisible);                               // the page opens on Options: the bar is not over that list

        rig.Page.SelectTabCommand.Execute("snapshots");
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.ServicesChecked(2), bar.Text);
        rig.Page.SelectTabCommand.Execute("options");
        Assert.False(bar.IsVisible);
        rig.Page.SelectTabCommand.Execute("snapshots");

        rig.Page.FilterText = "svcb";                              // Discard unchecks the rows the filter hides too
        bar.DiscardCommand.Execute(null);
        Assert.Equal(0, bar.Count);
        rig.Page.FilterText = "";
        Assert.DoesNotContain(Rows(rig.Page), r => r.IsChecked);

        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        Assert.Equal(1, bar.Count);
        bar.ApplyCommand.Execute(null);
        await Settle(rig.Page);
        Assert.Equal(["Restore Snap1: SvcB"], rig.Store.Calls.Where(c => c.StartsWith("Restore")).ToList());
    }

    [Fact]
    public async Task WhileARestoreRunsTheBarStartsNoSecondOneAndUnchecksNothing()
    {
        var rig = await Shown();
        rig.Page.SelectTabCommand.Execute("snapshots");
        Rows(rig.Page).Single(r => r.Name == "SvcB").IsChecked = true;
        rig.Store.RestoreGate = new ManualResetEventSlim(false);
        var bar = rig.Page.PendingBar!;
        bar.ApplyCommand.Execute(null);
        try
        {
            await WaitUntil(() => rig.Store.Calls.Any(c => c.StartsWith("Restore")));
            bar.ApplyCommand.Execute(null);
            bar.DiscardCommand.Execute(null);
            Assert.Equal(1, bar.Count);
        }
        finally { rig.Store.RestoreGate.Set(); }
        await Settle(rig.Page);
        Assert.Single(rig.Store.Calls, c => c.StartsWith("Restore"));
    }

    // ---------- new snapshot ----------

    [Fact]
    public async Task CancellingThePromptCapturesNothing()
    {
        var rig = await Shown();
        rig.PromptAnswer = (false, "", false);

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.DoesNotContain(rig.Store.Calls, c => c.StartsWith("Capture"));
        Assert.Empty(rig.Elevated);
    }

    [Fact]
    public async Task ThePromptRefusesTheNameCurrentAndNamesWithOddCharacters()
    {
        var rig = await Shown();
        rig.PromptAnswer = (false, "", false);

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.Equal([Txt.InvalidSnapshotName, Txt.InvalidSnapshotName, null], rig.PromptValidations);
    }

    [Fact]
    public async Task ANewSnapshotIsCapturedWithTheChosenNameAndListedAndSelected()
    {
        var rig = await Shown();
        rig.PromptAnswer = (true, "Custom.one", true);

        await Run(rig.Page, rig.Page.NewSnapshotCommand);
        await WaitUntil(() => rig.Page.Selected?.Name == "Custom.one");

        Assert.Contains("Capture Custom.one full=True force=False", rig.Store.Calls);
        Assert.Equal(2, rig.Page.Snapshots.Count);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task WithoutAdministratorAProtectedFolderSendsTheCaptureToTheElevatedProcess()
    {
        var rig = await Shown(admin: false);
        rig.PromptAnswer = (true, "Custom.two", false);
        rig.Store.CaptureError = new UnauthorizedAccessException("denied");

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        var job = Assert.Single(rig.Elevated).Snapshot!;
        Assert.Equal(SnapshotJob.Capture, job.Mode);
        Assert.Equal("Custom.two", job.Name);
        Assert.False(job.Full);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task AsAdministratorADeniedCaptureIsAnErrorAndNothingElseRuns()
    {
        var rig = await Shown(admin: true);
        rig.PromptAnswer = (true, "Custom.three", false);
        rig.Store.CaptureError = new UnauthorizedAccessException("denied");

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.Empty(rig.Elevated);
        Assert.True(rig.Page.IsError);
        Assert.Equal("denied", rig.Page.Message);
        Assert.False(rig.Page.IsBusy);
    }

    // ---------- legacy files and the folder ----------

    [Fact]
    public async Task OldSnapshotFilesCanBeMoved_AsAdministratorOrThroughTheElevatedProcess()
    {
        var rig = NewRig();
        rig.Store.Legacy = 3;
        await rig.Page.RefreshAsync();
        Assert.True(rig.Page.HasLegacy);
        Assert.True(rig.Page.OrganizeCommand.CanExecute(null));

        await Run(rig.Page, rig.Page.OrganizeCommand);

        Assert.Contains("Organize", rig.Store.Calls);
        Assert.Empty(rig.Elevated);
        Assert.Equal(Txt.LegacyMoved(4), rig.Page.Message);

        rig.Admin = false;
        rig.Store.OrganizeError = new UnauthorizedAccessException("denied");
        await Run(rig.Page, rig.Page.OrganizeCommand);

        Assert.Equal(SnapshotJob.Organize, Assert.Single(rig.Elevated).Snapshot!.Mode);
        Assert.Equal(Txt.LegacyMovedElevated, rig.Page.Message);
    }

    [Fact]
    public void OpeningAFolderThatDoesNotExistIsAnErrorToastAndStartsNothing()
    {
        var rig = NewRig(); // the snapshot folder is under the temp root and was never created

        rig.Page.OpenFolderCommand.Execute(null);

        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Equal(Txt.FolderNotFound(rig.Page.Folder), toast.Message);
    }

    // ---------- review notes: denied organize, selection by name, the baseline ----------

    [Fact]
    public async Task AsAdministratorADeniedOrganizeIsAnErrorAndNothingElseRuns()
    {
        var rig = NewRig(admin: true);
        rig.Store.Legacy = 2;
        rig.Store.OrganizeError = new UnauthorizedAccessException("denied");
        await rig.Page.RefreshAsync();

        await Run(rig.Page, rig.Page.OrganizeCommand);

        Assert.Empty(rig.Elevated);
        Assert.True(rig.Page.IsError);
        Assert.Equal("denied", rig.Page.Message);
    }

    [Fact]
    public async Task ARefreshKeepsTheSelectedSnapshotByName()
    {
        var rig = NewRig();
        rig.Store.Infos.Add(Info("Snap2"));
        rig.Store.Data["Snap2"] = Snap("Snap2", Svc("SvcA", 2), Svc("SvcB", 2));
        await rig.Page.RefreshAsync();
        await WaitUntil(() => Rows(rig.Page).Count == 4);
        Assert.Equal("Snap1", rig.Page.Selected!.Name);
        rig.Page.Selected = rig.Page.Snapshots.Single(x => x.Name == "Snap2");
        await WaitUntil(() => Rows(rig.Page).Count == 3); // SvcB differs; SvcD and wuauserv are not in Snap2

        await rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.Selected?.Name == "Snap2" && Rows(rig.Page).Count == 3);

        Assert.Equal("Snap2", rig.Page.Selected!.Name);
    }

    [Fact]
    public async Task ReplacingTheBaselineIsForcedOnlyWhenItsFileExists_AndAKeptBaselineIsSaidSo()
    {
        var rig = await Shown();
        Directory.CreateDirectory(ServiceSnapshots.Directory); // under the temp root
        File.WriteAllText(Path.Combine(ServiceSnapshots.Directory, ServiceSnapshots.Baseline + ".json"), "{}");
        rig.PromptAnswer = (true, ServiceSnapshots.Baseline, false);
        rig.Store.CaptureKeepsBaseline = true;

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.Contains($"Capture {ServiceSnapshots.Baseline} full=False force=True", rig.Store.Calls);
        Assert.Equal(Txt.BaselineKept, rig.Page.Message);

        rig.Store.ForgetCalls();
        rig.PromptAnswer = (true, "Custom.five", false); // another name: never forced
        rig.Store.CaptureKeepsBaseline = false;
        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.Contains("Capture Custom.five full=False force=False", rig.Store.Calls);
        Assert.Equal(Txt.SnapshotCaptured("Custom.five", 1, false, 0), rig.Page.Message);
    }

    [Fact]
    public async Task TheElevatedCaptureSaysSo()
    {
        var rig = await Shown(admin: false);
        rig.PromptAnswer = (true, "Custom.six", false);
        rig.Store.CaptureError = new UnauthorizedAccessException("denied");

        await Run(rig.Page, rig.Page.NewSnapshotCommand);

        Assert.Equal(Txt.SnapshotCapturedElevated("Custom.six"), rig.Page.Message);
    }
}
