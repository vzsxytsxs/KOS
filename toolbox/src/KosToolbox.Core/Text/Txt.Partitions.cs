namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Partitions page (partitioner v1 and Windows install) ----------
    public const string PagePartitions = "Partitions";
    public const string PagePartitionsSubtitle = "Disks and partitions through Windows' own storage API: create, delete, format, shrink, extend, letter, label, MBR/GPT and EFI partition; install Windows to a partition or prepare a USB stick. Every change shows its plan first and asks you to type the disk to confirm.";
    public const string PartsDisks = "Disks", PartsPartitions = "Partitions", PartsChange = "Change", PartsInstall = "Install Windows";
    public const string PartsReading = "Reading the disks…", PartsApplying = "Applying the change…", PartsInstalling = "Installing… (applying an image takes several minutes)";
    public const string PartsNoPartitions = "No partitions: the disk is empty or not initialized.";
    public const string PartsFree = "free", PartsWindowsTag = "Windows";
    public static string PartsDiskTitle(int n, string name) => $"Disk {n} · {name}";
    public const string PartsIsoFilter = "ISO (*.iso)|*.iso", PartsImageFilter = "Windows image (*.wim;*.esd)|*.wim;*.esd";
    public const string PartsAdvanced = "Advanced mode: allow changes on the disk Windows runs from";
    public const string PartsAdvancedTooltip = "Without it, the disk Windows runs from is never changed. Even with it, the partitions Windows runs from can't be deleted, formatted or cleared.";
    public const string PartsOperation = "Operation", PartsSizeGb = "Size (GB, empty = all free space)", PartsNewSizeGb = "New size (GB)", PartsFileSystem = "File system",
        PartsLabel = "Label", PartsLetter = "Letter", PartsStyle = "Partition style", PartsAutoLetter = "Free letter", PartsNoLetter = "None";
    public const string PartsShowPlan = "Show plan", PartsApply = "Apply", PartsPlanTitle = "Plan (nothing is changed yet)";
    public static string PartsTypeToConfirm(string text) => $"Type {text} to confirm";
    public const string PartsSelectDisk = "Select a disk.", PartsSelectPartition = "Select a partition of the disk first.";
    public const string PartsBadSize = "Type the size in GB, for example 100 or 250.5.";
    public const string PartsChanged = "Done: the disks were read again.";
    public static string PartsFailed(string why) => $"Not changed: {why}";
    public static string PartsNoResult(string folder) => $"The elevated process wrote no result: see its log in {folder}.";
    public const string PartsResizeHint = "Shrink frees space at the end of the partition; extend uses the free space right after it.";

    public static readonly (string Key, string Label)[] PartsOps =
    {
        ("Create", "Create a partition"), ("CreateEsp", "Create an EFI system partition"), ("Delete", "Delete the partition"), ("Format", "Format the partition"),
        ("Resize", "Shrink or extend the partition"), ("SetLetter", "Change the letter"), ("SetLabel", "Rename (label)"),
        ("Initialize", "Initialize the disk"), ("ConvertStyle", "Convert the empty disk (MBR ↔ GPT)"), ("Clear", "Clear the disk (every partition)"),
    };

    public const string InstallTo = "Install to", InstallToPartition = "A partition (DISM + boot entry)", InstallToUsb = "A USB stick";
    public const string InstallImage = "Image (install.wim or install.esd)", InstallIso = "ISO to copy (optional)", InstallIndex = "Edition (index)",
        InstallBoot = "Boot partition", InstallBrowse = "Browse…", InstallTarget = "Windows goes to the selected partition.";
    public const string InstallRestart = "Restart now";
    public const string PartsStorageOff = "Windows' storage API lists no disk while the Storage Spaces driver (spaceport) is turned off, and KOS turns it off. Turn it on and restart to manage disks here (Services › Storage can turn it off again).";
    public const string PartsStorageTurnOn = "Turn on the Storage Spaces driver";
    public const string PartsStorageOn = "The Storage Spaces driver starts at the next restart: restart, then come back to this page.";
    public const string PartsStorageNotOn = "The Storage Spaces driver wasn't turned on: see Services › Storage.";
    public const string BuilderReadDisks = "Read disks";
    public const string BuilderPartitionsNote = "Prepare a disk, apply the built image's install.wim/esd to a partition, or copy the ISO to a USB stick. The disks are read only when you ask.";
    public const string InstallDone = "Windows was applied and bcdboot wrote its boot files to the chosen boot partition (the default doesn't change). On a disk of its own, start it from the firmware's boot menu by choosing that disk; whether the firmware also lists a named entry depends on the firmware.";
    public const string UsbDone = "The USB stick is ready.";
    public const string InstallLimits = "Limits: BitLocker volumes are refused (decrypt first); Secure Boot needs the image's own signed boot files (bcdboot copies them); the EFI system partition needs about 100 MB free per Windows; a USB stick is FAT32 (up to 32 GB used, install.wim over 4 GB is split).";
}
