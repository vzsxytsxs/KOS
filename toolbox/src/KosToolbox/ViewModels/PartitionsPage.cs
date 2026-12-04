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

public sealed record OpChoice(string Key, string Label);

public sealed class DiskRow(DiskInfo disk)
{
    public DiskInfo Disk { get; } = disk;
    public string Title => Txt.PartsDiskTitle(Disk.Number, Disk.FriendlyName);
    public string Details => $"{DiskInfo.SizeText(Disk.Size)} · {Disk.PartitionStyle} · {Disk.BusType}" +
        (Disk.LargestFreeExtent >= 1L << 20 ? $" · {DiskInfo.SizeText(Disk.LargestFreeExtent)} {Txt.PartsFree}" : "") + (Disk.IsWindowsDisk(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "");
}

public sealed class PartitionRow(PartitionInfo p)
{
    public PartitionInfo Partition { get; } = p;
    public string Title => $"{Partition.PartitionNumber}  {(Partition.DriveLetter is { } l ? l + ":" : "")}  {(string.IsNullOrEmpty(Partition.Label) ? Partition.Type : Partition.Label)}";
    public string Details => $"{DiskInfo.SizeText(Partition.Size)} · {Partition.FileSystem ?? "RAW"}" + (Partition.IsEsp ? " · EFI" : "") +
        (Partition.RunsWindows(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "") + (Partition.BitLocker == BitLockerState.Encrypted ? " · BitLocker" : "");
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
    bool _advanced, _busy, _toUsb, _installed, _storageOff, _storageRestart;
    PartitionRow? _boot;
    List<string> _plan = new();
    object? _planned; // the job the plan was shown for; any change of the form clears it

    public PartitionsPageViewModel() : this(new RealPartitionHost()) { }

    public PartitionsPageViewModel(IPartitionHost host) : base("partitions", Txt.PagePartitions, "", Txt.PagePartitionsSubtitle)
    {
        _host = host;
        _op = Operations[0];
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
    public IReadOnlyList<OpChoice> Operations { get; } = Txt.PartsOps.Select(o => new OpChoice(o.Key, o.Label)).ToList();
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
            SelectedPartition = null;
            BootPartition = Partitions.FirstOrDefault(p => p.Partition.IsEsp) ?? Partitions.FirstOrDefault(p => p.Partition.IsActive);
            Raise(nameof(HasNoPartitions));
            ClearPlan();
        }
    }
    public PartitionRow? SelectedPartition { get => _partition; set { if (Set(ref _partition, value)) ClearPlan(); } }
    public PartitionRow? BootPartition { get => _boot; set { if (Set(ref _boot, value)) ClearPlan(); } }
    public bool HasNoPartitions => _disk is not null && Partitions.Count == 0;

    public OpChoice Operation
    {
        get => _op;
        set { if (!Set(ref _op, value)) return; Raise(nameof(ShowSize)); Raise(nameof(ShowFileSystem)); Raise(nameof(ShowLabel)); Raise(nameof(ShowLetter)); Raise(nameof(ShowStyle)); Raise(nameof(SizeCaption)); ClearPlan(); }
    }
    PartitionOpKind Kind => Enum.Parse<PartitionOpKind>(_op.Key);
    public bool ShowSize => Kind is PartitionOpKind.Create or PartitionOpKind.Resize;
    public string SizeCaption => Kind == PartitionOpKind.Resize ? Txt.PartsNewSizeGb : Txt.PartsSizeGb;
    public bool ShowFileSystem => Kind is PartitionOpKind.Create or PartitionOpKind.Format;
    public bool ShowLabel => Kind is PartitionOpKind.Create or PartitionOpKind.Format or PartitionOpKind.SetLabel;
    public bool ShowLetter => Kind is PartitionOpKind.Create or PartitionOpKind.SetLetter or PartitionOpKind.CreateEsp;
    public bool ShowStyle => Kind is PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle;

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
    public string? Refusal { get => _refusal; private set => Set(ref _refusal, value); }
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
        if (BuildOp() is not { } op) { Raise(nameof(HasPlan)); return; }
        Refusal = PartitionOps.Refusal(_disk.Disk, op, _advanced, DiskLayout.SystemDrive);
        SetPlan(PartitionOps.Plan(_disk.Disk, op), new PartitionJob { Op = op, Fingerprint = _disk.Disk.Fingerprint, Advanced = _advanced });
    }

    void ShowInstallPlan()
    {
        ClearPlan();
        if (_disk is null) return;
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
        Raise(nameof(Plan)); Raise(nameof(HasPlan)); Raise(nameof(ConfirmPrompt)); Raise(nameof(ChangePlanned)); Raise(nameof(InstallPlanned));
    }

    void ClearPlan()
    {
        _plan = new();
        _planned = null;
        Refusal = null;
        Typed = "";
        Raise(nameof(Plan)); Raise(nameof(HasPlan)); Raise(nameof(ConfirmPrompt)); Raise(nameof(ChangePlanned)); Raise(nameof(InstallPlanned));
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
