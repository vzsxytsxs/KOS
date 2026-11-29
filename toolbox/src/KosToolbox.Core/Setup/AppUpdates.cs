using KosToolbox.Core.Apps;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Setup;

/// <summary>A Setup program installed in an older version than its source offers.</summary>
public sealed record AppUpdate(SetupApp App, string Installed, string Available, string Source);

/// <summary>
/// Install › Updates: the catalog programs with a newer version. For downloaded
/// programs the installed version ("Programs and Features") against the version the download manifest pins. Programs that
/// update themselves through a fixed link (Discord, Steam's own updater) aren't listed.
/// </summary>
public static class AppUpdates
{
    /// <summary>Returns the updates and the sources that couldn't be read (shown, not fatal).</summary>
    public static async Task<(IReadOnlyList<AppUpdate> Updates, IReadOnlyList<string> Problems)> CheckAsync(IReadOnlyList<InstalledProgram> programs, CancellationToken ct)
    {
        var updates = new List<AppUpdate>();
        var problems = new List<string>();
        var checks = SetupCatalog.All.Where(a => a.Latest is not null && a.Choco is null)
            .Select(a => (App: a, Installed: SetupCatalog.Installed(a, programs)?.Version))
            .Where(x => !string.IsNullOrWhiteSpace(x.Installed))
            .Select(async x =>
            {
                try { return (x.App, x.Installed, Latest: await x.App.Latest!(Downloader.Http, ct).ConfigureAwait(false), Error: (string?)null); }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or KeyNotFoundException or System.Text.Json.JsonException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    return (x.App, x.Installed, Latest: "", Error: $"{x.App.Name}: {ex.Message}");
                }
            }).ToList();

        foreach (var (app, installed, latest, error) in await Task.WhenAll(checks).ConfigureAwait(false))
        {
            if (error is not null) problems.Add(error);
            else if (SetupCatalog.IsNewer(latest, installed!)) updates.Add(new AppUpdate(app, installed!, System.Text.RegularExpressions.Regex.Replace(latest, @"^\D+", ""), "Download"));
        }
        // (No "choco outdated": the programs that install through Chocolatey are unavailable, so listing their updates would offer what Install refuses.)
        Log.Info($"Setup updates: {updates.Count} found{(problems.Count > 0 ? $"; not checked: {string.Join("; ", problems)}" : "")}.");
        return (updates.OrderBy(u => u.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), problems);
    }
}
