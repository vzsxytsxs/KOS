using System.IO;
using System.Text.Json;
using KosToolbox.Core.Gpu;
using System.Windows.Input;
using KosGovernor.Core;
using KosToolbox.Core.Catalog;
using Log = KosToolbox.Core.Persistence.Log;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.ViewModels;

/// <summary>What the Profiles section asks of the system and the user; <see cref="RealProfileHost"/> is the app's, tests give a fake.</summary>
internal interface IProfileHost
{
    string? PickSave(string suggestedName);
    string? PickOpen();
    /// <summary>The file's bytes, or more than <see cref="ProfileFile.MaxBytes"/> of them (the caller refuses it) without reading a huge file whole.</summary>
    byte[] Read(string path);
    void Write(string path, byte[] bytes);
    IEnumerable<Tweak> Catalog { get; }
    Tweak? Find(string id);
    TweakState Query(Tweak tweak);
    /// <summary>A tweak card's view model: applying goes through it, High-risk confirmation included.</summary>
    TweakViewModel Card(Tweak tweak);
    bool IsAdmin { get; }
    bool GetSetting(string key);
    void SetSettings(IReadOnlyDictionary<string, bool> values);
    /// <summary>Throws when the Governor's configuration can't be read (the export then leaves it out and says so in the log).</summary>
    GovernorConfig LoadGovernor();
    void SaveGovernor(GovernorConfig config);
    GpuProfileStore LoadGpu();
    void SaveGpu(GpuProfileStore store);
    /// <summary>GPU profile names chosen for gamemode (they may be missing from this user's list).</summary>
    IEnumerable<string> GpuNamesInUse();
}

internal sealed class RealProfileHost : IProfileHost
{
    public string? PickSave(string suggestedName)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = $"KOS profile (*{ProfileFile.Extension})|*{ProfileFile.Extension}", FileName = suggestedName, Title = Txt.ProfileExport };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public string? PickOpen()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = $"KOS profile (*{ProfileFile.Extension})|*{ProfileFile.Extension}", Title = Txt.ProfileImport };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public byte[] Read(string path)
    {
        using var f = File.OpenRead(path);
        var buffer = new byte[Math.Min(f.Length, ProfileFile.MaxBytes + 1)];
        var n = 0;
        while (n < buffer.Length && f.Read(buffer, n, buffer.Length - n) is var r and > 0) n += r;
        return n == buffer.Length ? buffer : buffer[..n];
    }

    public void Write(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);
    public IEnumerable<Tweak> Catalog => KosCatalog.Tweaks;
    public Tweak? Find(string id) => KosCatalog.Find(id);
    public TweakState Query(Tweak tweak) => TweakEngine.Instance.Query(tweak);
    public TweakViewModel Card(Tweak tweak) => new(tweak);
    public bool IsAdmin => Elevation.IsAdmin;

    public bool GetSetting(string key) => key switch
    {
        "EnableAnimations" => AppSettings.Current.EnableAnimations,
        "ReadMemoryOnStart" => AppSettings.Current.ReadMemoryOnStart,
        "NavCollapsed" => AppSettings.Current.NavCollapsed,
        "SaveFramesAutomatically" => AppSettings.Current.SaveFramesAutomatically,
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    public void SetSettings(IReadOnlyDictionary<string, bool> values)
    {
        var s = AppSettings.Current;
        foreach (var (k, v) in values)
            switch (k)
            {
                case "EnableAnimations": s.EnableAnimations = v; break;
                case "ReadMemoryOnStart": s.ReadMemoryOnStart = v; break;
                case "NavCollapsed": s.NavCollapsed = v; break;
                case "SaveFramesAutomatically": s.SaveFramesAutomatically = v; break;
            }
        s.Save();
    }

    public GovernorConfig LoadGovernor() => ConfigStore.Load();
    public void SaveGovernor(GovernorConfig config) => ConfigStore.Save(config);
    public GpuProfileStore LoadGpu() => GpuProfileStore.Load();
    public void SaveGpu(GpuProfileStore store) => store.Save();
    public IEnumerable<string> GpuNamesInUse() => GamemodeGpu.Load() is { } g ? new[] { g.On?.Name, g.Off?.Name }.OfType<string>() : [];
}

/// <summary>
/// Settings › Profiles: export this setup to a .kosprofile, or import one: read and checked (<see cref="ProfileFile.Read"/>), then a
/// preview of what it would change, and only <i>Apply</i> changes anything. Tweaks go one by one through their card's view model (each
/// High-risk option asks; the result is what reads back), preferences only from the allowlist, Governor profiles added the Governor's
/// way without the programs they would open (administrator only), GPU profiles added to the list and never applied.
/// </summary>
public sealed class ProfilesViewModel : ObservableObject
{
    readonly IProfileHost _host;
    ProfileFile? _file;
    ProfileTweakPlan? _tweaks;
    Dictionary<string, bool> _settings = new();
    bool _busy, _isError;
    string _status = "";

