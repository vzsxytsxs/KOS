using KosToolbox.Core.Text;

namespace KosToolbox.Core.Partitions;

/// <summary>One change in the pending list: the request, the disk as it was predicted just before it, and where its target lies on that disk.</summary>
public sealed class PendingStep
{
    public required PartitionOp Op { get; init; }
    /// <summary>The disk as it will be when this step runs (after the steps before it). The first step on a disk has the disk as read.</summary>
    public required DiskInfo Before { get; init; }
    public required DiskInfo After { get; init; }
    /// <summary>The target partition's place on <see cref="Before"/>: found again by it on the disk read just before the step runs (its number may differ by then).</summary>
    public long? TargetOffset { get; init; }
    public long? TargetSize { get; init; }
    public required string Title { get; init; }
    /// <summary>The dry run of this step, on <see cref="Before"/>.</summary>
    public required IReadOnlyList<string> Plan { get; init; }
    /// <summary>The first pending step on its disk: the disk must still read exactly as it was read when the step was added.</summary>
    public bool FirstOnDisk { get; init; }
}

/// <summary>What Apply did: the steps run, the one that failed (with why), and the ones that never ran.</summary>
public sealed record PendingRun(IReadOnlyList<PendingStep> Done, PendingStep? Failed, string? Error, IReadOnlyList<PendingStep> NotRun)
{
    public bool Ok => Failed is null;
}

/// <summary>
/// The Partitions page's pending list. Choosing an action adds a step planned on the disk as the steps before it leave it (the
/// prediction draws the page); Apply runs them in order, each one checked again against the disk read just before it, and stops at
/// the first failure. The prediction only draws and greys: what runs is decided on the real disk each time.
/// </summary>
public sealed class PendingChanges
{
    const long MiB = 1L << 20;
    readonly List<PendingStep> _steps = new();
    List<DiskInfo> _read = new(), _predicted = new();

    public IReadOnlyList<PendingStep> Steps => _steps;
    /// <summary>The disks as they will be after every pending step (the disks as read when nothing is pending).</summary>
    public IReadOnlyList<DiskInfo> Predicted => _predicted;
    public IReadOnlyList<DiskInfo> Read => _read;

    /// <summary>A new read of the disks. The list is kept only when every disk it changes reads as it did when its first step was added; otherwise it is dropped (true = kept).</summary>
    public bool Reset(List<DiskInfo> read)
    {
        _read = read;
        var kept = _steps.Where(s => s.FirstOnDisk).All(s => read.FirstOrDefault(d => d.Number == s.Op.Disk)?.Fingerprint == s.Before.Fingerprint);
        if (!kept) _steps.Clear();
        Rebuild();
        return kept;
    }

    public void Clear() { _steps.Clear(); Rebuild(); }

    /// <summary>Removes the last step; false when the list was empty.</summary>
    public bool Undo()
    {
        if (_steps.Count == 0) return false;
        _steps.RemoveAt(_steps.Count - 1);
        Rebuild();
        return true;
    }

    /// <summary>Adds a change, checked (shape and <see cref="PartitionOps.Refusal"/>) on the disk as the pending steps leave it. Returns why it can't be added, or null.</summary>
    public string? Add(PartitionOp op, bool advanced, char? systemDrive)
    {
        try { PartitionOps.ValidateShape(op); }
        catch (InvalidOperationException ex) { return ex.Message; }
        if (_predicted.FirstOrDefault(d => d.Number == op.Disk) is not { } disk) return Txt.PartsNoSuchDisk(op.Disk);
        if ((Blocked(op.Disk) ?? PartitionOps.Refusal(disk, op, advanced, systemDrive)) is { } why) return why;
        var part = op.Partition is { } n ? disk.Partitions.First(p => p.PartitionNumber == n) : null;
        _steps.Add(new PendingStep
        {
            Op = Copy(op), Before = disk, After = Predict(disk, op), TargetOffset = part?.Offset, TargetSize = part?.Size, Title = TitleOf(op, part),
            Plan = PartitionOps.Plan(disk, op), FirstOnDisk = _steps.All(s => s.Op.Disk != op.Disk),
        });
        Rebuild();
        return null;
    }

