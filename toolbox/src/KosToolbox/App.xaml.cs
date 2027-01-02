using System.Windows;
using System.Windows.Threading;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Views;

namespace KosToolbox;

public partial class App : Application
{
    static readonly List<string> _phases = new();
    static TimeSpan _last;

    /// <summary>Startup timing, logged once the first frame is drawn: how long each phase took since the process started.</summary>
    internal static void Phase(string name)
    {
        var now = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
        _phases.Add($"{name} {(now - _last).TotalMilliseconds:0}");
        _last = now;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        Log.Info($"KOS Toolbox {typeof(App).Assembly.GetName().Version} started (administrator: {Elevation.IsAdmin}).");
        Motion.Install();
        try { if (Core.Settings.DarkMode.CarryOver()) Log.Info("Dark mode: the older switches are one now, on."); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { Log.Warn($"Dark mode: the older switches couldn't be read: {ex.Message}"); }
        // The one-time sign-in entry after KOS's setup: the assistant alone (the main window isn't built unless asked for), and only until it was
        // finished or closed once. The same window opens again from Settings.
        if (e.Args is ["--first-boot"])
        {
            var first = new FirstBootServices();
            if (FirstBootViewModel.ShouldOpen(e.Args, first))
            {
                // A fresh install: this user never had the older KOS, so What's new is marked seen without showing.
                _ = WhatsNewViewModel.AtStart(e.Args, AppSettings.Current, firstBoot: true); // only marks it seen
                AppSettings.Current.Save();
                _ = ShowFirstBootAsync(first);
            }
            else Shutdown(); // already done: nothing to show
            return;
        }
        ShowMain(e.Args);
    }

    async Task ShowFirstBootAsync(FirstBootServices services)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // This task is not awaited: whatever fails here is logged, and the process ends unless a window of it is showing; it must never stay without a
        // window holding the single-instance lock (an exception thrown here is lost in the faulted task, hence the finally below).
        try
        {
            // Its pages couldn't be built (logged): the Toolbox opens instead.
            if (await FirstBootViewModel.TryCreateAsync(services) is not { } vm) { ShutdownMode = ShutdownMode.OnMainWindowClose; ShowMain(); return; }
            var window = new FirstBootWindow { DataContext = vm };
            window.Closed += (_, _) =>
            {
                if (!window.OpenToolbox) { Shutdown(); return; }
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                ShowMain();
            };
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            // As OnUnhandled: say it, and end the process only when no window of it is showing (a Toolbox the user already sees stays).
            Log.Error("First-boot assistant: the start failed", ex);
            try { Dialog.Show(Txt.UnexpectedError, Txt.UnexpectedErrorDetail(ex.Message, Log.Problem is null ? Log.CurrentFile : null)); }
            finally { if (MainWindow is not { IsVisible: true }) Shutdown(1); } // even when the dialog itself can't be built
        }
    }

    void ShowMain(string[]? args = null)
    {
        var vm = new MainViewModel();
        if (args is { Length: > 0 }) vm.OpenFromArguments(args); // KOS Start's buttons: --page / --item; KOS Engine's tray: --equalizer
        Phase("view models");
        var window = new MainWindow { DataContext = vm };
        Phase("main window");
        MainWindow = window;
        SingleInstance.ShowOnRequest(window, () => vm.OpenEqualizer(), asked => vm.OpenFromArguments(asked)); // another start with "--equalizer" (KOS Engine's tray), or with a page or a setting to open
        window.ContentRendered += (_, _) =>
        {
            Phase("first frame");
            Log.Info($"Window ready {_last.TotalMilliseconds:0} ms after the start ({string.Join(", ", _phases)} ms).");
        };
        window.Show();
        Phase("window");
        // What's new, once per newer content, over the first frame; not when another app opened a page or the equalizer (args), which waits for a plain start.
        if (WhatsNewViewModel.AtStart(args ?? [], AppSettings.Current, firstBoot: false))
        {
            AppSettings.Current.Save();
            window.ContentRendered += (_, _) => Dispatcher.InvokeAsync(() => WhatsNewWindow.ShowOver(window));
        }
        // An A/B session of a tweak that needed a restart waits for its runs after: open Latency › A/B, which offers them (or discarding it).
        if (vm.Pages.OfType<LatencyPageViewModel>().FirstOrDefault() is { Ab.HasPending: true } latency) { vm.SelectedPage = latency; latency.ShowAbTab(); }
        GpuSettingsViewModel.ApplySaved(); // brightness/contrast/gamma/vibrance/hue adjusted in the Settings tab
        // Here and not in MainViewModel: the /ui-shot probe creates the MainViewModel and must not touch the graphics card.
        MainViewModel.Fire(vm.Pages.OfType<GpuPageViewModel>().First().ApplyProfileOnStartAsync());
        Phase("GPU settings");
        MainViewModel.Fire(Task.Run(GameBarLinks.Sync)); // the Game Bar's links follow whether it is installed
        // KOS updates are opt-in: asks once on the first run; with the answer on, checks the signed manifest (at most every twelve hours). Nothing is installed here.
        MainViewModel.Fire(UpdateViewModel.Shared.StartupAsync());
        Phase("update check");
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled error in the interface", e.Exception);
        Dialog.Show(Txt.UnexpectedError, Txt.UnexpectedErrorDetail(e.Exception.Message, Log.Problem is null ? Log.CurrentFile : null));
        e.Handled = true;
        // If the main window never even opened, do not leave an invisible process running.
        if (MainWindow is not { IsVisible: true }) Shutdown(1);
    }
}
