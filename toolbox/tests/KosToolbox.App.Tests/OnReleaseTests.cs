using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// <see cref="OnRelease"/> with real controls on an STA thread (no window is shown): which events run the command, and how often. The
/// Peripherals template is checked as text: no Apply button left, and its fields report their release.
/// </summary>
public sealed class OnReleaseTests
{
    sealed class Counting(bool canExecute = true) : ICommand
    {
        public int Runs;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => canExecute;
        public void Execute(object? parameter) => Runs++;
    }

    [Fact]
    public void ASliderReportsMouseUpAndKeyUp_ABoxItsLostFocus_EachOnce_AListOnlyAChoiceMadeOnIt_ARunningCommandStillGetsTheRelease()
        => LayoutSystemTests.OnSta(() =>
    {
        var source = new HwndSource(0, 0, 0, 0, 0, "OnReleaseTests", IntPtr.Zero); // key events need a source; nothing is shown
        try
        {
            var slider = new Slider { Maximum = 100 };
            var moved = new Counting();
            OnRelease.SetCommand(slider, moved);
            slider.Value = 40;                                                            // the drag itself: nothing yet
            Assert.Equal(0, moved.Runs);
            slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
            Assert.Equal(1, moved.Runs);                                                  // the end of a drag, or of a click on the track
            slider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right) { RoutedEvent = Keyboard.KeyUpEvent });
            Assert.Equal(2, moved.Runs);                                                  // an arrow key let go
            slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            slider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right) { RoutedEvent = Keyboard.KeyDownEvent });
            Assert.Equal(2, moved.Runs);                                                  // pressing is not letting go

            var box = new TextBox();
            var typed = new Counting(canExecute: false);                                  // as an AsyncCommand still writing the last release
            OnRelease.SetCommand(box, typed);
            box.Text = "1600";
            Assert.Equal(0, typed.Runs);                                                  // typing writes nothing
            box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));                // Tab, a click elsewhere, or Enter (FocusRelease)
            Assert.Equal(1, typed.Runs);

            var list = new ComboBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 };
            var chosen = new Counting();
            OnRelease.SetCommand(list, chosen);
            list.SelectedIndex = 1;                                                       // set by the view model (a read): the list has no focus
            Assert.Equal(0, chosen.Runs);
            // What the handler asks, with the event it gets (a test has no keyboard focus to give: it says so).
            SelectionChangedEventArgs From(object source) => new(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, Array.Empty<object>(), new object[] { "b" }) { Source = source };
            Assert.True(OnRelease.IsChoice(list, From(list), focusWithin: true));          // the focus in it and the change its own
            Assert.False(OnRelease.IsChoice(list, From(list), focusWithin: false));
            Assert.False(OnRelease.IsChoice(list, From(list)));                            // asked as the handler does: the list has no focus here
            Assert.False(OnRelease.IsChoice(list, From(new ComboBox()), focusWithin: true)); // a list inside one of its items changed: not this list's choice
        }
        finally { source.Dispose(); }
    });

    [Fact]
    public void TheColorSquareMovesItsMarkByPointAndArrowKey_AndReportsMouseUpAndKeyUp() => LayoutSystemTests.OnSta(() =>
    {
        var source = new HwndSource(0, 0, 0, 0, 0, "OnReleaseTests", IntPtr.Zero);
        try
        {
            var square = new ColorSquare();
            square.Measure(new Size(360, 100));
            square.Arrange(new Rect(0, 0, 360, 100));
            var released = new Counting();
            OnRelease.SetCommand(square, released);
            square.MoveTo(new Point(90, 25));                                             // a click or a drag: hue by x, saturation by y (full at the top)
            Assert.Equal((90d, 0.75), (square.Hue, square.Saturation));
            Assert.Equal(new Point(90, 25), square.Point(new Rect(0, 0, 360, 100)));
            square.MoveTo(new Point(-5, 400));                                            // dragged out of the square: its edge
            Assert.Equal((0d, 0d), (square.Hue, square.Saturation));
            Assert.True(square.Nudge(Key.Right, 10));
            Assert.True(square.Nudge(Key.Up, 1));
            Assert.Equal(10d, square.Hue);
            Assert.Equal(0.01, square.Saturation, 9);
            Assert.True(square.Nudge(Key.Left, 20));                                      // not below 0
            Assert.True(square.Nudge(Key.Down, 5));
            Assert.Equal((0d, 0d), (square.Hue, square.Saturation));
            Assert.False(square.Nudge(Key.Tab, 1));                                       // another key is not the square's
            square.MoveTo(new Point(1000, -50));                                          // past the right and top edges
            Assert.Equal((360d, 1d), (square.Hue, square.Saturation));
            square.Nudge(Key.Right, 10);                                                  // not past 360 or full saturation
            square.Nudge(Key.Up, 10);
            Assert.Equal((360d, 1d), (square.Hue, square.Saturation));
            Assert.Equal(0, released.Runs);                                               // moving is not letting go
            square.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
            square.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right) { RoutedEvent = Keyboard.KeyUpEvent });
            Assert.Equal(2, released.Runs);
        }
        finally { source.Dispose(); }
    });

    [Fact]
    public void ThePeripheralsTemplateHasNoApplyButton_AndItsFieldsReportTheirRelease()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PeripheralTemplates.xaml");
        Assert.DoesNotContain("Txt.Apply}", xaml);
        foreach (var command in new[] { "ApplyDpiCommand", "ApplyBrightnessCommand", "ApplySwitchesCommand", "ApplySleepCommand", "ApplyLowCommand",
                     "DeepSleepCommand", "DebounceCommand", "ApplyRemapCommand", "ApplyCommand" })
            Assert.Contains($"w:OnRelease.Command=\"{{Binding {command}}}\"", xaml);
        // a slider and its box write the same field: both report
        Assert.Equal(2, xaml.Split("w:OnRelease.Command=\"{Binding ApplyDpiCommand}\"").Length - 1);
        Assert.Equal(2, xaml.Split("w:OnRelease.Command=\"{Binding ApplyBrightnessCommand}\"").Length - 1);
        Assert.Equal(5, xaml.Split("w:OnRelease.Command=\"{Binding ApplySwitchesCommand}\"").Length - 1);
        // the color picker, one template for every device's color: the square, the value bar, the hex box and the three numbers report its
        // release; its model list only changes what the numbers show
        Assert.Equal(6, xaml.Split("w:OnRelease.Command=\"{Binding ReleaseCommand}\"").Length - 1);
        Assert.DoesNotContain("OnRelease", xaml.Split('\n').Single(l => l.Contains("ModeIndex")));
        // every place with a device's color shows it, and none keeps a color box of its own
        foreach (var picker in new[] { "Picker", "PaintPicker", "SharkPicker", "GmPicker", "SyncPicker" })
            Assert.Contains($"<ContentControl Content=\"{{Binding {picker}}}\"", xaml);
        foreach (var box in new[] { "ColorText", "PaintText", "GmColorText", "SyncColorText" })
            Assert.DoesNotContain($"Text=\"{{Binding {box}", xaml);
        var games = AntiCheatViewModelTests.Source("Views", "GamesTemplates.xaml");
        Assert.Contains("<ContentControl Content=\"{Binding Picker}\"", games);
        Assert.DoesNotContain("Text=\"{Binding Color", games);
        // the forms that only make sense whole keep one button each, named by what it does
        Assert.Contains("Content=\"{x:Static t:Txt.PeripheralModeSet}\" Command=\"{Binding ApplyModeCommand}\"", xaml);
    }

    [Fact]
    public void ThePeripheralsPageListsTheTiles_TheHeadTheTabs_AndEveryCardShowsOnItsTabOnly()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PeripheralTemplates.xaml");
        Assert.Contains("<ListBox ItemsSource=\"{Binding Tiles}\" SelectedItem=\"{Binding SelectedDevice, Mode=TwoWay}\"", xaml);
        Assert.Contains("<Style TargetType=\"ListBox\" BasedOn=\"{StaticResource DeviceList}\">", xaml);
        Assert.Contains("Style=\"{StaticResource TabList}\" ItemsSource=\"{Binding Tabs}\" SelectedItem=\"{Binding SelectedTab, Mode=TwoWay}\"", xaml);
        foreach (var (shows, times) in new[] { ("ShowsPerformance", 1), ("ShowsLighting", 1), ("ShowsKeys", 1), ("ShowsCorsair", 1), ("ShowsShark", 1), ("ShowsPower", 1),
                     ("ShowsGamemode", 1), ("ShowsTest", 1), ("ShowsDetails", 3) })
            Assert.Equal(times, xaml.Split($"Visibility=\"{{Binding {shows}, Converter={{StaticResource BoolToVis}}}}\"").Length - 1);
        // no card of the device's page is shown by what the device has alone: that would put it on every tab
        Assert.DoesNotContain("<Border Style=\"{StaticResource Card}\" Margin=\"0,0,8,8\" Visibility=\"{Binding Has", xaml);
    }
}
