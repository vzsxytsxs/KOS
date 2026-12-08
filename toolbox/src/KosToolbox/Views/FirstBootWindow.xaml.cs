using System.ComponentModel;
using System.Windows;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>The first-boot assistant's window: the pages come from <see cref="FirstBootViewModel"/>; closing goes through it.</summary>
public partial class FirstBootWindow : Window
{
    public FirstBootWindow()
    {
        InitializeComponent();
        // A language chosen on the welcome page: the same window shows the assistant built again in that language.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is FirstBootViewModel old) old.Replaced -= OnReplaced;
            if (e.NewValue is FirstBootViewModel now) now.Replaced += OnReplaced;
        };
    }

    // after the radio button's binding has finished updating the old view model
    void OnReplaced(FirstBootViewModel next) => Dispatcher.InvokeAsync(() => DataContext = next);

    FirstBootViewModel Vm => (FirstBootViewModel)DataContext;

    /// <summary>Closed with "Open KOS Toolbox": the app shows its main window next (opened from Settings, the main window is already there).</summary>
    public bool OpenToolbox { get; private set; }

    void OnClose(object sender, RoutedEventArgs e) => Close();

    void OnOpenToolbox(object sender, RoutedEventArgs e)
    {
        OpenToolbox = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Vm.TryClose())
        {
            e.Cancel = true;
            OpenToolbox = false;
            Dialog.Show(Core.Text.Txt.ChangeInProgressTitle, Core.Text.Txt.FirstBootCloseWhileBusy);
        }
        base.OnClosing(e);
    }
}
