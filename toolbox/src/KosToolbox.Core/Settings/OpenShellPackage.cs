using System.Security.Cryptography;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Settings;

/// <summary>
/// Open-Shell, which the KOS image no longer installs (KOS Start is the KOS menu): the Start menu setting's Open-Shell option installs it on
/// demand. Only the pinned setup is run: its size and SHA-256 (the same as <c>manifests/dependencies.json</c>'s onDemand entry; a test compares
/// them) are checked on the downloaded bytes, which are written to an administrators-only folder, checked again there, run silently and deleted.
/// Open-Shell's setup isn't Authenticode-signed upstream, so the pin is the check (as for Rw.exe). Its one network call is <see cref="Url"/>.
/// </summary>
public static class OpenShellPackage
{
    public const string Url = "https://github.com/Open-Shell/Open-Shell-Menu/releases/download/v4.4.198/OpenShellSetup_4_4_198.exe";
    public const string Sha256 = "a4d2d4459de55b5e962ba2a14f7bb794170511649138173dfa72949837b48c3f";
    public const long Size = 9924608;
    /// <summary>Silent, the Start menu only (what the image used to install).</summary>
    internal const string Arguments = "/qn ADDLOCAL=StartMenu";
    static string Folder => Path.Combine(RwPackage.ToolboxFolder, "OpenShell");

    /// <summary>Null when <paramref name="bytes"/> are exactly the pinned setup; otherwise what is wrong.</summary>
    internal static string? Problem(byte[] bytes, string sha256 = Sha256, long size = Size) =>
        bytes.LongLength != size ? Txt.OpenShellWrongFile(Txt.FileWrongSize(bytes.LongLength, size))
        : !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase) ? Txt.OpenShellWrongFile(Txt.FileShaDiffers)
        : null;

    /// <summary>Test seam: whether Open-Shell is on this PC.</summary>
    internal static Func<bool> Installed { get; set; } = () => File.Exists(StartMenus.OpenShellExe);

    /// <summary>What to confirm before choosing Open-Shell downloads and installs it; null when it is already installed.</summary>
    public static string? Question() => Installed() ? null : Txt.OpenShellQuestion(Size);

    /// <summary>Open-Shell is installed, or why it couldn't be. Runs where the change runs (the elevated process).</summary>
    public static string? Install() =>
        Install(StartMenus.OpenShellExe, Download, (exe, args) => ProcessRunner.Run(exe, args, TimeSpan.FromMinutes(5)).ExitCode, RwPackage.ProtectedDirectory, Folder, Sha256, Size);

    internal static string? Install(string installedExe, Func<string, byte[]> fetch, Func<string, string, int> run, Action<string> prepareDirectory, string folder,
        string sha256, long size)
    {
        if (File.Exists(installedExe)) return null;
        byte[] bytes;
        try { bytes = fetch(Url); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidOperationException)
        {
            Log.Warn($"Open-Shell: the download failed: {ex.Message}");
            return Txt.OpenShellDownloadFailed(ex.Message);
        }
        if (Problem(bytes, sha256, size) is { } wrong) return wrong;
        // The Toolbox folder first (created or checked as administrators-only), then the setup's folder inside it, as RwPackage does.
        prepareDirectory(Path.GetDirectoryName(folder)!);
        prepareDirectory(folder);
        var setup = Path.Combine(folder, "OpenShellSetup.exe");
        try
        {
            // Written from the bytes that were checked, and checked again where it runs from (an administrators-only folder).
            File.WriteAllBytes(setup, bytes);
            if (Problem(File.ReadAllBytes(setup), sha256, size) is { } after) return after;
            var exit = run(setup, Arguments);
            if (!File.Exists(installedExe))
            {
                Log.Warn($"Open-Shell: the setup ended with exit code {exit} and StartMenu.exe isn't there");
                return Txt.OpenShellInstallFailed(exit);
            }
            Log.Info($"Open-Shell {Path.GetFileName(Url)} installed (SHA-256 verified, exit code {exit})");
            return null;
        }
        finally
        {
            try { File.Delete(setup); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Open-Shell: {setup} couldn't be deleted: {ex.Message}"); }
        }
    }

    static byte[] Download(string url)
    {
        // HttpClient follows GitHub's redirect to its download host, never from https to http; the SHA-256 decides whatever the host.
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        using var response = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var stream = response.Content.ReadAsStream();
        return ReadCapped(stream, response.Content.Headers.ContentLength, Size);
    }

    /// <summary>The body, refused when the server announces another size or sends more than <paramref name="size"/> bytes (never read past it).</summary>
    internal static byte[] ReadCapped(Stream stream, long? announced, long size)
    {
        if (announced is { } length && length != size) throw new InvalidOperationException($"{length} bytes announced");
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > size) throw new InvalidOperationException($"more than {size} bytes received");
        }
        return buffer.ToArray();
    }
}
