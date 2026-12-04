using System.Diagnostics;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Partitions;
using Xunit;

namespace KosToolbox.Core.Tests;

public class PartitionTests
{
    const long GB = 1L << 30, MB = 1L << 20;

    /// <summary>What the read script prints for a GPT system disk (ESP, MSR, C:, recovery) and a second GPT disk with a data partition and free space.</summary>
    const string Sample = """
        WARNING: something PowerShell printed first
        [{"Number":0,"FriendlyName":"NVMe A","SerialNumber":" S1 ","UniqueId":"U0","Size":256060514304,"LargestFreeExtent":0,"PartitionStyle":"GPT","BusType":"NVMe","IsSystem":true,"IsBoot":true,"IsOffline":false,"IsReadOnly":false,"Location":"PCIROOT","InPool":false,
          "Partitions":[{"DiskNumber":0,"PartitionNumber":1,"Offset":1048576,"Size":272629760,"Type":"System","GptType":"{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}","MbrType":null,"IsSystem":true,"IsBoot":false,"IsActive":false,"DriveLetter":null,"AccessPaths":["\\\\?\\Volume{a}\\"],"FileSystem":"FAT32","Label":"","SizeRemaining":1,"BitLocker":1},
                        {"DiskNumber":0,"PartitionNumber":2,"Offset":273678336,"Size":16777216,"Type":"Reserved","GptType":"{e3c9e316-0b5c-4db8-817d-f92df00215ae}","MbrType":null,"IsSystem":false,"IsBoot":false,"IsActive":false,"DriveLetter":null,"AccessPaths":null,"FileSystem":null,"Label":null,"SizeRemaining":null,"BitLocker":1},
                        {"DiskNumber":0,"PartitionNumber":3,"Offset":290455552,"Size":254000000000,"Type":"Basic","GptType":"{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}","MbrType":null,"IsSystem":false,"IsBoot":true,"IsActive":false,"DriveLetter":"C","AccessPaths":["C:\\"],"FileSystem":"NTFS","Label":"","SizeRemaining":5,"BitLocker":1}]},
         {"Number":1,"FriendlyName":"SATA B","SerialNumber":"S2","UniqueId":"U1","Size":1000204886016,"LargestFreeExtent":500000000000,"PartitionStyle":"GPT","BusType":"SATA","IsSystem":false,"IsBoot":false,"IsOffline":false,"IsReadOnly":false,"Location":"","InPool":false,
          "Partitions":[{"DiskNumber":1,"PartitionNumber":2,"Offset":135266304,"Size":400000000000,"Type":"Basic","GptType":"{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}","MbrType":null,"IsSystem":false,"IsBoot":false,"IsActive":false,"DriveLetter":"D","AccessPaths":["D:\\"],"FileSystem":"NTFS","Label":"Games","SizeRemaining":9,"BitLocker":1},
                        {"DiskNumber":1,"PartitionNumber":1,"Offset":17408,"Size":134217728,"Type":"Reserved","GptType":"{e3c9e316-0b5c-4db8-817d-f92df00215ae}","MbrType":null,"IsSystem":false,"IsBoot":false,"IsActive":false,"DriveLetter":null,"AccessPaths":[],"FileSystem":null,"Label":null,"SizeRemaining":null,"BitLocker":0}]}]
        """;

    static List<DiskInfo> Disks() => DiskLayout.Parse(Sample);
    /// <summary>Disk 1 as the elevated side reads it (BitLocker read: every volume Off).</summary>
    static DiskInfo Data() { var d = Disks()[1]; foreach (var p in d.Partitions) if (p.BitLocker == BitLockerState.Unknown) p.BitLocker = BitLockerState.Off; return d; }
    static PartitionJob Job(DiskInfo d, PartitionOp op, string? typed = null, bool advanced = false) =>
        new() { Op = op, Fingerprint = d.Fingerprint, Typed = typed ?? d.ConfirmationText, Advanced = advanced, RunId = Guid.NewGuid().ToString() };

    [Fact]
    public void TheReadIsParsed()
    {
        var disks = Disks();
        Assert.Equal(2, disks.Count);
        var sys = disks[0];
        Assert.Equal("S1", sys.SerialNumber);
        Assert.True(sys.IsWindowsDisk('C'));
        Assert.True(sys.Partitions[0].IsEsp);
        Assert.Equal('C', sys.Partitions[2].DriveLetter);
        Assert.Equal(BitLockerState.Off, sys.Partitions[2].BitLocker);
        var data = disks[1];
        Assert.Equal(new[] { 1, 2 }, data.Partitions.Select(p => p.PartitionNumber)); // sorted by offset
        Assert.Equal(BitLockerState.Unknown, data.Partitions[0].BitLocker); // couldn't be read (as unelevated)
        Assert.Equal("Games", data.Partitions[1].Label);
        Assert.False(data.IsWindowsDisk('C'));
        Assert.Equal("DISK 1 931.5 GB", data.ConfirmationText);
    }

