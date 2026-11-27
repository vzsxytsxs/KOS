using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Update;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>Where updates come from and how one is applied. Tests replace it; the default is the signed release manifest and the elevated installer job.</summary>
public interface IUpdateSource
{
    Task<UpdateResult> CheckAsync(CancellationToken ct);
    /// <summary>Applies the update the user chose (the version they were shown): the installer opens its own wizard.</summary>
    Task InstallAsync(string version, CancellationToken ct);
}

sealed class SignedReleaseSource : IUpdateSource
{
    public Task<UpdateResult> CheckAsync(CancellationToken ct) => UpdateChecker.CheckNowAsync(ct);

    public async Task InstallAsync(string version, CancellationToken ct)
    {
        var job = new UpdateJob { Version = version };
        // Elevated already: the same code the elevated process runs. Otherwise UAC, and the elevated process checks the signed manifest again.
        if (Elevation.IsAdmin) await UpdateInstaller.ExecuteAsync(job, ct);
        else await new ElevatedJob { Update = job }.RunElevatedAsync(ct);
    }
}

/// <summary>
/// KOS updates on Home and in Settings. Opt-in: the first run asks once and remembers the answer; with it off (or not answered) nothing is requested
/// from the network unless the user clicks <i>Check now</i>. An update found is only shown (version, what's new); it is applied only by a click on
/// <i>Update</i>, which asks for administrator rights and opens KOS Setup, whose wizard is the last step.
/// </summary>
public sealed class UpdateViewModel : ObservableObject
{
    static readonly TimeSpan Every = TimeSpan.FromHours(12);

    readonly IUpdateSource _source;
    readonly AppSettings _settings;
    readonly Func<bool> _askOptIn;
    readonly Action _save;
    readonly Func<DateTime> _now;
    UpdateResult? _result;
    string _status = "";
    bool _busy;

    public UpdateViewModel(IUpdateSource source, AppSettings settings, Func<bool> askOptIn, Action save, Func<DateTime>? now = null)
    {
        (_source, _settings, _askOptIn, _save, _now) = (source, settings, askOptIn, save, now ?? (() => DateTime.UtcNow));
        CheckCommand = new AsyncCommand(() => CheckAsync(), () => !_busy);
        InstallCommand = new AsyncCommand(InstallAsync, () => !_busy && IsAvailable);
    }

    /// <summary>The one the Toolbox uses: real source, the real settings.</summary>
    public static UpdateViewModel Shared { get; } = new(new SignedReleaseSource(), AppSettings.Current, AskOptIn, AppSettings.Current.Save);

    static bool AskOptIn()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return false; // nothing to ask with: off
        return dispatcher.CheckAccess() ? Dialog.Confirm(Txt.UpdateAskTitle, Txt.UpdateAskText, Txt.UpdateTurnOn)
                                         : dispatcher.Invoke(() => Dialog.Confirm(Txt.UpdateAskTitle, Txt.UpdateAskText, Txt.UpdateTurnOn));
    }

    public ICommand CheckCommand { get; }
    public ICommand InstallCommand { get; }

    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); } }
    public bool IsAvailable => _result is { Status: UpdateStatus.Available };
    public string? Version => _result?.Release?.Version;
    public IReadOnlyList<string> Notes => _result is { Status: UpdateStatus.Available, Release: { } r } ? r.Notes : Array.Empty<string>();
    /// <summary>Something to tell on Home: an update, or a release that was refused (a bad signature is worth knowing).</summary>
    public bool HasNews => _result is { Status: UpdateStatus.Available or UpdateStatus.Rejected };
    public bool IsError => _result is { Status: UpdateStatus.Rejected or UpdateStatus.Failed };

    /// <summary>The Settings switch: on, off, or (null) not answered yet.</summary>
    public bool Enabled
    {
        get => _settings.UpdateChecks == true;
        set { _settings.UpdateChecks = value; _save(); Raise(); }
    }

    /// <summary>At the Toolbox's start: asks once (opt-in), and when it is on, checks if the last check is old enough. With it off, nothing is requested.</summary>
    public async Task StartupAsync()
    {
        if (_settings.UpdateChecks is null)
        {
            _settings.UpdateChecks = _askOptIn();
            _save();
            Raise(nameof(Enabled));
        }
        if (_settings.UpdateChecks != true) return;
        if (_settings.LastUpdateCheck is { } last && _now() - last < Every) return;
        await CheckAsync();
    }

    /// <summary>A check the user asked for (it also works with the switch off: it is their click).</summary>
    public async Task CheckAsync()
    {
        IsBusy = true;
        Status = Txt.UpdateChecking;
        try
        {
            _result = await _source.CheckAsync(CancellationToken.None);
            _settings.LastUpdateCheck = _now();
            _save();
            Status = _result.Message;
        }
        catch (Exception ex)
        {
            Log.Warn($"Update check failed: {ex.Message}");
            _result = new UpdateResult(UpdateStatus.Failed, null, Txt.UpdateCouldNotRead(ex.Message));
            Status = _result.Message;
        }
        finally { IsBusy = false; }
        Raise(nameof(IsAvailable)); Raise(nameof(Version)); Raise(nameof(Notes)); Raise(nameof(HasNews)); Raise(nameof(IsError));
    }

    /// <summary>The click on <i>Update</i>: only for the update that was found, and only the version that was shown.</summary>
    async Task InstallAsync()
    {
        if (_result is not { Status: UpdateStatus.Available, Release: { } release }) return;
        IsBusy = true;
        Status = Txt.UpdateOpening;
        try
        {
            await _source.InstallAsync(release.Version, CancellationToken.None);
            Status = Txt.UpdateSetupOpened;
        }
        catch (Exception ex)
        {
            Log.Warn($"Update install failed: {ex.Message}");
            Status = ex.Message;
        }
        finally { IsBusy = false; }
    }
}
