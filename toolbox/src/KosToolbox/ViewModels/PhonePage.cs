using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>What the Phone page reads and changes (fakes in the view-model tests: nothing is turned on there).</summary>
public interface IPhoneService
{
    PhoneApiState Load();
    PhonePairing TurnOn(DateTime now);
    void TurnOff();
    PhonePairing NewPairing(DateTime now);
    bool Revoke(string id);
    Task<PhoneCheck> CheckAsync(int port, bool on, TimeSpan wait);
    string? SaveDeck(DeckButton button);
    void RemoveDeck(string id);
    void MoveDeck(string id, int by);
    void SetTerminal(bool on);
    string? SetTerminalPin(string pin);
    void AllowTerminal(string id, bool allow);
    IReadOnlyList<PhoneTerminal.HistoryLine> TerminalHistory();
    /// <summary>Why the terminal can't open on this PC (an error code), or null.</summary>
    string? TerminalAccountProblem();
    /// <summary>UAC is off and the account is a full administrator's: the terminal still opens (the warning next to its switch).</summary>
    bool TerminalIsAdministrator();
    /// <summary>What the question before turning the terminal on says: EnableLUA is a DWORD 0 (restarted or not), and the account is an administrator's.</summary>
    (bool UacOff, bool Administrator) TerminalRisk();
    /// <summary>Power from the phone: its own switch.</summary>
    void SetPower(bool on);
    void SetShot(bool on);
    void SetClip(bool on);
    /// <summary>The phone's panel beside the quick panel: its own switch, and whether KOS Start (which draws it) is the Start menu.</summary>
    void SetPanel(bool on);
    bool KosStartChosen();
    /// <summary>Each connected physical adapter's Wake on Magic Packet.</summary>
    IReadOnlyList<WakeStatus> Wake();
    /// <summary>Turns it on for that adapter (restarting it); true when Windows asks for a restart.</summary>
    Task<bool> TurnWakeOnAsync(string instanceId);
}

sealed class RealPhoneService : IPhoneService
{
    public PhoneApiState Load() => PhoneApi.Load();
    public PhonePairing TurnOn(DateTime now) => PhoneControl.TurnOn(now);
    public void TurnOff() => PhoneControl.TurnOff();
    public PhonePairing NewPairing(DateTime now) => PhoneControl.NewPairing(now);
    public bool Revoke(string id) => PhoneControl.Revoke(id);
    public Task<PhoneCheck> CheckAsync(int port, bool on, TimeSpan wait) => PhoneControl.CheckAsync(port, on, wait);
    public string? SaveDeck(DeckButton button) => PhoneControl.SaveDeck(button);
    public void RemoveDeck(string id) => PhoneControl.RemoveDeck(id);
    public void MoveDeck(string id, int by) => PhoneControl.MoveDeck(id, by);
    public void SetTerminal(bool on) => PhoneControl.SetTerminal(on);
    public string? SetTerminalPin(string pin) => PhoneControl.SetTerminalPin(pin);
    public void AllowTerminal(string id, bool allow) => PhoneControl.AllowTerminal(id, allow);
    public IReadOnlyList<PhoneTerminal.HistoryLine> TerminalHistory() => PhoneTerminal.History();
    public string? TerminalAccountProblem() => PhoneTerminal.AccountProblem(PhoneTerminal.ReadAccount());
    public bool TerminalIsAdministrator() => PhoneTerminal.OpensAsAdministrator(PhoneTerminal.ReadAccount());
    public (bool UacOff, bool Administrator) TerminalRisk() { var a = PhoneTerminal.ReadAccount(); return (!a.UacOn, PhoneTerminal.AdministratorAccount(a)); }
    public void SetPower(bool on) => PhoneControl.SetPower(on);
    public void SetShot(bool on) => PhoneControl.SetShot(on);
    public void SetClip(bool on) => PhoneControl.SetClip(on);
    public void SetPanel(bool on) => PhoneControl.SetPanel(on);
    public bool KosStartChosen() => KosToolbox.Core.Settings.StartMenus.KosStartChosen();
    public IReadOnlyList<WakeStatus> Wake() => PhoneWake.Read(KosGovernor.Core.ScreenshotSettings.KosImage);
    public Task<bool> TurnWakeOnAsync(string instanceId) => PhoneWake.TurnOnAsync(instanceId);
}

