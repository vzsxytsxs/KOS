using KosToolbox.Core.Partitions;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Partitions page with a fake host: nothing reads or changes a real disk.</summary>
[Collection("AppPaths.DataRoot")] // it shows toasts: run alone, so they never reach another class's toast observer (AudioPageTests counts its own)
public sealed class PartitionsPageTests
{
    const long GB = 1L << 30;

    sealed class FakeHost : IPartitionHost
    {
        public int Reads;
        public List<PartitionJob> Applied { get; } = new();
        public List<InstallJob> Installs { get; } = new();
        public Task<List<DiskInfo>> ReadAsync() { Reads++; return Task.FromResult(Disks()); }
        public Task<PartitionResult> ApplyAsync(PartitionJob job) { Applied.Add(job); return Task.FromResult(new PartitionResult { RunId = job.RunId, Ok = true }); }
        public Task<PartitionResult> InstallAsync(InstallJob job) { Installs.Add(job); return Task.FromResult(new PartitionResult { RunId = job.RunId, Ok = true }); }
        public bool StorageOff { get; set; }
        public bool Enables { get; set; } = true;
        public int EnableCalls;
        public bool StorageApiOff() => StorageOff;
        public Task<bool> EnableStorageApiAsync() { EnableCalls++; return Task.FromResult(Enables); }
    }

    static char Sys => DiskLayout.SystemDrive ?? 'C';

    /// <summary>Disk 0: the one Windows runs from (its C: is the system drive). Disk 1: a data disk with D: and free space.</summary>
    static List<DiskInfo> Disks() => new()
    {
        new DiskInfo { Number = 0, FriendlyName = "NVMe", UniqueId = "A", Size = 256 * GB, PartitionStyle = "GPT", BusType = "NVMe", IsSystem = true, IsBoot = true,
            Partitions = { new PartitionInfo { DiskNumber = 0, PartitionNumber = 1, Offset = 1 << 20, Size = 260 << 20, Type = "System", GptType = PartitionInfo.EspGuid, IsSystem = true, FileSystem = "FAT32" },
                           new PartitionInfo { DiskNumber = 0, PartitionNumber = 3, Offset = 300 << 20, Size = 200 * GB, Type = "Basic", IsBoot = true, DriveLetter = Sys, FileSystem = "NTFS" } } },
        new DiskInfo { Number = 1, FriendlyName = "SATA", UniqueId = "B", Size = 1000 * GB, LargestFreeExtent = 500 * GB, PartitionStyle = "GPT", BusType = "SATA",
            Partitions = { new PartitionInfo { DiskNumber = 1, PartitionNumber = 2, Offset = 128 << 20, Size = 400 * GB, Type = "Basic", GptType = PartitionInfo.BasicDataGuid, DriveLetter = 'Q', FileSystem = "NTFS", Label = "Games" },
                           new PartitionInfo { DiskNumber = 1, PartitionNumber = 3, Offset = 401 * GB, Size = 300 << 20, Type = "System", GptType = PartitionInfo.EspGuid, FileSystem = "FAT32" } } },
    };

    static async Task<(PartitionsPageViewModel Page, FakeHost Host)> Page()
    {
        var host = new FakeHost();
        var page = new PartitionsPageViewModel(host);
        await page.RefreshAsync();
        return (page, host);
    }

    static void Choose(PartitionsPageViewModel page, string op) => page.Operation = page.Operations.Single(o => o.Key == op);

    [Fact]
    public async Task TheDataDiskIsSelectedFirst_NotTheWindowsOne()
    {
        var (page, _) = await Page();
        Assert.Equal(2, page.Disks.Count);
        Assert.Equal(1, page.SelectedDisk!.Disk.Number);
        Assert.Equal(2, page.Partitions.Count);
        Assert.Equal(3, page.BootPartition!.Partition.PartitionNumber); // its EFI partition
    }

