using KosToolbox.Core.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Partitions;

public enum PartitionOpKind { Create, CreateEsp, Delete, Format, Resize, SetLetter, SetLabel, Initialize, ConvertStyle, Clear }

/// <summary>One partitioning change. Only numbers, a drive letter, a file system from a fixed list and a checked label: the elevated side builds the command from these.</summary>
public sealed class PartitionOp
{
    public PartitionOpKind Kind { get; set; }
    public int Disk { get; set; }
    /// <summary>The partition (Delete, Format, Resize, SetLetter, SetLabel).</summary>
    public int? Partition { get; set; }
    /// <summary>New size in bytes (Create: null = the largest free space; Resize: the new size).</summary>
    public long? Size { get; set; }
    /// <summary>NTFS, FAT32 or exFAT; null for Create leaves it unformatted.</summary>
    public string? FileSystem { get; set; }
    public string? Label { get; set; }
    /// <summary>Create/SetLetter: the letter; null on SetLetter removes it, on Create picks a free one.</summary>
    public char? Letter { get; set; }
    /// <summary>Initialize/ConvertStyle: GPT or MBR.</summary>
    public string? Style { get; set; }
}

/// <summary>Request to the elevated process: the change, the layout it was planned on, and what the user typed.</summary>
public sealed class PartitionJob
{
    public PartitionOp Op { get; set; } = new();
    public string Fingerprint { get; set; } = "";
    public string Typed { get; set; } = "";
    /// <summary>The user turned on advanced mode: the disk Windows runs from can be changed (never the partitions it runs from).</summary>
    public bool Advanced { get; set; }
    public string RunId { get; set; } = "";
}

public sealed class PartitionResult
{
    public string RunId { get; set; } = "";
    public bool Ok { get; set; }
    public string Output { get; set; } = "";
    public string? Error { get; set; }
}

/// <summary>
/// Partitioner v1 through the Windows storage cmdlets (never sectors by hand): plan (dry run), refusals, the typed confirmation, the
/// command, and the elevated execution that re-reads the disk and checks all of it again.
/// </summary>
public static class PartitionOps
{
    public static readonly string[] FileSystems = { "NTFS", "FAT32", "exFAT" };
    public const long EspSize = 260L << 20;
    static readonly Regex LabelRx = new(@"^[\p{L}\p{N} _\-.]{0,32}$", RegexOptions.CultureInvariant);

    static string Folder => Path.Combine(AppPaths.TheKosRoot, "Toolbox", "Partitions");
    static string ResultFile => Path.Combine(Folder, "result.json");

