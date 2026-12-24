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

/// <summary>An operation: <see cref="Label"/> names it in full (the form's title), <see cref="Short"/> is its line in the action column.</summary>
public sealed record OpChoice(string Key, string Label, string Short);

/// <summary>A line of the action column: greyed out when <see cref="PartitionOps"/> refuses it for the selection, with the refusal as its tooltip.</summary>
public sealed record PartsAction(OpChoice Op, string? Refusal)
{
    public bool IsEnabled => Refusal is null;
    public string Short => Op.Short;
    public string ToolTip => Refusal ?? Op.Label;
    public override string ToString() => Op.Short;
}

/// <summary>A line of the table: a disk (<see cref="DiskRow"/>), or a partition or unallocated space (<see cref="MapPart"/>, also a block of the map).</summary>
public abstract class PartsItem : ObservableObject
{
    bool _selected;
    /// <summary>The page's one selection, drawn in the table and on the map.</summary>
    public bool IsSelected { get => _selected; internal set => Set(ref _selected, value); }
    public abstract DiskInfo Disk { get; }
    public abstract string Name { get; }
    public virtual string FileSystem => "";
    public abstract long Size { get; }
    public string Capacity => DiskInfo.SizeText(Size);
    public abstract string Info { get; }
    /// <summary>The used share (0 to 1) for the usage bar; null = no bar (no volume to measure).</summary>
    public virtual double? Used => null;
    public bool HasBar => Used is not null;
    /// <summary>90 % or more used: the bar is drawn in the strongest shade and the information says so.</summary>
    public bool AlmostFull => Used >= 0.9;
    /// <summary>What a pending change makes of it (or the disk has pending changes): the table and the map show it as it will be.</summary>
    public bool IsPending { get; internal set; }
    public bool IsHeader => this is DiskRow;
    public override string ToString() => $"{Name}, {Capacity}, {Info}";
}

public sealed class DiskRow : PartsItem
{
    readonly DiskInfo _disk;

    /// <summary>The disk as the page shows it (after the pending changes); <paramref name="read"/> is the disk as read, to mark what the pending changes alter.</summary>
    public DiskRow(DiskInfo disk, DiskInfo? read = null)
    {
        _disk = disk;
        Map = MapPart.Of(disk, disk.Partitions.Select(p => new PartitionRow(p)));
        if (read is null || ReferenceEquals(read, disk)) return;
        IsPending = true;
        var before = MapPart.Of(read, read.Partitions.Select(p => new PartitionRow(p)));
        foreach (var m in Map) m.IsPending = !before.Any(b => b.SameAs(m));
    }

    public override DiskInfo Disk => _disk;
    public string Glyph => Disk.IsUsb ? "" : "";
    public string Title => Txt.PartsDiskTitle(Disk.Number, Disk.FriendlyName);
    public string Details => $"{DiskInfo.SizeText(Disk.Size)} · {Disk.PartitionStyle} · {Disk.BusType}" +
        (Disk.LargestFreeExtent >= 1L << 20 ? $" · {DiskInfo.SizeText(Disk.LargestFreeExtent)} {Txt.PartsFree}" : "") + (Disk.IsWindowsDisk(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "");
    public override string Name => Title;
    public override long Size => Disk.Size;
    public override string Info => string.Join(", ", new[] { Disk.PartitionStyle, Disk.BusType, Disk.IsWindowsDisk(DiskLayout.SystemDrive) ? Txt.PartsWindowsTag : "", IsPending ? Txt.PartsInfoPending : "" }.Where(s => s.Length > 0));
    /// <summary>The map's line for this disk: its partitions and unallocated space, in the order they lie on it.</summary>
    public IReadOnlyList<MapPart> Map { get; }
    public string MapName => Txt.PartsDiskShort(Disk.Number);
    public string MapDetails => $"{Disk.PartitionStyle} · {DiskInfo.SizeText(Disk.Size)}";
}

public sealed class PartitionRow(PartitionInfo p)
{
    public PartitionInfo Partition { get; } = p;
    // Number, letter (when it has one) and name, two spaces apart: with no letter there is no hole where it would be.
    public string Title => string.Join("  ", new[] { Partition.PartitionNumber.ToString(), Partition.DriveLetter is { } l ? l + ":" : "", string.IsNullOrEmpty(Partition.Label) ? Partition.Type : Partition.Label }.Where(s => s.Length > 0));
    public string Details => $"{DiskInfo.SizeText(Partition.Size)} · {Partition.FileSystem ?? "RAW"}" + (Partition.IsEsp ? " · EFI" : "") +
        (Partition.RunsWindows(DiskLayout.SystemDrive) ? " · " + Txt.PartsWindowsTag : "") + (Partition.BitLocker == BitLockerState.Encrypted ? " · BitLocker" : "");
}

/// <summary>A partition, or unallocated space between partitions (<see cref="Row"/> is null): a line of the table and a block of the map.</summary>
public sealed class MapPart(DiskInfo disk, PartitionRow? row, long size, long offset) : PartsItem
{
    const long MiB = 1L << 20;
    const string RecoveryGuid = "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}";
    public PartitionRow? Row { get; } = row;
    public override DiskInfo Disk { get; } = disk;
    public override long Size { get; } = size;
    public long Offset { get; } = offset;
    public bool IsFree => Row is null;
    public string Title => Row?.Title ?? Txt.PartsFreeSpace;
    public string Details => Row?.Details ?? DiskInfo.SizeText(Size);
    /// <summary>Its share of the map's width.</summary>
    public double Weight => Size;

