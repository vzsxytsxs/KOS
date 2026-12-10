using System.Globalization;
using System.IO;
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
/// KOS Equalizer: the playback and recording devices (and any it's still on for that aren't connected) in a list, the selected one under it.
/// A visit only reads: the profiles (%ProgramData%\TheKOS\Audio\equalizer.json), each device and KOS Equalizer's state on it. Each
/// click changes one thing and reads it back; edits of the numbers are saved and played once they rest for 300 ms.
/// </summary>
public sealed class EqualizerPageViewModel : PageViewModel
{
    // What the page reads; the ui-shot probe swaps them for samples (the config and journal must be admin-owned, which a sample isn't).
    public static Func<List<AudioDevice>> ListDevices { get; set; } = AudioDevices.List;
    public static Func<IReadOnlyList<EqEndpointRecord>> JournalEndpoints { get; set; } = () => EqRegistration.LoadJournal().Endpoints;
    /// <summary>The profiles, the registration and the endpoints' effects are the administrators' (KOS Equalizer always ran elevated).</summary>
    public static Func<bool> IsAdmin { get; set; } = () => KosToolbox.Core.Execution.Elevation.IsAdmin;
    public static Func<string, EqStatus> ReadStatus { get; set; } = EqRegistration.Status;
    public static Func<EqConfig> LoadConfig { get; set; } = EqConfig.Load;

    readonly SemaphoreSlim _gate = new(1, 1); // the config, the settings files and the registration: one change at a time
    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    List<EqDeviceViewModel> _devices = new();
    EqDeviceViewModel? _selected, _pending;
    string? _listError;
    bool _loaded, _bypassed;
    AsyncCommand? _master;

    public EqualizerPageViewModel() : base("equalizer", Txt.PageEqualizer, "", Txt.PageEqualizerSubtitle) // equalizer sliders
    {
        _debounce.Tick += (_, _) => MainViewModel.Fire(FlushAsync());
        SelectCommand = new RelayCommand(p => { if (p is EqDeviceViewModel d && d != _selected) MainViewModel.Fire(SelectAsync(d)); });
    }

    /// <summary>The device and its state stay on top; the selected device scrolls under them.</summary>
    public override bool ScrollsItself => true;

    // The header's master switch: off plays every device flat (EqConfig.SetBypass); the registration and the profiles stay.
    public override ICommand? MasterCommand => _master ??= new AsyncCommand(ToggleMasterAsync, () => Config is not null && !IsBusy);
    public override bool MasterOn => !_bypassed;
    public override string? MasterText => _bypassed ? Txt.EqMasterOff : Txt.EqMasterOn;
    public override string? MasterTooltip => Txt.EqMasterTip;
    internal bool Bypassed => _bypassed;

