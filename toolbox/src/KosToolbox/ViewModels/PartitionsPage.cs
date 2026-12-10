using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Partitions;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.ViewModels;

/// <summary>An operation: <see cref="Label"/> names it in full (the form's title), <see cref="Short"/> is its button beside what it acts on.</summary>
public sealed record OpChoice(string Key, string Label, string Short);

public sealed class DiskRow(DiskInfo disk)
{
    public DiskInfo Disk { get; } = disk;
    public string Glyph => Disk.IsUsb ? "" : "";
    // The tile's container has no other name for UI Automation.
    public override string ToString() => $"{Title}, {Details}";
    public string Title => Txt.PartsDiskTitle(Disk.Number, Disk.FriendlyName);
    public string Details => $"{DiskInfo.SizeText(Disk.Size)} · {Disk.PartitionStyle} · {Disk.BusType}" +
        (Disk.LargestFreeExtent >= 1L << 20 ? $" · {DiskInfo.SizeText(Disk.LargestFreeExtent)} {Txt.PartsFree}" : "") + (Disk.IsWindowsDisk(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "");
}

public sealed class PartitionRow(PartitionInfo p)
{
    public PartitionInfo Partition { get; } = p;
    // Number, letter (when it has one) and name, two spaces apart: with no letter there is no hole where it would be.
    public string Title => string.Join("  ", new[] { Partition.PartitionNumber.ToString(), Partition.DriveLetter is { } l ? l + ":" : "", string.IsNullOrEmpty(Partition.Label) ? Partition.Type : Partition.Label }.Where(s => s.Length > 0));
    public string Details => $"{DiskInfo.SizeText(Partition.Size)} · {Partition.FileSystem ?? "RAW"}" + (Partition.IsEsp ? " · EFI" : "") +
        (Partition.RunsWindows(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "") + (Partition.BitLocker == BitLockerState.Encrypted ? " · BitLocker" : "");
}

/// <summary>A piece of the disk map: a partition, or free space between partitions (<see cref="Row"/> is null).</summary>
public sealed class MapPart(PartitionRow? row, long size)
{
    const long MiB = 1L << 20;
    public PartitionRow? Row { get; } = row;
    public long Size { get; } = size;
    public bool IsFree => Row is null;
    public string Title => Row?.Title ?? Txt.PartsFreeSpace;
    public string Details => Row?.Details ?? DiskInfo.SizeText(Size);
    /// <summary>Its share of the map's width.</summary>
    public double Weight => Size;
    // The piece's container has no other name for UI Automation.
    public override string ToString() => $"{Title}, {Details}";

    /// <summary>
    /// The disk's partitions in the order they lie on it, with the free space between them. Free space is drawn only when the disk
    /// reports a free block of 1 MB or more (the page's own rule for "has free space", the one a new partition is refused by), so the
    /// map never offers space a Create would be refused. The first megabyte holds the partition table; alignment leftovers of up to
    /// 1 MB aren't drawn.
    /// </summary>
    public static List<MapPart> Of(DiskInfo disk, IEnumerable<PartitionRow> rows)
    {
        var parts = new List<MapPart>();
        var free = disk.LargestFreeExtent >= MiB;
        var end = MiB;
        foreach (var r in rows.OrderBy(r => r.Partition.Offset))
        {
            if (free && r.Partition.Offset - end > MiB) parts.Add(new MapPart(null, r.Partition.Offset - end));
            parts.Add(new MapPart(r, r.Partition.Size));
            end = Math.Max(end, r.Partition.Offset + r.Partition.Size);
        }
        if (free && disk.Size - end > MiB) parts.Add(new MapPart(null, disk.Size - end));
        if (free && !parts.Any(p => p.IsFree)) parts.Add(new MapPart(null, disk.LargestFreeExtent)); // the offsets show no gap: still selectable
        return parts;
    }
}

/// <summary>Where the page reads the disks and applies a change: the real system, or fakes in the tests.</summary>
public interface IPartitionHost
{
    Task<List<DiskInfo>> ReadAsync();
    Task<PartitionResult> ApplyAsync(PartitionJob job);
    Task<PartitionResult> InstallAsync(InstallJob job);
    /// <summary>The storage API can't list disks (<see cref="DiskLayout.StorageApiOff"/>).</summary>
    bool StorageApiOff();
    /// <summary>Turns the Storage Spaces driver on (Services › Storage, boot start) through its catalog entry; true when it reads back on.</summary>
    Task<bool> EnableStorageApiAsync();
}

sealed class RealPartitionHost : IPartitionHost
{
    public Task<List<DiskInfo>> ReadAsync() => DiskLayout.ReadAsync();
    public bool StorageApiOff() => DiskLayout.StorageApiOff();

