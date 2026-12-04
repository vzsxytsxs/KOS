using KosToolbox.Core.Partitions;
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
}
