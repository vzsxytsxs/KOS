using System.Windows.Input;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using KosToolbox.Wpf;

namespace KosToolbox.ViewModels;

/// <summary>
/// A result of Install › More programs. Its details (publisher, license and link) come from "winget show" on a click; Install appears only
/// with them, so the license link is on the row before the agreement is accepted. A program the KOS list has shows through that list.
/// </summary>
public sealed class WingetRowViewModel(WingetResult result, SetupApp? inList) : ObservableObject
{
    WingetDetails? _details;
    string? _problem;
    bool _busy;

    public WingetResult Result { get; } = result;
    public string Name => Result.Name;
    public string Line => Result.Version.Length > 0 ? $"{Result.Id} · {Result.Version}" : Result.Id;
    /// <summary>The KOS card for the same program (its pinned download or the card's own winget id), or null.</summary>
    public SetupApp? InList { get; } = inList;
    public bool HasInList => InList is not null;
    public string? InListText =>InList is { } app ? Txt.WingetInList(app.Name) : null;
    public WingetDetails? Details { get => _details; set { if (Set(ref _details, value)) { Raise(nameof(DetailsText)); Raise(nameof(LicenseUrl)); Raise(nameof(CanInstall)); Raise(nameof(CanLoad)); } } }
    public string? DetailsText => Details is { } d ? Txt.WingetDetailsLine(d.Publisher ?? "?", d.Version ?? "?", d.License ?? "?") : null;
    public string LicenseUrl => Details?.LicenseUrl ?? Winget.ManifestUrl(Result.Id);
    public string? Problem { get => _problem; set => Set(ref _problem, value); }
    public bool IsBusy { get => _busy; set { if (Set(ref _busy, value)) { Raise(nameof(CanLoad)); CommandManager.InvalidateRequerySuggested(); } } }
    public bool CanLoad => InList is null && Details is null && !_busy;
    public bool CanInstall => InList is null && Details is not null;
}

/// <summary>Install › More programs: "winget search" in the winget repository (Microsoft), for programs that are not in the KOS list.</summary>
public sealed class WingetSearchViewModel : ObservableObject
{
    readonly Action<SetupApp> _showInList;
    readonly Action<WingetRowViewModel> _install;
    string _query = "", _status = "";
    bool _busy, _error;
    IReadOnlyList<WingetRowViewModel> _rows = [];

    public WingetSearchViewModel(Action<SetupApp> showInList, Action<WingetRowViewModel> install)
    {
        _showInList = showInList;
        _install = install;
        SearchCommand = new AsyncCommand(SearchAsync, () => !_busy && _query.Trim().Length > 0);
        DetailsCommand = new AsyncCommand(p => DetailsAsync((WingetRowViewModel)p!), p => p is WingetRowViewModel { CanLoad: true });
        InstallCommand = new RelayCommand(p => _install((WingetRowViewModel)p!), p => p is WingetRowViewModel { CanInstall: true });
        ShowInListCommand = new RelayCommand(p => _showInList(((WingetRowViewModel)p!).InList!), p => p is WingetRowViewModel { InList: not null });
        LicenseCommand = new RelayCommand(p => OpenPage((string)p!), p => p is string);
    }

    public string Query { get => _query; set { if (Set(ref _query, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _error; private set => Set(ref _error, value); }
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); } }
    public IReadOnlyList<WingetRowViewModel> Rows { get => _rows; private set { if (Set(ref _rows, value)) Raise(nameof(HasRows)); } }
    public bool HasRows => _rows.Count > 0;

    public ICommand SearchCommand { get; }
    public ICommand DetailsCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand ShowInListCommand { get; }
    public ICommand LicenseCommand { get; }

    /// <summary>The KOS card for a winget id: any card or version that names it (pinned downloads keep their id only for this).</summary>
    internal static SetupApp? FindInList(string id) =>
        SetupCatalog.All.FirstOrDefault(a => string.Equals(a.Winget, id, StringComparison.OrdinalIgnoreCase));

    internal async Task SearchAsync()
    {
        IsBusy = true;
        IsError = false;
        Status = Txt.WingetSearching;
        try
        {
            var (results, problem) = await Task.Run(() => Winget.SearchAsync(_query, CancellationToken.None));
            Rows = results.Select(r => new WingetRowViewModel(r, FindInList(r.Id))).ToList();
            IsError = problem is not null;
            Status = problem ?? (results.Count == 0 ? Txt.WingetNoResults : Txt.WingetResults(results.Count));
        }
        catch (Exception ex)
        {
            Log.Error("winget search failed", ex);
            Rows = [];
            IsError = true;
            Status = ex.Message;
        }
        finally { IsBusy = false; }
    }

    internal async Task DetailsAsync(WingetRowViewModel row)
    {
        row.IsBusy = true;
        row.Problem = null;
        try
        {
            var (details, problem) = await Task.Run(() => Winget.ShowAsync(row.Result.Id, CancellationToken.None));
            row.Details = details;
            row.Problem = problem;
        }
        catch (Exception ex) { Log.Error($"winget show {row.Result.Id} failed", ex); row.Problem = ex.Message; }
        finally { row.IsBusy = false; }
    }

    /// <summary>Only https pages, opened as the user (not as administrator).</summary>
    internal static void OpenPage(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return;
        try { FirstBootServices.OpenAsUser(u.AbsoluteUri); }
        catch (Exception ex) { Toasts.Show(ex.Message, ToastKind.Error); }
    }
}
