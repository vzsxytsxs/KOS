using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// The taskbar widget (shell\bar\KosBar.exe), off by default: while <c>HKCU\Software\TheKOS\Bar</c> <c>Enabled</c> = 1 the engine keeps
/// it running as the signed-in user without administrator rights (<see cref="UserLaunch.CreateUnelevated(string,string,uint,string?,ref UserLaunch.StartupInfoEx)"/>), hands it the
/// <see cref="BarChannel"/> section once its window is up, and writes the block once a second (GPU load and temperatures only when the
/// widget shows them, the batteries the tray already reads). It restarts it when it ends, at most as often as KOS Start's limit allows,
/// then gives up with the reason in <see cref="State"/> until the switch is turned off and on. Turned off: its window is asked to close.
/// KosBar is followed by the process handle kept since it was started (never by its pid alone, which Windows could give another program
/// once it ended). Its window is a child of the taskbar, so a KosBar that stops answering is ended: the taskbar would wait on it.
/// </summary>
internal sealed class BarHost : IDisposable
{
    const string Key = @"Software\TheKOS\Bar";
    internal const uint PartGpu = 8, PartTemperatures = 16, DefaultParts = 1 | 2 | 4 | 32; // BarCore.h's Parts
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosBar.exe");

    readonly Func<(int GpuLoad, int GpuTemp, int CpuTemp)> _readings;
    readonly Action<bool> _sampling;
    readonly ManualResetEvent _stop = new(false);
    readonly List<DateTime> _starts = new();
    Thread? _thread;
    IntPtr _process; // KosBar.exe, from its start until Forget
    int _pid;
    DateTime _notBefore; // after KosBar ended: the next start waits (Backoff)
    int _hungTicks; // a slow Explorer (logon, its restart) can make KosBar look hung once: ended at the second reading in a row
    bool _handed, _sampled;
    string? _gaveUp;
    volatile string _state = Txt.Off; // the strings below: TODO Txt (phase 19, with the toolbox page of item 12)

    /// <param name="readings">GPU load, GPU and CPU temperature (-1 unknown), read only while the widget shows them.</param>
    /// <param name="sampling">Opens (true) or closes the sensors behind <paramref name="readings"/>.</param>
    public BarHost(Func<(int GpuLoad, int GpuTemp, int CpuTemp)> readings, Action<bool> sampling) => (_readings, _sampling) = (readings, sampling);

    /// <summary>"Off", "On", "Starting", or why it gave up (the status window's line, later the toolbox's).</summary>
    public string State => _state;

    public void Start()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "KOS Bar", Priority = System.Threading.ThreadPriority.BelowNormal };
        _thread.Start();
    }

    void Loop()
    {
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
        var (enabled, parts) = Settings();
        if (!enabled)
        {
            if (_process != IntPtr.Zero) { Close(); Log.Info("KOS Bar: turned off, its window closed."); }
            (_gaveUp, _notBefore) = (null, default); // turned off and on: tried again at once, with a fresh count of starts
            _starts.Clear();
            if (_sampled) { _sampling(false); _sampled = false; }
            _state = Txt.Off;
            return;
        }
        if (_gaveUp is not null) { _state = _gaveUp; return; }
        if (_process != IntPtr.Zero && UserLaunch.WaitForSingleObject(_process, 0) == 0)
        {
            UserLaunch.GetExitCodeProcess(_process, out var code);
            Log.Warn($"KOS Bar: KosBar.exe ended (exit {code}).");
            Forget();
            _notBefore = DateTime.UtcNow + Backoff(_starts.Count);
        }
        else if (_process != IntPtr.Zero && (_hungTicks = BarChannel.Hung(_pid) ? _hungTicks + 1 : 0) >= 2)
        {
            Log.Warn("KOS Bar: KosBar.exe stopped answering; ended so the taskbar doesn't wait on it.");
            UserLaunch.TerminateProcess(_process, 1);
            UserLaunch.WaitForSingleObject(_process, 2000); // gone before the next one starts (it allows one copy)
            Forget();
            _notBefore = DateTime.UtcNow + Backoff(_starts.Count);
        }
        if (_process == IntPtr.Zero && !Launch()) return;
        if (!_handed && (_handed = channel.Value.HandTo(_process, _pid))) Log.Info("KOS Bar: its readings channel handed to KosBar.exe.");
        _state = _handed ? "On" : "Starting";
        var wantsReadings = (parts & (PartGpu | PartTemperatures)) != 0;
        if (wantsReadings != _sampled) { _sampling(wantsReadings); _sampled = wantsReadings; }
        var (gpu, gpuTemp, cpuTemp) = wantsReadings ? _readings() : (-1, -1, -1);
        channel.Value.Write((ulong)Environment.TickCount64, gpu, gpuTemp, cpuTemp, PeripheralBatteryMonitor.Devices.Select(From).ToList());
    }

    bool Launch()
    {
        var exe = ExePath;
        if (!File.Exists(exe)) return GiveUp("KosBar.exe isn't beside the engine.");
        // The engine is elevated: only a file SYSTEM or Administrators own (KOS\engine in Program Files), even though it starts it unelevated.
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) return GiveUp(owner);
        if (UserLaunch.ShellSession() is null) { _state = "Waiting for the desktop"; return false; } // no Explorer yet: no taskbar, no user
        // A KosBar this engine didn't start (left by an engine that crashed) holds the one-copy lock and has no channel: asked to close first.
        if (BarChannel.AskOthersToClose() is > 0 and var others) { Log.Info($"KOS Bar: asked {others} KosBar window(s) it didn't start to close."); _state = "Starting"; return false; }
        if (DateTime.UtcNow < _notBefore) { _state = "Starting"; return false; }
        if (!StartHost.MayStart(_starts, DateTime.UtcNow)) return GiveUp("KosBar.exe kept closing; turn the widget off and on to try again.");
        _starts.Add(DateTime.UtcNow);
        var startup = new UserLaunch.StartupInfoEx();
        var (process, thread, pid) = UserLaunch.CreateUnelevated(exe, $"\"{exe}\"", 0, Path.GetDirectoryName(exe), ref startup);
        BarChannel.CloseHandle(thread);
        (_process, _pid, _handed) = (process, pid, false);
        Log.Info($"KOS Bar: KosBar.exe started (pid {pid}).");
        return true;
    }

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
        (_process, _pid, _handed, _hungTicks) = (IntPtr.Zero, 0, false, 0);
    }

    /// <summary>The switch and the parts shown, as the toolbox wrote them.</summary>
    static (bool Enabled, uint Parts) Settings()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return (Enabled(key?.GetValue("Enabled")), Parts(key?.GetValue("Parts")));
    }

    /// <summary>The wait before starting KosBar again after it ended, growing with the starts in KOS Start's window: 2 s, 4 s, then at most 32 s.</summary>
    internal static TimeSpan Backoff(int recentStarts) => TimeSpan.FromSeconds(1 << Math.Clamp(recentStarts, 0, 5));

    internal static bool Enabled(object? value) => value is int i && i == 1;

    internal static uint Parts(object? value) => value is int i && i is >= 0 and <= 63 ? (uint)i : DefaultParts;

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
