using KosToolbox.Core.Partitions;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Partitions page with a fake host: nothing reads or changes a real disk.</summary>
[Collection("AppPaths.DataRoot")] // it shows toasts: run alone, so they never reach another class's toast observer (AudioPageTests counts its own)
public sealed class PartitionsPageTests
{
    const long GB = 1L << 30, MB = 1L << 20;

    /// <summary>The disks as Windows has them: each read is a copy; a change is made as Windows would (or fails when <see cref="Fail"/> says so).</summary>
    sealed class FakeHost : IPartitionHost
    {
        public int Reads;
        public List<DiskInfo> Now = Disks();
        public List<PartitionJob> Applied { get; } = new();
        public List<InstallJob> Installs { get; } = new();
        public Func<PartitionJob, string?>? Fail;
        /// <summary>Holds every change until the test opens it: Apply is still running.</summary>
        public TaskCompletionSource? Gate;
        public Task<List<DiskInfo>> ReadAsync() { Reads++; return Task.FromResult(System.Text.Json.JsonSerializer.Deserialize<List<DiskInfo>>(System.Text.Json.JsonSerializer.Serialize(Now))!); }
        public async Task<PartitionResult> ApplyAsync(PartitionJob job)
        {
            Applied.Add(job);
            if (Gate is { } gate) await gate.Task;
            if (Fail?.Invoke(job) is { } why) return new PartitionResult { RunId = job.RunId, Error = why };
            var disk = Now.Single(d => d.Number == job.Op.Disk);
            Assert.Equal(disk.Fingerprint, job.Fingerprint);           // the elevated side's own checks
            Assert.Equal(disk.ConfirmationText, job.Typed, ignoreCase: true);
            Now[Now.IndexOf(disk)] = PendingChanges.Predict(disk, job.Op);
            foreach (var p in Now.SelectMany(d => d.Partitions)) p.Planned = false;
            return new PartitionResult { RunId = job.RunId, Ok = true };
        }
        public Task<PartitionResult> InstallAsync(InstallJob job) { Installs.Add(job); return Task.FromResult(new PartitionResult { RunId = job.RunId, Ok = true }); }
        public bool StorageOff { get; set; }
        public bool Enables { get; set; } = true;
        public int EnableCalls;
        public bool StorageApiOff() => StorageOff;
        public Task<bool> EnableStorageApiAsync() { EnableCalls++; return Task.FromResult(Enables); }
    }

    static char Sys => DiskLayout.SystemDrive ?? 'C';

    /// <summary>Disk 0: the one Windows runs from (its C: is the system drive). Disk 1: a data disk with Q: and free space.</summary>
    static List<DiskInfo> Disks() => new()
    {
        new DiskInfo { Number = 0, FriendlyName = "NVMe", UniqueId = "A", Size = 256 * GB, PartitionStyle = "GPT", BusType = "NVMe", IsSystem = true, IsBoot = true,
            Partitions = { new PartitionInfo { DiskNumber = 0, PartitionNumber = 1, Offset = 1 << 20, Size = 260 << 20, Type = "System", GptType = PartitionInfo.EspGuid, IsSystem = true, FileSystem = "FAT32", BitLocker = BitLockerState.Off },
                           new PartitionInfo { DiskNumber = 0, PartitionNumber = 3, Offset = 300 << 20, Size = 200 * GB, Type = "Basic", IsBoot = true, DriveLetter = Sys, FileSystem = "NTFS", SizeRemaining = 15 * GB, BitLocker = BitLockerState.Off } } },
        new DiskInfo { Number = 1, FriendlyName = "SATA", UniqueId = "B", Size = 1000 * GB, LargestFreeExtent = 500 * GB, PartitionStyle = "GPT", BusType = "SATA",
            Partitions = { new PartitionInfo { DiskNumber = 1, PartitionNumber = 2, Offset = 128 << 20, Size = 400 * GB, Type = "Basic", GptType = PartitionInfo.BasicDataGuid, DriveLetter = 'Q', FileSystem = "NTFS", Label = "Games", SizeRemaining = 300 * GB, BitLocker = BitLockerState.Off },
                           new PartitionInfo { DiskNumber = 1, PartitionNumber = 3, Offset = 401 * GB, Size = 300 << 20, Type = "System", GptType = PartitionInfo.EspGuid, FileSystem = "FAT32", BitLocker = BitLockerState.Off } } },
    };

    static async Task<(PartitionsPageViewModel Page, FakeHost Host)> Page()
    {
        var host = new FakeHost();
        var page = new PartitionsPageViewModel(host);
        await page.RefreshAsync();
        return (page, host);
    }

    static string[] Keys(IEnumerable<PartsAction> actions) => actions.Select(a => a.Op.Key).ToArray();
    static PartsAction Action(PartitionsPageViewModel page, string key) => page.Actions.Single(a => a.Op.Key == key);
    static void Choose(PartitionsPageViewModel page, string key) => page.ChooseCommand.Execute(Action(page, key));
    static MapPart Q(PartitionsPageViewModel page) => page.Disks[1].Map[1];

    /// <summary>Types every disk the pending list changes: Apply is one click away.</summary>
    static void TypeAll(PartitionsPageViewModel page) { foreach (var c in page.Confirms) c.Typed = c.Disk.ConfirmationText; }

    /// <summary>What the pending bar's Apply runs, awaited.</summary>
    static async Task Apply(PartitionsPageViewModel page)
    {
        Assert.True(page.PendingBar!.ApplyCommand.CanExecute(null));
        await page.ApplyAsync();
    }

    [Fact]
    public async Task TheDataDiskIsSelectedFirst_NotTheWindowsOne()
    {
        var (page, _) = await Page();
        Assert.Equal(2, page.Disks.Count);
        Assert.Equal(1, page.SelectedDisk!.Disk.Number);
        Assert.Same(page.Disks[1], page.Selected);
        Assert.Equal(2, page.Partitions.Count);
        Assert.Equal(3, page.BootPartition!.Partition.PartitionNumber); // its EFI partition
    }

    // ---------- The table ----------

