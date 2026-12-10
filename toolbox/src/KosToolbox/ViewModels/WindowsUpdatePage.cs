using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Updates;

namespace KosToolbox.ViewModels;

public sealed class WuUpdateRowViewModel(WuUpdate update, Action? changed = null) : ObservableObject
{
    bool _checked;
    public WuUpdate Update { get; } = update;
    public string Title => Update.Title;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Title;
    public string Detail => string.Join(" · ", new[] { Update.Kb, Update.Category, Update.Size > 0 ? Txt.Size(Update.Size) : null, Update.Hidden ? Txt.WuHidden : null }
        .Where(s => !string.IsNullOrEmpty(s)));
    public string Kind => Update.Category;
    public string SizeText => Update.Size > 0 ? Txt.Size(Update.Size) : "";
    public bool IsHidden => Update.Hidden;
    public bool IsChecked { get => _checked; set { if (Set(ref _checked, value)) { changed?.Invoke(); CommandManager.InvalidateRequerySuggested(); } } }
}

/// <summary>
/// Windows Update: the updates offered to this PC, installed or hidden one by one while Windows Update itself stays off. Nothing runs
/// on its own: each button lets Windows Update run for that operation only (see <see cref="WindowsUpdates"/>).
/// </summary>
public sealed class WindowsUpdatePageViewModel : PageViewModel
{
    IReadOnlyList<WuUpdateRowViewModel> _rows = Array.Empty<WuUpdateRowViewModel>();
    string? _status;
    bool _busy, _isError, _searched, _installed;

    readonly IWindowsUpdateService _updates;
    readonly Func<bool> _isAdmin;
    readonly PendingBar _bar;

    public WindowsUpdatePageViewModel() : this(new RealWindowsUpdateService(), () => Elevation.IsAdmin) { }

    /// <summary>The service and the administrator check are given so that tests drive the page without Windows Update.</summary>
    internal WindowsUpdatePageViewModel(IWindowsUpdateService updates, Func<bool> isAdmin) : base("windows-update", "Windows Update", "",
        Txt.WuSubtitle)
    {
        _updates = updates;
        _isAdmin = isAdmin;
        SearchCommand = new AsyncCommand(SearchAsync, () => !_busy && _isAdmin());
        InstallCommand = new AsyncCommand(InstallAsync, () => !_busy && Checked.Any(r => !r.Update.Hidden));
        HideCommand = new AsyncCommand(() => SetHiddenAsync(true), () => !_busy && Checked.Any(r => !r.Update.Hidden && !r.Update.Mandatory));
        ShowCommand = new AsyncCommand(() => SetHiddenAsync(false), () => !_busy && Checked.Any(r => r.Update.Hidden));
        OpenKosStateCommand = new RelayCommand(() => KosStatePageViewModel.Open?.Invoke());
        // The checked updates that can be installed wait on the window's bar. Its Apply is always there: the page's own guard (busy) runs inside it.
        _bar = UsePending(() => InstallCommand.CanExecute(null) ? InstallAsync() : Task.CompletedTask,
            () => { if (!_busy) foreach (var r in _rows) r.IsChecked = false; },
            n => Txt.WuToInstall(n, Checked.Where(r => !r.Update.Hidden).Sum(r => r.Update.Size)), Txt.WuInstallSelected);
    }

    /// <summary>A hidden update is never installed: it does not count (Show selected again is its own button).</summary>
    void UpdateBar() => _bar.Count = Checked.Count(r => !r.Update.Hidden);