    [Fact]
    public async Task ApplyNeedsThePlanAndTheTypedDisk_AndAnyEditClearsThePlan()
    {
        var (page, host) = await Page();
        page.SelectedPartition = page.Partitions[0];
        Choose(page, "Format");
        page.FileSystem = "exFAT";
        Assert.False(page.CanApply);
        page.ShowPlanCommand.Execute(null);
        Assert.True(page.HasPlan);
        Assert.Null(page.Refusal);
        Assert.Contains("Everything on it is lost", string.Join(" ", page.Plan));
        Assert.False(page.CanApply); // not typed yet
        page.Typed = "DISK 0 1000.0 GB";
        Assert.False(page.CanApply); // another disk's text
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText.ToLowerInvariant();
        Assert.True(page.CanApply);
        page.Label = "X"; // the form changed: the plan shown no longer matches
        Assert.False(page.HasPlan);
        Assert.False(page.CanApply);
        Assert.Equal("", page.Typed);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText; // typing again doesn't bring the old plan back
        Assert.False(page.CanApply);
        page.ApplyCommand.Execute(null);
        Assert.Empty(host.Applied);
    }

    [Fact]
    public async Task ApplySendsTheJobThePlanWasShownFor_ThenReadsTheDisksAgain()
    {
        var (page, host) = await Page();
        Choose(page, "Create");
        page.Size = "1,5";
        page.Label = "Data";
        page.ShowPlanCommand.Execute(null);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        page.ApplyCommand.Execute(null);
        await Task.Delay(200);
        var job = Assert.Single(host.Applied);
        Assert.Equal(PartitionOpKind.Create, job.Op.Kind);
        Assert.Equal(1536L << 20, job.Op.Size);
        Assert.Equal("NTFS", job.Op.FileSystem);
        Assert.Equal(page.SelectedDisk!.Disk.Fingerprint, job.Fingerprint);
        Assert.Equal(page.SelectedDisk!.Disk.ConfirmationText, job.Typed);
        Assert.False(job.Advanced);
        Assert.True(Guid.TryParse(job.RunId, out _));
        Assert.Equal(2, host.Reads);
        Assert.False(page.HasPlan);
    }

    [Fact]
    public async Task TheWindowsDiskIsRefusedWithoutAdvancedMode_AndApplyStaysOff()
    {
        var (page, host) = await Page();
        page.SelectedDisk = page.Disks[0];
        page.SelectedPartition = page.Partitions[1];
        Choose(page, "Resize");
        page.Size = "150";
        page.ShowPlanCommand.Execute(null);
        Assert.Contains("advanced mode", page.Refusal);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        Assert.False(page.CanApply);
        page.Advanced = true;
        page.ShowPlanCommand.Execute(null);
        Assert.Null(page.Refusal);
        // Delete C: stays refused even in advanced mode.
        Choose(page, "Delete");
        page.ShowPlanCommand.Execute(null);
        Assert.Contains("Windows runs from this partition", page.Refusal);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        Assert.False(page.CanApply);
        Assert.Empty(host.Applied);
    }

    [Fact]
    public async Task IncompleteFormsAreExplained()
    {
        var (page, _) = await Page();
        Choose(page, "Delete");
        page.ShowPlanCommand.Execute(null);
        Assert.Equal(KosToolbox.Core.Text.Txt.PartsSelectPartition, page.Refusal);
        Choose(page, "Create");
        page.Size = "lots";
        page.ShowPlanCommand.Execute(null);
        Assert.Equal(KosToolbox.Core.Text.Txt.PartsBadSize, page.Refusal);
        Assert.False(page.HasPlan);
    }

