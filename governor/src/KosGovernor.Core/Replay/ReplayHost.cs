using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// The engine side of the instant replay (governor/README.md, Instant replay). While the replay is wanted (on, and gamemode on unless it records always, and
/// not turned off for the game in front), KosReplay.exe (beside the engine) runs as the logged-in user without administrator rights
/// (<see cref="PhoneTerminalProcess.StartInJob"/>: in a job that ends it with the engine), talking through two named pipes only that user
/// may open, checked to be that process (<see cref="PhoneTerminalProcess.Accept"/>). Otherwise it doesn't run at all. Its two hotkeys
/// (save a clip, replay on or off) are registered while the replay is on. A saved clip is told by the engine's notice.
/// </summary>
internal sealed class ReplayHost : IDisposable
{
    const int HotkeySave = 1, HotkeyToggle = 2;
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "KosReplay.exe");

    readonly Func<GovernorConfig> _config;
    readonly Func<bool> _gamemode;
    readonly Func<PerGameSettings?> _game;
    readonly Func<IntPtr> _gameWindow;
    readonly Action<string, string, bool> _notice;
    readonly HotkeyThread _keys;
    readonly object _lock = new();
    readonly List<DateTime> _starts = new();
    internal Running? _running; // the tests put a pipe of their own here
    bool _starting, _disposed;
    string? _unavailable, _unavailableFor;
    DateTime? _waitingForWindow;
    volatile Func<string> _state = () => KosToolbox.Core.Text.Txt.Off; // read when shown: it follows the language

    /// <summary>The engine's one (the phone API and the quick panel reach it here); null outside the engine.</summary>
    public static ReplayHost? Current { get; internal set; }

    public ReplayHost(Func<GovernorConfig> config, Func<bool> gamemode, Func<PerGameSettings?> game, Func<IntPtr> gameWindow, Action<string, string, bool> notice)
    {
        (_config, _gamemode, _game, _gameWindow, _notice) = (config, gamemode, game, gameWindow, notice);
        _keys = new HotkeyThread("Replay keys", (title, text) => notice(title, text, true));
    }

    /// <summary>The status window's and the panel's line.</summary>
    public string State => _state();
    public bool Recording => _running is { Ready: true };
    /// <summary>The clip length in seconds (the phone saves at most one clip per length).</summary>
    public int ClipSeconds => _config().Replay.Seconds;

    /// <summary>Whether KosReplay.exe should run now (pure: the tests drive it). A game's own choice counts only while it holds gamemode.</summary>
    internal static bool Wanted(ReplaySettings s, bool gamemode, PerGameSettings? game) =>
        gamemode && game?.Replay is { } own ? own : s.Enabled && (s.When == ReplayWhen.Always || gamemode);

    /// <summary>
    /// KosReplay.exe's command line from validated settings (pure). <paramref name="screenHeight"/> sets a preset's bitrate for "native";
    /// <paramref name="window"/> is the game's window when only the game is recorded (zero: the monitor).
    /// </summary>
    internal static string Arguments(ReplaySettings s, int screenHeight, IntPtr window, string pipeIn, string pipeOut)
    {
        var height = s.Height == 0 ? screenHeight : Math.Min(s.Height, screenHeight > 0 ? screenHeight : s.Height);
        var kbps = ReplaySettings.EffectiveKbps(s.Quality, s.Kbps, height, s.Fps, s.Codec, s.Seconds);
        var b = new StringBuilder();
        b.Append(s.OnlyGame && window != IntPtr.Zero ? $"--window {(ulong)window.ToInt64()}" : "--monitor");
        b.Append(CultureInfo.InvariantCulture, $" --fps {s.Fps} --height {s.Height} --codec {s.Codec} --kbps {kbps} --seconds {s.Seconds}");
        b.Append(" --audio ").Append(s.Audio switch { ReplayAudio.None => "none", ReplayAudio.Apps => "apps", _ => "system" });
        if (s.Audio == ReplayAudio.Apps) b.Append(" --apps \"").Append(string.Join('|', s.Apps)).Append('"');
        if (s.Mic is { } mic) b.Append(" --mic \"").Append(mic).Append('"');
        b.Append(CultureInfo.InvariantCulture, $" --out-volume {s.OutVolume} --mic-volume {s.MicVolume}");
        if (s.SeparateTracks) b.Append(" --split");
        // Trailing backslashes (D:\, D:\Clips\\) are doubled: before a closing quote they would escape it (CommandLineToArgvW's rule).
        var folder = s.FolderPath;
        b.Append(" --folder \"").Append(folder).Append('\\', folder.Length - folder.TrimEnd('\\').Length).Append('"');
        b.Append(CultureInfo.InvariantCulture, $" --max-mb {(long)s.FolderLimitGb * 1024} --pipe-in {pipeIn} --pipe-out {pipeOut}");
        return b.ToString();
    }

    /// <summary>One line from KosReplay.exe: its kind (ready, saved, error, unavailable, ended, stats), its code and its text.</summary>
    internal static (string Kind, string Code, string Text) ParseLine(string line)
    {
        var space = line.IndexOf(' ');
        if (space < 0) return (line, "", "");
        var kind = line[..space];
        var rest = line[(space + 1)..];
        var tab = rest.IndexOf('\t');
        return tab < 0 ? (kind, rest, "") : (kind, rest[..tab], rest[(tab + 1)..]);
    }

    /// <summary>Starts, restarts or stops KosReplay.exe as the settings and gamemode say; the hotkeys follow (engine thread, every tick).</summary>
    public void Sync()
    {
        var config = _config();
        var s = config.Replay;
        var wanted = Wanted(s, _gamemode(), _game());
        _keys.Set(HotkeySave, s.Enabled || wanted ? s.SaveHotkey : null, "save clip", () => Save(fromKey: true));
        _keys.Set(HotkeyToggle, s.ToggleHotkey, "replay on/off", Toggle);
        lock (_lock)
        {
            var signature = Arguments(s, 0, IntPtr.Zero, "", "");
            if (_unavailable is not null && _unavailableFor != signature) _unavailable = null; // the settings changed: tried again
            if (_running is { } r && (!wanted || r.Signature != signature || r.Ended))
            {
                _running = null;
                ThreadPool.QueueUserWorkItem(_ => StopLogged(r)); // its quit and wait (a clip being written) never hold the engine's loop
            }
            if (!wanted) { _state = s.Enabled ? () => KosToolbox.Core.Text.Txt.EngReplayWaits : () => KosToolbox.Core.Text.Txt.Off; _waitingForWindow = null; return; }
            if (_running is not null || _starting) return;
            if (_unavailable is not null) { var why = _unavailable; _state = () => KosToolbox.Core.Text.Txt.EngReplayUnavailableState(why); return; }
            var window = s.OnlyGame ? _gameWindow() : IntPtr.Zero;
            if (s.OnlyGame && window == IntPtr.Zero && _gamemode())
            {
                // Gamemode turned on as the game opened: its window may come a moment later.
                _waitingForWindow ??= DateTime.UtcNow;
                if (DateTime.UtcNow - _waitingForWindow < TimeSpan.FromSeconds(10)) return;
            }
            _waitingForWindow = null;
            if (!StartHost.MayStart(_starts, DateTime.UtcNow)) { _state = () => KosToolbox.Core.Text.Txt.EngReplayStoppedOften; return; }
            _starts.Add(DateTime.UtcNow);
            _starting = true;
            _state = () => KosToolbox.Core.Text.Txt.EngReplayStarting;
            // Off the loop and the lock, like Stop: waiting for its pipes takes up to 10 s.
            new Thread(() => Starting(s, signature, window)) { IsBackground = true, Name = "KOS Replay start" }.Start();
        }
    }

    /// <summary>Tests hold the start here to see that the engine's loop doesn't wait on it.</summary>
    internal static Action? StartGate;

    void Starting(ReplaySettings s, string signature, IntPtr window)
    {
        Running? r = null;
        try
        {
            StartGate?.Invoke();
            r = Start(s, signature, window);
        }
        catch (Exception ex)
        {
            Log.Error("Instant replay: KosReplay.exe couldn't start", ex);
            var error = ex.Message;
            _state = () => KosToolbox.Core.Text.Txt.EngReplayCouldntStart(error);
        }
        bool late;
        lock (_lock)
        {
            _starting = false;
            late = _disposed;
            if (r is not null && !late) _running = r;
        }
        if (r is not null && late) StopLogged(r); // the engine stopped meanwhile
    }

    internal sealed class Running
    {
        public required SafeFileHandle Job;
        public required NamedPipeServerStream Input, Output;
        public required string Signature;
        public required int Pid;
        public volatile bool Ready, Ended, Stopping;
        /// <summary>The clip being written, for <see cref="NextSave"/>; under the host's lock.</summary>
        public Saving Saving;
        public long SavingSince;
        public bool AskedMeanwhile;
        public readonly ManualResetEventSlim Gone = new();
    }

    internal enum Saving { None, Asked, Auto }
    const long SavingLimitMs = 60_000; // KosReplay.exe never said how it went: the next one isn't held for ever

    /// <summary>
    /// Whether "save" goes to KosReplay.exe now; it writes one clip at a time. One the user asks for while an automatic one is written
    /// waits for it and goes next; an automatic one never goes while another is written.
    /// </summary>
    internal static bool NextSave(Running r, bool auto, long now)
    {
        if (r.Saving != Saving.None && now - r.SavingSince < SavingLimitMs)
        {
            if (auto) return false;
            if (r.Saving == Saving.Auto) { r.AskedMeanwhile = true; return false; }
        }
        (r.Saving, r.SavingSince, r.AskedMeanwhile) = (auto ? Saving.Auto : Saving.Asked, now, false);
        return true;
    }

    /// <summary>The clip being written is done or failed: which it was, and whether one the user asked for goes now.</summary>
    internal static (bool Auto, bool SendNext) SaveDone(Running r, long now)
    {
        var (auto, next) = (r.Saving == Saving.Auto, r.AskedMeanwhile);
        (r.Saving, r.SavingSince, r.AskedMeanwhile) = (next ? Saving.Asked : Saving.None, now, false);
        return (auto, next);
    }

    (bool Auto, bool SendNext) Done(Running r) { lock (_lock) return SaveDone(r, Environment.TickCount64); }

    /// <summary>Saves an automatic clip with its label in the name; false when the replay can't now (not recording, or writing another).</summary>
    public bool SaveAuto(string label)
    {
        Running? r;
        lock (_lock)
        {
            r = _running;
            if (r is not { Ready: true } || !NextSave(r, auto: true, Environment.TickCount64)) return false;
        }
        return Send(r, "save " + label);
    }

    Running Start(ReplaySettings s, string signature, IntPtr window)
    {
        var exe = ExePath;
        if (!File.Exists(exe)) throw new InvalidOperationException("KosReplay.exe isn't beside the engine.");
        // The engine is elevated: only a file SYSTEM or Administrators own (KOS\engine in Program Files).
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) throw new InvalidOperationException(owner);
        var name = "KOS-replay-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var input = PhoneTerminalProcess.Pipe(name + "-in", PipeDirection.Out, user);
        var output = PhoneTerminalProcess.Pipe(name + "-out", PipeDirection.In, user);
        try
        {
            var line = $"\"{exe}\" {Arguments(s, ScreenHeight(), window, name + "-in", name + "-out")}";
            var (job, pid) = PhoneTerminalProcess.StartInJob(exe, line, Path.GetDirectoryName(exe)!, "KOS Replay");
            try
            {
                PhoneTerminalProcess.Accept(input, pid);
                PhoneTerminalProcess.Accept(output, pid);
            }
            catch { job.Dispose(); throw; }
            var r = new Running { Job = job, Input = input, Output = output, Signature = signature, Pid = pid };
            new Thread(() => Read(r)) { IsBackground = true, Name = "KOS Replay" }.Start();
            Log.Info($"Instant replay: KosReplay.exe started (pid {pid}).");
            return r;
        }
        catch
        {
            input.Dispose();
            output.Dispose();
            throw;
        }
    }

    /// <summary>Stop on a thread of its own: anything thrown there is logged, never the end of the elevated engine (and its kill switch).</summary>
    internal static void StopLogged(Running r)
    {
        try { Stop(r); }
        catch (Exception ex) { Log.Error("Instant replay: stopping KosReplay.exe failed", ex); }
    }

    static void Stop(Running r)
    {
        r.Stopping = true;
        Send(r, "quit");
        if (!r.Gone.Wait(TimeSpan.FromSeconds(10))) Log.Warn("Instant replay: KosReplay.exe didn't end by itself; ended."); // a clip being written gets its time
        r.Job.Dispose(); // KILL_ON_JOB_CLOSE
        try { r.Input.Dispose(); } catch (IOException) { } // the pipe broke already
        r.Output.Dispose();
    }

    static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(2);

    /// <summary>A command to KosReplay.exe; one that stops reading its pipe is ended (its job closed) rather than waited on.</summary>
    internal static bool Send(Running r, string command) => Send(r.Input, command, SendTimeout, () =>
    {
        Log.Warn($"Instant replay: KosReplay.exe didn't take \"{command}\" within {SendTimeout.TotalSeconds:0} s; ended.");
        Abandon(r);
    });

    /// <summary>
    /// Ends a KosReplay.exe that stopped reading: its job closed, and the engine's pipe ends closed too (overlapped: closing cancels their
    /// I/O), so a process of the user's that duplicated those handles keeps nothing the engine still trusts. Never "recording" again.
    /// </summary>
    internal static void Abandon(Running r)
    {
        r.Ready = false;
        r.Ended = true;
        r.Job.Dispose();
        try { r.Input.Dispose(); } catch (IOException) { } // the pipe broke already
        try { r.Output.Dispose(); } catch (IOException) { } // the pipe broke already
    }

    /// <summary>Writes one line, waiting at most <paramref name="timeout"/>; past it <paramref name="stuck"/> runs (it should break the pipe).</summary>
    internal static bool Send(Stream input, string command, TimeSpan timeout, Action stuck)
    {
        var bytes = Encoding.UTF8.GetBytes(command + "\n");
        var write = OwnThread(() => { input.Write(bytes); input.Flush(); return true; });
        try
        {
            if (write.Wait(timeout)) return true;
        }
        catch (AggregateException ex) when (ex.InnerException is IOException or ObjectDisposedException or InvalidOperationException) { return false; }
        _ = write.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); // the write fails once the pipe breaks: observed here
        stuck();
        return false;
    }

    /// <summary>Runs on a thread of its own: Task.Wait runs a pool task that hasn't started yet inline, so with the pool busy the caller
    /// would do the blocking pipe call itself and its timeout would never come.</summary>
    internal static Task<T> OwnThread<T>(Func<T> work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    internal const int MaxLine = 2048;

    /// <summary>
    /// Reads <paramref name="input"/>'s lines (UTF-8, \n or \r\n) into <paramref name="line"/> until it ends; false when one ran past
    /// <see cref="MaxLine"/> bytes (the reading stops there: only a process that isn't KosReplay as built writes that).
    /// </summary>
    internal static bool ReadLines(Stream input, Action<string> line)
    {
        var buffer = new byte[MaxLine];
        var chunk = new byte[512];
        var used = 0;
        int n;
        while ((n = input.Read(chunk, 0, chunk.Length)) > 0)
            for (var i = 0; i < n; i++)
            {
                if (chunk[i] == (byte)'\n')
                {
                    line(Encoding.UTF8.GetString(buffer, 0, used > 0 && buffer[used - 1] == (byte)'\r' ? used - 1 : used));
                    used = 0;
                }
                else if (used == MaxLine) return false;
                else buffer[used++] = chunk[i];
            }
        return true;
    }

    void Read(Running r)
    {
        try
        {
            var fits = ReadLines(r.Output, line =>
            {
                try { Handle(r, line); }
                catch (Exception ex) { Log.Error("Instant replay: a line from KosReplay.exe failed", ex); }
            });
            if (!fits) { Log.Warn($"Instant replay: a line from KosReplay.exe ran past {MaxLine} bytes; ended."); Abandon(r); }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { } // the pipe closed
        r.Ended = true;
        r.Ready = false;
        r.Gone.Set();
        if (!r.Stopping) { Log.Warn("Instant replay: KosReplay.exe ended."); _state = () => KosToolbox.Core.Text.Txt.EngReplayEnded; }
    }

    internal void Handle(Running r, string line)
    {
        var (kind, code, text) = ParseLine(line);
        switch (kind)
        {
            case "ready":
                r.Ready = true;
                _state = () => KosToolbox.Core.Text.Txt.EngReplayRecording(code, text);
                Log.Info($"Instant replay: recording ({code}; {text}).");
                break;
            case "saved":
                Log.Info($"Instant replay: clip saved ({code} s): {text}");
                var (auto, next) = Done(r);
                if (next) Send(r, "save");
                if (auto && !_config().Replay.AutoClips.Notice) break;
                var seconds = double.TryParse(code, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec) ? $" ({Math.Round(sec)} s)" : "";
                _notice(KosToolbox.Core.Text.Txt.EngClipSavedTitle, KosToolbox.Core.Text.Txt.EngClipSaved(Path.GetFileName(text), seconds, Path.GetDirectoryName(text) ?? ""), false);
                break;
            case "error":
                Log.Warn($"Instant replay: {code}: {text}");
                if (code is not ("mic" or "audio" or "busy")) // the clip being written failed
                {
                    var (failed, waiting) = Done(r);
                    if (waiting) Send(r, "save");
                    if (failed && !_config().Replay.AutoClips.Notice) break;
                }
                _notice(code is "mic" or "audio" ? KosToolbox.Core.Text.Txt.GameReplayLabel : KosToolbox.Core.Text.Txt.EngClipNotSaved, text, true);
                break;
            case "unavailable":
                Log.Warn($"Instant replay unavailable: {code}: {text}");
                lock (_lock) { _unavailable = text; _unavailableFor = r.Signature; }
                _state = () => KosToolbox.Core.Text.Txt.EngReplayUnavailableState(text);
                _notice(KosToolbox.Core.Text.Txt.EngReplayUnavailableTitle, text, true);
                break;
            case "ended":
                Log.Warn($"Instant replay ended: {code}: {text}");
                break;
            default:
                Log.Info($"Instant replay: {line}");
                break;
        }
    }

    /// <summary>Saves the last seconds (any thread); null when asked, otherwise why not (said by a notice too when it came from the hotkey).</summary>
    public string? Save(bool fromKey = false)
    {
        var s = _config().Replay;
        string? why;
        Running? running;
        var send = false;
        lock (_lock)
        {
            running = _running;
            why = !s.Enabled && running is null ? "replay-off" // a game's own "on" records with the replay off
                : _unavailable is not null ? "replay-unavailable"
                : running is not { Ready: true } ? "replay-not-recording"
                : null;
            if (why is null) send = NextSave(running!, auto: false, Environment.TickCount64);
        }
        if (send && !Send(running!, "save")) why = "replay-not-recording"; // outside the lock: the engine's loop never waits on the pipe
        if (why is not null && fromKey)
            _notice(KosToolbox.Core.Text.Txt.EngClipNotSaved, why switch
            {
                "replay-off" => KosToolbox.Core.Text.Txt.EngReplayIsOff,
                "replay-unavailable" => KosToolbox.Core.Text.Txt.EngReplayIsUnavailable(_unavailable ?? ""),
                _ => s.When == ReplayWhen.Gamemode ? KosToolbox.Core.Text.Txt.EngReplayOnlyGamemode : KosToolbox.Core.Text.Txt.EngReplayNotYet,
            }, true);
        return why;
    }

    /// <summary>Replay on or off from its hotkey: saved in the config like a change in KOS Governor.</summary>
    void Toggle()
    {
        try
        {
            var config = ConfigStore.Load();
            config.Replay.Enabled = !config.Replay.Enabled;
            ConfigStore.Save(config);
            _notice(KosToolbox.Core.Text.Txt.GameReplayLabel, config.Replay.Enabled
                ? config.Replay.When == ReplayWhen.Gamemode ? KosToolbox.Core.Text.Txt.EngReplayOnGamemode : KosToolbox.Core.Text.Txt.EngReplayOnNow
                : KosToolbox.Core.Text.Txt.EngReplayOffNothing, false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Log.Error("Instant replay: switching it failed", ex);
            _notice(KosToolbox.Core.Text.Txt.GameReplayLabel, KosToolbox.Core.Text.Txt.EngReplaySwitchFailed(ex.Message), true);
        }
    }

    /// <summary>The main screen's height in pixels (a preset's bitrate for "native").</summary>
    static int ScreenHeight()
    {
        var mode = new DevMode { dmSize = (short)Marshal.SizeOf<DevMode>() };
        return EnumDisplaySettings(null, -1, ref mode) && mode.dmPelsHeight > 0 ? mode.dmPelsHeight : 1080; // ENUM_CURRENT_SETTINGS
    }

    public void Dispose()
    {
        Running? r;
        lock (_lock)
        {
            r = _running;
            _running = null;
            _disposed = true; // a start still under way stops what it started
        }
        if (r is not null) StopLogged(r); // at the engine's exit, synchronously (a clip being written finishes), but never inside the lock
        _keys.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string? device, int mode, ref DevMode devMode);
}