    public ICommand SearchCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand HideCommand { get; }
    public ICommand ShowCommand { get; }
    public ICommand OpenKosStateCommand { get; }
    public ICommand RestartAsAdminCommand { get; } = new RelayCommand(SettingsViewModel.RestartAsAdmin);
    public bool NeedsAdmin => !_isAdmin();
    public IReadOnlyList<WuUpdateRowViewModel> Rows { get => _rows; private set { Set(ref _rows, value); Raise(nameof(HasRows)); UpdateBar(); } }
    public bool HasRows => _rows.Count > 0;
    public string? Status { get => _status; private set { if (Set(ref _status, value)) { Raise(nameof(Headline)); Raise(nameof(More)); } } }
    int Cut => _status?.IndexOf(". ", StringComparison.Ordinal) ?? -1;
    /// <summary>The state card's sentence: the first one of what the last operation said, or that nothing was searched yet.</summary>
    public string Headline => _status is null ? Txt.WuNotSearched : Cut < 0 ? _status : _status[..(Cut + 1)];
    /// <summary>The rest of what the last operation said (what was not installed, the new count), under the sentence at text size.</summary>
    public string? More => Cut < 0 ? null : _status![(Cut + 2)..];
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); } }
    /// <summary>Updates were installed in this run: they can put back what the KOS changed, so the page points to the KOS state check.</summary>
    public bool SuggestKosState { get => _installed; private set => Set(ref _installed, value); }
    IEnumerable<WuUpdateRowViewModel> Checked => _rows.Where(r => r.IsChecked);

    /// <summary>The search only runs on the button: it lets Windows Update run and goes online.</summary>
    public override Task RefreshAsync() => Task.CompletedTask;

    void Report(string text, bool error = false) { Status = text; IsError = error; }

    async Task SearchAsync()
    {
        IsBusy = true;
        Report(Txt.WuSearching);
        try
        {
            var found = await _updates.SearchAsync();
            Rows = found.Select(u => new WuUpdateRowViewModel(u, UpdateBar)).ToList();
            _searched = true;
            var hidden = found.Count(u => u.Hidden);
            Report(found.Count == 0 ? Txt.WuNoneOffered
                : Txt.WuOffered(found.Count - hidden, hidden));
        }
        catch (Exception ex)
        {
            Log.Warn($"Windows Update: search failed: {ex.Message}");
            Report(ex.Message, error: true);
        }
        finally { IsBusy = false; }
    }

    async Task InstallAsync()
    {
        var ids = Checked.Where(r => !r.Update.Hidden).Select(r => r.Update.Id).ToList();
        IsBusy = true;
        string? done = null;
        try
        {
            var result = await _updates.InstallAsync(ids, new Progress<string>(s => Report(s)));
            var failed = result.Updates.Where(u => u.Error is not null).ToList();
            SuggestKosState |= result.Installed > 0;
            var text = Txt.WuInstalled(result.Installed, result.Updates.Count) +
                       (failed.Count > 0 ? Txt.WuNotInstalled(string.Join("; ", failed.Select(f => $"{f.Title}: {f.Error}"))) : "") +
                       (result.RebootRequired ? Txt.WuRestartToFinish : "");
            Report(text, error: failed.Count > 0);
            Toasts.Show(text, failed.Count > 0 ? ToastKind.Warning : ToastKind.Success);
            done = text;
        }
        catch (Exception ex)
        {
            Log.Error("Windows Update: install failed", ex);
            Report(ex.Message, error: true);
        }
        finally { IsBusy = false; }
        if (done is not null) await SearchAgainAsync(done);
    }

    /// <summary>Lists the updates again after a change, keeping what the change did in front of the new count.</summary>
    async Task SearchAgainAsync(string done)
    {
        if (!_searched) return;
        var error = IsError;
        await SearchAsync();
        if (!IsError) Report($"{done} {Status}", error);
    }

    async Task SetHiddenAsync(bool hidden)
    {
        var ids = Checked.Where(r => r.Update.Hidden != hidden).Select(r => r.Update.Id).ToList();
        IsBusy = true;
        string? done = null;
        try
        {
            var changed = await _updates.SetHiddenAsync(ids, hidden);
            done = hidden ? Txt.WuHiddenDone(changed) : Txt.WuShownDone(changed);
        }
        catch (Exception ex)
        {
            Log.Error("Windows Update: hiding failed", ex);
            Report(ex.Message, error: true);
        }
        finally { IsBusy = false; }
        if (done is not null) await SearchAgainAsync(done);
    }
}
