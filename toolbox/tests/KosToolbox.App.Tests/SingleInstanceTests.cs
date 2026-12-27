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

    /// <summary>KOS Engine's session notice, KOS Start's and KOS Bar's buttons, with the toolbox open: the page they name used to be lost.</summary>
    [Fact]
    public void ASecondStartHandsOverWhatItWasToOpen()
    {
        var app = "KosTest" + Guid.NewGuid().ToString("N");
        using var show = new EventWaitHandle(false, EventResetMode.ManualReset, $@"Local\{app}.ShowUi");
        Views.SingleInstance.Ask(app, equalizer: false, open: ["--page", "stability"]); // an older copy, without the memory: only to the front
        Assert.True(show.WaitOne(0));

        using var request = Views.SingleInstance.OwnRequest($@"Local\{app}.Request");
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{app}.Open");
        Assert.Empty(Views.SingleInstance.Requested(request!));
        Assert.Null(Views.SingleInstance.OwnRequest($@"Local\{app}.Request")); // made by another process first: not listened to

        show.Reset();
        Views.SingleInstance.Ask(app, equalizer: false, open: ["--page", "stability"]);
        Assert.True(show.WaitOne(0));
        Assert.True(open.WaitOne(0));
        Assert.Equal(["--page", "stability"], Views.SingleInstance.Requested(request!));

        Views.SingleInstance.Ask(app, equalizer: false, open: ["--item", "bluetooth"]); // shorter or longer, only the last one is read
        Assert.True(open.WaitOne(0));
        Assert.Equal(["--item", "bluetooth"], Views.SingleInstance.Requested(request!));

        Views.SingleInstance.Ask(app, equalizer: false, open: []); // a plain second start doesn't change the page
        Views.SingleInstance.Ask(app, equalizer: false);
        Assert.False(open.WaitOne(0));

        Views.SingleInstance.Ask(app, equalizer: false, open: ["--page", new string('x', 5000)]); // too long: what was there isn't half overwritten
        Assert.False(open.WaitOne(0)); // and the page of before isn't opened again
        Assert.Equal(["--item", "bluetooth"], Views.SingleInstance.Requested(request!));
    }

    sealed class Page() : KosToolbox.ViewModels.PageViewModel("stability", "Stability", "", "")
    {
        public int Reads;
        public override Task RefreshAsync() { Reads++; return Task.CompletedTask; }
    }

    [Fact]
    public void ThePageAskedFor_AlreadyShown_IsReadAgain()
    {
        var (page, selected) = (new Page(), new List<KosToolbox.ViewModels.PageViewModel>());
        KosToolbox.ViewModels.MainViewModel.Show(page, null, selected.Add, _ => { });
        Assert.Equal((1, 0), (selected.Count, page.Reads)); // its visit reads it
        KosToolbox.ViewModels.MainViewModel.Show(page, page, selected.Add, _ => { });
        Assert.Equal((1, 1), (selected.Count, page.Reads));
    }

    [Fact]
    public void TheToolboxTakesOverWhatAnotherStartAsksFor()
    {
        var folder = AppContext.BaseDirectory;
        while (!System.IO.File.Exists(System.IO.Path.Combine(folder, "toolbox", "KosToolbox.sln"))) folder = System.IO.Path.GetDirectoryName(folder)!;
        string Read(params string[] path) => System.IO.File.ReadAllText(System.IO.Path.Combine([folder, .. path]));
        Assert.Contains("open: args)) return 0;", Read("toolbox", "src", "KosToolbox", "Program.cs"));
        Assert.Contains("asked => vm.OpenFromArguments(asked));", Read("toolbox", "src", "KosToolbox", "App.xaml.cs"));
        Assert.Contains("Click: () => Tray.Open(ToolboxPath, \"--page\", \"stability\")", Read("governor", "src", "KosGovernor.Core", "Engine", "EngineHost.cs"));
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