    PartitionInfo? P => Row?.Partition;
    /// <summary>The letter and the label, or a dash when there is no letter.</summary>
    public override string Name => P is not { } p ? Txt.PartsUnallocated : $"{(p.DriveLetter is { } l ? l + ":" : "—")} {p.Label}".TrimEnd();
    public override string FileSystem => P is null ? "" : P.FileSystem ?? (P.Planned ? "RAW" : "—");
    /// <summary>The block's text on the map: its name and file system.</summary>
    public string MapTitle => P is null ? Txt.PartsUnallocated : $"{Name}{(FileSystem is "" or "—" ? "" : $" ({FileSystem})")}";
    public override double? Used => P is { FileSystem: not null, SizeRemaining: { } left, Size: > 0 } p ? Math.Clamp((p.Size - left) / (double)p.Size, 0, 1) : null;
    public string? UsedText => P is { SizeRemaining: { } left } p && Used is not null ? Txt.PartsUsedOf(DiskInfo.SizeText(p.Size - left), DiskInfo.SizeText(p.Size)) : null;

    /// <summary>What the partition is, in words: its kind, then System, Boot, Active, BitLocker, "almost full", "pending".</summary>
    public override string Info
    {
        get
        {
            if (P is not { } p) return string.Join(", ", new[] { Txt.PartsUnallocated, IsPending ? Txt.PartsInfoPending : "" }.Where(s => s.Length > 0));
            var words = new List<string>
            {
                p.IsEsp ? Txt.PartsInfoEsp
                : string.Equals(p.GptType, PartitionInfo.MsrGuid, StringComparison.OrdinalIgnoreCase) || p.Type == "Reserved" ? Txt.PartsInfoReserved
                : string.Equals(p.GptType, RecoveryGuid, StringComparison.OrdinalIgnoreCase) || p.Type == "Recovery" || p.MbrType == 0x27 ? Txt.PartsInfoRecovery
                : Txt.PartsInfoData,
            };
            if (p.IsSystem) words.Add(Txt.PartsInfoSystem);
            if (p.IsBoot) words.Add(Txt.PartsInfoBoot);
            if (p.IsActive) words.Add(Txt.PartsInfoActive);
            if (p.BitLocker == BitLockerState.Encrypted) words.Add("BitLocker");
            if (AlmostFull) words.Add(Txt.PartsAlmostFull);
            if (IsPending) words.Add(Txt.PartsInfoPending);
            return string.Join(", ", words);
        }
    }

    /// <summary>The same piece of the same disk, unchanged (a partition: the same size, file system, letter and label).</summary>
    internal bool SameAs(MapPart other) => IsFree == other.IsFree && Offset == other.Offset && Size == other.Size &&
        (IsFree || (P!.FileSystem == other.P!.FileSystem && P.DriveLetter == other.P.DriveLetter && P.Label == other.P.Label && !other.P.Planned));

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
            if (free && r.Partition.Offset - end > MiB) parts.Add(new MapPart(disk, null, r.Partition.Offset - end, end));
            parts.Add(new MapPart(disk, r, r.Partition.Size, r.Partition.Offset));
            end = Math.Max(end, r.Partition.Offset + r.Partition.Size);
        }
        if (free && disk.Size - end > MiB) parts.Add(new MapPart(disk, null, disk.Size - end, end));
        if (free && !parts.Any(p => p.IsFree)) parts.Add(new MapPart(disk, null, disk.LargestFreeExtent, end)); // the offsets show no gap: still selectable
        return parts;
    }
}

