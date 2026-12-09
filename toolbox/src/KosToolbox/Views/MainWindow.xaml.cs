using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using KosToolbox.ViewModels;
using KosToolbox.Core.Text;

namespace KosToolbox.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        FocusRelease.Attach(this);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is MainViewModel vm)
                vm.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(MainViewModel.Current)) Motion.ScrollToTop(Scroller); };
        };
        // Periodic reads (GPU page) stop while the window is minimized or hidden.
        void Shown() { if (DataContext is MainViewModel vm) vm.Current.OnShown(IsVisible && WindowState != WindowState.Minimized); }
        StateChanged += (_, _) => Shown();
        IsVisibleChanged += (_, _) => Shown();
    }

    /// <summary>The cursor in the search box; a sidebar collapsed to icons opens first (its box isn't there).</summary>
    void FocusSearch()
    {
        if (DataContext is MainViewModel { NavCollapsed: true } vm) vm.ToggleNavCommand.Execute(null);
        Dispatcher.BeginInvoke(() => { Search.Focus(); Search.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void OnSearchIcon(object sender, RoutedEventArgs e) => FocusSearch();

    // After the controls: Esc first closes an open list or menu, then the drawer.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is MainViewModel { Current.Drawer: not null } vm)
        {
            vm.Current.Drawer = null;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.K or Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FocusSearch();
            e.Handled = true;
        }
        // Ctrl+Z undoes the last edit on the GPU page; inside a text field the field's own undo applies.
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase
                 && DataContext is MainViewModel { Current: ViewModels.GpuPageViewModel gpu } && gpu.UndoCommand.CanExecute(null))
        {
            gpu.UndoCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Search.IsKeyboardFocused && Search.Text.Length > 0)
        {
            Search.Clear();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    bool _settling;

    protected override void OnClosing(CancelEventArgs e)
    {
        // The equalizer's edits waiting for their pause are saved, and a turn on or off finishes, before the window closes (as KOS Equalizer's window did).
        if (DataContext is MainViewModel vm && vm.Pages.OfType<AudioPageViewModel>().FirstOrDefault()?.OpenedEqualizer is { Idle: false } eq)
        {
            e.Cancel = true;
            base.OnClosing(e);
            if (_settling) return;
            _settling = true;
            if (eq.IsBusy) Toasts.Show(Txt.EqClosingAfterChange, ToastKind.Warning);
            Dispatcher.BeginInvoke(async () =>
            {
                await eq.SettleAsync();
                _settling = false; // this close runs the check again: an edit made meanwhile is waited for too
                Close();
            });
            return;
        }
        // Closing now would end the process before Windows Update's services and policies are put back.
        if (Core.Updates.WindowsUpdates.Busy)
        {
            ViewModels.Toasts.Show(Txt.WuStillWorking, ViewModels.ToastKind.Warning);
            e.Cancel = true;
            base.OnClosing(e);
            return;
        }
        // Closing in the middle of a change would leave the verification without a result on screen.
        if (Core.Tweaks.TweakEngine.Instance.IsBusy
            && !Dialog.Confirm(Core.Text.Txt.ChangeInProgressTitle, Core.Text.Txt.CloseWhileBusy, Core.Text.Txt.Close))
            e.Cancel = true;
        base.OnClosing(e);
    }
}
