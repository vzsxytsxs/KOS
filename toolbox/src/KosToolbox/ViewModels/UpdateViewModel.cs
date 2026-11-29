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
/// KOS updates on Home and in Settings. Opt-in: until it is answered, Home shows a card that asks (Turn on / Not now: no modal window at start) and nothing is
/// requested from the network; with it off nothing is requested unless the user clicks <i>Check now</i>. An update found is only shown (version, what's new); it is applied only by a click on
/// <i>Update</i>, which asks for administrator rights and opens KOS Setup, whose wizard is the last step.
/// </summary>
public sealed class UpdateViewModel : ObservableObject
{
    static readonly TimeSpan Every = TimeSpan.FromHours(12);

    readonly IUpdateSource _source;
    readonly AppSettings _settings;
    readonly Action _save;
    readonly Func<DateTime> _now;
    UpdateResult? _result;
    string _status = "";
    bool _busy;

    public UpdateViewModel(IUpdateSource source, AppSettings settings, Action save, Func<DateTime>? now = null)
    {
        (_source, _settings, _save, _now) = (source, settings, save, now ?? (() => DateTime.UtcNow));
        AcceptCommand = new AsyncCommand(async () => { Enabled = true; await CheckAsync(); });
        DeclineCommand = new RelayCommand(() => Enabled = false);
        CheckCommand = new AsyncCommand(() => CheckAsync(), () => !_busy);
        InstallCommand = new AsyncCommand(InstallAsync, () => !_busy && IsAvailable);
    }

    /// <summary>The one the Toolbox uses: real source, the real settings.</summary>
    public static UpdateViewModel Shared { get; } = new(new SignedReleaseSource(), AppSettings.Current, AppSettings.Current.Save);

    public ICommand AcceptCommand { get; }
    public ICommand DeclineCommand { get; }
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

    /// <summary>The first run has not been answered: Home shows the card that asks. Nothing is requested while it is pending.</summary>
    public bool AskPending => _settings.UpdateChecks is null;
    public bool ShowRow => HasNews || AskPending;
    public string AskTitle => Txt.UpdateAskTitle;
    public string AskText => Txt.UpdateAskText;

    /// <summary>The Settings switch (also the answer of the Home card): on, or off; not answered yet reads as off.</summary>
    public bool Enabled
    {
        get => _settings.UpdateChecks == true;
        set { _settings.UpdateChecks = value; _save(); Raise(); Raise(nameof(AskPending)); Raise(nameof(ShowRow)); }
    }

    /// <summary>At the Toolbox's start: when the switch is on, checks if the last check is old enough. Not answered or off: nothing is requested.</summary>
    public async Task StartupAsync()
    {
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
        Raise(nameof(IsAvailable)); Raise(nameof(Version)); Raise(nameof(Notes)); Raise(nameof(HasNews)); Raise(nameof(ShowRow)); Raise(nameof(IsError));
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