    [Fact]
    public void TheFingerprintFollowsTheLayout()
    {
        var a = Data();
        Assert.Equal(a.Fingerprint, Data().Fingerprint);
        var moved = Data(); moved.Partitions[1].Size -= MB;
        var letter = Data(); letter.Partitions[1].DriveLetter = 'E';
        var other = Data(); other.UniqueId = "U9";
        Assert.All(new[] { moved, letter, other }, d => Assert.NotEqual(a.Fingerprint, d.Fingerprint));
    }

    [Theory]
    [InlineData("RAID", "RAID")]
    [InlineData("Spaces", "Storage Spaces")]
    public void RaidAndSpacesAreRefused(string bus, string expected)
    {
        var d = Data(); d.BusType = bus;
        Assert.Contains(expected, PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 }, true, 'C'));
    }

    [Fact]
    public void PoolDynamicBitLockerOfflineAndReadOnlyAreRefused()
    {
        var op = new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = GB };
        Assert.Null(PartitionOps.Refusal(Data(), op, false, 'C'));
        var pool = Data(); pool.InPool = true;
        var mbrDynamic = Data(); mbrDynamic.Partitions[1].GptType = null; mbrDynamic.Partitions[1].MbrType = 0x42;
        var gptDynamic = Data(); gptDynamic.Partitions[1].GptType = PartitionInfo.LdmDataGuid.ToUpperInvariant();
        var bitlocker = Data(); bitlocker.Partitions[1].BitLocker = BitLockerState.Encrypted;
        var offline = Data(); offline.IsOffline = true;
        var ro = Data(); ro.IsReadOnly = true;
        Assert.Contains("Storage Spaces", PartitionOps.Refusal(pool, op, true, 'C'));
        Assert.Contains("Dynamic", PartitionOps.Refusal(mbrDynamic, op, true, 'C'));
        Assert.Contains("Dynamic", PartitionOps.Refusal(gptDynamic, op, true, 'C'));
        Assert.Contains("BitLocker", PartitionOps.Refusal(bitlocker, op, true, 'C'));
        Assert.Contains("offline", PartitionOps.Refusal(offline, op, true, 'C'));
        Assert.Contains("read only", PartitionOps.Refusal(ro, op, true, 'C'));
    }

    [Fact]
    public void TheWindowsDiskNeedsAdvancedMode_AndItsWindowsPartitionsAreNeverDeletedOrFormatted()
    {
        var sys = Disks()[0];
        var shrinkC = new PartitionOp { Kind = PartitionOpKind.Resize, Disk = 0, Partition = 3, Size = 200 * GB };
        Assert.Contains("advanced mode", PartitionOps.Refusal(sys, shrinkC, false, 'C'));
        Assert.Null(PartitionOps.Refusal(sys, shrinkC, true, 'C'));
        foreach (var (kind, part) in new[] { (PartitionOpKind.Delete, 3), (PartitionOpKind.Format, 3), (PartitionOpKind.Delete, 1), (PartitionOpKind.Format, 1) })
            Assert.Contains("Windows runs from this partition",
                PartitionOps.Refusal(sys, new PartitionOp { Kind = kind, Disk = 0, Partition = part, FileSystem = kind == PartitionOpKind.Format ? "NTFS" : null }, true, 'C'));
        Assert.Contains("can't be cleared", PartitionOps.Refusal(sys, new PartitionOp { Kind = PartitionOpKind.Clear, Disk = 0 }, true, 'C'));
        // C: (and the ESP) keep their letter even in advanced mode: removing C:'s letter breaks the running Windows
        Assert.Contains("letter isn't changed", PartitionOps.Refusal(sys, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 0, Partition = 3 }, true, 'C'));
        Assert.Contains("letter isn't changed", PartitionOps.Refusal(sys, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 0, Partition = 3, Letter = 'K' }, true, 'C'));
        Assert.Contains("letter isn't changed", PartitionOps.Refusal(sys, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 0, Partition = 1, Letter = 'S' }, true, 'C'));
        // The system drive's letter alone marks it, even when the storage API doesn't flag it as boot.
        var d = Data();
        Assert.Contains("advanced mode", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Clear, Disk = 1 }, false, 'D'));
    }

    [Fact]
    public void DiskRulesForConvertInitializeEspAndSpace()
    {
        var d = Data();
        Assert.Contains("empty disk", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = 1, Style = "MBR" }, false, 'C'));
        Assert.Contains("already initialized", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Initialize, Disk = 1, Style = "GPT" }, false, 'C'));
        var empty = Data(); empty.Partitions.Clear();
        Assert.Contains("already GPT", PartitionOps.Refusal(empty, new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = 1, Style = "GPT" }, false, 'C'));
        Assert.Null(PartitionOps.Refusal(empty, new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = 1, Style = "MBR" }, false, 'C'));
        var mbr = Data(); mbr.PartitionStyle = "MBR";
        Assert.Contains("GPT disk", PartitionOps.Refusal(mbr, new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = 1 }, false, 'C'));
        var raw = Data(); raw.PartitionStyle = "RAW"; raw.Partitions.Clear();
        Assert.Contains("Initialize the disk first", PartitionOps.Refusal(raw, new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1 }, false, 'C'));
        Assert.Contains("Not enough free space", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = 600 * GB }, false, 'C'));
        Assert.Contains("FAT32 only up to 32 GB", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = 40 * GB, FileSystem = "FAT32" }, false, 'C'));
        Assert.Contains("FAT32 only up to 32 GB", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Format, Disk = 1, Partition = 2, FileSystem = "FAT32" }, false, 'C'));
        Assert.Contains("no partition 7", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 7 }, false, 'C'));
        // Extending into the reserved partition before it isn't possible; the free space after it is.
        var first = new PartitionOp { Kind = PartitionOpKind.Resize, Disk = 1, Partition = 1, Size = 300 * MB };
        Assert.Contains("Another partition follows", PartitionOps.Refusal(d, first, false, 'C'));
        var extend = new PartitionOp { Kind = PartitionOpKind.Resize, Disk = 1, Partition = 2, Size = 450L * 1000 * 1000 * 1000 };
        Assert.Null(PartitionOps.Refusal(d, extend, false, 'C'));
        // Windows' storage provider fails a resize of exFAT/FAT32 ("Failed", seen in the L3 VM run): refused with the reason.
        var exfat = Data(); exfat.Partitions[1].FileSystem = "exFAT";
        Assert.Contains("only NTFS", PartitionOps.Refusal(exfat, extend, false, 'C'));
        // Without volsnap among the volume filters (a KOS image) Windows fails every resize: refused with the reason.
        var kos = DiskLayout.Parse(Sample.Replace("\"InPool\":false,", "\"InPool\":false,\"NoVolumeSnapshotFilter\":true,"))[1];
        Assert.True(kos.NoVolumeSnapshotFilter);
        Assert.Contains("volsnap", PartitionOps.Refusal(kos, extend, false, 'C'));
        Assert.Null(PartitionOps.Refusal(kos, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 }, false, 'C'));
    }

    [Theory]
    [InlineData(PartitionOpKind.Create, null, null, null, 'C', null)]        // C and below aren't offered
    [InlineData(PartitionOpKind.Create, null, "ReFS", null, null, null)]
    [InlineData(PartitionOpKind.Create, null, "NTFS", "a'; Remove-Item x", null, null)]
    [InlineData(PartitionOpKind.Create, null, "NTFS", "$(calc)", null, null)]
    [InlineData(PartitionOpKind.Create, null, "FAT32", "TWELVE CHARS", null, null)]
    [InlineData(PartitionOpKind.Delete, null, null, null, null, null)]       // no partition
    [InlineData(PartitionOpKind.Resize, 2, null, null, null, null)]          // no size
    [InlineData(PartitionOpKind.Format, 2, null, null, null, null)]          // no file system
    [InlineData(PartitionOpKind.Delete, 2, "NTFS", null, null, null)]        // takes no file system
    [InlineData(PartitionOpKind.Initialize, null, null, null, null, "APM")]
    [InlineData(PartitionOpKind.Initialize, null, null, null, null, null)]
    [InlineData(PartitionOpKind.Clear, null, null, null, null, "GPT")]
    public void MalformedRequestsAreRefused(PartitionOpKind kind, int? part, string? fs, string? label, char? letter, string? style)
    {
        var op = new PartitionOp { Kind = kind, Disk = 1, Partition = part, FileSystem = fs, Label = label, Letter = letter, Style = style };
        Assert.Throws<InvalidOperationException>(() => PartitionOps.ValidateShape(op));
    }

    [Fact]
    public void WellFormedRequestsPass()
    {
        PartitionOps.ValidateShape(new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = GB, FileSystem = "NTFS", Label = "Jogos 2", Letter = 'G' });
        PartitionOps.ValidateShape(new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 1, Partition = 2 });
        PartitionOps.ValidateShape(new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = 1, Style = "MBR" });
        PartitionOps.ValidateShape(new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = 1 });
    }

    [Fact]
    public void TheScriptUsesOnlyTheStorageCmdlets_WithQuotedStrings()
    {
        var create = PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = GB, FileSystem = "NTFS", Label = "It's", Letter = 'G' });
        Assert.Contains($"New-Partition -DiskNumber 1 -Size {GB} -DriveLetter G", create);
        Assert.Contains("-FileSystem NTFS -NewFileSystemLabel 'It''s'", create);
        Assert.Contains("-UseMaximumSize -AssignDriveLetter", PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1 }));
        Assert.Contains(PartitionInfo.EspGuid, PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = 1 }));
        var resize = PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.Resize, Disk = 1, Partition = 2, Size = 5 * GB });
        Assert.Contains("Get-PartitionSupportedSize -DiskNumber 1 -PartitionNumber 2", resize);
        Assert.Contains($"Resize-Partition -DiskNumber 1 -PartitionNumber 2 -Size {5 * GB}", resize);
        Assert.StartsWith("$ErrorActionPreference = 'Stop'", PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.Clear, Disk = 3 }));
        Assert.Contains("Clear-Disk -Number 3 -RemoveData -RemoveOEM", PartitionOps.Script(new PartitionOp { Kind = PartitionOpKind.Clear, Disk = 3 }));
    }

    [Fact]
    public void ThePlanNamesTheDiskThePartitionAndTheLoss()
    {
        var plan = string.Join(" ", PartitionOps.Plan(Data(), new PartitionOp { Kind = PartitionOpKind.Format, Disk = 1, Partition = 2, FileSystem = "exFAT" }));
        Assert.Contains("disk 1 (SATA B, 931.5 GB, GPT)", plan);
        Assert.Contains("partition 2 (372.5 GB, D:, NTFS, \"Games\")", plan);
        Assert.Contains("Everything on it is lost", plan);
    }

    [Fact]
    public void TheElevatedSideChecksLayoutRulesAndTypedText()
    {
        var d = Data();
        var op = new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 };
        PartitionOps.CheckAgainst(d, Job(d, op), 'C');
        PartitionOps.CheckAgainst(d, Job(d, op, "  disk 1 931.5 gb "), 'C'); // case and spaces around don't matter
        Assert.Contains("typed confirmation", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(d, Job(d, op, "DISK 0 931.5 GB"), 'C')).Message);
        var changed = Data(); changed.Partitions.RemoveAt(0);
        Assert.Contains("changed since", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(changed, Job(d, op), 'C')).Message);
        Assert.Contains("isn't there", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(null, Job(d, op), 'C')).Message);
        // The disk turned out to be BitLocker-encrypted once read as administrator: refused, though the plan was made on it.
        var bl = Data(); bl.Partitions[1].BitLocker = BitLockerState.Encrypted;
        Assert.Contains("BitLocker", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(bl, Job(bl, op), 'C')).Message);
    }

    [Fact]
    public async Task ARefusedRequestRunsNothing()
    {
        var d = Data();
        var job = Job(d, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 }, "DISK 1 1.0 GB");
        var reads = 0;
        var r = await PartitionOps.ExecuteAsync(job, () => { reads++; return Task.FromResult(new List<DiskInfo> { Disks()[0], Data() }); });
        Assert.Equal(1, reads);
        Assert.False(r.Ok);
        Assert.Contains("typed confirmation", r.Error);
        Assert.Equal("", r.Output); // the script never ran
    }

    [Fact]
    public void ElevatedJobTakesAPartitionJobAlone()
    {
        var d = Data();
        var ok = new ElevatedJob { Partition = Job(d, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 }) };
        ok.Validate();
        var mixed = new ElevatedJob { Partition = ok.Partition, RemoveDevices = { "x" } };
        Assert.Throws<InvalidOperationException>(mixed.Validate);
        var badId = new ElevatedJob { Partition = Job(d, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1, Partition = 2 }) };
        badId.Partition!.RunId = "x";
        Assert.Throws<InvalidOperationException>(badId.Validate);
        var badOp = new ElevatedJob { Partition = Job(d, new PartitionOp { Kind = PartitionOpKind.Format, Disk = 1, Partition = 2, FileSystem = "ext4" }) };
        Assert.Throws<InvalidOperationException>(badOp.Validate);
    }

    // ---- install and USB ----

    static DiskInfo Target()
    {
        var d = Data();
        d.Partitions.Add(new PartitionInfo { DiskNumber = 1, PartitionNumber = 3, Offset = 400135266304, Size = 300 * MB, Type = "System", GptType = PartitionInfo.EspGuid, FileSystem = "FAT32", BitLocker = BitLockerState.Off });
        d.Partitions.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        return d;
    }
    static InstallJob Install(DiskInfo d, string image = @"D:\iso\sources\install.wim") =>
        new() { Mode = InstallJob.ToPartition, ImageFile = image, Index = 1, Disk = d.Number, Partition = 2, BootPartition = 3, Fingerprint = d.Fingerprint, Typed = d.ConfirmationText, RunId = Guid.NewGuid().ToString() };

    [Theory]
    [InlineData(@"\\server\share\install.wim")]
    [InlineData(@"install.wim")]
    [InlineData(@"D:\x"" & calc & "".wim")]
    [InlineData(@"D:\setup.exe")]
    [InlineData(@"D:\image.iso")]
    public void InstallRefusesOtherImagePaths(string path)
    {
        var job = Install(Target(), path);
        Assert.Throws<InvalidOperationException>(() => WindowsInstall.Validate(job));
    }

    [Fact]
    public void TheImagePathNeverEntersTheScript()
    {
        // PowerShell takes ‘ ’ ‚ ‛ as single quotes too: a path is read from the environment, so none of it can become code.
        var d = Target();
        var job = Install(d, "D:\\a’; Write-Output INJECTED; ’.wim");
        WindowsInstall.Validate(job); // a legitimate name ("Tom’s images") isn't refused
        var s = WindowsInstall.Script(job, d);
        Assert.DoesNotContain("INJECTED", s);
        Assert.Contains("$img = $env:" + WindowsInstall.ImageVariable, s);
        var usb = WindowsInstall.Script(new InstallJob { Mode = InstallJob.ToUsb, Disk = 1, ImageFile = "D:\\x‘; calc; ‘.iso" }, d);
        Assert.DoesNotContain("calc", usb);
        Assert.Contains("$iso = $env:" + WindowsInstall.ImageVariable, usb);
    }

    [Fact]
    public void AnUnreadBitLockerStateIsRefusedByTheElevatedSide()
    {
        var unread = Disks()[1]; // the reserved partition's state couldn't be read
        var op = new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = GB };
        Assert.Null(PartitionOps.Refusal(unread, op, false, 'C')); // the page only shows it
        Assert.Contains("BitLocker", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(unread, Job(unread, op), 'C')).Message);
        var t = Target(); t.Partitions[0].BitLocker = BitLockerState.Unknown;
        Assert.Contains("BitLocker", Assert.Throws<InvalidOperationException>(() => WindowsInstall.CheckAgainst(t, Install(t), 'C')).Message);
        WindowsInstall.CheckAgainst(Target(), Install(Target()), 'C');
    }

    [Fact]
    public void UnreadStorageSpacesAreRefusedByTheElevatedSide()
    {
        // Get-StoragePool failed: whether the disk is in a pool is unknown, so the elevated side refuses (fails closed, like BitLocker)
        var json = Sample.Replace("\"InPool\":false,", "\"InPool\":false,\"PoolUnread\":true,");
        var d = DiskLayout.Parse(json)[1];
        foreach (var p in d.Partitions) p.BitLocker = BitLockerState.Off;
        Assert.True(d.PoolUnread);
        var op = new PartitionOp { Kind = PartitionOpKind.Create, Disk = 1, Size = GB };
        Assert.Null(PartitionOps.Refusal(d, op, false, 'C')); // the page only shows it
        Assert.Contains("Storage Spaces", Assert.Throws<InvalidOperationException>(() => PartitionOps.CheckAgainst(d, Job(d, op), 'C')).Message);
        var t = Target(); t.PoolUnread = true;
        Assert.Contains("Storage Spaces", Assert.Throws<InvalidOperationException>(() => WindowsInstall.CheckAgainst(t, Install(t), 'C')).Message);
        Assert.False(Data().PoolUnread);
    }

    [Fact]
    public void InstallChecksTheTargetAndTheBootPartition()
    {
        var d = Target();
        WindowsInstall.Validate(Install(d));
        Assert.Null(WindowsInstall.Refusal(d, Install(d), 'C'));
        var notNtfs = Target(); notNtfs.Partitions.First(p => p.PartitionNumber == 2).FileSystem = "exFAT";
        Assert.Contains("NTFS partition", WindowsInstall.Refusal(notNtfs, Install(notNtfs), 'C'));
        var noEsp = Target(); noEsp.Partitions.First(p => p.PartitionNumber == 3).GptType = PartitionInfo.BasicDataGuid; noEsp.Partitions.First(p => p.PartitionNumber == 3).Type = "Basic";
        Assert.Contains("EFI system partition", WindowsInstall.Refusal(noEsp, Install(noEsp), 'C'));
        var sameAsBoot = Install(d); sameAsBoot.BootPartition = 2;
        Assert.Contains("another partition", WindowsInstall.Refusal(d, sameAsBoot, 'C'));
        // Over the running Windows: refused even in advanced mode.
        var sys = Disks()[0];
        var overC = new InstallJob { Mode = InstallJob.ToPartition, ImageFile = @"D:\a.wim", Disk = 0, Partition = 3, BootPartition = 1, Advanced = true, Fingerprint = sys.Fingerprint, Typed = sys.ConfirmationText, RunId = Guid.NewGuid().ToString() };
        Assert.Contains("Windows runs from this partition", WindowsInstall.Refusal(sys, overC, 'C'));
    }

    [Fact]
    public void AUsbStickMustBeAUsbDiskThatWindowsDoesNotRunFrom()
    {
        var d = Data();
        var job = new InstallJob { Mode = InstallJob.ToUsb, Disk = 1, Fingerprint = d.Fingerprint, Typed = d.ConfirmationText, RunId = Guid.NewGuid().ToString() };
        WindowsInstall.Validate(job);
        Assert.Contains("USB disk", WindowsInstall.Refusal(d, job, 'C'));
        d.BusType = "USB";
        Assert.Null(WindowsInstall.Refusal(d, job, 'C'));
        Assert.Contains("Windows runs from", WindowsInstall.Refusal(d, job, 'D'));
        var small = Data(); small.BusType = "USB"; small.Size = 4 * GB;
        Assert.Contains("at least 8 GB", WindowsInstall.Refusal(small, job, 'C'));
        var advanced = new InstallJob { Mode = InstallJob.ToUsb, Disk = 1, Advanced = true, Fingerprint = d.Fingerprint, RunId = Guid.NewGuid().ToString() };
        Assert.Throws<InvalidOperationException>(() => WindowsInstall.Validate(advanced));
        var script = WindowsInstall.Script(new InstallJob { Mode = InstallJob.ToUsb, Disk = 1, ImageFile = @"D:\kos.iso" }, d);
        Assert.Contains($"-Size {WindowsInstall.UsbPartitionMax} -IsActive", script);
        Assert.Contains("/Split-Image", script);
        Assert.Contains("Dismount-DiskImage", script);
    }

    [Fact]
    public void TheInstallPlanPromisesNoBootEntry()
    {
        // L3 on a UEFI disk of its own: bcdboot wrote the files, no firmware entry appeared; the plan says only what was seen.
        var d = Target();
        var plan = string.Join(" ", WindowsInstall.Plan(d, Install(d)));
        Assert.DoesNotContain("boot entry", plan, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Write the boot files to partition 3 (UEFI)", plan);
        Assert.Contains("choosing that disk in the firmware's boot menu", plan);
        Assert.Contains("what starts by default doesn't change", plan);
        Assert.DoesNotContain("entry", Core.Text.Txt.InstallToPartition);
    }

    [Fact]
    public void TheInstallScriptAppliesThenWritesTheBootFiles()
    {
        var d = Target();
        var s = WindowsInstall.Script(Install(d), d);
        var apply = s.IndexOf("/Apply-Image", StringComparison.Ordinal);
        var boot = s.IndexOf("bcdboot.exe' D:\\Windows /s", StringComparison.OrdinalIgnoreCase);
        Assert.True(apply > 0 && boot > apply, s);
        Assert.Contains("/ApplyDir:D:\\", s);
        Assert.Contains("/f UEFI /d /addlast", s); // the default boot entry and the firmware's first entry stay as they are
        Assert.Contains("Remove-PartitionAccessPath", s); // the ESP's temporary letter goes away again
        // An MBR disk boots BIOS-style from its active partition: the default entry stays too (no firmware entry to order).
        var mbr = Target(); mbr.PartitionStyle = "MBR"; mbr.Partitions.First(p => p.PartitionNumber == 3).IsActive = true;
        var bios = WindowsInstall.Script(Install(mbr), mbr);
        Assert.EndsWith("/f BIOS /d", bios.Split('\n').Select(l => l.Trim()).First(l => l.Contains("bcdboot.exe")));
    }

    // The BitLocker state of one volume as the read script maps it (run in PowerShell): it fails closed.
    [Theory]
    [InlineData("$null", "0", 0)]   // no conversion status read: Unknown, refused elevated
    [InlineData("0", "0", 1)]       // fully decrypted, protection off: Off
    [InlineData("0", "$null", 0)]   // no protection status read: Unknown
    [InlineData("1", "$null", 2)]
    [InlineData("1", "0", 2)]       // fully encrypted
    [InlineData("2", "1", 2)]       // encrypting
    [InlineData("0", "2", 2)]       // protection unknown (a locked volume): counted as encrypted
    public void BitLockerStateFailsClosed(string conversion, string protection, int expected)
    {
        var script = Path.Combine(Path.GetTempPath(), $"kos-bl-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(script, DiskLayout.BitLockerStateFunction + $"\nBlState {conversion} {protection}\n");
        try
        {
            var r = ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\"", TimeSpan.FromSeconds(60));
            Assert.Equal(expected.ToString(), r.Output.Trim());
        }
        finally { File.Delete(script); }
    }

    // The whole read script with the storage cmdlets replaced by functions (they take precedence): each partition gets its volume's
    // BitLocker state, and a partition with two volume paths gets the most restrictive one.
    const string CimStub = """
        function Get-CimInstance { @(
          [pscustomobject]@{ DeviceID = '\\?\Volume{1}\'; ConversionStatus = $null; ProtectionStatus = 0 }
          [pscustomobject]@{ DeviceID = '\\?\Volume{2}\'; ConversionStatus = 0; ProtectionStatus = 2 }
          [pscustomobject]@{ DeviceID = '\\?\Volume{3}\'; ConversionStatus = 0; ProtectionStatus = 0 }
          [pscustomobject]@{ DeviceID = '\\?\Volume{4}\'; ConversionStatus = 1; ProtectionStatus = 0 }
          [pscustomobject]@{ DeviceID = '\\?\Volume{6}\'; ConversionStatus = 0; ProtectionStatus = $null }) }

        """;

    const string StorageStubs = """
        function Get-StoragePool { }
        function Get-PhysicalDisk { }
        function Get-Volume { 1..6 | ForEach-Object { [pscustomobject]@{ Path = "\\?\Volume{$_}\"; FileSystem = 'NTFS'; FileSystemLabel = ''; SizeRemaining = 1 } } }
        function Get-Disk { [pscustomobject]@{ Number = 0; FriendlyName = 'Stub'; Size = 100; PartitionStyle = 'GPT' } }
        function Get-Partition { 1..7 | ForEach-Object {
          $paths = if ($_ -eq 7) { @('\\?\Volume{2}\', '\\?\Volume{3}\') } else { @("\\?\Volume{$_}\") }
          [pscustomobject]@{ DiskNumber = 0; PartitionNumber = $_; Offset = $_; Size = 1; Type = 'Basic'; GptType = ''; AccessPaths = $paths } } }

        """;

    static Dictionary<int, BitLockerState> ReadWithStubs(string cimStub)
    {
        var script = Path.Combine(Path.GetTempPath(), $"kos-read-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(script, cimStub + StorageStubs + DiskLayout.ReadScript);
        try
        {
            var r = ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\"", TimeSpan.FromSeconds(60));
            return DiskLayout.Parse(r.Output).Single().Partitions.ToDictionary(p => p.PartitionNumber, p => p.BitLocker);
        }
        finally { File.Delete(script); }
    }

    [Fact]
    public void TheReadScriptGivesEachPartitionItsVolumesBitLockerState()
    {
        var parts = ReadWithStubs(CimStub);
        Assert.Equal(BitLockerState.Unknown, parts[1]);   // no conversion status
        Assert.Equal(BitLockerState.Encrypted, parts[2]); // protection 2 (locked)
        Assert.Equal(BitLockerState.Off, parts[3]);
        Assert.Equal(BitLockerState.Encrypted, parts[4]);
        Assert.Equal(BitLockerState.Off, parts[5]);       // not an encryptable volume
        Assert.Equal(BitLockerState.Unknown, parts[6]);   // no protection status
        Assert.Equal(BitLockerState.Encrypted, parts[7]); // an encrypted path, then an Off one: the encrypted one counts
    }

    // BitLocker's class can't be read (access denied unelevated): every partition is Unknown. No such namespace (a Windows without
    // BitLocker): nothing can be encrypted, every partition is Off.
    [Theory]
    [InlineData("Access denied", BitLockerState.Unknown)]
    [InlineData("Invalid namespace", BitLockerState.Off)]
    public void AnUnreadBitLockerClassFailsClosed(string error, BitLockerState expected) =>
        Assert.All(ReadWithStubs($"function Get-CimInstance {{ throw '{error}' }}\n").Values, s => Assert.Equal(expected, s));

    [Fact]
    public void TheStorageApiFollowsTheRunningDriver()
    {
        Assert.False(DiskLayout.StorageApiOff(KosToolbox.Core.Interop.ServiceControl.StateRunning));
        Assert.True(DiskLayout.StorageApiOff(KosToolbox.Core.Interop.ServiceControl.StateStopped));
        Assert.True(DiskLayout.StorageApiOff(null));
    }

    /// <summary>Read only: this PC's disks are read and the one Windows runs from is refused without advanced mode.</summary>
    [Fact]
    public async Task ThisPcsDisksAreReadAndItsWindowsDiskIsGuarded()
    {
        var disks = await DiskLayout.ReadAsync();
        // a KOS PC with the Storage Spaces driver at its KOS default (disabled, so not running) lists no disk at all: that is the expected read there
        if (DiskLayout.StorageApiOff()) { Assert.Empty(disks); return; }
        var windows = disks.Where(d => d.IsWindowsDisk(DiskLayout.SystemDrive)).ToList();
        Assert.NotEmpty(windows);
        foreach (var d in windows)
            Assert.Contains("advanced mode", PartitionOps.Refusal(d, new PartitionOp { Kind = PartitionOpKind.Clear, Disk = d.Number }, false, DiskLayout.SystemDrive));
    }
}

