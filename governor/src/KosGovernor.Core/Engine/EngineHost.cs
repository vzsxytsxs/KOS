using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>
/// The engine process (KOS Engine: KosEngine.exe, Native AOT; or the governor's exe with "--engine" when the engine exe is
/// missing): tray icon, status window, global gamemode hotkey and the <see cref="Engine"/> loop on its own thread. One
/// instance per session; ends through the Exit menu or the stop event.
/// </summary>
public static class EngineHost
{
    public static int Run()
    {
        using var mutex = new Mutex(true, Names.EngineMutex, out var created);
        if (!created)
        {
            // Already running: opening the engine again shows its status window.
            try { using var show = EventWaitHandle.OpenExisting(Names.ShowStatus); show.Set(); }
            catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { } // the running engine is closing or belongs to another account: nothing to show
            return 0;
        }
        // SeProfileSingleProcess: clear the standby list (gamemode); SeIncreaseQuota: empty the working set of other processes.
        TaskMeter.MarkBase();
        Native.EnablePrivileges("SeDebugPrivilege", "SeIncreaseBasePriorityPrivilege", "SeProfileSingleProcessPrivilege", "SeIncreaseQuotaPrivilege");
        GamemodeSystem.RecoverAtStart();
        EtwDriverTrace.StopSession(); // the thread director's traces left by a crash
        FrameTrace.StopSession();
        RuleExtras.RecoverAtStart();
        try { Log.Prune(); }
        catch (Exception ex) { Log.Warn($"The log folder could not be pruned: {ex.Message}"); } // housekeeping never stops the engine at start
        Log.Info($"Engine {typeof(EngineHost).Assembly.GetName().Version} started.");
        SignIn.MigrateOld();
        using var stop = new EventWaitHandle(false, EventResetMode.AutoReset, Names.Stop);
        using var reload = new EventWaitHandle(false, EventResetMode.AutoReset, Names.Reload);
        using var toggle = new EventWaitHandle(false, EventResetMode.AutoReset, Names.ToggleGamemode);
        using var showStatus = new EventWaitHandle(false, EventResetMode.AutoReset, Names.ShowStatus);
        // A signal left from an engine that already exited (it sets Stop again on its way out, and the event outlives it
        // while another process holds a handle) isn't meant for this one.
        stop.Reset();
        toggle.Reset();
        var engine = new Engine();
        using var library = new GameLibraryHost(() => engine.Config, covers: new CoverDownload());
        engine.Library = library;
        engine.Guard.Answered += () => engine.Wake.Set(); // a game cleared (or not) while it loads
        var fans = new FanCurveHost();
        var gpu = new GamemodeGpuHost(fans);
        // NVML opened for the GPU profile is closed in the same task scope, so the status window doesn't book its ~20 MB to another task.
        using (GpuTuner.UseNvml()) gpu.RecoverAtStart();
        var gpuSwitching = new object(); // gamemode and the quick panel write the GPU profile one at a time
        void SwitchGpu(bool on) { lock (gpuSwitching) using (TaskMeter.Measure(EngineTask.GpuProfile)) using (GpuTuner.UseNvml()) gpu.Switch(on, engine.GameSettings?.GpuProfile is null ? null : engine.GameSettings.Name); }
        engine.GamemodeSwitched += SwitchGpu;
        Tray? shown = null;
        var display = new GamemodeDisplayHost(); // Every game's vibrance, HDR and resolution, a game's own on top
        display.RecoverAtStart();
        engine.GamemodeSwitched += on => { using (TaskMeter.Measure(EngineTask.GpuProfile)) display.Switch(on, engine.GameSettings, engine.Config.EveryGame); };
        var mice = new GamemodePeripheralHost(); // peripherals: gamemode mouse settings
        mice.RecoverAtStart();
        engine.GamemodeSwitched += on => { using (TaskMeter.Measure(EngineTask.Peripherals)) mice.Switch(on, engine.GameSettings); }; // a game's own DPI and polling rate on top
        SwitchEqualizer(false); // a gamemode the engine didn't end left the gamemode profiles playing
        engine.GamemodeSwitched += on => { using (TaskMeter.Measure(EngineTask.Equalizer)) SwitchEqualizer(on, engine.GameSettings?.Equalizer); };
        var recovery = new GpuRecovery();
        PhoneApiRunner? phoneApi = null; // made below; the status window reads it
        ReplayHost? replayState = null; // likewise
        QuickPanelHost? panelState = null;
        BarHost? barState = null;
        CouchHost? couchState = null;
        using var firewall = new FirewallWatch(a => shown?.Ask(a), (title, text) => shown?.Notice(new Notice(title, text, true, Important: true)));
        using var tray = new Tray(engine, stop, sample => EngineStatus.Build(Facts(engine, fans, firewall, shown, phoneApi, replayState, panelState, barState, couchState), sample), firewall.Answer);
        shown = tray;
        GamemodePeripheralHost.ShowWarnings((title, text) => tray.Notice(title, text, warning: true)); // with what the start recovery held
        engine.ConfigChanged += tray.Refresh;
        engine.GamemodeSwitched += _ => tray.NoticesChanged(); // Do Not Disturb follows it
        using var screenshots = new ScreenshotHost(() => engine.Config.Screenshots ?? new(), tray.Answer);
        engine.ConfigChanged += screenshots.Refresh;
        // Every notice is the engine's own (NoticePopup), never a balloon: Windows' notifications are off on a KOS install. "Gamemode on" closes when gamemode turns off.
        string? gamemodeTitle = null; // the title it was shown with: the language may change before gamemode ends
        // Held over an exclusive full-screen game; shown once it leaves only if gamemode is still on.
        engine.GamemodeStarted += text => tray.Notice(new Notice(gamemodeTitle = Txt.PanelGamemodeOnTitle, text, false, StillValid: () => engine.Gamemode, Important: true)); // it says that notices go quiet from here
        engine.GamemodeSwitched += on => { if (!on && gamemodeTitle is { } title) tray.EndNotice(title); };
        engine.SessionEnded += report => tray.Notice(new Notice(Txt.EngSessionTitle, Txt.EngSessionText(report.Summary),
            report.Sections.Any(s => s.Lines.Any(l => l.Warning)), Click: () => Tray.Open(ToolboxPath, "--page", "stability"), StillValid: () => true));
        var shell = new ShellHost(text => tray.Notice(Txt.EngTaskbarStyle, text, warning: true));
        var start = new StartHost(text => tray.Notice(new Notice("KOS Start", text, true, Important: true))); // its own notice: the way back when no Start menu opens
        // The instant replay: KosReplay.exe runs only while it is wanted (on, and gamemode on unless it records always).
        using var replay = new ReplayHost(() => engine.Config, () => engine.Gamemode, () => engine.GameSettings, () => GameWindow(engine), tray.Answer);
        replayState = ReplayHost.Current = replay;
        engine.ConfigChanged += () => ThreadPool.QueueUserWorkItem(_ => SyncReplay(replay));
        engine.GamemodeSwitched += _ => ThreadPool.QueueUserWorkItem(_ => SyncReplay(replay));
        // The quick panel: its window is made hidden now on its own thread, so its key shows it at once.
        using var panel = new QuickPanelHost(engine, tray.Answer, SwitchGpu);
        panelState = panel;
        panel.Sync();
        engine.ConfigChanged += panel.Sync;
        var batteries = new PeripheralBatteryMonitor((title, text, warning, stillValid) => tray.Notice(new Notice(title, text, warning, StillValid: stillValid, HoldOverGame: warning)), tray.Refresh); // peripherals: tray batteries
        tray.Rescan = batteries.Poke; // a HID device plugged in or removed, the PC woke
        batteries.Start();
        var heat = new KosToolbox.Core.Storage.DriveHeatWatch();
        void SyncHeat()
        {
            lock (heat) if (!heat.Due(engine.Gamemode, Environment.TickCount64)) return;
            ThreadPool.QueueUserWorkItem(_ => // a drive may take its time to answer
            {
                try
                {
                    using var task = TaskMeter.Measure(EngineTask.Tray);
                    var hot = KosToolbox.Core.Storage.DriveNotices.Hot();
                    lock (heat) if (!heat.Say(hot)) return;
                    tray.Notice(new Notice(Txt.DriveHotTitle, string.Join("\n", hot.Select(h => Txt.DriveHot(h.Model, h.NowC, h.LimitC))) + "\n" + Txt.DriveHotShort, true, StillValid: () => true, HoldOverGame: true));
                }
                catch (Exception ex) { Log.Warn($"Reading the drives' temperatures failed: {ex.Message}"); }
            });
        }
        // The taskbar widget (KosBar.exe), off until the toolbox turns it on: readings from its own sensors, opened only while it shows them.
        var barReadings = new EnginePhoneHost(engine, () => { }, () => engine.Config.Screenshots ?? new());
        using var bar = new BarHost(() => { var r = barReadings.Read(); return (r.Gpu, r.GpuTemp, r.CpuTemp); }, barReadings.Sampling, () => engine.Gamemode && engine.Sys.BarOff);
        barState = bar;
        bar.Start();
        // Couch mode (KosCouch.exe), off until the toolbox turns it on: its own thread reads the controllers and keeps the app, hidden, ready for the logo button.
        using var couch = new CouchHost(engine, panel, tray.Answer);
        couchState = couch;
        couch.Start();
        engine.GamemodeSwitched += _ => couch.Poke();
        engine.ConfigChanged += couch.Poke;
        engine.GamemodeSwitched += on => { batteries.Gamemode = PhonePeripheralHost.Gamemode = on; batteries.Poke(); }; // after mice.Switch: the dock's gamemode battery choice
        using var phone = new PhoneApiRunner(engine, tray.Notice, tray.EndNotice);
        phoneApi = phone;
        phone.Sync(); // off (no state file, or turned off): nothing more is made
        engine.GamemodeStarted += _ => phone.Poke(); // the phone sees gamemode on at once, then the rest when it is done
        engine.GamemodeSwitched += _ => phone.Poke();
        engine.ConfigChanged += phone.Poke;
        CouchTyping.Shared.Changed = phone.Poke; // the phone shows its field as soon as couch mode's opens
        engine.SessionEnded += report => phone.Session(report, engine.LastGameSession);

        using (TaskMeter.Measure(EngineTask.Library)) library.Start(); // reads the launchers on a pool thread

        try { if (KosToolbox.Core.Settings.DarkMode.CarryOver()) Log.Info("Dark mode: the older switches are one now, on."); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { Log.Warn($"Dark mode: the older switches couldn't be read: {ex.Message}"); }

        var worker = new Thread(() =>
        {
            var handles = new WaitHandle[] { stop, reload, toggle, engine.Wake, showStatus, firewall.Wake };
            var trimmed = false;
            var started = System.Diagnostics.Stopwatch.StartNew();
            var guardOpen = true; // boot safety net: confirms a good boot once the engine has run long enough (up to an hour after start)
            while (true)
            {
                UiLanguage.Reload(); // a language chosen while the engine runs: its tooltip, notices and texts for the Governor follow from this tick
                if (guardOpen && started.Elapsed >= TimeSpan.FromSeconds(KosToolbox.Core.Safety.GuardState.MinConfirm))
                {
                    try { guardOpen = started.Elapsed < TimeSpan.FromHours(1) && File.Exists(KosToolbox.Core.Safety.GuardFiles.Pending) && !KosToolbox.Core.Safety.GuardFiles.Confirm(started.Elapsed); }
                    catch (Exception ex) { Log.Error("Boot safety net: confirming the boot failed", ex); guardOpen = false; }
                }
                try { using (TaskMeter.Measure(EngineTask.Rules)) engine.Tick(); }
                catch (Exception ex) { Log.Error("Engine tick failed", ex); }
                try { using (TaskMeter.Measure(EngineTask.Library)) library.Sync(Environment.TickCount64); }
                catch (Exception ex) { Log.Error("Game library check failed", ex); }
                try { using (TaskMeter.Measure(EngineTask.FanCurve)) fans.Sync(); }
                catch (Exception ex) { Log.Error("Fan curve check failed", ex); }
                try { using (TaskMeter.Measure(EngineTask.GpuProfile)) recovery.Tick(fans); }
                catch (Exception ex) { Log.Error("Checking for a display driver reset failed", ex); }
                SyncFirewall();
                SyncHeat();
                SyncReplay(replay);
                try { using (TaskMeter.Measure(EngineTask.Shell)) { tray.SetDarkApps(DarkApps.Wanted(), DarkApps.Wanted(DarkApps.FolderApps), DarkApps.Wanted(DarkApps.MenuApps)); shell.Sync(start.Sync()); } } // the switches first: neither throws
                catch (Exception ex) { Log.Error("KOS Shell check failed", ex); }
                try { if (KosToolbox.Core.Settings.TaskManagerApp.Heal(Environment.TickCount64)) Log.Info("KOS Tasks' file is gone: the task manager from before it is back"); }
                catch (Exception ex) { Log.Error("Checking the task manager failed", ex); }
                tray.Refresh();
                // Once, after the first cycle: the pages used only at startup (config, game list, the ~12 MB that
                // NVML zeroes on init) leave the working set; the ones used again come back on their own.
                if (!trimmed) trimmed = EmptyWorkingSet((IntPtr)(-1));
                // A blocked connection wakes only the firewall's part; the rest keeps its interval.
                var interval = Math.Clamp(engine.Config.General.EngineIntervalMs, Validation.MinEngineMs, Validation.MaxEngineMs);
                var due = Environment.TickCount64 + (engine.Directing ? Math.Min(interval, 1000) : interval);
                int i;
                while ((i = WaitHandle.WaitAny(handles, (int)Math.Max(0, due - Environment.TickCount64))) == 5) SyncFirewall();
                if (i == 0) break;
                if (i == 1) { batteries.Poke(); phone.Sync(); library.Refresh(); } // the toolbox saved: the dock battery option or the phone API may have changed
                if (i == 2) engine.RequestToggle();
                if (i == 4) tray.ShowStatus();
            }
            engine.Shutdown();
            if (engine.Gamemode) gpu.Switch(false);
            if (engine.Gamemode) display.Switch(false, null);
            if (engine.Gamemode) mice.Switch(false);
            if (engine.Gamemode) SwitchEqualizer(false);
            batteries.Stop();
            phone.Dispose();
            fans.Shutdown();
            firewall.Dispose();
            tray.Close();

            void SyncFirewall()
            {
                try { using (TaskMeter.Measure(EngineTask.Firewall)) firewall.Sync(); }
                catch (Exception ex) { Log.Error("KOS Firewall check failed", ex); }
            }
        }) { IsBackground = true, Name = "KOS engine" };
        worker.Start();
        tray.Run();
        stop.Set();
        worker.Join(5000);
        Log.Info("Engine stopped.");
        return 0;
    }

    [System.Runtime.InteropServices.DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process); // -1 = the process itself

    static readonly object ReplaySync = new();

    /// <summary>The replay follows the settings and gamemode (worker tick, or right after a change); one at a time.</summary>
    static void SyncReplay(ReplayHost replay)
    {
        lock (ReplaySync)
            try { replay.Sync(); }
            catch (Exception ex) { Log.Error("Instant replay check failed", ex); }
    }

    /// <summary>The window in front when it is a game's (the replay records only it when asked); zero otherwise.</summary>
    static IntPtr GameWindow(Engine engine)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var pid) == 0 || pid == 0) return IntPtr.Zero;
        return ProcessControl.ImagePath(pid) is { } path && engine.IsGame(Path.GetFileName(path)) ? window : IntPtr.Zero;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

    /// <summary>KOS Equalizer: each device it's on for plays its gamemode profile (on) or its usual one (off).</summary>
    static void SwitchEqualizer(bool gamemode, string? game = null)
    {
        try
        {
            var written = KosToolbox.Core.Audio.EqConfig.Apply(gamemode, game);
            if (written > 0) Log.Info($"Equalizer: {written} device{(written == 1 ? "" : "s")} switched to the {(gamemode ? "gamemode" : "usual")} profile.");
        }
        catch (Exception ex) { Log.Error($"Switching the equalizer profiles ({(gamemode ? "gamemode" : "usual")}) failed", ex); }
    }

    /// <summary>
    /// "KosEngine.exe --firewall-off", as administrator: removes every KOS Firewall filter and turns back on the Windows Firewall
    /// profiles it turned off, without the toolbox (the way back when the network is gone). Says what it did in a message box.
    /// </summary>
    public static int FirewallOff()
    {
        const string Caption = "KOS Engine";
        try
        {
            var removed = KosToolbox.Core.Firewall.KosFirewall.TurnOff(restoreWindows: true);
            Log.Info($"KOS Firewall turned off from the command line: {removed} filter(s) removed.");
            var (windows, allOn) = WindowsFirewallNow();
            NativeUi.MessageBox(IntPtr.Zero, Txt.EngFirewallOffDone(removed, windows), Caption, allOn ? 0x40u : 0x30u); // MB_ICONINFORMATION / MB_ICONWARNING
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("Turning KOS Firewall off from the command line failed", ex);
            NativeUi.MessageBox(IntPtr.Zero, Txt.EngFirewallOffFailed(ex.Message), Caption, 0x10); // MB_ICONERROR
            return 1;
        }
    }

    /// <summary>Windows Firewall as read now, in a sentence, and whether every profile is on.</summary>
    static (string Text, bool AllOn) WindowsFirewallNow()
    {
        try
        {
            if (!KosToolbox.Core.Firewall.WindowsFirewall.ServiceRunning) return (Txt.EngWinFirewallServiceOff, false);
            var state = KosToolbox.Core.Firewall.WindowsFirewall.State();
            var off = KosToolbox.Core.Firewall.WindowsFirewall.Profiles.Where((_, i) => !state[i]).ToList();
            return off.Count == 0
                ? (Txt.EngWinFirewallOn, true)
                : (Txt.EngWinFirewallOffFor(string.Join(", ", off)), false);
        }
        catch (Exception ex) { return (Txt.EngWinFirewallUnreadable(ex.Message), false); }
    }

    /// <summary>What the status window's lines are built from; the files are read only while it is open.</summary>
    static EngineFacts Facts(Engine engine, FanCurveHost fans, FirewallWatch firewall, Tray? tray, PhoneApiRunner? phone, ReplayHost? replay, QuickPanelHost? panel, BarHost? bar, CouchHost? couch)
    {
        static T? Try<T>(Func<T?> read) where T : class
        {
            try { return read(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return null; }
        }
        var peripherals = Try(KosToolbox.Core.Peripherals.GamemodePeripheral.Load);
        var eq = Try(KosToolbox.Core.Audio.EqConfig.Load)?.Devices.Where(d => File.Exists(KosToolbox.Core.Audio.EqSettingsFile.PathFor(d.EndpointId))).ToList();
        return new EngineFacts
        {
            Profile = engine.Current.Name, GameProfile = engine.GameProfile, Rules = engine.RuleCount, Gamemode = engine.Gamemode, GamemodeGame = engine.GamemodeGame,
            AutoGamemode = engine.Config.AutoGamemode.Enabled, FanCurveRunning = fans.Running,
            GpuProfileChosen = Try(KosToolbox.Core.Gpu.GamemodeGpu.Load)?.On is not null,
            GpuProfileApplied = Try(KosToolbox.Core.Gpu.GamemodeGpu.LoadState) is not null,
            Batteries = PeripheralBatteryMonitor.Devices.Count,
            PeripheralProfiles = peripherals is { Suspended: false } ? peripherals.Devices.Count : 0,
            PeripheralProfilesApplied = Try(KosToolbox.Core.Peripherals.GamemodePeripheral.LoadState) is not null,
            TimerHeld = TimerResolution.Held, Overlay = engine.OverlayOn,
            FirewallOn = firewall.On, FirewallFilters = firewall.Filters, FirewallBlocked = firewall.Blocked, FirewallPopups = firewall.Popups,
            EqualizerDevices = eq?.Count ?? 0, EqualizerGamemode = eq?.Count(d => d.Gamemode is not null) ?? 0,
            EqualizerBypassed = KosToolbox.Core.Audio.EqConfig.Bypassed,
            Killswitch = tray?.KillswitchOn == true, KillswitchBlocksLan = tray?.KillswitchBlocksLan == true,
            TransparentTaskbar = ShellHost.State,
            PhoneApi = phone?.On == true, PhoneClients = phone?.Clients ?? 0, LibraryGames = engine.Library?.Games.Count ?? 0, Replay = replay?.State ?? Txt.Off, Panel = panel?.State ?? Txt.Off, Bar = bar?.State ?? Txt.Off, Couch = couch?.State ?? Txt.Off,
            ReplayRecording = replay?.Recording == true, PanelOn = panel?.On == true,
        };
    }

    /// <summary>
    /// A KOS executable: next to this one, in its own folder beside this one's (installed: KOS\engine, KOS\governor, KOS\toolbox), or
    /// in that app's publish folder of the repository. Null when it isn't there.
    /// </summary>
    static string? Find(string folder, string exe) => new[]
    {
        Path.Combine(AppContext.BaseDirectory, exe),
        Path.Combine(AppContext.BaseDirectory, "..", folder, exe),
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", folder, "publish", "win-x64", exe),
    }.Select(Path.GetFullPath).FirstOrDefault(File.Exists);

    /// <summary>The engine's own Native AOT executable.</summary>
    public static string? EnginePath => Find("engine", "KosEngine.exe");
    public static string? UiPath => Find("governor", "KosGovernor.exe");
    public static string? ToolboxPath => Find("toolbox", "KosToolbox.exe");
    /// <summary>KOS Video and KOS Photos, when installed: what couch mode opens a clip and a screenshot with.</summary>
    public static string? VideoPath => Find("video", "KosVideo.exe");
    public static string? PhotosPath => Find("photos", "KosPhotos.exe");
    public static string? FirewallPath => Find("firewall", "KosFirewall.exe");
    /// <summary>The instant replay's process, installed beside the engine.</summary>
    public static string? ReplayPath => Find("engine", "KosReplay.exe");

    /// <summary>
    /// Starts the engine (already elevated) if it isn't running. Without the engine executable next to it (the interface run
    /// from its own build folder), the interface's executable runs the engine itself with "--engine".
    /// </summary>
    public static void EnsureRunning()
    {
        if (Names.EngineRunning) return;
        var start = EnginePath is { } engine ? new ProcessStartInfo(engine) : new ProcessStartInfo(Environment.ProcessPath!, "--engine");
        start.UseShellExecute = false;
        Process.Start(start)?.Dispose();
    }
}