public sealed class PhoneDeviceRow(PhoneDevice device, DateTime now, ICommand revoke, ICommand terminal)
{
    /// <summary>Paired through the web page: it never opens the terminal, so the row has no terminal switch.</summary>
    public bool CanTerminal { get; } = !device.Web;
    public bool Terminal { get; } = device.Terminal;
    public string TerminalText { get; } = device.Terminal ? Txt.TermDisallow : Txt.TermAllow;
    public ICommand TerminalCommand { get; } = terminal;
    public string Id { get; } = device.Id;
    public string Name { get; } = device.Web ? $"{device.Name} ({Txt.PhoneWebDevice})" : device.Name;
    public string Line { get; } = Txt.PhoneDeviceLine(device.PairedUtc.ToLocalTime(), device.LastSeenUtc.ToLocalTime(), device.ExpiresUtc.ToLocalTime(), now > device.ExpiresUtc);
    public ICommand RevokeCommand { get; } = revoke;
}

/// <summary>
/// System › Phone: KOS Engine's phone API (docs/phone-api.md). Turn it on (firewall rule, certificate, a QR code to pair), see and revoke
/// the paired phones, turn it off. Each change is read back (the port, the rule) and the result goes to a toast.
/// </summary>
public sealed partial class PhonePageViewModel : PageViewModel
{
    readonly IPhoneService _svc;
    readonly Func<DateTime> _now;
    PhoneApiState _state = new();
    PhoneCheck? _check;
    PhonePairing? _pairing;
    ImageSource? _qr;
    IReadOnlyList<PhoneDeviceRow> _devices = [];
    bool _busy;
    string? _problem;
    DispatcherTimer? _timer;

    public PhonePageViewModel() : this(new RealPhoneService(), () => DateTime.UtcNow, KosToolbox.Core.Execution.Elevation.IsAdmin) { }

    public bool NeedsAdmin { get; }
    public ICommand RestartAsAdminCommand { get; } = new RelayCommand(SettingsViewModel.RestartAsAdmin);

    /// <param name="admin">The toolbox runs as administrator: the API's state and rule are admin-only (a program of the user can't open them).</param>
    internal PhonePageViewModel(IPhoneService service, Func<DateTime> now, bool admin = true) : base("phone", Txt.PagePhone, "", Txt.PagePhoneSubtitle)
    {
        (_svc, _now, NeedsAdmin) = (service, now, !admin);
        ToggleCommand = new AsyncCommand(ToggleAsync, () => !_busy && !NeedsAdmin);
        NewCodeCommand = new AsyncCommand(NewCodeAsync, () => !_busy && _state.Enabled);
        CopyLinkCommand = new RelayCommand(() => { if (_pairing is { } p) try { Clipboard.SetDataObject(PrivateText(p.Link), copy: true); } catch (System.Runtime.InteropServices.ExternalException) { /* the clipboard is held by another program: nothing copied */ } });
    }

    /// <summary>Text that stays out of Windows' clipboard history and cloud clipboard (the link holds a live pairing code).</summary>
    internal static DataObject PrivateText(string text)
    {
        var data = new DataObject();
        data.SetText(text);
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        return data;
    }

    public ICommand ToggleCommand { get; }
    public ICommand NewCodeCommand { get; }
    public ICommand CopyLinkCommand { get; }
    public bool IsOn => _state.Enabled;
    public string ToggleText => IsOn ? Txt.PhoneTurnOff : Txt.PhoneTurnOn;
    public string StatusText => !IsOn ? Txt.PhoneOffText : Txt.PhoneOnText(_state.Port, _check?.Listening == true, _check?.EngineRunning != false);
    public string? RuleText => _check is { } c ? Txt.PhoneRuleText(c.RuleSaved, c.FirewallOn, c.RuleInFilters) : null;
    public string? Problem { get => _problem; private set => Set(ref _problem, value); }
    /// <summary>The QR code while a pairing is open (on, a code made in this session, not used and not expired).</summary>
    public bool ShowsCode => IsOn && _pairing is { } p && p.ExpiresUtc > _now() && _state.PairCodeHash is not null;
    public bool ShowsNewCode => IsOn && !ShowsCode;
    public ImageSource? QrImage { get => _qr; private set => Set(ref _qr, value); }
    public string? Link => _pairing?.Link;
    public string CodeText => ShowsCode ? Txt.PhoneCodeValid(_pairing!.ExpiresUtc.ToLocalTime()) : Txt.PhoneCodeExpired;
    public IReadOnlyList<PhoneDeviceRow> Devices { get => _devices; private set { Set(ref _devices, value); Raise(nameof(HasDevices)); Raise(nameof(NoDevices)); } }
    public bool HasDevices => _devices.Count > 0;
    public bool NoDevices => _devices.Count == 0;

