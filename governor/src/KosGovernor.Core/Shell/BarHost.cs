using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// The taskbar widget (shell\bar\KosBar.exe), off by default: while <c>HKCU\Software\TheKOS\Bar</c> <c>Enabled</c> = 1 the engine keeps
/// it running as the signed-in user with Explorer's own token (<see cref="UserLaunch.CreateAsShell(string,string,uint,string?,ref UserLaunch.StartupInfoEx)"/>: without
/// administrator rights while UAC is on; with UAC off Explorer's is an administrator's, and the taskbar takes no window from a program under its level), hands it the
/// <see cref="BarChannel"/> section once its window is up, and writes the block once a second (GPU load and temperatures only when the
/// widget shows them, the batteries the tray already reads). It restarts it when it ends, at most as often as KOS Start's limit allows,
/// then gives up with the reason in <see cref="State"/> until the switch is turned off and on. Turned off: its window is asked to close.
/// KosBar is followed by the process handle kept since it was started (never by its pid alone, which Windows could give another program
/// once it ended). Its window is a child of the taskbar, so a KosBar that stops answering is ended: the taskbar would wait on it.
/// </summary>
internal sealed class BarHost : IDisposable
{
    const string Key = @"Software\TheKOS\Bar";
    internal const uint PartGpu = 8, PartTemperatures = 16, PartBatteries = 32; // BarCore.h's Parts
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosBar.exe");

    readonly Func<(int GpuLoad, int GpuTemp, int CpuTemp)> _readings;
    readonly Action<bool> _sampling;
    readonly Func<bool> _gameOff;
    readonly ManualResetEvent _stop = new(false);
    readonly BarRestarts _restarts = new();
    Thread? _thread;
    IntPtr _process; // KosBar.exe, from its start until Forget
    int _pid;
    bool _handed, _sampled, _cpuDrawing; // _cpuDrawing: the choice KosBar.exe was started with
    string? _gaveUp;
    volatile string _state = Txt.Off;

    /// <param name="readings">GPU load, GPU and CPU temperature (-1 unknown), read only while the widget shows them.</param>
    /// <param name="sampling">Opens (true) or closes the sensors behind <paramref name="readings"/>.</param>
    /// <param name="gameOff">True while gamemode is on with <see cref="GamemodeSystemSettings.BarOff"/>: the widget is closed until it is false again.</param>
    public BarHost(Func<(int GpuLoad, int GpuTemp, int CpuTemp)> readings, Action<bool> sampling, Func<bool> gameOff) =>
        (_readings, _sampling, _gameOff) = (readings, sampling, gameOff);

    /// <summary>Off, on, starting, or why it gave up, in the user's language (the status window's line).</summary>
    public string State => _state;
    /// <summary>KosBar.exe's process; 0 while it doesn't run.</summary>
    public int Pid => _pid;