    [Fact]
    public async Task The_table_is_every_disk_with_its_partitions_and_unallocated_space_in_disk_order()
    {
        var (page, _) = await Page();
        Assert.Equal(new[] { "Disk 0 · NVMe", "—", $"{Sys}:", "Disk 1 · SATA", Txt.PartsUnallocated, "Q: Games", Txt.PartsUnallocated, "— ", Txt.PartsUnallocated }
            .Select(s => s.TrimEnd()), page.Rows.Select(r => r.Name));
        Assert.Equal(new[] { true, false, false, true, false, false, false, false, false }, page.Rows.Select(r => r.IsHeader));
        Assert.Equal(new[] { "", "FAT32", "NTFS", "", "", "NTFS", "", "FAT32", "" }, page.Rows.Select(r => r.FileSystem));
        Assert.Equal(new[] { "256.0 GB", "260 MB", "200.0 GB", "1000.0 GB", "127 MB", "400.0 GB", "896 MB", "300 MB", $"{DiskInfo.SizeText(1000 * GB - (401 * GB + (300L << 20)))}" },
            page.Rows.Select(r => r.Capacity));
        Assert.Equal("GPT, NVMe, Windows", page.Rows[0].Info);
        Assert.Equal($"{Txt.PartsInfoEsp}, {Txt.PartsInfoSystem}", page.Rows[1].Info);
        Assert.Equal($"{Txt.PartsInfoData}, {Txt.PartsInfoBoot}, {Txt.PartsAlmostFull}", page.Rows[2].Info); // 185 of 200 GB used
        Assert.Equal(Txt.PartsUnallocated, page.Rows[4].Info);
        Assert.Equal(Txt.PartsInfoData, page.Rows[5].Info);

        // The usage bar: used against the size; none without a volume to measure; the strongest shade from 90 % on.
        Assert.Equal(0.925, page.Rows[2].Used!.Value, 3);
        Assert.True(page.Rows[2].AlmostFull);
        Assert.Equal(0.25, page.Rows[5].Used!.Value, 3);
        Assert.False(page.Rows[5].AlmostFull);
        Assert.Null(page.Rows[1].Used); // no free space read
        Assert.False(page.Rows[4].HasBar || page.Rows[0].HasBar);
        Assert.Equal(Txt.PartsUsedOf("100.0 GB", "400.0 GB"), Q(page).UsedText);
        Assert.Equal($"Q: Games (NTFS)", Q(page).MapTitle);
        Assert.Equal(Txt.PartsUnallocated, page.Disks[1].Map[0].MapTitle);
    }

    [Fact]
    public void Each_kind_of_partition_says_what_it_is()
    {
        PartitionInfo P(string type, string? gpt = null, int? mbr = null) => new() { DiskNumber = 4, PartitionNumber = 1, Offset = MB, Size = GB, Type = type, GptType = gpt, MbrType = mbr };
        string Info(PartitionInfo p) => MapPart.Of(new DiskInfo { Number = 4, Size = 2 * GB, Partitions = { p } }, [new PartitionRow(p)]).Single().Info;
        Assert.Equal(Txt.PartsInfoReserved, Info(P("Reserved", PartitionInfo.MsrGuid)));
        Assert.Equal(Txt.PartsInfoRecovery, Info(P("Recovery", "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}")));
        Assert.Equal(Txt.PartsInfoRecovery, Info(P("Unknown", mbr: 0x27)));
        Assert.Equal(Txt.PartsInfoData, Info(P("IFS", mbr: 7)));
        var active = P("IFS", mbr: 7); active.IsActive = true; active.BitLocker = BitLockerState.Encrypted;
        Assert.Equal($"{Txt.PartsInfoData}, {Txt.PartsInfoActive}, BitLocker", Info(active));
    }

    // ---------- The map and the selection ----------

    [Fact]
    public async Task The_map_is_each_disk_s_partitions_and_free_space_in_the_order_they_lie_on_it()
    {
        var (page, _) = await Page();
        var map = page.Disks[1].Map;
        Assert.Equal(new[] { true, false, true, false, true }, map.Select(m => m.IsFree));
        Assert.Equal(new int?[] { null, 2, null, 3, null }, map.Select(m => (int?)m.Row?.Partition.PartitionNumber));
        Assert.Equal(127L << 20, map[0].Size);                        // from the first megabyte to the first partition
        Assert.Equal(400 * GB, map[1].Size);
        Assert.Equal(1000 * GB - (401 * GB + (300L << 20)), map[4].Size); // from the last partition to the end of the disk
        Assert.Equal(map[1].Size, map[1].Weight);
        Assert.Equal(Txt.PartsFreeSpace, map[0].Title);
        Assert.Equal(DiskInfo.SizeText(127L << 20), map[0].Details);
        Assert.Equal("2  Q:  Games", map[1].Row!.Title);
        Assert.Equal("3  System", map[3].Row!.Title); // no letter, no label: no hole where they would be
        Assert.Equal($"{map[1].Name}, {map[1].Capacity}, {map[1].Info}", map[1].ToString());
        Assert.Equal(("Disk 1", "GPT · 1000.0 GB"), (page.Disks[1].MapName, page.Disks[1].MapDetails));
        // The table is the map's pieces under each disk: the same objects.
        Assert.Equal(page.Disks.SelectMany(d => new PartsItem[] { d }.Concat(d.Map)), page.Rows);

        // The Windows disk reports no free block: no free piece is drawn, though its partitions leave a gap (a Create there would be refused).
        Assert.Equal(new[] { false, false }, page.Disks[0].Map.Select(m => m.IsFree));
    }