/// <summary>
/// L2: every partitioning operation on a VHDX that the test creates, attaches, and deletes (set KOS_TEST_VHDX=1; needs administrator).
/// Before each change the disk is checked to be that file-backed virtual disk, so nothing else can be touched.
/// </summary>
public class PartitionVhdxTests
{
    const long GB = 1L << 30, MB = 1L << 20;

    static string Diskpart(string script)
    {
        var f = Path.Combine(Path.GetTempPath(), $"kos-dp-{Guid.NewGuid():N}.txt");
        File.WriteAllText(f, script);
        try { return ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "diskpart.exe"), $"/s \"{f}\"", TimeSpan.FromMinutes(5)).Output; }
        finally { File.Delete(f); }
    }

    static async Task<DiskInfo> Vhd(string path)
    {
        var d = (await DiskLayout.ReadAsync()).Single(x => string.Equals(x.Location, path, StringComparison.OrdinalIgnoreCase));
        Assert.True(d.IsVirtualFile, $"disk {d.Number} is {d.BusType}, not the VHDX");
        Assert.False(d.IsWindowsDisk(DiskLayout.SystemDrive));
        return d;
    }

    static async Task<DiskInfo> Run(string path, PartitionOp op)
    {
        var d = await Vhd(path);
        Assert.Equal(op.Disk, d.Number);
        PartitionOps.ValidateShape(op);
        var job = new PartitionJob { Op = op, Fingerprint = d.Fingerprint, Typed = d.ConfirmationText, RunId = Guid.NewGuid().ToString() };
        PartitionOps.CheckAgainst(d, job, DiskLayout.SystemDrive);
        var r = await DiskLayout.RunScriptAsync(PartitionOps.Script(op), TimeSpan.FromMinutes(10));
        Assert.True(r.ExitCode == 0, $"{op.Kind}: {r.Output}");
        return await Vhd(path);
    }

    [Fact]
    public async Task EveryOperationOnAVhdx()
    {
        if (Environment.GetEnvironmentVariable("KOS_TEST_VHDX") != "1") return;
        var dir = Path.Combine(Path.GetTempPath(), $"kos-vhdx-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "test.vhdx");
        Diskpart($"create vdisk file=\"{path}\" maximum=12288 type=expandable\nselect vdisk file=\"{path}\"\nattach vdisk\n");
        try
        {
            var d = await Vhd(path);
            var n = d.Number;
            Assert.Equal("RAW", d.PartitionStyle);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Initialize, Disk = n, Style = "GPT" });
            Assert.Equal("GPT", d.PartitionStyle);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = n });
            var esp = Assert.Single(d.Partitions, p => p.IsEsp);
            Assert.Equal("FAT32", esp.FileSystem);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Create, Disk = n, Size = 2 * GB, FileSystem = "NTFS", Label = "Data" });
            var data = d.Partitions.Single(p => p.Label == "Data");
            Assert.Equal(2 * GB, data.Size);
            Assert.Equal("NTFS", data.FileSystem);
            Assert.NotNull(data.DriveLetter);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.SetLabel, Disk = n, Partition = data.PartitionNumber, Label = "Renamed" });
            Assert.Equal("Renamed", d.Partitions.Single(p => p.PartitionNumber == data.PartitionNumber).Label);
            if (d.NoVolumeSnapshotFilter)
            {
                // A KOS PC: refused before anything runs (Windows would fail it).
                var shrink = new PartitionOp { Kind = PartitionOpKind.Resize, Disk = n, Partition = data.PartitionNumber, Size = GB };
                Assert.Contains("volsnap", PartitionOps.Refusal(d, shrink, false, DiskLayout.SystemDrive));
            }
            else
            {
                d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Resize, Disk = n, Partition = data.PartitionNumber, Size = GB });
                Assert.Equal(GB, d.Partitions.Single(p => p.PartitionNumber == data.PartitionNumber).Size);
                d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Resize, Disk = n, Partition = data.PartitionNumber, Size = 3 * GB });
                Assert.Equal(3 * GB, d.Partitions.Single(p => p.PartitionNumber == data.PartitionNumber).Size);
            }
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Format, Disk = n, Partition = data.PartitionNumber, FileSystem = "exFAT", Label = "X" });
            Assert.Equal("exFAT", d.Partitions.Single(p => p.PartitionNumber == data.PartitionNumber).FileSystem);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = n, Partition = data.PartitionNumber });
            Assert.Null(d.Partitions.Single(p => p.PartitionNumber == data.PartitionNumber).DriveLetter);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Delete, Disk = n, Partition = data.PartitionNumber });
            Assert.DoesNotContain(d.Partitions, p => p.PartitionNumber == data.PartitionNumber);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Clear, Disk = n });
            Assert.Equal("RAW", d.PartitionStyle);
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.Initialize, Disk = n, Style = "MBR" });
            d = await Run(path, new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = n, Style = "GPT" });
            Assert.Equal("GPT", d.PartitionStyle);

            // The USB stick layout (the USB bus check is skipped: a VHDX is not USB); no ISO copy here.
            d = await Vhd(path);
            var usb = new InstallJob { Mode = InstallJob.ToUsb, Disk = n };
            var r = await DiskLayout.RunScriptAsync(WindowsInstall.Script(usb, d), TimeSpan.FromMinutes(10));
            Assert.True(r.ExitCode == 0, r.Output);
            d = await Vhd(path);
            Assert.Equal("MBR", d.PartitionStyle);
            var stick = Assert.Single(d.Partitions);
            Assert.True(stick.IsActive);
            Assert.Equal("FAT32", stick.FileSystem);
            Assert.Equal("KOS", stick.Label);
            Assert.True(Math.Abs(d.Size - MB - stick.Size) < 16 * MB, $"{stick.Size} of {d.Size}");
        }
        finally
        {
            Diskpart($"select vdisk file=\"{path}\"\ndetach vdisk\n");
            try { Directory.Delete(dir, true); } catch (IOException) { /* temp folder cleanup: a VHDX still being released is left to the OS */ }
        }
    }
}
