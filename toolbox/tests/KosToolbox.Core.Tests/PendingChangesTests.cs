using System.Text.Json;
using KosToolbox.Core.Partitions;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The Partitions page's pending list: order, Undo, the disk predicted after each step, the check of each step on the disk read just
/// before it, the stop at the first failure, and the actions greyed out with PartitionOps' own reasons. No disk is read or changed.</summary>
public class PendingChangesTests
{
    const long GB = 1L << 30, MB = 1L << 20;

    /// <summary>Disk 1 (100 GB, GPT): E: 10 GB, F: 20 GB, 30 GB unallocated, G: 30 GB, ~10 GB unallocated. Disk 2 (50 GB): H: 10 GB, the rest unallocated.</summary>
    static List<DiskInfo> Disks() =>
    [
        new()
        {
            Number = 1, FriendlyName = "SATA", UniqueId = "U1", SerialNumber = "S1", Size = 100 * GB, LargestFreeExtent = 30 * GB, PartitionStyle = "GPT", BusType = "SATA",
            Partitions =
            {
                Part(1, 1, MB, 10 * GB, 'E', "A"),
                Part(1, 2, MB + 10 * GB, 20 * GB, 'F', "B"),
                Part(1, 3, MB + 60 * GB, 30 * GB, 'G', "C"),
            },
        },
        new()
        {
            Number = 2, FriendlyName = "USB", UniqueId = "U2", SerialNumber = "S2", Size = 50 * GB, LargestFreeExtent = 40 * GB - 2 * MB, PartitionStyle = "GPT", BusType = "SATA",
            Partitions = { Part(2, 1, MB, 10 * GB, 'H', "D") },
        },
    ];

    static PartitionInfo Part(int disk, int n, long offset, long size, char letter, string label) => new()
    {
        DiskNumber = disk, PartitionNumber = n, Offset = offset, Size = size, Type = "Basic", GptType = PartitionInfo.BasicDataGuid, DriveLetter = letter,
        FileSystem = "NTFS", Label = label, SizeRemaining = size / 2, BitLocker = BitLockerState.Off,
    };

    static List<DiskInfo> Copy(List<DiskInfo> disks) => JsonSerializer.Deserialize<List<DiskInfo>>(JsonSerializer.Serialize(disks))!;

    static PendingChanges Pending(List<DiskInfo>? disks = null) { var p = new PendingChanges(); p.Reset(disks ?? Disks()); return p; }

    static PartitionOp Delete(int disk, int n) => new() { Kind = PartitionOpKind.Delete, Disk = disk, Partition = n };
    static PartitionOp Format(int disk, int n, string fs = "exFAT") => new() { Kind = PartitionOpKind.Format, Disk = disk, Partition = n, FileSystem = fs };
    static PartitionOp Label(int disk, int n, string label) => new() { Kind = PartitionOpKind.SetLabel, Disk = disk, Partition = n, Label = label };
    static PartitionOp Resize(int disk, int n, long size) => new() { Kind = PartitionOpKind.Resize, Disk = disk, Partition = n, Size = size };
    static PartitionOp Create(int disk, long? size = null) => new() { Kind = PartitionOpKind.Create, Disk = disk, Size = size, FileSystem = "NTFS" };

    static void Added(PendingChanges p, PartitionOp op, bool advanced = false) => Assert.Null(p.Add(op, advanced, 'C'));

    // ---------- Order, Undo, the disk shown after each step ----------

