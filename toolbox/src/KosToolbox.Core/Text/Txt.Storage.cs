using System.Globalization;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Storage page (disk usage and cleanup).</summary>
public static partial class Txt
{
    public static string PageStorage => L("Storage", "Storage");
    public static string PageStorageSubtitle => L("What uses your disk space, and junk files you can delete.", "What uses your disk space, and junk files you can delete.");
    public static string TabDiskUsage => L("Disk usage", "Disk usage");
    public static string TabCleanup => L("Cleanup", "Cleanup");

    /// <summary>Human-readable size in base 1024 (like Explorer).</summary>
    public static string Size(long bytes)
    {
        string[] units = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes:N0} bytes" : v.ToString(v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + units[i];
    }

    // ---------- disk usage ----------
    public static string Scan => L("Scan", "Scan");
    public static string Up => L("Up", "Up");
    public static string ShowInExplorer => L("Show in Explorer", "Show in Explorer");
    public static string LargestFiles => L("Largest files", "Largest files");
    public static string Folders => L("Folders", "Folders");
    public static string ColSize => L("Size", "Size");
    public static string ColFiles => L("Files", "Files");
    public static string ColPath => L("Path", "Path");
    public static string DriveOrFolder => L("Drive", "Drive");
    public static string ChooseFolder => L("Folder…", "Folder…");
    public static string DiskNote => L("Sizes are file sizes, not size on disk. Junctions, symbolic links and cloud-only files aren't counted. Double-click a folder to open it. Nothing is deleted here.", "Sizes are file sizes, not size on disk. Junctions, symbolic links and cloud-only files aren't counted. Double-click a folder to open it. Nothing is deleted here.");
    public static string DriveLabel(string name, string label, long free, long total) => L($"{name.TrimEnd('\\')}{(label.Length > 0 ? " · " + label : "")} · {Size(free)} free of {Size(total)}", $"{name.TrimEnd('\\')}{(label.Length > 0 ? " · " + label : "")} · {Size(free)} free of {Size(total)}");
    public static string Scanning(long files, string folder) => L($"Scanning… {files:N0} files · {folder}", $"Scanning… {files:N0} files · {folder}");
    public static string ScanDone(long files, long bytes, int skipped, TimeSpan time, bool fromMft = false) =>
        $"{files:N0} files, {Size(bytes)}, in {time.TotalSeconds:0.0} s{(fromMft ? " (from the file table)" : "")}." + (skipped > 0 ? fromMft ? $" {skipped:N0} entries inside links and cloud folders weren't counted." : $" {skipped:N0} folders couldn't be read{(Execution.Elevation.IsAdmin ? "" : " (run as administrator to include them)")}." : "");
    public static string ScanCancelled => L("Scan cancelled.", "Scan cancelled.");
    public static string MenuShowInExplorer => L("Show in Explorer", "Show in Explorer");
    public static string MenuRecycle => L("Move to Recycle Bin", "Move to Recycle Bin");
    public static string MenuDelete => L("Delete permanently", "Delete permanently");
    public static string StorageDeleteNotAPath => L("that isn't a full path.", "that isn't a full path.");
    public static string StorageDeleteDrive => L("a whole drive isn't deleted from here.", "a whole drive isn't deleted from here.");
    public static string StorageDeleteInsideWindows => L("Windows' own files aren't deleted from here (only the contents of its Temp folder).", "Windows' own files aren't deleted from here (only the contents of its Temp folder).");
    public static string StorageDeleteCancelled => L("Windows cancelled it (it would have deleted the file for good).", "Windows cancelled it (it would have deleted the file for good).");
    public static string StorageDeleteSystemItem(string name) => L($"{name} belongs to Windows and isn't deleted from here.", $"{name} belongs to Windows and isn't deleted from here.");
    public static string StorageDeleteProtected(string name) => L($"{name} (or what it holds) is a folder Windows or the toolbox needs, so it isn't deleted from here.", $"{name} (or what it holds) is a folder Windows or the toolbox needs, so it isn't deleted from here.");
    public static string MapRecycled(string name, long bytes) => L($"{name} ({Size(bytes)}) moved to the Recycle Bin.", $"{name} ({Size(bytes)}) moved to the Recycle Bin.");
    public static string MapDeleted(string name, long bytes) => L($"{name} ({Size(bytes)}) deleted for good.", $"{name} ({Size(bytes)}) deleted for good.");
    public static string MapDeleteFailed(string name, string message) => L($"{name} wasn't deleted completely: {message} Scan again to see what is left.", $"{name} wasn't deleted completely: {message} Scan again to see what is left.");
    public static string ViewList => L("List", "List");
    public static string ViewMap => L("Map", "Map");
    public static string TreemapFiles => L("files here", "files here");
    public static string MapNote => L("Each rectangle is a folder, as big as its size; inside it, its own biggest folders. Click a folder to open it, right-click to show it in Explorer.", "Each rectangle is a folder, as big as its size; inside it, its own biggest folders. Click a folder to open it, right-click to show it in Explorer.");
    public static string ScanFailed(string message) => L($"The scan failed: {message}", $"The scan failed: {message}");
    public static string FolderSummary(string path, long bytes, long files) => L($"{path} · {Size(bytes)} · {files:N0} files", $"{path} · {Size(bytes)} · {files:N0} files");

    // ---------- cleanup ----------
    public static string CleanupNote => L("Deletes files only in the locations listed for each category. Files in use are skipped and the folders themselves stay. Deleted files don't go to the Recycle Bin. KOS cleanup (Tools › Maintenance) also clears logs and old devices.", "Deletes files only in the locations listed for each category. Files in use are skipped and the folders themselves stay. Deleted files don't go to the Recycle Bin. KOS cleanup (Tools › Maintenance) also clears logs and old devices.");
    public static string Analyze => L("Analyze", "Analyze");
    public static string CleanSelected => L("Clean selected", "Clean selected");
    public static string Measuring => L("Measuring…", "Measuring…");
    public static string Cleaning => L("Deleting…", "Deleting…");
    public static string AdminBadge => L("Administrator", "Administrator");
    public static string SizeNotMeasured => L("Not measured", "Not measured");
    public static string SizeNeedsAdmin => L("Some folders need administrator to read", "Some folders need administrator to read");
    public static string CleanupNothingSelected => L("Select the categories to clean first.", "Select the categories to clean first.");
    public static string CleanupSize(long bytes, long files, bool complete) => $"{Size(bytes)} · {files:N0} files" + (complete ? "" : " · at least");
    public static string CleanupDone(long freed, long left) =>
        $"{Size(freed)} freed (measured again after cleaning)." + (left > 0 ? $" {left:N0} files are still there (in use or protected)." : "");
    public static string CleanupFailed(string message) => L($"Cleanup failed: {message}", $"Cleanup failed: {message}");

    public static string JunkUserTemp => L("Your temporary files", "Your temporary files");
    public static string JunkUserTempDetail => L("%TEMP%. Files changed in the last hour are kept, since programs may still be using them.", "%TEMP%. Files changed in the last hour are kept, since programs may still be using them.");
    public static string JunkWindowsTemp => L("Windows temporary files", "Windows temporary files");
    public static string JunkWindowsTempDetail => L(@"C:\Windows\Temp. Files changed in the last hour are kept.", @"C:\Windows\Temp. Files changed in the last hour are kept.");
    public static string JunkThumbnails => L("Thumbnail cache", "Thumbnail cache");
    public static string JunkThumbnailsDetail => L("Explorer's picture and video thumbnails (thumbcache_*.db). Files Explorer has open are skipped; thumbnails are rebuilt when needed.", "Explorer's picture and video thumbnails (thumbcache_*.db). Files Explorer has open are skipped; thumbnails are rebuilt when needed.");
    public static string JunkInetCache => L("Internet cache", "Internet cache");
    public static string JunkInetCacheDetail => L("INetCache used by Windows components and older apps. Browsers keep their own caches.", "INetCache used by Windows components and older apps. Browsers keep their own caches.");
    public static string JunkUserCrash => L("Your crash dumps and error reports", "Your crash dumps and error reports");
    public static string JunkUserCrashDetail => L(@"CrashDumps and Windows Error Reporting files in your AppData\Local.", @"CrashDumps and Windows Error Reporting files in your AppData\Local.");
    public static string JunkSystemCrash => L("System crash dumps and error reports", "System crash dumps and error reports");
    public static string JunkSystemCrashDetail => L("Minidump, MEMORY.DMP, LiveKernelReports and the shared Windows Error Reporting queue and archive. Delete them only if you don't need to investigate a crash.", "Minidump, MEMORY.DMP, LiveKernelReports and the shared Windows Error Reporting queue and archive. Delete them only if you don't need to investigate a crash.");
    public static string JunkShaderCache => L("Shader caches", "Shader caches");
    public static string JunkShaderCacheDetail => L("DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first launch afterwards can stutter.", "DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first launch afterwards can stutter.");
    public static string JunkWuDownloads => L("Windows Update downloads", "Windows Update downloads");
    public static string JunkWuDownloadsDetail => L(@"SoftwareDistribution\Download. Don't clean while updates are installing; Windows downloads again what it still needs.", @"SoftwareDistribution\Download. Don't clean while updates are installing; Windows downloads again what it still needs.");
    public static string JunkWindowsLogs => L("Windows logs", "Windows logs");
    public static string JunkWindowsLogsDetail => L(@"C:\Windows\Logs: servicing (CBS, DISM), setup, update and other Windows logs. Logs in use are skipped; they only matter for troubleshooting.", @"C:\Windows\Logs: servicing (CBS, DISM), setup, update and other Windows logs. Logs in use are skipped; they only matter for troubleshooting.");
    public static string JunkDeliveryOptimization => L("Delivery Optimization cache", "Delivery Optimization cache");
    public static string JunkDeliveryOptimizationDetail => L(@"SoftwareDistribution\DeliveryOptimization: update and Store files kept to share with other PCs.", @"SoftwareDistribution\DeliveryOptimization: update and Store files kept to share with other PCs.");
    public static string JunkPatchCache => L("Windows Installer patch cache", "Windows Installer patch cache");
    public static string JunkPatchCacheDetail => L(@"C:\Windows\Installer\$PatchCache$: copies kept for removing Office and other MSI updates. Afterwards, removing such an update may ask for the original installer.", @"C:\Windows\Installer\$PatchCache$: copies kept for removing Office and other MSI updates. Afterwards, removing such an update may ask for the original installer.");
    public static string JunkWindowsOld => L("Previous Windows installation", "Previous Windows installation");
    public static string JunkWindowsOldDetail => L(@"C:\Windows.old, left by a Windows upgrade or reinstall: going back to that version is no longer possible afterwards. Windows' own Disk Cleanup handler (Previous Installations) removes it; a Windows.old that is a link or isn't owned by Windows is refused.", @"C:\Windows.old, left by a Windows upgrade or reinstall: going back to that version is no longer possible afterwards. Windows' own Disk Cleanup handler (Previous Installations) removes it; a Windows.old that is a link or isn't owned by Windows is refused.");
    public static string CleanupHandlerMissing(string handler) => L($"Windows' Disk Cleanup handler \"{handler}\" isn't on this installation.", $"Windows' Disk Cleanup handler \"{handler}\" isn't on this installation.");
    public static string JunkPrefetch => L("Prefetch", "Prefetch");
    public static string JunkPrefetchDetail => L("Prefetch files (*.pf). Windows recreates them; programs can start a little slower until it does.", "Prefetch files (*.pf). Windows recreates them; programs can start a little slower until it does.");
    public static string JunkRecycleBin => L("Recycle Bin", "Recycle Bin");
    public static string JunkRecycleBinDetail => L("Empties the Recycle Bin on every drive.", "Empties the Recycle Bin on every drive.");
}
