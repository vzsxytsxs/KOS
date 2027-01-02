using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Phone;

namespace KosGovernor.Core;

/// <summary>
/// The engine side of the quick panel: its hotkey and window on a thread of their own (made hidden at start: a key shows it at once),
/// the data read off that thread (the phone API's readers: sound, readings, the Stream Deck, screenshots), and what its rows do. Closed,
/// it holds no sensor, timer or read: the thread waits in GetMessage. Over a game in exclusive full screen it doesn't open and says why.
/// Couch mode opens it too, as its overlay, when the controller's logo button is held over a game (<see cref="OpenByPad"/>): whether or
/// not the panel's own key is on, with the focus taken from the game and the controller's buttons as its keys (<see cref="Pad"/>).
/// </summary>
internal sealed class QuickPanelHost : IDisposable
{
    const int HotkeyPanel = 1;
    readonly Engine _engine;
    readonly EnginePhoneHost _phone;
    readonly Action<string, string, bool> _notice;
    readonly Action<bool> _gpu;
    readonly HotkeyThread _thread;
    QuickPanelWindow? _window;
    PanelData _last = new();
    IntPtr _game;
    int _reading;
    bool _sampling; // under lock (_phone)

    /// <param name="gpu">Writes the toolbox's gamemode GPU profile (true) or puts back the "off" one (false), as gamemode does.</param>
    public QuickPanelHost(Engine engine, Action<string, string, bool> notice, Action<bool> gpu)
    {
        (_engine, _notice, _gpu) = (engine, notice, gpu);
        _phone = new EnginePhoneHost(engine, () => { }, () => engine.Config.Screenshots ?? new());
        _thread = new HotkeyThread("Quick panel", EngineTask.Panel, (title, text) => notice(title, text, true), () => _window = new QuickPanelWindow(Run, Refresh, Closed));
    }

    public bool IsOpen => _window?.IsOpen == true;
    /// <summary>Open, and by the controller: the controller's buttons are the panel's until it closes.</summary>
    public bool PadOpen => _window?.ByPad == true;
    public double LastOpenMs => _window?.LastOpenMs ?? 0;
    /// <summary>The status window's line.</summary>
    public string State => _engine.Config.Panel is not { Enabled: true } ? KosToolbox.Core.Text.Txt.Off : _window is null ? KosToolbox.Core.Text.Txt.EngPanelNoWindow
        : _thread.IsRegistered(HotkeyPanel) ? KosToolbox.Core.Text.Txt.On : KosToolbox.Core.Text.Txt.EngPanelKeyTaken;
    /// <summary>On, with its window and its key.</summary>
    public bool On => _engine.Config.Panel is { Enabled: true } && _window is not null && _thread.IsRegistered(HotkeyPanel);

    /// <summary>The settings may have changed: the key registered, changed or released (any thread).</summary>
    public void Sync()
    {
        var p = _engine.Config.Panel;
        _thread.Set(HotkeyPanel, p is { Enabled: true } ? p.Hotkey : null, "quick panel", () => Toggle(byPad: false));
        // Turned off: closed, unless couch mode opened it (its overlay doesn't depend on the panel's key, and what it changes saves the settings)
        if (p is not { Enabled: true }) _thread.Post(() => { if (_window is { ByPad: false }) _window.Close(); });
    }

    /// <summary>Couch mode's hold of the logo button over a game (any thread): opens it over the window in front with the focus and the
    /// controller's hints; open already by the controller, it closes; open by its key, it opens again as the overlay.</summary>
    public void OpenByPad() => _thread.Post(() => Toggle(byPad: true));

    volatile bool _playStation;
    /// <summary>Whose signs the overlay's hints show, a PlayStation controller's or Xbox's: couch mode says so when the controller in
    /// use is another (any thread).</summary>
    public void PadSigns(bool playStation)
    {
        _playStation = playStation;
        _thread.Post(() => _window?.PadSigns(playStation));
    }

