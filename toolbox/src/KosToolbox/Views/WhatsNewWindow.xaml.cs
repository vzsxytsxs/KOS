using System.Windows;
using System.Windows.Input;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>What's new (<see cref="WhatsNewViewModel"/>): Next goes through the areas and closes on the last; Esc closes, left and right arrows move.</summary>
public partial class WhatsNewWindow : Window
{
    public WhatsNewWindow()
    {
        InitializeComponent();
        // a smaller screen (a laptop at 150 %): the window fits its work area, the screenshot shrinks with it
        Width = Math.Max(MinWidth, Math.Min(Width, SystemParameters.WorkArea.Width - 32));
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 32));
        Loaded += (_, _) => NextButton.Focus();
    }

    WhatsNewViewModel Vm => (WhatsNewViewModel)DataContext;

    /// <summary>Opens it over the given window, one at a time (a second call brings the open one forward).</summary>
    public static void ShowOver(Window owner)
    {
        if (owner.OwnedWindows.OfType<WhatsNewWindow>().FirstOrDefault() is { } open) { open.Activate(); return; }
        ShowOwned(new WhatsNewWindow { DataContext = new WhatsNewViewModel() }, owner);
    }

    /// <summary>
    /// Owned and not modal: an owned window closes with its owner, so closing the main window (its X, or the WM_CLOSE an installer or publish sends)
    /// still ends the app. A modal ShowDialog kept the main window from closing, and the app from ending.
    /// </summary>
    internal static void ShowOwned(Window window, Window owner)
    {
        window.Owner = owner;
        window.Show();
    }

    void OnNext(object sender, RoutedEventArgs e)
    {
        if (!Vm.Next()) Close();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); e.Handled = true; break;
            case Key.Left: Vm.Move(-1); e.Handled = true; break;
            case Key.Right: Vm.Move(1); e.Handled = true; break;
        }
        base.OnPreviewKeyDown(e);
    }
}