    /// <summary>
    /// Why nothing more can be added on the disk: a pending step initializes it or converts its style, and Windows may add a partition of its
    /// own then (Initialize-Disk GPT made a 16 MB reserved partition in the VM), so a later step can't be planned on top of it: one per disk.
    /// </summary>
    public string? Blocked(int disk) =>
        _steps.Any(s => s.Op.Disk == disk && s.Op.Kind is PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle) ? Txt.PartsPendingAfterStyle(disk) : null;

    /// <summary>The step's line in the list: "Delete F: (disk 1, partition 4)", "Create a partition: 20.0 GB, NTFS (disk 1)", "Clear the disk (disk 2)".</summary>
    internal static string TitleOf(PartitionOp op, PartitionInfo? part)
    {
        var action = Txt.PartsOpsShort.First(o => o.Key == op.Kind.ToString()).Label;
        var detail = op.Kind switch
        {
            PartitionOpKind.Format => $" → {op.FileSystem}",
            PartitionOpKind.Resize => $" → {DiskInfo.SizeText(op.Size!.Value)}",
            PartitionOpKind.SetLetter => $" → {(op.Letter is { } l ? l + ":" : Txt.PartsNoLetter)}",
            PartitionOpKind.SetLabel => $" → \"{op.Label}\"",
            PartitionOpKind.Create => ": " + string.Join(", ", new[] { op.Size is { } s ? DiskInfo.SizeText(s) : Txt.PartsAllFree, op.FileSystem ?? "RAW" }),
            PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle => $" → {op.Style}",
            _ => "",
        };
        if (part is null) return Txt.PartsPendingOnDisk(action + detail, op.Disk);
        var name = part.DriveLetter is { } letter ? letter + ":" : string.IsNullOrEmpty(part.Label) ? part.Type : part.Label;
        return Txt.PartsPendingOnPartition($"{action} {name}{detail}", op.Disk, part.PartitionNumber);
    }

    void Rebuild()
    {
        _predicted = _read.ToList();
        foreach (var s in _steps) _predicted[_predicted.FindIndex(d => d.Number == s.Op.Disk)] = s.After;
    }