    /// <summary>Closes it (any thread).</summary>
    public void Close() => _thread.Post(() => _window?.Close());

    /// <summary>The controller's buttons, in order, while it is open by the controller (any thread).</summary>
    public void Pad(IReadOnlyList<PadKey> keys)
    {
        PadKey[] pressed = [.. keys];
        _thread.Post(() => { foreach (var key in pressed) _window?.Pad(key); });
    }

    /// <summary>The key, or the controller (panel thread): opens it over the window in front, or closes it.</summary>
    void Toggle(bool byPad)
    {
        var since = Stopwatch.StartNew();
        if (_window is null) return;
        KosToolbox.Core.Text.UiLanguage.Reload(); // the panel's texts follow a language chosen while the engine runs
        if (_window.IsOpen)
        {
            var takenOver = QuickPanelModel.OpensAgain(byPad, _window.ByPad); // open by its key, held by the controller: the overlay
            _window.Close();
            if (!takenOver) return;
        }
        var game = GetForegroundWindow();
        var path = GetWindowThreadProcessId(game, out var pid) != 0 && pid != 0 ? ProcessControl.ImagePath(pid) : null;
        var name = path is null ? "" : Path.GetFileName(path);
        var label = name.Length > 0 && _engine.IsGame(name) ? _engine.GameLabel(name) : "";
        if (QuickPanelModel.Blocked(NotificationState(), label.Length > 0 ? label : name, path is not null && FullscreenOptimizationsOff(path)) is { } why)
        {
            Log.Info($"Quick panel: not opened over {name} (exclusive full screen).");
            _notice(KosToolbox.Core.Text.Txt.PanelNoticeTitle, why, true);
            return;
        }
        _game = game;
        var p = _engine.Config.Panel;
        _last = Quick(_last);
        _window.Open(game, label.Length > 0 ? label : _engine.Gamemode ? KosToolbox.Core.Text.Txt.PanelGamemodeOnTitle : "", _last, p.Items, Animations(), p.ShowInCaptures, since, byPad, _playStation);
        Log.Info($"Quick panel: open in {_window.LastOpenMs:0.0} ms from the {(byPad ? "controller" : "key")}{(label.Length > 0 ? $", over {label}" : "")}.");
        if (byPad) ThreadPool.QueueUserWorkItem(_ => SteamNotice());
        Refresh();
    }

    /// <summary>
    /// Steam answers the logo button too, by its own setting: in a game it started, its overlay can open on the same press. Said once
    /// ever (<see cref="CouchSettings.SteamNoticed"/>), the first time the controller opens the panel while Steam's overlay program
    /// runs in the user's session (whichever game it is on for: its command line isn't read). Nothing of Steam's is read or changed.
    /// The notice shows at once: the panel only opens where Windows reports no game in exclusive full screen
    /// (<see cref="QuickPanelModel.Blocked"/>), the one state in which a notice is held back (<see cref="NoticePopup.Skip"/>).
    /// </summary>
    void SteamNotice()
    {
        try
        {
            if (!CouchLogic.SteamNotice(CouchSettings.SteamNoticed(), () => UserLaunch.ShellSession() is { } session && CouchLogic.SteamOverlay(Snapshot.Take(), session))) return;
            CouchSettings.MarkSteamNoticed();
            Log.Info("Couch mode: Steam's overlay is on for a game; said, once, that Steam answers the logo button too.");
            _notice(KosToolbox.Core.Text.Txt.CouchSteamTitle, KosToolbox.Core.Text.Txt.CouchSteamText, true); // a text to read: it stays as long as a warning does
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Warn($"Couch mode: the look for Steam's overlay failed ({ex.Message})."); }
    }

