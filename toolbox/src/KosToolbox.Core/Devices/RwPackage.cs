using System.Security.Cryptography;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Devices;

/// <summary>
/// RW-Everything's <c>Rw.exe</c>, which is not part of the image: the toolbox puts it in an administrators-only folder when the user turns
/// on "USB interrupt moderation off", and only a file with the pinned size and SHA-256 is ever accepted (from the drop folder, or from
/// <see cref="Url"/> once one is verified). The same hash is in <c>manifests/dependencies.json</c> (a test compares them) and in
/// <c>bin\3\XHCI-IMOD-Interval.ps1</c>, which checks it again before every start.
/// </summary>
public static class RwPackage
{
    public const string Sha256 = "5e009cdfc283d7f0d3dd777d40bcd23ecd78d8d7e93fc9cedcfb6d9dbe0b7701";
    public const long Size = 12587935;

    /// <summary>Where Rw.exe is downloaded from. Empty until the vendor's page is verified: nothing is fetched, the file is placed by hand.</summary>
    public const string Url = "";

    public static string ToolboxFolder => GpuTuner.SignInDirectory;
    public static string InstallFolder => Path.Combine(ToolboxFolder, "Rw");
    public static string InstalledPath => Path.Combine(InstallFolder, "Rw.exe");
    /// <summary>Where the user puts a copy of Rw.exe (writable only by administrators, like the install folder).</summary>
    public static string DropFolder => Path.Combine(ToolboxFolder, "RwDrop");
    public static string DropPath => Path.Combine(DropFolder, "Rw.exe");

    /// <summary>Null when <paramref name="bytes"/> are exactly the pinned file; otherwise what is wrong.</summary>
    internal static string? Problem(byte[] bytes, string sha256 = Sha256, long size = Size) =>
        bytes.LongLength != size ? Txt.RwWrongFile($"{bytes.LongLength} bytes, expected {size}")
        : !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase) ? Txt.RwWrongFile("SHA-256 differs")
        : null;

    /// <summary>
    /// Makes sure the pinned Rw.exe is installed, or says why it cannot be. Runs where the change runs (the elevated process). It first asks
    /// <see cref="RwDriver.Blocked"/>: nothing is installed while Windows would refuse the driver.
    /// </summary>
    public static string? Prepare() => Prepare(RwDriver.Blocked, Url, null, Sha256, Size, GpuTuner.PrepareDirectory);

    /// <summary>The whole procedure with everything a test needs to replace: the block check, the URL, the download, the pinned hash and size, and the folder creation.</summary>
    internal static string? Prepare(Func<string?> blocked, string url, Func<string, byte[]>? fetch, string sha256, long size, Action<string> prepareDirectory)
    {
        if (blocked() is { } reason) return reason;
        prepareDirectory(ToolboxFolder);
        prepareDirectory(InstallFolder);
        prepareDirectory(DropFolder);

        if (File.Exists(InstalledPath))
        {
            if (new FileInfo(InstalledPath).Length == size && Problem(File.ReadAllBytes(InstalledPath), sha256, size) is null) return null;
            File.Delete(InstalledPath); // not the pinned file (it sits in an administrators-only folder, so this is a leftover or a replacement)
        }

        byte[] bytes;
        if (File.Exists(DropPath))
        {
            var length = new FileInfo(DropPath).Length;
            if (length != size) return Txt.RwWrongFile($"{length} bytes, expected {size}");
            bytes = File.ReadAllBytes(DropPath);
        }
        else if (url.Length > 0)
        {
            try { bytes = (fetch ?? Download)(url); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidOperationException)
            {
                Log.Warn($"RW: the download failed: {ex.Message}");
                return Txt.RwWrongFile($"the download failed: {ex.Message}");
            }
        }
        else return Txt.RwNotInstalled(DropPath);

        if (Problem(bytes, sha256, size) is { } wrong) return wrong;
        // Hashed first, then written from the same bytes: the file that was checked is the file that is installed.
        var temp = InstalledPath + ".tmp";
        File.Delete(temp);
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, InstalledPath, overwrite: true);
        if (Problem(File.ReadAllBytes(InstalledPath), sha256, size) is { } after) { File.Delete(InstalledPath); return after; }
        Log.Info("RW: Rw.exe installed (SHA-256 verified)");
        return null;
    }
    static byte[] Download(string url)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        using var response = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } length && length != Size) throw new InvalidOperationException($"{length} bytes announced");
        return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
    }
}
