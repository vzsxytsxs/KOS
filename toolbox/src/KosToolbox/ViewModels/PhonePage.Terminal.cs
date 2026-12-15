using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// The Phone page's Terminal card: its own switch (off by default), the PIN (typed here only; a salted hash is saved), which phones may open
/// it (on each paired phone's row) and the history of what was run from the phone.
/// </summary>
public sealed partial class PhonePageViewModel
{
    IReadOnlyList<string> _history = [];
    bool _historyRead;

    public bool TerminalOn => _state.TerminalEnabled;
    public string TerminalToggleText => TerminalOn ? Txt.TermTurnOff : Txt.TermTurnOn;
    /// <summary>On the closed group's line: off, on, or on with nothing able to open it (no PIN, no phone allowed, this account refused),
    /// so what <see cref="TerminalStatus"/> warns about inside the group is not out of sight.</summary>
    public string TerminalState => !TerminalOn ? Txt.Off
        : _state.TerminalPin is not null && _state.Devices.Any(d => d.Terminal) && _svc.TerminalAccountProblem() is null ? Txt.On : Txt.TermStateBlocked;
    public string TerminalStatus => Txt.TermStatus(TerminalOn, _state.TerminalPin is not null, _state.Devices.Count(d => d.Terminal), _svc.TerminalAccountProblem());
    public string? TerminalUacWarning => _svc.TerminalIsAdministrator() ? Txt.TermUacOffWarning : null;
    public IReadOnlyList<string> History { get => _history; private set { Set(ref _history, value); Raise(nameof(HistoryIsEmpty)); } }
    public bool HistoryIsEmpty => _history.Count == 0;

    public ICommand TerminalToggleCommand => _termToggle ??= new AsyncCommand(ToggleTerminalAsync, () => !_busy && !NeedsAdmin);
    /// <summary>The parameter is the PasswordBox (its password can't be bound); it is cleared once read.</summary>
    public ICommand SetPinCommand => _setPin ??= new AsyncCommand(SetPinAsync, _ => !_busy && !NeedsAdmin);
    public ICommand RefreshHistoryCommand => _refreshHistory ??= new AsyncCommand(LoadHistoryAsync, () => !NeedsAdmin);
    ICommand? _termToggle, _setPin, _refreshHistory;

    void ShowTerminal()
    {
        foreach (var name in new[] { nameof(TerminalOn), nameof(TerminalToggleText), nameof(TerminalState), nameof(TerminalStatus), nameof(TerminalUacWarning) }) Raise(name);
    }

    /// <summary>The question before turning the terminal on (the High-risk dialog; the user asked for it, 2026-12-14). Tests replace it.</summary>
    internal IRiskConfirmer TerminalConfirmer { get; set; } = new DialogRiskConfirmer();

    async Task ToggleTerminalAsync()
    {
        // Turning it off never asks. A no leaves it off and puts the switch back (bound one way, it already moved with the click).
        // Read once: the page's refresh can replace the state while the question is open, and what is written must be what was asked.
        var on = !TerminalOn;
        if (on)
        {
            var (uacOff, administrator) = _svc.TerminalRisk();
            if (!TerminalConfirmer.Confirm(Txt.RiskTitle(Txt.TermRiskName), Txt.RiskMessage(Txt.TermRisk(uacOff, administrator)), Txt.TermRiskApply)) { ShowTerminal(); return; }
        }
        await Change(() => _svc.SetTerminal(on), () => TerminalOn ? Txt.TermTurnedOn : Txt.TermTurnedOff);
    }

    async Task SetPinAsync(object? box)
    {
        var pin = box is PasswordBox p ? p.Password : box as string ?? "";
        if (box is PasswordBox clear) clear.Clear();
        if (PhoneTerminal.PinProblem(pin) is { } problem) { Toasts.Show(problem, ToastKind.Warning); return; }
        await Change(() => { if (_svc.SetTerminalPin(pin) is { } why) throw new InvalidOperationException(why); }, () => Txt.TermPinSet);
    }

    Task AllowTerminalAsync(PhoneDevice device) =>
        Change(() => _svc.AllowTerminal(device.Id, !device.Terminal), () => Txt.TermAllowed(device.Name, _state.Devices.Any(d => d.Id == device.Id && d.Terminal)));

    /// <summary>Applies a change, reads the state back and toasts what was read.</summary>
    async Task Change(Action change, Func<string> done)
    {
        _busy = true;
        try
        {
            await Task.Run(change);
            _state = await Task.Run(_svc.Load);
            Toasts.Show(done());
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
            // The change may have been saved before the failure (waking the engine comes after): show what the file says now.
            try { _state = await Task.Run(_svc.Load); } catch (Exception again) when (again is InvalidOperationException or IOException or UnauthorizedAccessException) { /* kept as last read */ }
        }
        finally
        {
            _busy = false;
            Show();
        }
    }

    async Task LoadHistoryAsync()
    {
        _historyRead = true;
        try
        {
            var lines = await Task.Run(_svc.TerminalHistory);
            History = lines.Reverse().Select(l => Txt.TermHistoryLine(l.Utc.ToLocalTime(), l.Device, l.What)).ToList(); // newest first
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            History = [Txt.PhoneFailed(ex.Message)];
        }
    }
}
