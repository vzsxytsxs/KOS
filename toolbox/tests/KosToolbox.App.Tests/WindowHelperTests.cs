using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The window helpers every app shares (FocusRelease, DarkTitleBar), exercised on a real window shown off-screen on an STA thread of their own: nothing of the
/// toolbox is opened and no setting is touched. A window the shell won't activate can't take keyboard focus, so the focus cases say so instead of failing.
/// </summary>
[Collection(ShownWindows)]
public sealed class WindowHelperTests
{
    /// <summary>
    /// Classes that show activated windows, one at a time: Windows has one active window, and another class's window opening on its own thread
    /// takes the keyboard from this one's box between the Enter and the assert (CI, 2026-12-16/17, beside WhatsNew's test).
    /// </summary>
    public const string ShownWindows = "Shown windows";

    static void Sta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    static Window Offscreen(UIElement content) =>
        new() { Content = content, Left = -20000, Top = -20000, Width = 200, Height = 120, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };

    static void Pump(Window w) => w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);

    [Fact]
    public void Attach_makes_the_window_focusable_and_without_a_focus_rectangle()
    {
        Sta(() =>
        {
            var w = Offscreen(new TextBox());
            w.Focusable = false;
            FocusRelease.Attach(w);
            Assert.True(w.Focusable);
            Assert.Null(w.FocusVisualStyle);
        });
    }

    [Fact]
    public void Enter_in_a_single_line_text_box_commits_it_and_takes_focus_back_to_the_window()
    {
        Sta(() =>
        {
            var box = new TextBox();
            var w = Offscreen(box);
            FocusRelease.Attach(w);
            w.Show();
            try
            {
                w.Activate();
                box.Focus();
                Pump(w);
                if (!box.IsKeyboardFocused) return; // the shell didn't activate the off-screen window: keyboard focus can't be tested here
                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
                box.RaiseEvent(e);
                Pump(w);
                Assert.False(box.IsKeyboardFocused);
                Assert.True(w.IsKeyboardFocused);
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void Enter_in_a_text_box_that_accepts_return_keeps_focus()
    {
        Sta(() =>
        {
            var box = new TextBox { AcceptsReturn = true };
            var w = Offscreen(box);
            FocusRelease.Attach(w);
            w.Show();
            try
            {
                w.Activate();
                box.Focus();
                Pump(w);
                if (!box.IsKeyboardFocused) return;
                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
                box.RaiseEvent(e);
                Pump(w);
                Assert.True(box.IsKeyboardFocused);
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void Every_test_class_that_shows_a_window_is_in_the_shown_windows_collection()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "KosToolbox.App.Tests.csproj")))
            folder = folder.Parent ?? throw new DirectoryNotFoundException("KosToolbox.App.Tests.csproj was not found above " + AppContext.BaseDirectory);
        // a window's Show() takes no argument (a page's Show(rows) does), ShowDialog and ShowOwned open one too
        // shortcut: text search, so a window shown another way (Visibility, a helper elsewhere) escapes it; parse the calls if one ever appears
        var showing = folder.EnumerateFiles("*.cs").Where(f => File.ReadAllText(f.FullName) is var s && (s.Contains(".Show();") || s.Contains("ShowDialog(") || s.Contains("ShowOwned("))).ToList();
        Assert.Contains(showing, f => f.Name == "WhatsNewViewModelTests.cs"); // the scan sees them
        Assert.All(showing, f => Assert.Matches(@"\[Collection\((WindowHelperTests\.)?ShownWindows\)\]", File.ReadAllText(f.FullName)));
    }

    [Fact]
    public void DarkTitleBar_applies_to_a_real_window_without_throwing()
    {
        Sta(() =>
        {
            var w = Offscreen(new TextBox());
            w.Show();
            try
            {
                Assert.NotEqual(IntPtr.Zero, new WindowInteropHelper(w).Handle);
                DarkTitleBar.Apply(w); // ignored where unsupported: the call itself must not throw
            }
            finally { w.Close(); }
        });
    }
}
