namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- BIOS page (AMI SCEWIN) ----------
    public static string PageBios => L("BIOS", "BIOS");
    public static string PageBiosSubtitle => L("Read the BIOS (UEFI) settings with AMI SCEWIN, change them, and keep the previous settings as a backup at every change.", "Read the BIOS (UEFI) settings with AMI SCEWIN, change them, and keep the previous settings as a backup at every change.");
    public static string BiosTabSettings => L("Settings", "Settings");
    public static string BiosTabBackups => L("Backups", "Backups");
    public static string BiosRead => L("Read BIOS", "Read BIOS");
    public static string BiosOpenTools => L("Open tools folder", "Open tools folder");
    public static string BiosFilter => L("Filter settings", "Filter settings");
    public static string BiosReadTooltip => L("Runs SCEWIN (administrator) and saves every BIOS setting to nvram.txt. Nothing is written to the BIOS.", "Runs SCEWIN (administrator) and saves every BIOS setting to nvram.txt. Nothing is written to the BIOS.");
    public static string BiosReading => L("Reading the BIOS with SCEWIN…", "Reading the BIOS with SCEWIN…");
    public static string BiosWriting => L("Writing to the BIOS with SCEWIN…", "Writing to the BIOS with SCEWIN…");
    public static string BiosReadDone(int count) => L($"BIOS read: {count} settings saved to nvram.txt.", $"BIOS read: {count} settings saved to nvram.txt.");
    public static string BiosNotRead => L("The BIOS hasn't been read yet. Read BIOS saves all its settings to nvram.txt; SCEWIN needs administrator rights.", "The BIOS hasn't been read yet. Read BIOS saves all its settings to nvram.txt; SCEWIN needs administrator rights.");
    public static string BiosStatus(DateTime at, int count, string? crc, string? version) => L($"Read {at:g} · {count} settings · HIICrc32 {crc ?? "?"}{(version is null ? "" : $" · SCEWIN {version}")}", $"Read {at:g} · {count} settings · HIICrc32 {crc ?? "?"}{(version is null ? "" : $" · SCEWIN {version}")}");
    public static string BiosFewSettings(int count) =>
        $"SCEWIN found only {count} settings: this BIOS doesn't make the others available to Windows. On some ASUS and ASRock boards, " +
        "turning on Publish HII Resources or turning off Password protection of Runtime Variables in the BIOS makes them available.";
    public static string BiosOnlyNotDefault => L("Different from BIOS default", "Different from BIOS default");
    public static string BiosOnlyPending => L("Only pending changes", "Only pending changes");
    public static string BiosNoMatches => L("No settings match the filter.", "No settings match the filter.");
    public static string BiosCount(int shown, int total) => shown == total ? $"{total} settings" : $"{shown} of {total} settings";
    public static string BiosPending(int n, int invalid) => string.Join(" · ", new[]
    {
        n == 0 ? null : n == 1 ? "1 pending change" : $"{n} pending changes",
        invalid == 0 ? null : invalid == 1 ? "1 invalid value (fix or discard it to apply)" : $"{invalid} invalid values (fix or discard them to apply)",
    }.Where(s => s is not null));
    public static string BiosApplyNote => L("Nothing is written before Apply. The toolbox reads the BIOS again, saves the current settings as a backup, writes, and reads again to confirm. Restart for the BIOS to use them.", "Nothing is written before Apply. The toolbox reads the BIOS again, saves the current settings as a backup, writes, and reads again to confirm. Restart for the BIOS to use them.");
    public static string BiosDefault(string value) => L($"Default: {value}", $"Default: {value}");
    public static string BiosWas(string value) => L($"Was: {value}", $"Was: {value}");
    public static string BiosNotSet => L("Not set", "Not set");
    public static string BiosDiscardSetting => L("Discard this change", "Discard this change");
    public static string BiosNumberHint(int bytes) => L($"Whole number ({bytes} byte{(bytes == 1 ? "" : "s")}). The BIOS checks its own limits when it's written.", $"Whole number ({bytes} byte{(bytes == 1 ? "" : "s")}). The BIOS checks its own limits when it's written.");
    public static string BiosReadOnlyHint => L("Shown only: the toolbox doesn't change this kind of setting.", "Shown only: the toolbox doesn't change this kind of setting.");
    public static string BiosPendingName => L("BIOS settings", "BIOS settings");

    // recommended values
    public static string BiosRecommended => L("Recommended", "Recommended");
    public static string BiosOnlyNotRecommended => L("Not at recommended", "Not at recommended");
    public static string BiosRecommendedTooltip => L("Marks the KOS recommended value on every setting of this BIOS that has one, except the optional ones. Nothing is written before Apply.", "Marks the KOS recommended value on every setting of this BIOS that has one, except the optional ones. Nothing is written before Apply.");
    public static string BiosRecommendedUse => L("KOS recommended value: click to use it.", "KOS recommended value: click to use it.");
    public static string BiosRecommendedAlready => L("Everything is already at the recommended values.", "Everything is already at the recommended values.");
    public static string BiosRecommendedOptional => L("Optional, so Recommended leaves it out.", "Optional, so Recommended leaves it out.");
    public static string BiosRecommendedNewerRyzen => L("Ryzen 7000 and newer lose boost and performance with C-states off, so Auto is recommended here.", "Ryzen 7000 and newer lose boost and performance with C-states off, so Auto is recommended here.");
    public static string BiosRecommendedMarked(int n) => L($"{n} recommended setting{(n == 1 ? "" : "s")} marked. Review {(n == 1 ? "it" : "them")} and press Apply.", $"{n} recommended setting{(n == 1 ? "" : "s")} marked. Review {(n == 1 ? "it" : "them")} and press Apply.");
    /// <summary>"Recommended for Intel: 87 settings found in this BIOS, 12 differ (3 optional)."</summary>
    public static string BiosRecommendedStatus(string processor, int found, int differ, int optional) => L($"Recommended for {processor}: {found} setting{(found == 1 ? "" : "s")} found in this BIOS, {differ} differ{(optional == 0 ? "" : $" ({optional} optional, left out by Recommended)")}.", $"Recommended for {processor}: {found} setting{(found == 1 ? "" : "s")} found in this BIOS, {differ} differ{(optional == 0 ? "" : $" ({optional} optional, left out by Recommended)")}.");
    public static string BiosRecommendedNone => L("No recommended list for this processor.", "No recommended list for this processor.");
    public static string BiosPendingFirst => L("Apply or discard the pending changes first.", "Apply or discard the pending changes first.");

    // validation
    public static string BiosNotAnOption(string name) => L($"\"{name}\": the value isn't one of the options of this BIOS.", $"\"{name}\": the value isn't one of the options of this BIOS.");
    public static string BiosCheckboxValue => L("Use 0 (disabled) or 1 (enabled).", "Use 0 (disabled) or 1 (enabled).");
    public static string BiosNotANumber => L("Type a whole number.", "Type a whole number.");
    public static string BiosOutOfRange(string min, string max) => L($"Use a number from {min} to {max}.", $"Use a number from {min} to {max}.");
    public static string BiosNotEditable(string name) => L($"\"{name}\" can't be changed here.", $"\"{name}\" can't be changed here.");
    public static string BiosQuestionMissing => L("A setting to write doesn't exist in the BIOS anymore. Nothing was written.", "A setting to write doesn't exist in the BIOS anymore. Nothing was written.");
    public static string BiosLayoutChanged => L("The BIOS settings layout changed since the last read (another HIICrc32, for example after a BIOS update). Nothing was written; the settings shown now are the current ones.", "The BIOS settings layout changed since the last read (another HIICrc32, for example after a BIOS update). Nothing was written; the settings shown now are the current ones.");

    // SCEWIN
    public static string ScewinMissing(string tools) => L($"SCEWIN wasn't found in {tools}. Copy SCEWIN_64.exe, amifldrv64.sys and amigendrv64.sys into a folder there (for example tools\\SCEWIN).", $"SCEWIN wasn't found in {tools}. Copy SCEWIN_64.exe, amifldrv64.sys and amigendrv64.sys into a folder there (for example tools\\SCEWIN).");
    public static string ScewinFileMissing(string path) => L($"{path} is missing; SCEWIN needs its two drivers in the same folder.", $"{path} is missing; SCEWIN needs its two drivers in the same folder.");
    public static string ScewinIsLink(string path) => L($"{path} is a link to another file, so SCEWIN wasn't run. Copy the real file there.", $"{path} is a link to another file, so SCEWIN wasn't run. Copy the real file there.");
    public static string ScewinNotSigned(string path) => L($"{path} isn't signed by AMI (American Megatrends), so it wasn't run.", $"{path} isn't signed by AMI (American Megatrends), so it wasn't run.");
    public static string ScewinTimedOut => L("SCEWIN didn't finish in 3 minutes and was stopped.", "SCEWIN didn't finish in 3 minutes and was stopped.");
    public static string ScewinFailed(int code, string details) => $"SCEWIN failed (exit code {code}). {details}".TrimEnd();
    public static string ScewinInvalidExport => L("SCEWIN didn't write a valid nvram.txt (it has no HIICrc32 line).", "SCEWIN didn't write a valid nvram.txt (it has no HIICrc32 line).");
    public static string ScewinDriverHint => L("SCEWIN couldn't load its driver. Windows blocks it while Core isolation (memory integrity) or the Vulnerable driver blocklist is on (Windows › Security).", "SCEWIN couldn't load its driver. Windows blocks it while Core isolation (memory integrity) or the Vulnerable driver blocklist is on (Windows › Security).");
    public static string ScewinNotCompatibleHint => L("SCEWIN only works with AMI Aptio BIOSes, and newer boards need a newer SCEWIN.", "SCEWIN only works with AMI Aptio BIOSes, and newer boards need a newer SCEWIN.");
    public static string BiosNoResult(string logs) => L($"The elevated task didn't report a result. Details are in the log ({logs}).", $"The elevated task didn't report a result. Details are in the log ({logs}).");

    // write result
    public static string BiosApplied(int ok, int total, string? backup) =>
        (ok == total ? $"{total} BIOS setting{(total == 1 ? "" : "s")} written and confirmed by reading the BIOS again. Restart to use {(total == 1 ? "it" : "them")}."
            : $"{ok} of {total} BIOS settings written and confirmed. Restart to use them.")
        + (backup is null ? "" : $" Previous settings saved as {backup}.");
    public static string BiosNotApplied(IEnumerable<string> names, IEnumerable<string> messages) => L($"Not written: {string.Join(", ", names)}.{(messages.Any() ? " SCEWIN: " + string.Join(" ", messages) : "")}", $"Not written: {string.Join(", ", names)}.{(messages.Any() ? " SCEWIN: " + string.Join(" ", messages) : "")}");
    public static string BiosNothingWritten => L("Nothing was written to the BIOS.", "Nothing was written to the BIOS.");
    public static string BiosBackupKept(string backup) => L($"The settings from before were saved as {backup}.", $"The settings from before were saved as {backup}.");

    // backups
    public static string BiosBackupsNote => L("Before every write, the toolbox saves the BIOS settings in use as a backup (an nvram.txt that SCEWIN can import). Choose one to compare it with the last read and restore what you check.", "Before every write, the toolbox saves the BIOS settings in use as a backup (an nvram.txt that SCEWIN can import). Choose one to compare it with the last read and restore what you check.");
    public static string BiosNoBackups => L("No backups yet. The toolbox saves one every time it writes to the BIOS.", "No backups yet. The toolbox saves one every time it writes to the BIOS.");
    public static string BiosBackupChanged(IReadOnlyList<string> names) =>
        names.Count == 0 ? "" : $"Before: {string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" (+{names.Count - 3})" : "")}";
    public static string BiosNotBooted => L("Saved after another change, before a restart: the PC hasn't used these settings yet.", "Saved after another change, before a restart: the PC hasn't used these settings yet.");
    public static string BiosBackupStats(int diffs, int checkedCount, DateTime? current) => L($"{diffs} difference{(diffs == 1 ? "" : "s")} · {checkedCount} checked{(current is { } at ? $" · current = read {at:g}" : "")}", $"{diffs} difference{(diffs == 1 ? "" : "s")} · {checkedCount} checked{(current is { } atPt ? $" · current = read {atPt:g}" : "")}");
    public static string BiosOtherLayout(string? backup, string? current) => L($"This backup is from another BIOS layout (HIICrc32 {backup ?? "?"}, now {current ?? "?"}), so it can't be restored.", $"This backup is from another BIOS layout (HIICrc32 {backup ?? "?"}, now {current ?? "?"}), so it can't be restored.");
    public static string BiosCompareNeedsRead => L("Read the BIOS to compare the backups with the current settings.", "Read the BIOS to compare the backups with the current settings.");
    public static string ColSetting => L("Setting", "Setting");
    public static string ColInBackup => L("In backup", "In backup");
    public static string BiosNotInBackup => L("Not in the backup", "Not in the backup");
    public static string BiosNotInBios => L("Not in the BIOS now", "Not in the BIOS now");
    public static string BiosCantRestoreValue => L("The value in the backup isn't valid for this setting now.", "The value in the backup isn't valid for this setting now.");
    public static string BiosRestoreNote => L("Restoring writes the checked settings to the BIOS, the same way as Apply: the current settings become a new backup first. Restart afterwards.", "Restoring writes the checked settings to the BIOS, the same way as Apply: the current settings become a new backup first. Restart afterwards.");
    public static string BiosRestoreChecked => L("Restore checked", "Restore checked");
    public static string BiosSettingsCountFormat => L("{0} settings", "{0} settings");
}