    /// <summary>The checks that need no disk: shape of the request. Throws on anything else.</summary>
    public static void ValidateShape(PartitionOp op)
    {
        if (!Enum.IsDefined(op.Kind)) throw new InvalidOperationException("Unknown partition operation.");
        if (op.Disk is < 0 or > 255) throw new InvalidOperationException("Invalid disk number.");
        var needsPartition = op.Kind is PartitionOpKind.Delete or PartitionOpKind.Format or PartitionOpKind.Resize or PartitionOpKind.SetLetter or PartitionOpKind.SetLabel;
        if (needsPartition != op.Partition.HasValue || op.Partition is < 1 or > 128) throw new InvalidOperationException("Invalid partition number.");
        if (op.Size is { } s && (s < 1L << 20 || s > 1L << 50)) throw new InvalidOperationException("Invalid size.");
        if (op.Kind == PartitionOpKind.Resize && op.Size is null) throw new InvalidOperationException("Resize needs a size.");
        if (op.Kind is not (PartitionOpKind.Create or PartitionOpKind.Resize) && op.Size is not null) throw new InvalidOperationException("This operation takes no size.");
        if (op.FileSystem is not null && !FileSystems.Contains(op.FileSystem)) throw new InvalidOperationException($"Unsupported file system: {op.FileSystem}");
        if (op.Kind == PartitionOpKind.Format && op.FileSystem is null) throw new InvalidOperationException("Format needs a file system.");
        if (op.Kind is not (PartitionOpKind.Create or PartitionOpKind.Format) && op.FileSystem is not null) throw new InvalidOperationException("This operation takes no file system.");
        if (op.Label is not null && (!LabelRx.IsMatch(op.Label) || (op.FileSystem == "FAT32" && op.Label.Length > 11))) throw new InvalidOperationException("Invalid label.");
        if (op.Kind is not (PartitionOpKind.Create or PartitionOpKind.Format or PartitionOpKind.SetLabel) && op.Label is not null) throw new InvalidOperationException("This operation takes no label.");
        if (op.Kind == PartitionOpKind.SetLabel && op.Label is null) throw new InvalidOperationException("SetLabel needs a label.");
        if (op.Letter is { } l && (l is < 'D' or > 'Z')) throw new InvalidOperationException("Invalid drive letter (D to Z).");
        if (op.Kind is not (PartitionOpKind.Create or PartitionOpKind.SetLetter or PartitionOpKind.CreateEsp) && op.Letter is not null) throw new InvalidOperationException("This operation takes no letter.");
        var needsStyle = op.Kind is PartitionOpKind.Initialize or PartitionOpKind.ConvertStyle;
        if (needsStyle != (op.Style is not null) || (op.Style is not null and not ("GPT" or "MBR"))) throw new InvalidOperationException("Invalid partition style.");
    }

    /// <summary>Why this change can't be made on this disk (null when it can). Same rules on both sides; the elevated side runs it on a fresh read.</summary>
    public static string? Refusal(DiskInfo disk, PartitionOp op, bool advanced, char? systemDrive)
    {
        if (DiskRefusal(disk, advanced, systemDrive) is { } why) return why;

        PartitionInfo? part = null;
        if (op.Partition is { } n && (part = disk.Partitions.FirstOrDefault(p => p.PartitionNumber == n)) is null) return Txt.PartsNoSuchPartition(disk.Number, n);
        if (KindRefusal(disk, op.Kind, part, systemDrive) is { } refused) return refused;
        // What depends on the values typed in the form (a size, a file system, a style); the rest is in KindRefusal.
        switch (op.Kind)
        {
            case PartitionOpKind.ConvertStyle when disk.PartitionStyle == op.Style:
                return Txt.PartsRefuseAlreadyStyle(op.Style);
            case PartitionOpKind.Create when op.Size > disk.LargestFreeExtent:
                return Txt.PartsRefuseNoSpace(DiskInfo.SizeText(disk.LargestFreeExtent));
            case PartitionOpKind.Format when op.FileSystem == "FAT32" && part!.Size > 32L << 30:
                return Txt.PartsRefuseFat32Format;
            case PartitionOpKind.Create when op.FileSystem == "FAT32" && (op.Size ?? disk.LargestFreeExtent) > 32L << 30:
                return Txt.PartsRefuseFat32Create;
            case PartitionOpKind.Resize when op.Size == part!.Size:
                return Txt.PartsRefuseSameSize;
            case PartitionOpKind.Resize when op.Size > part!.Size && disk.Partitions.Any(p => p.Offset > part.Offset && p.Offset < part.Offset + op.Size):
                return Txt.PartsRefuseExtendBlocked;
        }
        return null;
    }

    /// <summary>
    /// Why this kind of change is refused on this disk and partition whatever is typed in its form (null when the form decides): the
    /// page greys the action out with this text. <see cref="Refusal"/> asks the same, so the tooltip and the rule are one.
    /// </summary>
    public static string? ActionRefusal(DiskInfo disk, PartitionOpKind kind, PartitionInfo? part, bool advanced, char? systemDrive) =>
        DiskRefusal(disk, advanced, systemDrive) ?? KindRefusal(disk, kind, part, systemDrive);

