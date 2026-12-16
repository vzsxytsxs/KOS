using System.Net;
using System.Runtime.InteropServices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Phone;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// The engine side of the phone API: the readings (CPU, memory, the GPU load from Windows' GPU engine counter on any card, the first
/// NVIDIA card's temperature through NVAPI, the CPU temperature through PawnIO
/// when installed, the game's frame rate from RTSS when it runs) and the two actions. Sensors are opened only while a phone is connected.
/// </summary>
internal sealed partial class EnginePhoneHost(Engine engine, Action poke, Func<ScreenshotSettings> screenshots) : IPhoneHost
{
    readonly SystemLoad _load = new();
    string? _gpuBus;
    long? _gpuLookedMs; // null: never looked (a long.MinValue start overflowed and the card was never looked for)
    CpuSensors? _cpu;
    GpuEngineLoad? _gpuLoad;

    public void Sampling(bool on)
    {
        if (on)
        {
            _load.CpuPercent(); // baseline
            if (PawnIo.InstallFolder is not null)
                try { _cpu = CpuSensors.Open(); }
                catch (Exception ex) { Log.Warn($"Phone API: no CPU temperature ({ex.Message})."); }
            try { _gpuLoad = new GpuEngineLoad(); }
            catch (Exception ex) { Log.Warn($"Phone API: no GPU load from Windows' counter ({ex.Message})."); }
            return;
        }
        _cpu?.Dispose();
        _cpu = null;
        _gpuLoad?.Dispose();
        _gpuLoad = null;
    }

    /// <summary>The GPU's load: Windows' GPU engine counter (any vendor, Task Manager's number), else NVAPI's on an NVIDIA card; -1 unknown.</summary>
    internal static int GpuPercent(int? counter, uint? nvidia) => counter ?? (nvidia is { } n ? (int)Math.Min(n, 100) : -1);

    public PhoneSnapshot Read() => Read(GetForegroundWindow());

    /// <summary>The readings with <paramref name="window"/> as the window in front (the quick panel reads the game it opened over).</summary>
    internal PhoneSnapshot Read(IntPtr window)
    {
        var m = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        var memory = Native.GlobalMemoryStatusEx(ref m);
        var gpu = Gpu();
        int cpuTemp = -1;
        try { if (_cpu?.Read().TemperatureC is { } t) cpuTemp = (int)Math.Round(t); }
        catch (Exception ex) { Log.Warn($"Phone API: reading the CPU temperature failed ({ex.Message})."); _cpu?.Dispose(); _cpu = null; }
        var (game, (fps, frameTimeUs), hung) = Foreground(window);
        var config = engine.Config;
        static int Mb(ulong? bytes) => bytes is { } b ? (int)Math.Min(b >> 20, int.MaxValue) : -1;
        return new PhoneSnapshot(
            Cpu: (int)Math.Round(_load.CpuPercent()), CpuTemp: cpuTemp,
            Gpu: GpuPercent(ReadGpuCounter(), gpu?.GpuLoad), GpuTemp: gpu?.TemperatureC is { } gt ? (int)gt : -1,
            RamUsedMb: memory ? (int)((m.TotalPhys - m.AvailPhys) >> 20) : -1, RamTotalMb: memory ? (int)(m.TotalPhys >> 20) : -1,
            Fps: fps, Gamemode: engine.Gamemode, Profile: config.ActiveProfile,
            Profiles: config.Profiles.Select(p => p.Name).ToArray(), Game: engine.GamemodeGame ?? game, Hung: hung, Running: [],
            Director: PhoneDirector.From(engine.Gamemode ? engine.LastDirector : null), Options: PhoneOptions.Read(config), Held: PhoneOptions.Held(config, engine.EffectiveSystem),
            FrameTimeUs: frameTimeUs, VramUsedMb: Mb(gpu?.VramUsed), VramTotalMb: Mb(gpu?.VramTotal), GpuClockMhz: gpu?.GraphicsMhz is { } mhz ? (int)mhz : -1, GameProfile: engine.GameProfile ?? "",
            GameId: engine.GamemodeLibraryId is { } libraryId ? PhoneId(libraryId) : "", Replay: ReplayHost.Current?.Recording == true);
    }

    int? ReadGpuCounter()
    {
        try { return _gpuLoad?.Read(); }
        catch (Exception ex) { Log.Warn($"Phone API: reading the GPU engine counter failed ({ex.Message})."); _gpuLoad?.Dispose(); _gpuLoad = null; return null; }
    }

    /// <summary>The first NVIDIA card's sensors through NVAPI (temperature; the load when Windows' counter has none); null on other cards.</summary>
    GpuSensors? Gpu()
    {
        if (_gpuBus is null)
        {
            if (!LookAgain(_gpuLookedMs, Environment.TickCount64)) return null; // no NVIDIA card: looked again once a minute
            _gpuLookedMs = Environment.TickCount64;
            try { _gpuBus = GpuTuner.FirstLight()?.BusId; }
            catch (Exception ex) { Log.Warn($"Phone API: no GPU readings ({ex.Message})."); }
            if (_gpuBus is null) return null;
        }
        try { return GpuTuner.ReadSensorsLight(_gpuBus); }
        catch (Exception ex) { Log.Warn($"Phone API: reading the GPU failed ({ex.Message})."); _gpuBus = null; return null; }
    }

