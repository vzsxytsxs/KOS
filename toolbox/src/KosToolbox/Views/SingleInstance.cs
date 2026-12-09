using System.Runtime.InteropServices;
using System.Windows;

namespace KosToolbox.Views;

/// <summary>
/// One window per KOS app (KOS Toolbox, KOS Firewall): a second start brings the first one's window to the front and exits, as KOS
/// Governor's interface does. KOS Toolbox started with "--equalizer" (KOS Engine's tray) also asks the first one to open Audio › Equalizer:
/// a second event, which carries nothing but "open that tab".
/// </summary>
static class SingleInstance
{
    static Mutex? _running;
    static EventWaitHandle? _show, _equalizer;

    /// <summary>
    /// True for the first copy (call <see cref="ShowOnRequest"/> once its window exists). False when the app already runs: its
    /// window was asked to come to the front (and, with <paramref name="equalizer"/>, to open the Equalizer tab), and this start should exit.
    /// </summary>
    public static bool Claim(string app, bool equalizer = false)
    {
        bool first;
        try { _running = new Mutex(false, $@"Local\{app}.Ui", out first); }
        catch (UnauthorizedAccessException) { first = false; } // a copy runs as administrator and this one doesn't
        if (first)
        {
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{app}.ShowUi");
            _equalizer = Own($@"Local\{app}.ShowEqualizer");
            return true;
        }
        AllowSetForegroundWindow(-1); // this start is in front (the user just started it): the first copy may take the focus
        try { Ask(app, equalizer); }
        catch (UnauthorizedAccessException) { Core.Execution.KosApps.Focus(app + ".exe", Environment.ProcessPath); } // its event is the administrator's: focus its window from here
        catch (WaitHandleCannotBeOpenedException) { } // it's closing
        return false;
    }

    /// <summary>
    /// The first copy's Equalizer event, only when it made it: one that already exists was made by another process before this copy ran
    /// (perhaps one that isn't elevated, to switch an elevated window's page whenever it likes), so it isn't listened to (the tray then only
    /// brings the window forward). shortcut: ShowUi and the Ui mutex keep the old behaviour (an existing name is used); a DACL or a private
    /// namespace for all three is the fuller fix.
    /// </summary>
    internal static EventWaitHandle? Own(string name)
    {
        try
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var made);
            if (made) return handle;
            handle.Dispose();
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { } // another object by that name
        return null;
    }

    /// <summary>
    /// Asks the running copy to come to the front, first to open the Equalizer tab when <paramref name="equalizer"/>. A copy without that
    /// event (a KOS Toolbox from before Phase 17, still open during an update) only comes to the front.
    /// </summary>
    internal static void Ask(string app, bool equalizer)
    {
        if (equalizer && EventWaitHandle.TryOpenExisting($@"Local\{app}.ShowEqualizer", out var tab))
            using (tab) tab.Set();
        using var show = EventWaitHandle.OpenExisting($@"Local\{app}.ShowUi");
        show.Set();
    }

    /// <summary>Lets a new copy start while this one closes (restarting as administrator).</summary>
    public static void Release()
    {
        _running?.Dispose();
        _running = null;
    }

    /// <summary>Brings the window to the front whenever another start asks; <paramref name="openEqualizer"/> runs (on the window's thread) when it asks for the Equalizer tab.</summary>
    public static void ShowOnRequest(Window window, Action? openEqualizer = null)
    {
        if (_show is not { } show) return;
        WaitHandle[] events = _equalizer is { } eq ? [show, eq] : [show];
        new Thread(() =>
        {
            while (true)
            {
                var which = WaitHandle.WaitAny(events);
                window.Dispatcher.BeginInvoke(() =>
                {
                    if (which == 1) openEqualizer?.Invoke();
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Activate();
                });
            }
        }) { IsBackground = true, Name = "Show window" }.Start();
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
}
