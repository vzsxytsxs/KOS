using KosToolbox.Core.Update;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// KOS updates are opt-in and never applied by themselves: until it is answered Home shows a card that asks (no modal window) and nothing is requested, with
/// the switch off nothing is requested, a check only shows what it found, and an update is installed only by the click on Update, for the version that was
/// shown. The source is a fake: no network.
/// </summary>
public sealed class UpdateViewModelTests
{
    static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    static ReleaseManifest Release(string version = "2026.12.1") => new(version, new DateOnly(2099, 12, 31), ["Update checks are opt-in.", "Defender control."],
        new ReleaseFile("KOS-Setup.exe", new string('a', 64), 100), null, new Dictionary<string, ReleaseFile>());

    sealed class FakeSource(UpdateResult? result = null, Exception? checkThrows = null, Exception? installThrows = null) : IUpdateSource
    {
        public int Checks, Installs;
        public List<string> Installed { get; } = [];
        public UpdateResult? Result { get; set; } = result;
        public Task<UpdateResult> CheckAsync(CancellationToken ct)
        {
            Checks++;
            if (checkThrows is not null) throw checkThrows;
            return Task.FromResult(Result ?? new UpdateResult(UpdateStatus.UpToDate, null, "up to date"));
        }
        public Task InstallAsync(string version, CancellationToken ct)
        {
            Installs++;
            Installed.Add(version);
            if (installThrows is not null) throw installThrows;
            return Task.CompletedTask;
        }
    }

    sealed class Harness
    {
        public AppSettings Settings = new();
        public int Saved;
        public DateTime Clock = Now;
        public UpdateViewModel Make(FakeSource source) => new(source, Settings, () => Saved++, () => Clock);
    }

    static UpdateResult Available(string v = "2026.12.1") => new(UpdateStatus.Available, Release(v), $"KOS {v} is available");

    static async Task WaitIdleAsync(UpdateViewModel vm)
    {
        for (var i = 0; i < 200 && vm.IsBusy; i++) await Task.Delay(10);
        Assert.False(vm.IsBusy);
    }

    static async Task WaitUntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task UntilItIsAnsweredTheCardAsksAndNothingIsRequested()
    {
        var h = new Harness();
        var source = new FakeSource(Available());
        var vm = h.Make(source);
        await vm.StartupAsync();
        await vm.StartupAsync();
        Assert.True(vm.AskPending);
        Assert.True(vm.ShowRow);                     // Home shows the card
        Assert.Null(h.Settings.UpdateChecks);
        Assert.False(vm.Enabled);
        Assert.Equal(0, source.Checks);              // no request at all
        Assert.False(vm.HasNews);
    }

    [Fact]
    public async Task DecliningMeansNothingIsEverRequested_AndTheCardDoesNotComeBack()
    {
        var h = new Harness();
        var source = new FakeSource(Available());
        var vm = h.Make(source);
        vm.DeclineCommand.Execute(null);
        Assert.False(h.Settings.UpdateChecks);
        Assert.False(vm.AskPending);
        Assert.False(vm.ShowRow);
        Assert.True(h.Saved >= 1);                   // the answer is remembered
        await vm.StartupAsync();
        Assert.Equal(0, source.Checks);
        Assert.False(h.Make(source).AskPending);     // the next start does not ask again
    }

    [Fact]
    public async Task AcceptingTurnsItOnAndChecksOnce_ShowingWhatItFoundWithoutInstallingAnything()
    {
        var h = new Harness();
        var source = new FakeSource(Available());
        var vm = h.Make(source);
        vm.AcceptCommand.Execute(null);
        await WaitUntilAsync(() => source.Checks == 1 && !vm.IsBusy);
        Assert.True(h.Settings.UpdateChecks);
        Assert.False(vm.AskPending);
        Assert.True(vm.IsAvailable && vm.HasNews && vm.ShowRow);
        Assert.Equal("2026.12.1", vm.Version);
        Assert.Equal(2, vm.Notes.Count);
        Assert.Equal(Now, h.Settings.LastUpdateCheck);
        Assert.Equal(0, source.Installs);            // found is not installed
    }

