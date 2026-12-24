using KosToolbox.Core.Interop;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;

namespace KosToolbox.Core.Tools;

/// <summary>
/// The Start menu shortcuts of the downloaded tools (all users, folder "Tools"), so Windows' and KOS Start's search find them. A shortcut
/// that points somewhere else is another program's: it is neither replaced nor deleted.
/// </summary>
public static class ToolShortcuts
{
    /// <summary>Test seam.</summary>
    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs\Tools");

    /// <summary>Each program of the tool: its shortcut and the file it opens.</summary>
    internal static IEnumerable<(string Link, string Target)> Of(DownloadEntry entry)
    {
        var programs = entry.Tool!.Programs ?? [new ToolProgramSpec(ShortName(entry.Name), entry.Tool.Exe!)];
        foreach (var p in programs)
        {
            if (p.Name.Length == 0 || p.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidOperationException($"{entry.Id}: invalid shortcut name.");
            yield return (Path.Combine(Folder, p.Name + ".lnk"), ToolCatalog.ProgramPath(entry, p.Path));
        }
    }

    /// <summary>"Everything (portable, x64)" is searched for as "Everything".</summary>
    internal static string ShortName(string name) => name.Split(" (")[0].Trim();

    public static void Create(DownloadEntry entry)
    {
        foreach (var (link, target) in Of(entry))
        {
            if (!File.Exists(target)) { Log.Warn($"Tools: no shortcut, {target} isn't there"); continue; }
            if (File.Exists(link) && !PointsAt(link, target)) { Log.Warn($"Tools: {link} is another program's; left as it is"); continue; }
            Directory.CreateDirectory(Folder);
            ShellLink.Create(link, target, Path.GetDirectoryName(target)!, target);
        }
    }

    public static void Remove(DownloadEntry entry)
    {
        foreach (var (link, target) in Of(entry))
            if (File.Exists(link) && PointsAt(link, target)) File.Delete(link);
        if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
    }

    static bool PointsAt(string link, string target) =>
        ShellLink.Read(link).Target is { } t && t.Equals(target, StringComparison.OrdinalIgnoreCase);
}