/// <summary>
/// Invisible window with the tray icon and the global hotkey (Windows API, no WPF: keeps the engine light). A click on the icon opens
/// the <see cref="StatusWindow"/>; the menu opens KOS Toolbox and KOS Governor.
/// </summary>
internal sealed class Tray : IDisposable
{
    const uint WmNull = 0, WmDestroy = 0x2, WmClose = 0x10, WmContextMenu = 0x7B, WmHotkey = 0x312, WmApp = 0x8000;
    const uint WmTray = WmApp + 1, WmRefresh = WmApp + 2, WmStatus = WmApp + 3, WmFirewall = WmApp + 4, WmDark = WmApp + 5, WmNotice = WmApp + 6;
    const uint WmLButtonUp = 0x202, WmLButtonDblClk = 0x203, WmRButtonUp = 0x205, WmTimer = 0x113;
    /// <summary>WM_SETTINGCHANGE, WM_THEMECHANGED, WM_DWMCOLORIZATIONCOLORCHANGED, WM_DISPLAYCHANGE.</summary>
    static readonly uint[] ShellChanges = { 0x1A, 0x31A, 0x320, 0x7E };
    static readonly IntPtr TimerShellSoon = 3, TimerShellLater = 4, TimerRescan = 5;
    /// <summary>WM_DEVICECHANGE with DBT_DEVICEARRIVAL or DBT_DEVICEREMOVECOMPLETE (registered for HID interfaces), WM_POWERBROADCAST with PBT_APMRESUMEAUTOMATIC (sent to every top-level window).</summary>
    const uint WmDeviceChange = 0x219, DbtDeviceArrival = 0x8000, DbtDeviceRemoveComplete = 0x8004, WmPowerBroadcast = 0x218, PbtResumeAutomatic = 0x12;
    /// <summary>Whether a window message means the HID devices may have changed: one plugged in or gone, or the PC woke.</summary>
    internal static bool DevicesMayHaveChanged(uint msg, long w) =>
        msg == WmDeviceChange && w is DbtDeviceArrival or DbtDeviceRemoveComplete || msg == WmPowerBroadcast && w == PbtResumeAutomatic;
    static readonly Guid HidInterface = new("4d1e55b2-f16f-11cf-88cb-001111000030"); // GUID_DEVINTERFACE_HID
    IntPtr _hidNotify;
    /// <summary>A HID device was plugged in or removed, or the PC woke: the battery monitor reads again (set before <see cref="Run"/>).</summary>
    public Action? Rescan;
    const uint NimAdd = 0, NimModify = 1, NimDelete = 2, NifMessage = 1, NifIcon = 2, NifTip = 4;
    const uint MfString = 0, MfChecked = 8, MfPopup = 0x10, MfSeparator = 0x800;
    const int CmdOpen = 1, CmdGamemode = 2, CmdExit = 3, CmdToolbox = 4, CmdStatus = 5, CmdFirewall = 6, CmdEqualizer = 7, CmdKillswitch = 8, CmdProfile = 100;
    const int HotkeyGamemode = 1, HotkeyKillswitch = 2;

