using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// One audio device's settings: default device, volume and mute, format, exclusive mode and enhancements. The constructor reads
/// nothing; <see cref="RefreshAsync"/> reads the device and the formats it takes. Each control writes its own change once (off the UI
/// thread, one at a time), then the device is read back and a toast says what it has. The Audio page's two tabs show it
/// (its template is in Views/AudioTemplates.xaml). Create it on the UI thread: the volume's pause timer runs there.
/// </summary>
public sealed class AudioDeviceSettingsViewModel : ObservableObject
{
    readonly SemaphoreSlim _gate = new(1, 1); // reads and writes in the order they came
    readonly IAudioService _svc;
    readonly DispatcherTimer _volumeTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    AudioDevice _device;
    IReadOnlyList<AudioFormat> _supported = Array.Empty<AudioFormat>(), _formats;
    AudioFormat? _chosen;
    int _volume;
    bool _selected, _gone;
    string? _error;

    public AudioDeviceSettingsViewModel(AudioDevice device) : this(device, new RealAudioService()) { }

    /// <summary>The service that reads and changes the device, given so that tests run without Windows' audio endpoints.</summary>
    internal AudioDeviceSettingsViewModel(AudioDevice device, IAudioService service)
    {
        _svc = service;
        _device = device;
        _volume = AudioSettings.Percent(device.Volume);
        _formats = AudioSettings.FormatChoices(_supported, device.Format);
        _chosen = device.Format;
        // The slider only moves the number; the write comes once it rests for a moment.
        _volumeTimer.Tick += (_, _) => OnVolumeRested();
        MakeDefaultCommand = new AsyncCommand(() => Write(Txt.AudioMakeDefault, id => _svc.SetDefault(id, false), d => d.Default, DefaultState),
            () => !_gone && !_device.Default);
        MakeCommunicationsCommand = new AsyncCommand(() => Write(Txt.AudioMakeCommunications, id => _svc.SetDefault(id, true), d => d.DefaultCommunications, DefaultState),
            () => !_gone && !_device.DefaultCommunications);
        ToggleMuteCommand = new AsyncCommand(() =>
        {
            var mute = !_device.Muted;
            return Write(Txt.AudioMute, id => _svc.SetMute(id, mute), d => d.Muted == mute, d => Txt.AudioMuteState(d.Muted));
        }, () => !_gone);
        ApplyFormatCommand = new AsyncCommand(() => _chosen is { } f
            ? Write(Txt.AudioFormatTitle, id => _svc.SetFormat(id, f), d => d.Format == f, d => Txt.AudioFormatText(d.Format))
            : Task.CompletedTask, () => !_gone && _chosen is not null && _chosen != _device.Format);
        ToggleExclusiveCommand = new AsyncCommand(() => Exclusive(!ExclusiveAllowed, _device.ExclusivePriority ?? true), () => !_gone && HasExclusive);
        TogglePriorityCommand = new AsyncCommand(() => Exclusive(true, !ExclusivePriority), () => !_gone && ExclusiveAllowed);
        ToggleEnhancementsCommand = new AsyncCommand(() =>
        {
            var off = !EnhancementsOff;
            return Write(Txt.AudioEnhancementsTitle, id => _svc.SetEnhancementsOff(id, off), d => d.EnhancementsOff == off, d => Txt.AudioEnhancementsState(d.EnhancementsOff));
        }, () => !_gone && HasEnhancements);
    }

    /// <summary>The slider rested: writes the volume it shows, unless that is what the device already has. The timer's tick; tests call it directly.</summary>
    internal void OnVolumeRested()
    {
        _volumeTimer.Stop();
        var level = _volume;
        if (_gone || level == AudioSettings.Percent(_device.Volume)) return;
        MainViewModel.Fire(Write(Txt.AudioVolumeTitle, id => _svc.SetVolume(id, level / 100f),
            d => AudioSettings.Percent(d.Volume) == level, d => Txt.AudioVolumeState(AudioSettings.Percent(d.Volume))));
    }

    /// <summary>After every write and its read-back (also a failed one): the Audio page lists the devices again (another one may have lost the default).</summary>
    public event EventHandler? Applied;

    public string Id => _device.Id;
    public string Name => _device.Name;
    public AudioFlow Flow => _device.Flow;
    public string FlowText => _device.Flow == AudioFlow.Playback ? Txt.AudioPlaybackDevice : Txt.AudioRecordingDevice;
    public string Glyph => _device.Flow == AudioFlow.Playback ? "" : ""; // speakers, microphone
    public string Sub => Txt.AudioRowText(_device);
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    public bool IsGone => _gone;
    public string? Error { get => _error; private set => Set(ref _error, value); }

