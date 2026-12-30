using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using KosToolbox.Core.Bios;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tools;
using KosToolbox.Core.Tweaks;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>List option of a setting. A class (reference equality): a recycled container does not carry over another row's option.</summary>
public sealed class BiosChoice(string value, string label)
{
    public string Value { get; } = value;
    public string Label { get; } = label;
    public override string ToString() => Label; // UI Automation names a list's item by this
}

/// <summary>A BIOS setting in the list: the value read, the pending edit and what the row shows.</summary>
public sealed class BiosSettingRow : ObservableObject
{
    readonly BiosPageViewModel _page;
    string? _pending, _error;
    string _text;

    public BiosSettingRow(BiosPageViewModel page, BiosQuestion question, BiosRecommendation? recommendation = null)
    {
        _page = page;
        Question = question;
        Recommendation = recommendation;
        UseRecommendedCommand = new RelayCommand(UseRecommended, () => HasRecommended && !IsRecommended);
        Choices = question.Kind switch
        {
            BiosKind.Options => question.Options.Select(o => new BiosChoice(o.Value, NvramScript.Describe(question, o.Value))).ToList(),
            BiosKind.Checkbox => new[] { new BiosChoice("0", Txt.Disabled), new BiosChoice("1", Txt.Enabled) },
            _ => Array.Empty<BiosChoice>(),
        };
        _text = question.Current ?? "";
        DiscardCommand = new RelayCommand(Discard, () => CanDiscard);
    }

    public BiosQuestion Question { get; }
    public string Name => Question.Name;
    public override string ToString() => Name; // UI Automation names a list's item by this
    public string? Help => Question.Help;
    public IReadOnlyList<BiosChoice> Choices { get; }
    public bool IsChoice => Choices.Count > 0;
    public bool IsNumber => Question.Kind == BiosKind.Numeric;
    public bool IsReadOnly => Question.Kind == BiosKind.ReadOnly;
    public string ReadOnlyText => NvramScript.Describe(Question, Question.Current);
    public string NumberHint => Txt.BiosNumberHint(int.TryParse(Question.Width, System.Globalization.NumberStyles.HexNumber, null, out var w) ? w : 0);
    public ICommand DiscardCommand { get; }

    /// <summary>Value to write; null = no change.</summary>
    public string? Pending => _pending;
    public bool IsPending => _pending is not null;
    public string? Value => _pending ?? Question.Current;
    public string? Error { get => _error; private set { if (Set(ref _error, value)) { Raise(nameof(HasError)); Raise(nameof(CanDiscard)); } } }
    public bool HasError => _error is not null;
    public bool CanDiscard => IsPending || HasError;
    public bool IsNotDefault => Question.Editable && Question.Default is not null && !NvramScript.SameValue(Question, Value, Question.Default);

    /// <summary>The KOS recommended value for this setting on this BIOS and processor, if the list has one.</summary>
    public BiosRecommendation? Recommendation { get; private set; }
    /// <summary>Why this processor gets that value; null where the type of processor doesn't matter.</summary>
    public string? Why => Recommendation?.Why is { } why ? $"{RecommendedLabel}: {why}" : null;
    /// <summary>Anti-cheat mode changed: the recommendation can be another one now. What is pending stays.</summary>
    internal void Recommend(BiosRecommendation? r)
    {
        if (r == Recommendation) return;
        Recommendation = r;
        Raise(string.Empty);
    }
    public bool HasRecommended => Recommendation is not null;
    public string RecommendedLabel => Recommendation is null ? "" : "★ " + Recommendation.Label;
    public bool IsRecommended => Recommendation is { } r && NvramScript.SameValue(Question, Value, r.Value);
    /// <summary>Tooltip of the ★: what clicking does, plus the drawback of an optional setting or why this processor gets that value.</summary>
    public string RecommendedTip => string.Join(" ", new[]
    {
        Txt.BiosRecommendedUse, Recommendation?.Note, Recommendation is { Optional: true } ? Txt.BiosRecommendedOptional : null,
        Recommendation?.Why,
    }.Where(s => !string.IsNullOrEmpty(s)));
    public ICommand UseRecommendedCommand { get; }
    /// <summary>What the Recommended button marks: a recommendation that is not optional and not in effect yet.</summary>
    internal bool WantsRecommended => Recommendation is { Optional: false } && !IsRecommended;
    /// <summary>What the page's sentence counts: the BIOS itself (not a pending change) is off a recommendation that is not optional.</summary>
    internal bool IsOffRecommended => Recommendation is { Optional: false } r && !NvramScript.SameValue(Question, Question.Current, r.Value);