    async Task ToggleMasterAsync()
    {
        var bypass = !_bypassed;
        string? error = null;
        List<string> differ = [];
        try { differ = await RunExclusiveAsync(() => EqConfig.SetBypass(bypass)); } // the devices whose file reads back otherwise
        catch (Exception ex)
        {
            Log.Error($"Equalizer: turning every device {(bypass ? "off" : "on")} failed", ex);
            error = ex.Message;
        }
        await ListAsync(readSelected: false, profiles: false); // the switch and every device as read now
        if (error is null && _bypassed == bypass && differ.Count == 0) Toasts.Show(bypass ? Txt.EqMasterTurnedOff : Txt.EqMasterTurnedOn);
        else if (error is null && _bypassed == bypass) Toasts.Show(Txt.EqMasterNotAll(bypass, differ), ToastKind.Warning);
        else Toasts.Show(Txt.EqMasterFailed(error ?? MasterText!), error is null ? ToastKind.Warning : ToastKind.Error);
    }
    public ICommand SelectCommand { get; }
    public IReadOnlyList<EqDeviceViewModel> Devices => _devices;
    public IReadOnlyList<EqDeviceViewModel> PlaybackDevices => _devices.Where(d => !d.IsRecording).ToList();
    public IReadOnlyList<EqDeviceViewModel> RecordingDevices => _devices.Where(d => d.IsRecording).ToList();
    public bool HasRecording => _devices.Any(d => d.IsRecording);
    public bool IsEmpty => _loaded && _devices.Count == 0 && _listError is null;
    public string? ListError { get => _listError; private set => Set(ref _listError, value); }
    public EqDeviceViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!Set(ref _selected, value)) return;
            foreach (var d in _devices) d.IsSelected = ReferenceEquals(d, value);
            Raise(nameof(SelectedDevice));
        }
    }
    /// <summary>The list's chosen device: a choice on screen selects it as a click on the old list did (a new read keeps the same view models, so
    /// the list needs no help to keep showing it).</summary>
    public EqDeviceViewModel? SelectedDevice { get => _selected; set => SelectCommand.Execute(value); }

    /// <summary>Null when it couldn't be read: then nothing is saved (an empty one would replace it).</summary>
    internal EqConfig? Config { get; private set; }
    internal string? ConfigError { get; private set; }
    /// <summary>A turn on or off is running.</summary>
    internal bool IsBusy => _devices.Any(d => d.IsBusy);
    /// <summary>Nothing waits to be saved and nothing is being written.</summary>
    internal bool Idle => _pending is null && _gate.CurrentCount == 1;

    /// <summary>KOS Toolbox isn't elevated: nothing is read, the tab says so and offers the restart (as the Phone page does).</summary>
    public bool NeedsAdmin { get; } = !IsAdmin();
    public ICommand RestartAsAdminCommand { get; } = new RelayCommand(SettingsViewModel.RestartAsAdmin);

    public override async Task RefreshAsync()
    {
        if (NeedsAdmin) return;
        await FlushAsync(); // edits waiting for their pause are saved before the config is read again
        await _gate.WaitAsync();
        try
        {
            Config = await Task.Run(LoadConfig);
            ConfigError = null;
        }
        catch (Exception ex)
        {
            Log.Error("Equalizer: reading the profiles failed", ex);
            (Config, ConfigError) = (null, Txt.EqConfigFailed(ex.Message));
        }
        finally { _gate.Release(); }
        foreach (var d in _devices) d.ShowProfiles(); // the new read's profiles now, before an edit could land on the old ones
        await ListAsync(readSelected: true, profiles: false);
    }

    sealed record DeviceRead(string Id, string Name, AudioDevice? Device, EqStatus? Status, string? StatusError);

    /// <summary>
    /// Lists the devices again; those still there keep their view model. <paramref name="profiles"/>: the config was read again, so
    /// every device shows its profiles from it. The selected device is read again (with its formats) when asked or when it moved.
    /// </summary>
    internal async Task ListAsync(bool readSelected, bool profiles)
    {
        var (reads, error, gamemode, bypassed) = await Task.Run(ReadDevices);
        ListError = error;
        _bypassed = bypassed; // before the devices' notes are raised
        Raise(nameof(MasterOn));
        Raise(nameof(MasterText));
        var old = _devices;
        _devices = reads.Select(r =>
        {
            var vm = old.FirstOrDefault(o => o.Id == r.Id && o.IsConnected == (r.Device is not null))?.Update(r.Device);
            if (vm is null || profiles) (vm ??= new EqDeviceViewModel(this, r.Id, r.Name, r.Device)).ShowProfiles();
            vm.Show(r.Status, r.StatusError, gamemode);
            return vm;
        }).ToList();
        _loaded = true;
        Raise(nameof(Devices));
        Raise(nameof(PlaybackDevices));
        Raise(nameof(RecordingDevices));
        Raise(nameof(HasRecording));
        Raise(nameof(IsEmpty));
        var next = _selected is { } s && _devices.Contains(s) ? s : _devices.FirstOrDefault(d => d.Settings?.IsDefault == true) ?? _devices.FirstOrDefault();
        var moved = next != _selected;
        Selected = next;
        if (next?.Settings is { } settings && (readSelected || moved)) await settings.RefreshAsync();
    }

    /// <summary>Off the UI thread: the playback and recording devices, the journal's devices that aren't among them, and each one's state.</summary>
    static (List<DeviceRead> Reads, string? Error, bool Gamemode, bool Bypassed) ReadDevices()
    {
        var errors = new List<string>();
        var devices = new List<AudioDevice>();
        try { devices = ListDevices().Where(d => d.Flow is AudioFlow.Playback or AudioFlow.Recording).ToList(); }
        catch (Exception ex)
        {
            Log.Error("Equalizer: listing the audio devices failed", ex);
            errors.Add(Txt.AudioReadFailed(ex.Message));
        }
        IReadOnlyList<EqEndpointRecord> records = [];
        try { records = JournalEndpoints(); }
        catch (Exception ex)
        {
            Log.Error("Equalizer: reading the registration journal failed", ex);
            errors.Add(Txt.EqJournalFailed(ex.Message));
        }
        // A device KOS Equalizer is on for stays listed when it isn't connected: its record keeps the registration until it's turned off.
        var missing = records.Where(r => !devices.Any(d => EqRegistration.SameEndpoint(d.Id, r.EndpointId))).ToList();
        missing = missing.Where((r, i) => !missing.Take(i).Any(m => EqRegistration.SameEndpoint(m.EndpointId, r.EndpointId))).ToList();
        var reads = devices.Select(d => (d.Id, d.Name, Device: (AudioDevice?)d))
            .Concat(missing.Select(r => (Id: r.EndpointId, r.Name, Device: (AudioDevice?)null)))
            .Select(x =>
            {
                try { return new DeviceRead(x.Id, x.Name, x.Device, ReadStatus(x.Id), null); }
                catch (Exception ex)
                {
                    Log.Warn($"Equalizer: reading the state of {x.Name} failed: {ex.Message}");
                    return new DeviceRead(x.Id, x.Name, x.Device, null, Txt.EqStatusFailed(ex.Message));
                }
            }).ToList();
        bool gamemode, bypassed;
        try { (gamemode, bypassed) = (EqConfig.GamemodeOn, EqConfig.Bypassed); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { (gamemode, bypassed) = (false, false); }
        return (reads, errors.Count == 0 ? null : string.Join(" ", errors), gamemode, bypassed);
    }

    async Task SelectAsync(EqDeviceViewModel d)
    {
        var flush = FlushAsync(); // the other device's edits
        Selected = d;
        await flush;
        await d.ReadStatusAsync();
        if (d.Settings is { } settings) await settings.RefreshAsync();
    }

    // ---------- saving and playing ----------

    /// <summary>An edit of the numbers: saved and played once the edits rest for 300 ms.</summary>
    internal void EditedLater(EqDeviceViewModel d)
    {
        _pending = d;
        _debounce.Stop();
        _debounce.Start();
    }

    /// <summary>The edits waiting for their pause, now; not when the profile has a problem (shown on the page instead).</summary>
    internal async Task FlushAsync()
    {
        _debounce.Stop();
        if (_pending is not { } d) return;
        _pending = null;
        if (d.Problem is null) await SaveAndPlayAsync(d, null);
    }

    /// <summary>A change to the profiles (not to the numbers): saved and played now, with a toast.</summary>
    internal void Apply(EqDeviceViewModel d, string done)
    {
        _debounce.Stop();
        _pending = null; // saved with it
        MainViewModel.Fire(SaveAndPlayAsync(d, done));
    }

    /// <summary>Waits for what's pending and in progress (the window closes after it).</summary>
    internal async Task SettleAsync()
    {
        await FlushAsync();
        await _gate.WaitAsync();
        _gate.Release();
    }

    /// <summary>
    /// Saves the profiles, then what the device should play goes to its settings file (<see cref="EqConfig.Play"/>, which writes
    /// nothing while KOS Equalizer is off for it and reads the file back): off the UI thread, on a copy taken now, one change at a time.
    /// </summary>
    internal async Task SaveAndPlayAsync(EqDeviceViewModel d, string? done)
    {
        if (Config is null) return;
        await _gate.WaitAsync();
        try
        {
            var copy = Copy(Config); // the latest edits; the page goes on editing its own while this one is written
            var (id, on) = (d.Id, d.IsOn);
            var playing = await Task.Run(() =>
            {
                copy.Save();
                var entry = copy.Devices.FirstOrDefault(x => string.Equals(x.EndpointId, id, StringComparison.OrdinalIgnoreCase));
                if (entry is null) return null;
                EqConfig.Play(entry);
                return EqConfig.Bypassed ? null : entry.Playing(EqConfig.GamemodeOn, EqConfig.GamemodeGame)?.Name; // flat while the master switch is off
            });
            if (done is not null) Toasts.Show($"{done} {Txt.EqPlays(d.Name, on, playing)}");
        }
        catch (Exception ex)
        {
            Log.Error($"Equalizer: saving or playing {d.Name}'s profile failed", ex);
            Toasts.Show(Txt.EqApplyFailed(d.Name, ex.Message), ToastKind.Error);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Turning on or off: after the edits waiting, off the UI thread, never during a save.</summary>
    internal async Task<T> RunExclusiveAsync<T>(Func<T> change)
    {
        await FlushAsync();
        await _gate.WaitAsync();
        try { return await Task.Run(change); }
        finally { _gate.Release(); }
    }

    /// <summary>A deep copy (every property, also ones added to the Core later).</summary>
    internal static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
}
