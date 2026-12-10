using System.Windows.Input;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Safety;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// Boot safety net in the Toolbox: Settings shows what waits for a good start, the confirm time and the recovery command; Home shows
/// the last undo (what and why) until this user dismisses it. Reads the admin-only folder; writes only this user's settings.
/// </summary>
public sealed class BootGuardViewModel : ObservableObject
{
    public static BootGuardViewModel Shared { get; } = new();

    readonly Func<GuardState?> _pending;
    readonly Func<GuardUndone?> _undone;
    readonly AppSettings _settings;
    Choice<int> _confirm;
    string _status = Txt.BootGuardNothingPending;
    GuardUndone? _last;

    BootGuardViewModel() : this(GuardFiles.Load, BootGuard.LastUndone, AppSettings.Current) { }

    /// <summary>The files and the settings are given so that tests use their own.</summary>
    internal BootGuardViewModel(Func<GuardState?> pending, Func<GuardUndone?> undone, AppSettings settings)
    {
        (_pending, _undone, _settings) = (pending, undone, settings);
        Choices = new[] { 60, 120, 300, 600 }.Select(s => new Choice<int>(Txt.BootGuardConfirmChoice(s), s)).ToList();
        var now = Math.Clamp(settings.BootGuardConfirmSeconds, GuardState.MinConfirm, GuardState.MaxConfirm);
        _confirm = Choices.FirstOrDefault(c => c.Value == now) ?? new Choice<int>(Txt.BootGuardConfirmChoice(now), now);
        DismissCommand = new RelayCommand(Dismiss);
        CopyRecoveryCommand = new RelayCommand(() =>
        {
            try { System.Windows.Clipboard.SetText(RecoveryCommand); Toasts.Show(Txt.BootGuardRecoveryCopied, ToastKind.Success); }
            catch (System.Runtime.InteropServices.ExternalException) { Toasts.Show(Txt.ClipboardBusy, ToastKind.Warning); } // held by another program: the command is on the row
        });
    }

    public IReadOnlyList<Choice<int>> Choices { get; }
    public Choice<int> Confirm
    {
        get => _confirm;
        set
        {
            if (value is null || value == _confirm) return;
            Set(ref _confirm, value);
            _settings.BootGuardConfirmSeconds = value.Value;
            _settings.Save();
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }
    public string RecoveryCommand => Txt.BootGuardRecoveryCommand;
    public ICommand CopyRecoveryCommand { get; }

    /// <summary>The last undo, only while this user hasn't dismissed it.</summary>
    public bool ShowUndone => _last is not null && (_settings.BootGuardSeenAt is not { } seen || _last.At > seen);
    public string UndoneText => _last is null ? "" : Txt.BootGuardUndone(_last.Reason, _last.Changes.Select(c => Name(c.Tweak)).ToList(), _last.Held.Select(c => Name(c.Tweak)).ToList(), _last.At);
    public ICommand DismissCommand { get; }

    static string Name(string id) => KosCatalog.Find(id)?.Name ?? id;

    public void Refresh()
    {
        var s = _pending();
        Status = s is null ? Txt.BootGuardNothingPending : Txt.BootGuardPending(s.Boots, s.Changes.Select(c => Name(c.Tweak)));
        _last = _undone();
        Raise(nameof(ShowUndone));
        Raise(nameof(UndoneText));
    }

    void Dismiss()
    {
        if (_last is null) return;
        _settings.BootGuardSeenAt = _last.At;
        _settings.Save();
        Raise(nameof(ShowUndone));
        Dismissed?.Invoke();
    }

    /// <summary>Home hides its row.</summary>
    public event Action? Dismissed;
}
