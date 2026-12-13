using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace KosToolbox.Wpf;

/// <summary>
/// Runs a command when the user lets go of a control: a slider (or a <see cref="ColorSquare"/>) on mouse up (the end of a drag or of a click on its track) and on key up,
/// a text box when it loses focus (Enter releases it: <see cref="FocusRelease"/>), a list when a choice made on it changes its selection.
/// The control's own binding has updated by then; the command writes what the control shows and decides by itself whether there is
/// anything to write (it is run whatever its CanExecute says: a release while the last one is still being written must not be lost).
/// A release is not always a change (the key up of the Tab that brought the focus, a mouse up after a drag begun elsewhere): a command
/// bound here must send nothing when the control shows what was last read from the device.
/// </summary>
public static class OnRelease
{
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.RegisterAttached("Command", typeof(ICommand), typeof(OnRelease), new PropertyMetadata(null, Changed));
    public static ICommand? GetCommand(DependencyObject d) => (ICommand?)d.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject d, ICommand? value) => d.SetValue(CommandProperty, value);

    static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is not null) return; // hooked once; the command is read when a release happens
        switch (d)
        {
            case Slider or ColorSquare:
                var drag = (UIElement)d;
                drag.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => Run(drag)), handledEventsToo: true);
                drag.KeyUp += (_, _) => Run(drag);
                break;
            case TextBox box:
                box.LostFocus += (_, _) => Run(box);
                break;
            case Selector list: // only a choice made on the list: a selection the view model set (a new read) is not a release
                list.SelectionChanged += (_, a) => { if (IsChoice(list, a)) Run(list); };
                break;
        }
    }

    /// <summary>
    /// A choice made on the list itself: the focus is in it, and the change is its own (a list inside one of its items reports to it too).
    /// <paramref name="focusWithin"/> is for a test, which has no keyboard focus to give.
    /// </summary>
    public static bool IsChoice(Selector list, RoutedEventArgs change, bool? focusWithin = null) =>
        (focusWithin ?? list.IsKeyboardFocusWithin) && ReferenceEquals(change.OriginalSource, list);

    static void Run(DependencyObject d) => GetCommand(d)?.Execute(null);
}
