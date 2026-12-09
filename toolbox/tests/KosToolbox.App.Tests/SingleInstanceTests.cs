using KosToolbox.Core.Execution;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Where the single-instance names of the KOS apps live (Phase 17c): an elevated copy's in a private namespace that only an elevated
/// administrator's process can make, so a process without administrator rights can't make them first; an unelevated copy's in Local\.
/// </summary>
public sealed class SingleInstanceTests
{
    [Fact]
    public void OnlyAnElevatedAdministratorsProcessGetsThePrivateNamespace()
    {
        var prefix = Views.SingleInstance.AdminPrefix();
        if (!Elevation.IsAdmin)
        {
            // This process has no administrator rights (a standard user, or an administrator's filtered token): it can neither make the
            // namespace nor open one an elevated copy made, so it can't make the elevated copy's names first.
            Assert.Null(prefix);
            return;
        }
        Assert.Equal(@"TheKOS.SingleInstance\", prefix);
        Assert.Same(prefix, Views.SingleInstance.AdminPrefix()); // made once, kept open for the process

        var app = "KosTest" + Guid.NewGuid().ToString("N");
        using var running = new Mutex(false, $"{prefix}{app}.Ui", out var made);
        Assert.True(made);
        using (var again = new Mutex(false, $"{prefix}{app}.Ui", out var madeAgain)) Assert.False(madeAgain); // the same name, the same object
        Assert.False(Mutex.TryOpenExisting($@"Local\{app}.Ui", out _));                                    // not the session's plain name

        // A second elevated start reaches the first one's events there.
        using var show = new EventWaitHandle(false, EventResetMode.ManualReset, $"{prefix}{app}.ShowUi");
        using var tab = new EventWaitHandle(false, EventResetMode.ManualReset, $"{prefix}{app}.ShowEqualizer");
        Views.SingleInstance.Ask(app, equalizer: true, prefix);
        Assert.True(tab.WaitOne(0));
        Assert.True(show.WaitOne(0));
        Assert.Throws<WaitHandleCannotBeOpenedException>(() => Views.SingleInstance.Ask(app, equalizer: false)); // nothing under the plain names
    }

    [Fact]
    public void AStartThatFindsNoEventItMayUseFocusesTheRunningWindowFromHere()
    {
        // A start without administrator rights while an elevated copy runs: that copy's events aren't under the plain names (they're in its
        // private namespace; with UAC on its plain mutex still opened, in the VM), so asking through them finds nothing and the start would end unseen.
        var app = "KosTest" + Guid.NewGuid().ToString("N");
        var focused = 0;
        Views.SingleInstance.Reach(app, equalizer: true, @"Local\", () => focused++);
        Assert.Equal(1, focused);

        // A copy that listens on the plain names (an unelevated one) is asked through its events, not focused from here.
        using var show = new EventWaitHandle(false, EventResetMode.ManualReset, $@"Local\{app}.ShowUi");
        Views.SingleInstance.Reach(app, equalizer: false, @"Local\", () => focused++);
        Assert.Equal(1, focused);
        Assert.True(show.WaitOne(0));
    }
}
