using System.Diagnostics;
using System.IO;
using KosToolbox.Core.Debloat;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Debloat view models against fake apps: the options' read/apply/undo are delegates over an in-memory state, the "run here" step is a fake
/// (no process is closed, no file of any app is touched) and the elevated process is the Core's own <see cref="ElevatedRunner.Handler"/> seam
/// replaced by a recorder. Whether the user is an administrator is given, not read from the host. The OBS profile form (which reads and writes
/// OBS's own folders) is not part of these tests: no fake app here has the id "obs".
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, ElevatedRunner.Handler, AppPaths for the log): one class at a time
public sealed class DebloatPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    readonly Func<ElevatedJob, CancellationToken, Task<int>> _oldHandler = ElevatedRunner.Handler;
    readonly List<ElevatedJob> _elevated = new();
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-debloat-" + Guid.NewGuid().ToString("N"));

    public DebloatPageTests()
    {
        Directory.CreateDirectory(_dir);
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
        ElevatedRunner.Handler = (job, ct) => { lock (_elevated) _elevated.Add(job); return Task.FromResult(0); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        ElevatedRunner.Handler = _oldHandler;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }
    List<ElevatedJob> Elevated() { lock (_elevated) return _elevated.ToList(); }

    // ---------- fakes ----------

    /// <summary>The state of the fake apps on "disk", changed by the options' Apply and Undo.</summary>
    sealed class Disk
    {
        readonly Dictionary<string, DebloatState> _state = new();
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_calls) return _calls.ToList(); } }
        public Exception? ApplyError { get; set; }
        /// <summary>When set, Apply does not change the state (the run "worked" but reading it back shows nothing).</summary>
        public bool ApplyChangesNothing { get; set; }
        public ManualResetEventSlim? Gate { get; set; }
        public Dictionary<string, Exception> ReadErrors { get; } = new();
        /// <summary>Extra states an option's Apply also sets (a preset changes its functions).</summary>
        public Dictionary<string, string[]> AlsoApplies { get; } = new();
        int _reads;
        public int Reads => Volatile.Read(ref _reads);
        public DebloatState Get(string id) { lock (_state) return _state.GetValueOrDefault(id, DebloatState.NotApplied); }
        public void Set(string id, DebloatState s) { lock (_state) _state[id] = s; }

        public DebloatOption Option(string id, bool undoable = true, bool admin = false, bool closes = false, string? warning = null, bool preset = false, bool oneShot = false) => new()
        {
            Id = id, Name = "Name " + id, Description = "Does " + id + ".", NeedsAdmin = admin, ClosesApp = closes, Warning = warning, IsPreset = preset,
            Read = oneShot ? () => DebloatState.OneShot : () =>
            {
                Interlocked.Increment(ref _reads);
                if (ReadErrors.TryGetValue(id, out var e)) throw e;
                return Get(id);
            },
            Apply = async ct =>
            {
                lock (_calls) _calls.Add("apply " + id);
                if (Gate is { } g) await Task.Run(() => g.Wait(TimeSpan.FromSeconds(10)));
                if (ApplyError is not null) throw ApplyError;
                if (ApplyChangesNothing) return;
                Set(id, DebloatState.Applied);
                foreach (var other in AlsoApplies.GetValueOrDefault(id, [])) Set(other, DebloatState.Applied);
            },
            Undo = undoable ? async ct =>
            {
                lock (_calls) _calls.Add("undo " + id);
                await Task.Yield();
                Set(id, DebloatState.NotApplied);
            } : null,
        };
    }

    /// <summary>Stands in for <see cref="DebloatCatalog.RunAsync"/>: runs the option's own apply or undo.</summary>
    static Task RunHere(DebloatApp app, DebloatOption option, bool undo, CancellationToken ct) => (undo ? option.Undo! : option.Apply)(ct);

    static DebloatApp App(string id, string? exe, params DebloatOption[] options) =>
        new() { Id = id, Name = "App " + id, Icon = id, Executable = () => exe, Options = options };

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    sealed class OptionRig
    {
        public DebloatOptionViewModel Option = null!;
        public Disk Disk = null!;
        public int Refreshed;
        public bool Admin = true;
    }

    /// <summary>One option of a fake app and its box; the page's "read everything again" is a counter.</summary>
    static OptionRig NewOption(Func<Disk, DebloatOption> make, bool admin = true)
    {
        var rig = new OptionRig { Disk = new Disk(), Admin = admin };
        var raw = make(rig.Disk);
        rig.Option = new DebloatOptionViewModel(App("a", null, raw), raw, () => { Interlocked.Increment(ref rig.Refreshed); return Task.CompletedTask; },
            new DebloatHost(() => rig.Admin, RunHere));
        return rig;
    }

    /// <summary>Clicks the box (what ticking or unticking does) and waits for the run and the page refresh.</summary>
    static async Task Click(OptionRig r)
    {
        var refreshed = r.Refreshed;
        r.Option.IsChecked = true;
        await WaitUntil(() => r.Refreshed > refreshed && !r.Option.IsBusy);
    }

    // ---------- one box ----------

    [Fact]
    public void ABoxShowsTheOptionsNameDescriptionAndWhetherItNeedsAdministrator()
    {
        var plain = NewOption(d => d.Option("p", closes: false, preset: true), admin: true);
        var closes = NewOption(d => d.Option("c", closes: true, admin: true), admin: false);
        var adminOk = NewOption(d => d.Option("c", admin: true), admin: true);

        Assert.Equal("Name p", plain.Option.Name);
        Assert.Equal("Does p.", plain.Option.Description);
        Assert.True(plain.Option.IsPreset);
        Assert.Equal("Does c. " + Txt.DebloatClosesApp, closes.Option.Description);
        Assert.True(closes.Option.ShowAdminBadge);   // needs administrator and the toolbox is not one
        Assert.False(adminOk.Option.ShowAdminBadge); // already administrator
        Assert.False(plain.Option.ShowAdminBadge);   // never needs it
    }

    [Fact]
    public void TheCheckStateAndTheClickabilityFollowTheStateReadFromTheSystem()
    {
        var undoable = NewOption(d => d.Option("u"));
        var oneWay = NewOption(d => d.Option("w", undoable: false));

        Assert.False(undoable.Option.IsChecked);                        // nothing read yet: not applied
        undoable.Option.Update(DebloatState.Applied);
        Assert.True(undoable.Option.IsChecked);
        undoable.Option.Update(DebloatState.Partial);
        Assert.Null(undoable.Option.IsChecked);
        undoable.Option.Update(DebloatState.OneShot);
        Assert.False(undoable.Option.IsChecked);                        // a one-shot function is never left ticked
        undoable.Option.Update(DebloatState.NotApplied);
        Assert.False(undoable.Option.IsChecked);

        undoable.Option.Update(DebloatState.Applied);
        Assert.True(undoable.Option.CanClick);                          // applied and can be undone
        oneWay.Option.Update(DebloatState.Applied);
        Assert.False(oneWay.Option.CanClick);                           // applied and nothing to undo with
        oneWay.Option.Update(DebloatState.Partial);
        Assert.True(oneWay.Option.CanClick);                            // part of it is still to do
        oneWay.Option.Update(DebloatState.NotApplied);
        Assert.True(oneWay.Option.CanClick);
    }

    [Fact]
    public async Task TickingABoxAppliesReadsItBackConfirmsAndRefreshesThePage()
    {
        var rig = NewOption(d => d.Option("x"));

        await Click(rig);

        Assert.Equal(new[] { "apply x" }, rig.Disk.Calls);
        Assert.Equal(1, rig.Refreshed);
        Assert.False(rig.Option.IsError);
        Assert.Null(rig.Option.Message);                 // the box itself says it now
        Assert.Equal(DebloatState.Applied, rig.Disk.Get("x"));
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task ABoxThatIsAppliedIsUndoneByTheNextClick()
    {
        var rig = NewOption(d => d.Option("x"));
        rig.Disk.Set("x", DebloatState.Applied);
        rig.Option.Update(DebloatState.Applied);

        await Click(rig);

        Assert.Equal(new[] { "undo x" }, rig.Disk.Calls);
        Assert.Equal(DebloatState.NotApplied, rig.Disk.Get("x"));
        Assert.Null(rig.Option.Message);
        Assert.False(rig.Option.IsError);
    }

    [Fact]
    public async Task APartlyAppliedBoxIsFinishedNotUndone()
    {
        var rig = NewOption(d => d.Option("x"));
        rig.Disk.Set("x", DebloatState.Partial);
        rig.Option.Update(DebloatState.Partial);

        await Click(rig);

        Assert.Equal(new[] { "apply x" }, rig.Disk.Calls);
        Assert.Equal(DebloatState.Applied, rig.Disk.Get("x"));
    }

    [Fact]
    public async Task AOneShotFunctionKeepsItsDoneMessageAndStaysUntickedAndClickable()
    {
        var rig = NewOption(d => d.Option("clean", oneShot: true));

        await Click(rig);

        Assert.Equal(Txt.DebloatDone, rig.Option.Message);
        Assert.False(rig.Option.IsError);
        rig.Option.Update(DebloatState.OneShot);
        Assert.False(rig.Option.IsChecked);
        Assert.True(rig.Option.CanClick);
    }

    [Fact]
    public async Task ARunThatReadsBackAsNotAppliedIsReportedAsNotConfirmed()
    {
        var rig = NewOption(d => d.Option("x", warning: "Careful."));
        rig.Disk.ApplyChangesNothing = true;

        await Click(rig);

        Assert.Equal(Txt.DebloatNotConfirmed, rig.Option.Message);
        Assert.True(rig.Option.IsError);
        Assert.Equal(1, rig.Refreshed);          // the page still reads again: part of the work may be done
        Assert.Empty(Toasted());                 // and no warning for something that is not applied
    }

    [Fact]
    public async Task AnUndoThatLeavesTheOptionAppliedIsReportedAsNotConfirmed()
    {
        var rig = NewOption(d =>
        {
            var o = d.Option("x");
            return new DebloatOption { Id = o.Id, Name = o.Name, Description = o.Description, Warning = "Careful.", Read = o.Read, Apply = o.Apply, Undo = ct => Task.CompletedTask }; // the undo changes nothing
        });
        rig.Disk.Set("x", DebloatState.Applied);
        rig.Option.Update(DebloatState.Applied);

        await Click(rig);

        Assert.Equal(Txt.DebloatNotConfirmed, rig.Option.Message);
        Assert.True(rig.Option.IsError);
        Assert.Empty(Toasted()); // the risk warning is for applying, even if the undo left the option applied
    }

    [Fact]
    public void UpdatingTheStateRaisesTheCheckStateAndTheClickability()
    {
        var rig = NewOption(d => d.Option("x"));
        var raised = new List<string?>();
        rig.Option.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        rig.Option.Update(DebloatState.Applied);

        Assert.Contains(nameof(DebloatOptionViewModel.IsChecked), raised);
        Assert.Contains(nameof(DebloatOptionViewModel.CanClick), raised);
    }

    [Fact]
    public async Task AFailedRunShowsTheErrorAndStillRefreshesThePage()
    {
        var rig = NewOption(d => d.Option("x", warning: "Careful."));
        rig.Disk.ApplyError = new InvalidOperationException("The download failed.");

        await Click(rig);

        Assert.Equal("The download failed.", rig.Option.Message);
        Assert.True(rig.Option.IsError);
        Assert.Equal(1, rig.Refreshed);
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task AnOptionWithARiskWarnsAfterApplyingButNotAfterUndoing()
    {
        var rig = NewOption(d => d.Option("x", warning: "This can break updates."));

        await Click(rig);
        Assert.Single(Toasted(), t => t.Message == "This can break updates." && t.Kind == ToastKind.Warning);

        rig.Option.Update(DebloatState.Applied);
        await Click(rig); // undo
        Assert.Single(Toasted());
    }

    [Fact]
    public async Task AnOptionThatNeedsAdministratorGoesToTheElevatedProcessWithOnlyIdsWhenNotAdministrator()
    {
        var rig = NewOption(d => d.Option("x", admin: true), admin: false);

        await Click(rig);

        var job = Assert.Single(Elevated());
        Assert.Equal("a", job.Debloat!.App);
        Assert.Equal("x", job.Debloat.Option);
        Assert.False(job.Debloat.Undo);
        Assert.Empty(rig.Disk.Calls); // nothing ran in this process
    }

    [Fact]
    public async Task TheElevatedJobForAnUndoSaysUndo()
    {
        var rig = NewOption(d => d.Option("x", admin: true), admin: false);
        rig.Option.Update(DebloatState.Applied);
        rig.Disk.Set("x", DebloatState.Applied);

        await Click(rig);

        Assert.True(Assert.Single(Elevated()).Debloat!.Undo);
    }

    [Fact]
    public async Task AnAdministratorToolboxRunsEvenAnAdminOptionHereWithoutTheElevatedProcess()
    {
        var rig = NewOption(d => d.Option("x", admin: true), admin: true);

        await Click(rig);

        Assert.Empty(Elevated());
        Assert.Equal(new[] { "apply x" }, rig.Disk.Calls);
    }

    [Fact]
    public async Task AnOptionThatNeedsNoAdministratorNeverUsesTheElevatedProcess()
    {
        var rig = NewOption(d => d.Option("x", admin: false), admin: false);

        await Click(rig);

        Assert.Empty(Elevated());
        Assert.Equal(new[] { "apply x" }, rig.Disk.Calls);
    }

    [Fact]
    public async Task ACancelledUacPromptIsShownAsTheMessageAndNothingRuns()
    {
        var rig = NewOption(d => d.Option("x", admin: true), admin: false);
        ElevatedRunner.Handler = (job, ct) => throw new ElevationCancelledException();

        await Click(rig);

        Assert.Equal(new ElevationCancelledException().Message, rig.Option.Message);
        Assert.True(rig.Option.IsError);
        Assert.Empty(rig.Disk.Calls);
    }

    [Fact]
    public async Task WhileABoxRunsItIsBusyNotClickableAndAnotherClickDoesNothing()
    {
        var rig = NewOption(d => d.Option("x"));
        var gate = new ManualResetEventSlim();
        rig.Disk.Gate = gate;

        rig.Option.IsChecked = true;
        await WaitUntil(() => rig.Disk.Calls.Count == 1);
        Assert.True(rig.Option.IsBusy);
        Assert.False(rig.Option.CanClick);
        Assert.Equal(Txt.DebloatApplying, rig.Option.Message);
        rig.Option.IsChecked = true; // a second click
        await Task.Delay(60);
        gate.Set();
        await WaitUntil(() => rig.Refreshed >= 1 && !rig.Option.IsBusy);
        await Task.Delay(60);

        Assert.Equal(new[] { "apply x" }, rig.Disk.Calls); // the second click started nothing (it only asks the page to read again)
        Assert.False(rig.Option.IsError);
    }

    // ---------- an app and the page ----------

    static DebloatAppViewModel NewApp(Disk disk, DebloatApp app, bool admin = true) => new(app, null, true, new DebloatHost(() => admin, RunHere));

    [Fact]
    public async Task AnAppReadsEveryBoxAndSplitsPresetsFromFunctions()
    {
        var disk = new Disk();
        disk.Set("f1", DebloatState.Applied);
        disk.Set("f2", DebloatState.Partial);
        var app = NewApp(disk, App("a", "x", disk.Option("p1", preset: true), disk.Option("f1"), disk.Option("f2"), disk.Option("f3")));

        await app.RefreshAsync();

        Assert.Equal(new[] { "Name p1" }, app.Presets.Select(o => o.Name));
        Assert.Equal(new[] { "Name f1", "Name f2", "Name f3" }, app.Functions.Select(o => o.Name));
        Assert.True(app.HasPresets);
        Assert.Equal(4, disk.Reads);
        Assert.True(app.Options.Single(o => o.Name == "Name f1").IsChecked);
        Assert.Null(app.Options.Single(o => o.Name == "Name f2").IsChecked);
        Assert.False(app.Options.Single(o => o.Name == "Name f3").IsChecked);
    }

    [Fact]
    public async Task AnAppWithoutPresetsSaysSo()
    {
        var disk = new Disk();
        var app = NewApp(disk, App("a", "x", disk.Option("f1")));

        await app.RefreshAsync();

        Assert.False(app.HasPresets);
        Assert.Empty(app.Presets);
    }

    [Fact]
    public async Task ARunOfOnePresetUpdatesTheBoxesItChangedThroughThePageRefresh()
    {
        var disk = new Disk();
        disk.AlsoApplies["p1"] = new[] { "f1" }; // the preset also does function f1
        var app = NewApp(disk, App("a", "x", disk.Option("p1", preset: true), disk.Option("f1")));
        await app.RefreshAsync();
        var preset = app.Options.Single(o => o.IsPreset);
        var f1 = app.Options.Single(o => !o.IsPreset);
        Assert.False(f1.IsChecked);

        preset.IsChecked = true;
        await WaitUntil(() => f1.IsChecked == true && preset.IsChecked == true && !preset.IsBusy);

        Assert.Equal(new[] { "apply p1" }, disk.Calls);
    }

    [Fact]
    public async Task AFailedReadLeavesThatBoxAsItWasAndTheOthersStillUpdate()
    {
        var disk = new Disk();
        disk.Set("f1", DebloatState.Applied);
        disk.Set("f2", DebloatState.Applied);
        var app = NewApp(disk, App("a", "x", disk.Option("f1"), disk.Option("f2"), disk.Option("f3")));
        await app.RefreshAsync();
        disk.Set("f1", DebloatState.NotApplied);
        disk.Set("f3", DebloatState.Applied);
        disk.ReadErrors["f1"] = new IOException("locked");
        disk.ReadErrors["f2"] = new UnauthorizedAccessException("denied");

        await app.RefreshAsync();

        Assert.True(app.Options[0].IsChecked);   // f1: could not be read: still what it was
        Assert.True(app.Options[1].IsChecked);   // f2: same
        Assert.True(app.Options[2].IsChecked);   // f3: read and updated
    }

    [Fact]
    public async Task ABoxThatIsBusyIsNotReadWhileItRuns()
    {
        var disk = new Disk();
        var app = NewApp(disk, App("a", "x", disk.Option("f1")));
        await app.RefreshAsync();
        var reads = disk.Reads;
        var gate = new ManualResetEventSlim();
        disk.Gate = gate;

        app.Options[0].IsChecked = true;
        await WaitUntil(() => app.Options[0].IsBusy && disk.Calls.Count == 1);
        await app.RefreshAsync(); // a refresh in the middle of the run
        Assert.Equal(reads, disk.Reads);
        gate.Set();
        await WaitUntil(() => !app.Options[0].IsBusy);
    }

    [Fact]
    public async Task ThePageListsOnlyTheInstalledAppsAndExpandsTheFirst()
    {
        var disk = new Disk();
        var exe = Path.Combine(_dir, "one.exe");
        File.WriteAllText(exe, "x");
        var page = new DebloatPageViewModel(() => new[]
        {
            App("gone", null, disk.Option("g")),
            App("one", exe, disk.Option("o1")),
            App("two", exe, disk.Option("o2")),
        }, new DebloatHost(() => true, RunHere));

        Assert.False(page.HasDebloatApps);
        await page.RefreshAsync();

        Assert.Equal(new[] { "one", "two" }, page.DebloatApps.Select(a => a.App.Id));
        Assert.True(page.HasDebloatApps);
        Assert.True(page.DebloatApps[0].IsExpanded);
        Assert.False(page.DebloatApps[1].IsExpanded);
        Assert.Equal("App one", page.DebloatApps[0].Header); // a file with no version: just the name
    }

    [Fact]
    public async Task TheHeaderCarriesTheInstalledVersion()
    {
        var disk = new Disk();
        var exe = typeof(DebloatPageTests).Assembly.Location; // a real file with a version
        var version = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
        Assert.False(string.IsNullOrWhiteSpace(version));
        var page = new DebloatPageViewModel(() => new[] { App("one", exe, disk.Option("o1")) }, new DebloatHost(() => true, RunHere));

        await page.RefreshAsync();

        Assert.Equal(Txt.DebloatHeader("App one", version), page.DebloatApps[0].Header);
        Assert.Contains(version!, page.DebloatApps[0].Header);
    }

    [Fact]
    public async Task ReadingThePageAgainKeepsTheViewModelsAndReadsTheStatesAndHeadersAgain()
    {
        var disk = new Disk();
        var exe = Path.Combine(_dir, "one.exe");
        File.WriteAllText(exe, "x");
        var page = new DebloatPageViewModel(() => new[] { App("one", exe, disk.Option("o1")) }, new DebloatHost(() => true, RunHere));
        await page.RefreshAsync();
        var before = page.DebloatApps[0];
        before.Header = "stale";
        Assert.False(before.Options[0].IsChecked);

        disk.Set("o1", DebloatState.Applied); // an app update or the user changed it outside the toolbox
        await page.RefreshAsync();

        Assert.Same(before, page.DebloatApps[0]);
        Assert.Equal("App one", before.Header);
        Assert.True(before.Options[0].IsChecked);
    }

    [Fact]
    public async Task WhenTheInstalledAppsChangeThePageBuildsItsListAgain()
    {
        var disk = new Disk();
        var exe = Path.Combine(_dir, "one.exe");
        File.WriteAllText(exe, "x");
        var installed = new List<DebloatApp> { App("one", exe, disk.Option("o1")) };
        var page = new DebloatPageViewModel(() => installed.ToList(), new DebloatHost(() => true, RunHere));
        await page.RefreshAsync();
        var first = page.DebloatApps[0];

        installed.Add(App("two", exe, disk.Option("o2")));
        await page.RefreshAsync();

        Assert.Equal(new[] { "one", "two" }, page.DebloatApps.Select(a => a.App.Id));
        Assert.NotSame(first, page.DebloatApps[0]);
        installed.Clear();
        await page.RefreshAsync();
        Assert.Empty(page.DebloatApps);
        Assert.False(page.HasDebloatApps);
    }

    [Fact]
    public void TheDefaultPageIsEmptyUntilRefreshedAndNothingRunsOnConstruction()
    {
        var page = new DebloatPageViewModel();

        Assert.Equal("debloat", page.Key);
        Assert.Empty(page.DebloatApps);
        Assert.False(page.HasDebloatApps);
    }
}
