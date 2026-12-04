using System.Globalization;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Partitions;

/// <summary>Install Windows from an image onto a prepared partition (DISM apply, then bcdboot), or prepare a USB stick.</summary>
public sealed class InstallJob
{
    public const string ToPartition = "partition", ToUsb = "usb";
    public string Mode { get; set; } = ToPartition;
    /// <summary>partition: install.wim/.esd to apply. usb: an ISO to copy onto the stick (optional).</summary>
    public string? ImageFile { get; set; }
    /// <summary>partition: the image's index (edition).</summary>
    public int Index { get; set; } = 1;
    public int Disk { get; set; }
    /// <summary>partition: the NTFS partition Windows goes to.</summary>
    public int? Partition { get; set; }
    /// <summary>partition: the boot partition (UEFI: the EFI system partition of a GPT disk; BIOS: the active partition of an MBR disk).</summary>
    public int? BootPartition { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Typed { get; set; } = "";
    public bool Advanced { get; set; }
    public string RunId { get; set; } = "";
}

public static class WindowsInstall
{
    /// <summary>FAT32 as Windows formats it: at most 32 GB, and no file over 4 GB (a larger install.wim is split).</summary>
    public const long UsbPartitionMax = 32L << 30, Fat32FileMax = (4L << 30) - 1;
    static string Folder => Path.Combine(AppPaths.TheKosRoot, "Toolbox", "Partitions");
    static string ResultFile => Path.Combine(Folder, "install-result.json");