/// <summary>The typed confirmation of one disk that the pending list changes: Apply needs each one.</summary>
public sealed class DiskConfirm(DiskInfo disk, Action changed) : ObservableObject
{
    string _typed = "";
    public DiskInfo Disk { get; } = disk;
    public string Prompt => Txt.PartsTypeToConfirm(Disk.ConfirmationText);
    public string Typed { get => _typed; set { if (Set(ref _typed, value)) changed(); } }
    public bool Matches => string.Equals(_typed.Trim(), Disk.ConfirmationText, StringComparison.OrdinalIgnoreCase);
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
/// Partitioner and Windows install. Every disk is a line of the table with its partitions and unallocated space under it, and a line of
/// the map; one selection is shared by both. The action column lists what <see cref="PartitionOps"/> can do to the selection, greyed out
/// with the reason when it refuses. An action never runs: it adds a line to the pending list (<see cref="PendingChanges"/>), and the
/// table and the map show the disks as the list will leave them. Apply (the page's pending bar) runs the list in order once each disk
/// is typed, every step checked again on the disk read just before it; Undo removes the last line.
/// </summary>
public sealed class PartitionsPageViewModel : PageViewModel
{
    readonly IPartitionHost _host;
    readonly PendingChanges _pending = new();
    PartsItem? _selected;
    OpChoice _op;
    string _size = "", _label = "", _typed = "", _image = "", _index = "1";
    string? _fileSystem = "NTFS", _letter = Txt.PartsAutoLetter, _style = "GPT", _status, _refusal, _formRefusal;
    bool _advanced, _busy, _toUsb, _installed, _storageOff, _storageRestart, _formOpen, _showPlan, _rebuilding;
    PartitionRow? _boot;
    List<string> _plan = new();
    InstallJob? _planned; // the install the plan was shown for; any change of its form clears it
    IReadOnlyList<DiskConfirm> _confirms = [];

    public PartitionsPageViewModel() : this(new RealPartitionHost()) { }

    public PartitionsPageViewModel(IPartitionHost host) : base("partitions", Txt.PagePartitions, "", Txt.PagePartitionsSubtitle)
    {
        _host = host;
        _op = Operations[0];
        SelectCommand = new RelayCommand(p => Selected = p as PartsItem);
        ChooseCommand = new RelayCommand(p => Choose(p as PartsAction), p => !_busy && p is PartsAction { IsEnabled: true });
        AddCommand = new RelayCommand(Add, () => !_busy && _selected is not null);
        CancelCommand = new RelayCommand(() => FormOpen = false);
        UndoCommand = new RelayCommand(Undo, () => !_busy && HasPending);
        TogglePlanCommand = new RelayCommand(() => ShowPlan = !ShowPlan);
        ApplyCommand = new AsyncCommand(ApplyAsync, () => CanApply);
        ShowInstallPlanCommand = new RelayCommand(ShowInstallPlan, () => !_busy && SelectedDisk is not null);
        InstallCommand = new AsyncCommand(InstallAsync, () => CanInstall);
        BrowseCommand = new RelayCommand(Browse);
        EnableStorageCommand = new AsyncCommand(EnableStorageAsync, () => !_busy && _storageOff && !_storageRestart);
        RestartCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 5") { UseShellExecute = false, CreateNoWindow = true }));
        PendingBar = new PendingBar(Txt.ChangesNotApplied, Txt.Discard, Txt.Apply, () => ApplyCommand.CanExecute(null) ? ApplyAsync() : Task.CompletedTask, Discard, () => CanApply, () => !_busy)
            { ExtraText = Txt.PartsUndo, ExtraCommand = UndoCommand, Note = Txt.PartsPendingShown };
    }