    /// <summary>The sensors close with the panel, unless it is open again by then (the controller's hold over one opened by its key
    /// closes and opens it in one go): turned off after that opening's reading began, they would be off under an open panel until its next one.</summary>
    void Closed() => ThreadPool.QueueUserWorkItem(_ =>
    {
        lock (_phone)
        {
            if (IsOpen) return;
            _phone.Sampling(false);
            _sampling = false;
        }
    });

    /// <summary>Reads everything off the panel's thread (sound and sensors can take a moment) and hands it to the window.</summary>
    void Refresh()
    {
        if (Interlocked.Exchange(ref _reading, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var data = Read();
                _thread.Post(() => { _last = data; _window?.Update(data); });
            }
            catch (Exception ex) { Log.Warn($"Quick panel: reading failed ({ex.Message})."); }
            finally { Volatile.Write(ref _reading, 0); }
        });
    }

    /// <summary>The engine's own parts, read at once (no device or file): what the panel shows before the rest comes in.</summary>
    PanelData Quick(PanelData last)
    {
        var config = _engine.Config;
        var game = _engine.GameSettings;
        return last with
        {
            Gamemode = _engine.Gamemode, Profiles = config.Profiles.Select(p => p.Name).ToArray(), Profile = config.ActiveProfile,
            FpsLimit = _engine.Current.System.RtssFrameLimit,
            FpsHeld = _engine.AntiCheatOn ? KosToolbox.Core.Text.Txt.PanelFpsHeld : game?.FpsLimit is { } own ? KosToolbox.Core.Text.Txt.PanelGameFps(own) : null,
            Recording = ReplayHost.Current?.Recording == true, ReplayState = ReplayHost.Current?.State ?? KosToolbox.Core.Text.Txt.Off,
        };
    }

    PanelData Read()
    {
        PhoneSnapshot snap;
        PhoneMessage? audio;
        lock (_phone)
        {
            if (!IsOpen) return Quick(_last); // closed meanwhile: no sensor is opened again
            if (!_sampling) { _phone.Sampling(true); _sampling = true; } // opened here, off the panel's thread: a sensor can take a moment
            snap = _phone.Read(_game);
            audio = _phone.Audio();
        }
        PanelButton[] deck = [];
        try
        {
            if (File.Exists(PhoneApi.StatePath))
                deck = PhoneApi.Load().Deck.Where(b => !b.Unconfirmed).Select(b => new PanelButton(b.Id, b.Name)).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { } // no or unreadable Stream Deck file: the panel shows no buttons
        GamemodeGpu? gpu = null;
        var applied = false;
        try { gpu = GamemodeGpu.Load(); applied = GamemodeGpu.LoadState() is not null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { } // no or unreadable GPU profile file: the GPU row says none chosen
        return Quick(new PanelData
        {
            Rtss = Rtss.State().Installed,
            Volume = audio?.Volume ?? -1, Muted = audio?.Muted == true,
            Apps = audio?.Apps?.Select(a => new PanelApp(a.Id, a.Name, a.Volume, a.Muted)).ToArray() ?? [],
            Outputs = audio?.Outputs?.Select(o => new PanelOutput(o.Id, o.Name, o.Default)).ToArray() ?? [],
            Fps = snap.Fps, Cpu = snap.Cpu, CpuTemp = snap.CpuTemp, Gpu = snap.Gpu, GpuTemp = snap.GpuTemp,
            Deck = deck, GpuOn = gpu?.On?.Name, GpuOff = gpu?.Off?.Name, GpuApplied = applied && gpu?.On is not null,
        });
    }

    /// <summary>A row's command (panel thread): run off it, then the panel reads again; a refusal becomes a notice.</summary>
    void Run(PanelCommand c)
    {
        if (c.Action == PanelAction.Screenshot)
        {
            // Closed first, so the game is in front again and the panel isn't in the picture (even when it may be captured).
            _window?.Close();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(150);
                var path = _phone.Screenshot();
                _notice(path is null ? KosToolbox.Core.Text.Txt.PanelScreenshotFailed : KosToolbox.Core.Text.Txt.PanelScreenshotSaved, path is null ? KosToolbox.Core.Text.Txt.PanelSeeLog : Path.GetFileName(path), path is null);
            });
            return;
        }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (Execute(c) is { } problem) _notice(KosToolbox.Core.Text.Txt.PanelNoticeTitle, problem, true);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error($"Quick panel: {c.Action} failed", ex); _notice(KosToolbox.Core.Text.Txt.PanelNoticeTitle, KosToolbox.Core.Text.Txt.PanelFailed(ex.Message), true); }
            Refresh();
        });
    }

    /// <summary>Does one command; null when done, else what to tell the user.</summary>
    string? Execute(PanelCommand c)
    {
        Log.Info($"Quick panel: {c.Action}{(c.Id is null ? "" : $" ({c.Id})")} {c.Value}.");
        switch (c.Action)
        {
            case PanelAction.Gamemode: _phone.SetGamemode(c.Value == 1); return null;
            case PanelAction.Profile: return _phone.SetProfile(c.Value);
            case PanelAction.FpsLimit: return SetFpsLimit(c.Value);
            case PanelAction.Volume: return Sound(_phone.SetVolume(null, c.Value));
            case PanelAction.Mute: return Sound(_phone.SetMute(null, c.Value == 1));
            case PanelAction.AppVolume: return Sound(_phone.SetVolume(c.Id, c.Value));
            case PanelAction.AppMute: return Sound(_phone.SetMute(c.Id, c.Value == 1));
            case PanelAction.Output when c.Id is not null: return Sound(_phone.SetOutput(c.Id));
            case PanelAction.Clip: ReplayHost.Current?.Save(fromKey: true); return ReplayHost.Current is null ? KosToolbox.Core.Text.Txt.PanelNoReplay : null; // its own notices
            case PanelAction.Deck:
                var button = File.Exists(PhoneApi.StatePath) ? PhoneApi.Load().Deck.FirstOrDefault(b => b.Id == c.Id && !b.Unconfirmed) : null;
                if (button is null) return KosToolbox.Core.Text.Txt.PanelDeckGone;
                return _phone.Press(button, hold: false) is { } deck ? KosToolbox.Core.Text.Txt.PanelDeckFailed(button.Name, deck) : null;
            case PanelAction.Gpu: _gpu(c.Value == 1); return null;
        }
        return null;
    }

    static string? Sound(string? error) => error is null ? null : error == "audio-unknown" ? KosToolbox.Core.Text.Txt.PanelSoundGone : KosToolbox.Core.Text.Txt.PanelSoundRefused;

    /// <summary>The gamemode frame limit of the profile gamemode uses now, saved like a change in KOS Governor (the engine applies it).</summary>
    string? SetFpsLimit(int fps)
    {
        var name = _engine.Current.Name;
        var config = ConfigStore.Load();
        var profile = config.Profiles.Find(p => p.Name == name) ?? config.Active;
        profile.System.RtssFrameLimit = fps;
        ConfigStore.Save(config);
        return null;
    }

    /// <summary>KOS's animations switch (the toolbox's settings), as KOS Start follows it; on when it can't be read.</summary>
    static bool Animations()
    {
        try
        {
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KOS", "Toolbox", "settings.json");
            if (!File.Exists(file)) return true;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return !(doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("EnableAnimations", out var a) && a.ValueKind == JsonValueKind.False);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return true; }
    }

    static int NotificationState()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 ? state : 0; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return 0; }
    }

    static bool FullscreenOptimizationsOff(string path)
    {
        try { return KosToolbox.Core.Settings.GameSettings.Read(path).FullscreenOptimizationsOff; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    public void Dispose()
    {
        _thread.Post(() => { _window?.Close(); _window?.Dispose(); _window = null; });
        _thread.Dispose();
        lock (_phone) { _phone.Sampling(false); _sampling = false; }
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