    public async Task<bool> EnableStorageApiAsync()
    {
        if (KosToolbox.Core.Catalog.KosCatalog.Find("svc-spaceport") is not { } tweak) return false;
        var vm = new TweakViewModel(tweak);
        await vm.RefreshAsync();
        return await vm.ApplyAsync("boot") && vm.State is { Status: KosToolbox.Core.Tweaks.TweakStatus.Matched, Option: "boot" };
    }

    public async Task<PartitionResult> ApplyAsync(PartitionJob job)
    {
        if (Elevation.IsAdmin) return await Task.Run(() => PartitionOps.ExecuteAsync(job));
        await ElevatedRunner.RunAsync(new ElevatedJob { Partition = job });
        return PartitionOps.LoadResult(job.RunId) ?? new PartitionResult { Error = Txt.PartsNoResult(Log.ElevatedDirectory) };
    }

    public async Task<PartitionResult> InstallAsync(InstallJob job)
    {
        if (Elevation.IsAdmin) return await Task.Run(() => WindowsInstall.ExecuteAsync(job));
        await ElevatedRunner.RunAsync(new ElevatedJob { Install = job });
        return WindowsInstall.LoadResult(job.RunId) ?? new PartitionResult { Error = Txt.PartsNoResult(Log.ElevatedDirectory) };
    }
}

/// <summary>
/// Partitioner v1 and Windows install. A change is never applied straight from the form: Show plan computes the dry run and the refusal
/// on the disk as read, then Apply needs the disk typed exactly; the elevated side reads the disk again and checks all of it.
/// </summary>
public sealed class PartitionsPageViewModel : PageViewModel
{
    readonly IPartitionHost _host;
    DiskRow? _disk;
    PartitionRow? _partition;
    OpChoice _op;
    string _size = "", _label = "", _typed = "", _image = "", _index = "1";
    string? _fileSystem = "NTFS", _letter = Txt.PartsAutoLetter, _style = "GPT", _status, _refusal;
    bool _advanced, _busy, _toUsb, _installed, _storageOff, _storageRestart, _formOpen, _planInstall;
    PartitionRow? _boot;
    MapPart? _part;
    List<MapPart> _map = new();
    List<string> _plan = new();
    object? _planned; // the job the plan was shown for; any change of the form clears it

    public PartitionsPageViewModel() : this(new RealPartitionHost()) { }

    public PartitionsPageViewModel(IPartitionHost host) : base("partitions", Txt.PagePartitions, "", Txt.PagePartitionsSubtitle)
    {
        _host = host;
        _op = Operations[0];
        DiskActions = Pick(OnDisk);
        ChooseCommand = new RelayCommand(p => { Operation = (OpChoice)p!; ClearPlan(); }, _ => !_busy && _disk is not null);
        ShowPlanCommand = new RelayCommand(ShowPlan, () => !_busy && _disk is not null);
        ApplyCommand = new AsyncCommand(ApplyAsync, () => CanApply);
        ShowInstallPlanCommand = new RelayCommand(ShowInstallPlan, () => !_busy && _disk is not null);
        InstallCommand = new AsyncCommand(InstallAsync, () => CanApply);
        BrowseCommand = new RelayCommand(Browse);
        EnableStorageCommand = new AsyncCommand(EnableStorageAsync, () => !_busy && _storageOff && !_storageRestart);
        RestartCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 5") { UseShellExecute = false, CreateNoWindow = true }));
    }

