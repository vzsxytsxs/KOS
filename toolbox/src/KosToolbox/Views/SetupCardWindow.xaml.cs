using System.Windows;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>Home › Share my setup: the preview with Copy and Save.</summary>
public partial class SetupCardWindow : Window
{
    internal SetupCardWindow(SetupCardViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        if (Application.Current?.MainWindow is { IsVisible: true } owner && owner != this) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        Loaded += (_, _) => { Motion.Pop(Root); Copy.Focus(); };
    }

    public static void Open(SetupCardViewModel vm) => new SetupCardWindow(vm).ShowDialog();
}
