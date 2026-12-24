using System.IO.Compression;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Tools;

/// <summary>A tool couldn't be removed because something holds one of its files: the elevated process says so with its own exit code.</summary>
public sealed class ToolInUseException(string message, Exception inner) : InvalidOperationException(message, inner);

/// <summary>
/// The programs the Tools page offers (the download manifest's entries with a "tool" part): the KOS image no longer ships the tools folder,
/// so each one is downloaded on request (pinned link, SHA-256 and, when the program is signed, publisher) or, when it isn't pinned, its
/// official page is opened. A download is a zip, a single program or the vendor's installer (<see cref="ToolSpec.Install"/>).
/// Installing and removing run in the elevated process (<see cref="Execution.ElevatedJob.ToolInstall"/>, the id only): everything else comes from the manifest here.
/// </summary>
public static class ToolCatalog
{
    /// <summary>A download bigger than this is refused before it is held in memory, unless its pin states its size.</summary>
    internal const long MaxBytes = 64L * 1024 * 1024;

    public static IReadOnlyList<DownloadEntry> Offers => DownloadManifest.Entries.Where(e => e.Tool is not null).ToList();

    /// <summary>The tool's folder under <see cref="ToolDiscovery.Root"/>.</summary>
    public static string FolderOf(DownloadEntry entry) => Path.Combine(ToolDiscovery.Root, entry.Tool!.Folder);

    public static bool IsPresent(DownloadEntry entry) =>
        entry.Tool!.Install is null ? Directory.Exists(FolderOf(entry)) : entry.Tool.Exe is { } exe && File.Exists(ProgramPath(entry, exe));

    /// <summary>Written into a folder the Toolbox downloaded: only that one can be removed (a folder the user put there, or an older one, is left alone).</summary>
    internal const string Marker = ".kos-download";

    // shortcut: a setup's program isn't removable here (no uninstaller is run); no pin is a setup today, add its uninstaller when one is.
    public static bool CanRemove(DownloadEntry entry) => entry.Tool is { Install: null } && File.Exists(Path.Combine(FolderOf(entry), Marker))
        && File.ReadAllText(Path.Combine(FolderOf(entry), Marker)).StartsWith(entry.Id + " ", StringComparison.Ordinal);

    /// <summary>Null when the tool can be downloaded here; otherwise why only its page is offered.</summary>
    public static string? Unavailable(DownloadEntry entry) => entry.Tool?.Exe is null ? Txt.ToolLinkOnly(entry.Name) : entry.Problem;

