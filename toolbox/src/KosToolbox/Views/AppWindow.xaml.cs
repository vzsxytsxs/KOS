using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>The window of a KOS app that is not the toolbox (see <see cref="AppWindowViewModel"/>).</summary>
public partial class AppWindow : Window
{
    public AppWindow(AppWindowViewModel vm, string iconPack)
    {
        InitializeComponent();
        DataContext = vm;
        Icon = BitmapFrame.Create(new Uri(iconPack));
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        FocusRelease.Attach(this);
        // Periodic reads stop while the window is minimized or hidden, as in the toolbox.
        void Shown() => vm.OnShown(IsVisible && WindowState != WindowState.Minimized);
        StateChanged += (_, _) => Shown();
        IsVisibleChanged += (_, _) => Shown();
    }

    /// <summary>The page's scroll area (the ui-shot probe scrolls it).</summary>
    public System.Windows.Controls.ScrollViewer PageScroller => Scroller;

    // After the controls: Esc first closes an open list or menu, then the drawer.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is AppWindowViewModel { Current.Drawer: not null } vm)
        {
            vm.Current.Drawer = null;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }
}