    public ObservableCollection<DiskRow> Disks { get; } = new();
    public ObservableCollection<PartitionRow> Partitions { get; } = new();
    public IReadOnlyList<OpChoice> Operations { get; } = Txt.PartsOps.Zip(Txt.PartsOpsShort, (o, s) => new OpChoice(o.Key, o.Label, s.Label)).ToList();
    // What each operation acts on: its button is offered beside that, and nowhere else. Every operation is in exactly one list.
    internal static readonly string[] OnPartition = ["Resize", "Format", "SetLetter", "SetLabel", "Delete"], OnFree = ["Create", "CreateEsp"], OnDisk = ["Initialize", "ConvertStyle", "Clear"];
    IReadOnlyList<OpChoice> Pick(string[] keys) => keys.Select(k => Operations.Single(o => o.Key == k)).ToList();
    /// <summary>What can be done to the whole disk: on the disk's own line.</summary>
    public IReadOnlyList<OpChoice> DiskActions { get; }
    /// <summary>What can be done to the piece chosen on the map: a partition's operations, or the two that use free space.</summary>
    public IReadOnlyList<OpChoice> PartActions => Pick(_part is null ? [] : _part.IsFree ? OnFree : OnPartition);
    /// <summary>A button of <see cref="DiskActions"/> or <see cref="PartActions"/>: opens that operation's form. Nothing is planned or applied yet.</summary>
    public ICommand ChooseCommand { get; }
    public IReadOnlyList<string> FileSystems { get; } = PartitionOps.FileSystems;
    public IReadOnlyList<string> Styles { get; } = new[] { "GPT", "MBR" };
    public IReadOnlyList<string> Letters { get; } = new[] { Txt.PartsAutoLetter }.Concat(Enumerable.Range('D', 23).Select(c => ((char)c).ToString())).ToList();

    public ICommand ShowPlanCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand ShowInstallPlanCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand EnableStorageCommand { get; }
    /// <summary>The Storage Spaces driver is off, so the disk list is empty whatever the PC has.</summary>
    public bool StorageOff { get => _storageOff; private set => Set(ref _storageOff, value); }
    public bool StorageRestart { get => _storageRestart; private set => Set(ref _storageRestart, value); }

    public DiskRow? SelectedDisk
    {
        get => _disk;
        set
        {
            if (!Set(ref _disk, value)) return;
            Partitions.Clear();
            foreach (var p in value?.Disk.Partitions ?? new()) Partitions.Add(new PartitionRow(p));
            _map = value is null ? new() : MapPart.Of(value.Disk, Partitions);
            Raise(nameof(Map));
            Select(null, null);
            FormOpen = false; // another disk: whatever was being filled in was for the other one
            BootPartition = Partitions.FirstOrDefault(p => p.Partition.IsEsp) ?? Partitions.FirstOrDefault(p => p.Partition.IsActive);
            Raise(nameof(HasNoPartitions));
            ClearPlan();
        }
    }
    /// <summary>The selected disk as a map: its partitions and the free space, in the order they lie on it.</summary>
    public IReadOnlyList<MapPart> Map => _map;
    /// <summary>The piece chosen on the map; null = nothing (only the disk's own operations are offered).</summary>
    public MapPart? SelectedPart { get => _part; set => Select(value, value?.Row); }
    public PartitionRow? SelectedPartition { get => _partition; set => Select(value is null ? null : _map.FirstOrDefault(m => m.Row == value), value); }
    public bool HasSelection => _part is not null;
    public string? SelectionTitle => _part?.Title;
    public string? SelectionDetails => _part is null ? null
        : _part.IsFree ? Txt.PartsLargestFree(DiskInfo.SizeText(_disk?.Disk.LargestFreeExtent ?? 0)) // Windows chooses where a new partition goes: the line says the largest block, not this gap
        : _part.Details + (_part.Row!.Partition.SizeRemaining is { } left ? $" · {DiskInfo.SizeText(left)} {Txt.PartsFree}" : "");
    /// <summary>Where Install Windows would put it: said in the Install group itself, which may be far from the map.</summary>
    public string InstallTargetText => _partition is null ? Txt.PartsSelectPartition : Txt.InstallTargetIs(_partition.Title);
    /// <summary>The form of the chosen operation is shown: after one was chosen, until the selection changes.</summary>
    public bool FormOpen { get => _formOpen; private set => Set(ref _formOpen, value); }

