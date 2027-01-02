using KosToolbox.Core.Startup;

namespace KosToolbox.ViewModels;

/// <summary>
/// What the Startup page reads and changes: the startup sources, the removal with its backup, the delayed-start tasks and the file signatures.
/// <see cref="RealStartupService"/> is the one in the app (each member is one call to the Core class named in it); tests give the page a fake.
/// </summary>
internal interface IStartupService
{
    StartupScan Scan(bool advanced, bool includeDrivers, IProgress<(int Done, int Total, string Source)>? progress);
    /// <summary>Names of the sources a scan with these options reads (the "coverage" line).</summary>
    IReadOnlyList<string> ActiveSources(bool advanced, bool includeDrivers);
    Task SetEnabledAsync(StartupEntry entry, bool enable);
    /// <summary>Removes the entry after saving a backup; returns the backup folder.</summary>
    Task<string> RemoveAsync(StartupEntry entry);
    bool CanDelay(StartupEntry entry);
    int? Delay(StartupEntry entry);
    Task SetDelayAsync(StartupEntry entry, int seconds);
    /// <summary>Removes the delay task; <paramref name="enable"/> turns the entry back on.</summary>
    Task RemoveDelayAsync(StartupEntry entry, bool enable);
    string DelayTaskName(StartupEntry entry);
    /// <summary>The ids of the entries the user turned off in KOS.</summary>
    IReadOnlyCollection<string> TurnedOff();
    /// <summary>The user leaves it on: it no longer counts as having come back.</summary>
    void KeepOn(StartupEntry entry);
    string? Signer(string path);
    bool IsHost(string path);
    bool IsMicrosoft(string? signer);
}

/// <summary>Straight to <see cref="StartupManager"/>, <see cref="StartupRemoval"/>, <see cref="DelayedStartup"/> and <see cref="Signatures"/> (the system).</summary>
internal sealed class RealStartupService : IStartupService
{
    public StartupScan Scan(bool advanced, bool includeDrivers, IProgress<(int Done, int Total, string Source)>? progress) => StartupManager.Scan(advanced, includeDrivers, progress);
    public IReadOnlyList<string> ActiveSources(bool advanced, bool includeDrivers) => StartupManager.Active(advanced, includeDrivers).Select(p => p.Name).ToList();
    public Task SetEnabledAsync(StartupEntry entry, bool enable) => StartupManager.SetEnabledAsync(entry, enable);
    public Task<string> RemoveAsync(StartupEntry entry) => StartupRemoval.RemoveAsync(entry);
    public bool CanDelay(StartupEntry entry) => DelayedStartup.CanDelay(entry);
    public int? Delay(StartupEntry entry) => DelayedStartup.Delay(entry);
    public Task SetDelayAsync(StartupEntry entry, int seconds) => DelayedStartup.SetAsync(entry, seconds, default);
    public Task RemoveDelayAsync(StartupEntry entry, bool enable) => DelayedStartup.RemoveAsync(entry, enable, default);
    public string DelayTaskName(StartupEntry entry) => DelayedStartup.TaskName(entry);
    public IReadOnlyCollection<string> TurnedOff() => StartupOff.All().Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public void KeepOn(StartupEntry entry) => StartupOff.Forget(entry.Id);
    public string? Signer(string path) => Signatures.Signer(path);
    public bool IsHost(string path) => Signatures.IsHost(path);
    public bool IsMicrosoft(string? signer) => Signatures.IsMicrosoft(signer);
}
