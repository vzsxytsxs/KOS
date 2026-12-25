using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// The Phone page's Power card: power from the phone (shut down, restart, sleep, lock) behind its own switch, off by default, and
/// whether the phone's Wake PC can work: each connected adapter's Wake on Magic Packet, turned back on here when KOS's network setup
/// (or anything else) turned it off.
/// </summary>
public sealed partial class PhonePageViewModel
{
    IReadOnlyList<WakeRow> _wake = [];

    public bool PowerOn => _state.PowerEnabled;
    public string PowerToggleText => PowerOn ? Txt.PhonePowerTurnOff : Txt.PhonePowerTurnOn;
    public string PowerStatus => PowerOn ? Txt.PhonePowerOnText : Txt.PhonePowerOffText;
    public ICommand PowerToggleCommand => _powerToggle ??= new AsyncCommand(() => Change(() => _svc.SetPower(!PowerOn), () => PowerOn ? Txt.PhonePowerTurnedOn : Txt.PhonePowerTurnedOff), () => !_busy && !NeedsAdmin);
    ICommand? _powerToggle;

    public bool ShotOn => _state.ShotEnabled;
    public string ShotToggleText => ShotOn ? Txt.PhoneShotTurnOff : Txt.PhoneShotTurnOn;
    public string ShotStatus => ShotOn ? Txt.PhoneShotOnText : Txt.PhoneShotOffText;
    public ICommand ShotToggleCommand => _shotToggle ??= new AsyncCommand(() => Change(() => _svc.SetShot(!ShotOn), () => ShotOn ? Txt.PhoneShotTurnedOn : Txt.PhoneShotTurnedOff), () => !_busy && !NeedsAdmin);
    ICommand? _shotToggle;

    public bool ClipOn => _state.ClipEnabled;
    public string ClipToggleText => ClipOn ? Txt.PhoneClipTurnOff : Txt.PhoneClipTurnOn;
    public string ClipStatus => ClipOn ? Txt.PhoneClipOnText : Txt.PhoneClipOffText;
    public ICommand ClipToggleCommand => _clipToggle ??= new AsyncCommand(() => Change(() => _svc.SetClip(!ClipOn), () => ClipOn ? Txt.PhoneClipTurnedOn : Txt.PhoneClipTurnedOff), () => !_busy && !NeedsAdmin);
    ICommand? _clipToggle;

    public bool PanelOn => _state.PanelEnabled;
    public string PanelToggleText => PanelOn ? Txt.PhonePanelTurnOff : Txt.PhonePanelTurnOn;
    /// <summary>What was read back: what is missing first, then off, waiting for the app, or the phone connected.</summary>
    public string PanelStatus =>
        !IsOn ? Txt.PhonePanelNoApi
        : !_svc.KosStartChosen() ? Txt.PhonePanelNoStart
        : !PanelOn ? Txt.PhonePanelOffText
        : _check is { Listening: true } && _state.Devices.FirstOrDefault(d => d.Id == _state.PanelDevice) is { } phone ? Txt.PhonePanelConnected(phone.Name)
        : Txt.PhonePanelWaiting;
    public ICommand PanelToggleCommand => _panelToggle ??= new AsyncCommand(() => Change(() => _svc.SetPanel(!PanelOn), () => PanelOn ? Txt.PhonePanelTurnedOn : Txt.PhonePanelTurnedOff), () => !_busy && !NeedsAdmin);
    ICommand? _panelToggle;

    public IReadOnlyList<WakeRow> Wake { get => _wake; private set { Set(ref _wake, value); Raise(nameof(NoWake)); } }
    public bool NoWake => _wake.Count == 0;

    void ShowPower()
    {
        foreach (var name in new[] { nameof(PowerOn), nameof(PowerToggleText), nameof(PowerStatus), nameof(ShotOn), nameof(ShotToggleText), nameof(ShotStatus), nameof(ClipOn), nameof(ClipToggleText), nameof(ClipStatus), nameof(PanelOn), nameof(PanelToggleText), nameof(PanelStatus) }) Raise(name);
    }

    /// <summary>Read once with the page (each adapter's properties take a moment), again after turning one on.</summary>
    async Task LoadWakeAsync()
    {
        try { Wake = (await Task.Run(_svc.Wake)).Select(w => new WakeRow(w, new AsyncCommand(() => TurnWakeOnAsync(w), () => !_busy))).ToList(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { Wake = []; KosToolbox.Core.Persistence.Log.Warn($"Phone: the adapters' Wake on Magic Packet can't be read: {ex.Message}"); }
    }

    async Task TurnWakeOnAsync(WakeStatus w)
    {
        _busy = true;
        try
        {
            var reboot = await _svc.TurnWakeOnAsync(w.InstanceId);
            Toasts.Show(reboot ? Txt.PhoneWakeTurnedOnReboot(w.Name) : Txt.PhoneWakeTurnedOn(w.Name), reboot ? ToastKind.Warning : ToastKind.Success);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            await LoadWakeAsync();
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

/// <summary>One adapter on the Power card: its name, whether Wake on Magic Packet and the driver's wake from shut down are on (and who
/// turned them off), Turn on when either is off.</summary>
public sealed class WakeRow(WakeStatus status, ICommand turnOn)
{
    public string Name { get; } = status.Name;
    public string Line { get; } = Txt.PhoneWakeLine(status.On, status.OffByKos);
    /// <summary>Null (hidden) where the driver has no shutdown switch of its own.</summary>
    public string? ShutdownLine { get; } = status.Shutdown is { } s ? Txt.PhoneWakeShutdownLine(s, status.ShutdownOffByKos) : null;
    public bool HasShutdownLine => ShutdownLine is not null;
    public bool CanTurnOn { get; } = status.CanTurnOn;
    public ICommand TurnOnCommand { get; } = turnOn;
}