    /// <summary>The disks as the pending list will leave them (as read when nothing is pending), each with its map line.</summary>
    public ObservableCollection<DiskRow> Disks { get; } = new();
    /// <summary>The table: each disk, then its partitions and unallocated space in disk order.</summary>
    public ObservableCollection<PartsItem> Rows { get; } = new();
    /// <summary>The selected disk's partitions (Install Windows' boot partition is one of them).</summary>
    public ObservableCollection<PartitionRow> Partitions { get; } = new();
    public IReadOnlyList<OpChoice> Operations { get; } = Txt.PartsOps.Zip(Txt.PartsOpsShort, (o, s) => new OpChoice(o.Key, o.Label, s.Label)).ToList();
    // What each operation acts on: it is offered when that is selected, and nowhere else. Every operation is in exactly one list.
    internal static readonly string[] OnPartition = ["Resize", "Format", "SetLetter", "SetLabel", "Delete"], OnFree = ["Create", "CreateEsp"], OnDisk = ["Initialize", "ConvertStyle", "Clear"];
    /// <summary>The narrowest block of the map: a 16 MB partition beside a 2 TB one stays readable and clickable.</summary>
    public const double MapMinWidth = 72;
    // Nothing to fill in: choosing them adds the pending line at once.
    static readonly string[] NoFields = ["Delete", "Clear"];
    public IReadOnlyList<string> FileSystems { get; } = PartitionOps.FileSystems;
    public IReadOnlyList<string> Styles { get; } = new[] { "GPT", "MBR" };
    public IReadOnlyList<string> Letters { get; } = new[] { Txt.PartsAutoLetter }.Concat(Enumerable.Range('D', 23).Select(c => ((char)c).ToString())).ToList();

    public ICommand SelectCommand { get; }
    /// <summary>A line of the action column: adds the pending line (Delete, Clear) or opens the operation's form. Nothing runs.</summary>
    public ICommand ChooseCommand { get; }
    public ICommand AddCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand TogglePlanCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand ShowInstallPlanCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand EnableStorageCommand { get; }
    /// <summary>The Storage Spaces driver is off, so the disk list is empty whatever the PC has.</summary>
    public bool StorageOff { get => _storageOff; private set => Set(ref _storageOff, value); }
    public bool StorageRestart { get => _storageRestart; private set => Set(ref _storageRestart, value); }

    // ---------- The selection: one, in the table and on the map ----------

    /// <summary>The selected line of the table (and block of the map): a disk, a partition or unallocated space.</summary>
    public PartsItem? Selected { get => _selected; set { if (!_rebuilding) Select(value); } } // the table drops its selection while its rows are rebuilt
    /// <summary>The disk of the selection.</summary>
    public DiskRow? SelectedDisk
    {
        get => _selected is null ? null : Disks.FirstOrDefault(d => d.Disk.Number == _selected.Disk.Number);
        set => Select(value);
    }
    /// <summary>The selected partition or unallocated space; null when a disk (or nothing) is selected. Setting null selects the disk.</summary>
    public MapPart? SelectedPart { get => _selected as MapPart; set => Select(value ?? (PartsItem?)SelectedDisk); }
    public PartitionRow? SelectedPartition
    {
        get => SelectedPart?.Row;
        set => Select(value is null ? SelectedDisk : Disks.SelectMany(d => d.Map).FirstOrDefault(m => m.Row?.Partition == value.Partition) ?? (PartsItem?)SelectedDisk);
    }
    public bool HasSelection => _selected is not null;
    public string? SelectionTitle => _selected switch { DiskRow d => d.Title, MapPart { IsFree: true } => Txt.PartsUnallocated, MapPart m => m.Row!.Title, _ => null };
    public string? SelectionDetails => _selected switch
    {
        DiskRow d => d.Details,
        MapPart { IsFree: true } m => $"{m.Capacity} · " + Txt.PartsLargestFree(DiskInfo.SizeText(m.Disk.LargestFreeExtent)), // Windows chooses where a new partition goes
        MapPart m => m.Details + (m.Row!.Partition.SizeRemaining is { } left ? $" · {DiskInfo.SizeText(left)} {Txt.PartsFree}" : ""),
        _ => null,
    };
    /// <summary>Where Install Windows would put it: said in the Install group itself, which may be far from the table.</summary>
    public string InstallTargetText => SelectedPartition is not { } p ? Txt.PartsSelectPartition : Txt.InstallTargetIs(p.Title);

    void Select(PartsItem? item)
    {
        if (ReferenceEquals(_selected, item)) return;
        var disk = _selected?.Disk.Number;
        if (_selected is not null) _selected.IsSelected = false;
        _selected = item;
        if (item is not null) item.IsSelected = true;
        if (disk != item?.Disk.Number) FillPartitions();
        FormOpen = false; // whatever was being filled in was for the other selection
        ClearInstallPlan();
        foreach (var name in new[] { nameof(Selected), nameof(SelectedDisk), nameof(SelectedPart), nameof(SelectedPartition), nameof(HasSelection), nameof(SelectionTitle),
                     nameof(SelectionDetails), nameof(Actions), nameof(InstallTargetText) }) Raise(name);
    }