    static string? KindRefusal(DiskInfo disk, PartitionOpKind kind, PartitionInfo? part, char? systemDrive)
    {
        if (part is null && kind is PartitionOpKind.Delete or PartitionOpKind.Format or PartitionOpKind.Resize or PartitionOpKind.SetLetter or PartitionOpKind.SetLabel)
            return Txt.PartsSelectPartition;
        // Made by a pending change: Windows gives it its place and number only when that change runs.
        if (part is { Planned: true }) return Txt.PartsRefusePlanned;
        switch (kind)
        {
            case PartitionOpKind.Delete or PartitionOpKind.Format when part!.RunsWindows(systemDrive):
                return Txt.PartsRefuseWindowsPartition;
            case PartitionOpKind.SetLetter when part!.RunsWindows(systemDrive):
                return Txt.PartsRefuseWindowsLetter;
            case PartitionOpKind.Initialize when disk.PartitionStyle != "RAW":
                return Txt.PartsRefuseInitialized;
            case PartitionOpKind.Create or PartitionOpKind.CreateEsp or PartitionOpKind.ConvertStyle or PartitionOpKind.Clear when disk.PartitionStyle == "RAW":
                return Txt.PartsRefuseNotInitialized;
            case PartitionOpKind.ConvertStyle when disk.Partitions.Count > 0:
                return Txt.PartsRefuseConvertNotEmpty;
            case PartitionOpKind.Clear when disk.Partitions.Any(p => p.RunsWindows(systemDrive)):
                return Txt.PartsRefuseClearWindows;
            case PartitionOpKind.CreateEsp when disk.PartitionStyle != "GPT":
                return Txt.PartsRefuseEspNeedsGpt;
            // A new partition needs at least a megabyte (the smallest size a form can ask for); the ESP its own size.
            case PartitionOpKind.Create or PartitionOpKind.CreateEsp when (kind == PartitionOpKind.CreateEsp ? EspSize : 1L << 20) > disk.LargestFreeExtent:
                return Txt.PartsRefuseNoSpace(DiskInfo.SizeText(disk.LargestFreeExtent));
            case PartitionOpKind.Resize when disk.NoVolumeSnapshotFilter:
                // L3: on a KOS image the storage provider and diskpart both fail every resize, even with volsnap put back (VDS 0x8031004A)
                return Txt.PartsRefuseResizeKosImage;
            case PartitionOpKind.Resize when part!.FileSystem is { } fs && !fs.Equals("NTFS", StringComparison.OrdinalIgnoreCase):
                return Txt.PartsRefuseResizeNotNtfs(fs);
            case PartitionOpKind.SetLabel when part!.FileSystem is null:
                return Txt.PartsRefuseNoFileSystem;
        }
        return null;
    }

    /// <summary>Why nothing on this disk can be changed (null when it can): RAID, Storage Spaces, dynamic, BitLocker, offline, read only, or the Windows disk without advanced mode.</summary>
    public static string? DiskRefusal(DiskInfo disk, bool advanced, char? systemDrive)
    {
        if (disk.BusType.Equals("RAID", StringComparison.OrdinalIgnoreCase)) return Txt.PartsRefuseRaid;
        if (disk.BusType.Equals("Spaces", StringComparison.OrdinalIgnoreCase) || disk.InPool) return Txt.PartsRefuseSpaces;
        if (disk.Partitions.Any(p => p.IsDynamic)) return Txt.PartsRefuseDynamic;
        if (disk.Partitions.Any(p => p.BitLocker == BitLockerState.Encrypted)) return Txt.PartsRefuseBitLocker;
        if (disk.IsOffline) return Txt.PartsRefuseOffline;
        if (disk.IsReadOnly) return Txt.PartsRefuseReadOnly;
        if (disk.IsWindowsDisk(systemDrive) && !advanced) return Txt.PartsRefuseWindowsDisk;
        return null;
    }

