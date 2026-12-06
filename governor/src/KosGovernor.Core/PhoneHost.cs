using System.Net;
using System.Runtime.InteropServices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Phone;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// The engine side of the phone API: the readings (CPU, memory, the first NVIDIA card through NVAPI, the CPU temperature through PawnIO
/// when installed, the game's frame rate from RTSS when it runs) and the two actions. Sensors are opened only while a phone is connected.
/// </summary>
internal sealed class EnginePhoneHost(Engine engine, Action poke) : IPhoneHost
{
    readonly SystemLoad _load = new();
    string? _gpuBus;
    long _gpuLookedMs = long.MinValue;
    CpuSensors? _cpu;

    public void Sampling(bool on)
    {
        if (on)
        {
            _load.CpuPercent(); // baseline
            if (PawnIo.InstallFolder is not null)
                try { _cpu = CpuSensors.Open(); }
                catch (Exception ex) { Log.Warn($"Phone API: no CPU temperature ({ex.Message})."); }
            return;
        }
        _cpu?.Dispose();
        _cpu = null;
    }

    public PhoneSnapshot Read()
    {
        var m = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        var memory = Native.GlobalMemoryStatusEx(ref m);
        var gpu = Gpu();
        int cpuTemp = -1;
        try { if (_cpu?.Read().TemperatureC is { } t) cpuTemp = (int)Math.Round(t); }
        catch (Exception ex) { Log.Warn($"Phone API: reading the CPU temperature failed ({ex.Message})."); _cpu?.Dispose(); _cpu = null; }
        var (game, fps, hung) = Foreground();
        var config = engine.Config;
        return new PhoneSnapshot(
            Cpu: (int)Math.Round(_load.CpuPercent()), CpuTemp: cpuTemp,
            Gpu: gpu?.GpuLoad is { } load ? (int)load : -1, GpuTemp: gpu?.TemperatureC is { } gt ? (int)gt : -1,
            RamUsedMb: memory ? (int)((m.TotalPhys - m.AvailPhys) >> 20) : -1, RamTotalMb: memory ? (int)(m.TotalPhys >> 20) : -1,
            Fps: fps, Gamemode: engine.Gamemode, Profile: config.ActiveProfile,
            Profiles: config.Profiles.Select(p => p.Name).ToArray(), Game: engine.GamemodeGame ?? game, Hung: hung);
    }

    GpuSensors? Gpu()
    {
        if (_gpuBus is null)
        {
            if (Environment.TickCount64 - _gpuLookedMs < 60_000) return null; // no NVIDIA card: looked again once a minute
            _gpuLookedMs = Environment.TickCount64;
            try { _gpuBus = GpuTuner.FirstLight()?.BusId; }
            catch (Exception ex) { Log.Warn($"Phone API: no GPU readings ({ex.Message})."); }
            if (_gpuBus is null) return null;
        }
        try { return GpuTuner.ReadSensorsLight(_gpuBus); }
        catch (Exception ex) { Log.Warn($"Phone API: reading the GPU failed ({ex.Message})."); _gpuBus = null; return null; }
    }

    /// <summary>The game in front (a listed game), its frame rate from RTSS (-1 unknown), and whether Windows says its window stopped responding.</summary>
    (string Game, int Fps, bool Hung) Foreground()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var pid) == 0 || pid == 0) return ("", -1, false);
        var name = ProcessControl.ImagePath(pid) is { } path ? Path.GetFileName(path) : null;
        if (name is null || !engine.IsGame(name)) return ("", -1, false);
        return (engine.GameLabel(name), Rtss.Framerate(pid) ?? -1, IsHungAppWindow(window));
    }

    public void SetGamemode(bool on)
    {
        engine.RequestGamemode(on);
        poke();
    }

    public string? SetProfile(int index) => ConfigStore.SetActiveProfile(index);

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
        if (_server is not null && _port == state.Port) { _server.Revoked(state); return; }
        Stop();
        try
        {
            var cert = PhoneApi.LoadCertificate();
            try { _server = new PhoneServer(new EnginePhoneHost(engine, Poke), new PhoneFileStore(), cert, state.Port, EnginePhoneHost.Allowed); }
            catch { cert.Dispose(); throw; }
            (_port, _cert) = (state.Port, cert);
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