    /// <summary>
    /// Where a tool's program is: inside its folder, or, for an installer, under Program Files. The folders come from Windows, not from
    /// environment variables, which a user can set for an elevated process.
    /// </summary>
    internal static string ProgramPath(DownloadEntry entry, string path)
    {
        path = path.Replace('/', Path.DirectorySeparatorChar);
        if (entry.Tool!.Install is null) return Path.Combine(FolderOf(entry), path);
        return path.Replace("%ProgramFiles(x86)%", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), StringComparison.OrdinalIgnoreCase)
            .Replace("%ProgramFiles%", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);
    }

    static bool BadRelative(string path) => Path.IsPathRooted(path) || path.Split('/', '\\').Any(p => p is "" or "." or "..");

    /// <summary>Elevated side: the id must be a pinned tool entry with a plain folder name and programs that stay inside it (or under Program Files for an installer).</summary>
    public static DownloadEntry Validate(string id)
    {
        var entry = DownloadManifest.Find(id) ?? throw new InvalidOperationException($"Unknown tool: {id}");
        if (entry.Tool is not { Exe: { } exe } tool) throw new InvalidOperationException($"{id} is not a downloadable tool.");
        if (entry.Problem is { } problem) throw new InvalidOperationException(problem);
        if (tool.Folder.Length == 0 || tool.Folder is "." or ".." || tool.Folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException($"{id}: invalid folder name.");
        foreach (var path in (tool.Programs ?? []).Select(p => p.Path).Append(exe))
        {
            var rest = path;
            if (tool.Install is not null)
            {
                var slash = path.IndexOfAny(['/', '\\']);
                if (slash < 0 || !(path[..slash].Equals("%ProgramFiles%", StringComparison.OrdinalIgnoreCase) || path[..slash].Equals("%ProgramFiles(x86)%", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"{id}: invalid program path.");
                rest = path[(slash + 1)..];
            }
            if (BadRelative(rest)) throw new InvalidOperationException($"{id}: invalid program path.");
        }
        return entry;
    }

    /// <summary>
    /// Elevated: downloads the pinned file (checked against its SHA-256 before anything reads it), puts it in a new folder beside the
    /// tools (never through a link: the folders are made admin-only first), checks the program's signature when the manifest names a
    /// publisher, only then moves the folder into place and makes the Start menu shortcuts. A tool that is already there is left alone.
    /// </summary>
    public static async Task InstallAsync(string id, CancellationToken ct)
    {
        var entry = Validate(id);
        ThrowIfThere(entry);
        var bytes = await Downloader.GetPinnedBytesAsync(entry, entry.Size ?? MaxBytes, ct).ConfigureAwait(false);
        InstallFrom(entry, bytes);
    }

    static void ThrowIfThere(DownloadEntry entry)
    {
        if (IsPresent(entry) || (entry.Tool!.Install is null && File.Exists(FolderOf(entry))))
            throw new InvalidOperationException(Txt.ToolAlreadyThere(entry.Name, entry.Tool.Install is null ? FolderOf(entry) : ProgramPath(entry, entry.Tool.Exe!)));
    }

    /// <summary>Tests replace these: making the admin-only folders needs administrator rights, test files carry no vendor signature and no installer is run.</summary>
    internal static Action<string> PrepareFolder { get; set; } = GpuTuner.PrepareDirectory;
    internal static Func<string, string?> SignerOf { get; set; } = Installer.Signer;
    internal static Func<string, string[], int> RunInstaller { get; set; } =
        (path, args) => Execution.ProcessRunner.Run(path, string.Join(" ", args), TimeSpan.FromMinutes(10)).ExitCode;

    /// <summary>The checked file into place: written into a new stage folder, its program's signer checked, then the stage moved to the tool's folder (or the installer run from it).</summary>
    internal static void InstallFrom(DownloadEntry entry, byte[] bytes)
    {
        ThrowIfThere(entry);
        var tool = entry.Tool!;
        var dest = FolderOf(entry);
        PrepareFolder(ToolDiscovery.Root);
        var stage = Path.Combine(ToolDiscovery.Root, $".{tool.Folder}.kos-new-{Guid.NewGuid():N}");
        PrepareFolder(stage);
        try
        {
            var download = Path.GetFileName(new Uri(entry.Url!).LocalPath);
            if (tool.Install is not null)
            {
                var setup = Path.Combine(stage, download);
                File.WriteAllBytes(setup, bytes);
                CheckSigner(entry, setup);
                var exit = RunInstaller(setup, tool.Install);
                if (!File.Exists(ProgramPath(entry, tool.Exe!))) throw new InvalidDataException(Txt.ToolInstallerFailed(entry.Name, exit));
                Log.Info($"[elevated] Tools: {entry.Name} {entry.Version} installed by its setup (SHA-256 checked, exit code {exit})");
            }
            else
            {
                if (download.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ExtractTo(bytes, stage);
                else if (download.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)) Extract7z(bytes, stage);
                else File.WriteAllBytes(Path.Combine(stage, Path.GetFileName(tool.Exe!)), bytes);
                var program = Path.Combine(stage, tool.Exe!.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(program)) throw new InvalidDataException(Txt.ToolProgramMissing(entry.Name, tool.Exe));
                CheckSigner(entry, program);
                File.WriteAllText(Path.Combine(stage, Marker), $"{entry.Id} {entry.Version}");
                Directory.Move(stage, dest);
                Log.Info($"[elevated] Tools: {entry.Name} {entry.Version} put into {dest} (SHA-256 checked{(entry.Publisher is null ? ", not signed" : $", signer {entry.Publisher}")})");
            }
            try { ToolShortcuts.Create(entry); }
            catch (Exception ex) { Log.Warn($"Tools: {entry.Name} is installed, but its Start menu shortcut couldn't be made: {ex.Message}"); }
        }
        finally { TryDeleteFolder(stage); }
    }

    static void CheckSigner(DownloadEntry entry, string file)
    {
        if (entry.Publisher is null && entry.Tool!.Unsigned) return; // not signed by its developer: the pinned SHA-256 is the check, and the file sits in an admin-only folder
        var signer = SignerOf(file);
        if (entry.Publisher is null || signer != entry.Publisher) throw new InvalidDataException(Txt.ToolWrongSigner(entry.Name, entry.Publisher, signer));
    }

    /// <summary>Tests replace it: their folders belong to the user, not to administrators.</summary>
    internal static Func<string, string?> TrustProblem { get; set; } = Persistence.AdminFolder.TrustProblem;
    /// <summary>The same for %ProgramData%\TheKOS itself: not a link, owned by SYSTEM or Administrators (whoever owns it could swap the tools folder).</summary>
    internal static Func<string, string?> ParentProblem { get; set; } = path => Persistence.AdminFolder.Problem(path, path);

    /// <summary>Elevated: deletes the tool's folder and shortcuts. The marker goes last: a file in use leaves the tool removable, to try again.</summary>
    public static void Remove(string id)
    {
        var entry = Validate(id);
        var folder = FolderOf(entry);
        // a link, or a folder a standard user can write in, could send this elevated delete elsewhere; checked before anything is read from it
        if (!Directory.Exists(folder)) throw new InvalidOperationException(Txt.ToolNotOurs(entry.Name, folder));
        if ((ParentProblem(Persistence.AppPaths.TheKosRoot) ?? TrustProblem(ToolDiscovery.Root) ?? TrustProblem(folder)) is { } untrusted) throw new InvalidOperationException(untrusted);
        if (!CanRemove(entry)) throw new InvalidOperationException(Txt.ToolNotOurs(entry.Name, folder));
        try
        {
            // a link inside is removed, not followed
            foreach (var sub in Directory.GetDirectories(folder)) Directory.Delete(sub, recursive: true);
            foreach (var file in Directory.GetFiles(folder).Where(f => !Path.GetFileName(f).Equals(Marker, StringComparison.OrdinalIgnoreCase))) File.Delete(file);
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ToolInUseException(Txt.ToolInUse, ex); }
        ToolShortcuts.Remove(entry);
        Log.Info($"[elevated] Tools: {entry.Name} removed");
    }

    static void TryDeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Tools: couldn't delete {path}: {ex.Message}"); }
    }

    /// <summary>
    /// A .7z through Windows' own tar.exe (libarchive), which refuses absolute and ".." entries; the archive is the pinned one, checked before this.
    /// </summary>
    internal static void Extract7z(byte[] bytes, string dest)
    {
        var archive = Path.Combine(dest, $"kos-download-{Guid.NewGuid():N}.7z");
        File.WriteAllBytes(archive, bytes);
        try
        {
            var run = Execution.ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "tar.exe"),
                $"-xf {Execution.ProcessRunner.Quote(archive)} -C {Execution.ProcessRunner.Quote(dest)}", TimeSpan.FromMinutes(5));
            if (run.ExitCode != 0) throw new InvalidDataException($"tar.exe couldn't unpack the archive (exit code {run.ExitCode}).");
        }
        finally { File.Delete(archive); }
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