    public void UseRecommended()
    {
        if (Recommendation is not { } r) return;
        if (IsNumber) { _text = r.Value; _error = null; }
        SetValue(r.Value);
    }

    /// <summary>"Was: …" with a pending change and "Default: …" when the BIOS reports the default.</summary>
    public string? Note
    {
        get
        {
            var parts = new List<string>();
            if (IsPending) parts.Add(Txt.BiosWas(NvramScript.Describe(Question, Question.Current)));
            if (Question.Default is not null) parts.Add(Txt.BiosDefault(NvramScript.Describe(Question, Question.Default)));
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    public BiosChoice? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => NvramScript.SameValue(Question, c.Value, Value));
        set { if (value is not null && Choices.Contains(value)) SetValue(value.Value); }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value ?? "")) return;
            var text = _text.Trim();
            Error = NvramScript.Check(Question, text);
            if (Error is null) SetValue(text);
            _page.UpdatePending();
        }
    }

    void SetValue(string value)
    {
        _pending = NvramScript.SameValue(Question, value, Question.Current) ? null : value;
        Raise(string.Empty);
        _page.UpdatePending();
    }

    public void Discard()
    {
        _pending = null;
        _error = null;
        _text = Question.Current ?? "";
        Raise(string.Empty);
        _page.UpdatePending();
    }
}

/// <summary>Setting that differs between a backup and the last BIOS read.</summary>
public sealed class BiosDiffRow(BiosPageViewModel page, BiosDiff diff) : ObservableObject
{
    bool _checked;
    public BiosDiff Diff { get; } = diff;
    public string Name => Diff.Name;
    public override string ToString() => Name; // UI Automation names a list's item by this
    public string InBackup => Diff.Old is { } q ? NvramScript.Describe(q, q.Current) : Txt.BiosNotInBackup;
    public string Current => Diff.New is { } q ? NvramScript.Describe(q, q.Current) : Txt.BiosNotInBios;
    public bool Restorable => page.CanRestoreBackup && Diff.Restorable;
    public string? Reason => Diff.Old is null ? Txt.BiosNotInBackup : Diff.New is null ? Txt.BiosNotInBios : Diff.Restorable ? null : Txt.BiosCantRestoreValue;

    public bool IsChecked
    {
        get => _checked;
        set { if (Restorable && Set(ref _checked, value)) page.UpdateChecked(); }
    }
}

/// <summary>
/// BIOS page: reads the settings with SCEWIN (nvram.txt), shows each one for editing as in the SCEWIN GUI and writes only what
/// changed, always with a backup of the in-use state first. The Backups tab compares a backup with the last read and
/// restores the checked settings through the same path as writing.
/// </summary>
public sealed class BiosPageViewModel : PageViewModel
{
    const int FewSettings = 20;
    NvramScript? _script;
    DateTime? _readAt;
    string? _loadError, _status, _scewin, _sourceProblem, _diffFor;
    List<BiosSettingRow> _rows = new();
    ListCollectionView _view = new(new List<BiosSettingRow>());
    string _search = "", _diffFilter = "", _tab = "settings";
    bool _onlyNotDefault, _onlyPending, _onlyNotRecommended, _busy, _comparing, _loaded;
    CpuType? _cpu;
    int _pendingCount, _errorCount, _checkedCount;
    BiosBackupInfo? _selectedBackup;
    NvramScript? _backupScript;
    List<BiosDiffRow> _diffRows = new();
    ListCollectionView _diffView = new(new List<BiosDiffRow>());
    string? _compareError;
    readonly PendingBar _bar;

