using KosToolbox.Core.Services;

namespace KosToolbox.ViewModels;

/// <summary>The "new snapshot" prompt: (ok, name, full export). <see cref="KosToolbox.Views.Dialog.Prompt"/> in the app.</summary>
internal delegate (bool Ok, string Text, bool Checked) NamePrompt(string title, string message, string initial, Func<string, string?> validate, string? checkText);

/// <summary>The service snapshots the Services page reads and restores. <see cref="RealServiceSnapshotStore"/> is the one in the app; tests give the page a fake.</summary>
internal interface IServiceSnapshotStore
{
    List<SnapshotInfo> List();
    /// <summary>How many snapshot files of the old script are waiting to be moved.</summary>
    int LegacyCount();
    ServiceSnapshot Load(string name);
    CaptureResult Capture(string name, bool full, bool force, IProgress<(int Done, int Total)>? progress);
    RestoreResult Restore(string snapshot, IReadOnlyList<string> services);
    List<ServiceRestoreItem> Verify(ServiceSnapshot snapshot, IEnumerable<string> names);
    int Organize();
}

/// <summary>Straight to <see cref="ServiceSnapshots"/> (the registry).</summary>
internal sealed class RealServiceSnapshotStore : IServiceSnapshotStore
{
    public List<SnapshotInfo> List() => ServiceSnapshots.List();
    public int LegacyCount() => ServiceSnapshots.LegacyFiles().Count;
    public ServiceSnapshot Load(string name) => ServiceSnapshots.Load(name);
    public CaptureResult Capture(string name, bool full, bool force, IProgress<(int Done, int Total)>? progress) => ServiceSnapshots.Capture(name, full, force, progress);
    public RestoreResult Restore(string snapshot, IReadOnlyList<string> services) => ServiceSnapshots.Restore(snapshot, services);
    public List<ServiceRestoreItem> Verify(ServiceSnapshot snapshot, IEnumerable<string> names) => ServiceSnapshots.Verify(snapshot, names);
    public int Organize() => ServiceSnapshots.Organize();
}