    public void Start()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "KOS Bar", Priority = System.Threading.ThreadPriority.BelowNormal };
        _thread.Start();
    }

    void Loop()
    {
        using var own = TaskMeter.Own(EngineTask.Bar);
        var channel = new Lazy<BarChannel>(() => new BarChannel(), LazyThreadSafetyMode.PublicationOnly); // a failed section is tried again, not cached
        do
        {
            try { Tick(channel); }
            catch (Exception ex) { Log.Warn($"KOS Bar: {ex.Message}"); }
        } while (!_stop.WaitOne(1000));
        Close();
        if (_sampled) _sampling(false);
        if (channel.IsValueCreated) channel.Value.Dispose();
    }

    void Tick(Lazy<BarChannel> channel)
    {
        var (enabled, parts, cpuDrawing) = Settings();
        var wanted = Wanted(enabled, _gameOff());
        if (wanted != Want.Run)
        {
            if (_process != IntPtr.Zero) { Close(); Log.Info(wanted == Want.Off ? "KOS Bar: turned off, its window closed." : "KOS Bar: closed while gamemode is on."); }
            (_gaveUp, _state) = Stopped(wanted, _gaveUp, _restarts);
            if (_sampled) { _sampling(false); _sampled = false; }
            return;
        }
        if (_gaveUp is not null) { _state = _gaveUp; return; }
        if (_process != IntPtr.Zero && Redraws(_cpuDrawing, cpuDrawing, _restarts))
        {
            Close(); // KosBar picks its render target once, and the GPU's keeps the driver loaded: only a new process changes it
            Log.Info($"KOS Bar: started again to draw with the {(cpuDrawing ? "processor" : "GPU")}.");
        }
        if (_process != IntPtr.Zero && UserLaunch.WaitForSingleObject(_process, 0) == 0)
        {
            UserLaunch.GetExitCodeProcess(_process, out var code);
            Log.Warn($"KOS Bar: KosBar.exe ended (exit {code}).");
            Forget();
            _restarts.Ended(DateTime.UtcNow);
        }
        else if (_process != IntPtr.Zero && _restarts.Hung(BarChannel.Hung(_pid)))
        {
            Log.Warn("KOS Bar: KosBar.exe stopped answering; ended so the taskbar doesn't wait on it.");
            UserLaunch.TerminateProcess(_process, 1);
            UserLaunch.WaitForSingleObject(_process, 2000); // gone before the next one starts (it allows one copy)
            Forget();
            _restarts.Ended(DateTime.UtcNow);
        }
        if (_process == IntPtr.Zero)
        {
            if (!Launch()) return;
            _cpuDrawing = cpuDrawing;
        }
        if (!_handed && (_handed = channel.Value.HandTo(_process, _pid))) Log.Info("KOS Bar: its readings channel handed to KosBar.exe.");
        _state = _handed ? Txt.On : Txt.BarStarting;
        var wantsReadings = (parts & (PartGpu | PartTemperatures)) != 0;
        if (wantsReadings != _sampled) { using (TaskMeter.Measure(EngineTask.Bar, always: true)) _sampling(wantsReadings); _sampled = wantsReadings; }
        var (gpu, gpuTemp, cpuTemp) = wantsReadings ? _readings() : (-1, -1, -1);
        channel.Value.Write((ulong)Environment.TickCount64, gpu, gpuTemp, cpuTemp, Batteries(PeripheralBatteryMonitor.Devices));
    }

    bool Launch()
    {
        var exe = ExePath;
        if (!File.Exists(exe)) return GiveUp(Txt.BarExeMissing);
        // The engine is elevated: only a file SYSTEM or Administrators own (KOS\engine in Program Files), even though it starts it with Explorer's token (unelevated while UAC is on).
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) return GiveUp(owner);
        if (UserLaunch.ShellSession() is null) { _state = Txt.BarWaitingDesktop; return false; } // no Explorer yet: no taskbar, no user
        // A KosBar this engine didn't start (left by an engine that crashed) holds the one-copy lock and has no channel: asked to close first.
        if (BarChannel.AskOthersToClose() is > 0 and var others) { Log.Info($"KOS Bar: asked {others} KosBar window(s) it didn't start to close."); _state = Txt.BarStarting; return false; }
        switch (_restarts.Start(DateTime.UtcNow))
        {
            case BarRestarts.Next.Wait: _state = Txt.BarStarting; return false;
            case BarRestarts.Next.GiveUp: return GiveUp(Txt.BarKeptClosing);
        }
        var startup = new UserLaunch.StartupInfoEx();
        var (process, thread, pid) = StartBar(exe, ref startup);
        BarChannel.CloseHandle(thread);
        (_process, _pid, _handed) = (process, pid, false);
        Log.Info($"KOS Bar: KosBar.exe started (pid {pid}).");
        return true;
    }

    /// <summary>
    /// KosBar.exe as the engine starts it: at Explorer's own level, not a lowered one (with UAC off Explorer is an administrator's, and a
    /// KosBar under it gets no window on the taskbar).
    /// </summary>
    internal static (IntPtr Process, IntPtr Thread, int Pid) StartBar(string exe, ref UserLaunch.StartupInfoEx startup) =>
        UserLaunch.CreateAsShell(exe, $"\"{exe}\"", 0, Path.GetDirectoryName(exe), ref startup);

    bool GiveUp(string why)
    {
        _gaveUp = _state = why;
        Log.Warn($"KOS Bar: {why}");
        return false;
    }

    /// <summary>Its window closes (KosBar ends on WM_CLOSE); still there after 3 s, it is ended.</summary>
    void Close()
    {
        if (_process == IntPtr.Zero) return;
        try
        {
            if (UserLaunch.WaitForSingleObject(_process, 0) != 0)
            {
                BarChannel.AskToClose(_pid); // WM_CLOSE to its KosBar.Host window
                if (UserLaunch.WaitForSingleObject(_process, 3000) != 0 && !UserLaunch.TerminateProcess(_process, 1))
                    Log.Warn("KOS Bar: ending KosBar.exe failed.");
            }
        }
        finally { Forget(); }
    }

    void Forget()
    {
        BarChannel.CloseHandle(_process);
        (_process, _pid, _handed) = (IntPtr.Zero, 0, false);
    }

    /// <summary>The switch, the parts shown and the drawing choice, as the toolbox wrote them.</summary>
    static (bool Enabled, uint Parts, bool CpuDrawing) Settings()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return (Enabled(key?.GetValue("Enabled")), Parts(key?.GetValue("Parts")), Enabled(key?.GetValue("CpuDrawing")));
    }


    internal static bool Enabled(object? value) => value is int i && i == 1;

    /// <summary>KOS Bar is on with its batteries part: a device on it counts as shown (its battery notices stay). The switch alone
    /// decides: while the widget is closed for gamemode the notices stay too.</summary>
    internal static bool ShowsBatteries(bool enabled, uint parts) => enabled && (parts & PartBatteries) != 0;

    internal static bool ShowsBatteries()
    {
        var (enabled, parts, _) = Settings();
        return ShowsBatteries(enabled, parts);
    }

    /// <summary>The batteries the block carries: the devices chosen for KOS Bar.</summary>
    internal static List<BarChannel.Battery> Batteries(IEnumerable<PeripheralBatteryMonitor.TrayDevice> devices) => devices.Where(d => d.OnBar).Select(From).ToList();

    internal enum Want { Run, Off, Game }

    /// <summary>Whether KosBar runs: turned on and not closed for gamemode. Turned off wins (its state says Off).</summary>
    internal static Want Wanted(bool enabled, bool gameOff) => !enabled ? Want.Off : gameOff ? Want.Game : Want.Run;

    /// <summary>
    /// KosBar closed on purpose (turned off, or for a game): the starts are forgotten, so a game every few minutes never makes it give
    /// up. Turned off also forgets that it gave up (off and on tries again); a game keeps it. Returns what it gave up on and the state line.
    /// </summary>
    internal static (string? GaveUp, string State) Stopped(Want wanted, string? gaveUp, BarRestarts restarts)
    {
        restarts.Off();
        return wanted == Want.Off ? (null, Txt.Off) : (gaveUp, gaveUp ?? Txt.BarOffInGame);
    }

    /// <summary>The user changed how KosBar draws: it is started again. Closed on purpose, so the starts are forgotten: changing it back
    /// and forth never makes it give up.</summary>
    internal static bool Redraws(bool drawn, bool wanted, BarRestarts restarts)
    {
        if (drawn == wanted) return false;
        restarts.Off();
        return true;
    }

    /// <summary>The toolbox's own reading (it writes the value), so the two can't drift apart.</summary>
    internal static uint Parts(object? value) => (uint)KosToolbox.Core.Settings.BarPartSetting.Parts(value);

    /// <summary>A tray battery as the block carries it: low at the tray icon's level (15 %) unless it charges.</summary>
    internal static BarChannel.Battery From(PeripheralBatteryMonitor.TrayDevice d) =>
        new(d.Id, d.Percent, d.Charging, false, !d.Charging && d.Percent <= TrayLow, d.Glyph, TrayLow, d.Name);

    const int TrayLow = 15;

    public void Dispose()
    {
        _stop.Set();
        _thread?.Join(5000);
    }
}