    void FillPartitions()
    {
        Partitions.Clear();
        foreach (var m in SelectedDisk?.Map ?? []) if (m.Row is { } r) Partitions.Add(r);
        BootPartition = Partitions.FirstOrDefault(p => p.Partition.IsEsp) ?? Partitions.FirstOrDefault(p => p.Partition.IsActive);
        Raise(nameof(HasNoPartitions));
    }

    public PartitionRow? BootPartition { get => _boot; set { if (Set(ref _boot, value)) ClearInstallPlan(); } }
    public bool HasNoPartitions => SelectedDisk is not null && Partitions.Count == 0;

    // ---------- The action column ----------

    /// <summary>What can be done to the selection, each greyed out with <see cref="PartitionOps.ActionRefusal"/>'s reason when refused.</summary>
    public IReadOnlyList<PartsAction> Actions
    {
        get
        {
            var keys = _selected switch { DiskRow => OnDisk, MapPart { IsFree: true } => OnFree, MapPart => OnPartition, _ => [] };
            var part = SelectedPart?.Row?.Partition;
            return keys.Select(k => Operations.Single(o => o.Key == k))
                .Select(o => new PartsAction(o, _pending.Blocked(_selected!.Disk.Number) ?? PartitionOps.ActionRefusal(_selected.Disk, Enum.Parse<PartitionOpKind>(o.Key), part, _advanced, DiskLayout.SystemDrive))).ToList();
        }
    }

    void Choose(PartsAction? action)
    {
        if (action is not { IsEnabled: true }) return;
        Operation = action.Op;
        if (NoFields.Contains(action.Op.Key)) Add();
    }

    /// <summary>The form of the chosen operation is shown: after one was chosen, until it is added, cancelled or the selection changes.</summary>
    public bool FormOpen { get => _formOpen; private set { if (Set(ref _formOpen, value) && !value) FormRefusal = null; } }
    /// <summary>Why the form's change can't be added (it isn't complete, or PartitionOps refuses it on the disk as the pending list leaves it).</summary>
    public string? FormRefusal { get => _formRefusal; private set => Set(ref _formRefusal, value); }

    public OpChoice Operation
    {
        get => _op;
        set { FormOpen = true; FormRefusal = null; if (!Set(ref _op, value)) return; Raise(nameof(ShowSize)); Raise(nameof(ShowFileSystem)); Raise(nameof(ShowLabel)); Raise(nameof(ShowLetter)); Raise(nameof(ShowStyle)); Raise(nameof(ShowWhere)); Raise(nameof(SizeCaption)); }
    }
    PartitionOpKind Kind => Enum.Parse<PartitionOpKind>(_op.Key);
    public bool ShowSize => Kind is PartitionOpKind.Create or PartitionOpKind.Resize;
    public string SizeCaption => Kind == PartitionOpKind.Resize ? Txt.PartsNewSizeGb : Txt.PartsSizeGb;
    public bool ShowFileSystem => Kind is PartitionOpKind.Create or PartitionOpKind.Format;
    public bool ShowLabel => Kind is PartitionOpKind.Create or PartitionOpKind.Format or PartitionOpKind.SetLabel;
    public bool ShowLetter => Kind is PartitionOpKind.Create or PartitionOpKind.SetLetter or PartitionOpKind.CreateEsp;
    public bool ShowStyle => Kind is PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle;
    /// <summary>The operation makes a partition in free space: Windows picks the free block, not the click (the form says so).</summary>
    public bool ShowWhere => Kind is PartitionOpKind.Create or PartitionOpKind.CreateEsp;

    public string Size { get => _size; set { if (Set(ref _size, value)) FormRefusal = null; } }
    public string? FileSystem { get => _fileSystem; set { if (Set(ref _fileSystem, value)) FormRefusal = null; } }
    public string Label { get => _label; set { if (Set(ref _label, value)) FormRefusal = null; } }
    public string? Letter { get => _letter; set { if (Set(ref _letter, value)) FormRefusal = null; } }
    public string? Style { get => _style; set { if (Set(ref _style, value)) FormRefusal = null; } }
    /// <summary>Allows changes on the disk Windows runs from; Apply checks every step with the switch as it is then.</summary>
    public bool Advanced { get => _advanced; set { if (Set(ref _advanced, value)) { Raise(nameof(Actions)); ClearInstallPlan(); } } }

