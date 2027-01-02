using System.Net;
using System.Security.Cryptography.X509Certificates;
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
        try { _cpu?.Dispose(); }
        finally // one that fails to close doesn't leave the other open
        {
            _cpu = null;
            _gpuLoad?.Dispose();
            _gpuLoad = null;
        }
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
            GameId: engine.GamemodeLibraryId is { } libraryId ? PhoneId(libraryId) : "", Replay: ReplayHost.Current?.Recording == true,
            Typing: CouchTyping.Shared.Open, TypingLabel: CouchTyping.Shared.Open ? KosToolbox.Core.Text.Txt.CouchSearchLabel : "");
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

    public string? Type(string text, bool enter) => CouchTyping.Shared.Offer(text, enter);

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
/// <summary>
/// "… is calling" while the panel isn't on screen: the engine's own notice (<see cref="NoticePopup"/>), held over a full-screen game as the
/// others are, gone when the phone stops ringing. Any thread.
/// </summary>
internal sealed class PhoneCallNotice(Action<Notice> show, Action<string> end)
{
    readonly object _lock = new();
    volatile string _id = "";
    string? _title;

    public void Look(PanelCall? call, bool panelOpen)
    {
        lock (_lock)
        {
            var id = call?.Id ?? "";
            if (id == _id) return;
            _id = id;
            if (_title is { } title) { end(title); _title = null; }
            if (call is null || panelOpen) return;
            _title = KosToolbox.Core.Text.Txt.EngPhoneCall(call.Name);
            show(new Notice(_title, KosToolbox.Core.Text.Txt.EngPhoneCallText, false, StillValid: () => _id == id, Important: true, Private: true));
        }
    }
}

internal sealed class PhoneApiRunner(Engine engine, Action<Notice>? notice = null, Action<string>? endNotice = null) : IDisposable
{
    PhoneServer? _server;
    int _port;

    public bool On => _server is not null;
    public int Clients => _server?.Clients ?? 0;

    public void Poke() { _server?.Poke(); _panel?.Poke(); }

    PhonePanelHost? _panel;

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

    /// <summary>What the saved state asks to be open: the app's port, the web page's port, the profile's port (with its file name).</summary>
    internal readonly record struct Wanted(bool App, bool Web, string? Profile, bool Panel = false);

    /// <summary>
    /// The web page only when its own switch (Beta, off by default) is on; the profile only while the toolbox's screen offers it and the page is on.
    /// </summary>
    internal static Wanted Wants(PhoneApiState? state, DateTime now)
    {
        if (state is null) return default;
        var web = state.WebEnabled;
        return new Wanted(state.Enabled, web, web && state.ProfilePath is { } p && now < state.ProfileUntilUtc ? p : null, state.Enabled && state.PanelEnabled); // the panel is the app's: with the app's port closed there is none
    }

    public void Sync()
    {
        PhoneApiState? state = null;
        if (File.Exists(PhoneApi.StatePath))
            try { state = PhoneApi.Load(); }
            catch (Exception ex) { Log.Error("Phone API: its state can't be read; it stays off", ex); }
        var wanted = Wants(state, DateTime.UtcNow);
        SyncProfile(state, wanted.Profile);
        if (!wanted.App && !wanted.Web)
        {
            if (_server is null) return;
            Stop();
            Log.Info("Phone API off.");
            return;
        }
        var webFingerprint = wanted.Web && File.Exists(PhoneWeb.CertPath) ? FileHash(PhoneWeb.CertPath) : null;
        if (_server is not null && _port == (wanted.App ? state!.Port : 0) && _webPort == (wanted.Web ? state!.WebPort : 0) && _webFingerprint == webFingerprint)
        {
            _server.Update(state!);
            SyncPanel(wanted.Panel);
            return;
        }
        Stop();
        using var measured = TaskMeter.Measure(EngineTask.Phone, always: true); // the certificate and the listeners
        try
        {
            var cert = wanted.App ? PhoneApi.LoadCertificate() : null;
            X509Certificate2? webCert = null;
            try
            {
                PhoneWebEndpoint? web = null;
                if (wanted.Web)
                {
                    webCert = PhoneWeb.LoadCertificate();
                    var hosts = PhoneWeb.Hosts(webCert).Select(a => $"{a}:{state!.WebPort}").ToList();
                    web = new PhoneWebEndpoint(webCert, state!.WebPort, hosts);
                }
                _server = new PhoneServer(new EnginePhoneHost(engine, Poke, () => engine.Config.Screenshots ?? new()), new PhoneFileStore(), cert, state!.Port,
                    EnginePhoneHost.Allowed, web: web);
            }
            catch { cert?.Dispose(); webCert?.Dispose(); throw; }
            (_port, _webPort, _webFingerprint, _cert, _webCert) = (wanted.App ? state.Port : 0, wanted.Web ? state.WebPort : 0, webFingerprint, cert, webCert);
            if (state.PanelDevice is not null) PhoneApi.Change(s => { s.PanelDevice = null; return 0; }); // an engine that was killed left it
            _server.Update(state);
            SyncPanel(wanted.Panel);
            Log.Info($"Phone API on: {(wanted.App ? $"TCP {state.Port}" : "app port closed")}, {(wanted.Web ? $"web page on TCP {state.WebPort}" : "web page off")}, {state.Devices.Count} paired phone(s).");
        }
        catch (Exception ex) { Log.Error("Phone API: it couldn't start", ex); }
    }