    public override async Task RefreshAsync()
    {
        if (NeedsAdmin) { Show(); return; } // nothing to read: the card says why
        try
        {
            _state = await Task.Run(_svc.Load);
            Problem = null;
            _check = await _svc.CheckAsync(_state.Port, _state.Enabled, TimeSpan.Zero);
            await RefreshWebAsync();
            if (!_historyRead) { await LoadHistoryAsync(); await LoadWakeAsync(); } // once; then their own buttons (the 3 s refresh doesn't reread them)
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Problem = ex.Message;
        }
        Show();
    }

    /// <summary>While the page is shown, a phone that pairs shows up in the list (and the used code goes) within a few seconds.</summary>
    public override void OnShown(bool shown)
    {
        if (!shown) { _timer?.Stop(); return; }
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, async (_, _) => { if ((IsOn || WebOn) && !_busy) await RefreshAsync(); }, Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    void Show()
    {
        var now = _now();
        Devices = _state.Devices.OrderByDescending(d => d.LastSeenUtc).Select(d => new PhoneDeviceRow(d, now, new AsyncCommand(() => RevokeAsync(d)), new AsyncCommand(() => AllowTerminalAsync(d)))).ToList();
        ShowDeck();
        ShowTerminal();
        ShowPower();
        foreach (var name in new[] { nameof(IsOn), nameof(ToggleText), nameof(StatusText), nameof(RuleText), nameof(ShowsCode), nameof(ShowsNewCode), nameof(Link), nameof(CodeText) }) Raise(name);
        CommandManager.InvalidateRequerySuggested();
    }

    async Task ToggleAsync()
    {
        _busy = true;
        try
        {
            var on = !IsOn;
            if (on)
            {
                var pairing = await Task.Run(() => _svc.TurnOn(_now()));
                SetPairing(pairing);
            }
            else
            {
                await Task.Run(_svc.TurnOff);
                SetPairing(null);
            }
            _state = await Task.Run(_svc.Load);
            _check = await _svc.CheckAsync(_state.Port, on, TimeSpan.FromSeconds(5));
            Toasts.Show(on ? Txt.PhoneTurnedOn(_state.Port, _check.Listening, _check.RuleInFilters) : Txt.PhoneTurnedOff(!_check.Listening, !_check.RuleSaved),
                on == _check.Listening && (on || !_check.RuleSaved) ? ToastKind.Success : ToastKind.Warning);
            Problem = null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException or System.Security.Cryptography.CryptographicException)
        {
            Log.Error("Phone API: turning it on or off failed", ex);
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
            try { _state = await Task.Run(_svc.Load); }
            catch (Exception again) when (again is InvalidOperationException or IOException or UnauthorizedAccessException) { Problem = again.Message; }
        }
        finally
        {
            _busy = false;
            Show();
        }
    }

    async Task NewCodeAsync()
    {
        _busy = true;
        try
        {
            SetPairing(await Task.Run(() => _svc.NewPairing(_now())));
            _state = await Task.Run(_svc.Load);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            Show();
        }
    }

    async Task RevokeAsync(PhoneDevice device)
    {
        try
        {
            if (await Task.Run(() => _svc.Revoke(device.Id))) Toasts.Show(Txt.PhoneRevoked(device.Name));
            _state = await Task.Run(_svc.Load);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        Show();
    }

    void SetPairing(PhonePairing? pairing)
    {
        _pairing = pairing;
        QrImage = pairing is null ? null : Render(QrCode.Encode(pairing.Link));
    }

    /// <summary>Dark modules on white with a quiet zone of four modules (a scanner needs the light border), 8 pixels per module.</summary>
    internal static BitmapSource Render(QrCode qr)
    {
        const int Scale = 8, Quiet = 4;
        var size = (qr.Size + Quiet * 2) * Scale;
        var pixels = new byte[size * size];
        Array.Fill(pixels, (byte)255);
        for (var y = 0; y < qr.Size; y++)
            for (var x = 0; x < qr.Size; x++)
                if (qr.Modules[y, x])
                    for (var dy = 0; dy < Scale; dy++)
                        Array.Fill(pixels, (byte)0, ((y + Quiet) * Scale + dy) * size + (x + Quiet) * Scale, Scale);
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
        bitmap.Freeze();
        return bitmap;
    }
}