    [Fact]
    public void The_map_sorts_by_offset_and_still_shows_free_space_the_offsets_do_not_show()
    {
        var first = new PartitionInfo { DiskNumber = 5, PartitionNumber = 2, Offset = 1 << 20, Size = 4 * GB };
        var second = new PartitionInfo { DiskNumber = 5, PartitionNumber = 1, Offset = (1 << 20) + 4 * GB, Size = 6 * GB - (1 << 20) };
        var disk = new DiskInfo { Number = 5, Size = 10 * GB, LargestFreeExtent = 2 * GB, Partitions = { second, first } };
        var map = MapPart.Of(disk, disk.Partitions.Select(p => new PartitionRow(p)));
        Assert.Equal(new int?[] { 2, 1, null }, map.Select(m => (int?)m.Row?.Partition.PartitionNumber));
        Assert.Equal(2 * GB, map[2].Size); // the disk says it has a free block: it can be chosen, with the size the disk reports

        disk.LargestFreeExtent = (1 << 20) - 1; // under a megabyte: nothing a partition could be made in
        Assert.DoesNotContain(MapPart.Of(disk, disk.Partitions.Select(p => new PartitionRow(p))), m => m.IsFree);

        var empty = new DiskInfo { Number = 6, Size = 10 * GB, LargestFreeExtent = 10 * GB - (2 << 20) };
        var all = Assert.Single(MapPart.Of(empty, []));
        Assert.True(all.IsFree);
        Assert.Equal(10 * GB - (1 << 20), all.Size);
    }

    [Fact]
    public async Task One_selection_for_the_table_and_the_map_in_both_directions_and_the_page_is_told()
    {
        var (page, _) = await Page();
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName!);

        // A row chosen in the table is the map's block (the same object): it is drawn selected there.
        page.Selected = Q(page);
        Assert.True(Q(page).IsSelected);
        Assert.False(page.Disks[1].IsSelected);
        Assert.Same(Q(page), page.SelectedPart);
        Assert.Same(Q(page).Row, page.SelectedPartition);
        Assert.Equal(Q(page).Row!.Title, page.SelectionTitle);
        Assert.Equal($"{Q(page).Details} · {DiskInfo.SizeText(300 * GB)} {Txt.PartsFree}", page.SelectionDetails);
        Assert.Equal(Txt.InstallTargetIs(Q(page).Row!.Title), page.InstallTargetText);
        foreach (var name in new[] { nameof(page.Selected), nameof(page.SelectedPart), nameof(page.SelectedPartition), nameof(page.HasSelection), nameof(page.SelectionTitle),
                     nameof(page.SelectionDetails), nameof(page.Actions), nameof(page.InstallTargetText) })
            Assert.Contains(name, told);

        // A block clicked on the map is the table's selected row; another disk's block moves the selection there.
        var c = page.Disks[0].Map[1];
        page.SelectCommand.Execute(c);
        Assert.Same(c, page.Selected);
        Assert.True(c.IsSelected);
        Assert.False(Q(page).IsSelected);
        Assert.Equal(0, page.SelectedDisk!.Disk.Number);
        Assert.Equal(new[] { 1, 3 }, page.Partitions.Select(p => p.Partition.PartitionNumber)); // Install's boot partitions follow the disk

        // The disk's own line on the map, then the partition chosen from outside (Install's target is the same selection).
        page.SelectCommand.Execute(page.Disks[1]);
        Assert.Same(page.Disks[1], page.Selected);
        Assert.Null(page.SelectedPart);
        Assert.Equal(page.Disks[1].Title, page.SelectionTitle);
        page.SelectedPartition = page.Partitions[1];
        Assert.Same(page.Disks[1].Map[3], page.Selected);

