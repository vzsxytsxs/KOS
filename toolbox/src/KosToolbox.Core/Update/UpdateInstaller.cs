using System.Diagnostics;
using System.Text.RegularExpressions;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Update;

/// <summary>Elevated request to install an update: only the version the user was shown; everything else is checked again on the elevated side.</summary>
public sealed class UpdateJob
{
    public string Version { get; set; } = "";
}

/// <summary>
/// Applies an update after the user's click: the elevated process checks the signed manifest again, refuses unless it still offers exactly the
/// version the user was shown, downloads KOS-Setup.exe into the administrators-only downloads folder, checks it against the SHA-256 in the signed
/// manifest (the installer itself has no Authenticode signature: the manifest's signature is its trust) and starts it. KOS Setup then shows its own
/// wizard (components, Install button), checks every part's SHA-256 against the same signed manifest and replaces the files.
/// </summary>
public static class UpdateInstaller
{
    /// <summary>Test seam: starts the installer. Nothing in the product replaces it.</summary>
    internal static Action<string> Launch { get; set; } = path =>
    {
        var psi = new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! };
#if KOS_TESTUPDATE
        // A test build for the VM runs the installer silently from a given source; a release build has no such variable.
        if (Environment.GetEnvironmentVariable("KOS_UPDATE_SETUP_ARGS") is { Length: > 0 } args) psi.Arguments = args;
#endif
        using var p = Process.Start(psi);
    };

    /// <summary>Test seam: the folder the installer is downloaded into (the administrators-only downloads folder).</summary>
    internal static Func<string> DownloadFolder { get; set; } = Downloader.EnsureFolder;

    /// <summary>Test seam: the check the elevated side repeats.</summary>
    internal static Func<CancellationToken, Task<UpdateResult>> Check { get; set; } = UpdateChecker.CheckNowAsync;

    /// <summary>Refuses a request that is not exactly a release version (numbers and dots).</summary>
    public static void Validate(UpdateJob job)
    {
        if (!ReleaseManifest.IsVersion(job.Version)) throw new InvalidOperationException("Invalid update request.");
    }

    static DownloadEntry Pin(ReleaseManifest release, string source) =>
        new("kos-setup", "KOS Setup", source + ReleaseManifest.InstallerName, release.Version, release.Installer.Sha256, release.Installer.Size, "KOS release key", null, null);

    /// <summary>Downloads the release's installer into <paramref name="folder"/> and checks it against the signed manifest's SHA-256 and size; a file that does not match is deleted.</summary>
    internal static async Task<string> DownloadAsync(ReleaseManifest release, string source, string folder, CancellationToken ct)
    {
        if (!UpdateChecker.SchemeAllowed(source)) throw new InvalidOperationException(Txt.UpdateSourceNotHttps);
        var entry = Pin(release, source);
        var (path, _) = await Downloader.DownloadUnverifiedAsync(entry.Url!, ReleaseManifest.InstallerName, folder, new Progress<DownloadProgress>(), ct, fixedName: true).ConfigureAwait(false);
        try { Downloader.VerifyFile(entry, path); }
        catch
        {
            try { File.Delete(path); }
            catch (IOException) { } // in use: the next download replaces it
            throw;
        }
        return path;
    }

    /// <summary>The elevated side: checks again, binds to the version the user saw, downloads, verifies and starts the installer.</summary>
    public static async Task ExecuteAsync(UpdateJob job, CancellationToken ct = default)
    {
        var result = await Check(ct).ConfigureAwait(false);
        if (result.Status != UpdateStatus.Available || result.Release is not { } release) throw new InvalidOperationException(result.Message);
        if (release.Version != job.Version) throw new InvalidOperationException(Txt.UpdateVersionChanged(job.Version, release.Version));
        var path = await DownloadAsync(release, UpdateChecker.Source, DownloadFolder(), ct).ConfigureAwait(false);
        // Held open for reading (nobody can write to it) from the last check until the installer has started: the file that was checked is the file that runs.
        using var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Downloader.VerifyFile(Pin(release, UpdateChecker.Source), path);
        Log.Info($"Update {release.Version}: starting {path} (SHA-256 matches the signed manifest).");
        Launch(path);
    }
}