    public static void Validate(InstallJob job)
    {
        if (!Guid.TryParse(job.RunId, out _)) throw new InvalidOperationException("Invalid install run id.");
        if (job.Fingerprint.Length != 32) throw new InvalidOperationException("Missing disk fingerprint.");
        if (job.Disk is < 0 or > 255) throw new InvalidOperationException("Invalid disk number.");
        if (job.ImageFile is { } f)
        {
            // The script gets the path from an environment variable, never in its text (see Script), so quotes in it (' ‘ ’ ‚ ‛) are
            // plain characters; a double quote (it would end the argument dism gets) and control characters are refused, and it is a full local path.
            if (f.Contains('"') || f.Any(char.IsControl) || !Path.IsPathFullyQualified(f) || f.StartsWith(@"\\", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid image path.");
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (job.Mode == InstallJob.ToPartition ? ext is not (".wim" or ".esd") : ext != ".iso") throw new InvalidOperationException($"Unsupported image file: {ext}");
        }
        switch (job.Mode)
        {
            case InstallJob.ToPartition:
                if (job.ImageFile is null) throw new InvalidOperationException("Choose the image to apply.");
                if (job.Index is < 1 or > 64) throw new InvalidOperationException("Invalid image index.");
                if (job.Partition is not (>= 1 and <= 128) || job.BootPartition is not (>= 1 and <= 128)) throw new InvalidOperationException("Invalid partition number.");
                break;
            case InstallJob.ToUsb:
                if (job.Partition is not null || job.BootPartition is not null || job.Advanced) throw new InvalidOperationException("A USB stick takes no partition and no advanced mode.");
                break;
            default: throw new InvalidOperationException($"Unknown install mode: {job.Mode}");
        }
    }

    /// <summary>Why it can't be done on this disk (null when it can).</summary>
    public static string? Refusal(DiskInfo disk, InstallJob job, char? systemDrive)
    {
        if (job.Mode == InstallJob.ToUsb)
        {
            if (!disk.IsUsb) return "Only a USB disk can be made into a USB stick.";
            if (disk.IsWindowsDisk(systemDrive)) return "Windows runs from this disk.";
            if (disk.Size < 8L << 30) return "The USB stick needs at least 8 GB.";
            return PartitionOps.DiskRefusal(disk, false, systemDrive);
        }
        var probe = PartitionOps.Refusal(disk, new PartitionOp { Kind = PartitionOpKind.Format, Disk = disk.Number, Partition = job.Partition, FileSystem = "NTFS" }, job.Advanced, systemDrive);
        if (probe is not null) return probe;
        var target = disk.Partitions.First(p => p.PartitionNumber == job.Partition);
        var boot = disk.Partitions.FirstOrDefault(p => p.PartitionNumber == job.BootPartition);
        if (target.FileSystem != "NTFS" || target.DriveLetter is null) return "Windows goes to an NTFS partition with a letter: format it NTFS first.";
        if (target.Size < 20L << 30) return "Windows needs a partition of at least 20 GB.";
        if (boot is null) return $"Disk {disk.Number} has no partition {job.BootPartition}.";
        if (boot.PartitionNumber == target.PartitionNumber) return "The boot partition must be another partition.";
        if (disk.PartitionStyle == "GPT" ? !boot.IsEsp || boot.FileSystem != "FAT32" : !boot.IsActive)
            return disk.PartitionStyle == "GPT" ? "On a GPT disk the boot files go to its EFI system partition (FAT32)." : "On an MBR disk the boot files go to its active partition.";
        if (boot.IsSystem && !job.Advanced) return "That is the running Windows' boot partition: turn on advanced mode to add a Windows to it.";
        return null;
    }

    /// <summary>The dry run.</summary>
    public static List<string> Plan(DiskInfo disk, InstallJob job)
    {
        if (job.Mode == InstallJob.ToUsb)
        {
            var size = Math.Min(disk.Size - (1L << 20), UsbPartitionMax);
            var lines = new List<string>
            {
                $"Clear USB disk {disk.Number} ({disk.FriendlyName}, {DiskInfo.SizeText(disk.Size)}): everything on it is lost.",
                $"Create one active MBR partition of {DiskInfo.SizeText(size)}, formatted FAT32 (label KOS): UEFI and BIOS PCs start from it.",
            };
            lines.Add(job.ImageFile is null ? "Leave it empty (copy the files yourself)." : $"Copy the files of {Path.GetFileName(job.ImageFile)} onto it; an install.wim over 4 GB is split into install.swm parts.");
            return lines;
        }
        var target = disk.Partitions.FirstOrDefault(p => p.PartitionNumber == job.Partition);
        var bootPart = disk.Partitions.FirstOrDefault(p => p.PartitionNumber == job.BootPartition);
        return new List<string>
        {
            $"Apply edition {job.Index} of {Path.GetFileName(job.ImageFile)} to {target?.DriveLetter}: (disk {disk.Number}, partition {job.Partition}). Files already on it stay, but Windows folders are overwritten: format it first.",
            // L3: on a disk of its own no firmware entry appeared (bcdboot /addlast); it started by choosing the disk in the firmware's boot menu
            $"Write the boot files to partition {job.BootPartition} ({(disk.PartitionStyle == "GPT" ? "UEFI" : "BIOS")}){(bootPart?.IsSystem == true ? ", the running Windows' boot partition" : "")}; what starts by default doesn't change.",
            "Restart when it is done. On a disk of its own, start it by choosing that disk in the firmware's boot menu; whether a named entry also appears depends on the firmware.",
        };
    }

    /// <summary>The image path's environment variable (the script reads it there: a path is never part of the script's text).</summary>
    internal const string ImageVariable = "KOS_IMAGE";

    /// <summary>The script the elevated side runs. Letters come from the fresh read; the image path was checked in <see cref="Validate"/>.</summary>
    internal static string Script(InstallJob job, DiskInfo disk)
    {
        var dism = Path.Combine(Environment.SystemDirectory, "dism.exe");
        var bcdboot = Path.Combine(Environment.SystemDirectory, "bcdboot.exe");
        var robocopy = Path.Combine(Environment.SystemDirectory, "robocopy.exe");
        if (job.Mode == InstallJob.ToPartition)
        {
            var target = disk.Partitions.First(p => p.PartitionNumber == job.Partition).DriveLetter!.Value;
            var firmware = disk.PartitionStyle == "GPT" ? "UEFI" : "BIOS";
            // The boot partition gets a letter only while bcdboot runs (an ESP usually has none), and loses it again after. /d keeps the
            // boot menu's default as it is; on UEFI /addlast puts the new firmware entry last, so the PC keeps starting what it starts now.
            var order = firmware == "UEFI" ? " /d /addlast" : " /d";
            return $$"""
                $ErrorActionPreference = 'Stop'
                $img = $env:KOS_IMAGE
                if (-not (Test-Path -LiteralPath $img -PathType Leaf)) { throw "The image file isn't there: $img" }
                & '{{dism}}' /English /Apply-Image "/ImageFile:$img" /Index:{{job.Index}} /ApplyDir:{{target}}:\
                if ($LASTEXITCODE -ne 0) { throw "DISM failed with exit code $LASTEXITCODE." }
                $b = Get-Partition -DiskNumber {{disk.Number}} -PartitionNumber {{job.BootPartition}}
                $added = $false
                if (-not $b.DriveLetter -or [int][char]$b.DriveLetter -eq 0) { $b | Add-PartitionAccessPath -AssignDriveLetter; $added = $true; $b = Get-Partition -DiskNumber {{disk.Number}} -PartitionNumber {{job.BootPartition}} }
                try {
                  & '{{bcdboot}}' {{target}}:\Windows /s "$($b.DriveLetter):" /f {{firmware}}{{order}}
                  if ($LASTEXITCODE -ne 0) { throw "bcdboot failed with exit code $LASTEXITCODE." }
                } finally { if ($added) { $b | Remove-PartitionAccessPath -AccessPath "$($b.DriveLetter):\" } }
                "installed"
                """;
        }
        // Up to 32 GB the whole stick (the partition starts 1 MB in); a larger one gets a 32 GB partition.
        var size = disk.Size - (1L << 20) <= UsbPartitionMax ? "-UseMaximumSize" : "-Size " + UsbPartitionMax.ToString(CultureInfo.InvariantCulture);
        var copy = job.ImageFile is null ? "" : $$"""
            $iso = $env:KOS_IMAGE
            $m = Mount-DiskImage -ImagePath $iso -PassThru
            try {
              $src = ($m | Get-Volume).DriveLetter + ':\'
              $dst = "$($p.DriveLetter):\"
              & '{{robocopy}}' $src $dst /E /NFL /NDL /NJH /NP /R:1 /W:1 /XF install.wim | Out-Null
              if ($LASTEXITCODE -ge 8) { throw "Copying the ISO failed (robocopy $LASTEXITCODE)." }
              $wim = Join-Path $src 'sources\install.wim'
              if (Test-Path $wim) {
                if ((Get-Item $wim).Length -gt {{Fat32FileMax}}) {
                  & '{{dism}}' /English /Split-Image "/ImageFile:$wim" "/SWMFile:$($dst)sources\install.swm" /FileSize:3800
                  if ($LASTEXITCODE -ne 0) { throw "Splitting install.wim failed (DISM $LASTEXITCODE)." }
                } else { Copy-Item $wim (Join-Path $dst 'sources\install.wim') }
              }
            } finally { Dismount-DiskImage -ImagePath $iso | Out-Null }
            """;
        return $$"""
            $ErrorActionPreference = 'Stop'
            $d = Get-Disk -Number {{disk.Number}}
            if ([string]$d.PartitionStyle -ne 'RAW') { Clear-Disk -Number {{disk.Number}} -RemoveData -RemoveOEM -Confirm:$false }
            Initialize-Disk -Number {{disk.Number}} -PartitionStyle MBR
            $p = New-Partition -DiskNumber {{disk.Number}} {{size}} -IsActive -AssignDriveLetter
            $p | Format-Volume -FileSystem FAT32 -NewFileSystemLabel 'KOS' -Confirm:$false -Force | Out-Null
            $p = Get-Partition -DiskNumber {{disk.Number}} -PartitionNumber $p.PartitionNumber
            {{copy}}
            "ready"
            """;
    }

    internal static void CheckAgainst(DiskInfo? disk, InstallJob job, char? systemDrive)
    {
        if (disk is null) throw new InvalidOperationException($"Disk {job.Disk} isn't there any more.");
        if (disk.Fingerprint != job.Fingerprint) throw new InvalidOperationException("The disk changed since the plan was shown: read it again and check the plan.");
        if (Refusal(disk, job, systemDrive) is { } why) throw new InvalidOperationException(why);
        if (PartitionOps.StateUnread(disk) is { } unread) throw new InvalidOperationException(unread);
        if (!string.Equals(job.Typed.Trim(), disk.ConfirmationText, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The typed confirmation doesn't match \"{disk.ConfirmationText}\".");
    }

    public static async Task<PartitionResult> ExecuteAsync(InstallJob job, Func<Task<List<DiskInfo>>>? read = null)
    {
        var result = new PartitionResult { RunId = job.RunId };
        try
        {
            var disks = await (read ?? DiskLayout.ReadAsync)().ConfigureAwait(false);
            var disk = disks.FirstOrDefault(d => d.Number == job.Disk);
            CheckAgainst(disk, job, DiskLayout.SystemDrive);
            Log.Info($"[elevated] install: {string.Join(" ", Plan(disk!, job))}");
            var env = job.ImageFile is null ? null : new Dictionary<string, string> { [ImageVariable] = job.ImageFile };
            var r = await DiskLayout.RunScriptAsync(Script(job, disk!), TimeSpan.FromHours(2), environment: env).ConfigureAwait(false);
            result.Output = r.Output.Trim();
            result.Ok = !r.TimedOut && r.ExitCode == 0;
            if (!result.Ok) result.Error = r.TimedOut ? "It took longer than 2 hours and was stopped." : PartitionOps.ErrorText(r.Output);
            Log.Info($"[elevated] install: exit {r.ExitCode}");
        }
        catch (Exception ex)
        {
            Log.Error("[elevated] install: refused or failed", ex);
            result.Error = ex.Message;
        }
        try
        {
            GpuTuner.PrepareDirectory(Path.GetDirectoryName(Folder)!);
            GpuTuner.PrepareDirectory(Folder);
            JsonFile.Save(ResultFile, result);
        }
        catch (Exception ex) { Log.Error("[elevated] install: couldn't save the result", ex); }
        return result;
    }

    public static PartitionResult? LoadResult(string runId) => JsonFile.Load<PartitionResult>(ResultFile) is { } r && r.RunId == runId ? r : null;
}