/// <summary>
/// When KosBar starts again (pure; BarHost acts on it): after it ended, a growing wait (<see cref="Backoff"/>); at most KOS Start's
/// limit of starts (3 in 10 minutes), then give up; ended as hung only at the second "not answering" in a row (a slow Explorer, at logon
/// or while it restarts, can make it miss one); turned off: all forgotten, so off and on starts it at once.
/// </summary>
internal sealed class BarRestarts
{
    internal enum Next { Now, Wait, GiveUp }

    readonly List<DateTime> _starts = new();
    DateTime _notBefore;
    int _hung;

    /// <summary>The wait before starting KosBar again after it ended, growing with the starts in KOS Start's window: 2 s, 4 s, then at most 32 s.</summary>
    internal static TimeSpan Backoff(int recentStarts) => TimeSpan.FromSeconds(1 << Math.Clamp(recentStarts, 0, 5));

    public Next Start(DateTime now)
    {
        if (now < _notBefore) return Next.Wait;
        if (!StartHost.MayStart(_starts, now)) return Next.GiveUp;
        _starts.Add(now);
        _hung = 0;
        return Next.Now;
    }

    public void Ended(DateTime now) => (_notBefore, _hung) = (now + Backoff(_starts.Count), 0);

    /// <summary>One reading of whether KosBar answered; true when it should be ended now.</summary>
    public bool Hung(bool notAnswering) => (_hung = notAnswering ? _hung + 1 : 0) >= 2;

    public void Off()
    {
        _starts.Clear();
        (_notBefore, _hung) = (default, 0);
    }
}
