using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// A playback or recording device in KOS Equalizer: whether KOS Equalizer is on for it (read from the system, and again after every click), its
/// profiles, the active one's editor, import and export, and its Windows audio settings. A device KOS Equalizer is on for that
/// isn't connected is listed from the registration journal and only offers Turn off.
/// </summary>
public sealed class EqDeviceViewModel : ObservableObject
{
    readonly EqualizerPageViewModel _page;
    readonly string _name; // the journal's name, for a device that isn't connected
    EqStatus? _status;
    string? _statusError;
    bool _selected, _busy, _gamemodeOn, _loading;
    IReadOnlyList<OptionItem> _activeItems = [];
    OptionItem? _activeItem;
    string? _gamemodeName;
    EqProfile? _profile;
    IReadOnlyList<EqBandRow> _bands = [];
    IReadOnlyList<EqGraphicRow> _graphic = [];
    IReadOnlyList<Point> _curve = [];
    string _renameText = "", _pasteText = "";

    public EqDeviceViewModel(EqualizerPageViewModel page, string id, string name, AudioDevice? device)
    {
        (_page, Id, _name) = (page, id, name);
        if (device is not null)
        {
            Settings = new AudioDeviceSettingsViewModel(device);
            Settings.Applied += (_, _) => MainViewModel.Fire(page.ListAsync(readSelected: false, profiles: false)); // another device may have lost the default
            Settings.PropertyChanged += (_, _) => { Raise(nameof(Name)); Raise(nameof(Sub)); };
        }
        Modes = [new("0", Txt.EqParametric), new("10", Txt.EqGraphicBands(10)), new("15", Txt.EqGraphicBands(15)), new("31", Txt.EqGraphicBands(31))];
        ToggleCommand = new AsyncCommand(() => CanTurnOff ? TurnOffAsync() : TurnOnAsync(), () => !_busy && HasToggle);
        NewCommand = new RelayCommand(NewProfile, () => CanEdit);
        DuplicateCommand = new RelayCommand(Duplicate, () => CanEdit && _profile is not null);
        DeleteCommand = new RelayCommand(Delete, () => CanEdit && _profile is not null);
        RenameCommand = new RelayCommand(Rename, () => CanEdit && _profile is not null && _renameText.Trim() != _profile.Name && RenameProblem is null);
        SetModeCommand = new RelayCommand(p => SetMode(int.Parse((string)p!, CultureInfo.InvariantCulture)), _ => CanEdit && _profile is not null);
        SuggestedCommand = new RelayCommand(Suggested, () => CanEdit && _profile is not null);
        AddBandCommand = new RelayCommand(AddBand, () => CanEdit && _profile is { Bands.Count: < 64 });
        ImportFileCommand = new AsyncCommand(ImportFileAsync, () => CanEdit);
        ImportPasteCommand = new RelayCommand(() => Import(EqImport.Accept(_pasteText), Txt.EqImportedName, pasted: true), () => CanEdit && _pasteText.Trim().Length > 0);
        FindCommand = new AsyncCommand(FindAsync, () => CanEdit && !_fetching);
        AddCorrectionCommand = new AsyncCommand(AddCorrectionAsync, () => CanEdit && !_fetching && _findPick is not null);
        CloseFindCommand = new RelayCommand(() => IsFinding = false);
        ExportCommand = new RelayCommand(Export, () => _profile is not null);
        ListenCommand = new RelayCommand(() => ToggleMonitor(live: true), () => CanMonitor && (_monitor is null || _live));
        RecordCommand = new RelayCommand(() => ToggleMonitor(live: false), () => CanMonitor && (_monitor is null || !_live));
    }

    // ---------- hearing a microphone through the equalizer ----------
    MicMonitor? _monitor;
    bool _live;
    string? _monitorText;
    double _level;
    DispatcherTimer? _levelTimer; // made on first use: a device's view model can be built off the UI thread

    /// <summary>A connected microphone: the pinned bar with Listen and Record shows (the sound is the endpoint's, so the equalizer is in it when it is on).</summary>
    public bool CanMonitor => IsRecording && IsConnected;
    public ICommand ListenCommand { get; }
    public ICommand RecordCommand { get; }
    public string ListenText => _monitor is not null && _live ? Txt.EqListenStop : Txt.EqListen;
    public string RecordText => _monitor is not null && !_live ? Txt.EqRecordStop : Txt.EqRecord;
    public string? MonitorText { get => _monitorText; private set => Set(ref _monitorText, value); }
    public double Level { get => _level; private set => Set(ref _level, value); }