    [Fact]
    public async Task WithTheSwitchOnTheStartChecksOnce()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = true;
        var source = new FakeSource(Available());
        var vm = h.Make(source);
        await vm.StartupAsync();
        Assert.Equal(1, source.Checks);
        Assert.True(vm.IsAvailable);
        Assert.Equal(0, source.Installs);
    }

    [Fact]
    public async Task WithTheSwitchOffNothingIsRequestedAtStart_EvenWhenAnUpdateWouldBeDue()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = false;
        var source = new FakeSource(Available());
        await h.Make(source).StartupAsync();
        Assert.Equal(0, source.Checks);
    }

    [Fact]
    public async Task TheAutomaticCheckWaitsTwelveHours_ButTheUsersOwnClickDoesNot()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = true;
        h.Settings.LastUpdateCheck = Now.AddHours(-1);
        var source = new FakeSource();
        var vm = h.Make(source);
        await vm.StartupAsync();
        Assert.Equal(0, source.Checks);              // checked an hour ago
        h.Settings.LastUpdateCheck = Now.AddHours(-13);
        await vm.StartupAsync();
        Assert.Equal(1, source.Checks);
        vm.CheckCommand.Execute(null);               // the user's click: right away
        await WaitIdleAsync(vm);
        Assert.Equal(2, source.Checks);
    }

    [Fact]
    public async Task ACheckTheUserAsksForWorksWithTheSwitchOff()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = false;
        var source = new FakeSource(Available());
        var vm = h.Make(source);
        await vm.CheckAsync();
        Assert.Equal(1, source.Checks);
        Assert.True(vm.IsAvailable);
        Assert.False(h.Settings.UpdateChecks);       // it does not turn the switch on
    }

    [Fact]
    public async Task AnUpdateIsInstalledOnlyByTheClick_ForTheVersionThatWasShown()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = true;
        var source = new FakeSource(Available("2026.12.1"));
        var vm = h.Make(source);
        Assert.False(vm.InstallCommand.CanExecute(null));    // nothing found yet: the button does nothing
        await vm.StartupAsync();
        Assert.Equal(0, source.Installs);
        source.Result = Available("2026.12.9");               // a newer one is published after the user looked: the click still means the shown version
        Assert.True(vm.InstallCommand.CanExecute(null));
        vm.InstallCommand.Execute(null);
        await WaitIdleAsync(vm);
        Assert.Equal(["2026.12.1"], source.Installed);
        Assert.Contains("KOS Setup is open", vm.Status);
    }

    [Fact]
    public async Task ARefusedReleaseOrAFailedCheckOffersNothingToInstall()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = true;
        var refused = new FakeSource(new UpdateResult(UpdateStatus.Rejected, null, "refused: the signature doesn't verify"));
        var vm = h.Make(refused);
        await vm.StartupAsync();
        Assert.True(vm.HasNews && vm.IsError);               // worth telling
        Assert.False(vm.IsAvailable);
        Assert.False(vm.InstallCommand.CanExecute(null));
        vm.InstallCommand.Execute(null);
        await WaitIdleAsync(vm);
        Assert.Equal(0, refused.Installs);

        var broken = h.Make(new FakeSource(checkThrows: new InvalidOperationException("boom")));
        await broken.CheckAsync();
        Assert.True(broken.IsError);
        Assert.False(broken.HasNews);
        Assert.Contains("boom", broken.Status);
    }

    [Fact]
    public async Task AFailedInstallIsShownAndTheCheckStillStandsForARetry()
    {
        var h = new Harness();
        h.Settings.UpdateChecks = true;
        var source = new FakeSource(Available(), installThrows: new InvalidOperationException("the release changed"));
        var vm = h.Make(source);
        await vm.StartupAsync();
        vm.InstallCommand.Execute(null);
        await WaitIdleAsync(vm);
        Assert.Equal("the release changed", vm.Status);
        Assert.True(vm.IsAvailable);
        Assert.True(vm.InstallCommand.CanExecute(null));
    }
}