    public bool IsDefault => _device.Default;
    public bool IsCommunications => _device.DefaultCommunications;
    public string DefaultText => Txt.AudioDefaultLine(_device.Default, _device.DefaultCommunications);
    public ICommand MakeDefaultCommand { get; }
    public ICommand MakeCommunicationsCommand { get; }

    /// <summary>The slider's value in percent: the last read, or the one waiting to be written.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            var v = (int)Math.Clamp(Math.Round(value), 0, 100);
            if (!Set(ref _volume, v)) return;
            Raise(nameof(VolumeText));
            _volumeTimer.Stop();
            _volumeTimer.Start();
        }
    }
    public string VolumeText => Txt.AudioVolumeText(_volume);
    public bool Muted => _device.Muted;
    public ICommand ToggleMuteCommand { get; }

    public bool HasFormat => _device.Format is not null;
    public IReadOnlyList<AudioFormat> Formats => _formats;
    public bool FormatOnly => _formats.Count <= 1;
    /// <summary>The format picked in the list; only Apply writes it.</summary>
    public AudioFormat? ChosenFormat
    {
        get => _chosen;
        set { if (value is not null && Set(ref _chosen, value)) CommandManager.InvalidateRequerySuggested(); } // a list being swapped sets null
    }
    public ICommand ApplyFormatCommand { get; }

    public bool HasExclusive => _device.ExclusiveAllowed is not null;
    public bool ExclusiveAllowed => _device.ExclusiveAllowed == true;
    public bool ExclusivePriority => ExclusiveAllowed && _device.ExclusivePriority == true;
    public ICommand ToggleExclusiveCommand { get; }
    public ICommand TogglePriorityCommand { get; }

    /// <summary>Null on a device without enhancements (no effects to turn off).</summary>
    public bool HasEnhancements => _device.EnhancementsOff is not null;
    public bool EnhancementsOff => _device.EnhancementsOff == true;
    public ICommand ToggleEnhancementsCommand { get; }
    /// <summary>The closed Advanced group's header.</summary>
    public string AdvancedSummary => Txt.AudioAdvancedSummary(_device.ExclusiveAllowed, _device.EnhancementsOff);
    public override string ToString() => Name; // UI Automation names a list's item by this

    /// <summary>Reads the device and the formats it takes (COM, off the UI thread).</summary>
    public async Task RefreshAsync()
    {
        await _gate.WaitAsync();
        try { await ReadAsync(formats: true); }
        finally { _gate.Release(); }
    }

    async Task ReadAsync(bool formats)
    {
        var id = Id;
        try
        {
            var (read, supported) = await Task.Run(() =>
            {
                var d = _svc.Read(id);
                return (d, formats && d is not null ? SupportedFormats(id) : null);
            });
            if (read is null) { Gone(); return; }
            if (supported is not null) _supported = supported;
            Error = null;
            Show(read);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or COMException or InvalidCastException)
        {
            Log.Warn($"Audio: reading {Name} failed: {ex.Message}");
            Error = Txt.AudioReadFailed(ex.Message);
        }
    }

    List<AudioFormat>? SupportedFormats(string id)
    {
        try { return _svc.SupportedFormats(id); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or InvalidCastException)
        {
            Log.Warn($"Audio: reading the formats of {id} failed: {ex.Message}");
            return null; // the current format is still offered
        }
    }

    /// <summary>The page's list read: the same device as read just now.</summary>
    internal AudioDeviceSettingsViewModel Update(AudioDevice device)
    {
        Show(device);
        return this;
    }

    /// <summary>
    /// The only place that changes the device: the write, then the read-back, both off the UI thread; the toast says what the device
    /// has (a warning when it isn't what was asked).
    /// </summary>
    async Task Write(string setting, Action<string> write, Func<AudioDevice, bool> took, Func<AudioDevice, string> state)
    {
        await _gate.WaitAsync();
        var id = Id;
        try
        {
            Log.Info($"Audio: {Name}: {setting}.");
            var read = await Task.Run(() => { write(id); return _svc.Read(id); });
            if (read is null)
            {
                Gone();
                Toasts.Show(Txt.AudioFailed(Name, setting, Txt.AudioGone), ToastKind.Error);
            }
            else
            {
                Show(read);
                if (took(read)) Toasts.Show(Txt.AudioApplied(read.Name, state(read)));
                else
                {
                    Toasts.Show(Txt.AudioNotConfirmed(read.Name, setting, state(read)), ToastKind.Warning);
                    Log.Warn($"Audio: {Name}: {setting} not confirmed: {state(read)}.");
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or COMException or InvalidCastException)
        {
            Log.Warn($"Audio: {Name}: {setting} failed: {ex.Message}");
            Toasts.Show(Txt.AudioFailed(Name, setting, ex.Message), ToastKind.Error);
            await ReadAsync(formats: false); // the controls go back to what the device has
        }
        finally
        {
            _gate.Release();
            Raise(string.Empty); // a switch the click moved shows the read-back, also when the value didn't change
        }
        Applied?.Invoke(this, EventArgs.Empty);
    }

    Task Exclusive(bool allow, bool priority) => Write(Txt.AudioExclusiveTitle, id => _svc.SetExclusive(id, allow, priority),
        d => AudioSettings.ExclusiveTook(d, allow, priority), d => Txt.AudioExclusiveState(d.ExclusiveAllowed, d.ExclusivePriority));

    static string DefaultState(AudioDevice d) => Txt.AudioDefaultState(d.Default, d.DefaultCommunications);

    void Show(AudioDevice read)
    {
        var picked = _chosen is not null && _chosen != _device.Format; // chosen in the list, not applied (or not taken)
        _device = read;
        if (!_volumeTimer.IsEnabled) _volume = AudioSettings.Percent(read.Volume); // a value waiting to be written stays on the slider
        var formats = AudioSettings.FormatChoices(_supported, read.Format);
        if (!formats.SequenceEqual(_formats)) _formats = formats;
        // Otherwise the list follows the device, also when another program changed its format.
        _chosen = picked && _formats.Contains(_chosen!) ? _chosen : read.Format;
        Raise(string.Empty);
        CommandManager.InvalidateRequerySuggested();
    }

    void Gone()
    {
        _gone = true;
        _volumeTimer.Stop();
        Error = Txt.AudioGone;
        Raise(nameof(IsGone));
        CommandManager.InvalidateRequerySuggested();
    }
}

/// <summary>
/// Audio: the active playback and recording devices (as Windows enumerates them) and the selected one's settings. Reading only;
/// every change comes from a control of the selected device.
/// </summary>
public sealed class AudioPageViewModel : PageViewModel
{
    List<AudioDeviceSettingsViewModel> _devices = new();
    AudioDeviceSettingsViewModel? _selected;
    string? _loadError;
    bool _loaded, _swapping;

    readonly IAudioService _svc;

    public AudioPageViewModel() : this(new RealAudioService()) { }

    /// <summary>The service that lists and changes the devices, given so that tests run without Windows' audio endpoints.</summary>
    internal AudioPageViewModel(IAudioService service) : base("audio", Txt.PageAudio, "", Txt.PageAudioSubtitle)
    {
        _svc = service;
        _tab = Tabs[0];
        SelectCommand = new RelayCommand(p =>
        {
            if (p is not AudioDeviceSettingsViewModel d || d == _selected) return;
            Selected = d;
            MainViewModel.Fire(d.RefreshAsync()); // its formats
        });
    }

    /// <summary>The devices stay on top; the selected one's settings scroll under them.</summary>
    public override bool ScrollsItself => true;
    public ICommand SelectCommand { get; }

    // ---------- the tabs: the playback devices, the recording devices, and the equalizer (KOS Equalizer before Phase 17) ----------

    EqualizerPageViewModel? _equalizer;
    TabViewModel _tab = null!;
    public IReadOnlyList<TabViewModel> Tabs { get; } = [new(Txt.AudioPlaybackTab, []), new(Txt.AudioRecordingTab, []), new(Txt.AudioEqualizerTab, [])];
    public TabViewModel SelectedTab
    {
        get => _tab;
        set
        {
            if (value is null || !Set(ref _tab, value)) return;
            RaiseTab();
            if (!ShowsEqualizer) Selected = Pick(TabFlow); // the tab's default device (none on a tab without devices)
            MainViewModel.Fire(RefreshAsync()); // the tab's real state, as a visit of the page reads it
        }
    }
    public bool ShowsEqualizer => ReferenceEquals(_tab, Tabs[2]);
    AudioFlow TabFlow => ReferenceEquals(_tab, Tabs[1]) ? AudioFlow.Recording : AudioFlow.Playback;
    void RaiseTab()
    {
        foreach (var n in new[] { nameof(ShowsEqualizer), nameof(Equalizer), nameof(IsEmpty) }) Raise(n);
        RaiseDevices();
    }
    /// <summary>
    /// The list takes the tab's devices. While it lets go of an item that isn't among them it asks which one is chosen: it is told none,
    /// then the real one (told the real one while it is letting go, it keeps the value and shows nothing chosen).
    /// </summary>
    void RaiseDevices()
    {
        _swapping = true;
        Raise(nameof(Devices));
        _swapping = false;
        Raise(nameof(SelectedDevice));
    }
    AudioDeviceSettingsViewModel? Pick(AudioFlow flow) => _devices.FirstOrDefault(d => d.Flow == flow && d.IsDefault) ?? _devices.FirstOrDefault(d => d.Flow == flow);
    /// <summary>Made on the first visit of its tab (it reads only then).</summary>
    public EqualizerPageViewModel? Equalizer => ShowsEqualizer ? _equalizer ??= new EqualizerPageViewModel() : _equalizer;
    /// <summary>The equalizer if its tab was ever opened (the window waits for its edits before closing).</summary>
    internal EqualizerPageViewModel? OpenedEqualizer => _equalizer;
    /// <summary>"--equalizer" (KOS Engine's tray): the Equalizer tab, without reading it (the page's visit or <see cref="MainViewModel.OpenEqualizer"/> does).</summary>
    internal void ShowEqualizer()
    {
        if (Set(ref _tab, Tabs[2], nameof(SelectedTab))) RaiseTab();
    }
    /// <summary>The devices of the tab on screen.</summary>
    public IReadOnlyList<AudioDeviceSettingsViewModel> Devices => _devices.Where(d => d.Flow == TabFlow).ToList();
    public IReadOnlyList<AudioDeviceSettingsViewModel> Playback => _devices.Where(d => d.Flow == AudioFlow.Playback).ToList();
    public IReadOnlyList<AudioDeviceSettingsViewModel> Recording => _devices.Where(d => d.Flow == AudioFlow.Recording).ToList();
    public bool HasPlayback => _devices.Any(d => d.Flow == AudioFlow.Playback);
    public bool HasRecording => _devices.Any(d => d.Flow == AudioFlow.Recording);
    /// <summary>The tab has no device (a PC without a microphone still has its Recording tab).</summary>
    public bool IsEmpty => _loaded && _loadError is null && !_devices.Any(d => d.Flow == TabFlow);
    public string? LoadError { get => _loadError; private set => Set(ref _loadError, value); }

    public AudioDeviceSettingsViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!Set(ref _selected, value)) return;
            foreach (var d in _devices) d.IsSelected = ReferenceEquals(d, value);
            // The tab follows the device: the selection moved to the other kind because the tab's last device went away.
            if (value is not null && !ShowsEqualizer && value.Flow != TabFlow && Set(ref _tab, Tabs[value.Flow == AudioFlow.Recording ? 1 : 0], nameof(SelectedTab))) RaiseTab();
            Raise(nameof(SelectedDevice));
        }
    }
    /// <summary>The list's chosen device; choosing one reads its formats. The list lets go of its item while it takes a new read: that is not a choice.</summary>
    public AudioDeviceSettingsViewModel? SelectedDevice { get => _swapping ? null : _selected; set => SelectCommand.Execute(value); }

    public override Task RefreshAsync() => ShowsEqualizer ? Equalizer!.RefreshAsync() : ListAsync(readSelected: true);

    /// <summary>
    /// Lists the devices again; those still there keep their view model (the selected panel stays as it is). The selected device is read
    /// again (with its formats) when asked or when the selection moved.
    /// </summary>
    async Task ListAsync(bool readSelected)
    {
        // one read at a time, in order: a tab change fires a read, and an older read finishing last would put back what it saw
        await _listing.WaitAsync();
        try { await ListOnceAsync(readSelected); }
        finally { _listing.Release(); }
    }

    readonly SemaphoreSlim _listing = new(1, 1);

    async Task ListOnceAsync(bool readSelected)
    {
        List<AudioDevice> list;
        try
        {
            list = await Task.Run(_svc.List);
            LoadError = null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or InvalidCastException)
        {
            Log.Error("Reading audio devices failed", ex);
            list = new();
            LoadError = Txt.AudioReadFailed(ex.Message);
        }
        var old = _devices.ToDictionary(d => d.Id);
        var first = !_loaded;
        _devices = list.Select(d => old.TryGetValue(d.Id, out var vm) ? vm.Update(d) : New(d)).ToList();
        _loaded = true;
        foreach (var n in new[] { nameof(Playback), nameof(Recording), nameof(HasPlayback), nameof(HasRecording), nameof(IsEmpty) }) Raise(n);
        RaiseDevices();
        // The selected device if it is still there, else the tab's default one. A device that went away without another of its kind
        // (and the first read) falls back to the default playback device; a tab opened without devices stays empty.
        var next = _selected is { } s && _devices.Contains(s) ? s
            : Pick(TabFlow) ?? (_selected is not null || first ? Pick(AudioFlow.Playback) ?? _devices.FirstOrDefault() : null);
        var moved = next != _selected;
        Selected = next;
        if (next is not null && (readSelected || moved)) await next.RefreshAsync();
    }

    AudioDeviceSettingsViewModel New(AudioDevice d)
    {
        var vm = new AudioDeviceSettingsViewModel(d, _svc);
        vm.Applied += (_, _) => MainViewModel.Fire(ListAsync(readSelected: false));
        return vm;
    }
}