    /// <summary>Starts the live listen (or the 5 s recording and playback); the same button again stops it.</summary>
    void ToggleMonitor(bool live)
    {
        if (_monitor is not null) { StopMonitor(); return; }
        if (!CanMonitor) return;
        var monitor = live ? MicMonitor.Listen(Id) : MicMonitor.RecordAndPlay(Id, 5);
        (_monitor, _live) = (monitor, live);
        MonitorText = live ? Txt.EqMonitoringLive : Txt.EqRecordingNow;
        monitor.Progress += text => Dispatcher.BeginInvoke(() => { if (_monitor == monitor) MonitorText = text.StartsWith("Playing", StringComparison.Ordinal) ? Txt.EqPlayingBack : Txt.EqRecordingNow; });
        monitor.Ended += problem => Dispatcher.BeginInvoke(() =>
        {
            if (_monitor != monitor) return; // stopped by the user: already cleaned up
            _monitor = null;
            monitor.Dispose();
            MonitorEnded(problem);
        });
        if (_levelTimer is null)
        {
            _levelTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
            _levelTimer.Tick += (_, _) => Level = _monitor?.Peak ?? 0;
        }
        _levelTimer.Start();
        RaiseMonitor();
    }

    static Dispatcher Dispatcher => Application.Current.Dispatcher;

    internal void StopMonitor()
    {
        if (_monitor is not { } monitor) return;
        _monitor = null;
        monitor.Dispose();
        MonitorEnded(null);
    }

    void MonitorEnded(string? problem)
    {
        _levelTimer?.Stop();
        Level = 0;
        MonitorText = problem is null ? null : Txt.EqMonitorFailed(problem);
        RaiseMonitor();
    }

