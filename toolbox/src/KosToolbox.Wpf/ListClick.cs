using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KosToolbox.Wpf;

/// <summary>
/// A list keeps the row that was clicked. A WPF list box captures the mouse on a click and, while the button is down, selects
/// whatever row comes under the pointer (selection by dragging). A click that opens a drawer narrows the sheet, a card above the
/// list grows a line, the rows move down, and the row above is under the still-pressed pointer: the drawer opened on that one.
/// With <c>NoDrag</c> the list gives the capture back as it takes it, so a click selects its row and nothing follows the pointer.
/// </summary>
public static class ListClick
{
    public static readonly DependencyProperty NoDragProperty = DependencyProperty.RegisterAttached("NoDrag", typeof(bool), typeof(ListClick),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not ListBox list) return;
            list.GotMouseCapture -= GiveBack;
            if ((bool)e.NewValue) list.GotMouseCapture += GiveBack;
        }));

    public static bool GetNoDrag(DependencyObject d) => (bool)d.GetValue(NoDragProperty);
    public static void SetNoDrag(DependencyObject d, bool value) => d.SetValue(NoDragProperty, value);

    // Only the list's own capture: a button, a slider or a box in a row keeps its own.
    static void GiveBack(object sender, MouseEventArgs e)
    {
        if (Mouse.Captured == sender) ((ListBox)sender).ReleaseMouseCapture();
    }
}