    /// <summary>A change of what is selected (a partition, free space or nothing) closes the form and clears the plan and what was typed:
    /// a plan is only ever applied to the selection it was shown for.</summary>
    void Select(MapPart? part, PartitionRow? row)
    {
        if (ReferenceEquals(_part, part) && ReferenceEquals(_partition, row)) return;
        _part = part;
        _partition = row;
        FormOpen = false;
        ClearPlan();
        foreach (var name in new[] { nameof(SelectedPart), nameof(SelectedPartition), nameof(HasSelection), nameof(SelectionTitle), nameof(SelectionDetails), nameof(PartActions), nameof(InstallTargetText) }) Raise(name);
    }
    public PartitionRow? BootPartition { get => _boot; set { if (Set(ref _boot, value)) ClearPlan(); } }
    public bool HasNoPartitions => _disk is not null && Partitions.Count == 0;

    public OpChoice Operation
    {
        get => _op;
        set { FormOpen = true; if (!Set(ref _op, value)) return; Raise(nameof(ShowSize)); Raise(nameof(ShowFileSystem)); Raise(nameof(ShowLabel)); Raise(nameof(ShowLetter)); Raise(nameof(ShowStyle)); Raise(nameof(ShowWhere)); Raise(nameof(SizeCaption)); ClearPlan(); }
    }
    PartitionOpKind Kind => Enum.Parse<PartitionOpKind>(_op.Key);
    public bool ShowSize => Kind is PartitionOpKind.Create or PartitionOpKind.Resize;
    public string SizeCaption => Kind == PartitionOpKind.Resize ? Txt.PartsNewSizeGb : Txt.PartsSizeGb;
    public bool ShowFileSystem => Kind is PartitionOpKind.Create or PartitionOpKind.Format;
    public bool ShowLabel => Kind is PartitionOpKind.Create or PartitionOpKind.Format or PartitionOpKind.SetLabel;
    public bool ShowLetter => Kind is PartitionOpKind.Create or PartitionOpKind.SetLetter or PartitionOpKind.CreateEsp;
    public bool ShowStyle => Kind is PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle;
    /// <summary>The operation makes a partition in free space: Windows picks the free block, not the click on the map (the form says so).</summary>
    public bool ShowWhere => Kind is PartitionOpKind.Create or PartitionOpKind.CreateEsp;

    public string Size { get => _size; set { if (Set(ref _size, value)) ClearPlan(); } }
    public string? FileSystem { get => _fileSystem; set { if (Set(ref _fileSystem, value)) ClearPlan(); } }
    public string Label { get => _label; set { if (Set(ref _label, value)) ClearPlan(); } }
    public string? Letter { get => _letter; set { if (Set(ref _letter, value)) ClearPlan(); } }
    public string? Style { get => _style; set { if (Set(ref _style, value)) ClearPlan(); } }
    public bool Advanced { get => _advanced; set { if (Set(ref _advanced, value)) ClearPlan(); } }

    public bool ToUsb { get => _toUsb; set { if (Set(ref _toUsb, value)) { Raise(nameof(ToPartition)); Raise(nameof(InstallMode)); ClearPlan(); } } }
    public IReadOnlyList<string> InstallModes { get; } = new[] { Txt.InstallToPartition, Txt.InstallToUsb };
    public int InstallMode { get => _toUsb ? 1 : 0; set => ToUsb = value == 1; }
    public bool ToPartition { get => !_toUsb; set => ToUsb = !value; }
    public string ImageFile { get => _image; set { if (Set(ref _image, value)) ClearPlan(); } }
    public string Index { get => _index; set { if (Set(ref _index, value)) ClearPlan(); } }
    public bool Installed { get => _installed; private set => Set(ref _installed, value); }

