using System.Windows;
using System.Windows.Threading;
using KosBuilder.Core;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Views;

namespace KosBuilderApp;

public static class Program
{
    [STAThread]
    public static int Main()
    {
        KosToolbox.Core.Persistence.AdminFolder.UseAdministratorsAsDefaultOwner(); // before anything is written (UAC off: not the launcher's owner)
        // As in the toolbox: loaded now from inside the .exe, so closing doesn't crash if the .exe was replaced meanwhile.
        System.Reflection.Assembly.Load("System.Diagnostics.Tracing");
        Log.Initialize();
        if (!SingleInstance.Claim("KosBuilder")) return 0; // already open: its window comes to the front
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        Log.Info($"KOS Builder {typeof(App).Assembly.GetName().Version} started (administrator: {Elevation.IsAdmin}).");
        Motion.Install();
        var page = new BuilderPageViewModel(Engine.Find(AppContext.BaseDirectory), new PowerShellRunner());
        var window = new AppWindow(new AppWindowViewModel(Txt.AppBuilder, page), "pack://application:,,,/Assets/kos.ico");
        MainWindow = window;
        SingleInstance.ShowOnRequest(window);
        window.Show();
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled error in KOS Builder", e.Exception);
        Dialog.Show(Txt.UnexpectedError, Txt.UnexpectedErrorDetail(e.Exception.Message, Log.Problem is null ? Log.CurrentFile : null));
        e.Handled = true;
        if (MainWindow is not { IsVisible: true }) Shutdown(1);
    }
}