        // Free space: the line says the disk's largest free block (Windows chooses where a new partition goes), and Install has no target.
        page.SelectedPart = page.Disks[1].Map[2];
        Assert.Null(page.SelectedPartition);
        Assert.Equal(Txt.PartsUnallocated, page.SelectionTitle);
        Assert.Equal($"896 MB · {Txt.PartsLargestFree(DiskInfo.SizeText(500 * GB))}", page.SelectionDetails);
        Assert.Equal(Txt.PartsSelectPartition, page.InstallTargetText);
        page.SelectedPart = null; // back to the disk
        Assert.Same(page.Disks[1], page.Selected);
        Assert.Single(page.Rows, r => r.IsSelected);
    }

    [Fact]
    public void The_map_s_pieces_share_the_width_by_size_and_none_is_narrower_than_the_minimum()
    {
        Assert.Equal(new[] { 150.0, 950.0 }, KosToolbox.Wpf.WeightedRow.Widths([100, 900], 1100, 50));       // 50 each, the other 1000 by weight
        Assert.Equal(new[] { 50.0, 1050.0 }, KosToolbox.Wpf.WeightedRow.Widths([0.0001, 1e9], 1100, 50).Select(w => Math.Round(w)));
        Assert.Equal(new[] { 30.0, 30.0, 30.0 }, KosToolbox.Wpf.WeightedRow.Widths([1, 2, 3], 90, 50));     // no room for the minimum: equal shares
        Assert.Equal(new[] { 50.0, 50.0 }, KosToolbox.Wpf.WeightedRow.Widths([1, 9], double.PositiveInfinity, 50)); // no width to share
        Assert.Equal(new[] { 100.0, 100.0 }, KosToolbox.Wpf.WeightedRow.Widths([0, 0], 200, 50));           // nothing to weigh by
        Assert.Equal(new[] { 200.0, 50.0 }, KosToolbox.Wpf.WeightedRow.Widths([5, -1], 250, 50));           // a negative weight counts as none
        Assert.Empty(KosToolbox.Wpf.WeightedRow.Widths([], 500, 50));
        Assert.Equal(0.0, KosToolbox.Wpf.WeightedRow.Widths([1, 1], -10, 50).Sum());
    }

    [Fact]
    public void A_16_MB_partition_beside_terabytes_keeps_the_map_s_minimum_width()
    {
        // The narrowest map line at the window's smallest size (about 560 px for the blocks): a 16 MB partition beside a 2 TB one and a
        // 100 MB one is never narrower than the minimum, which fits its size ("16 MB") and stays clickable.
        var disk = new DiskInfo { Number = 7, Size = 2048 * GB, PartitionStyle = "GPT",
            Partitions = { new PartitionInfo { DiskNumber = 7, PartitionNumber = 1, Offset = MB, Size = 100 * MB },
                           new PartitionInfo { DiskNumber = 7, PartitionNumber = 2, Offset = 101 * MB, Size = 16 * MB },
                           new PartitionInfo { DiskNumber = 7, PartitionNumber = 3, Offset = 117 * MB, Size = 2047 * GB } } };
        var weights = MapPart.Of(disk, disk.Partitions.Select(p => new PartitionRow(p))).Select(m => m.Weight).ToList();
        foreach (var width in new[] { 560.0, 900.0, 1600.0 })
        {
            var widths = KosToolbox.Wpf.WeightedRow.Widths(weights, width, PartitionsPageViewModel.MapMinWidth);
            Assert.All(widths, w => Assert.True(w >= PartitionsPageViewModel.MapMinWidth));
            Assert.Equal(width, widths.Sum(), 6);
            Assert.True(widths[2] > widths[0] && widths[0] >= widths[1]);
        }
        Assert.InRange(PartitionsPageViewModel.MapMinWidth, 64, 96); // room for "16 MB" at 12 px plus the block's padding, and four blocks in the narrowest line
    }

    // ---------- The action column ----------

    [Fact]
    public async Task The_actions_are_what_PartitionOps_does_to_the_selection_and_every_operation_is_in_one_place()
    {
        var (page, _) = await Page();
        Assert.Equal(new[] { "Initialize", "ConvertStyle", "Clear" }, Keys(page.Actions)); // a disk
        page.Selected = Q(page);
        var onPartition = Keys(page.Actions);
        Assert.Equal(new[] { "Resize", "Format", "SetLetter", "SetLabel", "Delete" }, onPartition);
        page.Selected = page.Disks[1].Map[0];
        var onFree = Keys(page.Actions);
        Assert.Equal(new[] { "Create", "CreateEsp" }, onFree);
        page.Selected = null;
        Assert.Empty(page.Actions);

        // Every operation the page has is reachable, from exactly one kind of selection.
        var offered = onPartition.Concat(onFree).Concat(PartitionsPageViewModel.OnDisk).ToArray();
        Assert.Equal(page.Operations.Select(o => o.Key).Order(), offered.Order());
        Assert.Equal(10, offered.Distinct().Count());
        Assert.Equal(Txt.PartsOps.Select(o => o.Key), Txt.PartsOpsShort.Select(o => o.Key));
        Assert.All(page.Operations, o =>
        {
            Assert.Equal(Txt.PartsOps.Single(x => x.Key == o.Key).Label, o.Label);
            Assert.Equal(Txt.PartsOpsShort.Single(x => x.Key == o.Key).Label, o.Short);
        });
    }

    [Fact]
    public async Task What_PartitionOps_refuses_is_greyed_out_with_its_reason_and_choosing_it_does_nothing()
    {
        var (page, host) = await Page();
        // The data disk: initialized and not empty.
        Assert.Equal(new string?[] { Txt.PartsRefuseInitialized, Txt.PartsRefuseConvertNotEmpty, null }, page.Actions.Select(a => a.Refusal));
        Assert.False(Action(page, "Initialize").IsEnabled);
        Assert.Equal(Txt.PartsRefuseInitialized, Action(page, "Initialize").ToolTip);
        Assert.Equal(Action(page, "Clear").Op.Label, Action(page, "Clear").ToolTip); // an allowed action's tooltip is its full name
        Assert.False(page.ChooseCommand.CanExecute(Action(page, "Initialize")));

        // C:, the Windows disk: everything greyed out without advanced mode, with that reason.
        page.Selected = page.Disks[0].Map[1];
        Assert.All(page.Actions, a => Assert.Equal(Txt.PartsRefuseWindowsDisk, a.Refusal));
        page.Advanced = true;
        Assert.Equal(new string?[] { null, Txt.PartsRefuseWindowsPartition, Txt.PartsRefuseWindowsLetter, null, Txt.PartsRefuseWindowsPartition }, page.Actions.Select(a => a.Refusal));
        page.ChooseCommand.Execute(Action(page, "Delete"));
        Assert.False(page.HasPending);
        Assert.False(page.FormOpen);

        // The ESP, outside advanced mode on the Windows disk.
        page.Advanced = false;
        page.Selected = page.Disks[0].Map[0];
        Assert.Equal(Txt.PartsRefuseWindowsDisk, Action(page, "Format").Refusal);

        // A pending Initialize (or Convert): the disk takes nothing more until Apply, and says why.
        page.Selected = page.Disks[1];
        Choose(page, "Clear");
        page.Selected = page.Disks[1];
        Choose(page, "Initialize");
        page.Style = "GPT";
        page.AddCommand.Execute(null);
        Assert.Equal(2, page.PendingSteps.Count);
        page.Selected = page.Disks[1];
        Assert.All(page.Actions, a => Assert.Equal(Txt.PartsPendingAfterStyle(1), a.Refusal));
        page.Selected = page.Disks[0];
        Assert.DoesNotContain(page.Actions, a => a.Refusal == Txt.PartsPendingAfterStyle(1)); // only that disk
        Assert.Empty(host.Applied);
    }

    [Fact]
    public async Task An_action_with_fields_opens_its_form_and_another_selection_closes_it()
    {
        var (page, _) = await Page();
        Assert.False(page.FormOpen);
        page.Selected = Q(page);
        Choose(page, "Format");
        Assert.True(page.FormOpen);
        Assert.Equal("Format", page.Operation.Key);
        Assert.False(page.HasPending); // choosing adds nothing until Add
        Assert.False(page.ShowWhere);  // Format acts on the partition chosen

        page.Selected = page.Disks[1].Map[0];
        Assert.False(page.FormOpen);
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        Choose(page, "Create");
        Assert.True(page.FormOpen);
        Assert.True(page.ShowWhere);  // Create goes where Windows puts it: the form says so
        Assert.Contains(nameof(page.ShowWhere), told);
        Assert.True(page.ShowSize && page.ShowFileSystem && page.ShowLabel && page.ShowLetter && !page.ShowStyle);
        page.CancelCommand.Execute(null);
        Assert.False(page.FormOpen);
        Choose(page, "Create"); // the operation that already was the chosen one
        Assert.True(page.FormOpen);

        // A disk's own operation; another disk closes its form.
        page.Selected = page.Disks[1];
        Assert.False(page.FormOpen);
        Choose(page, "Clear"); // nothing to fill in: added at once, no form
        Assert.False(page.FormOpen);
        Assert.True(page.HasPending);
        page.UndoCommand.Execute(null);
        page.Selected = page.Disks[0];
        page.Advanced = true;
        page.Selected = page.Disks[0].Map[1];
        Choose(page, "Resize");
        Assert.True(page.FormOpen && page.ShowSize && !page.ShowFileSystem);
        Assert.Equal(Txt.PartsNewSizeGb, page.SizeCaption);
        page.Selected = page.Disks[1];
        Assert.False(page.FormOpen);
    }

    [Fact]
    public async Task IncompleteFormsAndRefusedChangesAreExplainedAndNothingIsAdded()
    {
        var (page, _) = await Page();
        page.Selected = page.Disks[1].Map[0];
        Choose(page, "Create");
        page.Size = "lots";
        page.AddCommand.Execute(null);
        Assert.Equal(Txt.PartsBadSize, page.FormRefusal);
        page.Size = "600"; // more than the largest free block
        Assert.Null(page.FormRefusal); // an edit clears it
        page.AddCommand.Execute(null);
        Assert.Equal(Txt.PartsRefuseNoSpace(DiskInfo.SizeText(500 * GB)), page.FormRefusal);
        page.FileSystem = "FAT32";
        page.Size = "40";
        page.AddCommand.Execute(null);
        Assert.Equal(Txt.PartsRefuseFat32Create, page.FormRefusal);
        Assert.True(page.FormOpen);
        Assert.False(page.HasPending);

        // A partition's operation with a disk selected (the probe, a test): asked for, never guessed.
        page.Selected = page.Disks[1];
        page.Operation = page.Operations.Single(o => o.Key == "Delete");
        page.AddCommand.Execute(null);
        Assert.Equal(Txt.PartsSelectPartition, page.FormRefusal);
        Assert.False(page.HasPending);
    }

    // ---------- The pending list ----------

    [Fact]
    public async Task Pending_changes_keep_their_order_show_the_disk_as_it_will_be_and_Undo_removes_the_last()
    {
        var (page, host) = await Page();
        Assert.Equal(0, page.PendingBar!.Count);
        Assert.False(page.PendingBar.IsVisible);

        page.Selected = Q(page);
        Choose(page, "Delete");
        Assert.Equal(new[] { "1. Delete Q: (disk 1, partition 2)" }, page.PendingLines);
        // The table and the map show the disk after the delete: one stretch of unallocated space where Q: was, marked pending.
        Assert.Equal(new[] { true, false, true }, page.Disks[1].Map.Select(m => m.IsFree));
        Assert.True(page.Disks[1].Map[0].IsPending && page.Disks[1].IsPending && !page.Disks[1].Map[1].IsPending);
        Assert.False(page.Disks[0].IsPending);
        Assert.Contains(Txt.PartsInfoPending, page.Disks[1].Map[0].Info);
        Assert.Same(page.Disks[1].Map[0], page.Selected); // the line that took the deleted partition's place

        Choose(page, "Create");
        page.Size = "100";
        page.Label = "Work";
        page.AddCommand.Execute(null);
        Assert.False(page.FormOpen);
        Assert.Equal(new[] { "1. Delete Q: (disk 1, partition 2)", "2. Create a partition: 100.0 GB, NTFS (disk 1)" }, page.PendingLines);
        var made = page.Disks[1].Map.Single(m => m.Row?.Partition.Planned == true);
        Assert.Equal(("— Work", "NTFS", 100 * GB), (made.Name, made.FileSystem, made.Size));
        Assert.True(made.IsPending);

        // The new partition can't be changed before it exists: its actions are greyed out.
        page.Selected = made;
        Assert.All(page.Actions, a => Assert.Equal(Txt.PartsRefusePlanned, a.Refusal));

        page.Selected = page.Disks[1].Map.Single(m => m.Row?.Partition.PartitionNumber == 3);
        Choose(page, "SetLabel");
        page.Label = "Boot";
        page.AddCommand.Execute(null);
        Assert.Equal(3, page.PendingBar.Count);
        Assert.True(page.PendingBar.IsVisible);
        Assert.Equal(3, page.PendingSteps.Count);
        Assert.Equal("Boot", page.Disks[1].Map.Single(m => m.Row?.Partition.PartitionNumber == 3).Row!.Partition.Label);

        // Undo removes the last line only, and the disk as it will be follows.
        page.PendingBar.ExtraCommand!.Execute(null);
        Assert.Equal(2, page.PendingLines.Count);
        Assert.Null(page.Disks[1].Map.Single(m => m.Row?.Partition.PartitionNumber == 3).Row!.Partition.Label);
        page.UndoCommand.Execute(null);
        Assert.Equal(new[] { "1. Delete Q: (disk 1, partition 2)" }, page.PendingLines);
        Assert.DoesNotContain(page.Disks[1].Map, m => m.Row?.Partition.Planned == true);

        // Discard empties the list; the disks are shown as read.
        page.PendingBar.DiscardCommand.Execute(null);
        Assert.False(page.HasPending);
        Assert.Equal(0, page.PendingBar.Count);
        Assert.Equal(new[] { true, false, true, false, true }, page.Disks[1].Map.Select(m => m.IsFree));
        Assert.DoesNotContain(page.Rows, r => r.IsPending);
        Assert.Empty(host.Applied);
    }

    [Fact]
    public async Task Apply_needs_each_disk_the_list_changes_typed_and_runs_every_step_in_order_then_reads_again()
    {
        var (page, host) = await Page();
        page.Advanced = true;
        page.Selected = Q(page);
        Choose(page, "Format");
        page.FileSystem = "exFAT";
        page.AddCommand.Execute(null);
        page.Selected = page.Disks[0].Map[1];
        Choose(page, "SetLabel");
        page.Label = "System";
        page.AddCommand.Execute(null);
        page.Selected = page.Disks[1].Map.Single(m => m.Row?.Partition.PartitionNumber == 3);
        Choose(page, "SetLetter");
        page.Letter = "S";
        page.AddCommand.Execute(null);

        Assert.Equal(new[] { 1, 0 }, page.Confirms.Select(c => c.Disk.Number));
        Assert.Equal(Txt.PartsTypeToConfirm("DISK 1 1000.0 GB"), page.Confirms[0].Prompt);
        Assert.False(page.CanApply);
        Assert.False(page.ShowPlan);
        page.Confirms[0].Typed = "disk 1 1000.0 gb";
        Assert.True(page.ShowPlan); // typing a confirmation opens the plans: what is confirmed is in sight
        Assert.False(page.CanApply); // disk 0 still to type
        page.Confirms[1].Typed = "DISK 1 1000.0 GB";
        Assert.False(page.CanApply); // another disk's text
        Assert.False(page.PendingBar!.ApplyCommand.CanExecute(null));
        page.Confirms[1].Typed = page.Confirms[1].Disk.ConfirmationText;
        Assert.True(page.CanApply);
        // What was typed stays while the list changes, for the disks still in it.
        page.UndoCommand.Execute(null);
        Assert.True(page.CanApply);
        // A change added to a disk wipes what was typed for that disk (it confirmed the list without it); the other disk's stays.
        page.Selected = Q(page);
        Choose(page, "SetLabel");
        page.Label = "Games2";
        page.AddCommand.Execute(null);
        Assert.Equal(new[] { "", page.Confirms[1].Disk.ConfirmationText }, page.Confirms.Select(c => c.Typed));
        Assert.False(page.CanApply);
        page.UndoCommand.Execute(null);
        page.Confirms[0].Typed = page.Confirms[0].Disk.ConfirmationText;
        Assert.True(page.CanApply);

        var reads = host.Reads;
        await Apply(page);
        Assert.Equal(new[] { (PartitionOpKind.Format, 1, 2), (PartitionOpKind.SetLabel, 0, 3) }, host.Applied.Select(j => (j.Op.Kind, j.Op.Disk, j.Op.Partition!.Value)));
        Assert.Equal("exFAT", host.Applied[0].Op.FileSystem);
        Assert.All(host.Applied, j => { Assert.True(j.Advanced); Assert.True(Guid.TryParse(j.RunId, out _)); });
        Assert.Equal(reads + 3, host.Reads); // one read before each step, one after
        Assert.False(page.HasPending);
        Assert.Equal(Txt.PartsRunDone(2), page.Status);
        Assert.Equal("exFAT", Q(page).FileSystem); // what the disks say now
    }

    [Fact]
    public async Task While_Apply_runs_Discard_Undo_and_a_new_read_do_nothing()
    {
        var (page, host) = await Page();
        page.Selected = Q(page);
        Choose(page, "Format");
        page.FileSystem = "exFAT";
        page.AddCommand.Execute(null);
        TypeAll(page);
        host.Gate = new TaskCompletionSource();
        var running = page.ApplyAsync();
        Assert.True(page.IsBusy);
        Assert.False(page.PendingBar!.DiscardCommand.CanExecute(null));
        page.PendingBar.DiscardCommand.Execute(null);
        page.UndoCommand.Execute(null);
        Assert.True(page.HasPending); // the list being applied stays on the page
        var reads = host.Reads;
        await page.RefreshAsync();
        Assert.Equal(reads, host.Reads);
        Assert.True(page.IsBusy);
        host.Gate.SetResult();
        await running;
        Assert.False(page.IsBusy);
        Assert.Equal(Txt.PartsRunDone(1), page.Status);
        Assert.Equal("exFAT", Q(page).FileSystem);
    }

    [Fact]
    public async Task Apply_stops_at_the_first_failure_and_says_what_ran_and_what_did_not()
    {
        var (page, host) = await Page();
        host.Fail = j => j.Op.Kind == PartitionOpKind.SetLabel ? "Access is denied." : null;
        page.Selected = Q(page);
        Choose(page, "SetLetter");
        page.Letter = "T";
        page.AddCommand.Execute(null);
        Choose(page, "SetLabel");
        page.Label = "Big";
        page.AddCommand.Execute(null);
        page.Selected = page.Disks[1].Map.Single(m => m.Row?.Partition.PartitionNumber == 3);
        Choose(page, "Delete");
        var titles = page.PendingSteps.Select(s => s.Title).ToList();
        TypeAll(page);
        await Apply(page);
        Assert.Equal(new[] { PartitionOpKind.SetLetter, PartitionOpKind.SetLabel }, host.Applied.Select(j => j.Op.Kind)); // the delete never ran
        Assert.Equal(Txt.PartsRunStopped(titles[1], "Access is denied.", titles[0], titles[2]), page.Status);
        Assert.False(page.HasPending);
        Assert.Equal('T', Q(page).Row!.Partition.DriveLetter); // read again: the first step's change is there
        Assert.Equal(2, page.Disks[1].Map.Count(m => !m.IsFree));
    }

    [Fact]
    public async Task Each_step_is_checked_again_on_the_disk_read_just_before_it()
    {
        var (page, host) = await Page();
        page.Selected = Q(page);
        Choose(page, "SetLabel");
        page.Label = "New";
        page.AddCommand.Execute(null);
        TypeAll(page);
        // Someone changed the disk after the list was made: the step doesn't run.
        host.Now[1].Partitions[1].DriveLetter = 'Z';
        await Apply(page);
        Assert.Empty(host.Applied);
        Assert.Equal(Txt.PartsRunStopped(Txt.PartsPendingOnPartition("Rename Q: → \"New\"", 1, 2), Txt.PartsPendingDiskChanged(1), Txt.PartsNone, Txt.PartsNone), page.Status);
    }

    [Fact]
    public async Task A_new_read_keeps_the_list_only_while_its_disks_read_as_they_did()
    {
        var (page, host) = await Page();
        page.Selected = Q(page);
        Choose(page, "Delete");
        await page.RefreshAsync();
        Assert.True(page.HasPending);
        Assert.Null(page.Status);
        host.Now[1].Partitions[0].Label = "Renamed elsewhere";
        host.Now[1].Partitions[0].DriveLetter = 'R';
        await page.RefreshAsync();
        Assert.False(page.HasPending);
        Assert.Equal(Txt.PartsPendingDropped, page.Status);
        Assert.Equal(0, page.PendingBar!.Count);
    }

    // ---------- Install Windows: its own plan, on the disks as they are ----------

    [Fact]
    public async Task InstallPlanAndUsbRefusal()
    {
        var (page, host) = await Page();
        page.ImageFile = @"D:\iso\sources\install.wim";
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Equal(Txt.PartsSelectPartition, page.Refusal);
        page.SelectedPartition = page.Partitions[0];
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Null(page.Refusal);
        Assert.True(page.InstallPlanned);
        Assert.Contains("install.wim", page.Plan[0]); // the plan names the image and the boot partition
        Assert.Contains("partition 3 (UEFI)", page.Plan[1]);
        Assert.False(page.CanInstall); // not typed yet
        page.Typed = "DISK 0 256.0 GB";
        Assert.False(page.CanInstall); // another disk's text
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText.ToLowerInvariant();
        Assert.True(page.CanInstall);
        page.Index = "2"; // the form changed: the plan shown no longer matches
        Assert.False(page.HasPlan || page.CanInstall);
        Assert.Equal("", page.Typed);
        page.ShowInstallPlanCommand.Execute(null);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        Assert.True(page.InstallCommand.CanExecute(null));
        await page.InstallAsync();
        var job = Assert.Single(host.Installs);
        Assert.Equal((2, 3, 2), (job.Partition!.Value, job.BootPartition!.Value, job.Index));
        Assert.True(page.Installed);

        page.ToUsb = true;
        page.ImageFile = "";
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Contains("USB disk", page.Refusal); // a SATA disk is never made into a stick
    }

    [Fact]
    public async Task Install_waits_until_nothing_is_pending_and_any_other_selection_drops_its_plan()
    {
        var (page, host) = await Page();
        page.ImageFile = @"D:\iso\sources\install.wim";
        page.Selected = Q(page);
        page.ShowInstallPlanCommand.Execute(null);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        Assert.True(page.CanInstall);
        Assert.True(page.ShowsInstallPlan);
        page.Selected = page.Disks[1].Map[3]; // another partition: the plan was for the first one
        Assert.False(page.HasPlan || page.CanInstall || page.ShowsInstallPlan);
        Assert.Equal("", page.Typed);

        page.Selected = page.Disks[1].Map[0];
        Choose(page, "CreateEsp");
        page.AddCommand.Execute(null);
        Assert.True(page.HasPending);
        page.Selected = Q(page);
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Equal(Txt.PartsInstallPendingFirst, page.Refusal);
        Assert.False(page.HasPlan);
        page.InstallCommand.Execute(null);
        Assert.Empty(host.Installs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithSpaceportOffThePageSaysWhyItSeesNoDiskAndOffersToTurnItOnOnce(bool enables)
    {
        var host = new FakeHost { StorageOff = true, Enables = enables };
        var page = new PartitionsPageViewModel(host);
        await page.RefreshAsync();
        Assert.True(page.StorageOff);
        Assert.True(page.EnableStorageCommand.CanExecute(null));
        page.EnableStorageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(1, host.EnableCalls);
        Assert.Equal(enables ? Txt.PartsStorageOn : Txt.PartsStorageNotOn, page.Status);
        Assert.Equal(enables, page.StorageRestart);
        Assert.Equal(!enables, page.EnableStorageCommand.CanExecute(null));   // turned on: nothing more to do before the restart
    }

    [Fact]
    public async Task WithSpaceportOnThereIsNoStorageNotice()
    {
        var (page, host) = await Page();
        Assert.False(page.StorageOff);
        Assert.False(page.EnableStorageCommand.CanExecute(null));
        Assert.Equal(0, host.EnableCalls);
    }

    [Fact]
    public void The_template_binds_each_dangerous_command_once_under_its_own_condition()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PartitionsTemplates.xaml");
        static string[] Elements(string xaml, string tag, string with) =>
            System.Text.RegularExpressions.Regex.Matches(xaml, "<" + tag + @"\b[^>]*" + System.Text.RegularExpressions.Regex.Escape(with) + "[^>]*>").Select(m => m.Value).ToArray();

        // The pending list is applied only from the page's pending bar: no Apply of it in the template. Install has its own, with its own typed box.
        Assert.DoesNotContain("{Binding ApplyCommand}", xaml);
        Assert.Contains("Visibility=\"{Binding InstallPlanned,", Assert.Single(Elements(xaml, "Button", "Command=\"{Binding InstallCommand}\"")));
        Assert.Contains("{Binding Typed,", Assert.Single(Elements(xaml, "TextBox", "AutomationProperties.Name=\"{Binding ConfirmPrompt}\"")));
        Assert.Contains("Visibility=\"{Binding ShowsInstallPlan,", Assert.Single(Elements(xaml, "StackPanel", "{Binding ShowsInstallPlan,")));
        // Each disk of the pending list has its typed box, named by its prompt; no other box takes a typed confirmation.
        Assert.Contains("{Binding Typed,", Assert.Single(Elements(xaml, "TextBox", "AutomationProperties.Name=\"{Binding Prompt}\"")));
        Assert.Equal(2, Elements(xaml, "TextBox", "{Binding Typed,").Length);
        Assert.Single(Elements(xaml, "ItemsControl", "ItemsSource=\"{Binding Confirms}\""));

        // Restart is offered only after the driver was turned on or Windows was installed. (No test runs it: it restarts the PC.)
        var restarts = Elements(xaml, "Button", "Command=\"{Binding RestartCommand}\"");
        Assert.Equal(2, restarts.Length);
        Assert.Contains("Visibility=\"{Binding StorageRestart,", restarts[0]);
        Assert.Contains("Visibility=\"{Binding Installed,", restarts[1]);
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding EnableStorageCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding ShowInstallPlanCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding BrowseCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding AddCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding CancelCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding TogglePlanCommand}\""));

        // An action's line: greyed out by its refusal, which is its tooltip also when disabled; it only chooses (adds or opens the form).
        var action = Assert.Single(Elements(xaml, "Button", "Content=\"{Binding Short}\""));
        Assert.Contains("IsEnabled=\"{Binding IsEnabled}\"", action);
        Assert.Contains("ToolTip=\"{Binding ToolTip}\" ToolTipService.ShowOnDisabled=\"True\"", action);
        Assert.Contains("AutomationProperties.HelpText=\"{Binding ToolTip}\"", action);
        Assert.Contains("Command=\"{Binding DataContext.ChooseCommand,", action);
        Assert.Contains("CommandParameter=\"{Binding}\"", action);
        Assert.Single(Elements(xaml, "ItemsControl", "ItemsSource=\"{Binding Actions}\""));

        // The table's selection is the page's; the map's blocks and disk lines select through the page, drawn by IsSelected.
        Assert.Contains("SelectedItem=\"{Binding Selected, Mode=TwoWay}\"", Assert.Single(Elements(xaml, "ListBox", "ItemsSource=\"{Binding Rows}\"")));
        Assert.Equal(2, Elements(xaml, "Button", "Command=\"{Binding DataContext.SelectCommand,").Length);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(xaml, "<DataTrigger Binding=\"\\{Binding IsSelected\\}\" Value=\"True\">").Count);
        Assert.Contains("<Setter Property=\"w:WeightedRow.Weight\" Value=\"{Binding Weight}\" />", xaml);
        Assert.Contains("<w:WeightedRow MinItemWidth=\"{x:Static vm:PartitionsPageViewModel.MapMinWidth}\" />", xaml);
        Assert.Contains("ItemsSource=\"{Binding Disks}\"", xaml);

        // The Windows disk's guard is a switch with its explanation; Install Windows is a closed group that says where Windows would go.
        var advanced = Assert.Single(Elements(xaml, "CheckBox", "IsChecked=\"{Binding Advanced}\""));
        Assert.Contains("Style=\"{StaticResource Switch}\"", advanced);
        Assert.Contains("AutomationProperties.HelpText=\"{x:Static t:Txt.PartsAdvancedTooltip}\"", advanced);
        var installGroup = Assert.Single(Elements(xaml, "Expander", "Header=\"{x:Static t:Txt.PartsInstall}\""));
        Assert.DoesNotContain("IsExpanded", installGroup);
        Assert.Contains("Text=\"{Binding InstallTargetText}\"", xaml);
        Assert.Contains("Visibility=\"{Binding FormOpen,", xaml);

        // Every field is still there, each shown only for the operations (or the install target) that use it.
        void Field(string input, string? shownWhen)
        {
            var at = xaml.IndexOf(input, StringComparison.Ordinal);
            Assert.True(at > 0, input);
            Assert.Equal(at, xaml.LastIndexOf(input, StringComparison.Ordinal));
            var opening = xaml.LastIndexOf(shownWhen is null ? "<Border Style=\"{StaticResource FieldRow}\"" : "<StackPanel Margin=\"0,0,0,8\"", at, StringComparison.Ordinal);
            var tag = xaml[opening..xaml.IndexOf('>', opening)];
            if (shownWhen is null) Assert.DoesNotContain("Visibility=", tag);
            else Assert.Contains($"Visibility=\"{{Binding {shownWhen}, Converter={{StaticResource BoolToVis}}}}\"", tag);
        }
        Field("Text=\"{Binding Size, UpdateSourceTrigger=PropertyChanged}\"", "ShowSize");
        Field("ItemsSource=\"{Binding FileSystems}\" SelectedItem=\"{Binding FileSystem}\"", "ShowFileSystem");
        Field("Text=\"{Binding Label, UpdateSourceTrigger=PropertyChanged}\"", "ShowLabel");
        Field("ItemsSource=\"{Binding Letters}\" SelectedItem=\"{Binding Letter}\"", "ShowLetter");
        Field("ItemsSource=\"{Binding Styles}\" SelectedItem=\"{Binding Style}\"", "ShowStyle");
        Field("ItemsSource=\"{Binding InstallModes}\" SelectedIndex=\"{Binding InstallMode}\"", null);
        Field("Text=\"{Binding ImageFile, UpdateSourceTrigger=PropertyChanged}\"", null);
        Assert.Contains("Style=\"{StaticResource CardTitle}\" Text=\"{Binding Operation.Label}\"", Assert.Single(Elements(xaml, "TextBlock", "{Binding Operation.Label}")));
        // A new partition's form says that Windows picks the free block (the map only shows where free space is).
        var where = Assert.Single(Elements(xaml, "ContentControl", "Content=\"{x:Static t:Txt.PartsCreateWhere}\""));
        Assert.Contains("ContentTemplate=\"{StaticResource NoteIcon}\"", where);
        Assert.Contains("Visibility=\"{Binding ShowWhere, Converter={StaticResource BoolToVis}}\"", where);

        // The plan of the pending list stays, on demand; the hint shows with nothing selected; nothing pending is said.
        Assert.Contains("Visibility=\"{Binding ShowPlan, Converter={StaticResource BoolToVis}}\"", xaml);
        Assert.Contains("Visibility=\"{Binding HasSelection, Converter={StaticResource InverseBoolToVis}}\"", Assert.Single(Elements(xaml, "TextBlock", "{x:Static t:Txt.PartsPickAction}")));
        Assert.Contains("Visibility=\"{Binding HasPending, Converter={StaticResource InverseBoolToVis}}\"", Assert.Single(Elements(xaml, "TextBlock", "{x:Static t:Txt.PartsNoPending}")));
        // No explanation was deleted: each is a tooltip or behind an (i).
        Assert.Contains("ToolTip=\"{x:Static t:Txt.PartsAdvancedTooltip}\"", xaml);
        Assert.Contains("ToolTip=\"{x:Static t:Txt.PartsResizeHint}\"", xaml);
        Assert.Contains("Content=\"{x:Static t:Txt.InstallLimits}\" ContentTemplate=\"{StaticResource NoteIcon}\"", xaml);
        Assert.Contains("{x:Static t:Txt.PartsStorageOff}", xaml);
    }
}