    /// <summary>The channel to KOS Start only while the phone's panel is on: off, no pipe and no thread.</summary>
    void SyncPanel(bool wanted)
    {
        if (!wanted || _server is null) { ClosePanel(); return; }
        if (_panel is not null) return;
        _panel = new PhonePanelHost(_server, () => engine.Gamemode);
        var (server, panel) = (_server, _panel);
        _server.PanelChanged = () => { panel.Poke(); _calls.Look(((IPanelPhones)server).Current(out var _)?.Call, panel.Open); };
        _server.PanelDone = _panel.Done;
        _server.PanelTell = _panel.Tell;
        _panel.Copied = () => { if (!panel.Open) notice?.Invoke(TextCopied()); };
    }

    /// <summary>Held over a full-screen game, never dropped nor kept to the list: the clipboard isn't what the person left there.</summary>
    internal static Notice TextCopied() => new(KosToolbox.Core.Text.Txt.EngPhoneText, KosToolbox.Core.Text.Txt.EngPhoneTextCopied, false, StillValid: () => true, Important: true);

    readonly PhoneCallNotice _calls = new(notice ?? (_ => { }), endNotice ?? (_ => { }));

    void ClosePanel()
    {
        if (_server is not null) (_server.PanelChanged, _server.PanelDone, _server.PanelTell) = (null, null, null);
        _calls.Look(null, false);
        _panel?.Dispose();
        _panel = null;
    }

    static string FileHash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

    int _webPort;
    string? _webFingerprint;
    X509Certificate2? _webCert;
    PhoneProfileServer? _profile;

    /// <summary>The profile's port: opened for the file name the toolbox saved, closed when it is gone, expired, or downloaded once.</summary>
    void SyncProfile(PhoneApiState? state, string? path)
    {
        if (_profile is { } open && (open.Path != path || open.Stopped))
        {
            open.Dispose();
            if (open.Path != path) _profile = null; // a new window: a new server below; a finished one stays (not reopened for the same name)
        }
        if (path is null || _profile is not null || state is null) return;
        try
        {
            var authority = PhoneWeb.LoadAuthority() ?? throw new InvalidOperationException("The web page has no certificate.");
            var hosts = PhoneWeb.SavedHosts().Select(a => $"{a}:{state.ProfilePort}").ToList();
            var left = state.ProfileUntilUtc - DateTime.UtcNow;
            if (left > PhoneWeb.ProfileWindow) left = PhoneWeb.ProfileWindow;
            _profile = new PhoneProfileServer(PhoneWeb.Profile(authority, Environment.MachineName), path, state.ProfilePort, hosts, left, EnginePhoneHost.Allowed,
                remote => { try { PhoneApi.Change(s => { s.ProfileDownloads.Add(remote.ToString()); return 0; }); } catch (Exception ex) { Log.Error("Phone profile: the download couldn't be saved", ex); } });
            Log.Info($"Phone profile: offered on TCP {state.ProfilePort} for {left.TotalSeconds:0} s.");
        }
        catch (Exception ex) { Log.Error("Phone profile: it couldn't be offered", ex); }
    }

    X509Certificate2? _cert;

    void Stop()
    {
        ClosePanel();
        _server?.Dispose();
        _server = null;
        _cert?.Dispose(); // its private key leaves the machine key store
        _cert = null;
        _webCert?.Dispose();
        _webCert = null;
    }

    public void Dispose()
    {
        _profile?.Dispose();
        Stop();
    }
}