    public ProfilesViewModel() : this(new RealProfileHost()) { }

    internal ProfilesViewModel(IProfileHost host)
    {
        _host = host;
        ExportCommand = new AsyncCommand(ExportAsync, () => !_busy);
        ImportCommand = new AsyncCommand(ImportAsync, () => !_busy);
        ApplyCommand = new AsyncCommand(ApplyAsync, () => !_busy && HasChanges);
        CancelCommand = new RelayCommand(Clear, () => !_busy && _file is not null);
    }

    public ICommand ExportCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand CancelCommand { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public bool IsBusy => _busy;
    /// <summary>The preview: one line per change, under its header; "Not imported" says what was skipped and why.</summary>
    public IReadOnlyList<ProfilePreviewGroup> Preview { get; private set; } = Array.Empty<ProfilePreviewGroup>();
    public bool HasPreview => Preview.Count > 0;
    public bool HasChanges { get; private set; }

    async Task Busy(Func<Task> work)
    {
        _busy = true; Raise(nameof(IsBusy)); CommandManager.InvalidateRequerySuggested();
        try { await work(); }
        finally { _busy = false; Raise(nameof(IsBusy)); CommandManager.InvalidateRequerySuggested(); }
    }

    void Show(string text, bool error) { Status = text; IsError = error; }

    Task ExportAsync() => Busy(async () =>
    {
        if (_host.PickSave($"KOS {DateTime.Now:yyyy-MM-dd}{ProfileFile.Extension}") is not { } path) return;
        Show(Txt.ProfileExporting, false);
        try
        {
            var file = await Task.Run(() =>
            {
                var f = new ProfileFile { Created = DateTime.UtcNow, App = Txt.VersionText(typeof(ProfilesViewModel).Assembly.GetName().Version?.ToString(3)) };
                foreach (var (k, v) in ProfilePlans.CurrentTweaks(_host.Catalog, _host.Query)) f.Tweaks[k] = v;
                foreach (var k in ProfileFile.SettingKeys) f.Toolbox[k] = _host.GetSetting(k);
                try { f.Governor.AddRange(ProfileTransfer.ExportAll(_host.LoadGovernor())); }
                catch (Exception ex) { Log.Warn($"Profile export: the Governor's configuration couldn't be read: {ex.Message}"); }
                f.Gpu.AddRange(GpuProfileTransfer.ExportAll(_host.LoadGpu()));
                return f;
            });
            _host.Write(path, file.Write());
            Show(Txt.ProfileExported(path, file.Tweaks.Count, file.Governor.Count, file.Gpu.Count), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("Profile export failed", ex);
            Show(Txt.ProfileExportFailed(ex.Message), true);
        }
    });

    Task ImportAsync() => Busy(async () =>
    {
        if (_host.PickOpen() is not { } path) return;
        Clear();
        Show(Txt.ProfileReading, false);
        try
        {
            var file = ProfileFile.Read(_host.Read(path));
            var plan = await Task.Run(() => ProfilePlans.Tweaks(file.Tweaks, _host.Find, _host.Query));
            _file = file;
            _tweaks = plan;
            _settings = file.Toolbox.Where(s => _host.GetSetting(s.Key) != s.Value).ToDictionary(s => s.Key, s => s.Value);
            BuildPreview();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Show(Txt.ProfileImportFailed(ex.Message), true);
        }
    });

    void BuildPreview()
    {
        var groups = new List<ProfilePreviewGroup>();
        var skipped = new List<string>(_tweaks!.Skipped.Select(s => $"{s.What}: {s.Why}"));
        var tweakRows = _tweaks.Changes.Select(c => Txt.ProfileTweakRow(c.Tweak.Name, c.Current, c.OptionLabel, c.HighRisk)).ToList();
        if (_tweaks.AlreadySet > 0) tweakRows.Add(Txt.ProfileAlreadySet(_tweaks.AlreadySet));
        if (tweakRows.Count > 0) groups.Add(new(Txt.ProfileTweaksHeader, tweakRows));
        if (_settings.Count > 0) groups.Add(new(Txt.ProfileSettingsHeader, _settings.Select(s => Txt.ProfileSettingRow(Txt.ProfileSettingName(s.Key), !s.Value, s.Value)).ToList()));

        var governorChanges = 0;
        if (_file!.Governor.Count > 0)
        {
            if (!_host.IsAdmin) skipped.Add(Txt.ProfileGovernorNeedsAdmin);
            else
            {
                try
                {
                    var (_, items) = ProfileTransfer.Plan(_host.LoadGovernor(), _file.Governor);
                    var rows = new List<string>();
                    foreach (var i in items)
                    {
                        if (i.Problem is not null) { skipped.Add($"{i.Name}: {i.Problem}"); continue; }
                        governorChanges++;
                        rows.Add(Txt.ProfileGovernorRow(i.Name, i.Rules, i.Masks));
                        if (i.EndsOrPauses.Count > 0) rows.Add(Txt.ProfileGovernorTerminates(i.Name, string.Join(", ", i.EndsOrPauses)));
                        if (i.DroppedPrograms.Count > 0) rows.Add(Txt.ProfileGovernorStartsDropped(i.Name, string.Join(", ", i.DroppedPrograms)));
                        if (i.SystemChanges.Count > 0) rows.Add(Txt.ProfileGovernorSystem(i.Name, string.Join(", ", i.SystemChanges)));
                    }
                    if (rows.Count > 0) groups.Add(new(Txt.ProfileGovernorHeader, rows));
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException) { skipped.Add($"{Txt.ProfileGovernorHeader}: {ex.Message}"); }
            }
        }

        var (gpuAdd, gpuSkipped) = GpuProfileTransfer.Plan(_host.LoadGpu(), _file.Gpu, _host.GpuNamesInUse());
        if (gpuAdd.Count > 0) groups.Add(new(Txt.ProfileGpuHeader, gpuAdd.Select(p => Txt.ProfileGpuRow(p.Name)).ToList()));
        skipped.AddRange(gpuSkipped.Select(s => $"{s.What}: {s.Why}"));
        if (_file.Unknown.Count > 0) skipped.Add(Txt.ProfileUnknownSections(string.Join(", ", _file.Unknown)));
        if (skipped.Count > 0) groups.Add(new(Txt.ProfileSkippedHeader, skipped));

        ShowPreview(groups, _tweaks.Changes.Count > 0 || _settings.Count > 0 || governorChanges > 0 || gpuAdd.Count > 0);
    }

    /// <summary>The preview on screen (the ui-shot probe calls it with sample rows).</summary>
    void ShowPreview(IReadOnlyList<ProfilePreviewGroup> groups, bool hasChanges)
    {
        HasChanges = hasChanges;
        Preview = groups;
        Raise(nameof(Preview)); Raise(nameof(HasPreview)); Raise(nameof(HasChanges));
        Show(HasChanges ? "" : Txt.ProfileNothing, false);
        CommandManager.InvalidateRequerySuggested();
    }

    Task ApplyAsync() => Busy(async () =>
    {
        var file = _file!;
        Show(Txt.ProfileApplying, false);
        int applied = 0, failed = 0, declined = 0;
        var failures = new List<string>();
        var warned = new List<string>();
        foreach (var c in _tweaks!.Changes)
        {
            var card = _host.Card(c.Tweak);
            await card.RefreshAsync();

            await card.ApplyAsync(c.Option, warn: false);
            // counted from what reads back, not from what the apply said
            if (card.State is { Status: TweakStatus.Matched } s && s.Option == c.Option)
            {
                applied++;
                if (card.NeedsWarning(c.Option)) warned.Add(c.Tweak.Name);
            }
            else if (card.Declined) declined++; // the user answered no to the risk question: not a failure
            else { failed++; failures.Add(Txt.ProfileTweakRow(c.Tweak.Name, card.CurrentLabel, c.OptionLabel, false)); }
        }
        if (_settings.Count > 0) { _host.SetSettings(_settings); applied += _settings.Count; }
        if (file.Governor.Count > 0 && _host.IsAdmin)
        {
            try
            {
                // planned again on the configuration as it is now: it may have changed since the preview
                var (result, items) = ProfileTransfer.Plan(_host.LoadGovernor(), file.Governor);
                if (items.Any(i => i.Problem is null)) { _host.SaveGovernor(result); applied += items.Count(i => i.Problem is null); }
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException)
            { failed++; failures.Add($"{Txt.ProfileGovernorHeader}: {ex.Message}"); }
        }
        var store = _host.LoadGpu();
        var (gpuAdd, _) = GpuProfileTransfer.Plan(store, file.Gpu, _host.GpuNamesInUse());
        if (gpuAdd.Count > 0) { store.Profiles.AddRange(gpuAdd); _host.SaveGpu(store); applied += gpuAdd.Count; }

        Log.Info($"Profile imported: {applied} applied, {failed} not as the profile, {declined} declined");
        _file = null; _tweaks = null; _settings = new();
        Preview = failures.Count > 0 ? new[] { new ProfilePreviewGroup(Txt.ProfileSkippedHeader, failures) } : Array.Empty<ProfilePreviewGroup>();
        HasChanges = false;
        Raise(nameof(Preview)); Raise(nameof(HasPreview)); Raise(nameof(HasChanges));
        Show(Txt.ProfileApplied(applied, failed, declined), failed > 0);
        if (warned.Count > 0) Toasts.Show(Txt.KosDefaultsWarned(warned), ToastKind.Warning);
    });

    void Clear()
    {
        _file = null; _tweaks = null; _settings = new();
        Preview = Array.Empty<ProfilePreviewGroup>(); HasChanges = false;
        Raise(nameof(Preview)); Raise(nameof(HasPreview)); Raise(nameof(HasChanges));
        Show("", false);
        CommandManager.InvalidateRequerySuggested();
    }
}

public sealed record ProfilePreviewGroup(string Header, IReadOnlyList<string> Rows);
