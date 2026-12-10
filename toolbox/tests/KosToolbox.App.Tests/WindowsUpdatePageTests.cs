using System.Diagnostics;
using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Updates;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Windows Update page against a fake service: nothing talks to the Windows Update Agent, the services or the policies. The log
/// folder points at a temp folder.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (AppPaths, the toasts' observer): one class at a time
public sealed class WindowsUpdatePageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-wu-" + Guid.NewGuid().ToString("N"));
    readonly string _oldRoot = AppPaths.TheKosRoot;
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public WindowsUpdatePageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS"); // the log lives under it
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        AppPaths.TheKosRoot = _oldRoot;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    // ---------- fakes ----------

    sealed class FakeUpdates : IWindowsUpdateService
    {
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_calls) return _calls.ToList(); } }
        public IReadOnlyList<WuUpdate> Offered { get; set; } = Array.Empty<WuUpdate>();
        public Exception? SearchError { get; set; }
        public Exception? InstallError { get; set; }
        public Exception? HideError { get; set; }
        /// <summary>When set, the search waits for the test to finish it.</summary>
        public TaskCompletionSource? SearchGate { get; set; }
        /// <summary>When set, an install reports its progress and then waits for the test to finish it.</summary>
        public TaskCompletionSource? InstallGate { get; set; }
        /// <summary>Called when the follow-up search after a change should fail (set after the change succeeded).</summary>
        public Func<Exception?>? SearchErrorAfterChange { get; set; }
        public Func<IReadOnlyCollection<string>, WuInstallResult> InstallResult { get; set; } =
            ids => new WuInstallResult(ids.Select(i => ($"Update {i}", (string?)null)).ToList(), false);
        void Record(string call) { lock (_calls) _calls.Add(call); }
        public void ForgetCalls() { lock (_calls) _calls.Clear(); }

        public async Task<IReadOnlyList<WuUpdate>> SearchAsync(CancellationToken ct = default)
        {
            Record("Search");
            if (SearchGate is { } gate) await gate.Task;
            if (SearchError is not null) throw SearchError;
            return Offered;
        }

        public async Task<WuInstallResult> InstallAsync(IReadOnlyCollection<string> ids, IProgress<string> progress, CancellationToken ct = default)
        {
            Record("Install " + string.Join(",", ids));
            if (InstallGate is { } gate)
            {
                progress.Report("Downloading update " + ids.First());
                await gate.Task;
            }
            if (InstallError is not null) throw InstallError;
            if (SearchErrorAfterChange is not null) SearchError = SearchErrorAfterChange(); // the next search (the one after this install) fails
            return InstallResult(ids);
        }

        public Task<int> SetHiddenAsync(IReadOnlyCollection<string> ids, bool hidden, CancellationToken ct = default)
        {
            Record($"{(hidden ? "Hide" : "Show")} " + string.Join(",", ids));
            if (HideError is not null) throw HideError;
            if (SearchErrorAfterChange is not null) SearchError = SearchErrorAfterChange();
            return Task.FromResult(ids.Count);
        }
    }

    static WuUpdate Update(string id, bool hidden = false, bool mandatory = false) =>
        new(id, "Update " + id, "KB" + id, 1_000_000, "Security Updates", hidden, false, mandatory);

    static WindowsUpdatePageViewModel Page(FakeUpdates service, bool admin = true) => new(service, () => admin);

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    /// <summary>Executes a command and waits until the page is idle again (an install ends with a new search).</summary>
    static async Task Run(WindowsUpdatePageViewModel page, System.Windows.Input.ICommand command)
    {
        command.Execute(null);
        await WaitUntil(() => !page.IsBusy);
        await Task.Delay(20); // a command that searches again starts it in the same breath: settle
        await WaitUntil(() => !page.IsBusy);
    }

    static async Task<WindowsUpdatePageViewModel> Searched(FakeUpdates service, params WuUpdate[] offered)
    {
        service.Offered = offered;
        var page = Page(service);
        await Run(page, page.SearchCommand);
        service.ForgetCalls(); // the search that listed the updates is the set-up, not what the test is about
        return page;
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- nothing happens on its own ----------

    [Fact]
    public async Task ConstructingAndRefreshingTheSamePageSearchesNothing()
    {
        var service = new FakeUpdates();
        var page = Page(service);

        await page.RefreshAsync(); // the page is shown: Windows Update must not be woken up and the PC must not go online

        Assert.Empty(service.Calls);
        Assert.Empty(page.Rows);
        Assert.False(page.HasRows);
        Assert.False(page.IsBusy);
        Assert.Null(page.Status);
        Assert.False(page.SuggestKosState);
        Assert.Empty(Toasted());
    }

    [Fact]
    public void NothingCanBeInstalledHiddenOrShownBeforeAnythingIsChecked()
    {
        var page = Page(new FakeUpdates());

        Assert.True(page.SearchCommand.CanExecute(null));
        Assert.False(page.InstallCommand.CanExecute(null));
        Assert.False(page.HideCommand.CanExecute(null));
        Assert.False(page.ShowCommand.CanExecute(null));
    }

    [Fact]
    public void WithoutAdministratorTheSearchIsDisabledAndThePageSaysWhy()
    {
        var page = Page(new FakeUpdates(), admin: false);

        Assert.False(page.SearchCommand.CanExecute(null));
        Assert.True(page.NeedsAdmin);
        Assert.False(Page(new FakeUpdates(), admin: true).NeedsAdmin);
    }

    // ---------- search ----------

    [Fact]
    public async Task SearchListsTheOfferedUpdatesAndCountsTheHiddenOnes()
    {
        var service = new FakeUpdates { Offered = new[] { Update("1"), Update("2"), Update("3", hidden: true) } };
        var page = Page(service);

        await Run(page, page.SearchCommand);

        Assert.Equal(["Search"], service.Calls);
        Assert.Equal(["Update 1", "Update 2", "Update 3"], page.Rows.Select(r => r.Title));
        Assert.True(page.HasRows);
        Assert.Contains("2 update(s) offered, 1 hidden", page.Status);
        Assert.False(page.IsError);
        Assert.False(page.IsBusy);
        Assert.Contains("KB1", page.Rows[0].Detail);
        Assert.Contains("Hidden", page.Rows[2].Detail);
    }

    [Fact]
    public async Task SearchWithNothingOfferedSaysSo()
    {
        var page = Page(new FakeUpdates());

        await Run(page, page.SearchCommand);

        Assert.Equal("No updates are offered for this PC.", page.Status);
        Assert.False(page.HasRows);
        Assert.False(page.IsError);
    }

    [Fact]
    public async Task WhileTheSearchRunsThePageIsBusyAndEveryButtonIsOff()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"), Update("2", hidden: true));
        page.Rows[0].IsChecked = page.Rows[1].IsChecked = true; // with these checked, every button is on while the page is idle
        Assert.True(page.InstallCommand.CanExecute(null));
        Assert.True(page.HideCommand.CanExecute(null));
        Assert.True(page.ShowCommand.CanExecute(null));
        service.SearchGate = new TaskCompletionSource();

        page.SearchCommand.Execute(null);

        Assert.True(page.IsBusy);
        Assert.False(page.SearchCommand.CanExecute(null));
        Assert.False(page.InstallCommand.CanExecute(null));
        Assert.False(page.HideCommand.CanExecute(null));
        Assert.False(page.ShowCommand.CanExecute(null));
        Assert.Contains("Searching", page.Status);
        service.SearchGate.SetResult();
        await WaitUntil(() => !page.IsBusy);
        Assert.True(page.SearchCommand.CanExecute(null));
        Assert.Equal(2, page.Rows.Count);
    }

    [Fact]
    public async Task AFailedSearchShowsTheErrorKeepsTheOldListAndCanBeRetried()
    {
        var service = new FakeUpdates { Offered = new[] { Update("1") } };
        var page = Page(service);
        await Run(page, page.SearchCommand);
        service.SearchError = new InvalidOperationException("Windows Update is blocked by policy.");

        await Run(page, page.SearchCommand);

        Assert.True(page.IsError);
        Assert.Equal("Windows Update is blocked by policy.", page.Status);
        Assert.Single(page.Rows); // what was listed stays
        Assert.False(page.IsBusy);
        Assert.True(page.SearchCommand.CanExecute(null));
    }

    // ---------- install ----------

    [Fact]
    public async Task InstallSendsOnlyTheCheckedUpdatesThatAreNotHidden_ThenSearchesAgain()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"), Update("2"), Update("3", hidden: true), Update("4"));
        page.Rows[0].IsChecked = true;
        page.Rows[2].IsChecked = true; // hidden: never installed
        page.Rows[3].IsChecked = true;
        service.Offered = new[] { Update("2") }; // what is left after the install

        await Run(page, page.InstallCommand);

        Assert.Equal(["Install 1,4", "Search"], service.Calls);
        Assert.True(page.SuggestKosState); // installing can put back what the KOS changed
        Assert.Contains("2 of 2 installed.", page.Status);
        Assert.Contains("1 update(s) offered", page.Status); // the new count follows what the install did
        Assert.False(page.IsError);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Success, toast.Kind);
        Assert.Equal(["Update 2"], page.Rows.Select(r => r.Title));
    }

    // ---------- Phase 18: the state sentence and the window's bar ----------

    [Fact]
    public async Task TheStateSentenceSaysNothingWasSearched_ThenTheFirstSentenceOfWhatTheSearchSaid_TheRestUnderIt()
    {
        var service = new FakeUpdates { Offered = new[] { Update("1") } };
        var page = Page(service);
        Assert.Equal(Txt.WuNotSearched, page.Headline);
        Assert.Null(page.More);
        int told = 0, toldMore = 0;
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowsUpdatePageViewModel.Headline)) told++;
            if (e.PropertyName == nameof(WindowsUpdatePageViewModel.More)) toldMore++;
        };

        await Run(page, page.SearchCommand);

        var said = Txt.WuOffered(1, 0);                              // two sentences: how many, and what to do
        var cut = said.IndexOf(". ", StringComparison.Ordinal);
        Assert.True(cut > 0);
        Assert.Equal(said[..(cut + 1)], page.Headline);
        Assert.Equal(said[(cut + 2)..], page.More);
        Assert.NotEqual(0, told);
        Assert.NotEqual(0, toldMore);

        service.SearchError = new InvalidOperationException("One sentence only");   // nothing to put under it
        await Run(page, page.SearchCommand);
        Assert.Equal("One sentence only", page.Headline);
        Assert.Null(page.More);
        Assert.Equal("Security Updates", page.Rows[0].Kind);
        Assert.Equal(Txt.Size(1_000_000), page.Rows[0].SizeText);
        Assert.False(page.Rows[0].IsHidden);
    }

    [Fact]
    public async Task TheWindowsBarCountsTheCheckedUpdatesThatCanBeInstalled_WithTheirSize_InstallsThem_AndDiscardUnchecksAll()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"), Update("2"), Update("3", hidden: true));
        var bar = page.PendingBar!;
        Assert.Equal(Txt.WuInstallSelected, bar.ApplyText);
        Assert.False(bar.IsVisible);

        page.Rows[2].IsChecked = true;                             // hidden: never installed, so nothing waits (Show selected again is its button)
        Assert.False(bar.IsVisible);
        Assert.True(page.ShowCommand.CanExecute(null));
        page.Rows[0].IsChecked = true;
        page.Rows[1].IsChecked = true;
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.WuToInstall(2, 2_000_000), bar.Text);

        bar.DiscardCommand.Execute(null);                          // unchecks every one, the hidden one too
        Assert.False(bar.IsVisible);
        Assert.DoesNotContain(page.Rows, r => r.IsChecked);

        page.Rows[1].IsChecked = true;
        Assert.Equal(Txt.WuToInstall(1, 1_000_000), bar.Text);
        service.Offered = new[] { Update("1") };                   // what is left after the install
        await Run(page, bar.ApplyCommand);
        Assert.Equal(["Install 2", "Search"], service.Calls);
        Assert.False(bar.IsVisible);                               // the new list has nothing checked
    }

    [Fact]
    public async Task WhileAnInstallRunsTheBarStartsNoSecondOneAndUnchecksNothing()
    {
        var service = new FakeUpdates { InstallGate = new TaskCompletionSource() };
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;
        var bar = page.PendingBar!;
        bar.ApplyCommand.Execute(null);
        await WaitUntil(() => service.Calls.Any(c => c.StartsWith("Install")));

        bar.ApplyCommand.Execute(null);
        bar.DiscardCommand.Execute(null);
        Assert.True(page.Rows[0].IsChecked);

        service.InstallGate.SetResult();
        await WaitUntil(() => !page.IsBusy);
        await Task.Delay(20);
        await WaitUntil(() => !page.IsBusy);
        Assert.Single(service.Calls, c => c.StartsWith("Install"));
    }

    [Fact]
    public async Task InstallIsOnlyAvailableForACheckedUpdateThatIsNotHidden()
    {
        var page = await Searched(new FakeUpdates(), Update("1"), Update("2", hidden: true));

        page.Rows[1].IsChecked = true;
        Assert.False(page.InstallCommand.CanExecute(null));

        page.Rows[0].IsChecked = true;
        Assert.True(page.InstallCommand.CanExecute(null));
    }

    [Fact]
    public async Task APartialInstallIsAWarningThatNamesWhatFailed_AndAskForARestartWhenNeeded()
    {
        var service = new FakeUpdates
        {
            InstallResult = _ => new WuInstallResult(new (string, string?)[] { ("Good one", null), ("Bad one", "0x80240022") }, RebootRequired: true),
        };
        var page = await Searched(service, Update("1"), Update("2"));
        page.Rows[0].IsChecked = page.Rows[1].IsChecked = true;

        await Run(page, page.InstallCommand);

        Assert.True(page.IsError);
        Assert.Contains("1 of 2 installed.", page.Status);
        Assert.Contains("Bad one: 0x80240022", page.Status);
        Assert.Contains("Restart Windows to finish.", page.Status);
        Assert.True(page.SuggestKosState);
        Assert.Equal(ToastKind.Warning, Assert.Single(Toasted()).Kind);
    }

    [Fact]
    public async Task NothingInstalledDoesNotPointToTheKosStateCheck()
    {
        var service = new FakeUpdates { InstallResult = _ => new WuInstallResult(new (string, string?)[] { ("Bad one", "failed") }, false) };
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;

        await Run(page, page.InstallCommand);

        Assert.False(page.SuggestKosState);
    }

    [Fact]
    public async Task AnInstallThatThrowsShowsTheErrorAndDoesNotSearchAgain()
    {
        var service = new FakeUpdates { InstallError = new IOException("The update service stopped.") };
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;

        await Run(page, page.InstallCommand);

        Assert.Equal(["Install 1"], service.Calls);
        Assert.True(page.IsError);
        Assert.Equal("The update service stopped.", page.Status);
        Assert.False(page.IsBusy);
        Assert.Empty(Toasted());
        Assert.False(page.SuggestKosState);
    }

    // ---------- hide and show ----------

    [Fact]
    public async Task HideSendsTheCheckedUpdatesNotAlreadyHidden_AndNeverAMandatoryOneAlone()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"), Update("2", mandatory: true), Update("3", hidden: true));

        page.Rows[1].IsChecked = true; // only a mandatory update is checked
        Assert.False(page.HideCommand.CanExecute(null));

        page.Rows[1].IsChecked = false;
        page.Rows[0].IsChecked = true;
        page.Rows[2].IsChecked = true; // already hidden: not sent again
        Assert.True(page.HideCommand.CanExecute(null));
        service.Offered = new[] { Update("2", mandatory: true), Update("3", hidden: true) };

        await Run(page, page.HideCommand);

        Assert.Equal(["Hide 1", "Search"], service.Calls);
        Assert.Contains("1 update(s) hidden", page.Status);
        Assert.False(page.IsError);
    }

    [Fact]
    public async Task ShowSendsOnlyTheCheckedHiddenUpdates()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"), Update("2", hidden: true), Update("3", hidden: true));
        page.Rows[0].IsChecked = true;
        Assert.False(page.ShowCommand.CanExecute(null)); // no hidden update checked yet
        page.Rows[2].IsChecked = true;
        Assert.True(page.ShowCommand.CanExecute(null));
        service.Offered = new[] { Update("1"), Update("2", hidden: true), Update("3") };

        await Run(page, page.ShowCommand);

        Assert.Equal(["Show 3", "Search"], service.Calls);
        Assert.Contains("1 update(s) offered again.", page.Status);
    }

    [Fact]
    public async Task AFailedHideShowsTheErrorAndDoesNotSearchAgain()
    {
        var service = new FakeUpdates { HideError = new UnauthorizedAccessException("Access is denied.") };
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;

        await Run(page, page.HideCommand);

        Assert.Equal(["Hide 1"], service.Calls);
        Assert.True(page.IsError);
        Assert.Equal("Access is denied.", page.Status);
        Assert.False(page.IsBusy);
    }

    // ---------- a search that fails after a change that worked ----------

    [Fact]
    public async Task IfTheSearchAfterAnInstallFailsTheErrorIsNotCoveredByTheSuccessText()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;
        service.SearchErrorAfterChange = () => new IOException("Windows Update went away.");

        await Run(page, page.InstallCommand);

        Assert.Equal(["Install 1", "Search"], service.Calls);
        Assert.True(page.IsError);
        Assert.Equal("Windows Update went away.", page.Status);
        Assert.True(page.SuggestKosState); // the install itself did happen
    }

    [Fact]
    public async Task IfTheSearchAfterAHideFailsTheErrorIsNotCoveredByTheSuccessText()
    {
        var service = new FakeUpdates();
        var page = await Searched(service, Update("1"));
        page.Rows[0].IsChecked = true;
        service.SearchErrorAfterChange = () => new IOException("Windows Update went away.");

        await Run(page, page.HideCommand);

        Assert.Equal(["Hide 1", "Search"], service.Calls);
        Assert.True(page.IsError);
        Assert.Equal("Windows Update went away.", page.Status);
    }

    [Fact]
    public async Task WhileAnInstallRunsItsProgressIsShown_AndNothingElseCanStart()
    {
        var service = new FakeUpdates { InstallGate = new TaskCompletionSource() };
        var page = await Searched(service, Update("1"), Update("2"));
        page.Rows[0].IsChecked = page.Rows[1].IsChecked = true;

        page.InstallCommand.Execute(null);
        await WaitUntil(() => page.Status?.StartsWith("Downloading update 1") == true); // the service's progress reaches the page

        Assert.True(page.IsBusy);
        Assert.False(page.InstallCommand.CanExecute(null));
        Assert.False(page.HideCommand.CanExecute(null));
        Assert.False(page.SearchCommand.CanExecute(null));
        service.InstallGate.SetResult();
        await WaitUntil(() => !page.IsBusy);
        await Task.Delay(20);
        await WaitUntil(() => !page.IsBusy);
        Assert.Contains("2 of 2 installed.", page.Status);
    }
}
