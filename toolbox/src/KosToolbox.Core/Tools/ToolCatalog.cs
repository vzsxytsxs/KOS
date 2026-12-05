using System.IO.Compression;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Tools;

/// <summary>
/// The programs the Tools page offers (the download manifest's entries with a "tool" part): the KOS image no longer ships the tools folder,
/// so each one is downloaded on request (pinned link, SHA-256 and publisher) or, when it isn't pinned, its official page is opened.
/// Installing runs in the elevated process (<see cref="Execution.ElevatedJob.ToolInstall"/>, the id only): everything else comes from the manifest here.
/// </summary>
public static class ToolCatalog
{
    /// <summary>A zip bigger than this is refused before it is held in memory.</summary>
    internal const long MaxBytes = 64L * 1024 * 1024;

    public static IReadOnlyList<DownloadEntry> Offers => DownloadManifest.Entries.Where(e => e.Tool is not null).ToList();

    /// <summary>The tool's folder under <see cref="ToolDiscovery.Root"/>.</summary>
    public static string FolderOf(DownloadEntry entry) => Path.Combine(ToolDiscovery.Root, entry.Tool!.Folder);

    public static bool IsPresent(DownloadEntry entry) => Directory.Exists(FolderOf(entry));

    /// <summary>Null when the tool can be downloaded here; otherwise why only its page is offered.</summary>
    public static string? Unavailable(DownloadEntry entry) => entry.Tool?.Exe is null ? Txt.ToolLinkOnly(entry.Name) : entry.Problem;

    /// <summary>Elevated side: the id must be a pinned tool entry with a plain folder name and a program path that stays inside it.</summary>
    public static DownloadEntry Validate(string id)
    {
        var entry = DownloadManifest.Find(id) ?? throw new InvalidOperationException($"Unknown tool: {id}");
        if (entry.Tool is not { Exe: { } exe } tool) throw new InvalidOperationException($"{id} is not a downloadable tool.");
        if (entry.Problem is { } problem) throw new InvalidOperationException(problem);
        if (tool.Folder.Length == 0 || tool.Folder is "." or ".." || tool.Folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException($"{id}: invalid folder name.");
        if (Path.IsPathRooted(exe) || exe.Split('/', '\\').Any(p => p is "" or "." or ".."))
            throw new InvalidOperationException($"{id}: invalid program path.");
        return entry;
    }

    /// <summary>
    /// Elevated: downloads the pinned zip (checked against its SHA-256 before anything reads it), unpacks it into a new folder beside the
    /// tools (never through a link: the folders are made admin-only first), checks that the program is signed by the pinned publisher, and only
    /// then moves the folder into place. A folder that is already there is left alone (delete it first to download again).
    /// </summary>
    public static async Task InstallAsync(string id, CancellationToken ct)
    {
        var entry = Validate(id);
        if (Directory.Exists(FolderOf(entry)) || File.Exists(FolderOf(entry))) throw new InvalidOperationException(Txt.ToolAlreadyThere(entry.Name, FolderOf(entry)));
        var bytes = await Downloader.GetPinnedBytesAsync(entry, MaxBytes, ct).ConfigureAwait(false);
        InstallFrom(entry, bytes);
    }

    /// <summary>Tests replace these two: making the admin-only folders needs administrator rights, and test zips carry no vendor signature.</summary>
    internal static Action<string> PrepareFolder { get; set; } = GpuTuner.PrepareDirectory;
    internal static Func<string, string?> SignerOf { get; set; } = Installer.Signer;

    /// <summary>The checked zip into place: unpacked into a new stage folder, its program's signer checked, then the stage moved to the tool's folder.</summary>
    internal static void InstallFrom(DownloadEntry entry, byte[] bytes)
    {
        var dest = FolderOf(entry);
        if (Directory.Exists(dest) || File.Exists(dest)) throw new InvalidOperationException(Txt.ToolAlreadyThere(entry.Name, dest));
        PrepareFolder(ToolDiscovery.Root);
        var stage = Path.Combine(ToolDiscovery.Root, $".{entry.Tool!.Folder}.kos-new-{Guid.NewGuid():N}");
        PrepareFolder(stage);
        try
        {
            ExtractTo(bytes, stage);
            var program = Path.Combine(stage, entry.Tool.Exe!.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(program)) throw new InvalidDataException(Txt.ToolProgramMissing(entry.Name, entry.Tool.Exe));
            var signer = SignerOf(program);
            if (signer != entry.Publisher) throw new InvalidDataException(Txt.ToolWrongSigner(entry.Name, entry.Publisher!, signer));
            Directory.Move(stage, dest);
            Log.Info($"[elevated] Tools: {entry.Name} {entry.Version} unpacked into {dest} (SHA-256 and signer {signer} checked)");
        }
        catch
        {
            try { Directory.Delete(stage, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Tools: couldn't delete {stage}: {ex.Message}"); }
            throw;
        }
    }

    /// <summary>
    /// Unpacks every file of the zip under <paramref name="dest"/>. An entry whose path would land outside it (absolute, "..", a drive) is
    /// refused and nothing more is written; directory entries only create folders.
    /// </summary>
    internal static void ExtractTo(byte[] zipBytes, string dest)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dest)) + Path.DirectorySeparatorChar;
        using var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        foreach (var e in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, e.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"The zip has an entry outside its folder: {e.FullName}");
            if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            e.ExtractToFile(target, overwrite: false);
        }
    }
}
