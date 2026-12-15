using KosToolbox.Core.Setup;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// What's new opens by itself once per newer content: an update (never seen, or an older content) shows it and marks it seen before it shows; a fresh
/// install (the first-boot assistant's start) only marks it; Next goes through the areas and stops on the last.
/// </summary>
public sealed class WhatsNewViewModelTests
{
    [Fact]
    public void AnUpdateShowsItOnce_AndMarksItSeenBeforeShowing()
    {
        var s = new AppSettings(); // updated from KOS 4.0.0 or an earlier Toolbox: nothing seen
        Assert.True(WhatsNewViewModel.Due(s, freshInstall: false));
        Assert.Equal(WhatsNew.Release, s.WhatsNewSeen);
        Assert.False(WhatsNewViewModel.Due(s, freshInstall: false)); // the next start: already seen
    }

    [Fact]
    public void AFreshInstallMarksItWithoutShowing_AndTheMainWindowAfterTheAssistantDoesntShowItEither()
    {
        var s = new AppSettings();
        Assert.False(WhatsNewViewModel.Due(s, freshInstall: true));
        Assert.Equal(WhatsNew.Release, s.WhatsNewSeen);
        Assert.False(WhatsNewViewModel.Due(s, freshInstall: false)); // "Open KOS Toolbox" at the end of the assistant
    }

    [Theory]
    [InlineData("2026.11.23", true)]  // an older content: the new one shows once
    [InlineData("not a version", true)]
    [InlineData(WhatsNew.Release, false)]
    [InlineData("2999.1.1", false)]   // a newer content (a downgrade): nothing older is shown again
    public void ItShowsOnlyWhenTheContentIsNewerThanTheOneSeen(string seen, bool shows)
    {
        var s = new AppSettings { WhatsNewSeen = seen };
        Assert.Equal(shows, WhatsNewViewModel.Due(s, freshInstall: false));
        Assert.Equal(shows ? WhatsNew.Release : seen, s.WhatsNewSeen); // an equal or newer mark is left as it was
    }

    [Fact]
    public void NextGoesThroughEveryAreaAndStopsOnTheLast_PreviousGoesBack()
    {
        var vm = new WhatsNewViewModel();
        Assert.True(vm.Areas.Count >= 2);
        Assert.Equal(0, vm.Index);
        Assert.False(vm.PreviousCommand.CanExecute(null));
        for (var i = 1; i < vm.Areas.Count; i++)
        {
            Assert.False(vm.IsLast);
            Assert.True(vm.Next());
            Assert.Equal(i, vm.Index);
        }
        Assert.True(vm.IsLast);
        Assert.Equal(Core.Text.Txt.WhatsNewDone, vm.NextText);
        Assert.False(vm.Next()); // the window closes instead
        Assert.Equal(vm.Areas.Count - 1, vm.Index);
        vm.Move(-1);
        Assert.Equal(vm.Areas.Count - 2, vm.Index);
        Assert.Equal(Core.Text.Txt.WhatsNewNext, vm.NextText);
        vm.Move(-99);
        Assert.Equal(0, vm.Index); // clamped
        Assert.Equal(Core.Text.Txt.WhatsNewPosition(1, vm.Areas.Count), vm.Position);
    }
}