    public BiosPageViewModel() : base("bios", Txt.PageBios, "", Txt.PageBiosSubtitle)
    {
        Tabs = new[] { new GpuTab("settings", Txt.BiosTabSettings, "") { IsSelected = true }, new GpuTab("backups", Txt.BiosTabBackups, "") };
        SelectTabCommand = new RelayCommand(p => SelectTab((string)p!));
        ReadCommand = new AsyncCommand(ReadAsync, () => !_busy && _scewin is not null && _sourceProblem is null);
        ApplyCommand = new AsyncCommand(() => WriteAsync(_rows.Where(r => r.IsPending).ToDictionary(r => r.Question.Key, r => r.Pending!)),
            () => !_busy && _pendingCount > 0 && _errorCount == 0);
        DiscardCommand = new RelayCommand(Discard, () => !_busy && (_pendingCount > 0 || _errorCount > 0));
        RecommendedCommand = new RelayCommand(StageRecommended, () => !_busy && _rows.Any(r => r.HasRecommended));
        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        OpenFolderCommand = new RelayCommand(() => OpenFolder(Scewin.Folder));
        OpenBackupsCommand = new RelayCommand(() => OpenFolder(Scewin.BackupFolder));
        OpenToolsCommand = new RelayCommand(() =>
        {
            try { ToolDiscovery.OpenFolder(); }
            catch (Exception ex) { Toasts.Show(ex.Message, ToastKind.Error); }
        });
        ChooseScewinCommand = new AsyncCommand(() => ImportScewinAsync(PickScewin()), () => !_busy && ShowChooseScewin);
        CheckAllCommand = new RelayCommand(() => Check(true), () => !_busy && _diffRows.Any(r => r.Restorable));
        UncheckAllCommand = new RelayCommand(() => Check(false), () => !_busy && _checkedCount > 0);
        RestoreCommand = new AsyncCommand(RestoreAsync, () => !_busy && _checkedCount > 0);
        Chips = [new("all", Txt.CatalogFilterAll), new("notrecommended", Txt.BiosChipNotRecommended), new("notdefault", Txt.BiosChipNotDefault), new("pending", Txt.BiosChipPending)];
        // The bar's Apply is always there: the page's own guard (busy, a wrong value) runs inside it, and a wrong value says why.
        _bar = UsePending(() =>
        {
            if (ApplyCommand.CanExecute(null)) { ApplyCommand.Execute(null); return Task.CompletedTask; }
            if (_errorCount > 0) Toasts.Show(Txt.FixValueFirst, ToastKind.Warning);
            return Task.CompletedTask;
        }, () => { if (!_busy) Discard(); }, _ => Txt.BiosPending(_pendingCount, _errorCount));
        _bar.Note = Txt.BiosApplyNote;
    }

    // Drawn chip: the icon font has no suitable one.
    public override string? IconPath =>
        "M7,6 L17,6 Q18,6 18,7 L18,17 Q18,18 17,18 L7,18 Q6,18 6,17 L6,7 Q6,6 7,6 M10,10 L14,10 L14,14 L10,14 Z " +
        "M9,3 L9,6 M12,3 L12,6 M15,3 L15,6 M9,18 L9,21 M12,18 L12,21 M15,18 L15,21 M3,9 L6,9 M3,12 L6,12 M3,15 L6,15 M18,9 L21,9 M18,12 L21,12 M18,15 L21,15";
    public override bool ScrollsItself => true;

    public IReadOnlyList<GpuTab> Tabs { get; }
    public bool IsSettingsTab => _tab == "settings";
    public bool IsBackupsTab => _tab == "backups";
    public ICommand SelectTabCommand { get; }
    public ICommand ReadCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand DiscardCommand { get; }
    public ICommand RecommendedCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand OpenBackupsCommand { get; }
    public ICommand OpenToolsCommand { get; }
    public ICommand ChooseScewinCommand { get; }
    public ICommand CheckAllCommand { get; }
    public ICommand UncheckAllCommand { get; }
    public ICommand RestoreCommand { get; }

