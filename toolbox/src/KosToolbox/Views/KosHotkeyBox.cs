using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>The button of a <see cref="KosHotkeyRow"/>: while it waits, the keys go to the row instead of to the button or the window.</summary>
public sealed class KosHotkeyBox : Button
{
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (DataContext is KosHotkeyRow row && row.Press(Keyboard.Modifiers, e.Key == Key.System ? e.SystemKey : e.Key)) e.Handled = true;
        base.OnPreviewKeyDown(e);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is KosHotkeyRow row) row.IsCapturing = false;
        base.OnLostKeyboardFocus(e);
    }
}
