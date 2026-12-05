using KosToolbox.Core.Persistence;
using System.Text.Json.Nodes;

namespace KosToolbox.Core.KosState;

/// <summary>
/// The last KOS state check in one line, for KOS Start's "KOS state" quick button and footer (shell\start reads it; it never runs a
/// check itself): %LocalAppData%\KOS\Start\kos-state.json with the Windows build checked ("build", CurrentBuild.UBR), how many
/// settings differed from the KOS state ("changed", what the toolbox changed on purpose not counted) and when.
/// </summary>
public static class KosStateSummary
{
    public static string Path => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KOS", "Start", "kos-state.json");

    internal static string Json(string? build, int changed, DateTime checkedUtc) => new JsonObject
    {
        ["build"] = build ?? "",
        ["changed"] = changed,
        ["checked"] = checkedUtc.ToString("o"),
    }.ToJsonString();

    internal static int Changed(KosReport report) => report.Items.Count(i => i.Section != KosSection.Toolbox);

    /// <summary>Written after a check (replaced whole: KOS Start never reads half a file). A failure only costs KOS Start's line.</summary>
    public static void Write(KosReport report, string? path = null)
    {
        path ??= Path;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, Json(KosSnapshots.BuildText(report.MachineNow.Windows), Changed(report), DateTime.UtcNow));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"KOS state summary for KOS Start not written: {ex.Message}"); }
    }
}
