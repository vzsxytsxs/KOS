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

    /// <summary>Opens it over the given window, modal: one at a time.</summary>
    public static void ShowOver(Window owner) => new WhatsNewWindow { DataContext = new WhatsNewViewModel(), Owner = owner }.ShowDialog();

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