    void RaiseMonitor()
    {
        foreach (var name in new[] { nameof(ListenText), nameof(RecordText) }) Raise(name);
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- the list's row (the Audio page's AudioDeviceRow template) ----------
    public string Id { get; }
    /// <summary>Null when the device isn't connected.</summary>
    public AudioDeviceSettingsViewModel? Settings { get; }
    public bool IsConnected => Settings is not null;
    public string Name => Settings?.Name ?? _name;
    /// <summary>A recording endpoint's id starts "{0.0.1." (playback "{0.0.0."); also true for a microphone that isn't connected.</summary>
    public bool IsRecording => Id.StartsWith("{0.0.1.", StringComparison.Ordinal);
    public override string ToString() => Name; // the list shows this, and UI Automation names the item by it
    public string Glyph => IsRecording ? "" : ""; // microphone, speakers
    public string FlowText => IsRecording ? Txt.AudioRecordingDevice : Txt.AudioPlaybackDevice;
    public string Sub => Txt.EqRowText(Settings?.IsDefault == true, IsConnected, StateShort, Find() is { } entry ? entry.Find(entry.Active)?.Name : null);
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            if (!value) StopMonitor();
            UpdateMeter();
        }
    }

    internal EqDeviceViewModel Update(AudioDevice? device)
    {
        if (device is not null) Settings?.Update(device);
        return this;
    }

    // ---------- KOS Equalizer on this device ----------
    EqDeviceState? State => _status?.State;
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) { Raise(nameof(BusyText)); CommandManager.InvalidateRequerySuggested(); } } }
    public string? BusyText => _busy ? Txt.EqBusy : null;
    public string StateText => _statusError ?? State switch
    {
        EqDeviceState.On => Txt.EqStateOn, EqDeviceState.Off => Txt.EqStateOff, EqDeviceState.OtherEqualizer => Txt.EqStateOther,
        EqDeviceState.ChangedSince => Txt.EqStateChanged, EqDeviceState.Unsupported => Txt.EqStateUnsupported, _ => "",
    };
    string? StateShort => State switch
    {
        EqDeviceState.On => Txt.EqRowOn, EqDeviceState.Off => Txt.EqRowOff, EqDeviceState.OtherEqualizer => Txt.EqRowOther,
        EqDeviceState.ChangedSince => Txt.EqRowChanged, EqDeviceState.Unsupported => Txt.EqRowUnsupported, _ => null,
    };
    public bool StateWarning => _statusError is not null || State is EqDeviceState.ChangedSince or EqDeviceState.Unsupported;
    /// <summary>Why it changed since, or why it isn't available.</summary>
    public string? Detail => _status?.Detail;
    public bool ShowOtherNote => State == EqDeviceState.OtherEqualizer && IsConnected;
    /// <summary>Read from the journal, so it lasts until KOS Equalizer is turned off.</summary>
    public bool ShowReplacedNote => _status is { ReplacedOther: true, State: EqDeviceState.On or EqDeviceState.ChangedSince };
    public string? EffectText => State != EqDeviceState.On ? null : _status!.Effect is { } line ? Txt.EqEffect(line, _status.EffectTime) : Txt.EqEffectNone;
    public bool IsOn => State == EqDeviceState.On;
    bool CanTurnOn => IsConnected && State is EqDeviceState.Off or EqDeviceState.OtherEqualizer;
    bool CanTurnOff => State is EqDeviceState.On or EqDeviceState.ChangedSince;
    public bool HasToggle => CanTurnOn || CanTurnOff;
    public string ToggleText => CanTurnOff ? Txt.EqTurnOff : Txt.EqTurnOn;
    public ICommand ToggleCommand { get; }
    public string? OffHint => CanEdit && State is EqDeviceState.Off or EqDeviceState.OtherEqualizer ? Txt.EqOffHint : null;

    /// <summary>The state as read now (the list reads every device's; a click reads its own again).</summary>
    internal void Show(EqStatus? status, string? error, bool gamemodeOn)
    {
        (_status, _statusError, _gamemodeOn) = (status, error, gamemodeOn);
        foreach (var name in new[] { nameof(StateText), nameof(StateWarning), nameof(Detail), nameof(ShowOtherNote), nameof(ShowReplacedNote), nameof(EffectText),
                     nameof(IsOn), nameof(HasToggle), nameof(ToggleText), nameof(OffHint), nameof(GamemodeNote), nameof(Sub), nameof(ShowGateMeter) }) Raise(name);
        UpdateMeter();
        CommandManager.InvalidateRequerySuggested();
    }

    internal async Task ReadStatusAsync()
    {
        var id = Id;
        try
        {
            var (status, gamemode) = await Task.Run(() => (EqualizerPageViewModel.ReadStatus(id), EqConfig.GamemodeOn));
            Show(status, null, gamemode);
        }
        catch (Exception ex)
        {
            Log.Warn($"Equalizer: reading the state of {Name} failed: {ex.Message}");
            Show(null, Txt.EqStatusFailed(ex.Message), _gamemodeOn);
        }
    }

    async Task TurnOnAsync()
    {
        IsBusy = true;
        string? error = null;
        try { await _page.RunExclusiveAsync(() => EqRegistration.Activate(Id, Name)); }
        catch (Exception ex)
        {
            Log.Error($"Equalizer: turning on {Name} failed", ex);
            error = ex.Message;
        }
        await ReadStatusAsync(); // what the system has now, also after a failure (it can fail after the change, at the audio service)
        IsBusy = false;
        if (!IsOn)
        {
            Toasts.Show(error is not null ? Txt.EqTurnOnFailed(Name, error) : Txt.EqNotConfirmed(Name, StateText), error is not null ? ToastKind.Error : ToastKind.Warning);
            return;
        }
        if (_status!.ReplacedOther) Toasts.Show(Txt.EqReplacedToast(Name), ToastKind.Warning);
        if (error is not null) Toasts.Show(Txt.EqOnWithError(Name, error), ToastKind.Warning);
        // It starts flat: what the device should play goes to its settings file now.
        if (_page.Config is not null && Find() is not null) await _page.SaveAndPlayAsync(this, Txt.EqTurnedOn(Name));
        else Toasts.Show(Txt.EqTurnedOn(Name) + " " + Txt.EqPlays(Name, true, null));
    }

    async Task TurnOffAsync()
    {
        IsBusy = true;
        List<string>? left = null;
        string? error = null;
        try { left = await _page.RunExclusiveAsync(() => EqRegistration.Deactivate(Id)); }
        catch (Exception ex)
        {
            Log.Error($"Equalizer: turning off {Name} failed", ex);
            error = ex.Message;
        }
        await ReadStatusAsync();
        IsBusy = false;
        if (_statusError is not null || State is EqDeviceState.On or EqDeviceState.ChangedSince)
            Toasts.Show(error is not null ? Txt.EqTurnOffFailed(Name, error) : Txt.EqNotConfirmed(Name, StateText), error is not null ? ToastKind.Error : ToastKind.Warning);
        else if (left is { Count: > 0 }) Toasts.Show(Txt.EqTurnedOffLeft(Name, left), ToastKind.Warning);
        else if (error is not null) Toasts.Show(Txt.EqOffWithError(Name, error), ToastKind.Warning);
        else Toasts.Show(Txt.EqTurnedOff(Name, State == EqDeviceState.OtherEqualizer));
        if (!IsConnected) await _page.ListAsync(readSelected: false, profiles: false); // its journal record is gone, and so is its row
    }

    // ---------- profiles ----------
    /// <summary>Profiles change only when the config was read (never saved over one that couldn't be) and the device is connected.</summary>
    internal bool CanEdit => _page.Config is not null && IsConnected;
    public bool IsEditable => CanEdit;
    public string? ConfigError => _page.ConfigError;
    public string? GamemodeNote => _page.Bypassed ? Txt.EqBypassedNote : _gamemodeOn ? Txt.EqGamemodeNowOn : null;

    EqDevice? Find() => _page.Config?.Devices.FirstOrDefault(d => string.Equals(d.EndpointId, Id, StringComparison.OrdinalIgnoreCase));
    /// <summary>For a change only: adds the device to the config when it has no entry yet.</summary>
    EqDevice Entry() => _page.Config!.Device(Id, Name);

    public IReadOnlyList<OptionItem> ActiveItems { get => _activeItems; private set => Set(ref _activeItems, value); }
    public OptionItem? ActiveItem
    {
        get => _activeItem;
        set
        {
            if (_loading || value is null || value == _activeItem || !CanEdit) return; // null: the list being rebuilt
            var entry = Entry();
            entry.Active = Adopt(entry, value.Key);
            ShowProfiles();
            _page.Apply(this, Txt.EqActiveSet(_profile?.Name));
        }
    }
    /// <summary>"In gamemode: …" — the gamemode profile is chosen in KOS Toolbox › Games › Every game › Audio.</summary>
    public string GamemodeSummary => Txt.InGamemode(_gamemodeName ?? Txt.EqGamemodeNone);
    public ICommand ChangeInGamesCommand { get; } = new RelayCommand(() => GamesPageViewModel.OpenEveryGame?.Invoke("audio"));
    /// <summary>
    /// The picked name (null: "" = flat or none). A built-in preset the device doesn't have yet (<see cref="EqPresets"/>, listed with
    /// its profiles) becomes one of its profiles now, its own copy.
    /// </summary>
    static string? Adopt(EqDevice entry, string key)
    {
        if (key.Length == 0) return null;
        if (entry.Find(key) is null && EqPresets.Find(key) is { } preset) entry.Profiles.Add(preset);
        return key;
    }
    // ---------- volume leveler (per device, after the equalizer; off by default) ----------
    public static IReadOnlyList<OptionItem> LevelerTargets { get; } =
        [new("-24", Txt.EqLevelerQuiet), new("-20", Txt.EqLevelerNormal), new("-16", Txt.EqLevelerLoud)];
    public bool LevelerOn
    {
        get => Find()?.Leveler == true;
        set
        {
            if (_loading || !CanEdit || value == LevelerOn) return;
            Entry().Leveler = value;
            ApplyLeveler();
        }
    }
    public OptionItem LevelerTarget
    {
        get
        {
            var target = Find()?.LevelerTarget ?? EqDevice.DefaultLevelerTarget;
            return LevelerTargets.MinBy(i => Math.Abs(double.Parse(i.Key, CultureInfo.InvariantCulture) - target))!;
        }
        set
        {
            if (_loading || value is null || !CanEdit || value == LevelerTarget) return;
            Entry().LevelerTarget = double.Parse(value.Key, CultureInfo.InvariantCulture);
            ApplyLeveler();
        }
    }
    /// <summary>The closed group's header.</summary>
    public string LevelerSummary => LevelerOn ? $"{Txt.On} · {LevelerTarget.Label}" : Txt.Off;
    void ApplyLeveler()
    {
        Raise(nameof(LevelerOn));
        Raise(nameof(LevelerTarget));
        Raise(nameof(LevelerSummary));
        _page.Apply(this, Txt.EqLevelerSet(LevelerOn, LevelerTarget.Label));
    }

    // ---------- KOS Mic (a recording device: noise suppression and the gate, per device, off by default) ----------
    public bool DenoiseOn
    {
        get => Find()?.Denoise == true;
        set
        {
            if (_loading || !CanEdit || value == DenoiseOn) return;
            Entry().Denoise = value;
            RaiseMic();
            _page.Apply(this, Txt.MicDenoiseSet(value));
        }
    }
    /// <summary>1 to 100 %; how much of the suppressed sound is heard (the rest is the original).</summary>
    public double DenoiseStrength
    {
        get => Find()?.DenoiseStrength ?? 90;
        set => MicEdit(d => d.DenoiseStrength = Math.Round(Math.Clamp(value, EqSettingsFile.DenoiseMin, EqSettingsFile.DenoiseMax)), DenoiseStrength, value);
    }
    public string DenoiseText => $"{DenoiseStrength:0} %";
    public string DenoiseSummary => DenoiseOn ? $"{Txt.On} · {DenoiseText}" : Txt.Off;

    public bool GateOn
    {
        get => Find()?.Gate == true;
        set
        {
            if (_loading || !CanEdit || value == GateOn) return;
            Entry().Gate = value;
            RaiseMic();
            _page.Apply(this, Txt.MicGateSet(value));
        }
    }
    public double GateThreshold
    {
        get => Find()?.GateThreshold ?? -50;
        set => MicEdit(d => d.GateThreshold = Math.Round(Math.Clamp(value, EqSettingsFile.GateThresholdMin, EqSettingsFile.GateThresholdMax)), GateThreshold, value);
    }
    public double GateAttack
    {
        get => Find()?.GateAttack ?? 5;
        set => MicEdit(d => d.GateAttack = Math.Round(Math.Clamp(value, EqSettingsFile.GateAttackMin, EqSettingsFile.GateAttackMax), 1), GateAttack, value);
    }
    public double GateHold
    {
        get => Find()?.GateHold ?? 200;
        set => MicEdit(d => d.GateHold = Math.Round(Math.Clamp(value, 0, EqSettingsFile.GateHoldMax) / 10) * 10, GateHold, value);
    }
    public double GateRelease
    {
        get => Find()?.GateRelease ?? 150;
        set => MicEdit(d => d.GateRelease = Math.Round(Math.Clamp(value, EqSettingsFile.GateReleaseMin, EqSettingsFile.GateReleaseMax) / 10) * 10, GateRelease, value);
    }
    public string GateThresholdText => Txt.EqDb(GateThreshold);
    public string GateAttackText => $"{GateAttack:0.#} ms";
    public string GateHoldText => $"{GateHold:0} ms";
    public string GateReleaseText => $"{GateRelease:0} ms";
    public string GateSummary => GateOn ? $"{Txt.On} · {GateThresholdText}" : Txt.Off;

    /// <summary>A slider's move: saved and played once the moves rest (like the preamp); its own value coming back isn't an edit.</summary>
    void MicEdit(Action<EqDevice> change, double now, double value)
    {
        if (_loading || !CanEdit || value == now) return;
        change(Entry());
        RaiseMic();
        _page.EditedLater(this);
    }

    void RaiseMic()
    {
        foreach (var name in new[] { nameof(DenoiseOn), nameof(DenoiseStrength), nameof(DenoiseText), nameof(DenoiseSummary), nameof(GateOn), nameof(GateThreshold),
                     nameof(GateAttack), nameof(GateHold), nameof(GateRelease), nameof(GateThresholdText), nameof(GateAttackText), nameof(GateHoldText),
                     nameof(GateReleaseText), nameof(GateSummary), nameof(ShowGateMeter) }) Raise(name);
        UpdateMeter();
    }

    // The gate's meter: while the device is shown, KOS Equalizer is on for it and the gate is on, the effect is asked for the level
    // (EqRegistration.WantMeter, every 5 s) and the bar shows it ten times a second, with where the gate opens.
    DispatcherTimer? _meterTimer;
    int _meterTicks;
    double _gateLevel;
    bool _gateOpen;
    string? _gateLevelText;
    public bool ShowGateMeter => IsRecording && IsOn && GateOn;
    /// <summary>The detector on a -80..0 dB scale, 0 to 1 (the threshold slider's range).</summary>
    public double GateLevel { get => _gateLevel; private set => Set(ref _gateLevel, value); }
    public bool GateOpen { get => _gateOpen; private set => Set(ref _gateOpen, value); }
    public string? GateLevelText { get => _gateLevelText; private set => Set(ref _gateLevelText, value); }

    internal void UpdateMeter()
    {
        if (_selected && ShowGateMeter && IsConnected)
        {
            if (_meterTimer is null)
            {
                _meterTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
                _meterTimer.Tick += (_, _) => MeterTick();
            }
            if (!_meterTimer.IsEnabled) { _meterTicks = 0; _meterTimer.Start(); }
            return;
        }
        _meterTimer?.Stop();
        (GateLevel, GateOpen, GateLevelText) = (0, false, null);
    }

    void MeterTick()
    {
        if (_meterTicks++ % 50 == 0)
            try { EqRegistration.WantMeter(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Warn($"Equalizer: the gate meter can't be asked for: {ex.Message}"); }
        if (EqRegistration.MicLevel(Id) is { } level)
            (GateLevel, GateOpen, GateLevelText) = (Math.Clamp((level.Db + 80) / 80, 0, 1), level.Open, Txt.MicGateLevel(Txt.EqDb(Math.Round(level.Db)), level.Open));
        else (GateLevel, GateOpen, GateLevelText) = (0, false, _meterTicks > 20 ? Txt.MicGateNoLevel : null);
    }

    public bool HasProfile => _profile is not null;
    public string RenameText
    {
        get => _renameText;
        set { if (Set(ref _renameText, value ?? "")) { Raise(nameof(RenameProblem)); CommandManager.InvalidateRequerySuggested(); } }
    }
    public string? RenameProblem
    {
        get
        {
            var name = _renameText.Trim();
            if (_profile is null || name == _profile.Name) return null;
            if (name.Length is 0 or > 64) return Txt.EqNameLength;
            return Find()?.Profiles.Any(p => p.Name == name) == true ? Txt.EqNameTaken : null;
        }
    }
    public ICommand NewCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand RenameCommand { get; }

    /// <summary>The profile lists and the editor from the config as it is now (after a read or a change); nothing is saved here.</summary>
    internal void ShowProfiles()
    {
        _loading = true;
        try
        {
            var entry = Find();
            // The device's profiles, then the built-in presets it doesn't have (picking one adds it: Adopt).
            var names = (entry?.Profiles.Select(p => p.Name) ?? []).Concat(EqPresets.All().Select(p => p.Name)).Distinct().ToList();
            // The lists are swapped only when the names changed (a pick from one of them runs this too, inside its own selection).
            if (_activeItems.Count == 0 || !_activeItems.Skip(1).Select(i => i.Key).SequenceEqual(names))
            {
                ActiveItems = [new("", Txt.EqFlat), .. names.Select(n => new OptionItem(n, n))];
            }
            _profile = entry?.Find(entry.Active);
            _activeItem = ActiveItems.First(i => i.Key == (_profile?.Name ?? ""));
            _gamemodeName = entry?.Find(entry.Gamemode)?.Name;
            _renameText = _profile?.Name ?? "";
            foreach (var name in new[] { nameof(ActiveItem), nameof(GamemodeSummary), nameof(RenameText), nameof(RenameProblem), nameof(HasProfile),
                         nameof(LevelerOn), nameof(LevelerTarget), nameof(LevelerSummary), nameof(IsEditable), nameof(ConfigError), nameof(Sub) }) Raise(name);
            RaiseMic();
            ShowEditor();
        }
        finally { _loading = false; }
        CommandManager.InvalidateRequerySuggested();
    }

    void NewProfile()
    {
        var profile = Equalizer.Graphic(10, new double[10]);
        profile.Name = UniqueName(Txt.EqNewName);
        Add(profile, Txt.EqCreated(profile.Name));
    }

    void Duplicate()
    {
        var copy = EqualizerPageViewModel.Copy(_profile!);
        copy.Name = UniqueName(Txt.EqCopyName(_profile!.Name));
        Add(copy, Txt.EqCreated(copy.Name));
    }

    void Add(EqProfile profile, string done)
    {
        var entry = Entry();
        entry.Profiles.Add(profile);
        entry.Active = profile.Name;
        ShowProfiles();
        _page.Apply(this, done);
    }

    /// <summary>Deleting the active profile leaves the device flat (and without a gamemode profile, if it was that one).</summary>
    void Delete()
    {
        var entry = Entry();
        var name = _profile!.Name;
        entry.Profiles.Remove(_profile);
        entry.Active = null;
        if (entry.Gamemode == name) entry.Gamemode = null;
        ShowProfiles();
        _page.Apply(this, Txt.EqDeleted(name));
    }

    /// <summary>The device refers to its profiles by name: both references follow.</summary>
    void Rename()
    {
        var entry = Entry();
        var (from, to) = (_profile!.Name, _renameText.Trim());
        _profile.Name = to;
        if (entry.Active == from) entry.Active = to;
        if (entry.Gamemode == from) entry.Gamemode = to;
        ShowProfiles();
        _page.Apply(this, Txt.EqRenamed(from, to));
    }

    /// <summary>The name, or with " 2", " 3"... when another profile has it; at most 64 characters.</summary>
    string UniqueName(string wanted)
    {
        var taken = Find()?.Profiles.Select(p => p.Name).ToHashSet() ?? [];
        wanted = wanted.Trim() is { Length: > 0 } w ? w : Txt.EqImportedName;
        var name = wanted.Length > 64 ? wanted[..64] : wanted;
        for (var i = 2; taken.Contains(name); i++)
        {
            var suffix = $" {i}";
            name = wanted[..Math.Min(wanted.Length, 64 - suffix.Length)] + suffix;
        }
        return name;
    }

    // ---------- the active profile's editor ----------
    public IReadOnlyList<OptionItem> Modes { get; }
    public ICommand SetModeCommand { get; }
    public bool IsParametric => _profile is { GraphicBands: 0 };
    public bool IsGraphic => _profile is { GraphicBands: > 0 };
    public IReadOnlyList<EqBandRow> Bands { get => _bands; private set { Set(ref _bands, value); Raise(nameof(NoBands)); } }
    public bool NoBands => IsParametric && _bands.Count == 0;
    public IReadOnlyList<EqGraphicRow> Graphic { get => _graphic; private set => Set(ref _graphic, value); }
    public ICommand AddBandCommand { get; }
    public IReadOnlyList<Point> Curve { get => _curve; private set => Set(ref _curve, value); }
    /// <summary>Why the profile can't play (shown, not played; edits aren't saved until it can).</summary>
    public string? Problem => _profile is null ? null : _bands.Select(b => b.TextProblem).FirstOrDefault(p => p is not null) ?? EqSettingsFile.Problem(_profile);

    public double Preamp
    {
        get => _profile?.Preamp ?? 0;
        set
        {
            if (_profile is null || value == Math.Clamp(_profile.Preamp, -30, 30)) return; // the slider's own limit coming back: not an edit
            _profile.Preamp = Math.Round(value * 2) / 2;
            Raise();
            Raise(nameof(PreampText));
            Edited();
        }
    }
    public string PreampText => Txt.EqDb(Preamp);
    public string SuggestedText => _profile is null ? "" : Txt.EqSuggested(Equalizer.SuggestedPreamp(_profile));
    public ICommand SuggestedCommand { get; }

    void ShowEditor()
    {
        var p = _profile;
        Bands = p is { GraphicBands: 0 } ? p.Bands.Select((b, i) => new EqBandRow(b, i + 1, Edited, RemoveBand)).ToList() : [];
        Graphic = p is { GraphicBands: > 0 } ? p.Bands.Select(b => new EqGraphicRow(b, Edited)).ToList() : [];
        foreach (var m in Modes) m.IsSelected = p is not null && m.Key == p.GraphicBands.ToString(CultureInfo.InvariantCulture);
        foreach (var name in new[] { nameof(Preamp), nameof(PreampText), nameof(IsParametric), nameof(IsGraphic), nameof(NoBands) }) Raise(name);
        ShowCurve();
    }

    void ShowCurve()
    {
        Curve = _profile is null ? [new(20, 0), new(20000, 0)] : Equalizer.Curve(_profile, 240).Select(c => new Point(c.Frequency, c.Db)).ToList();
        Raise(nameof(Problem));
        Raise(nameof(SuggestedText));
    }

    /// <summary>An edit of the active profile: the graph and the problem now, the save and Play once the edits rest.</summary>
    void Edited()
    {
        if (_loading) return;
        ShowCurve();
        _page.EditedLater(this);
    }

    /// <summary>
    /// Parametric keeps the graphic bands as peak filters; graphic takes the curve so far at its frequencies (within the sliders'
    /// range), so a switch changes the sound as little as the sliders allow.
    /// </summary>
    void SetMode(int bands)
    {
        var p = _profile!;
        if (bands == p.GraphicBands) return;
        if (bands > 0)
        {
            var shape = new EqProfile { Bands = p.Bands };
            var frequencies = bands switch { 10 => Equalizer.Graphic10, 15 => Equalizer.Graphic15, _ => Equalizer.Graphic31 };
            p.Bands = Equalizer.Graphic(bands, frequencies.Select(f => Math.Round(Math.Clamp(Equalizer.Response(shape, f), -EqGraphicRow.Range, EqGraphicRow.Range) * 2) / 2).ToList()).Bands;
        }
        p.GraphicBands = bands;
        ShowEditor();
        Edited();
    }

    void Suggested()
    {
        _profile!.Preamp = Equalizer.SuggestedPreamp(_profile);
        Raise(nameof(Preamp));
        Raise(nameof(PreampText));
        Edited();
    }

    void AddBand()
    {
        _profile!.Bands.Add(new EqBand { Type = EqFilterType.Peak, Frequency = 1000, Gain = 0, Q = 1 });
        ShowEditor();
        Edited();
    }

    void RemoveBand(EqBand band)
    {
        if (!CanEdit || _profile is null) return;
        _profile.Bands.Remove(band);
        ShowEditor();
        Edited();
    }

    // ---------- import and export ----------
    public string PasteText { get => _pasteText; set { if (Set(ref _pasteText, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    public ICommand ImportFileCommand { get; }
    public ICommand ImportPasteCommand { get; }
    public ICommand ExportCommand { get; }

    async Task ImportFileAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Txt.EqImportDialogTitle, Filter = Txt.EqFileFilter };
        if (dialog.ShowDialog() != true) return;
        var path = dialog.FileName;
        byte[] bytes;
        try { bytes = await Task.Run(() => new FileInfo(path).Length > MaxImportBytes ? throw new InvalidDataException(Txt.EqImportTooBigKb(MaxImportBytes / 1024)) : File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Toasts.Show(Txt.EqImportFailed(ex.Message), ToastKind.Error);
            return;
        }
        var name = Path.GetFileNameWithoutExtension(path);
        if (name.EndsWith(" ParametricEQ", StringComparison.OrdinalIgnoreCase)) name = name[..^" ParametricEQ".Length]; // AutoEq's file: the model's name
        Import(EqImport.Accept(bytes, MaxImportBytes), name, pasted: false);
    }

    const int MaxImportBytes = 1 << 20;

    /// <summary>A new profile, made the active one, or the reason it was refused; the lines it left out go to a warning.</summary>
    bool Import(EqAccepted read, string name, bool pasted, Func<string, string>? done = null)
    {
        if (!CanEdit) return false;
        if (read.Profile is not { } profile)
        {
            Toasts.Show(read.Refused ?? Txt.EqImportNothing, ToastKind.Error);
            return false;
        }
        profile.Name = UniqueName(name);
        if (pasted) PasteText = "";
        Add(profile, (done ?? Txt.EqImported)(profile.Name));
        if (read.Ignored.Count > 0) Toasts.Show(Txt.EqImportIgnored(read.Ignored), ToastKind.Warning);
        return true;
    }

    // ---------- Find my headphones (decision 0057): the list on a click, the search on this PC, the model's file on a click ----------
    static List<HeadphoneModel>? s_models; // shortcut: kept for this run of the Toolbox only, never written to disk; a new run asks again
    /// <summary>How the requests go out (tests answer here instead of the network).</summary>
    internal static Func<HttpMessageHandler> Handler = HeadphoneCorrections.NewHandler;
    internal static string ListHash = HeadphoneCorrections.ListSha256;
    internal static void ForgetModels() => s_models = null;
    bool _finding, _fetching;
    string _findQuery = "";
    string? _findStatus;
    IReadOnlyList<HeadphoneModel> _findResults = [];
    HeadphoneModel? _findPick;

    public ICommand FindCommand { get; }
    public ICommand AddCorrectionCommand { get; }
    public ICommand CloseFindCommand { get; }
    /// <summary>Headphones are a playback device's: a microphone has no Find.</summary>
    public bool CanFind => !IsRecording;
    public bool IsFinding { get => _finding; set => Set(ref _finding, value); }
    public bool IsFetching { get => _fetching; private set { if (Set(ref _fetching, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string? FindStatus { get => _findStatus; private set => Set(ref _findStatus, value); }
    public IReadOnlyList<HeadphoneModel> FindResults { get => _findResults; private set => Set(ref _findResults, value); }
    public HeadphoneModel? FindPick { get => _findPick; set { if (Set(ref _findPick, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string FindQuery
    {
        get => _findQuery;
        set { if (Set(ref _findQuery, value ?? "")) Filter(); }
    }

    void Filter()
    {
        if (s_models is null) return;
        FindResults = HeadphoneCorrections.Search(s_models, _findQuery);
        FindPick = FindResults.Count == 1 ? FindResults[0] : FindResults.Contains(_findPick!) ? _findPick : null;
        FindStatus = _findQuery.Trim().Length == 0 ? Txt.EqFindTypeModel(s_models.Count) : FindResults.Count == 0 ? Txt.EqFindNone : null;
    }

    /// <summary>Opens the search; the first time in this run, the click downloads the list of models.</summary>
    internal async Task FindAsync()
    {
        IsFinding = true;
        if (s_models is null)
        {
            IsFetching = true;
            FindStatus = Txt.EqFindLoading;
            try
            {
                using var handler = Handler();
                var bytes = await HeadphoneCorrections.FetchAsync(handler, HeadphoneCorrections.ListUrl, HeadphoneCorrections.MaxListBytes, CancellationToken.None);
                s_models = await Task.Run(() => HeadphoneCorrections.ReadList(bytes, ListHash));
            }
            catch (HeadphoneFetchException ex) { FindStatus = ex.Message; return; }
            finally { IsFetching = false; }
        }
        Filter();
    }

    /// <summary>Downloads the chosen model's file and adds it as a profile, through the same checks as a file the user imports.</summary>
    internal async Task AddCorrectionAsync()
    {
        if (_findPick is not { } model) return;
        IsFetching = true;
        FindStatus = Txt.EqFindAdding(model.Name);
        try
        {
            using var handler = Handler();
            var bytes = await HeadphoneCorrections.FetchAsync(handler, HeadphoneCorrections.FileUrl(model), HeadphoneCorrections.MaxFileBytes, CancellationToken.None);
            var read = EqImport.Accept(bytes, HeadphoneCorrections.MaxFileBytes);
            if (read.Refused is { } why) { FindStatus = why; return; }
            if (HeadphoneCorrections.TooLoud(read.Profile!) is { } loud) { FindStatus = loud; return; }
            if (Import(read, model.Name, pasted: false, name => Txt.EqFindAdded(name, model.Source))) { FindStatus = null; IsFinding = false; }
        }
        catch (HeadphoneFetchException ex) { FindStatus = ex.Message; }
        finally { IsFetching = false; }
    }

    void Export()
    {
        var p = _profile!;
        var invalid = Path.GetInvalidFileNameChars();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Txt.EqExportDialogTitle, Filter = Txt.EqFileFilter, DefaultExt = ".txt",
            FileName = string.Concat(p.Name.Select(c => invalid.Contains(c) ? '_' : c)) + ".txt",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, EqImport.Export(p));
            Toasts.Show(Txt.EqExported(p.Name, dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toasts.Show(Txt.EqExportFailed(ex.Message), ToastKind.Error);
        }
    }
}