    /// <summary>The form as a request; null with <see cref="FormRefusal"/> set when it is incomplete.</summary>
    internal PartitionOp? BuildOp()
    {
        if (SelectedDisk is not { } disk) { FormRefusal = Txt.PartsSelectDisk; return null; }
        var op = new PartitionOp { Kind = Kind, Disk = disk.Disk.Number };
        if (Kind is PartitionOpKind.Delete or PartitionOpKind.Format or PartitionOpKind.Resize or PartitionOpKind.SetLetter or PartitionOpKind.SetLabel)
        {
            if (SelectedPartition is not { } part) { FormRefusal = Txt.PartsSelectPartition; return null; }
            op.Partition = part.Partition.PartitionNumber;
        }
        if (ShowSize && (_size.Trim().Length > 0 || Kind == PartitionOpKind.Resize))
        {
            if (!double.TryParse(_size.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var gb) || gb <= 0 || gb > 1 << 20) { FormRefusal = Txt.PartsBadSize; return null; }
            op.Size = (long)Math.Round(gb * (1L << 30) / (1L << 20)) * (1L << 20); // whole MB
        }
        if (ShowFileSystem) op.FileSystem = _fileSystem;
        if (ShowLabel && (_label.Length > 0 || Kind == PartitionOpKind.SetLabel)) op.Label = _label;
        if (ShowLetter && _letter is { Length: 1 } l) op.Letter = l[0];
        if (ShowStyle) op.Style = _style;
        try { PartitionOps.ValidateShape(op); }
        catch (InvalidOperationException ex) { FormRefusal = ex.Message; return null; }
        return op;
    }

    /// <summary>The form's change goes to the end of the pending list, checked on the disk as the list leaves it. Nothing runs.</summary>
    void Add()
    {
        FormRefusal = null;
        if (BuildOp() is not { } op) return;
        if (_pending.Add(op, _advanced, DiskLayout.SystemDrive) is { } why) { FormRefusal = why; return; }
        FormOpen = false;
        foreach (var c in _confirms.Where(c => c.Disk.Number == op.Disk)) c.Typed = ""; // what was typed confirmed the list before this change
        Rebuild();
    }

    // ---------- The pending list ----------

    public IReadOnlyList<PendingStep> PendingSteps => _pending.Steps;
    /// <summary>The list as it reads: "1. Delete F: (disk 1, partition 4)", in the order Apply runs it.</summary>
    public IReadOnlyList<string> PendingLines => _pending.Steps.Select((s, i) => $"{i + 1}. {s.Title}").ToList();
    public bool HasPending => _pending.Steps.Count > 0;
    /// <summary>The plan of every pending step (the dry run of each) is shown under the list.</summary>
    public bool ShowPlan { get => _showPlan; set => Set(ref _showPlan, value); }
    /// <summary>One typed confirmation per disk the pending list changes.</summary>
    public IReadOnlyList<DiskConfirm> Confirms => _confirms;
    public bool CanApply => !_busy && HasPending && _confirms.All(c => c.Matches);

    void Undo() { if (!_busy && _pending.Undo()) Rebuild(); }
    void Discard() { if (_busy) return; _pending.Clear(); Rebuild(); } // never while Apply runs: the run would go on with the list gone from the page