    [Fact]
    public void Steps_keep_their_order_and_Undo_removes_only_the_last()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(2, 1));
        Added(p, Label(1, 3, "Data"));
        Assert.Equal(new[] { "Delete E: (disk 1, partition 1)", "Format H: → exFAT (disk 2, partition 1)", "Rename G: → \"Data\" (disk 1, partition 3)" }, p.Steps.Select(s => s.Title));
        Assert.Equal(new[] { true, true, false }, p.Steps.Select(s => s.FirstOnDisk));

        Assert.True(p.Undo());
        Assert.Equal(new[] { PartitionOpKind.Delete, PartitionOpKind.Format }, p.Steps.Select(s => s.Op.Kind));
        Assert.Equal("C", p.Predicted.Single(d => d.Number == 1).Partitions.Single(x => x.PartitionNumber == 3).Label); // the rename is gone from the prediction too
        Assert.True(p.Undo());
        Assert.True(p.Undo());
        Assert.False(p.Undo());
        Assert.Same(p.Read[0], p.Predicted[0]); // nothing pending: the disks as read
    }

    [Fact]
    public void Each_step_is_planned_on_the_disk_the_steps_before_it_leave_and_the_page_shows_the_last()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        var d = p.Predicted[0];
        Assert.Equal(new[] { 2, 3 }, d.Partitions.Select(x => x.PartitionNumber));
        Assert.Equal(30 * GB, d.LargestFreeExtent);

        Added(p, Resize(1, 2, 25 * GB)); // extended into the unallocated space after it
        d = p.Predicted[0];
        Assert.Equal(25 * GB, d.Partitions[0].Size);
        Assert.Equal(25 * GB, d.LargestFreeExtent);
        Assert.Equal(new[] { (MB, 10 * GB), (MB + 35 * GB, 25 * GB), (MB + 90 * GB, 10 * GB - 2 * MB) }, PendingChanges.Gaps(d));

        Added(p, Format(1, 3));
        d = p.Predicted[0];
        Assert.Equal("exFAT", d.Partitions[1].FileSystem);
        Assert.Equal(d.Partitions[1].Size, d.Partitions[1].SizeRemaining);

        Added(p, Create(1, 5 * GB));
        d = p.Predicted[0];
        var made = d.Partitions.Single(x => x.Planned);
        Assert.Equal((4, MB + 35 * GB, 5 * GB), (made.PartitionNumber, made.Offset, made.Size)); // at the start of the largest unallocated stretch
        Assert.Equal(20 * GB, d.LargestFreeExtent);
        Assert.DoesNotContain(p.Read[0].Partitions, x => x.Planned); // the disk as read is never touched

        // Each step's disk is the one the step before it left; its plan is drawn on that disk.
        for (var i = 1; i < p.Steps.Count; i++) Assert.Same(p.Steps[i - 1].After, p.Steps[i].Before);
        Assert.Same(p.Read[0], p.Steps[0].Before);
        Assert.Contains("25.0 GB", string.Join(" ", p.Steps[1].Plan));
        Assert.Same(p.Read[1], p.Predicted[1]); // a disk with nothing pending is shown as read
    }

    [Fact]
    public void Clear_Initialize_and_Convert_are_predicted_nothing_follows_Initialize_or_Convert_and_the_letter_and_label_change_in_place()
    {
        var p = Pending();
        Added(p, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 2, Partition = 1, Letter = 'K' });
        Assert.Equal('K', p.Predicted[1].Partitions[0].DriveLetter);
        Added(p, new PartitionOp { Kind = PartitionOpKind.SetLetter, Disk = 2, Partition = 1 });
        Assert.Null(p.Predicted[1].Partitions[0].DriveLetter);
        Added(p, new PartitionOp { Kind = PartitionOpKind.Clear, Disk = 2 });
        Assert.Equal(("RAW", 0, 0L), (p.Predicted[1].PartitionStyle, p.Predicted[1].Partitions.Count, p.Predicted[1].LargestFreeExtent));
        Added(p, new PartitionOp { Kind = PartitionOpKind.Initialize, Disk = 2, Style = "MBR" });
        Assert.Equal(("MBR", 50 * GB - 2 * MB), (p.Predicted[1].PartitionStyle, p.Predicted[1].LargestFreeExtent));
        // Windows may add its own reserved partition when it initializes or converts (GPT did, in the VM): one per disk, the next one after Apply
        Assert.Equal(Txt.PartsPendingAfterStyle(2), p.Add(new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = 2 }, false, 'C'));
        Assert.Equal(Txt.PartsPendingAfterStyle(2), p.Blocked(2));
        Assert.Null(p.Blocked(1));
        Added(p, Delete(1, 1)); // another disk isn't held up

        var q = Pending();
        Added(q, Delete(2, 1));
        Assert.Null(q.Blocked(2));
        Added(q, new PartitionOp { Kind = PartitionOpKind.ConvertStyle, Disk = 2, Style = "MBR" });
        Assert.Equal("MBR", q.Predicted[1].PartitionStyle);
        Assert.Equal(Txt.PartsPendingAfterStyle(2), q.Add(Create(2), false, 'C'));
        Assert.True(q.Undo());
        Assert.Null(q.Blocked(2));
        Added(q, new PartitionOp { Kind = PartitionOpKind.CreateEsp, Disk = 2 });
        var esp = Assert.Single(q.Predicted[1].Partitions);
        Assert.True(esp.IsEsp && esp.Planned);
        Assert.Equal((MB, PartitionOps.EspSize, "FAT32"), (esp.Offset, esp.Size, esp.FileSystem));
    }

    // ---------- What can't be added, and why ----------

    [Fact]
    public void A_step_is_refused_with_PartitionOps_reason_on_the_disk_as_the_list_leaves_it()
    {
        var p = Pending();
        Added(p, Delete(1, 2));
        Assert.Equal(Txt.PartsNoSuchPartition(1, 2), p.Add(Format(1, 2), false, 'C')); // deleted by the step before
        Added(p, Create(1, 5 * GB));
        var made = p.Predicted[0].Partitions.Single(x => x.Planned);
        Assert.Equal(Txt.PartsRefusePlanned, p.Add(Format(1, made.PartitionNumber), false, 'C')); // Windows numbers it only when it is made
        Assert.Equal(Txt.PartsRefusePlanned, PartitionOps.ActionRefusal(p.Predicted[0], PartitionOpKind.Delete, made, false, 'C'));
        Assert.Equal(Txt.PartsNoSuchDisk(7), p.Add(Delete(7, 1), false, 'C'));
        Assert.Contains("Invalid", p.Add(new PartitionOp { Kind = PartitionOpKind.Delete, Disk = 1 }, false, 'C')); // the shape is checked
        Assert.Equal(2, p.Steps.Count);

        // The Windows disk: refused without advanced mode, like a single change.
        var windows = Disks(); windows[0].Partitions[0].DriveLetter = 'C';
        var w = Pending(windows);
        Assert.Equal(Txt.PartsRefuseWindowsDisk, w.Add(Format(1, 2), false, 'C'));
        Assert.Equal(Txt.PartsRefuseWindowsPartition, w.Add(Delete(1, 1), true, 'C'));
        Added(w, Format(1, 2), advanced: true);
    }

    [Fact]
    public void The_list_survives_a_new_read_only_when_its_disks_read_as_they_did()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(1, 2));
        Assert.True(p.Reset(Disks()));
        Assert.Equal(2, p.Steps.Count);
        Assert.Null(p.Predicted[0].Partitions.FirstOrDefault(x => x.PartitionNumber == 1));

        var other = Disks(); other[1].Partitions[0].Size -= MB; // a disk the list doesn't change: kept
        Assert.True(p.Reset(other));
        var changed = Disks(); changed[0].Partitions[2].DriveLetter = 'Z';
        Assert.False(p.Reset(changed));
        Assert.Empty(p.Steps);
        Assert.Same(changed[0], p.Predicted[0]);
    }

    // ---------- Apply: in order, each step checked on a fresh read, stop at the first failure ----------

    /// <summary>The disks as Windows has them: each read is a copy; each change is made as Windows would (or as the test says).</summary>
    sealed class FakeWindows(List<DiskInfo> disks)
    {
        public List<DiskInfo> Now = disks;
        public readonly List<string> Calls = new();
        public readonly List<PartitionJob> Jobs = new();
        public Func<PartitionJob, PartitionResult?>? Answer;

        public Task<List<DiskInfo>> Read() { Calls.Add("read"); return Task.FromResult(Copy(Now)); }

        public Task<PartitionResult> Apply(PartitionJob job)
        {
            Calls.Add($"apply {job.Op.Kind} {job.Op.Disk}:{job.Op.Partition}");
            Jobs.Add(job);
            if (Answer?.Invoke(job) is { } r) return Task.FromResult(r);
            var disk = Now.Single(d => d.Number == job.Op.Disk);
            Assert.Equal(disk.Fingerprint, job.Fingerprint); // what the elevated side checks first
            Now[Now.IndexOf(disk)] = PendingChanges.Predict(disk, job.Op);
            foreach (var p in Now.SelectMany(d => d.Partitions)) p.Planned = false;
            return Task.FromResult(new PartitionResult { RunId = job.RunId, Ok = true });
        }

        public Task<PendingRun> Run(PendingChanges p, bool advanced = false) =>
            PendingChanges.ApplyAsync(p.Steps, advanced, 'C', d => d.ConfirmationText, Read, Apply);
    }

    [Fact]
    public async Task Apply_runs_the_steps_in_order_reading_the_disks_before_each_one()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(2, 1));
        Added(p, Format(1, 3, "NTFS"));
        var win = new FakeWindows(Disks());
        var run = await win.Run(p);
        Assert.True(run.Ok);
        Assert.Equal(new[] { "read", "apply Delete 1:1", "read", "apply Format 2:1", "read", "apply Format 1:3" }, win.Calls);
        Assert.Equal(p.Steps, run.Done);
        Assert.Empty(run.NotRun);
        Assert.All(win.Jobs, j => Assert.True(Guid.TryParse(j.RunId, out _)));
        Assert.Equal(new[] { "DISK 1 100.0 GB", "DISK 2 50.0 GB", "DISK 1 100.0 GB" }, win.Jobs.Select(j => j.Typed));
        Assert.Equal(new[] { 2, 3 }, win.Now[0].Partitions.Select(x => x.PartitionNumber));
    }

    /// <summary>What Windows did in the test VM on an MBR disk: formatting sets the partition's type id from the file system
    /// (NTFS 0x07 → FAT32 0x0C "FAT32 XINT13", FAT32 → NTFS 0x07 "IFS", NTFS → exFAT stays 0x07). A rename after the format, in the same
    /// list, still runs; had Windows chosen another type id than the plan expects, it wouldn't.</summary>
    [Theory]
    [InlineData("NTFS", 0x07, "IFS", "FAT32", 0x0C, "FAT32 XINT13")]
    [InlineData("FAT32", 0x0C, "FAT32 XINT13", "NTFS", 0x07, "IFS")]
    [InlineData("NTFS", 0x07, "IFS", "exFAT", 0x07, "IFS")]
    [InlineData("NTFS", 0x27, "Recovery", "FAT32", 0x27, "Recovery")] // not a FAT/NTFS id: the plan keeps it (not seen in the VM)
    public async Task On_an_MBR_disk_a_format_then_a_rename_run_together(string fs, int id, string type, string toFs, int toId, string toType)
    {
        var disks = Disks();
        var stick = disks[1];
        stick.PartitionStyle = "MBR";
        (stick.Partitions[0].GptType, stick.Partitions[0].MbrType, stick.Partitions[0].Type, stick.Partitions[0].FileSystem) = (null, id, type, fs);
        var p = Pending(disks);
        Added(p, Format(2, 1, toFs));
        Added(p, Label(2, 1, "X"));

        Task<PendingRun> Run(int windowsId)
        {
            var win = new FakeWindows(Copy(disks));
            win.Answer = j =>
            {
                if (j.Op.Kind != PartitionOpKind.Format) return null;
                var x = win.Now[1].Partitions[0];
                (x.FileSystem, x.Label, x.MbrType, x.Type) = (j.Op.FileSystem, j.Op.Label ?? "", windowsId, toType);
                return new PartitionResult { RunId = j.RunId, Ok = true };
            };
            return win.Run(p);
        }

        var run = await Run(toId);
        Assert.True(run.Ok, run.Error);
        Assert.Equal((toId, toType), (p.Predicted[1].Partitions[0].MbrType, p.Predicted[1].Partitions[0].Type));
        var other = await Run(0x0B); // FAT32 without LBA: same name in this fake, another id
        Assert.Equal((Txt.PartsPendingDiskChanged(2), 1), (other.Error, other.Done.Count));
    }

    [Fact]
    public async Task Apply_stops_at_the_first_failure_and_says_what_ran_and_what_did_not()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(2, 1));
        Added(p, Label(1, 3, "X"));
        var win = new FakeWindows(Disks()) { Answer = j => j.Op.Kind == PartitionOpKind.Format ? new PartitionResult { RunId = j.RunId, Error = "Access is denied." } : null };
        var run = await win.Run(p);
        Assert.False(run.Ok);
        Assert.Same(p.Steps[1], run.Failed);
        Assert.Equal("Access is denied.", run.Error);
        Assert.Equal(new[] { p.Steps[0] }, run.Done);
        Assert.Equal(new[] { p.Steps[2] }, run.NotRun);
        Assert.DoesNotContain(win.Calls, c => c.StartsWith("apply SetLabel"));
        Assert.Equal(new[] { "read", "apply Delete 1:1", "read", "apply Format 2:1" }, win.Calls);

        // A step that throws (the elevated runner, a read) stops the run the same way.
        var thrown = new FakeWindows(Disks()) { Answer = j => throw new InvalidOperationException("The elevated process didn't start.") };
        var run2 = await thrown.Run(p);
        Assert.Equal(("The elevated process didn't start.", 0, 2), (run2.Error, run2.Done.Count, run2.NotRun.Count));
    }

    [Fact]
    public async Task Each_step_is_checked_again_against_the_disk_read_just_before_it()
    {
        // The disk changed after the list was made: its first step doesn't run, nor anything after it.
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(1, 2));
        var changed = Disks(); changed[0].Partitions[2].DriveLetter = 'Z';
        var win = new FakeWindows(changed);
        var run = await win.Run(p);
        Assert.Equal((Txt.PartsPendingDiskChanged(1), 0, 1), (run.Error, run.Done.Count, run.NotRun.Count));
        Assert.Equal(new[] { "read" }, win.Calls);

        // A step before left the disk not as predicted (it "succeeded" but changed nothing): the next step on it doesn't run.
        var lied = new FakeWindows(Disks()) { Answer = j => new PartitionResult { RunId = j.RunId, Ok = true } };
        run = await lied.Run(p);
        Assert.Equal((Txt.PartsPendingDiskChanged(1), 1), (run.Error, run.Done.Count));
        Assert.Single(lied.Jobs);

        // Between two steps another program re-lettered, formatted or retyped a partition the list keeps: the next step doesn't run.
        foreach (var outside in new Action<PartitionInfo>[] { x => x.DriveLetter = 'Z', x => x.FileSystem = "FAT32", x => x.Type = "Recovery",
                     x => x.GptType = "{0FC63DAF-8483-4772-8E79-3D69D8477DE4}" }) // a foreign GUID: Get-Partition still says "Unknown"
        {
            var meddled = new FakeWindows(Disks());
            meddled.Answer = j =>
            {
                if (j.Op.Kind != PartitionOpKind.Delete) return null;
                var d = meddled.Now[0];
                d.Partitions.RemoveAt(0);
                outside(d.Partitions.Single(x => x.PartitionNumber == 3));
                return new PartitionResult { RunId = j.RunId, Ok = true };
            };
            run = await meddled.Run(p);
            Assert.Equal((Txt.PartsPendingDiskChanged(1), 1), (run.Error, run.Done.Count));
        }

        // Another disk now answers to the number.
        var swapped = Disks(); swapped[0].UniqueId = "U9";
        run = await new FakeWindows(swapped).Run(p);
        Assert.Equal(Txt.PartsPendingNotThatDisk(1), run.Error);

        // The switch as it is at Apply: a step added in advanced mode on the Windows disk is refused once it is off.
        var windows = Disks(); windows[0].Partitions[0].DriveLetter = 'C';
        var w = Pending(windows);
        Added(w, Format(1, 2), advanced: true);
        Assert.Equal(Txt.PartsRefuseWindowsDisk, (await new FakeWindows(Copy(windows)).Run(w, advanced: false)).Error);
        Assert.True((await new FakeWindows(Copy(windows)).Run(w, advanced: true)).Ok);
    }

    [Fact]
    public async Task A_step_finds_its_partition_by_its_place_when_Windows_numbered_it_again()
    {
        var p = Pending();
        Added(p, Delete(1, 1));
        Added(p, Format(1, 3));
        // This Windows renumbers the partitions after a delete: G: (was 3) is partition 2 now.
        var win = new FakeWindows(Disks());
        win.Answer = j =>
        {
            if (j.Op.Kind != PartitionOpKind.Delete) return null;
            var d = win.Now[0];
            d.Partitions.RemoveAt(0);
            for (var i = 0; i < d.Partitions.Count; i++) d.Partitions[i].PartitionNumber = i + 1;
            return new PartitionResult { RunId = j.RunId, Ok = true };
        };
        Assert.True((await win.Run(p)).Ok);
        Assert.Equal(2, win.Jobs[1].Op.Partition);
        Assert.Equal("exFAT", win.Now[0].Partitions[1].FileSystem);

        // The partition isn't at its place any more (shrunk by someone else in between): refused.
        var step = p.Steps[1];
        var moved = Copy([p.Steps[0].After]).Single(); moved.Partitions.Single(x => x.Offset == step.TargetOffset).Size -= MB;
        Assert.Equal(((PartitionOp?)null, Txt.PartsPendingDiskChanged(1)), PendingChanges.Resolve(step, moved, false, 'C'));
        var resolved = PendingChanges.Resolve(step, Copy([p.Steps[0].After]).Single(), false, 'C');
        Assert.Equal((3, (string?)null), (resolved.Op!.Partition, resolved.Why));
    }

    [Fact]
    public async Task A_step_after_a_creation_accepts_where_Windows_put_the_new_partition()
    {
        var p = Pending();
        Added(p, Create(1, 5 * GB));
        Added(p, Format(1, 3));
        // Windows put the new partition at the end of the free stretch, not where the page drew it, and numbered it 9.
        var win = new FakeWindows(Disks());
        win.Answer = j =>
        {
            if (j.Op.Kind != PartitionOpKind.Create) return null;
            win.Now[0].Partitions.Insert(2, Part(1, 9, MB + 55 * GB, 5 * GB, 'K', ""));
            return new PartitionResult { RunId = j.RunId, Ok = true };
        };
        Assert.True((await win.Run(p)).Ok);
        Assert.Equal(3, win.Jobs[1].Op.Partition);

        // But not a disk with another partition count than predicted.
        var two = new FakeWindows(Disks());
        two.Answer = j =>
        {
            if (j.Op.Kind != PartitionOpKind.Create) return null;
            two.Now[0].Partitions.Insert(2, Part(1, 9, MB + 55 * GB, 5 * GB, 'K', ""));
            two.Now[0].Partitions.Insert(2, Part(1, 8, MB + 40 * GB, 5 * GB, 'L', ""));
            return new PartitionResult { RunId = j.RunId, Ok = true };
        };
        Assert.Equal(Txt.PartsPendingDiskChanged(1), (await two.Run(p)).Error);
    }

    // ---------- Greyed-out actions: PartitionOps' own reasons ----------

    /// <summary>A disk of each kind the rules tell apart.</summary>
    static IEnumerable<DiskInfo> Kinds()
    {
        var plain = Disks()[0];
        yield return plain;
        var windows = Disks()[0]; windows.Partitions[0].DriveLetter = 'C'; yield return windows;
        var esp = Disks()[0]; esp.Partitions[0].GptType = PartitionInfo.EspGuid; esp.Partitions[0].IsSystem = true; esp.Partitions[0].FileSystem = "FAT32"; yield return esp;
        var raw = Disks()[1]; raw.PartitionStyle = "RAW"; raw.Partitions.Clear(); raw.LargestFreeExtent = 0; yield return raw;
        var empty = Disks()[1]; empty.Partitions.Clear(); yield return empty;
        var mbr = Disks()[1]; mbr.PartitionStyle = "MBR"; yield return mbr;
        var full = Disks()[1]; full.LargestFreeExtent = 0; yield return full;
        var kos = Disks()[0]; kos.NoVolumeSnapshotFilter = true; yield return kos;
        var odd = Disks()[0]; odd.Partitions[1].FileSystem = "FAT32"; odd.Partitions[2].FileSystem = null; yield return odd;
        var bitlocker = Disks()[0]; bitlocker.Partitions[1].BitLocker = BitLockerState.Encrypted; yield return bitlocker;
    }

    /// <summary>Requests of a kind with different form values: what the page could send once the action is chosen.</summary>
    static IEnumerable<PartitionOp> Variants(PartitionOpKind kind, int disk, int? partition)
    {
        foreach (var size in new long?[] { null, MB, 5 * GB, 500 * GB })
        foreach (var fs in new string?[] { null, "NTFS", "FAT32" })
        foreach (var style in new[] { "GPT", "MBR" })
            yield return new PartitionOp { Kind = kind, Disk = disk, Partition = partition, Size = size, FileSystem = fs, Style = style, Label = "L", Letter = 'K' };
    }

    [Fact]
    public void An_action_greyed_out_is_refused_whatever_its_form_holds_with_the_same_reason()
    {
        var greyed = 0;
        foreach (var disk in Kinds())
        foreach (var advanced in new[] { false, true })
        foreach (var kind in Enum.GetValues<PartitionOpKind>())
        foreach (var part in disk.Partitions.Cast<PartitionInfo?>().Prepend(null))
        {
            if (PartitionOps.ActionRefusal(disk, kind, part, advanced, 'C') is not { } why) continue;
            greyed++;
            foreach (var op in Variants(kind, disk.Number, part?.PartitionNumber))
                Assert.Equal(why, PartitionOps.Refusal(disk, op, advanced, 'C'));
        }
        Assert.True(greyed > 50, $"only {greyed} greyed-out cases were tried");
    }

    [Fact]
    public void What_is_greyed_out_and_why()
    {
        string? Why(DiskInfo d, PartitionOpKind k, int? n, bool advanced = false) => PartitionOps.ActionRefusal(d, k, n is { } x ? d.Partitions.Single(p => p.PartitionNumber == x) : null, advanced, 'C');
        var kinds = Kinds().ToList();
        var (plain, windows, esp, raw, empty, mbr, full, kos, odd) = (kinds[0], kinds[1], kinds[2], kinds[3], kinds[4], kinds[5], kinds[6], kinds[7], kinds[8]);

        Assert.All(new[] { PartitionOpKind.Delete, PartitionOpKind.Format, PartitionOpKind.Resize, PartitionOpKind.SetLetter, PartitionOpKind.SetLabel }, k => Assert.Null(Why(plain, k, 2)));
        Assert.Equal(Txt.PartsRefuseWindowsDisk, Why(windows, PartitionOpKind.SetLabel, 2));        // the Windows disk, outside advanced mode
        Assert.Null(Why(windows, PartitionOpKind.SetLabel, 2, advanced: true));
        Assert.Equal(Txt.PartsRefuseWindowsPartition, Why(windows, PartitionOpKind.Delete, 1, advanced: true));
        Assert.Equal(Txt.PartsRefuseWindowsLetter, Why(windows, PartitionOpKind.SetLetter, 1, advanced: true));
        Assert.Equal(Txt.PartsRefuseClearWindows, Why(windows, PartitionOpKind.Clear, null, advanced: true));
        Assert.Equal(Txt.PartsRefuseWindowsDisk, Why(esp, PartitionOpKind.Delete, 1));             // the EFI partition outside advanced mode
        Assert.Equal(Txt.PartsRefuseWindowsPartition, Why(esp, PartitionOpKind.Format, 1, advanced: true));
        Assert.Equal(Txt.PartsRefuseNotInitialized, Why(raw, PartitionOpKind.Create, null));
        Assert.Null(Why(raw, PartitionOpKind.Initialize, null));
        Assert.Equal(Txt.PartsRefuseInitialized, Why(plain, PartitionOpKind.Initialize, null));
        Assert.Equal(Txt.PartsRefuseConvertNotEmpty, Why(plain, PartitionOpKind.ConvertStyle, null));
        Assert.Null(Why(empty, PartitionOpKind.ConvertStyle, null)); // the style asked for decides: the form's refusal
        Assert.Equal(Txt.PartsRefuseEspNeedsGpt, Why(mbr, PartitionOpKind.CreateEsp, null));
        Assert.Equal(Txt.PartsRefuseNoSpace(DiskInfo.SizeText(0)), Why(full, PartitionOpKind.Create, null));
        Assert.Equal(Txt.PartsRefuseResizeKosImage, Why(kos, PartitionOpKind.Resize, 2));
        Assert.Equal(Txt.PartsRefuseResizeNotNtfs("FAT32"), Why(odd, PartitionOpKind.Resize, 2));
        Assert.Equal(Txt.PartsRefuseNoFileSystem, Why(odd, PartitionOpKind.SetLabel, 3));
        Assert.Equal(Txt.PartsRefuseBitLocker, Why(kinds[9], PartitionOpKind.Create, null, advanced: true));
        Assert.Equal(Txt.PartsSelectPartition, Why(plain, PartitionOpKind.Delete, null));
    }
}
