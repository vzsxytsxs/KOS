namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Partitions page (partitioner v1 and Windows install) ----------
    public static string PagePartitions => L("Partitions", "Partitions");
    public static string PagePartitionsSubtitle => L("Disks and partitions through Windows' own storage API: create, delete, format, shrink, extend, letter, label, MBR/GPT and EFI partition; install Windows to a partition or prepare a USB stick. Every change shows its plan first and asks you to type the disk to confirm.", "Disks and partitions through Windows' own storage API: create, delete, format, shrink, extend, letter, label, MBR/GPT and EFI partition; install Windows to a partition or prepare a USB stick. Every change shows its plan first and asks you to type the disk to confirm.");
    public static string PartsDisks => L("Disks", "Disks");
    public static string PartsPartitions => L("Partitions", "Partitions");
    public static string PartsChange => L("Change", "Change");
    public static string PartsInstall => L("Install Windows", "Install Windows");
    public static string PartsReading => L("Reading the disks…", "Reading the disks…");
    public static string PartsApplying => L("Applying the change…", "Applying the change…");
    public static string PartsInstalling => L("Installing… (applying an image takes several minutes)", "Installing… (applying an image takes several minutes)");
    public static string PartsNoPartitions => L("No partitions: the disk is empty or not initialized.", "No partitions: the disk is empty or not initialized.");
    public static string PartsFree => L("free", "free");
    public static string PartsWindowsTag => L("Windows", "Windows");
    public static string PartsDiskTitle(int n, string name) => L($"Disk {n} · {name}", $"Disk {n} · {name}");
    public static string PartsIsoFilter => L("ISO (*.iso)|*.iso", "ISO (*.iso)|*.iso");
    public static string PartsImageFilter => L("Windows image (*.wim;*.esd)|*.wim;*.esd", "Windows image (*.wim;*.esd)|*.wim;*.esd");
    public static string PartsAdvanced => L("Advanced mode: allow changes on the disk Windows runs from", "Advanced mode: allow changes on the disk Windows runs from");
    public static string PartsAdvancedTooltip => L("Without it, the disk Windows runs from is never changed. Even with it, the partitions Windows runs from can't be deleted, formatted or cleared.", "Without it, the disk Windows runs from is never changed. Even with it, the partitions Windows runs from can't be deleted, formatted or cleared.");
    public static string PartsOperation => L("Operation", "Operation");
    public static string PartsSizeGb => L("Size (GB, empty = all free space)", "Size (GB, empty = all free space)");
    public static string PartsNewSizeGb => L("New size (GB)", "New size (GB)");
    public static string PartsFileSystem => L("File system", "File system");
    public static string PartsLabel => L("Label", "Label");
    public static string PartsLetter => L("Letter", "Letter");
    public static string PartsStyle => L("Partition style", "Partition style");
    public static string PartsAutoLetter => L("Free letter", "Free letter");
    public static string PartsNoLetter => L("None", "None");
    public static string PartsShowPlan => L("Show plan", "Show plan");
    public static string PartsApply => L("Apply", "Apply");
    public static string PartsPlanTitle => L("Plan (nothing is changed yet)", "Plan (nothing is changed yet)");
    public static string PartsTypeToConfirm(string text) => L($"Type {text} to confirm", $"Type {text} to confirm");
    public static string PartsSelectDisk => L("Select a disk.", "Select a disk.");
    public static string PartsSelectPartition => L("Select a partition of the disk first.", "Select a partition of the disk first.");
    public static string PartsBadSize => L("Type the size in GB, for example 100 or 250.5.", "Type the size in GB, for example 100 or 250.5.");
    public static string PartsChanged => L("Done: the disks were read again.", "Done: the disks were read again.");
    public static string PartsFailed(string why) => L($"Not changed: {why}", $"Not changed: {why}");
    public static string PartsNoResult(string folder) => L($"The elevated process wrote no result: see its log in {folder}.", $"The elevated process wrote no result: see its log in {folder}.");
    public static string PartsResizeHint => L("Shrink frees space at the end of the partition; extend uses the free space right after it.", "Shrink frees space at the end of the partition; extend uses the free space right after it.");

    public static readonly (string Key, string Label)[] PartsOps =
    {
        ("Create", "Create a partition"), ("CreateEsp", "Create an EFI system partition"), ("Delete", "Delete the partition"), ("Format", "Format the partition"),
        ("Resize", "Shrink or extend the partition"), ("SetLetter", "Change the letter"), ("SetLabel", "Rename (label)"),
        ("Initialize", "Initialize the disk"), ("ConvertStyle", "Convert the empty disk (MBR ↔ GPT)"), ("Clear", "Clear the disk (every partition)"),
    };

    public static string InstallTo => L("Install to", "Install to");
    public static string InstallToPartition => L("A partition (DISM + boot files)", "A partition (DISM + boot files)");
    public static string InstallToUsb => L("A USB stick", "A USB stick");
    public static string InstallImage => L("Image (install.wim or install.esd)", "Image (install.wim or install.esd)");
    public static string InstallIso => L("ISO to copy (optional)", "ISO to copy (optional)");
    public static string InstallIndex => L("Edition (index)", "Edition (index)");
    public static string InstallBoot => L("Boot partition", "Boot partition");
    public static string InstallBrowse => L("Browse…", "Browse…");
    public static string InstallTarget => L("Windows goes to the selected partition.", "Windows goes to the selected partition.");
    public static string InstallRestart => L("Restart now", "Restart now");
    public static string PartsStorageOff => L("Windows' storage API lists no disk while the Storage Spaces driver (spaceport) is turned off, and KOS turns it off. Turn it on and restart to manage disks here (Services › Storage can turn it off again).", "Windows' storage API lists no disk while the Storage Spaces driver (spaceport) is turned off, and KOS turns it off. Turn it on and restart to manage disks here (Services › Storage can turn it off again).");
    public static string PartsStorageTurnOn => L("Turn on the Storage Spaces driver", "Turn on the Storage Spaces driver");
    public static string PartsStorageOn => L("The Storage Spaces driver starts at the next restart: restart, then come back to this page.", "The Storage Spaces driver starts at the next restart: restart, then come back to this page.");
    public static string PartsStorageNotOn => L("The Storage Spaces driver wasn't turned on: see Services › Storage.", "The Storage Spaces driver wasn't turned on: see Services › Storage.");
    public static string BuilderReadDisks => L("Read disks", "Read disks");
    public static string BuilderPartitionsNote => L("Prepare a disk, apply the built image's install.wim/esd to a partition, or copy the ISO to a USB stick. The disks are read only when you ask.", "Prepare a disk, apply the built image's install.wim/esd to a partition, or copy the ISO to a USB stick. The disks are read only when you ask.");
    public static string InstallDone => L("Windows was applied and bcdboot wrote its boot files to the chosen boot partition (the default doesn't change). On a disk of its own, start it from the firmware's boot menu by choosing that disk; whether the firmware also lists a named entry depends on the firmware.", "Windows was applied and bcdboot wrote its boot files to the chosen boot partition (the default doesn't change). On a disk of its own, start it from the firmware's boot menu by choosing that disk; whether the firmware also lists a named entry depends on the firmware.");
    public static string UsbDone => L("The USB stick is ready.", "The USB stick is ready.");
    public static string InstallLimits => L("Limits: BitLocker volumes are refused (decrypt first); Secure Boot needs the image's own signed boot files (bcdboot copies them); the EFI system partition needs about 100 MB free per Windows; a USB stick is FAT32 (up to 32 GB used, install.wim over 4 GB is split).", "Limits: BitLocker volumes are refused (decrypt first); Secure Boot needs the image's own signed boot files (bcdboot copies them); the EFI system partition needs about 100 MB free per Windows; a USB stick is FAT32 (up to 32 GB used, install.wim over 4 GB is split).");
}