    /// <summary>Typing a disk's confirmation opens the plans: what is confirmed is in front of the user.</summary>
    void ConfirmTyped()
    {
        if (_confirms.Any(c => c.Typed.Trim().Length > 0)) ShowPlan = true;
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Draws the disks as the pending list leaves them, keeping the selection where it was (or the line that took its place).</summary>
    void Rebuild()
    {
        var was = _selected;
        _rebuilding = true;
        try
        {
            Disks.Clear();
            Rows.Clear();
            foreach (var disk in _pending.Predicted)
            {
                var row = new DiskRow(disk, _pending.Read.FirstOrDefault(d => d.Number == disk.Number));
                Disks.Add(row);
                Rows.Add(row);
                foreach (var m in row.Map) Rows.Add(m);
            }
        }
        finally { _rebuilding = false; }
        if (was is not null) was.IsSelected = false;
        _selected = null;
        Select(was switch
        {
            DiskRow d => Disks.FirstOrDefault(x => x.Disk.Number == d.Disk.Number),
            MapPart m => Disks.FirstOrDefault(x => x.Disk.Number == m.Disk.Number) is { } disk
                ? disk.Map.FirstOrDefault(x => x.IsFree == m.IsFree && x.Offset == m.Offset) ?? disk.Map.FirstOrDefault(x => x.Offset <= m.Offset && m.Offset < x.Offset + x.Size) ?? (PartsItem)disk
                : null,
            _ => null,
        });
        FillPartitions();
        var typed = _confirms.ToDictionary(c => c.Disk.Number, c => c.Typed);
        _confirms = _pending.Steps.Select(s => s.Op.Disk).Distinct().Select(n => _pending.Read.First(d => d.Number == n))
            .Select(d => new DiskConfirm(d, ConfirmTyped) { Typed = typed.GetValueOrDefault(d.Number, "") }).ToList();
        PendingBar!.Count = _pending.Steps.Count;
        if (!HasPending) ShowPlan = false;
        foreach (var name in new[] { nameof(PendingSteps), nameof(PendingLines), nameof(HasPending), nameof(Confirms), nameof(Actions), nameof(CanApply) }) Raise(name);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Runs the pending list in order (<see cref="PendingChanges.ApplyAsync"/>): it stops at the first failure and says what ran and what didn't. Then the disks are read again.</summary>
    internal async Task ApplyAsync()
    {
        if (!CanApply) return;
        var steps = _pending.Steps.ToList();
        var typed = _confirms.ToDictionary(c => c.Disk.Number, c => c.Typed.Trim());
        SetBusy(true, Txt.PartsApplying);
        PendingRun? run = null;
        try
        {
            // The run stops at the first step that fails, so the n-th job sent is the n-th step.
            var n = 0;
            run = await TweakEngine.Instance.RunExclusiveAsync(() => PendingChanges.ApplyAsync(steps, _advanced, DiskLayout.SystemDrive, d => typed.GetValueOrDefault(d.Number, ""),
                _host.ReadAsync, job => { n++; Status = Txt.PartsApplyingStep(n, steps.Count, steps[n - 1].Title); return _host.ApplyAsync(job); }));
        }
        catch (Exception ex) { Log.Error("Partitions: the pending changes failed", ex); Toasts.Show(ex.Message, ToastKind.Error); }
        finally { SetBusy(false, null); }
        _pending.Clear();
        await RefreshAsync(); // what is confirmed is what the disks say now
        if (run is null) return;
        Status = run.Ok ? Txt.PartsRunDone(run.Done.Count)
            : Txt.PartsRunStopped(run.Failed!.Title, run.Error!, Titles(run.Done), Titles(run.NotRun));
        Toasts.Show(Status, run.Ok ? ToastKind.Success : ToastKind.Error);
        static string Titles(IReadOnlyList<PendingStep> s) => s.Count == 0 ? Txt.PartsNone : string.Join("; ", s.Select(x => x.Title));
    }

    // ---------- Reading ----------

    public override async Task RefreshAsync()
    {
        if (_busy) return; // Apply (or an install) runs: it reads the disks itself when it ends
        SetBusy(true, Txt.PartsReading);
        string? status = null;
        try
        {
            StorageOff = _host.StorageApiOff();
            var had = HasPending;
            var first = _pending.Read.Count == 0;
            if (!_pending.Reset(await _host.ReadAsync()) && had) status = Txt.PartsPendingDropped;
            Rebuild();
            if (first || _selected is null) // first read: the first disk Windows doesn't run from
                Select(Disks.FirstOrDefault(d => !d.Disk.IsWindowsDisk(DiskLayout.SystemDrive)) ?? Disks.FirstOrDefault());
        }
        catch (Exception ex) { Log.Error("Partitions: read failed", ex); status = ex.Message; }
        finally { SetBusy(false, status); }
    }

    async Task EnableStorageAsync()
    {
        var ok = await _host.EnableStorageApiAsync();
        StorageRestart = ok;
        Status = ok ? Txt.PartsStorageOn : Txt.PartsStorageNotOn;
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- Install Windows: its own plan and typed confirmation, on the disks as they are ----------

    public bool ToUsb { get => _toUsb; set { if (Set(ref _toUsb, value)) { Raise(nameof(ToPartition)); Raise(nameof(InstallMode)); ClearInstallPlan(); } } }
    public IReadOnlyList<string> InstallModes { get; } = new[] { Txt.InstallToPartition, Txt.InstallToUsb };
    public int InstallMode { get => _toUsb ? 1 : 0; set => ToUsb = value == 1; }
    public bool ToPartition { get => !_toUsb; set => ToUsb = !value; }
    public string ImageFile { get => _image; set { if (Set(ref _image, value)) ClearInstallPlan(); } }
    public string Index { get => _index; set { if (Set(ref _index, value)) ClearInstallPlan(); } }
    public bool Installed { get => _installed; private set => Set(ref _installed, value); }

    public IReadOnlyList<string> Plan => _plan;
    public bool HasPlan => _plan.Count > 0;
    public bool InstallPlanned => _planned is not null;
    public string? Refusal { get => _refusal; private set { if (Set(ref _refusal, value)) Raise(nameof(ShowsInstallPlan)); } }
    public bool ShowsInstallPlan => HasPlan || _refusal is not null;
    public string ConfirmPrompt => SelectedDisk is not { } d ? "" : Txt.PartsTypeToConfirm(d.Disk.ConfirmationText);
    public string Typed { get => _typed; set => Set(ref _typed, value); }
    public string? Status { get => _status; private set => Set(ref _status, value); }
    public bool IsBusy => _busy;

    /// <summary>An install plan is shown, nothing refuses it, nothing is pending, and the typed text names this disk.</summary>
    public bool CanInstall => !_busy && _planned is not null && _refusal is null && !HasPending && SelectedDisk is { } d &&
        string.Equals(_typed.Trim(), d.Disk.ConfirmationText, StringComparison.OrdinalIgnoreCase);

    void ShowInstallPlan()
    {
        ClearInstallPlan();
        if (SelectedDisk is not { } disk) return;
        if (HasPending) { Refusal = Txt.PartsInstallPendingFirst; return; }
        var job = new InstallJob { Mode = _toUsb ? InstallJob.ToUsb : InstallJob.ToPartition, Disk = disk.Disk.Number, Fingerprint = disk.Disk.Fingerprint, RunId = Guid.NewGuid().ToString(),
            ImageFile = _image.Trim().Length > 0 ? _image.Trim() : null };
        if (!_toUsb)
        {
            job.Advanced = _advanced;
            job.Partition = SelectedPartition?.Partition.PartitionNumber;
            job.BootPartition = _boot?.Partition.PartitionNumber;
            job.Index = int.TryParse(_index, out var i) ? i : 0;
            if (SelectedPartition is null) { Refusal = Txt.PartsSelectPartition; return; }
        }
        try { WindowsInstall.Validate(job); }
        catch (InvalidOperationException ex) { Refusal = ex.Message; return; }
        Refusal = WindowsInstall.Refusal(disk.Disk, job, DiskLayout.SystemDrive);
        _plan = WindowsInstall.Plan(disk.Disk, job);
        _planned = job;
        RaisePlan();
    }

    void ClearInstallPlan()
    {
        _plan = new();
        _planned = null;
        Refusal = null;
        Typed = "";
        RaisePlan();
    }

    void RaisePlan() { Raise(nameof(Plan)); Raise(nameof(HasPlan)); Raise(nameof(ConfirmPrompt)); Raise(nameof(InstallPlanned)); Raise(nameof(ShowsInstallPlan)); }

    internal async Task InstallAsync()
    {
        if (!CanInstall || _planned is not { } job) return;
        job.Typed = _typed.Trim();
        job.RunId = Guid.NewGuid().ToString();
        SetBusy(true, Txt.PartsInstalling);
        PartitionResult? r = null;
        try
        {
            r = await TweakEngine.Instance.RunExclusiveAsync(() => _host.InstallAsync(job));
            if (r.Ok) Toasts.Show(job.Mode == InstallJob.ToUsb ? Txt.UsbDone : Txt.InstallDone, ToastKind.Success);
            else Toasts.Show(Txt.PartsFailed(r.Error ?? "?"), ToastKind.Error);
        }
        catch (ElevationCancelledException ex) { Toasts.Show(ex.Message, ToastKind.Info); }
        catch (Exception ex) { Log.Error("Partitions: install failed", ex); Toasts.Show(ex.Message, ToastKind.Error); }
        finally { SetBusy(false, null); }
        ClearInstallPlan();
        await RefreshAsync(); // what is confirmed is what the disks say now
        Installed = r?.Ok == true && job.Mode == InstallJob.ToPartition;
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
        Raise(nameof(CanApply));
        CommandManager.InvalidateRequerySuggested();
    }
}
