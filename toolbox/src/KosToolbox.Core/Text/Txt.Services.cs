namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string ServicesKeyMissing => L(@"HKLM\SYSTEM\CurrentControlSet\Services couldn't be opened.", @"HKLM\SYSTEM\CurrentControlSet\Services couldn't be opened.");
    public static string KeyNotOpened => L("the key couldn't be opened", "the key couldn't be opened");
    public static string ServiceUnreadable(string name, string message) => L($"Couldn't read service '{name}': {message}", $"Couldn't read service '{name}': {message}");
    public static string TooFewServices(int count) => L($"Only {count} service entries were read; an incomplete snapshot was refused.", $"Only {count} service entries were read; an incomplete snapshot was refused.");
    public static string InvalidSnapshotName => L("Use only letters, numbers, dot, underscore and hyphen in the snapshot name.", "Use only letters, numbers, dot, underscore and hyphen in the snapshot name.");
    public static string SnapshotMissing(string path) => L($"Snapshot not found: {path}", $"Snapshot not found: {path}");
    public static string SnapshotInvalid(string path, string reason) => L($"Invalid snapshot file {path} ({reason}).", $"Invalid snapshot file {path} ({reason}).");
    public static string SnapshotIncomplete(string path) => L($"Incomplete snapshot: {path} (fewer than 20 services, or the service count doesn't match).", $"Incomplete snapshot: {path} (fewer than 20 services, or the service count doesn't match).");
    public static string SnapshotNewer(string path, int version) => L($"{path} uses format version {version}, which is newer than this toolbox supports.", $"{path} uses format version {version}, which is newer than this toolbox supports.");
    public static string SnapshotValidationFailed => L("The snapshot file failed validation; nothing was replaced.", "The snapshot file failed validation; nothing was replaced.");
    public static string RegValidationFailed => L("The .reg reference file failed validation; nothing was replaced.", "The .reg reference file failed validation; nothing was replaced.");
    public static string UnexpectedStart(string name) => L($"Unexpected Start value for {name}.", $"Unexpected Start value for {name}.");
    public static string RestoreNeedsNames => L("Choose a snapshot and at least one service. Nothing is restored by default.", "Choose a snapshot and at least one service. Nothing is restored by default.");
    public static string RestoreFromCurrent => L("You can't restore from the current state.", "You can't restore from the current state.");
    public static string InvalidServiceName(string name) => L($"Invalid service name: {name}", $"Invalid service name: {name}");
    public static string ServiceNotInSnapshot(string name) => L($"The service {name} isn't in the snapshot.", $"The service {name} isn't in the snapshot.");
    public static string ServiceDeleted(string name) => L($"The service {name} no longer exists; deleted services are never recreated.", $"The service {name} no longer exists; deleted services are never recreated.");
    public static string RestoreMismatch(string actual, string expected) => L($"Now {actual}, expected {expected}.", $"Now {actual}, expected {expected}.");
    public static string ServiceMissingState => L("Missing (deleted)", "Missing (deleted)");
}
