using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using KosToolbox.Core.Setup;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// What's new opens by itself once per newer content: an update (never seen, or an older content) shows it and marks it seen before it shows; a fresh
/// install (the first-boot assistant's start) only marks it; Next goes through the areas and stops on the last.
/// </summary>
[Collection(WindowHelperTests.ShownWindows)]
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
    public void AtStart_TheAssistantsStartOnlyMarks_AStartWithArgumentsWaits_APlainStartShows()
    {
        var s = new AppSettings();
        Assert.False(WhatsNewViewModel.AtStart(["--page", "gpu"], s, firstBoot: false)); // KOS Start's button: not now
        Assert.Null(s.WhatsNewSeen);                                                       // and not marked: the next plain start shows it
        Assert.False(WhatsNewViewModel.AtStart(["--equalizer"], s, firstBoot: false));
        Assert.Null(s.WhatsNewSeen);
        Assert.True(WhatsNewViewModel.AtStart([], s, firstBoot: false));
        Assert.Equal(WhatsNew.Release, s.WhatsNewSeen);
        Assert.False(WhatsNewViewModel.AtStart([], s, firstBoot: false)); // once

        var fresh = new AppSettings();
        Assert.False(WhatsNewViewModel.AtStart(["--first-boot"], fresh, firstBoot: true));
        Assert.Equal(WhatsNew.Release, fresh.WhatsNewSeen);
        Assert.False(WhatsNewViewModel.AtStart([], fresh, firstBoot: false)); // "Open KOS Toolbox" after the assistant
    }

    [Fact]
    public void TheAppAsksAtStartOnBothPaths_SavesBeforeShowing_AndTheWindowAndAboutAreWired()
    {
        var app = AppsBaselineTests.Read("toolbox/src/KosToolbox/App.xaml.cs");
        Assert.Contains("WhatsNewViewModel.AtStart(e.Args, AppSettings.Current, firstBoot: true);", app);
        Assert.Matches(@"if \(WhatsNewViewModel\.AtStart\(args \?\? \[\], AppSettings\.Current, firstBoot: false\)\)\s*\{\s*AppSettings\.Current\.Save\(\);\s*window\.ContentRendered \+=", app);
        // the --first-boot branch saves the mark before the assistant opens
        Assert.Matches(@"firstBoot: true\);[^\r\n]*\r?\n\s*AppSettings\.Current\.Save\(\);\r?\n\s*_ = ShowFirstBootAsync", app);
        var window = AppsBaselineTests.Read("toolbox/src/KosToolbox/Views/WhatsNewWindow.xaml.cs");
        Assert.Contains("case Key.Escape: Close(); e.Handled = true; break;", window);
        Assert.Contains("case Key.Left: Vm.Move(-1); e.Handled = true; break;", window);
        Assert.Contains("case Key.Right: Vm.Move(1); e.Handled = true; break;", window);
        Assert.Contains("if (!Vm.Next()) Close();", window);
        Assert.Contains("ShowOwned(new WhatsNewWindow { DataContext = new WhatsNewViewModel() }, owner);", window); // owned, not modal (the test below)
        var xaml = AppsBaselineTests.Read("toolbox/src/KosToolbox/Views/WhatsNewWindow.xaml");
        Assert.Contains(@"IsDefault=""True"" Click=""OnNext""", xaml); // Enter is Next (Done on the last area)
        Assert.Contains(@"Command=""{Binding PreviousCommand}""", xaml);
        var about = AppsBaselineTests.Read("toolbox/src/KosToolbox/Views/Templates.xaml");
        Assert.Contains(@"Content=""{x:Static t:Txt.WhatsNewOpen}"" Command=""{Binding OpenWhatsNewCommand}""", about);
        Assert.Contains("OpenWhatsNewCommand = new RelayCommand(() => Views.WhatsNewWindow.ShowOver(", AppsBaselineTests.Read("toolbox/src/KosToolbox/ViewModels/Pages.cs"));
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

    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Closing the main window while What's new is open (its X, or the WM_CLOSE that publish's smoke test and an installer send through
    /// CloseMainWindow) closes both, so the app ends. A modal ShowDialog kept the main window open: with it this fails (it hangs, or gives up after 5 s).
    /// </summary>
    [Fact]
    public void ClosingTheMainWindowWithWhatsNewOpen_ClosesBoth()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                static Window Offscreen() => new() { Left = -20000, Top = -20000, Width = 200, Height = 120, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                var (owner, whatsNew) = (Offscreen(), Offscreen());
                bool ownerClosed = false, whatsNewClosed = false, gaveUp = false;
                var frame = new DispatcherFrame();
                whatsNew.Closed += (_, _) => whatsNewClosed = true;
                owner.Closed += (_, _) => { ownerClosed = true; frame.Continue = false; };
                owner.Show();
                // WM_CLOSE half a second after What's new opens: from a timer, so it also arrives inside a modal dialog's own message loop
                var close = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Normal, (s, _) =>
                {
                    ((DispatcherTimer)s!).Stop();
                    PostMessage(new WindowInteropHelper(owner).Handle, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                }, owner.Dispatcher);
                var giveUp = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Normal, (s, _) =>
                {
                    ((DispatcherTimer)s!).Stop();
                    gaveUp = true;
                    if (whatsNew.IsVisible) whatsNew.Close(); // ends a ShowDialog
                    if (owner.IsVisible) owner.Close();
                    frame.Continue = false;
                }, owner.Dispatcher);
                owner.Dispatcher.BeginInvoke(() => Views.WhatsNewWindow.ShowOwned(whatsNew, owner));
                Dispatcher.PushFrame(frame);
                close.Stop(); giveUp.Stop();
                Assert.False(gaveUp, "the main window didn't close with What's new open");
                Assert.True(ownerClosed && whatsNewClosed);
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true; // a hung window loop is the failure: the test process must still end
        t.Start();
        Assert.True(t.Join(TimeSpan.FromSeconds(15)), "closing the main window with What's new open hung");
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