    readonly Engine _engine;
    readonly EventWaitHandle _stop;
    readonly WndProc _proc;
    readonly uint _taskbarCreated;
    readonly StatusWindow _status;
    readonly FirewallPopup _popup;
    readonly NoticePopup _notice;
    readonly IntPtr _noticeIcon;
    readonly NoticeList _list = new();
    readonly NoticeHost _listHost; // to KOS Start's list
    readonly System.Collections.Concurrent.ConcurrentQueue<(Notice? Show, string? End)> _notices = new();
    readonly System.Collections.Concurrent.ConcurrentQueue<FirewallAsk> _asks = new();
    readonly DarkApps _dark = new(), _folders = new("FolderHook", "No blank between folders", "CabinetWClass"),
        _menus = new("MenuHook", "Context menu icons", "Shell_TrayWnd");
    volatile string[] _darkWanted = [], _folderWanted = [], _menuWanted = [];
    IntPtr _hwnd, _icon;
    bool _hotkey;

    public Tray(Engine engine, EventWaitHandle stop, Func<TaskMeter.Sample, StatusView> status, Action<FirewallAsk, FirewallAnswer?> firewallAnswer)
    {
        _popup = new FirewallPopup(firewallAnswer);
        _engine = engine;
        _noticeIcon = LoadImage(GetModuleHandle(null), (IntPtr)32512, 1, 40, 40, 0); // the engine's own icon, drawn at 20 (sharp up to 200 %)
        _notice = new NoticePopup(() => _popup.Window, _noticeIcon, n => { _list.Remove(n); NoticesChanged(); });
        _listHost = new NoticeHost(_list, () => Quiet.Read(engine.Gamemode));
        _stop = stop;
        _proc = Proc; // reference kept: Windows calls the delegate while the window exists
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        var hInstance = GetModuleHandle(null);
        var cls = new WndClassEx { cbSize = Marshal.SizeOf<WndClassEx>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = hInstance, lpszClassName = "KosEngine" };
        RegisterClassEx(ref cls);
        _hwnd = CreateWindowEx(0, cls.lpszClassName, "KOS Engine", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);
        // The engine is elevated and Explorer isn't: without this, UIPI blocks clicks on the icon and the taskbar-recreated notice.
        ChangeWindowMessageFilterEx(_hwnd, WmTray, 1, IntPtr.Zero);
        ChangeWindowMessageFilterEx(_hwnd, _taskbarCreated, 1, IntPtr.Zero);
        // Color, theme and display changes: the transparent taskbar is put back after Explorer redoes its own look.
        foreach (var m in ShellChanges) ChangeWindowMessageFilterEx(_hwnd, m, 1, IntPtr.Zero);
        var hid = new DevBroadcastInterface { Size = Marshal.SizeOf<DevBroadcastInterface>(), DeviceType = 5, ClassGuid = HidInterface }; // DBT_DEVTYP_DEVICEINTERFACE
        _hidNotify = RegisterDeviceNotification(_hwnd, ref hid, 0); // DEVICE_NOTIFY_WINDOW_HANDLE; zero: no re-read on plug-in, the interval still reads
        DarkMenus(_hwnd);
        var size = GetSystemMetrics(49); // SM_CXSMICON, already at the monitor's scale
        _icon = LoadImage(hInstance, (IntPtr)32512, 1, size, size, 0); // the .exe's icon (IDI_APPLICATION), at tray size
        if (_icon == IntPtr.Zero)
            ExtractIconEx(Environment.ProcessPath!, 0, IntPtr.Zero, out _icon, 1);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        _dark.OtherProgram = exe => _engine.GamesRead && _engine.Library is { } library && library.File.Updated != default // the games not read yet: into nothing
            && DarkApps.FileDialogs(exe, windows, _engine.Gamemode, _engine.IsGame, library.Games);
        _status = new StatusWindow(status, _icon);
        AddIcon();
        RegisterHotkey();
    }

