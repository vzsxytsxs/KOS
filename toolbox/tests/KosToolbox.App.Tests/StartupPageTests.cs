using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Startup;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Startup page against a fake startup service (no registry, task scheduler, signature check or removal), a fake confirmation and the
/// toasts' observer: nothing is read from or changed on the system. The entries use the real provider classes only as the tag the page's
/// remove check looks at; their Collect/SetEnabledAsync are never called.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, AppPaths for the log): one class at a time
public sealed class StartupPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-startup-" + Guid.NewGuid().ToString("N"));

    public StartupPageTests()
    {
        Directory.CreateDirectory(_dir);
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- fakes ----------

    /// <summary>One startup entry of the fake system; <see cref="Enabled"/> changes when the page changes it.</summary>
    sealed class Spec
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required IStartupProvider Provider { get; init; }
        public bool? Enabled { get; set; } = true;
        public bool AdvancedOnly { get; init; }
        public bool Delayable { get; init; }
        public int? DelaySeconds { get; set; }
        public string? CriticalReason { get; init; }
        public bool WindowsComponent { get; init; }
        public string? ReadOnlyReason { get; init; }
        public string? ServiceName { get; init; }
        public string? ImagePath { get; init; }
        public string Command { get; init; } = "";
        public string? Publisher { get; init; }
        public string? RunState { get; init; }
        public string StatusDetail { get; init; } = "";
        public IReadOnlyList<KeyValuePair<string, string>> Details { get; init; } = Array.Empty<KeyValuePair<string, string>>();

        public StartupEntry Build() => new()
        {
            Provider = Provider, Id = Id, Name = Name, Location = @"HKCU\Run", Source = "Source of " + Name, Command = Command, ImagePath = ImagePath,
            Enabled = Enabled, StartupType = "Run", RunState = RunState, StatusDetail = StatusDetail, ReadOnlyReason = ReadOnlyReason,
            CriticalReason = CriticalReason, WindowsComponent = WindowsComponent, Publisher = Publisher, Details = Details, ServiceName = ServiceName,
            ValueName = Provider is RunKeyProvider ? Name : null,
            ApprovedSubKey = Delayable ? "Run" : null,
        };
    }

    sealed class FakeStartup : IStartupService
    {
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_calls) return _calls.ToList(); } }
        void Log(string call) { lock (_calls) _calls.Add(call); }
        public void ForgetCalls() { lock (_calls) _calls.Clear(); }

        public List<Spec> Specs { get; } = new();
        public List<IReadOnlyList<string>> Problems { get; } = new();
        public IReadOnlyList<string> ScanProblems { get; set; } = Array.Empty<string>();
        int _scans;
        public int Scans => Volatile.Read(ref _scans);
        public List<(bool Advanced, bool Drivers)> ScanArgs { get; } = new();
        public Exception? ScanError { get; set; }
        /// <summary>Blocks the scan with this number (1 = the first) until the event is set.</summary>
        public Dictionary<int, ManualResetEventSlim> ScanGates { get; } = new();
        public Exception? SetEnabledError { get; set; }
        public ManualResetEventSlim? SetEnabledGate { get; set; }
        public ManualResetEventSlim? SetDelayGate { get; set; }
        public ManualResetEventSlim? SignerGate { get; set; }
        public Exception? RemoveError { get; set; }
        public Exception? DelayError { get; set; }
        public ManualResetEventSlim? DelayReadGate { get; set; }
        public Dictionary<string, string?> Signers { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Hosts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> MicrosoftSigners { get; } = new() { "Microsoft Windows" };

        Spec Find(StartupEntry e) => Specs.First(s => s.Id == e.Id);

        public StartupScan Scan(bool advanced, bool includeDrivers, IProgress<(int Done, int Total, string Source)>? progress)
        {
            var n = Interlocked.Increment(ref _scans);
            lock (ScanArgs) ScanArgs.Add((advanced, includeDrivers));
            Log($"scan advanced={advanced} drivers={includeDrivers}");
            progress?.Report((0, 2, "Run keys"));
            if (ScanGates.TryGetValue(n, out var gate)) gate.Wait(TimeSpan.FromSeconds(10));
            if (ScanError is not null) throw ScanError;
            progress?.Report((2, 2, ""));
            var entries = Specs
                .Where(s => (advanced || !s.AdvancedOnly) && (includeDrivers || s.Provider is not ServiceStartupProvider { Group: StartupGroup.Drivers }))
                .Select(s => s.Build()).ToList();
            return new StartupScan(entries, ScanProblems);
        }

        public IReadOnlyList<string> ActiveSources(bool advanced, bool includeDrivers) =>
            new[] { "Run keys", "Scheduled tasks" }.Concat(advanced ? new[] { "System hooks" } : []).Concat(includeDrivers ? new[] { "Drivers" } : []).ToList();

        public async Task SetEnabledAsync(StartupEntry entry, bool enable)
        {
            Log($"{(enable ? "enable" : "disable")} {entry.Id}");
            if (SetEnabledGate is { } gate) await Task.Run(() => gate.Wait(TimeSpan.FromSeconds(10))); // off the caller's thread: the command returns at once
            await Task.Yield();
            if (SetEnabledError is not null) throw SetEnabledError;
            Find(entry).Enabled = enable;
        }

        public async Task<string> RemoveAsync(StartupEntry entry)
        {
            Log($"remove {entry.Id}");
            await Task.Yield();
            if (RemoveError is not null) throw RemoveError;
            Specs.Remove(Find(entry));
            return @"C:\backup\" + entry.Name;
        }

        public bool CanDelay(StartupEntry entry) => Specs.FirstOrDefault(s => s.Id == entry.Id)?.Delayable == true;

        public int? Delay(StartupEntry entry)
        {
            Log($"delay? {entry.Id}");
            DelayReadGate?.Wait(TimeSpan.FromSeconds(10));
            return Find(entry).DelaySeconds;
        }

        public async Task SetDelayAsync(StartupEntry entry, int seconds)
        {
            Log($"delay {entry.Id} {seconds}");
            if (SetDelayGate is { } gate) await Task.Run(() => gate.Wait(TimeSpan.FromSeconds(10)));
            await Task.Yield();
            if (DelayError is not null) throw DelayError;
            Find(entry).DelaySeconds = seconds;
        }

        public async Task RemoveDelayAsync(StartupEntry entry, bool enable)
        {
            Log($"undelay {entry.Id} enable={enable}");
            await Task.Yield();
            if (DelayError is not null) throw DelayError;
            var s = Find(entry);
            s.DelaySeconds = null;
            if (enable) s.Enabled = true;
        }

        public string DelayTaskName(StartupEntry entry) => "task of " + entry.Name;
        public HashSet<string> Off { get; } = new(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyCollection<string> TurnedOff() => Off;
        public void KeepOn(StartupEntry entry) { Log($"keep {entry.Id}"); Off.Remove(entry.Id); }
        public string? Signer(string path) { SignerGate?.Wait(TimeSpan.FromSeconds(10)); return Signers.GetValueOrDefault(path); }
        public bool IsHost(string path) => Hosts.Contains(path);
        public bool IsMicrosoft(string? signer) => signer is not null && MicrosoftSigners.Contains(signer);
    }

    sealed class FakeConfirmer(bool answer) : IRiskConfirmer
    {
        public List<(string Title, string Message, string Button)> Asked { get; } = new();
        public bool Confirm(string title, string consequence, string applyText) { Asked.Add((title, consequence, applyText)); return answer; }
    }

    sealed class Rig
    {
        public required StartupPageViewModel Page { get; init; }
        public required FakeStartup Svc { get; init; }
        public required FakeConfirmer Confirmer { get; init; }
        public Spec this[string id] => Svc.Specs.First(s => s.Id == id);
    }

    static readonly RunKeyProvider RunKeys = new();
    static readonly ScheduledTaskProvider Tasks = new();
    static readonly ServiceStartupProvider Services = new(drivers: false), Drivers = new(drivers: true);
    static readonly SystemHookProvider Hooks = new();

    /// <summary>
    /// The fake system: logon "Alpha App" (enabled, removable), "beta tool" (disabled, can be delayed), "Edith Helper" with an accent;
    /// task "Backup Task"; services "Spool Svc", "Windows Update" (wuauserv, a High-risk entry's service) and "Core Svc" (critical);
    /// "Mystery" (state unknown), "Locked" (read-only); a driver "Disk Drv" (only when drivers are read) and a hook (Advanced only).
    /// </summary>
    Rig NewRig(bool confirm = true)
    {
        var svc = new FakeStartup();
        var existing = Path.Combine(_dir, "alpha.exe");
        File.WriteAllText(existing, "x");
        svc.Specs.AddRange(new[]
        {
            new Spec { Id = "run|alpha", Name = "Alpha App", Provider = RunKeys, ImagePath = existing, Command = existing + " --tray", Publisher = "Alpha Inc" },
            new Spec { Id = "run|beta", Name = "beta tool", Provider = RunKeys, Enabled = false, Delayable = true, ImagePath = Path.Combine(_dir, "missing.exe") },
            new Spec { Id = "run|edith", Name = "\u00C9dith Helper", Provider = RunKeys },
            new Spec { Id = "run|locked", Name = "Locked", Provider = RunKeys, ReadOnlyReason = "Set by a policy." },
            new Spec { Id = "task|backup", Name = "Backup Task", Provider = Tasks },
            new Spec { Id = "task|mystery", Name = "Mystery", Provider = Tasks, Enabled = null },
            new Spec { Id = "svc|spool", Name = "Spool Svc", Provider = Services, ServiceName = "SpoolerTest", RunState = "Running", StatusDetail = "Start=2" },
            new Spec { Id = "svc|wu", Name = "Windows Update", Provider = Services, ServiceName = "wuauserv", WindowsComponent = true },
            new Spec { Id = "svc|core", Name = "Core Svc", Provider = Services, ServiceName = "CoreTest", CriticalReason = "Windows needs it to start." },
            new Spec { Id = "drv|disk", Name = "Disk Drv", Provider = Drivers },
            new Spec { Id = "hook|one", Name = "Hook Entry", Provider = Hooks, AdvancedOnly = true, Enabled = true, ReadOnlyReason = "Read-only." },
        });
        var confirmer = new FakeConfirmer(confirm);
        return new Rig { Page = new StartupPageViewModel(svc, confirmer), Svc = svc, Confirmer = confirmer };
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

    static List<StartupRowViewModel> Rows(Rig r) => r.Page.View.Cast<StartupRowViewModel>().ToList();
    static List<string> Names(Rig r) => Rows(r).Select(x => x.Name).ToList();

    /// <summary>Read once (Standard) and settled.</summary>
    async Task<Rig> Shown(bool confirm = true)
    {
        var rig = NewRig(confirm);
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        rig.Svc.ForgetCalls();
        return rig;
    }

    /// <summary>Nothing is loading and the signers of the last read have been filled in.</summary>
    static async Task Quiet(Rig r)
    {
        await WaitUntil(() => !r.Page.IsLoading);
        await WaitUntil(() => Rows(r).All(x => x.Signer is not null));
    }

    /// <summary>Runs a command that ends with a fresh read of the system, and waits for it.</summary>
    static async Task Do(Rig r, ICommand command, object? parameter = null)
    {
        var scans = r.Svc.Scans;
        command.Execute(parameter);
        await WaitUntil(() => r.Svc.Scans > scans && !r.Page.IsLoading);
        await Quiet(r);
    }

    static void Select(Rig r, string id) => r.Page.Selected = Rows(r).First(x => x.Entry.Id == id);

    // ---------- turned off in KOS and on again ----------

    [Fact]
    public async Task OnlyWhatWasTurnedOffAndIsOnSaysItCameBackAndTurningItOffAgainEndsIt()
    {
        var rig = NewRig();
        rig.Svc.Off.UnionWith(["RUN|alpha", "run|beta"]); // beta is still off
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Assert.Equal("run|alpha", Assert.Single(Rows(rig), r => r.CameBack).Entry.Id);
        Select(rig, "run|edith");
        Assert.False(rig.Page.TurnOffAgainCommand.CanExecute(null));
        Assert.False(rig.Page.KeepOnCommand.CanExecute(null));
        Select(rig, "run|alpha");
        await Do(rig, rig.Page.TurnOffAgainCommand);
        Assert.Contains("disable run|alpha", rig.Svc.Calls);
        Assert.False(rig["run|alpha"].Enabled);
        Assert.DoesNotContain(Rows(rig), r => r.CameBack);
    }

    [Fact]
    public async Task LeavingItOnChangesNothingAndIsNoLongerSaid()
    {
        var rig = NewRig();
        rig.Svc.Off.Add("run|alpha");
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Select(rig, "run|alpha");
        await Do(rig, rig.Page.KeepOnCommand);
        Assert.True(rig["run|alpha"].Enabled);
        Assert.DoesNotContain(Rows(rig), r => r.CameBack);
        Assert.DoesNotContain(rig.Svc.Calls, c => c.StartsWith("disable"));
    }

    [Fact]
    public async Task HomesButtonTurnsOffOnlyTheUsersOwnEntriesAndSendsTheRestToThePage()
    {
        var rig = NewRig();
        Assert.False(await rig.Page.TurnOffAgainAsync(["run|alpha", "run|beta", "run|gone"]));
        Assert.Equal(["disable run|alpha"], rig.Svc.Calls.Where(c => c.StartsWith("disable"))); // beta is off already, gone is gone
        Assert.Contains((Txt.StartupChanged("Alpha App", false), ToastKind.Success), Toasted());
        rig.Svc.ForgetCalls();
        foreach (var id in new[] { "svc|spool", "svc|core", "task|backup", "driver|disk" }) Assert.True(await rig.Page.TurnOffAgainAsync([id]), id); // a planted id can't disable one from Home
        Assert.DoesNotContain(rig.Svc.Calls, c => c.StartsWith("disable"));
    }

    // ---------- construction and the first read ----------

    [Fact]
    public void ConstructingThePageReadsNothingAndOffersTheStandardFilters()
    {
        var rig = NewRig();

        Assert.Empty(rig.Svc.Calls);
        Assert.Equal(new[] { Txt.FilterAll, Txt.GroupLogon, Txt.GroupTasks, Txt.GroupServices }, rig.Page.Filters.Select(f => f.Label));
        Assert.Equal(Txt.FilterAll, rig.Page.SelectedFilter.Label);
        Assert.True(rig.Page.Modes[0].IsSelected);
        Assert.Equal(Txt.Standard, rig.Page.Modes[0].Key);
        Assert.Equal(Txt.StartupStandardDetail, rig.Page.ModeDetail);
        Assert.Equal(new[] { "At sign-in", "30 s", "1 min", "2 min" }, rig.Page.DelayChoices.Select(c => c.Label));
        Assert.False(rig.Page.EnableCommand.CanExecute(null));
        Assert.False(rig.Page.DisableCommand.CanExecute(null));
        Assert.False(rig.Page.RemoveCommand.CanExecute(null));
        Assert.False(rig.Page.SelectDelayCommand.CanExecute("30"));
        Assert.True(rig.Page.SelectModeCommand.CanExecute(Txt.Advanced));
        Assert.False(rig.Page.HasSelection);
    }

    [Fact]
    public async Task RefreshReadsTheStandardSourcesWithoutDriversAndListsTheRowsByGroupThenName()
    {
        var rig = NewRig();
        rig.Svc.ScanProblems = new[] { "Something couldn't be read." };

        await rig.Page.RefreshAsync();
        await Quiet(rig);

        Assert.Equal(new[] { "scan advanced=False drivers=False" }, rig.Svc.Calls);
        // Logon, then tasks, then services; inside a group by name ignoring case; no driver and no hook (Advanced only).
        Assert.Equal(new[] { "Alpha App", "beta tool", "\u00C9dith Helper", "Locked", "Backup Task", "Mystery", "Core Svc", "Spool Svc", "Windows Update" }, Names(rig));
        Assert.Equal(Txt.StartupCoverage(new[] { "Run keys", "Scheduled tasks" }), rig.Page.Coverage);
        Assert.Equal(Txt.EntriesCount(9, 9), rig.Page.CountText);
        Assert.Equal(new[] { "Something couldn't be read." }, rig.Page.Problems);
        Assert.True(rig.Page.HasProblems);
        Assert.False(rig.Page.IsLoading);
        Assert.Null(rig.Page.ProgressText);
    }

    [Fact]
    public async Task ProgressOfTheReadIsShownWhileItRunsAndClearedAtTheEnd()
    {
        var rig = NewRig();
        var gate = new ManualResetEventSlim();
        rig.Svc.ScanGates[1] = gate;

        var read = rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.IsLoading && rig.Page.ProgressText == Txt.ReadingSource("Run keys"));
        Assert.False(rig.Page.EnableCommand.CanExecute(null)); // nothing can be toggled while the list is being read
        gate.Set();
        await read;

        Assert.False(rig.Page.IsLoading);
        Assert.Null(rig.Page.ProgressText);
    }

    [Fact]
    public async Task AFailedReadShowsTheReasonAndStopsLoading()
    {
        var rig = NewRig();
        rig.Svc.ScanError = new InvalidOperationException("access denied");

        await rig.Page.RefreshAsync();

        Assert.Equal(new[] { Txt.StartupScanFailed("access denied") }, rig.Page.Problems);
        Assert.False(rig.Page.IsLoading);
        Assert.Empty(Rows(rig));
    }

    [Fact]
    public async Task ASlowerReadThatFinishesAfterANewerOneNeverReplacesIt()
    {
        var rig = NewRig();
        var gate = new ManualResetEventSlim();
        rig.Svc.ScanGates[1] = gate; // the first read (Standard) waits

        var first = rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Svc.Scans == 1);
        rig.Page.SelectModeCommand.Execute(Txt.Advanced); // starts the second read, which finishes at once
        await WaitUntil(() => rig.Svc.Scans == 2 && !rig.Page.IsLoading);
        Assert.Contains("Hook Entry", Names(rig));

        gate.Set(); // the stale read now finishes: its result (no hook) must be dropped
        await first;
        await Task.Delay(60);

        Assert.Contains("Hook Entry", Names(rig));
        Assert.False(rig.Page.IsLoading);
    }

    // ---------- modes, filters and search ----------

    [Fact]
    public async Task AdvancedModeAddsTheHooksAndDriversFiltersReadsAdvancedAndGoesBackToAll()
    {
        var rig = await Shown();
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupLogon);

        await Do(rig, rig.Page.SelectModeCommand, Txt.Advanced);

        Assert.Equal(new[] { "scan advanced=True drivers=False" }, rig.Svc.Calls);
        Assert.Equal(new[] { Txt.FilterAllNoDrivers, Txt.GroupLogon, Txt.GroupTasks, Txt.GroupServices, Txt.GroupHooks, Txt.GroupDrivers }, rig.Page.Filters.Select(f => f.Label));
        Assert.Equal(Txt.FilterAllNoDrivers, rig.Page.SelectedFilter.Label);
        Assert.Equal(Txt.StartupAdvancedDetail, rig.Page.ModeDetail);
        Assert.True(rig.Page.Modes.Single(m => m.Key == Txt.Advanced).IsSelected);
        Assert.False(rig.Page.Modes.Single(m => m.Key == Txt.Standard).IsSelected);
        Assert.Contains("Hook Entry", Names(rig));
        Assert.DoesNotContain("Disk Drv", Names(rig));
    }

    [Fact]
    public async Task ChoosingTheModeThatIsAlreadyActiveReadsNothing()
    {
        var rig = await Shown();

        rig.Page.SelectModeCommand.Execute(Txt.Standard);
        await Task.Delay(60);

        Assert.Empty(rig.Svc.Calls);
    }

    [Fact]
    public async Task AFilterShowsOnlyItsGroupAndTheCountSaysHowManyOfTheTotal()
    {
        var rig = await Shown();

        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupTasks);
        Assert.Equal(new[] { "Backup Task", "Mystery" }, Names(rig));
        Assert.Equal(Txt.EntriesCount(2, 9), rig.Page.CountText);

        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupServices);
        Assert.Equal(new[] { "Core Svc", "Spool Svc", "Windows Update" }, Names(rig));

        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupLogon);
        Assert.Equal(new[] { "Alpha App", "beta tool", "\u00C9dith Helper", "Locked" }, Names(rig));
        Assert.Empty(rig.Svc.Calls); // a filter never reads the system again
    }

    [Fact]
    public async Task SearchMatchesNameSourceAndCommandIgnoringCaseAndAccentsAndClearsWithItsCommand()
    {
        var rig = await Shown();

        rig.Page.SearchText = "EDITH";
        Assert.Equal(new[] { "\u00C9dith Helper" }, Names(rig));
        Assert.Equal(Txt.EntriesCount(1, 9), rig.Page.CountText);

        rig.Page.SearchText = "--tray"; // only in a command line
        Assert.Equal(new[] { "Alpha App" }, Names(rig));

        rig.Page.SearchText = "source of spool"; // the source label
        Assert.Equal(new[] { "Spool Svc" }, Names(rig));

        rig.Page.SearchText = "  nothing like this  ";
        Assert.Empty(Names(rig));

        rig.Page.ClearSearchCommand.Execute(null);
        Assert.Equal("", rig.Page.SearchText);
        Assert.Equal(9, Names(rig).Count);
    }

    [Fact]
    public async Task SearchAndFilterWorkTogether()
    {
        var rig = await Shown();
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupServices);

        rig.Page.SearchText = "svc";

        Assert.Equal(new[] { "Core Svc", "Spool Svc" }, Names(rig));
        Assert.Equal(Txt.EntriesCount(2, 9), rig.Page.CountText);
    }

    // ---------- drivers ----------

    [Fact]
    public async Task TheDriversFilterWarnsThenReadsDriversOnceAndKeepsThemWhileRefreshing()
    {
        var rig = await Shown();
        await Do(rig, rig.Page.SelectModeCommand, Txt.Advanced);
        rig.Svc.ForgetCalls();

        var scans = rig.Svc.Scans;
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupDrivers);
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);

        Assert.Equal(new[] { "scan advanced=True drivers=True" }, rig.Svc.Calls);
        Assert.Equal(new[] { "Disk Drv" }, Names(rig));
        Assert.Contains(Toasted(), t => t.Message == Txt.DriversWarning && t.Kind == ToastKind.Warning);
        Assert.Equal(Txt.EntriesCount(1, 11), rig.Page.CountText); // drivers count in the total only on their own filter

        rig.Svc.ForgetCalls();
        await rig.Page.RefreshAsync();
        Assert.Equal(new[] { "scan advanced=True drivers=True" }, rig.Svc.Calls); // still the drivers filter: still read with drivers

        rig.Svc.ForgetCalls();
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupLogon); // away from drivers
        await rig.Page.RefreshAsync();
        Assert.Equal(new[] { "scan advanced=True drivers=False" }, rig.Svc.Calls);
    }

    [Fact]
    public async Task DriversAlreadyReadStayOutOfTheGeneralFilter()
    {
        var rig = await Shown();
        await Do(rig, rig.Page.SelectModeCommand, Txt.Advanced);
        var scans = rig.Svc.Scans;
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupDrivers);
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);
        Assert.Contains("Disk Drv", Names(rig));

        rig.Page.SelectedFilter = rig.Page.Filters[0]; // all sources (except drivers)

        Assert.DoesNotContain("Disk Drv", Names(rig));
        Assert.Contains("Hook Entry", Names(rig));
    }

    [Fact]
    public async Task IfTheDriversCannotBeReadTheGeneralFilterIsShownAgainNotAnEmptyDriverList()
    {
        var rig = await Shown();
        await Do(rig, rig.Page.SelectModeCommand, Txt.Advanced);
        rig.Svc.ScanError = new InvalidOperationException("no access");

        var scans = rig.Svc.Scans;
        rig.Page.SelectedFilter = rig.Page.Filters.First(f => f.Label == Txt.GroupDrivers);
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);

        Assert.Equal(Txt.FilterAllNoDrivers, rig.Page.SelectedFilter.Label);
        Assert.Equal(new[] { Txt.StartupScanFailed("no access") }, rig.Page.Problems);
    }

    // ---------- Microsoft-signed rows and signers ----------

    [Fact]
    public async Task SignersFillInAfterTheListAndNameWhoSignedEachFile()
    {
        var rig = NewRig();
        var alpha = rig["run|alpha"].ImagePath!;
        var hostFile = Path.Combine(_dir, "wscript.exe");
        File.WriteAllText(hostFile, "x");
        rig.Svc.Specs.Add(new Spec { Id = "run|host", Name = "Script", Provider = RunKeys, ImagePath = hostFile });
        rig.Svc.Signers[alpha] = "Alpha Inc";
        rig.Svc.Signers[hostFile] = "Microsoft Windows";
        rig.Svc.Hosts.Add(hostFile);

        await rig.Page.RefreshAsync();
        await Quiet(rig);

        var rows = Rows(rig).ToDictionary(x => x.Entry.Id);
        Assert.Equal("Alpha Inc", rows["run|alpha"].Signer);
        Assert.Equal("File not found", rows["run|beta"].Signer);               // no signer, the file isn't there
        Assert.Equal("Microsoft Windows (wscript.exe)", rows["run|host"].Signer); // a host names the script too
        Assert.Equal("", rows["run|edith"].Signer);                             // no file at all
        Assert.False(rows["run|host"].MicrosoftSigned);                         // a Windows host always shows
        Assert.False(rows["run|alpha"].MicrosoftSigned);
    }

    [Fact]
    public async Task AFileThatExistsButIsNotSignedSaysNotSigned()
    {
        var rig = NewRig(); // alpha.exe exists and has no signer in the fake

        await rig.Page.RefreshAsync();
        await Quiet(rig);

        Assert.Equal("Not signed", Rows(rig).Single(x => x.Entry.Id == "run|alpha").Signer);
    }

    [Fact]
    public async Task HideMicrosoftHidesOnlyEntriesSignedByMicrosoftAndShowsThemAgain()
    {
        var rig = NewRig();
        var ms = Path.Combine(_dir, "ms.exe");
        File.WriteAllText(ms, "x");
        rig.Svc.Specs.Add(new Spec { Id = "run|ms", Name = "Microsoft Thing", Provider = RunKeys, ImagePath = ms });
        rig.Svc.Signers[ms] = "Microsoft Windows";
        rig.Svc.Signers[rig["run|alpha"].ImagePath!] = "Alpha Inc";
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Assert.Contains("Microsoft Thing", Names(rig));

        rig.Page.HideMicrosoft = true;
        Assert.DoesNotContain("Microsoft Thing", Names(rig));
        Assert.Contains("Alpha App", Names(rig));
        Assert.Contains("beta tool", Names(rig)); // missing file: always shown
        Assert.Equal(Txt.EntriesCount(9, 10), rig.Page.CountText);

        rig.Page.HideMicrosoft = false;
        Assert.Contains("Microsoft Thing", Names(rig));
    }

    [Fact]
    public async Task HideMicrosoftStaysOnAcrossAReadAndAppliesWhenTheNewSignersArrive()
    {
        var rig = NewRig();
        var ms = Path.Combine(_dir, "ms.exe");
        File.WriteAllText(ms, "x");
        rig.Svc.Specs.Add(new Spec { Id = "run|ms", Name = "Microsoft Thing", Provider = RunKeys, ImagePath = ms });
        rig.Svc.Signers[ms] = "Microsoft Windows";
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        rig.Page.HideMicrosoft = true;

        await rig.Page.RefreshAsync(); // new rows: their signers are read again
        await Quiet(rig);
        await WaitUntil(() => !Names(rig).Contains("Microsoft Thing"));

        Assert.DoesNotContain("Microsoft Thing", Names(rig));
    }

    [Fact]
    public async Task WhileTheListIsBeingReadTheSelectedEntryCannotBeToggled()
    {
        var rig = await Shown();
        Select(rig, "run|beta"); // disabled: Enable is offered
        Assert.True(rig.Page.EnableCommand.CanExecute(null));
        var gate = new ManualResetEventSlim();
        rig.Svc.ScanGates[rig.Svc.Scans + 1] = gate;

        var read = rig.Page.RefreshAsync();
        await WaitUntil(() => rig.Page.IsLoading);
        Assert.False(rig.Page.EnableCommand.CanExecute(null));
        gate.Set();
        await read;
        await Quiet(rig);

        Assert.True(rig.Page.EnableCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhileADelayChangeRunsToggleRemoveAndModeCommandsAreOff()
    {
        var rig = await Shown();
        Select(rig, "run|beta");
        var gate = new ManualResetEventSlim();
        rig.Svc.SetDelayGate = gate;
        var scans = rig.Svc.Scans;

        rig.Page.SelectDelayCommand.Execute("30");
        await WaitUntil(() => rig.Svc.Calls.Contains("delay run|beta 30"));

        Assert.False(rig.Page.EnableCommand.CanExecute(null)); // the entry is disabled, so Enable would be offered if the page were idle
        Assert.False(rig.Page.RemoveCommand.CanExecute(null));
        Assert.False(rig.Page.SelectModeCommand.CanExecute(Txt.Advanced));
        gate.Set();
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);
        await Quiet(rig);
        Assert.True(rig.Page.EnableCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhileAToggleRunsTheDelayChoicesAreOffEvenForADelayableEntry()
    {
        var rig = await Shown();
        Select(rig, "run|beta"); // delayable and disabled
        Assert.True(rig.Page.SelectDelayCommand.CanExecute("30"));
        var gate = new ManualResetEventSlim();
        rig.Svc.SetEnabledGate = gate;
        var scans = rig.Svc.Scans;

        rig.Page.EnableCommand.Execute(null);
        await WaitUntil(() => rig.Svc.Calls.Contains("enable run|beta"));

        Assert.False(rig.Page.SelectDelayCommand.CanExecute("30"));
        gate.Set();
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);
        await Quiet(rig);
        Assert.True(rig.Page.SelectDelayCommand.CanExecute("30"));
    }

    [Fact]
    public async Task AfterARemovalTheSelectionIsClearedEvenIfTheReadThatFollowsFails()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");
        rig.Svc.ScanError = new InvalidOperationException("cannot read");
        var scans = rig.Svc.Scans;

        rig.Page.RemoveCommand.Execute(null);
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);
        await Task.Delay(50);

        Assert.Null(rig.Page.Selected);
        Assert.False(rig.Page.HasSelection);
        Assert.Contains("remove run|alpha", rig.Svc.Calls);
    }

    [Fact]
    public async Task SignersOfAReadThatWasReplacedAreNeverAppliedToItsOldRows()
    {
        var rig = NewRig();
        var gate = new ManualResetEventSlim();
        rig.Svc.SignerGate = gate; // the signer checks of every read wait
        rig.Svc.Signers[rig["run|alpha"].ImagePath!] = "Alpha Inc";

        await rig.Page.RefreshAsync();
        var oldRows = Rows(rig);
        await rig.Page.RefreshAsync(); // a newer read replaces the list while the first one's signers are still being checked
        var newRows = Rows(rig);
        gate.Set();
        await WaitUntil(() => newRows.All(r => r.Signer is not null));
        await Task.Delay(100);

        Assert.Equal("Alpha Inc", newRows.Single(r => r.Entry.Id == "run|alpha").Signer);
        Assert.All(oldRows, r => Assert.Null(r.Signer));
    }

    // ---------- the row ----------

    [Fact]
    public async Task ARowShowsItsStateGroupAndWhyItCannotBeRemoved()
    {
        var rig = await Shown();
        var rows = Rows(rig).ToDictionary(x => x.Entry.Id);

        Assert.Equal(Txt.Enabled, rows["run|alpha"].Status);
        Assert.False(rows["run|alpha"].IsDisabled);
        Assert.True(rows["run|beta"].IsDisabled);
        Assert.Equal(Txt.Disabled, rows["run|beta"].Status);
        Assert.True(rows["task|mystery"].IsUnknown);
        Assert.Equal(Txt.Unknown, rows["task|mystery"].Status);
        Assert.True(rows["svc|core"].IsCritical);
        Assert.False(rows["run|alpha"].IsCritical);
        Assert.Equal(Txt.GroupName(StartupGroup.Services), rows["svc|spool"].GroupName);
        Assert.Equal("Source of Alpha App", rows["run|alpha"].Source);
        Assert.Contains("Source of Alpha App", rows["run|alpha"].SearchText);

        Assert.True(rows["run|alpha"].CanRemove);
        Assert.Null(rows["run|alpha"].CannotRemove);
        Assert.Equal("Remove this entry (a backup is saved first)", rows["run|alpha"].RemoveTip);
        Assert.False(rows["svc|core"].CanRemove); // critical for Windows
        Assert.Equal(rows["svc|core"].CannotRemove, rows["svc|core"].RemoveTip);
        Assert.Contains("critical", rows["svc|core"].CannotRemove);
        Assert.Contains("Windows' own scheduled tasks", StartupRemoval.CannotRemove(new Spec { Id = "task|w", Name = "w", Provider = Tasks, WindowsComponent = true }.Build()));
    }

    // ---------- the selection ----------

    [Fact]
    public async Task SelectionShowsTheDetailsInOrderAndTheirWarningsAndReadOnlyReasons()
    {
        var rig = NewRig();
        rig.Svc.Specs.RemoveAll(s => s.Id == "svc|spool");
        rig.Svc.Specs.Add(new Spec
        {
            Id = "svc|spool", Name = "Spool Svc", Provider = Services, ServiceName = "SpoolerTest", RunState = "Running", StatusDetail = "Start=2",
            ImagePath = @"C:\Windows\spool.exe", Command = "spool.exe -x", Details = new[] { new KeyValuePair<string, string>("Account", "LocalSystem") },
        });
        await rig.Page.RefreshAsync();
        await Quiet(rig);

        Select(rig, "svc|spool");
        Assert.True(rig.Page.HasSelection);
        Assert.Equal(new[] { Txt.ColStatus, Txt.ColStartupType, Txt.ColRunState, Txt.ColSource, Txt.ColLocation, Txt.ColCommand, Txt.DetailFile, "Account" },
            rig.Page.SelectedDetails.Select(d => d.Key));
        Assert.Equal(Txt.Enabled + " \u00B7 Start=2", rig.Page.SelectedDetails[0].Value);
        Assert.Equal("Running", rig.Page.SelectedDetails[2].Value);
        Assert.Null(rig.Page.SelectedWarning);
        Assert.Null(rig.Page.SelectedReadOnly);

        Select(rig, "svc|core");
        Assert.Equal("Windows needs it to start.", rig.Page.SelectedWarning);

        Select(rig, "run|locked");
        Assert.Equal("Set by a policy.", rig.Page.SelectedReadOnly);

        Select(rig, "task|mystery");
        Assert.Equal(Txt.StateUnknownCantChange, rig.Page.SelectedReadOnly);

        rig.Page.Selected = null;
        Assert.False(rig.Page.HasSelection);
        Assert.Empty(rig.Page.SelectedDetails);
    }

    [Fact]
    public async Task EnableAndDisableAreOnlyOfferedForTheCurrentStateOfAnEntryThatCanChange()
    {
        var rig = await Shown();

        Select(rig, "run|alpha"); // enabled
        Assert.True(rig.Page.DisableCommand.CanExecute(null));
        Assert.False(rig.Page.EnableCommand.CanExecute(null));

        Select(rig, "run|beta"); // disabled
        Assert.True(rig.Page.EnableCommand.CanExecute(null));
        Assert.False(rig.Page.DisableCommand.CanExecute(null));

        Select(rig, "task|mystery"); // state unknown
        Assert.False(rig.Page.EnableCommand.CanExecute(null));
        Assert.False(rig.Page.DisableCommand.CanExecute(null));

        Select(rig, "run|locked"); // read-only
        Assert.False(rig.Page.EnableCommand.CanExecute(null));
        Assert.False(rig.Page.DisableCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEntryThatCannotBeChangedIsNeverSentToTheServiceEvenIfTheCommandRunsAnyway()
    {
        var rig = await Shown();

        foreach (var id in new[] { "run|locked", "task|mystery" })
        {
            Select(rig, id);
            rig.Page.DisableCommand.Execute(null);
            rig.Page.EnableCommand.Execute(null);
        }
        await Task.Delay(100);

        Assert.Empty(rig.Svc.Calls);
        Assert.Null(rig.Page.Message);
    }

    [Fact]
    public async Task TheSelectionIsKeptByIdAcrossAReadAndDroppedWhenTheEntryIsGone()
    {
        var rig = await Shown();
        Select(rig, "task|backup");

        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Assert.Equal("Backup Task", rig.Page.Selected?.Name);

        rig.Svc.Specs.RemoveAll(s => s.Id == "task|backup");
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Assert.Null(rig.Page.Selected);
    }

    // ---------- disable and enable ----------

    [Fact]
    public async Task DisablingAnEntryChangesItReadsTheSystemAgainAndReportsTheVerifiedState()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");

        await Do(rig, rig.Page.DisableCommand);

        Assert.Equal(new[] { "disable run|alpha", "scan advanced=False drivers=False" }, rig.Svc.Calls);
        Assert.Equal(Txt.StartupChanged("Alpha App", false), rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.True(Rows(rig).Single(x => x.Name == "Alpha App").IsDisabled); // the row comes from the fresh read
        Assert.Equal("Alpha App", rig.Page.Selected?.Name);
        Assert.True(rig.Page.EnableCommand.CanExecute(null));
        Assert.DoesNotContain(Toasted(), t => t.Kind == ToastKind.Warning); // an ordinary entry carries no warning
    }

    [Fact]
    public async Task EnablingADelayedEntryFirstRemovesItsDelayTaskSoItDoesNotStartTwice()
    {
        var rig = await Shown();
        rig["run|beta"].DelaySeconds = 60;
        Select(rig, "run|beta");
        rig.Svc.ForgetCalls();

        await Do(rig, rig.Page.EnableCommand);

        var calls = rig.Svc.Calls;
        var undelay = calls.IndexOf("undelay run|beta enable=False");
        var enable = calls.IndexOf("enable run|beta");
        Assert.True(undelay >= 0 && enable > undelay, string.Join(" | ", calls));
        Assert.Null(rig["run|beta"].DelaySeconds);
        Assert.True(rig["run|beta"].Enabled);
        Assert.Equal(Txt.StartupChanged("beta tool", true), rig.Page.Message);
    }

    [Fact]
    public async Task DisablingADelayedEntryLeavesItsDelayTaskAlone()
    {
        var rig = await Shown();
        rig["run|beta"].Enabled = true;
        rig["run|beta"].DelaySeconds = 30;
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Select(rig, "run|beta");
        rig.Svc.ForgetCalls();

        await Do(rig, rig.Page.DisableCommand);

        Assert.DoesNotContain(rig.Svc.Calls, c => c.StartsWith("undelay", StringComparison.Ordinal));
        Assert.Equal(30, rig["run|beta"].DelaySeconds);
    }

    [Fact]
    public async Task AFailedChangeReportsTheErrorChangesNothingAndStillReadsAgain()
    {
        var rig = await Shown();
        rig.Svc.SetEnabledError = new InvalidOperationException("The registry refused.");
        Select(rig, "run|alpha");

        await Do(rig, rig.Page.DisableCommand);

        Assert.Equal("The registry refused.", rig.Page.Message);
        Assert.True(rig.Page.IsError);
        Assert.True(rig["run|alpha"].Enabled);
        Assert.False(Rows(rig).Single(x => x.Name == "Alpha App").IsDisabled);
        Assert.DoesNotContain(Toasted(), t => t.Kind == ToastKind.Warning); // the warning is only for a change that happened
    }

    [Fact]
    public async Task ACancelledUacPromptIsAMessageNotAnError()
    {
        var rig = await Shown();
        rig.Svc.SetEnabledError = new ElevationCancelledException();
        Select(rig, "run|alpha");

        await Do(rig, rig.Page.DisableCommand);

        Assert.Equal(new ElevationCancelledException().Message, rig.Page.Message);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task WhileAChangeRunsTheOtherCommandsAreOffAndTheyComeBackAfterwards()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");
        var gate = new ManualResetEventSlim();
        rig.Svc.SetEnabledGate = gate;
        var scans = rig.Svc.Scans;

        rig.Page.DisableCommand.Execute(null);
        await WaitUntil(() => rig.Svc.Calls.Contains("disable run|alpha"));

        Assert.Equal(Txt.Applying, rig.Page.Message);
        Assert.False(rig.Page.RemoveCommand.CanExecute(null));
        Assert.False(rig.Page.SelectModeCommand.CanExecute(Txt.Advanced));
        Assert.False(rig.Page.SelectDelayCommand.CanExecute("30"));
        gate.Set();
        await WaitUntil(() => rig.Svc.Scans > scans && !rig.Page.IsLoading);
        await Quiet(rig);

        Assert.True(rig.Page.RemoveCommand.CanExecute(null));
        Assert.True(rig.Page.SelectModeCommand.CanExecute(Txt.Advanced));
    }

    // ---------- warnings and the High-risk confirmation ----------

    [Fact]
    public async Task DisablingACriticalEntryAppliesAndWarnsWithTheKindOfEntry()
    {
        var rig = await Shown();
        Select(rig, "svc|core");

        await Do(rig, rig.Page.DisableCommand);

        Assert.False(rig["svc|core"].Enabled.GetValueOrDefault(true));
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Warning && t.Message == "Core Svc: " + Txt.CriticalWarning(Txt.WordService, "Windows needs it to start."));
        Assert.Empty(rig.Confirmer.Asked); // not a High-risk entry: a warning after the fact, no dialog
    }

    [Fact]
    public async Task EnablingACriticalEntryDoesNotWarn()
    {
        var rig = await Shown();
        rig["svc|core"].Enabled = false;
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Select(rig, "svc|core");

        await Do(rig, rig.Page.EnableCommand);

        Assert.True(rig["svc|core"].Enabled);
        Assert.DoesNotContain(Toasted(), t => t.Kind == ToastKind.Warning);
    }

    [Fact]
    public async Task DisablingAWindowsComponentWarnsThatWindowsFeaturesDependOnIt()
    {
        var rig = await Shown();
        rig.Svc.Specs.Add(new Spec { Id = "task|win", Name = "Windows Task", Provider = Tasks, WindowsComponent = true });
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Select(rig, "task|win");

        await Do(rig, rig.Page.DisableCommand);

        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Warning && t.Message == "Windows Task: " + Txt.WindowsComponentWarning(Txt.WordTask));
    }

    // ---------- Phase 18: the row's switch and the drawer ----------

    [Fact]
    public async Task ARowsSwitchChangesItsOwnRow_NotTheSelectedOne_FromWhatWasRead()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");                                   // another row is the selected one
        var beta = Rows(rig).First(x => x.Entry.Id == "run|beta");
        Assert.False(beta.IsOn);
        Assert.True(rig.Page.ToggleCommand.CanExecute(beta));

        await Do(rig, rig.Page.ToggleCommand, beta);                // off: the switch turns it on

        Assert.Contains("enable run|beta", rig.Svc.Calls);
        Assert.DoesNotContain(rig.Svc.Calls, c => c.Contains("run|alpha") && !c.StartsWith("delay?"));
        Assert.True(Rows(rig).First(x => x.Entry.Id == "run|beta").IsOn);       // shown from the fresh read
        Assert.Equal("run|alpha", rig.Page.Selected?.Entry.Id);

        rig.Svc.ForgetCalls();
        await Do(rig, rig.Page.ToggleCommand, Rows(rig).First(x => x.Entry.Id == "run|alpha"));   // on: the switch turns it off
        Assert.Contains("disable run|alpha", rig.Svc.Calls);
        Assert.False(Rows(rig).First(x => x.Entry.Id == "run|alpha").IsOn);
    }

    [Fact]
    public async Task ARowThatCannotBeChangedHasNoSwitch_AndSaysWhy()
    {
        var rig = await Shown();
        var locked = Rows(rig).First(x => x.Entry.Id == "run|locked");
        var mystery = Rows(rig).First(x => x.Entry.Id == "task|mystery");

        Assert.False(locked.CanToggle);
        Assert.Equal("Set by a policy.", locked.ReadOnlyTip);
        Assert.False(mystery.CanToggle);
        Assert.Equal(Txt.StateUnknownCantChange, mystery.ReadOnlyTip);
        Assert.False(rig.Page.ToggleCommand.CanExecute(locked));
        Assert.False(rig.Page.ToggleCommand.CanExecute(mystery));
        Assert.False(rig.Page.ToggleCommand.CanExecute(null));
        rig.Page.ToggleCommand.Execute(locked);
        await Task.Delay(100);
        Assert.Empty(rig.Svc.Calls);

        var alpha = Rows(rig).First(x => x.Entry.Id == "run|alpha");
        Assert.True(alpha.CanToggle);
        Assert.Null(alpha.ReadOnlyTip);
    }

    [Fact]
    public async Task ADeclinedSwitchChangesNothing_AndShowsWhatWasReadAgain()
    {
        var rig = await Shown(confirm: false);
        var wu = Rows(rig).First(x => x.Entry.Id == "svc|wu");
        var told = 0;
        wu.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartupRowViewModel.IsOn)) told++; };

        rig.Page.ToggleCommand.Execute(wu);                          // the control flipped by itself on the click
        await Task.Delay(100);

        Assert.Single(rig.Confirmer.Asked);
        Assert.Empty(rig.Svc.Calls);
        Assert.True(wu.IsOn);
        Assert.Equal(1, told);                                       // the switch is told to show the read state again
    }

    [Fact]
    public async Task SelectingARowOpensItInTheDrawer_ClosingTheDrawerUnselectsIt_SoAClickOpensItAgain()
    {
        var rig = await Shown();
        Assert.Null(rig.Page.Drawer);

        Select(rig, "run|alpha");
        var drawer = Assert.IsType<StartupDrawer>(rig.Page.Drawer);
        Assert.Same(rig.Page, drawer.Page);

        Select(rig, "run|beta");                                     // another row: the same drawer shows it
        Assert.Same(drawer, rig.Page.Drawer);

        rig.Page.Drawer = null;                                      // the window's Esc
        Assert.Null(rig.Page.Selected);
        Assert.False(rig.Page.HasSelection);

        Select(rig, "run|beta");
        Assert.NotNull(rig.Page.Drawer);

        await Do(rig, rig.Page.RemoveCommand);                       // the entry is gone after the read: so is the drawer
        Assert.Null(rig.Page.Selected);
        Assert.Null(rig.Page.Drawer);
    }

    [Fact]
    public async Task TheLineUnderTheListSaysHowManyEntriesShowAndWhatWasRead()
    {
        var rig = NewRig();
        Assert.Equal("", rig.Page.Foot);
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Assert.Equal(rig.Page.CountText + " \u00B7 " + rig.Page.Coverage, rig.Page.Foot);
        var told = 0;
        rig.Page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartupPageViewModel.Foot)) told++; };
        rig.Page.SearchText = "alpha";
        Assert.StartsWith(Txt.EntriesCount(1, 9), rig.Page.Foot);
        Assert.NotEqual(0, told);
    }

    [Fact]
    public async Task DisablingTheServiceOfAHighRiskEntryAsksFirstAndDoesNothingIfDeclined()
    {
        var rig = await Shown(confirm: false);
        Select(rig, "svc|wu"); // wuauserv: Windows Update off is a High-risk catalog entry

        rig.Page.DisableCommand.Execute(null);
        await Task.Delay(100);

        var asked = Assert.Single(rig.Confirmer.Asked);
        Assert.Equal(Txt.RiskTitle("Windows Update"), asked.Title);
        Assert.Equal(Txt.RiskApply, asked.Button);
        Assert.Empty(rig.Svc.Calls);          // nothing changed and no read followed
        Assert.True(rig["svc|wu"].Enabled);
        Assert.Null(rig.Page.Message);
    }

    [Fact]
    public async Task ConfirmingTheHighRiskServiceAppliesIt()
    {
        var rig = await Shown(confirm: true);
        Select(rig, "svc|wu");

        await Do(rig, rig.Page.DisableCommand);

        Assert.Single(rig.Confirmer.Asked);
        Assert.False(rig["svc|wu"].Enabled);
        Assert.Contains("disable svc|wu", rig.Svc.Calls);
    }

    [Fact]
    public async Task EnablingTheHighRiskServiceAndDisablingAnOrdinaryOneAskNothing()
    {
        var rig = await Shown(confirm: false);
        rig["svc|wu"].Enabled = false;
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        Select(rig, "svc|wu");
        await Do(rig, rig.Page.EnableCommand);
        Select(rig, "svc|spool");
        await Do(rig, rig.Page.DisableCommand);

        Assert.Empty(rig.Confirmer.Asked);
        Assert.True(rig["svc|wu"].Enabled);
        Assert.False(rig["svc|spool"].Enabled);
    }

    // ---------- delayed start ----------

    [Fact]
    public async Task SelectingAnEntryMarksItsDelayOrAtSignInOrNothing()
    {
        var rig = NewRig();
        rig.Svc.Specs.Add(new Spec { Id = "run|d60", Name = "Delayed One", Provider = RunKeys, Delayable = true, DelaySeconds = 60 });
        rig.Svc.Specs.Add(new Spec { Id = "run|don", Name = "Delayable On", Provider = RunKeys, Delayable = true });
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        string? Marked() => rig.Page.DelayChoices.SingleOrDefault(c => c.IsSelected)?.Key;

        Select(rig, "run|d60");
        await WaitUntil(() => Marked() == "60");
        Assert.True(rig.Page.CanDelaySelected);
        Assert.True(rig.Page.SelectDelayCommand.CanExecute("30"));

        Select(rig, "run|don"); // no delay task, entry on: starts at sign-in
        await WaitUntil(() => Marked() == "0");

        Select(rig, "run|beta"); // delayable but disabled and no task: nothing marked
        await WaitUntil(() => Marked() is null);
        Assert.True(rig.Page.CanDelaySelected);

        Select(rig, "run|alpha"); // cannot be delayed
        await WaitUntil(() => Marked() is null);
        Assert.False(rig.Page.CanDelaySelected);
        Assert.False(rig.Page.SelectDelayCommand.CanExecute("30"));
    }

    [Fact]
    public async Task ADelayReadThatFinishesAfterTheSelectionMovedOnMarksNothingForTheOldEntry()
    {
        var rig = NewRig();
        rig.Svc.Specs.Add(new Spec { Id = "run|d60", Name = "Delayed One", Provider = RunKeys, Delayable = true, DelaySeconds = 60 });
        await rig.Page.RefreshAsync();
        await Quiet(rig);
        var gate = new ManualResetEventSlim();
        rig.Svc.DelayReadGate = gate;

        Select(rig, "run|d60");
        await WaitUntil(() => rig.Svc.Calls.Contains("delay? run|d60"));
        rig.Page.Selected = null; // the user moved on while the task was being read
        gate.Set();
        await Task.Delay(100);

        Assert.DoesNotContain(rig.Page.DelayChoices, c => c.IsSelected);
    }

    [Fact]
    public async Task ChoosingADelayCreatesItsTaskReportsItAndReadsAgain()
    {
        var rig = await Shown();
        Select(rig, "run|beta");

        await Do(rig, rig.Page.SelectDelayCommand, "60");

        Assert.Contains("delay run|beta 60", rig.Svc.Calls);
        Assert.Equal("\"beta tool\" starts 1 min after sign-in (task \"task of beta tool\").", rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.Equal(60, rig["run|beta"].DelaySeconds);
        await WaitUntil(() => rig.Page.DelayChoices.Single(c => c.IsSelected).Key == "60"); // the re-read selection shows it
    }

    [Fact]
    public async Task ChoosingAtSignInRemovesTheDelayTaskAndTurnsTheEntryOn()
    {
        var rig = await Shown();
        rig["run|beta"].DelaySeconds = 30;
        Select(rig, "run|beta");

        await Do(rig, rig.Page.SelectDelayCommand, "0");

        Assert.Contains("undelay run|beta enable=True", rig.Svc.Calls);
        Assert.Equal("\"beta tool\" starts at sign-in again.", rig.Page.Message);
        Assert.Null(rig["run|beta"].DelaySeconds);
        Assert.True(rig["run|beta"].Enabled);
    }

    [Fact]
    public async Task ADelayThatFailsIsAnErrorAndACancelledPromptIsNot()
    {
        var rig = await Shown();
        Select(rig, "run|beta");

        rig.Svc.DelayError = new InvalidOperationException("schtasks failed");
        await Do(rig, rig.Page.SelectDelayCommand, "30");
        Assert.Equal("schtasks failed", rig.Page.Message);
        Assert.True(rig.Page.IsError);
        Assert.Null(rig["run|beta"].DelaySeconds);

        rig.Svc.DelayError = new ElevationCancelledException();
        await Do(rig, rig.Page.SelectDelayCommand, "30");
        Assert.Equal(new ElevationCancelledException().Message, rig.Page.Message);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task ADelayOnAnEntryThatCannotBeDelayedDoesNothing()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");
        rig.Svc.ForgetCalls();

        rig.Page.SelectDelayCommand.Execute("30");
        await Task.Delay(100);

        Assert.All(rig.Svc.Calls, c => Assert.StartsWith("delay?", c));
    }

    // ---------- remove ----------

    [Fact]
    public async Task RemovingAnEntryTakesTheBackupReportsItClearsTheSelectionAndReadsAgain()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");
        Assert.True(rig.Page.RemoveCommand.CanExecute(null));

        await Do(rig, rig.Page.RemoveCommand);

        Assert.Equal(new[] { "remove run|alpha", "scan advanced=False drivers=False" }, rig.Svc.Calls);
        Assert.Equal(@"""Alpha App"" removed. Backup: C:\backup\Alpha App", rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.Null(rig.Page.Selected);
        Assert.DoesNotContain("Alpha App", Names(rig));
    }

    [Fact]
    public async Task RemovingARowGivenAsTheCommandParameterRemovesThatRowNotTheSelection()
    {
        var rig = await Shown();
        Select(rig, "run|alpha");
        var other = Rows(rig).First(x => x.Entry.Id == "run|edith");

        await Do(rig, rig.Page.RemoveCommand, other);

        Assert.Contains("remove run|edith", rig.Svc.Calls);
        Assert.DoesNotContain("remove run|alpha", rig.Svc.Calls);
        Assert.Equal("Alpha App", rig.Page.Selected?.Name); // the selection was another row: it stays
    }

    [Fact]
    public async Task RemovingADelayedEntryRemovesItsDelayTaskFirstWithoutTurningItOn()
    {
        var rig = await Shown();
        rig["run|beta"].DelaySeconds = 30;
        Select(rig, "run|beta");

        await Do(rig, rig.Page.RemoveCommand);

        var calls = rig.Svc.Calls;
        var undelay = calls.IndexOf("undelay run|beta enable=False");
        var remove = calls.IndexOf("remove run|beta");
        Assert.True(undelay >= 0 && remove > undelay, string.Join(" | ", calls));
    }

    [Fact]
    public async Task AFailedRemovalIsAnErrorAndTheEntryStaysInTheFreshRead()
    {
        var rig = await Shown();
        rig.Svc.RemoveError = new IOException("backup folder is full");
        Select(rig, "run|alpha");

        await Do(rig, rig.Page.RemoveCommand);

        Assert.Equal("backup folder is full", rig.Page.Message);
        Assert.True(rig.Page.IsError);
        Assert.Contains("Alpha App", Names(rig));
    }

    [Fact]
    public async Task EntriesThatCannotBeRemovedAreNeverSentToTheRemoval()
    {
        var rig = await Shown();
        Select(rig, "svc|core"); // critical
        Assert.False(rig.Page.RemoveCommand.CanExecute(null));

        rig.Page.RemoveCommand.Execute(null); // even if the command is run anyway
        rig.Page.RemoveCommand.Execute(Rows(rig).First(x => x.Entry.Id == "svc|core"));
        await Task.Delay(100);

        Assert.DoesNotContain(rig.Svc.Calls, c => c.StartsWith("remove", StringComparison.Ordinal));
        Assert.Null(rig.Page.Message);
    }

    // ---------- the real wiring ----------

    [Fact]
    public void TheDefaultConstructorUsesTheRealServiceAndStillReadsNothing()
    {
        var page = new StartupPageViewModel();

        Assert.Equal("startup", page.Key);
        Assert.Empty(page.View.Cast<object>());
        Assert.False(page.IsLoading);
    }
}