    /// <summary>The dry run: what will happen, in words, before anything is applied.</summary>
    public static List<string> Plan(DiskInfo disk, PartitionOp op)
    {
        var part = op.Partition is { } n ? disk.Partitions.FirstOrDefault(p => p.PartitionNumber == n) : null;
        string P() => part is null ? Txt.PartsPlanPartition(op.Partition?.ToString() ?? "", "") : Txt.PartsPlanPartition(part.PartitionNumber.ToString(CultureInfo.InvariantCulture), $" ({DiskInfo.SizeText(part.Size)}{(part.DriveLetter is { } l ? $", {l}:" : "")}{(part.FileSystem is { } f ? $", {f}" : "")}{(string.IsNullOrEmpty(part.Label) ? "" : $", \"{part.Label}\"")})");
        var d = Txt.PartsPlanDisk(disk.Number, $"{disk.FriendlyName}, {DiskInfo.SizeText(disk.Size)}, {disk.PartitionStyle}");
        var lines = new List<string>();
        switch (op.Kind)
        {
            case PartitionOpKind.Create:
                lines.Add(op.Size is { } s ? Txt.PartsPlanCreate(DiskInfo.SizeText(s), d) : Txt.PartsPlanCreateAll(DiskInfo.SizeText(disk.LargestFreeExtent), d));
                lines.Add(op.FileSystem is null ? Txt.PartsPlanUnformatted : Txt.PartsPlanFormatIt(op.FileSystem, string.IsNullOrEmpty(op.Label) ? null : op.Label));
                lines.Add(op.Letter is { } nl ? Txt.PartsPlanLetter(nl.ToString()) : Txt.PartsPlanFreeLetter);
                break;
            case PartitionOpKind.CreateEsp:
                lines.Add(Txt.PartsPlanCreateEsp(DiskInfo.SizeText(EspSize), d, op.Letter?.ToString()));
                break;
            case PartitionOpKind.Delete:
                lines.Add(Txt.PartsPlanDelete(P(), d));
                break;
            case PartitionOpKind.Format:
                lines.Add(Txt.PartsPlanFormat(P(), d, op.FileSystem ?? "", string.IsNullOrEmpty(op.Label) ? null : op.Label));
                break;
            case PartitionOpKind.Resize:
                lines.Add(Txt.PartsPlanResize(op.Size < part?.Size, P(), d, DiskInfo.SizeText(op.Size!.Value)));
                lines.Add(Txt.PartsPlanResizeCheck);
                break;
            case PartitionOpKind.SetLetter:
                lines.Add(op.Letter is { } sl ? Txt.PartsPlanSetLetter(P(), d, sl.ToString()) : Txt.PartsPlanRemoveLetter(P(), d));
                break;
            case PartitionOpKind.SetLabel:
                lines.Add(Txt.PartsPlanRename(P(), d, op.Label ?? ""));
                break;
            case PartitionOpKind.Initialize:
                lines.Add(Txt.PartsPlanInitialize(d, op.Style ?? ""));
                break;
            case PartitionOpKind.ConvertStyle:
                lines.Add(Txt.PartsPlanConvert(d, op.Style ?? ""));
                break;
            case PartitionOpKind.Clear:
                lines.Add(Txt.PartsPlanClear(d, disk.Partitions.Count));
                break;
        }
        return lines;
    }

    static string Q(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>The PowerShell the elevated side runs (every argument checked by <see cref="ValidateShape"/>; strings quoted).</summary>
    internal static string Script(PartitionOp op)
    {
        var dn = op.Disk.ToString(CultureInfo.InvariantCulture);
        var pn = op.Partition?.ToString(CultureInfo.InvariantCulture);
        var letter = op.Letter is { } l ? $"-DriveLetter {l}" : "-AssignDriveLetter";
        string Fmt(string target) => op.FileSystem is null ? "" : $"\n{target} | Format-Volume -FileSystem {op.FileSystem} -NewFileSystemLabel {Q(op.Label ?? "")} -Confirm:$false -Force | Out-Null";
        var body = op.Kind switch
        {
            PartitionOpKind.Create => $"$p = New-Partition -DiskNumber {dn} {(op.Size is { } s ? $"-Size {s}" : "-UseMaximumSize")} {letter}{Fmt("$p")}\n\"partition $($p.PartitionNumber)\"",
            PartitionOpKind.CreateEsp => $"$p = New-Partition -DiskNumber {dn} -Size {EspSize} -GptType '{PartitionInfo.EspGuid}' {(op.Letter is { } el ? $"-DriveLetter {el}" : "")}\n" +
                                         $"$p | Format-Volume -FileSystem FAT32 -NewFileSystemLabel 'System' -Confirm:$false -Force | Out-Null\n\"partition $($p.PartitionNumber)\"",
            PartitionOpKind.Delete => $"Remove-Partition -DiskNumber {dn} -PartitionNumber {pn} -Confirm:$false",
            PartitionOpKind.Format => $"Get-Partition -DiskNumber {dn} -PartitionNumber {pn} | Format-Volume -FileSystem {op.FileSystem} -NewFileSystemLabel {Q(op.Label ?? "")} -Confirm:$false -Force | Out-Null",
            // Right after a format the storage provider can answer "Failed" once: refresh its cache and ask again.
            PartitionOpKind.Resize => $"$s = $null\nfor ($i = 0; -not $s; $i++) {{ try {{ Update-HostStorageCache; $s = Get-PartitionSupportedSize -DiskNumber {dn} -PartitionNumber {pn} }} catch {{ if ($i -ge 4) {{ throw }}; Start-Sleep -Seconds 3 }} }}\n" +
                                      $"if ({op.Size} -lt $s.SizeMin -or {op.Size} -gt $s.SizeMax) {{ throw \"Windows allows sizes from $($s.SizeMin) to $($s.SizeMax) bytes.\" }}\n" +
                                      $"Resize-Partition -DiskNumber {dn} -PartitionNumber {pn} -Size {op.Size} -Confirm:$false",
            PartitionOpKind.SetLetter when op.Letter is { } nl => $"Set-Partition -DiskNumber {dn} -PartitionNumber {pn} -NewDriveLetter {nl}",
            PartitionOpKind.SetLetter => $"$p = Get-Partition -DiskNumber {dn} -PartitionNumber {pn}\nif ($p.DriveLetter -and [int][char]$p.DriveLetter -ne 0) {{ $p | Remove-PartitionAccessPath -AccessPath \"$($p.DriveLetter):\\\" }}",
            PartitionOpKind.SetLabel => $"Get-Partition -DiskNumber {dn} -PartitionNumber {pn} | Get-Volume | Set-Volume -NewFileSystemLabel {Q(op.Label!)}",
            PartitionOpKind.Initialize => $"Initialize-Disk -Number {dn} -PartitionStyle {op.Style}",
            PartitionOpKind.ConvertStyle => $"Set-Disk -Number {dn} -PartitionStyle {op.Style}",
            PartitionOpKind.Clear => $"Clear-Disk -Number {dn} -RemoveData -RemoveOEM -Confirm:$false",
            _ => throw new InvalidOperationException("Unknown partition operation."),
        };
        return "$ErrorActionPreference = 'Stop'\n" + body;
    }

    /// <summary>Elevated side, before anything runs: the request's shape. The disk checks run in <see cref="ExecuteAsync"/> on a fresh read.</summary>
    internal static void Validate(PartitionJob job)
    {
        ValidateShape(job.Op);
        if (!Guid.TryParse(job.RunId, out _)) throw new InvalidOperationException("Invalid partition run id.");
        if (job.Fingerprint.Length != 32) throw new InvalidOperationException("Missing disk fingerprint.");
    }

    /// <summary>Checks a request against a disk read just now: same layout, allowed, and the typed confirmation of that disk.</summary>
    internal static void CheckAgainst(DiskInfo? disk, PartitionJob job, char? systemDrive)
    {
        if (disk is null) throw new InvalidOperationException($"Disk {job.Op.Disk} isn't there any more.");
        if (disk.Fingerprint != job.Fingerprint) throw new InvalidOperationException("The disk changed since the plan was shown: read it again and check the plan.");
        if (Refusal(disk, job.Op, job.Advanced, systemDrive) is { } why) throw new InvalidOperationException(why);
        if (StateUnread(disk) is { } unread) throw new InvalidOperationException(unread);
        if (!string.Equals(job.Typed.Trim(), disk.ConfirmationText, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Txt.PartsConfirmationMismatch(disk.ConfirmationText));
    }

    /// <summary>
    /// The elevated side fails closed: a disk whose Storage Spaces pools or BitLocker state couldn't be read (the class is there but didn't
    /// answer) is refused, since a pooled disk or an encrypted volume can't be told from a plain one then. Unelevated the state is always Unknown and only shown.
    /// </summary>
    internal static string? StateUnread(DiskInfo disk) =>
        disk.PoolUnread ? Txt.PartsPoolUnread
        : disk.Partitions.Any(p => p.BitLocker == BitLockerState.Unknown) ? Txt.PartsBitLockerUnread : null;

    /// <summary>Elevated: reads the disks again, checks the request against them, runs the change and writes the result.</summary>
    public static async Task<PartitionResult> ExecuteAsync(PartitionJob job, Func<Task<List<DiskInfo>>>? read = null)
    {
        var result = new PartitionResult { RunId = job.RunId };
        try
        {
            var disks = await (read ?? DiskLayout.ReadAsync)().ConfigureAwait(false);
            CheckAgainst(disks.FirstOrDefault(d => d.Number == job.Op.Disk), job, DiskLayout.SystemDrive);
            Log.Info($"[elevated] partitions: {string.Join(" ", Plan(disks.First(d => d.Number == job.Op.Disk), job.Op))}");
            var r = await DiskLayout.RunScriptAsync(Script(job.Op), TimeSpan.FromMinutes(30)).ConfigureAwait(false);
            result.Output = r.Output.Trim();
            result.Ok = !r.TimedOut && r.ExitCode == 0;
            if (!result.Ok) result.Error = r.TimedOut ? Txt.PartsTimedOut : ErrorText(r.Output);
            Log.Info($"[elevated] partitions: exit {r.ExitCode}: {result.Output}");
        }
        catch (Exception ex)
        {
            Log.Error("[elevated] partitions: refused or failed", ex);
            result.Error = ex.Message;
        }
        Save(result);
        return result;
    }

    /// <summary>The error the script printed (see <see cref="DiskLayout.RunScriptAsync"/>), else PowerShell's message without its "At line:" report.</summary>
    internal static string ErrorText(string output)
    {
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        if (lines.LastOrDefault(l => l.StartsWith("ERROR: ", StringComparison.Ordinal)) is { } error) return error["ERROR: ".Length..].Trim();
        var cut = lines.FindIndex(l => l.TrimStart().StartsWith("At line:", StringComparison.Ordinal));
        return string.Join(" ", (cut > 0 ? lines.Take(cut) : lines).Select(l => l.Trim())).Trim();
    }

    static void Save(PartitionResult result)
    {
        try
        {
            GpuTuner.PrepareDirectory(Path.GetDirectoryName(Folder)!);
            GpuTuner.PrepareDirectory(Folder);
            JsonFile.Save(ResultFile, result);
        }
        catch (Exception ex) { Log.Error("[elevated] partitions: couldn't save the result", ex); }
    }

    /// <summary>The result of run <paramref name="runId"/>; null when the elevated process never wrote it.</summary>
    public static PartitionResult? LoadResult(string runId) => JsonFile.Load<PartitionResult>(ResultFile) is { } r && r.RunId == runId ? r : null;
}