    /// <summary>
    /// Runs the steps in order. Before each one the disks are read again: the disk must be the same disk, read exactly as when the list
    /// was made (its first step) or laid out as the steps before predicted (the others), the target is found by its place, and the
    /// change is checked again on that read. The elevated side then reads and checks it once more. The run stops at the first failure.
    /// </summary>
    public static async Task<PendingRun> ApplyAsync(IReadOnlyList<PendingStep> steps, bool advanced, char? systemDrive, Func<DiskInfo, string> typed,
        Func<Task<List<DiskInfo>>> read, Func<PartitionJob, Task<PartitionResult>> apply)
    {
        // No ConfigureAwait(false): read and apply run on the caller's context (the page shows each step as it starts).
        var done = new List<PendingStep>();
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            string? error;
            try
            {
                var disks = await read();
                var (op, why) = Resolve(step, disks.FirstOrDefault(d => d.Number == step.Op.Disk), advanced, systemDrive);
                error = why;
                if (op is not null)
                {
                    var disk = disks.First(d => d.Number == op.Disk);
                    var r = await apply(new PartitionJob { Op = op, Fingerprint = disk.Fingerprint, Typed = typed(disk), Advanced = advanced, RunId = Guid.NewGuid().ToString() });
                    error = r.Ok ? null : r.Error ?? "?";
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { error = ex.Message; }
            if (error is not null) return new PendingRun(done, step, error, steps.Skip(i + 1).ToList());
            done.Add(step);
        }
        return new PendingRun(done, null, null, []);
    }

    /// <summary>The step's request for the disk as read now, or why it can't run on it.</summary>
    internal static (PartitionOp? Op, string? Why) Resolve(PendingStep step, DiskInfo? disk, bool advanced, char? systemDrive)
    {
        var was = step.Before;
        if (disk is null || disk.UniqueId != was.UniqueId || disk.SerialNumber != was.SerialNumber || disk.Size != was.Size || disk.BusType != was.BusType)
            return (null, Txt.PartsPendingNotThatDisk(step.Op.Disk));
        if (step.FirstOnDisk ? disk.Fingerprint != was.Fingerprint : !LaidOutAs(disk, was))
            return (null, Txt.PartsPendingDiskChanged(step.Op.Disk));
        var op = Copy(step.Op);
        if (step.TargetOffset is { } offset)
        {
            if (disk.Partitions.FirstOrDefault(p => p.Offset == offset && p.Size == step.TargetSize) is not { } part) return (null, Txt.PartsPendingTargetGone);
            op.Partition = part.PartitionNumber;
        }
        return PartitionOps.Refusal(disk, op, advanced, systemDrive) is { } why ? (null, why) : (op, null);
    }

    /// <summary>
    /// The disk read now has the layout the steps before predicted: every partition that was there or that a step kept, resized or
    /// formatted is at its place with its size, type, file system and letter, and as many others as the pending creations predicted
    /// (Windows chooses where those go and what letter they get).
    /// </summary>
    internal static bool LaidOutAs(DiskInfo disk, DiskInfo predicted)
    {
        var known = predicted.Partitions.Where(p => !p.Planned).ToList();
        return disk.PartitionStyle == predicted.PartitionStyle && disk.Partitions.Count == predicted.Partitions.Count &&
               known.All(k => disk.Partitions.Any(p => p.Offset == k.Offset && p.Size == k.Size && p.Type == k.Type && p.DriveLetter == k.DriveLetter &&
                                                       string.Equals(p.GptType, k.GptType, StringComparison.OrdinalIgnoreCase) && p.MbrType == k.MbrType &&
                                                       string.Equals(p.FileSystem, k.FileSystem, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The disk as it will be after <paramref name="op"/> (already checked on it). A new partition is drawn at the start of the largest
    /// free stretch and marked <see cref="PartitionInfo.Planned"/>: Windows chooses where it really goes.</summary>
    internal static DiskInfo Predict(DiskInfo disk, PartitionOp op)
    {
        var d = Copy(disk);
        var part = op.Partition is { } n ? d.Partitions.First(p => p.PartitionNumber == n) : null;
        var layout = true;
        switch (op.Kind)
        {
            case PartitionOpKind.Delete:
                d.Partitions.Remove(part!);
                break;
            case PartitionOpKind.Format:
                (part!.FileSystem, part.Label, part.SizeRemaining) = (op.FileSystem, op.Label ?? "", part.Size);
                // On an MBR disk Windows sets the type id from the file system when it formats (test VM, from 0x07 and 0x0C): FAT32 0x0C,
                // NTFS and exFAT 0x07. Only FAT/NTFS ids are rewritten; any other id is kept, and if Windows changes it the next step stops.
                if (d.PartitionStyle == "MBR" && part.MbrType is 0x06 or 0x07 or 0x0B or 0x0C or 0x0E)
                    (part.MbrType, part.Type) = op.FileSystem == "FAT32" ? (0x0C, "FAT32 XINT13") : (0x07, "IFS");
                layout = false;
                break;
            case PartitionOpKind.Resize:
                part!.SizeRemaining = part.SizeRemaining is { } left ? Math.Max(0, left + op.Size!.Value - part.Size) : null;
                part.Size = op.Size!.Value;
                break;
            case PartitionOpKind.SetLetter:
                part!.DriveLetter = op.Letter;
                layout = false;
                break;
            case PartitionOpKind.SetLabel:
                part!.Label = op.Label;
                layout = false;
                break;
            case PartitionOpKind.Create or PartitionOpKind.CreateEsp:
                var (start, length) = Gaps(d).DefaultIfEmpty((Start: MiB, Length: d.LargestFreeExtent)).MaxBy(g => g.Length);
                var esp = op.Kind == PartitionOpKind.CreateEsp;
                var size = esp ? PartitionOps.EspSize : op.Size ?? length;
                var fs = esp ? "FAT32" : op.FileSystem;
                d.Partitions.Add(new PartitionInfo
                {
                    DiskNumber = d.Number, PartitionNumber = d.Partitions.Select(p => p.PartitionNumber).DefaultIfEmpty(0).Max() + 1, Offset = start, Size = size,
                    Type = esp ? "System" : "Basic", GptType = d.PartitionStyle == "GPT" ? esp ? PartitionInfo.EspGuid : PartitionInfo.BasicDataGuid : null,
                    DriveLetter = op.Letter, FileSystem = fs, Label = esp ? "System" : op.Label ?? "", SizeRemaining = fs is null ? null : size, BitLocker = BitLockerState.Off, Planned = true,
                });
                d.Partitions.Sort((a, b) => a.Offset.CompareTo(b.Offset));
                break;
            case PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle:
                d.PartitionStyle = op.Style!;
                break;
            case PartitionOpKind.Clear:
                d.PartitionStyle = "RAW";
                d.Partitions.Clear();
                break;
        }
        if (layout) d.LargestFreeExtent = d.PartitionStyle == "RAW" ? 0 : Gaps(d).Select(g => g.Length).DefaultIfEmpty(0).Max();
        return d;
    }

    /// <summary>The free stretches between the first megabyte (the partition table) and the last one (GPT's backup copy), in whole megabytes.</summary>
    internal static IEnumerable<(long Start, long Length)> Gaps(DiskInfo disk)
    {
        var end = MiB;
        var limit = disk.Size / MiB * MiB - MiB;
        foreach (var p in disk.Partitions.OrderBy(p => p.Offset))
        {
            if (p.Offset - end >= MiB) yield return (end, (p.Offset - end) / MiB * MiB);
            end = Math.Max(end, (p.Offset + p.Size + MiB - 1) / MiB * MiB);
        }
        if (limit - end >= MiB) yield return (end, (limit - end) / MiB * MiB);
    }

    static PartitionOp Copy(PartitionOp op) => new()
    {
        Kind = op.Kind, Disk = op.Disk, Partition = op.Partition, Size = op.Size, FileSystem = op.FileSystem, Label = op.Label, Letter = op.Letter, Style = op.Style,
    };

    static DiskInfo Copy(DiskInfo d) => new()
    {
        Number = d.Number, FriendlyName = d.FriendlyName, SerialNumber = d.SerialNumber, UniqueId = d.UniqueId, Size = d.Size, LargestFreeExtent = d.LargestFreeExtent,
        PartitionStyle = d.PartitionStyle, BusType = d.BusType, IsSystem = d.IsSystem, IsBoot = d.IsBoot, IsOffline = d.IsOffline, IsReadOnly = d.IsReadOnly, Location = d.Location,
        InPool = d.InPool, PoolUnread = d.PoolUnread, NoVolumeSnapshotFilter = d.NoVolumeSnapshotFilter,
        Partitions = d.Partitions.Select(p => new PartitionInfo
        {
            DiskNumber = p.DiskNumber, PartitionNumber = p.PartitionNumber, Offset = p.Offset, Size = p.Size, Type = p.Type, GptType = p.GptType, MbrType = p.MbrType,
            IsSystem = p.IsSystem, IsBoot = p.IsBoot, IsActive = p.IsActive, DriveLetter = p.DriveLetter, AccessPaths = p.AccessPaths.ToList(), FileSystem = p.FileSystem,
            Label = p.Label, SizeRemaining = p.SizeRemaining, BitLocker = p.BitLocker, Planned = p.Planned,
        }).ToList(),
    };
}
