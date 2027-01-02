using System.Text.Json;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Startup;

namespace KosGovernor.Core;

/// <summary>
/// Once after sign-in: the startup entries the user turned off in KOS that are on again, each said once (until it is off again). What was said is kept in the
/// engine's own folder. Nothing is turned off here.
/// </summary>
internal static class StartupBack
{
    /// <summary>One per account: each has its own entries.</summary>
    internal static string SaidPath => Path.Combine(ConfigStore.Directory, $"startup-said-{User}.json");
    static readonly string User = GetUser();
    static string GetUser() { using var me = System.Security.Principal.WindowsIdentity.GetCurrent(); return me.User?.Value ?? "unknown"; }

    /// <summary>The entries to tell about now; what was said is saved before they are returned, so a failed save says nothing rather than every time.</summary>
    internal static IReadOnlyList<StartupOffItem> News(IReadOnlyList<StartupOffItem>? on = null)
    {
        on ??= StartupOff.CameBack();
        var exists = File.Exists(SaidPath);
        if (on.Count == 0 && !exists) return [];
        List<string> said = [];
        if (exists && (ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(SaidPath)) is null)
            try { said = JsonSerializer.Deserialize(File.ReadAllText(SaidPath), GovernorJson.Default.ListString) ?? []; }
            catch (JsonException) { } // said again
        var news = on.Where(i => !said.Contains(i.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        var now = on.Select(i => i.Id).ToList();
        if (now.Count != said.Count || news.Count > 0)
        {
            ConfigStore.PrepareDirectory();
            AdminFolder.ReplaceFile(SaidPath, JsonSerializer.Serialize(now, GovernorJson.Default.ListString));
        }
        return news;
    }
}