    public string Folder => Scewin.Folder;
    public string BackupFolder => Scewin.BackupFolder;
    public bool HasScewin => _scewin is not null;
    /// <summary>"Choose the file" and where SCEWIN comes from: only once the tools folder was looked at and has no SCEWIN.</summary>
    public bool ShowChooseScewin => _loaded && _scewin is null;
    public bool IsBusy => _busy;
    /// <summary>What is running now (reading, writing); null when idle.</summary>
    public string? Status { get => _status; private set { if (Set(ref _status, value)) Raise(nameof(HasStatus)); } }
    public bool HasStatus => _status is not null;

    // ---------- Settings tab ----------

    public ListCollectionView View { get => _view; private set => Set(ref _view, value); }
    // Before the first read of the files, no "not found" flashing.
    public string StatusText => !_loaded ? "" : _script is null || _readAt is null ? Txt.BiosNotRead : Txt.BiosStatus(_readAt.Value, _script.Questions.Count, _script.Crc, _script.Version);
    /// <summary>Card warning: SCEWIN is missing, or the BIOS exposes only a few settings to Windows.</summary>
    public string? Problem => !_loaded ? null : _scewin is null ? Txt.ScewinMissing(ToolDiscovery.Root) : _sourceProblem
        ?? (_script is { Questions.Count: < FewSettings } s ? Txt.BiosFewSettings(s.Questions.Count) : null);
    public string? EmptyText => !_loaded ? null : _loadError ?? (_script is null ? Txt.BiosNotRead : _view.Count == 0 ? Txt.BiosNoMatches : null);
    /// <summary>The card's sentence: nothing read, how many settings the BIOS has off the recommended value (the optional ones left out,
    /// as the button leaves them; a pending change is not in effect yet), or that every one is in effect.</summary>
    public string Headline => !_loaded ? "" : _script is null ? Txt.BiosNotReadTitle : _rows.Count(r => r.IsOffRecommended) is var n and > 0 ? Txt.BiosNotAtRecommended(n)
        : _rows.Any(r => r.HasRecommended) ? Txt.BiosAllRecommended : Txt.BiosCount(_rows.Count, _rows.Count);
    /// <summary>The dot before it: "warn", "good", or "none" (nothing read, or no list for this processor).</summary>
    public string HeadlineState => _script is null ? "none" : _rows.Any(r => r.IsOffRecommended) ? "warn" : _rows.Any(r => r.HasRecommended) ? "good" : "none";
    /// <summary>The filters, one at a time, each with how many settings it shows.</summary>
    public IReadOnlyList<CountChip> Chips { get; }
    public CountChip SelectedChip
    {
        get => Chips[_onlyPending ? 3 : _onlyNotDefault ? 2 : _onlyNotRecommended ? 1 : 0];
        set
        {
            if (value is null || value == SelectedChip) return;
            _onlyNotRecommended = value.Key == "notrecommended";
            _onlyNotDefault = value.Key == "notdefault";
            _onlyPending = value.Key == "pending";
            foreach (var p in new[] { nameof(OnlyNotRecommended), nameof(OnlyNotDefault), nameof(OnlyPending), nameof(SelectedChip) }) Raise(p);
            RefreshView();
        }
    }
    public bool HasPending => _pendingCount > 0 || _errorCount > 0;
    public string PendingText => Txt.BiosPending(_pendingCount, _errorCount);