    [Fact]
    public async Task InstallPlanAndUsbRefusal()
    {
        var (page, host) = await Page();
        page.ImageFile = @"D:\iso\sources\install.wim";
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Equal(KosToolbox.Core.Text.Txt.PartsSelectPartition, page.Refusal);
        page.SelectedPartition = page.Partitions[0];
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Null(page.Refusal);
        Assert.True(page.InstallPlanned);
        Assert.Contains("install.wim", page.Plan[0]); // the plan names the image and the boot partition

        Assert.Contains("partition 3 (UEFI)", page.Plan[1]);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        page.InstallCommand.Execute(null);
        await Task.Delay(200);
        var job = Assert.Single(host.Installs);
        Assert.Equal((2, 3, 1), (job.Partition!.Value, job.BootPartition!.Value, job.Index));
        Assert.True(page.Installed);

        page.ToUsb = true;
        page.ImageFile = "";
        page.ShowInstallPlanCommand.Execute(null);
        Assert.Contains("USB disk", page.Refusal); // a SATA disk is never made into a stick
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
        Assert.Equal(enables ? KosToolbox.Core.Text.Txt.PartsStorageOn : KosToolbox.Core.Text.Txt.PartsStorageNotOn, page.Status);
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

    // ---------- The map, the operations beside what they act on, and where the plan is drawn (Phase 18) ----------

    static string[] Keys(IEnumerable<OpChoice> ops) => ops.Select(o => o.Key).ToArray();
    static void Pick(PartitionsPageViewModel page, IEnumerable<OpChoice> from, string op) => page.ChooseCommand.Execute(from.Single(o => o.Key == op));

    /// <summary>Shows the plan of what is chosen and types the disk: Apply is one click away.</summary>
    static void PlanAndType(PartitionsPageViewModel page)
    {
        page.ShowPlanCommand.Execute(null);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText;
        Assert.True(page.CanApply);
    }

    static void AssertNothingToApply(PartitionsPageViewModel page)
    {
        Assert.False(page.CanApply);
        Assert.False(page.HasPlan);
        Assert.Equal("", page.Typed);
        page.Typed = page.SelectedDisk!.Disk.ConfirmationText; // typing again doesn't bring the old plan back
        Assert.False(page.CanApply);
        page.Typed = "";
    }

    [Fact]
    public async Task The_map_is_the_disk_s_partitions_and_free_space_in_the_order_they_lie_on_it()
    {
        var (page, _) = await Page();
        Assert.Equal(new[] { true, false, true, false, true }, page.Map.Select(m => m.IsFree));
        Assert.Equal(new int?[] { null, 2, null, 3, null }, page.Map.Select(m => (int?)m.Row?.Partition.PartitionNumber));
        Assert.Same(page.Partitions[0], page.Map[1].Row);
        Assert.Equal(127L << 20, page.Map[0].Size);                        // from the first megabyte to the first partition
        Assert.Equal(400 * GB, page.Map[1].Size);
        Assert.Equal(1000 * GB - (401 * GB + (300L << 20)), page.Map[4].Size); // from the last partition to the end of the disk
        Assert.Equal(page.Map[1].Size, page.Map[1].Weight);
        Assert.Equal(Txt.PartsFreeSpace, page.Map[0].Title);
        Assert.Equal(DiskInfo.SizeText(127L << 20), page.Map[0].Details);
        Assert.Equal(page.Partitions[0].Title, page.Map[1].Title);
        Assert.Equal("2  Q:  Games", page.Partitions[0].Title);
        Assert.Equal("3  System", page.Partitions[1].Title); // no letter, no label: no hole where they would be
        Assert.Equal($"{page.Map[1].Title}, {page.Map[1].Details}", page.Map[1].ToString());
        Assert.Equal($"{page.Disks[1].Title}, {page.Disks[1].Details}", page.Disks[1].ToString());

        // The Windows disk reports no free block: no free piece is drawn, though its partitions leave a gap (a Create there would be refused).
        page.SelectedDisk = page.Disks[0];
        Assert.Equal(new[] { false, false }, page.Map.Select(m => m.IsFree));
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
    public async Task Each_operation_is_offered_beside_what_it_acts_on_and_nowhere_else()
    {
        var (page, _) = await Page();
        Assert.False(page.HasSelection);
        Assert.Empty(page.PartActions);
        Assert.Equal(new[] { "Initialize", "ConvertStyle", "Clear" }, Keys(page.DiskActions));

        page.SelectedPart = page.Map[1];
        Assert.True(page.HasSelection);
        Assert.Same(page.Partitions[0], page.SelectedPartition);
        var onPartition = Keys(page.PartActions);
        Assert.Equal(new[] { "Resize", "Format", "SetLetter", "SetLabel", "Delete" }, onPartition);

        page.SelectedPart = page.Map[0];
        Assert.True(page.HasSelection);
        Assert.Null(page.SelectedPartition); // free space is no partition: Install and a partition's operations have nothing to act on
        var onFree = Keys(page.PartActions);
        Assert.Equal(new[] { "Create", "CreateEsp" }, onFree);

        // Every operation the page has is reachable, from exactly one place.
        var offered = onPartition.Concat(onFree).Concat(Keys(page.DiskActions)).ToArray();
        Assert.Equal(Keys(page.Operations).Order(), offered.Order());
        Assert.Equal(10, offered.Distinct().Count());

        // The button's text is the operation's short name, the form's title its full one, each of the same operation.
        Assert.Equal(Txt.PartsOps.Select(o => o.Key), Txt.PartsOpsShort.Select(o => o.Key));
        Assert.All(page.Operations, o =>
        {
            Assert.Equal(Txt.PartsOps.Single(x => x.Key == o.Key).Label, o.Label);
            Assert.Equal(Txt.PartsOpsShort.Single(x => x.Key == o.Key).Label, o.Short);
        });
    }

    [Fact]
    public async Task Choosing_an_operation_opens_its_form_and_another_selection_or_disk_closes_it()
    {
        var (page, _) = await Page();
        Assert.False(page.FormOpen);
        page.SelectedPart = page.Map[1];
        var format = page.PartActions.Single(a => a.Key == "Format");
        Assert.True(page.ChooseCommand.CanExecute(format));
        page.ChooseCommand.Execute(format);
        Assert.True(page.FormOpen);
        Assert.Same(format, page.Operation);
        Assert.False(page.HasPlan); // choosing plans nothing

        page.SelectedPart = page.Map[0];
        Assert.False(page.FormOpen);
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        Assert.False(page.ShowWhere); // Format acts on the partition chosen
        Pick(page, page.PartActions, "Create");
        Assert.True(page.FormOpen);
        Assert.True(page.ShowWhere);  // Create goes where Windows puts it: the form says so
        Assert.Contains(nameof(page.ShowWhere), told);
        Pick(page, page.PartActions, "CreateEsp");
        Assert.True(page.ShowWhere);
        Pick(page, page.PartActions, "Create");
        page.SelectedPart = page.Map[2];
        Assert.False(page.FormOpen);
        Pick(page, page.PartActions, "Create"); // the operation that already was the chosen one
        Assert.True(page.FormOpen);

        // A disk's own operation, nothing chosen on the map; another disk closes its form.
        page.SelectedPart = null;
        Assert.False(page.FormOpen);
        Pick(page, page.DiskActions, "Initialize");
        Assert.True(page.FormOpen);
        Assert.True(page.ShowStyle);
        page.SelectedDisk = page.Disks[0];
        Assert.False(page.FormOpen);
        Assert.Null(page.SelectedPart);

        // Show plan asked for with the form shut (the probe, a test) opens it: the plan is never drawn in a card that is not there.
        page.ShowPlanCommand.Execute(null);
        Assert.True(page.FormOpen);
    }

    [Fact]
    public async Task A_plan_shown_and_typed_is_dropped_by_any_other_selection_or_operation()
    {
        var (page, host) = await Page();

        // A partition's plan, then free space chosen.
        page.SelectedPart = page.Map[1];
        Pick(page, page.PartActions, "Format");
        PlanAndType(page);
        page.SelectedPart = page.Map[0];
        AssertNothingToApply(page);

        // Free space's plan, then another stretch of free space (no partition before or after).
        Pick(page, page.PartActions, "Create");
        PlanAndType(page);
        page.SelectedPart = page.Map[4];
        AssertNothingToApply(page);

        // The disk's own plan with nothing chosen, then free space chosen (no partition before or after).
        page.SelectedPart = null;
        Pick(page, page.DiskActions, "Clear");
        PlanAndType(page);
        page.SelectedPart = page.Map[0];
        AssertNothingToApply(page);

        // Another operation for the same selection.
        Pick(page, page.PartActions, "Create");
        PlanAndType(page);
        Pick(page, page.PartActions, "CreateEsp");
        AssertNothingToApply(page);

        // The same operation chosen again.
        PlanAndType(page);
        Pick(page, page.PartActions, "CreateEsp");
        AssertNothingToApply(page);

        // The partition set from outside the map (Install's target is the same selection).
        PlanAndType(page);
        page.SelectedPartition = page.Partitions[1];
        AssertNothingToApply(page);

        page.ApplyCommand.Execute(null);
        page.InstallCommand.Execute(null);
        Assert.Empty(host.Applied);
        Assert.Empty(host.Installs);
    }

    [Fact]
    public async Task The_partition_and_the_map_s_piece_are_one_selection_and_the_page_is_told()
    {
        var (page, _) = await Page();
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName!);

        page.Partitions[1].Partition.SizeRemaining = 100L << 20;
        page.SelectedPartition = page.Partitions[1];
        Assert.Same(page.Map[3], page.SelectedPart);
        Assert.Equal(page.Partitions[1].Title, page.SelectionTitle);
        Assert.Equal($"{page.Partitions[1].Details} · {DiskInfo.SizeText(100L << 20)} {Txt.PartsFree}", page.SelectionDetails);
        Assert.Equal(Txt.InstallTargetIs(page.Partitions[1].Title), page.InstallTargetText);
        foreach (var name in new[] { nameof(page.SelectedPart), nameof(page.SelectedPartition), nameof(page.HasSelection), nameof(page.SelectionTitle), nameof(page.SelectionDetails),
                     nameof(page.PartActions), nameof(page.InstallTargetText) })
            Assert.Contains(name, told);

        // Free space: the line says the disk's largest free block (Windows chooses where a new partition goes), and Install has no target.
        told.Clear();
        page.SelectedPart = page.Map[2];
        Assert.Null(page.SelectedPartition);
        Assert.Equal(Txt.PartsFreeSpace, page.SelectionTitle);
        Assert.Equal(Txt.PartsLargestFree(DiskInfo.SizeText(500 * GB)), page.SelectionDetails);
        Assert.Equal(Txt.PartsSelectPartition, page.InstallTargetText);
        Assert.Contains(nameof(page.SelectedPartition), told);
        Assert.Contains(nameof(page.InstallTargetText), told);

        page.SelectedPartition = null;
        Assert.Null(page.SelectedPart);
        Assert.False(page.HasSelection);
        Assert.Null(page.SelectionTitle);
        Assert.Null(page.SelectionDetails);

        // A new disk: its own map, nothing chosen on it.
        told.Clear();
        page.SelectedPart = page.Map[1];
        page.SelectedDisk = page.Disks[0];
        Assert.Contains(nameof(page.Map), told);
        Assert.Null(page.SelectedPart);
        Assert.Null(page.SelectedPartition);
        Assert.Equal(2, page.Map.Count);
    }

    [Fact]
    public async Task The_plan_and_its_refusal_are_drawn_where_they_were_asked_for()
    {
        var (page, _) = await Page();
        bool? change = null, install = null; // what the page said last, when it told of each
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.ShowsChangePlan)) change = page.ShowsChangePlan;
            if (e.PropertyName == nameof(page.ShowsInstallPlan)) install = page.ShowsInstallPlan;
        };
        Assert.False(page.ShowsChangePlan || page.ShowsInstallPlan);

        Choose(page, "Create");
        page.ShowPlanCommand.Execute(null);
        Assert.True(page.HasPlan);
        Assert.Equal((true, false), (page.ShowsChangePlan, page.ShowsInstallPlan));
        Assert.Equal((true, false), (change, install));

        // An install with no partition chosen: only a refusal, in Install Windows.
        page.ImageFile = @"D:\iso\sources\install.wim";
        Assert.Equal((false, false), (change, install)); // the form changed: nothing is drawn any more
        page.ShowInstallPlanCommand.Execute(null);
        Assert.False(page.HasPlan);
        Assert.NotNull(page.Refusal);
        Assert.Equal((false, true), (page.ShowsChangePlan, page.ShowsInstallPlan));
        Assert.Equal((false, true), (change, install));

        page.SelectedPartition = page.Partitions[0];
        Assert.Equal((false, false), (change, install));
        page.ShowInstallPlanCommand.Execute(null);
        Assert.True(page.InstallPlanned);
        Assert.Equal((false, true), (page.ShowsChangePlan, page.ShowsInstallPlan));
        Assert.Equal((false, true), (change, install));

        // A change that is only refused (nothing to delete), in the operation's form.
        page.SelectedPart = null;
        Choose(page, "Delete");
        page.ShowPlanCommand.Execute(null);
        Assert.False(page.HasPlan);
        Assert.Equal(Txt.PartsSelectPartition, page.Refusal);
        Assert.Equal((true, false), (page.ShowsChangePlan, page.ShowsInstallPlan));
        Assert.Equal((true, false), (change, install));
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
    public void The_template_binds_each_dangerous_command_once_under_its_own_condition()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PartitionsTemplates.xaml");
        static string[] Elements(string xaml, string tag, string with) =>
            System.Text.RegularExpressions.Regex.Matches(xaml, "<" + tag + @"\b[^>]*" + System.Text.RegularExpressions.Regex.Escape(with) + "[^>]*>").Select(m => m.Value).ToArray();

        // Apply runs the change only for a change's plan, the install only for an install's plan; one typed-confirmation box feeds both.
        Assert.Contains("Visibility=\"{Binding ChangePlanned,", Assert.Single(Elements(xaml, "Button", "Command=\"{Binding ApplyCommand}\"")));
        Assert.Contains("Visibility=\"{Binding InstallPlanned,", Assert.Single(Elements(xaml, "Button", "Command=\"{Binding InstallCommand}\"")));
        Assert.Contains("AutomationProperties.Name=\"{Binding ConfirmPrompt}\"", Assert.Single(Elements(xaml, "TextBox", "{Binding Typed,")));
        var plans = Elements(xaml, "ContentControl", "ContentTemplate=\"{StaticResource PartsConfirm}\"");
        Assert.Equal(2, plans.Length);
        Assert.Contains("Visibility=\"{Binding ShowsChangePlan,", plans[0]);
        Assert.Contains("Visibility=\"{Binding ShowsInstallPlan,", plans[1]);

        // Restart is offered only after the driver was turned on or Windows was installed. (No test runs it: it restarts the PC.)
        var restarts = Elements(xaml, "Button", "Command=\"{Binding RestartCommand}\"");
        Assert.Equal(2, restarts.Length);
        Assert.Contains("Visibility=\"{Binding StorageRestart,", restarts[0]);
        Assert.Contains("Visibility=\"{Binding Installed,", restarts[1]);
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding EnableStorageCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding ShowPlanCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding ShowInstallPlanCommand}\""));
        Assert.Single(Elements(xaml, "Button", "Command=\"{Binding BrowseCommand}\""));

        // An operation's button only chooses it (opens its form).
        var action = Assert.Single(Elements(xaml, "Button", "Content=\"{Binding Short}\""));
        Assert.Contains("Command=\"{Binding DataContext.ChooseCommand,", action);
        Assert.Contains("CommandParameter=\"{Binding}\"", action);
        Assert.Single(Elements(xaml, "ItemsControl", "ItemsSource=\"{Binding DiskActions}\""));
        Assert.Single(Elements(xaml, "ItemsControl", "ItemsSource=\"{Binding PartActions}\""));

        // The map: the chosen piece is the page's selection, a piece's width follows its size.
        var map = Assert.Single(Elements(xaml, "ListBox", "ItemsSource=\"{Binding Map}\""));
        Assert.Contains("SelectedItem=\"{Binding SelectedPart, Mode=TwoWay}\"", map);
        Assert.Contains("<Setter Property=\"w:WeightedRow.Weight\" Value=\"{Binding Weight}\" />", xaml);
        Assert.Contains("SelectedItem=\"{Binding SelectedDisk, Mode=TwoWay}\"", Assert.Single(Elements(xaml, "ListBox", "ItemsSource=\"{Binding Disks}\"")));

        // The Windows disk's guard is a switch with its explanation; Install Windows is a closed group that says where Windows would go.
        var advanced = Assert.Single(Elements(xaml, "CheckBox", "IsChecked=\"{Binding Advanced}\""));
        Assert.Contains("Style=\"{StaticResource Switch}\"", advanced);
        Assert.Contains("AutomationProperties.HelpText=\"{x:Static t:Txt.PartsAdvancedTooltip}\"", advanced);
        var installGroup = Assert.Single(Elements(xaml, "Expander", "Header=\"{x:Static t:Txt.PartsInstall}\""));
        Assert.DoesNotContain("IsExpanded", installGroup);
        Assert.Contains("Text=\"{Binding InstallTargetText}\"", xaml);
        Assert.Contains("Visibility=\"{Binding FormOpen,", xaml);

        // Every field is still there, each in a row of its own that shows only for the operations (or the install target) that use it.
        var rows = System.Text.RegularExpressions.Regex.Matches(xaml, @"<Border Style=""\{StaticResource FieldRow\}""[^>]*>.*?</Border>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => m.Value).ToArray();
        void Field(string input, string? shownWhen)
        {
            var row = Assert.Single(rows, r => r.Contains(input));
            var opening = row[..row.IndexOf('>')];
            if (shownWhen is null) Assert.DoesNotContain("Visibility=", opening);
            else Assert.Contains($"Visibility=\"{{Binding {shownWhen}, Converter={{StaticResource BoolToVis}}}}\"", opening);
        }
        Field("Text=\"{Binding Size, UpdateSourceTrigger=PropertyChanged}\"", "ShowSize");
        Field("ItemsSource=\"{Binding FileSystems}\" SelectedItem=\"{Binding FileSystem}\"", "ShowFileSystem");
        Field("Text=\"{Binding Label, UpdateSourceTrigger=PropertyChanged}\"", "ShowLabel");
        Field("ItemsSource=\"{Binding Letters}\" SelectedItem=\"{Binding Letter}\"", "ShowLetter");
        Field("ItemsSource=\"{Binding Styles}\" SelectedItem=\"{Binding Style}\"", "ShowStyle");
        Field("ItemsSource=\"{Binding InstallModes}\" SelectedIndex=\"{Binding InstallMode}\"", null);
        Field("Text=\"{Binding ImageFile, UpdateSourceTrigger=PropertyChanged}\"", null);
        Field("Text=\"{Binding Index, UpdateSourceTrigger=PropertyChanged}\"", "ToPartition");
        Field("ItemsSource=\"{Binding Partitions}\" SelectedItem=\"{Binding BootPartition}\"", "ToPartition");
        Field("Text=\"{Binding InstallTargetText}\"", "ToPartition");
        Assert.Contains("Style=\"{StaticResource CardTitle}\" Text=\"{Binding Operation.Label}\"", Assert.Single(Elements(xaml, "TextBlock", "{Binding Operation.Label}")));
        // A new partition's form says that Windows picks the free block (the map only shows where free space is).
        var where = Assert.Single(Elements(xaml, "ContentControl", "Content=\"{x:Static t:Txt.PartsCreateWhere}\""));
        Assert.Contains("ContentTemplate=\"{StaticResource NoteIcon}\"", where);
        Assert.Contains("Visibility=\"{Binding ShowWhere, Converter={StaticResource BoolToVis}}\"", where);

        // What is in sight follows the selection: the chosen piece's line with its operations, or the hint; the card itself only with a disk.
        Assert.Single(Elements(xaml, "DockPanel", "Visibility=\"{Binding HasSelection, Converter={StaticResource BoolToVis}}\""));
        Assert.Contains("Visibility=\"{Binding HasSelection, Converter={StaticResource InverseBoolToVis}}\"", Assert.Single(Elements(xaml, "TextBlock", "{x:Static t:Txt.PartsPickHint}")));
        Assert.Contains("Visibility=\"{Binding HasNoPartitions, Converter={StaticResource BoolToVis}}\"", Assert.Single(Elements(xaml, "TextBlock", "{x:Static t:Txt.PartsNoPartitions}")));
        Assert.Contains("<DataTrigger Binding=\"{Binding SelectedDisk}\" Value=\"{x:Null}\"><Setter Property=\"Visibility\" Value=\"Collapsed\" /></DataTrigger>", xaml);

        // No explanation was deleted: each is a tooltip or behind an (i).
        Assert.Contains("ToolTip=\"{x:Static t:Txt.PartsAdvancedTooltip}\"", xaml);
        Assert.Contains("ToolTip=\"{x:Static t:Txt.PartsResizeHint}\"", xaml);
        Assert.Contains("Content=\"{x:Static t:Txt.InstallLimits}\" ContentTemplate=\"{StaticResource NoteIcon}\"", xaml);
        Assert.Contains("{x:Static t:Txt.PartsStorageOff}", xaml);
    }
}