    public IReadOnlyList<string> Plan => _plan;
    public bool HasPlan => _plan.Count > 0;
    public bool ChangePlanned => _planned is PartitionJob;
    public bool InstallPlanned => _planned is InstallJob;
    public string? Refusal { get => _refusal; private set { if (Set(ref _refusal, value)) { Raise(nameof(ShowsChangePlan)); Raise(nameof(ShowsInstallPlan)); } } }
    /// <summary>The plan, its refusal and the typed confirmation are drawn where they were asked for: in the operation's form, or in Install Windows.</summary>
    public bool ShowsChangePlan => !_planInstall && (HasPlan || _refusal is not null);
    public bool ShowsInstallPlan => _planInstall && (HasPlan || _refusal is not null);
    public string ConfirmPrompt => _disk is null ? "" : Txt.PartsTypeToConfirm(_disk.Disk.ConfirmationText);
    public string Typed { get => _typed; set => Set(ref _typed, value); }
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public bool IsBusy => _busy;

    /// <summary>A plan is shown, nothing refuses it, and the typed text names this disk.</summary>
    public bool CanApply => !_busy && _planned is not null && _refusal is null && _disk is not null &&
        string.Equals(_typed.Trim(), _disk.Disk.ConfirmationText, StringComparison.OrdinalIgnoreCase);

    public override async Task RefreshAsync()
    {
        SetBusy(true, Txt.PartsReading);
        try
        {
            var keep = _disk?.Disk.Number;
            StorageOff = _host.StorageApiOff();
            var disks = await _host.ReadAsync();
            Disks.Clear();
            foreach (var d in disks) Disks.Add(new DiskRow(d));
            SelectedDisk = Disks.FirstOrDefault(d => d.Disk.Number == keep) ?? Disks.FirstOrDefault(d => !d.Disk.IsWindowsDisk(DiskLayout.SystemDrive)) ?? Disks.FirstOrDefault();
            Status = null;
        }
        catch (Exception ex) { Log.Error("Partitions: read failed", ex); Status = ex.Message; }
        finally { SetBusy(false, Status); }
    }