    public void Run()
    {
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            using var measured = TaskMeter.Measure(EngineTask.Tray); // the wait above isn't work
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    public void Refresh() => PostMessage(_hwnd, WmRefresh, IntPtr.Zero, IntPtr.Zero);
    /// <summary>Opens the status window (any thread).</summary>
    public void ShowStatus() => PostMessage(_hwnd, WmStatus, IntPtr.Zero, IntPtr.Zero);

    /// <summary>The dark-mode, folder-fix and menu-icon switches (the worker, every tick); the tray thread watches windows only while one is on.</summary>
    public void SetDarkApps(string[] dark, string[] folders, string[] menus)
    {
        if (dark.SequenceEqual(_darkWanted) && folders.SequenceEqual(_folderWanted) && menus.SequenceEqual(_menuWanted)) return;
        (_darkWanted, _folderWanted, _menuWanted) = (dark, folders, menus);
        PostMessage(_hwnd, WmDark, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The engine's own notice (any thread): shown even where Windows' notifications are off, as on a KOS install.</summary>
    public void Notice(string title, string text, bool warning) => Notice(new Notice(title, text, warning));

    /// <summary>What screenshots, the replay, the quick panel and couch mode say, nearly always the answer to a key or a button the user just
    /// pressed (a clip saved, a screenshot that failed): shown with Do Not Disturb on too.</summary>
    public void Answer(string title, string text, bool warning) => Notice(new Notice(title, text, warning, Important: true));

    /// <summary>A notice with a click action or held over a full-screen game (any thread).</summary>
    public void Notice(Notice n)
    {
        _notices.Enqueue((n, null));
        PostMessage(_hwnd, WmNotice, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The list for KOS Start changed, or Do Not Disturb did (any thread).</summary>
    public void NoticesChanged() => _listHost.Poke();

    /// <summary>On the tray's thread: into the list always, and on the screen unless Do Not Disturb keeps it off.</summary>
    void Show(Notice n)
    {
        _list.Add(n);
        // shortcut: one held back in the seconds before KosStart.exe's channel is known to be gone (it was killed, or hangs) is only in the list;
        // show those when the channel closes, if that is ever seen.
        if (!Quiet.Read(_engine.Gamemode).Holds(n, _listHost.Listed)) _notice.Show(n);
    }

    /// <summary>Closes the notices with this title (any thread): "Gamemode on" when gamemode turns off.</summary>
    public void EndNotice(string title)
    {
        _notices.Enqueue((null, title));
        PostMessage(_hwnd, WmNotice, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>A KOS Firewall question for the popup (any thread).</summary>
    public void Ask(FirewallAsk ask)
    {
        _asks.Enqueue(ask);
        PostMessage(_hwnd, WmFirewall, IntPtr.Zero, IntPtr.Zero);
    }

    // ---------- one icon per device battery (TrayBatteryIcon), its id from the VID and PID ----------
    readonly Dictionary<string, (uint Id, IntPtr Icon, PeripheralBatteryMonitor.TrayDevice Shown)> _devices = new();

    void SyncDevices()
    {
        var now = PeripheralBatteryMonitor.InTray(PeripheralBatteryMonitor.Devices);
        var size = GetSystemMetrics(49); // SM_CXSMICON
        foreach (var key in _devices.Keys.Except(now.Select(d => d.Key)).ToList())
        {
            DeviceIcon(NimDelete, _devices[key].Id, IntPtr.Zero, "");
            DestroyIcon(_devices[key].Icon);
            _devices.Remove(key);
        }
        foreach (var d in now)
        {
            var known = _devices.TryGetValue(d.Key, out var had);
            if (known && had.Shown == d) continue;
            var icon = TrayBatteryIcon.ToIcon(TrayBatteryIcon.Render(size, d.Percent, d.Glyph, d.Charging), size);
            if (icon == IntPtr.Zero) continue;
            var id = known ? had.Id : d.Id;
            while (!known && _devices.Values.Any(v => v.Id == id)) id++; // two of the same model
            DeviceIcon(known ? NimModify : NimAdd, id, icon, Txt.EngBatteryTip(d.Name, d.Percent, d.Charging));
            if (known) DestroyIcon(had.Icon);
            _devices[d.Key] = (id, icon, d);
        }
    }

    void DeviceIcon(uint message, uint id, IntPtr icon, string tip)
    {
        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(), hWnd = _hwnd, uID = id, uFlags = message == NimDelete ? 0 : NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmTray, hIcon = icon, szTip = tip.Length > 127 ? tip[..127] : tip, szInfo = "", szInfoTitle = "",
        };
        Shell_NotifyIcon(message, ref data);
    }

    /// <summary>Explorer restarted: every device icon is added again.</summary>
    void ReAddDevices()
    {
        foreach (var d in _devices.Values) DestroyIcon(d.Icon);
        _devices.Clear();
        SyncDevices();
    }
    public void Close() => PostMessage(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);

    IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        if (Array.IndexOf(ShellChanges, msg) >= 0 || (msg == _taskbarCreated && msg != 0))
        {
            SetTimer(hwnd, TimerShellSoon, 250, IntPtr.Zero);
            SetTimer(hwnd, TimerShellLater, 1500, IntPtr.Zero);
        }
        if (msg == _taskbarCreated && msg != 0) { AddIcon(); ReAddDevices(); if (_killswitchOn) KillswitchIcon(true); return IntPtr.Zero; }
        switch (msg)
        {
            case WmTimer when w == TimerShellSoon || w == TimerShellLater:
                KillTimer(hwnd, w);
                ShellHost.Reapply();
                return IntPtr.Zero;
            case WmDeviceChange or WmPowerBroadcast when DevicesMayHaveChanged(msg, (long)w):
                // A receiver adds or drops several HID collections at once, and devices come back a moment after a resume: one read for the burst
                SetTimer(hwnd, TimerRescan, 2000, IntPtr.Zero);
                return 1;
            case WmTimer when w == TimerRescan:
                KillTimer(hwnd, w);
                Rescan?.Invoke();
                return IntPtr.Zero;
            case WmTray:
                var e = (uint)(l.ToInt64() & 0xFFFF);
                if (e is WmLButtonDblClk or WmLButtonUp) _status.Show();
                else if (e is WmRButtonUp or WmContextMenu) ShowMenu();
                return IntPtr.Zero;
            case WmHotkey:
                if (w == HotkeyKillswitch) ToggleKillswitch();
                else _engine.RequestToggle();
                return IntPtr.Zero;
            case WmStatus:
                _status.Show();
                return IntPtr.Zero;
            case WmDark:
                _dark.Sync(_darkWanted);
                _folders.Sync(_folderWanted);
                _menus.Sync(_menuWanted);
                return IntPtr.Zero;
            case WmFirewall:
                while (_asks.TryDequeue(out var ask)) _popup.Add(ask);
                return IntPtr.Zero;
            case WmNotice:
                while (_notices.TryDequeue(out var n))
                    if (n.Show is { } shown) Show(shown);
                    else { _list.End(n.End!); _notice.End(n.End!); }
                NoticesChanged();
                return IntPtr.Zero;
            case WmRefresh:
                RegisterHotkey();
                Notify(NimModify);
                SyncDevices();
                _list.Prune(); // a battery that charged
                NoticesChanged();
                _dark.TryAgain();
                _folders.TryAgain();
                _menus.TryAgain();
                return IntPtr.Zero;
            case WmClose:
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WmDestroy:
                _status.Close();
                _popup.Close();
                _notice.Close();
                _listHost.Dispose();
                DestroyIcon(_noticeIcon);
                Notify(NimDelete);
                foreach (var d in _devices.Values) { DeviceIcon(NimDelete, d.Id, IntPtr.Zero, ""); DestroyIcon(d.Icon); }
                _devices.Clear();
                if (_hidNotify != IntPtr.Zero) UnregisterDeviceNotification(_hidNotify);
                if (_hotkey) UnregisterHotKey(hwnd, HotkeyGamemode);
                if (_killHotkey) UnregisterHotKey(hwnd, HotkeyKillswitch);
                _killswitch?.Dispose(); // the network comes back (the process ending would do it too)
                (_killswitch, _killswitchOn) = (null, false);
                KillswitchIcon(false);
                PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    uint _hotkeyMods, _hotkeyKey, _killMods, _killKey;
    bool _killHotkey;

    void RegisterHotkey()
    {
        Register(HotkeyGamemode, _engine.Config.Hotkey, ref _hotkey, ref _hotkeyMods, ref _hotkeyKey, "gamemode");
        Register(HotkeyKillswitch, _engine.Config.KillswitchHotkey, ref _killHotkey, ref _killMods, ref _killKey, "killswitch");
    }

    /// <summary>(Re)registers a hotkey that changed or isn't registered yet; a failure is logged once per key combination.</summary>
    void Register(int id, Hotkey hk, ref bool registered, ref uint mods, ref uint key, string what)
    {
        var changed = hk.Modifiers != mods || hk.Key != key;
        if (registered && !changed) return;
        if (registered) UnregisterHotKey(_hwnd, id);
        (mods, key) = (hk.Modifiers, hk.Key);
        registered = RegisterHotKey(_hwnd, id, hk.Modifiers | 0x4000, hk.Key); // MOD_NOREPEAT
        if (!registered && changed)
        {
            Log.Warn($"The {what} hotkey couldn't be registered (another program may use it): {Native.Win32Message(Marshal.GetLastWin32Error())}");
            UiLanguage.Reload();
            Notice(new Notice(Txt.EngHotkeyBusyTitle(HotkeyText(hk)), id == HotkeyKillswitch ? Txt.EngKillswitchHotkeyBusy : Txt.EngGamemodeHotkeyBusy, true, Important: id == HotkeyKillswitch));
        }
    }

    // ---------- the network killswitch: KosToolbox.Core.Firewall.Killswitch, its filters held by this process ----------
    const uint KillswitchIconId = 0xFFFFFF01;
    KosToolbox.Core.Firewall.WfpSession? _killswitch;
    IntPtr _killswitchIcon;
    volatile bool _killswitchOn, _killswitchLan;

    /// <summary>Whether it has the network cut, and the local network too (the status window reads them, any thread).</summary>
    public bool KillswitchOn => _killswitchOn;
    public bool KillswitchBlocksLan => _killswitchLan;

    void ToggleKillswitch()
    {
        UiLanguage.Reload();
        var hotkey = HotkeyText(_engine.Config.KillswitchHotkey);
        if (_killswitch is { } held)
        {
            held.Dispose();
            (_killswitch, _killswitchOn) = (null, false);
            KillswitchIcon(false);
            Log.Info("Killswitch off: the network is back.");
            EndNotice(Txt.EngKillswitchOnTitle); // the opposite one goes: an amber "on" mustn't outlive the cut
            Notice(new Notice(Txt.EngKillswitchOffTitle, Txt.EngNetworkBack, false, StillValid: () => !_killswitchOn, Important: true));
            Notify(NimModify);
            return;
        }
        bool lan;
        try { lan = KosToolbox.Core.Firewall.KosFirewall.Load().KillswitchBlocksLan; }
        catch (Exception ex)
        {
            Log.Warn($"Killswitch: KOS Firewall's config can't be read ({ex.Message}); the local network is cut too.");
            lan = true; // the stricter cut
        }
        try { _killswitch = KosToolbox.Core.Firewall.Killswitch.On(lan); }
        catch (Exception ex)
        {
            Log.Error("Turning the killswitch on failed", ex);
            Notice(new Notice(Txt.EngKillswitch, Txt.EngKillswitchFailed(ex.Message), true, Important: true));
            return;
        }
        (_killswitchOn, _killswitchLan) = (true, lan);
        KillswitchIcon(true);
        Log.Info($"Killswitch on: {(lan ? "every connection, the local network too," : "the internet")} cut.");
        EndNotice(Txt.EngKillswitchOffTitle);
        Notice(new Notice(Txt.EngKillswitchOnTitle, Txt.EngKillswitchOn(lan, hotkey), true, StillValid: () => _killswitchOn, HoldOverGame: true, Important: true));
        Notify(NimModify);
    }

    /// <summary>Its own tray icon (an amber "no entry" sign) while the network is cut.</summary>
    void KillswitchIcon(bool show)
    {
        if (_killswitchIcon != IntPtr.Zero)
        {
            DeviceIcon(NimDelete, KillswitchIconId, IntPtr.Zero, "");
            DestroyIcon(_killswitchIcon);
            _killswitchIcon = IntPtr.Zero;
        }
        if (!show) return;
        var size = GetSystemMetrics(49); // SM_CXSMICON
        _killswitchIcon = TrayBatteryIcon.ToIcon(TrayBatteryIcon.RenderKillswitch(size), size);
        if (_killswitchIcon != IntPtr.Zero)
            DeviceIcon(NimAdd, KillswitchIconId, _killswitchIcon,
                Txt.EngKillswitchIconTip(_killswitchLan, HotkeyText(_engine.Config.KillswitchHotkey)));
    }

    void AddIcon()
    {
        Notify(NimAdd);
    }

    void Notify(uint message)
    {
        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(), hWnd = _hwnd, uID = 1, uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmTray, hIcon = _icon, szTip = Tip(), szInfo = "", szInfoTitle = "",
        };
        Shell_NotifyIcon(message, ref data);
    }

    /// <summary>The engine's tooltip, then the device batteries when there are any (a tooltip holds 127 characters).</summary>
    string Tip() => ((_killswitchOn ? Txt.EngKillswitchTipLine : "")
        + (PeripheralBatteryMonitor.Line is { Length: > 0 } line ? _engine.Tooltip + "\n" + line : _engine.Tooltip)) is var t && t.Length > 127 ? t[..127] : t;

    void ShowMenu()
    {
        UiLanguage.Reload();
        var menu = CreatePopupMenu();
        var profiles = CreatePopupMenu();
        var config = _engine.Config;
        AppendMenu(menu, MfString, CmdStatus, Txt.EngMenuStatus);
        AppendMenu(menu, MfSeparator, 0, null);
        if (EngineHost.ToolboxPath is not null) AppendMenu(menu, MfString, CmdToolbox, Txt.EngMenuOpen("KOS Toolbox"));
        if (EngineHost.UiPath is not null) AppendMenu(menu, MfString, CmdOpen, Txt.EngMenuOpen("KOS Governor"));
        if (EngineHost.FirewallPath is not null) AppendMenu(menu, MfString, CmdFirewall, Txt.EngMenuOpen("KOS Firewall"));
        // KOS Equalizer is KOS Toolbox's Audio › Equalizer tab since Phase 17 (a Toolbox already open switches to it)
        if (EngineHost.ToolboxPath is not null) AppendMenu(menu, MfString, CmdEqualizer, Txt.EngMenuOpen("KOS Equalizer"));
        AppendMenu(menu, MfSeparator, 0, null);
        // The text after the \t is shown right-aligned (the hotkey).
        AppendMenu(menu, MfString | (_engine.Gamemode ? MfChecked : 0), CmdGamemode, $"Gamemode\t{HotkeyText(config.Hotkey)}");
        AppendMenu(menu, MfString | (_killswitchOn ? MfChecked : 0), CmdKillswitch, Txt.EngMenuKillswitch(HotkeyText(config.KillswitchHotkey)));
        for (var i = 0; i < config.Profiles.Count; i++)
            AppendMenu(profiles, MfString | (i == config.ActiveProfile ? MfChecked : 0), CmdProfile + i, config.Profiles[i].Name);
        AppendMenu(menu, MfPopup, profiles, Txt.PanelProfile);
        AppendMenu(menu, MfSeparator, 0, null);
        AppendMenu(menu, MfString, CmdExit, Txt.EngMenuExit);
        GetCursorPos(out var pt);
        SetForegroundWindow(_hwnd);
        var cmd = TrackPopupMenuEx(menu, 0x0100 | 0x0002, pt.X, pt.Y, _hwnd, IntPtr.Zero); // TPM_RETURNCMD | TPM_RIGHTBUTTON
        PostMessage(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        switch (cmd)
        {
            case CmdOpen: Open(EngineHost.UiPath); break;
            case CmdToolbox: Open(EngineHost.ToolboxPath); break;
            case CmdFirewall: Open(EngineHost.FirewallPath); break;
            case CmdEqualizer: Open(EngineHost.ToolboxPath, "--equalizer"); break;
            case CmdStatus: _status.Show(); break;
            case CmdGamemode: _engine.RequestToggle(); break;
            case CmdKillswitch: ToggleKillswitch(); break;
            case CmdExit: _stop.Set(); break;
            case >= CmdProfile: SwitchProfile(cmd - CmdProfile); break;
        }
    }

    static string HotkeyText(Hotkey h)
    {
        var parts = new List<string>();
        if ((h.Modifiers & Hotkey.Ctrl) != 0) parts.Add("Ctrl");
        if ((h.Modifiers & Hotkey.Alt) != 0) parts.Add("Alt");
        if ((h.Modifiers & Hotkey.Shift) != 0) parts.Add("Shift");
        if ((h.Modifiers & Hotkey.Win) != 0) parts.Add("Win");
        var name = new StringBuilder(64);
        parts.Add(GetKeyNameText((int)(MapVirtualKey(h.Key, 0) << 16), name, name.Capacity) > 0 ? name.ToString() : $"0x{h.Key:X2}");
        return string.Join("+", parts);
    }

    /// <summary>
    /// Dark menu (like Explorer's in dark mode), always, even with Windows on the light theme. The uxtheme API
    /// has no public name, only an ordinal (Windows 10 1903+); if it's missing, the default menu stays.
    /// </summary>
    static void DarkMenus(IntPtr hwnd)
    {
        try
        {
            SetPreferredAppMode(2); // ForceDark
            AllowDarkModeForWindow(hwnd, true);
            FlushMenuThemes();
        }
        catch (EntryPointNotFoundException) { } // a Windows build without the undocumented dark-menu calls: menus stay light
    }

    static void SwitchProfile(int index) => ConfigStore.SetActiveProfile(index);

    internal static void Open(string? exe, params string[] args)
    {
        if (exe is null) return;
        // The engine is elevated, so what it starts is too: only a file SYSTEM or Administrators own (a user could put a file
        // where a missing app would be found, e.g. a repository-style folder at the drive's root).
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } problem) { Log.Warn($"Not opening {exe}: {problem}"); return; }
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args) start.ArgumentList.Add(a);
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) { Log.Error($"Opening {Path.GetFileName(exe)} failed", ex); }
    }

    public void Dispose()
    {
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        _icon = IntPtr.Zero;
    }

    // ---------- Win32 ----------
    delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClassEx
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID, uFlags, uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int ptX, ptY; }

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X, Y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WndClassEx cls);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l); // W: the class is Unicode (the A version cut the title to "K")
    [DllImport("user32.dll")] static extern int GetMessage(out Msg msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Msg msg);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr hwnd, IntPtr id, uint ms, IntPtr proc);
    [DllImport("user32.dll")] static extern bool KillTimer(IntPtr hwnd, IntPtr id);
    [StructLayout(LayoutKind.Sequential)]
    struct DevBroadcastInterface { public int Size, DeviceType, Reserved; public Guid ClassGuid; public short Name; }
    [DllImport("user32.dll", EntryPoint = "RegisterDeviceNotificationW")] static extern IntPtr RegisterDeviceNotification(IntPtr recipient, ref DevBroadcastInterface filter, int flags);
    [DllImport("user32.dll")] static extern bool UnregisterDeviceNotification(IntPtr handle);
    [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr changeInfo);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu, uint flags, IntPtr id, string? text);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point pt);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int lParam, StringBuilder name, int size);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#133")] static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern IntPtr LoadImage(IntPtr instance, IntPtr name, uint type, int cx, int cy, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
}