    public string SearchText
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) RefreshView(); }
    }
    public bool OnlyNotDefault { get => _onlyNotDefault; set { if (Set(ref _onlyNotDefault, value)) { Raise(nameof(SelectedChip)); RefreshView(); } } }
    public bool OnlyPending { get => _onlyPending; set { if (Set(ref _onlyPending, value)) { Raise(nameof(SelectedChip)); RefreshView(); } } }
    public bool OnlyNotRecommended { get => _onlyNotRecommended; set { if (Set(ref _onlyNotRecommended, value)) { Raise(nameof(SelectedChip)); RefreshView(); } } }

    /// <summary>"Recommended for: Intel, no E-cores. Windows reports… 87 settings found in this BIOS, 12 differ (3 optional)."; null before the first read.</summary>
    public string? RecommendedText
    {
        get
        {
            if (_script is null || _cpu is null) return null;
            if (!_cpu.IsAmd && !_cpu.IsIntel) return Txt.BiosRecommendedNone;
            var found = _rows.Where(r => r.HasRecommended).ToList();
            var differ = found.Where(r => !r.IsRecommended).ToList();
            return Txt.BiosRecommendedStatus(_cpu.Name, _cpu.Why, found.Count, differ.Count, differ.Count(r => r.Recommendation!.Optional));
        }
    }

    // ---------- Backups tab ----------

    public ObservableCollection<BiosBackupInfo> Backups { get; } = new();
    public bool NoBackups => Backups.Count == 0;
    public ListCollectionView DiffView { get => _diffView; private set => Set(ref _diffView, value); }
    public string? CompareError { get => _compareError; private set { if (Set(ref _compareError, value)) Raise(nameof(NoDifferences)); } }
    /// <summary>The backup has the same BIOS layout as the last read (same HIICrc32).</summary>
    public bool CanRestoreBackup => _backupScript is not null && _script is not null && string.Equals(_backupScript.Crc, _script.Crc, StringComparison.OrdinalIgnoreCase);
    public bool NoDifferences => _selectedBackup is { Problem: null } && _script is not null && _compareError is null && !_comparing && _diffRows.Count == 0;
    public string DiffStats => _selectedBackup is null ? "" : Txt.BiosBackupStats(_diffRows.Count, _checkedCount, _readAt);

    public string DiffFilter
    {
        get => _diffFilter;
        set { if (Set(ref _diffFilter, value ?? "")) _diffView.Refresh(); }
    }

    public BiosBackupInfo? SelectedBackup
    {
        get => _selectedBackup;
        set { if (Set(ref _selectedBackup, value)) MainViewModel.Fire(CompareAsync()); }
    }

    // ---------- reading ----------

    public override Task RefreshAsync() => _busy ? Task.CompletedTask : LoadAsync(announceDiscard: true);

    /// <summary>
    /// Loads the nvram.txt from the last read and the list of backups. With the same file as before, the pending edits
    /// are kept; with a new file, the list is rebuilt (and a warning says how many edits were discarded).
    /// </summary>
    async Task LoadAsync(bool announceDiscard)
    {
        var (scewin, sourceProblem, script, readAt, error, backups, cpu, recommended) = await Task.Run(() =>
        {
            var exe = Scewin.Find();
            NvramScript? s = null;
            DateTime? at = null;
            string? err = null;
            try
            {
                if (File.Exists(Scewin.CurrentFile)) { at = File.GetLastWriteTime(Scewin.CurrentFile); s = NvramScript.Load(Scewin.CurrentFile); }
            }
            catch (Exception ex) { Log.Error("BIOS: reading nvram.txt failed", ex); err = Txt.ReadErrorWith(ex.Message); }
            List<BiosBackupInfo> list;
            try { list = Scewin.Backups(); }
            catch (Exception ex) { Log.Error("BIOS: listing the backups failed", ex); list = new(); }
            var processor = ReadCpu();
            return (exe, exe is null ? null : Scewin.SourceProblem(exe), s, at, err, list, processor,
                s is null ? new Dictionary<string, BiosRecommendation>() : BiosRecommended.For(s, processor, AntiCheatCompat.IsOn()));
        });

        _loaded = true;
        _scewin = scewin;
        _sourceProblem = sourceProblem;
        _loadError = error;
        _cpu = cpu;
        if (script is null || readAt != _readAt || _script is null)
        {
            var discarded = _pendingCount;
            Show(script, readAt, cpu, recommended);
            if (announceDiscard && discarded > 0) Toasts.Show(Txt.PendingDiscarded(discarded), ToastKind.Info);
        }
        else
        {
            foreach (var r in _rows) r.Recommend(recommended.GetValueOrDefault(r.Question.Key));
            UpdatePending();
            RefreshView();
        }
        foreach (var p in new[] { nameof(HasScewin), nameof(ShowChooseScewin), nameof(StatusText), nameof(Problem), nameof(EmptyText), nameof(RecommendedText), nameof(Headline), nameof(HeadlineState) }) Raise(p);

        var keep = _selectedBackup?.Name;
        Backups.Clear();
        foreach (var b in backups) Backups.Add(b);
        Raise(nameof(NoBackups));
        _selectedBackup = null;
        SelectedBackup = Backups.FirstOrDefault(b => b.Name == keep) ?? Backups.FirstOrDefault();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Shows this read (a load ends here; a test starts here with a made-up one).</summary>
    internal void Show(NvramScript? script, DateTime? readAt, CpuType? cpu, IReadOnlyDictionary<string, BiosRecommendation> recommended)
    {
        _loaded = true;
        _cpu = cpu;
        _script = script;
        _readAt = readAt;
        _rows = script?.Questions.Select(q => new BiosSettingRow(this, q, recommended.GetValueOrDefault(q.Key))).ToList() ?? new();
        View = new ListCollectionView(_rows) { Filter = Matches };
        UpdatePending();
    }

    bool Matches(object o)
    {
        var r = (BiosSettingRow)o;
        if (_onlyPending && !r.IsPending) return false;
        if (_onlyNotDefault && !r.IsNotDefault) return false;
        if (_onlyNotRecommended && !(r.HasRecommended && !r.IsRecommended)) return false;
        var q = _search.Trim();
        return q.Length == 0 || MainViewModel.Matches(r.Name, q) || r.Help is { } h && MainViewModel.Matches(h, q);
    }

    void RefreshView()
    {
        _view.Refresh();
        Raise(nameof(EmptyText));
    }

    internal void UpdatePending()
    {
        _pendingCount = _rows.Count(r => r.IsPending);
        _errorCount = _rows.Count(r => r.HasError);
        Raise(nameof(HasPending));
        Raise(nameof(PendingText));
        Raise(nameof(RecommendedText));
        Raise(nameof(Headline));
        Raise(nameof(HeadlineState));
        Chips[0].Count = _rows.Count;
        Chips[1].Count = _rows.Count(r => r.HasRecommended && !r.IsRecommended);
        Chips[2].Count = _rows.Count(r => r.IsNotDefault);
        Chips[3].Count = _pendingCount;
        _bar.Count = 0;                                 // the text holds two numbers: it is read again even when their sum is the same
        _bar.Count = _pendingCount + _errorCount;
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Marks the recommended values not in effect yet as pending changes (the optional ones stay out); Apply writes them.</summary>
    void StageRecommended()
    {
        var todo = _rows.Where(r => r.WantsRecommended).ToList();
        foreach (var r in todo) r.UseRecommended();
        Toasts.Show(todo.Count == 0 ? Txt.BiosRecommendedAlready : Txt.BiosRecommendedMarked(todo.Count), ToastKind.Info);
    }

    void Discard()
    {
        foreach (var r in _rows.Where(r => r.CanDiscard)) r.Discard();
        UpdatePending();
    }

    void SelectTab(string key)
    {
        if (key == _tab) return;
        _tab = key;
        foreach (var t in Tabs) t.IsSelected = t.Key == key;
        Raise(nameof(IsSettingsTab));
        Raise(nameof(IsBackupsTab));
    }

    // ---------- SCEWIN ----------

    async Task ReadAsync()
    {
        var result = await RunJobAsync(new BiosJob { Mode = BiosJob.Read }, Txt.BiosReading);
        if (result is null) return;
        await LoadAsync(announceDiscard: true);
        if (result.Error is not null) Toasts.Show(result.Error, ToastKind.Error);
        else if (_script is not null) Toasts.Show(Txt.BiosReadDone(_script.Questions.Count), ToastKind.Success);
    }

    /// <summary>The file dialog (tests replace it): the chosen SCEWIN_64.exe, or null when cancelled.</summary>
    internal Func<string?> PickScewin { get; set; } = () =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Txt.ScewinChooseTitle, Filter = $"{Scewin.Exe}|{Scewin.Exe}" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    };

    /// <summary>
    /// Copies the chosen SCEWIN into the tools folder as administrator (checked there: AMI's signature on each copy, the owner); then the page
    /// loads again and Read BIOS is available. Nothing runs from the chosen file.
    /// </summary>
    internal async Task ImportScewinAsync(string? picked)
    {
        if (picked is null) return;
        var result = await RunJobAsync(new BiosJob { Mode = BiosJob.Import, Source = picked }, Txt.ScewinCopying);
        if (result is null) return;
        await LoadAsync(announceDiscard: false);
        if (result.Error is not null) Toasts.Show(result.Error, ToastKind.Error);
        else Toasts.Show(Txt.ScewinCopied(Scewin.ImportFolder), ToastKind.Success);
    }

    async Task RestoreAsync()
    {
        if (_pendingCount > 0) { Toasts.Show(Txt.BiosPendingFirst, ToastKind.Warning); return; }
        await WriteAsync(_diffRows.Where(r => r.IsChecked && r.Restorable).ToDictionary(r => r.Diff.Key, r => r.Diff.Old!.Current!));
    }

    /// <summary>Tests replace these: the processor, the question before the IOMMU goes off, and what runs SCEWIN.</summary>
    internal Func<CpuType> ReadCpu { get; set; } = CpuType.Current;
    internal Func<IReadOnlyList<string>, DialogChoice> AskIommuOff { get; set; } =
        names => Dialog.Choose(Txt.BiosIommuTitle, Txt.BiosIommuMessage(names, AntiCheats.Installed()), Txt.BiosIommuKeep, Txt.BiosIommuTurnOff);
    internal Func<BiosJob, Task<BiosResult?>>? JobRunner { get; set; }

    /// <summary>
    /// Writes through the elevated process: it re-reads the BIOS, saves the backup, imports only these questions and re-reads. Here each
    /// question is checked against the nvram.txt of that last read; only what is confirmed counts as written.
    /// </summary>
    async Task WriteAsync(Dictionary<string, string> changes)
    {
        if (_script is not { } script || changes.Count == 0) return;
        var iommuOff = changes.Where(c => script.Find(c.Key) is { } q && BiosRecommended.TurnsIommuOff(q, c.Value)).Select(c => c.Key).ToList();
        if (iommuOff.Count > 0)
        {
            var answer = AskIommuOff(iommuOff.Select(k => script.Find(k)!.Name).ToList());
            if (answer == DialogChoice.Cancel) return;
            if (answer == DialogChoice.Primary)
            {
                foreach (var k in iommuOff) changes.Remove(k);
                foreach (var r in _rows.Where(r => iommuOff.Contains(r.Question.Key))) r.Discard();
                iommuOff.Clear();
                if (changes.Count == 0) { Toasts.Show(Txt.BiosIommuKept, ToastKind.Info); return; }
            }
        }
        var names = changes.Keys.ToDictionary(k => k, k => script.Find(k)?.Name ?? k);
        var result = await RunJobAsync(new BiosJob
        {
            Mode = BiosJob.Apply, Crc = script.Crc, Changes = changes.Select(c => new BiosChange { Key = c.Key, Value = c.Value }).ToList(),
            IommuOffConfirmed = iommuOff.Count > 0,
        }, Txt.BiosWriting);
        if (result is null) return;
        await LoadAsync(announceDiscard: false);
        if (result.Error is not null)
        {
            Toasts.Show(result.Error + (result.Backup is null ? "" : " " + Txt.BiosBackupKept(result.Backup)), ToastKind.Error);
            return;
        }
        var failed = changes.Where(c => _script?.Find(c.Key) is not { } q || !NvramScript.SameValue(q, q.Current, c.Value)).Select(c => names[c.Key]).ToList();
        var ok = changes.Count - failed.Count;
        if (ok > 0)
        {
            TweakEngine.Instance.Pending.Mark(Txt.BiosPendingName);
            Toasts.Show(Txt.BiosApplied(ok, changes.Count, result.Backup), ToastKind.Warning); // warning: only takes effect after a restart
        }
        if (failed.Count > 0) Toasts.Show((ok == 0 ? Txt.BiosNothingWritten + " " : "") + Txt.BiosNotApplied(failed, result.Messages), ToastKind.Error);
    }

    /// <summary>
    /// Runs as administrator: directly, if the toolbox already is, or through the elevated process (UAC), which returns the result in a
    /// file in the protected folder. Null = UAC cancelled or error already reported.
    /// </summary>
    async Task<BiosResult?> RunJobAsync(BiosJob job, string busyText)
    {
        job.RunId = Guid.NewGuid().ToString();
        if (JobRunner is { } run) return await run(job);
        SetBusy(true, busyText);
        try
        {
            return await TweakEngine.Instance.RunExclusiveAsync(async () =>
            {
                if (Elevation.IsAdmin) return await Task.Run(() => Scewin.RunAsync(job));
                await ElevatedRunner.RunAsync(new ElevatedJob { Bios = job });
                return Scewin.LoadResult(job.RunId) ?? new BiosResult { Error = Txt.BiosNoResult(Log.ElevatedDirectory) };
            });
        }
        catch (ElevationCancelledException ex) { Toasts.Show(ex.Message, ToastKind.Info); return null; }
        catch (Exception ex)
        {
            Log.Error($"BIOS {job.Mode} failed", ex);
            Toasts.Show(ex.Message, ToastKind.Error);
            return null;
        }
        finally { SetBusy(false, null); }
    }

    void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        Status = status;
        Raise(nameof(IsBusy));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- backups ----------

    async Task CompareAsync()
    {
        var backup = _selectedBackup;
        var current = _script;
        // When the same backup is reloaded (F5, returning to the page), the checked items stay.
        var keep = backup?.Name == _diffFor ? _diffRows.Where(r => r.IsChecked).Select(r => r.Diff.Key).ToHashSet() : new HashSet<string>();
        _diffFor = backup?.Name;
        _backupScript = null;
        _comparing = backup is { Problem: null } && current is not null;
        SetDiffRows(new());
        CompareError = backup?.Problem ?? (backup is not null && current is null ? Txt.BiosCompareNeedsRead : null);
        if (!_comparing) return;
        try
        {
            var script = await Task.Run(() => Scewin.LoadBackup(backup!.Name));
            if (_selectedBackup != backup || _script != current) return;
            _backupScript = script;
            _comparing = false;
            CompareError = CanRestoreBackup ? null : Txt.BiosOtherLayout(script.Crc, current!.Crc);
            var rows = NvramScript.Compare(script, current!).Select(d => new BiosDiffRow(this, d)).ToList();
            foreach (var r in rows) if (keep.Contains(r.Diff.Key)) r.IsChecked = true;
            SetDiffRows(rows);
        }
        catch (Exception ex)
        {
            Log.Error($"BIOS: comparing backup {backup!.Name} failed", ex);
            if (_selectedBackup != backup) return;
            _comparing = false;
            CompareError = ex.Message;
        }
    }

    void SetDiffRows(List<BiosDiffRow> rows)
    {
        _diffRows = rows;
        DiffView = new ListCollectionView(rows) { Filter = o => _diffFilter.Trim().Length == 0 || MainViewModel.Matches(((BiosDiffRow)o).Name, _diffFilter.Trim()) };
        UpdateChecked();
    }

    internal void UpdateChecked()
    {
        _checkedCount = _diffRows.Count(r => r.IsChecked);
        Raise(nameof(DiffStats));
        Raise(nameof(NoDifferences));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Check/uncheck acts on the visible (filtered) rows that can be restored, as on the Services page.</summary>
    void Check(bool value)
    {
        foreach (var r in _diffView.Cast<BiosDiffRow>().Where(r => r.Restorable).ToList()) r.IsChecked = value;
    }

    static void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) { Toasts.Show(Txt.FolderNotFound(path), ToastKind.Error); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", ProcessRunner.Quote(path)) { UseShellExecute = true })?.Dispose();
    }
}