    async Task EnableStorageAsync()
    {
        var ok = await _host.EnableStorageApiAsync();
        StorageRestart = ok;
        Status = ok ? Txt.PartsStorageOn : Txt.PartsStorageNotOn;
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>The form as a request; null with <see cref="Refusal"/> set when it is incomplete.</summary>
    internal PartitionOp? BuildOp()
    {
        var op = new PartitionOp { Kind = Kind, Disk = _disk!.Disk.Number };
        if (Kind is PartitionOpKind.Delete or PartitionOpKind.Format or PartitionOpKind.Resize or PartitionOpKind.SetLetter or PartitionOpKind.SetLabel)
        {
            if (_partition is null) { Refusal = Txt.PartsSelectPartition; return null; }
            op.Partition = _partition.Partition.PartitionNumber;
        }
        if (ShowSize && (_size.Trim().Length > 0 || Kind == PartitionOpKind.Resize))
        {
            if (!double.TryParse(_size.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var gb) || gb <= 0 || gb > 1 << 20) { Refusal = Txt.PartsBadSize; return null; }
            op.Size = (long)Math.Round(gb * (1L << 30) / (1L << 20)) * (1L << 20); // whole MB
        }
        if (ShowFileSystem) op.FileSystem = _fileSystem;
        if (ShowLabel && (_label.Length > 0 || Kind == PartitionOpKind.SetLabel)) op.Label = _label;
        if (ShowLetter && _letter is { Length: 1 } l) op.Letter = l[0];
        if (ShowStyle) op.Style = _style;
        try { PartitionOps.ValidateShape(op); }
        catch (InvalidOperationException ex) { Refusal = ex.Message; return null; }
        return op;
    }

    void ShowPlan()
    {
        ClearPlan();
        if (_disk is null) return;
        _planInstall = false;
        FormOpen = true;
        if (BuildOp() is not { } op) { Raise(nameof(HasPlan)); return; }
        Refusal = PartitionOps.Refusal(_disk.Disk, op, _advanced, DiskLayout.SystemDrive);
        SetPlan(PartitionOps.Plan(_disk.Disk, op), new PartitionJob { Op = op, Fingerprint = _disk.Disk.Fingerprint, Advanced = _advanced });
    }

    void ShowInstallPlan()
    {
        ClearPlan();
        if (_disk is null) return;
        _planInstall = true;
        var job = new InstallJob { Mode = _toUsb ? InstallJob.ToUsb : InstallJob.ToPartition, Disk = _disk.Disk.Number, Fingerprint = _disk.Disk.Fingerprint, RunId = Guid.NewGuid().ToString(),
            ImageFile = _image.Trim().Length > 0 ? _image.Trim() : null };
        if (!_toUsb)
        {
            job.Advanced = _advanced;
            job.Partition = _partition?.Partition.PartitionNumber;
            job.BootPartition = _boot?.Partition.PartitionNumber;
            job.Index = int.TryParse(_index, out var i) ? i : 0;
            if (_partition is null) { Refusal = Txt.PartsSelectPartition; Raise(nameof(HasPlan)); return; }
        }
        try { WindowsInstall.Validate(job); }
        catch (InvalidOperationException ex) { Refusal = ex.Message; Raise(nameof(HasPlan)); return; }
        Refusal = WindowsInstall.Refusal(_disk.Disk, job, DiskLayout.SystemDrive);
        SetPlan(WindowsInstall.Plan(_disk.Disk, job), job);
    }

    void SetPlan(List<string> plan, object job)
    {
        _plan = plan;
        _planned = job;
        Raise(nameof(Plan)); Raise(nameof(HasPlan)); Raise(nameof(ConfirmPrompt)); Raise(nameof(ChangePlanned)); Raise(nameof(InstallPlanned)); Raise(nameof(ShowsChangePlan)); Raise(nameof(ShowsInstallPlan));
    }

    void ClearPlan()
    {
        _plan = new();
        _planned = null;
        Refusal = null;
        Typed = "";
        Raise(nameof(Plan)); Raise(nameof(HasPlan)); Raise(nameof(ConfirmPrompt)); Raise(nameof(ChangePlanned)); Raise(nameof(InstallPlanned)); Raise(nameof(ShowsChangePlan)); Raise(nameof(ShowsInstallPlan));
    }

    async Task ApplyAsync()
    {
        if (!CanApply || _planned is not PartitionJob job) return;
        job.Typed = _typed.Trim();
        job.RunId = Guid.NewGuid().ToString();
        await RunAsync(() => _host.ApplyAsync(job), Txt.PartsApplying, Txt.PartsChanged);
    }

    async Task InstallAsync()
    {
        if (!CanApply || _planned is not InstallJob job) return;
        job.Typed = _typed.Trim();
        job.RunId = Guid.NewGuid().ToString();
        var installed = await RunAsync(() => _host.InstallAsync(job), Txt.PartsInstalling, job.Mode == InstallJob.ToUsb ? Txt.UsbDone : Txt.InstallDone);
        Installed = installed && job.Mode == InstallJob.ToPartition;
    }

    async Task<bool> RunAsync(Func<Task<PartitionResult>> run, string busy, string done)
    {
        SetBusy(true, busy);
        PartitionResult? r = null;
        try
        {
            r = await TweakEngine.Instance.RunExclusiveAsync(run);
            if (r.Ok) Toasts.Show(done, ToastKind.Success);
            else Toasts.Show(Txt.PartsFailed(r.Error ?? "?"), ToastKind.Error);
        }
        catch (ElevationCancelledException ex) { Toasts.Show(ex.Message, ToastKind.Info); }
        catch (Exception ex) { Log.Error("Partitions: change failed", ex); Toasts.Show(ex.Message, ToastKind.Error); }
        finally { SetBusy(false, null); }
        ClearPlan();
        await RefreshAsync(); // what is confirmed is what the disks say now
        return r?.Ok == true;
    }

    void Browse()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = _toUsb ? Txt.PartsIsoFilter : Txt.PartsImageFilter };
        if (dlg.ShowDialog() == true) ImageFile = dlg.FileName;
    }

    void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        Status = status;
        Raise(nameof(IsBusy));
        CommandManager.InvalidateRequerySuggested();
    }
}
