using KosToolbox.Core.Updates;

namespace KosToolbox.ViewModels;

/// <summary>The Windows Update operations the page drives. <see cref="RealWindowsUpdateService"/> is the one in the app; tests give the page a fake.</summary>
internal interface IWindowsUpdateService
{
    Task<IReadOnlyList<WuUpdate>> SearchAsync(CancellationToken ct = default);
    Task<WuInstallResult> InstallAsync(IReadOnlyCollection<string> ids, IProgress<string> progress, CancellationToken ct = default);
    Task<int> SetHiddenAsync(IReadOnlyCollection<string> ids, bool hidden, CancellationToken ct = default);
}

/// <summary>Straight to <see cref="WindowsUpdates"/>.</summary>
internal sealed class RealWindowsUpdateService : IWindowsUpdateService
{
    public Task<IReadOnlyList<WuUpdate>> SearchAsync(CancellationToken ct = default) => WindowsUpdates.SearchAsync(ct);
    public Task<WuInstallResult> InstallAsync(IReadOnlyCollection<string> ids, IProgress<string> progress, CancellationToken ct = default) =>
        WindowsUpdates.InstallAsync(ids, progress, ct);
    public Task<int> SetHiddenAsync(IReadOnlyCollection<string> ids, bool hidden, CancellationToken ct = default) =>
        WindowsUpdates.SetHiddenAsync(ids, hidden, ct);
}