    /// <summary>Whether to look for the NVIDIA card now: never looked, or the last look was a minute ago or more.</summary>
    internal static bool LookAgain(long? lastMs, long nowMs) => lastMs is not { } last || nowMs - last >= 60_000;

    /// <summary>The game in front (a listed game), its frame rate and last frame time from RTSS (-1 unknown), and whether Windows says its
    /// window stopped responding.</summary>
    (string Game, (int Fps, int FrameTimeUs) Frames, bool Hung) Foreground(IntPtr window)
    {
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var pid) == 0 || pid == 0) return ("", (-1, -1), false);
        var name = ProcessControl.ImagePath(pid) is { } path ? Path.GetFileName(path) : null;
        if (name is null || !engine.IsGame(name)) return ("", (-1, -1), false);
        return (engine.GameLabel(name), Rtss.Frames(pid), IsHungAppWindow(window));
    }

    public string? SaveClip() => ReplayHost.Current is { } replay ? replay.Save() : "replay-off"; // Save's null means saved: "?." with "??" would turn it into replay-off

    public void SetGamemode(bool on)
    {
        engine.RequestGamemode(on);
        poke();
    }

    public string? SetProfile(int index) => ConfigStore.SetActiveProfile(index);

    public string[] Running(IReadOnlyList<DeckButton> deck) => PhoneDeckHost.Running(deck);

    public string? Press(DeckButton button, bool hold) => PhoneDeckHost.Press(button, hold);

    public string? SetOption(string key, int value) => PhoneOptions.Set(key, value);

    public PhonePeripheral[] Peripherals() => PhonePeripheralHost.List();

    public string? SetPeripheral(string id, string setting, int value, int? color, out PhonePeripheral? now) => PhonePeripheralHost.Set(id, setting, value, color, out now);

    public IPhoneTerminal OpenTerminal(Action<string> output, Action<string> ended) => new PhoneTerminalProcess(output, ended);

    /// <summary>A standard account, an administrator's at UAC's "Always notify", or any with UAC off: docs/phone-api.md, Terminal.</summary>
    public string? TerminalBlocked() => PhoneTerminal.AccountProblem(PhoneTerminal.ReadAccount());

    public void Record(string deviceName, string deviceId, string what) => PhoneTerminal.Record(deviceName, deviceId, what, DateTime.UtcNow);

    /// <summary>Who may connect: this PC (loopback) and its local networks as they are now.</summary>
    public static bool Allowed(IPAddress remote) => PhoneApi.Allowed(remote, PhoneApi.LocalSubnets());

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
}

/// <summary>
/// Starts and stops the phone API as its saved state says, at the engine's start and when the toolbox signals a change (the engine's
/// reload event). No state file, or "off": no server, no socket, no thread.
/// </summary>
internal sealed class PhoneApiRunner(Engine engine) : IDisposable
{
    PhoneServer? _server;
    int _port;

    public bool On => _server is not null;
    public int Clients => _server?.Clients ?? 0;

    public void Poke() => _server?.Poke();

    /// <summary>Gamemode ended: the session's summary to the phones connected now.</summary>
    public void Session(KosToolbox.Core.SystemInfo.GamemodeSession report, (string Game, GameSessionSummary Summary)? game) => _server?.Session(SessionMessage(report, game));

    internal static PhoneMessage SessionMessage(KosToolbox.Core.SystemInfo.GamemodeSession report, (string Game, GameSessionSummary Summary)? game)
    {
        var s = game?.Summary;
        return new PhoneMessage
        {
            T = "session", Game = game?.Game ?? report.Game ?? "", Minutes = s?.Minutes ?? (int)Math.Round((report.End - report.Start).TotalMinutes),
            Fps = s?.Fps is { } fps ? (int)Math.Round(fps) : -1, Low1 = s?.Low1 is { } low ? (int)Math.Round(low) : -1,
            CpuTemp = s?.CpuTemp ?? -1, GpuTemp = s?.GpuTemp ?? -1, Summary = report.Summary,
        };
    }

    public void Sync()
    {
        PhoneApiState? state = null;
        if (File.Exists(PhoneApi.StatePath))
            try { state = PhoneApi.Load(); }
            catch (Exception ex) { Log.Error("Phone API: its state can't be read; it stays off", ex); }
        if (state is not { Enabled: true })
        {
            if (_server is null) return;
            Stop();
            Log.Info("Phone API off.");
            return;
        }
        if (_server is not null && _port == state.Port) { _server.Update(state); return; }
        Stop();
        try
        {
            var cert = PhoneApi.LoadCertificate();
            try { _server = new PhoneServer(new EnginePhoneHost(engine, Poke, () => engine.Config.Screenshots ?? new()), new PhoneFileStore(), cert, state.Port, EnginePhoneHost.Allowed); }
            catch { cert.Dispose(); throw; }
            (_port, _cert) = (state.Port, cert);
            _server.Update(state);
            Log.Info($"Phone API on: TCP {state.Port}, {state.Devices.Count} paired phone(s).");
        }
        catch (Exception ex) { Log.Error($"Phone API: it couldn't start on TCP {state.Port}", ex); }
    }

    System.Security.Cryptography.X509Certificates.X509Certificate2? _cert;

    void Stop()
    {
        _server?.Dispose();
        _server = null;
        _cert?.Dispose(); // its private key leaves the machine key store
        _cert = null;
    }

    public void Dispose() => Stop();
}
