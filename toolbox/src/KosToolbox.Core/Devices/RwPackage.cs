using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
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
    public static string? Prepare() => Prepare(RwDriver.Blocked, Url, null, Sha256, Size, ProtectedDirectory);

    /// <summary>The folder exists, is administrators-only from birth, and (existing or not) lets nobody else write or delete in it.</summary>
    static void ProtectedDirectory(string dir)
    {
        GpuTuner.PrepareDirectory(dir);
        if (WritableByOthers(new DirectoryInfo(dir).GetAccessControl()) is { } problem) throw new InvalidOperationException($"{dir}: {problem}");
    }

    static readonly FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete
        | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    /// <summary>Null when only SYSTEM, Administrators, TrustedInstaller and the creator owner can write in the folder; else who can.</summary>
    internal static string? WritableByOthers(DirectorySecurity acl)
    {
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow || (rule.FileSystemRights & WriteRights) == 0) continue;
            var sid = (SecurityIdentifier)rule.IdentityReference;
            if (sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || sid.IsWellKnown(WellKnownSidType.CreatorOwnerSid) || sid.Value == TrustedInstaller) continue;
            return $"{sid.Value} can write in it, so it is not trusted to hold a program that runs as the system.";
        }
        return null;
    }

    const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    public const string TaskPath = @"\TheKOS\XhciImod";

    /// <summary>
    /// Takes RW back out when the option is turned off: the sign-in task and the installed Rw.exe (and an old image's <c>bin\3\rw\Rw.exe</c>).
    /// Best effort and never a reason to refuse: turning it off must always work, and the flag it then writes already stops everything.
    /// </summary>
    public static string? Remove() => Remove(SchtasksOverride ?? (args => ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args).ExitCode));

    /// <summary>Tests replace schtasks so nothing touches the real scheduler; nothing in the product sets it.</summary>
    internal static Func<string, int>? SchtasksOverride { get; set; }

    /// <summary><paramref name="schtasks"/> runs schtasks with those arguments and returns its exit code.</summary>
    internal static string? Remove(Func<string, int> schtasks)
    {
        try
        {
            if (schtasks($"/Query /TN {ProcessRunner.Quote(TaskPath)}") == 0 && schtasks($"/Delete /TN {ProcessRunner.Quote(TaskPath)} /F") != 0)
                Log.Warn($"RW: the task {TaskPath} couldn't be deleted (the flag set to 0 stops it anyway)");
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"RW: the task {TaskPath} couldn't be checked: {ex.Message}");
        }
        // The old image's copy is only touched when it belongs to the system (a file a standard user dropped there is not ours to delete).
        var files = XhciImodSetting.LegacyRwPresent() ? new[] { InstalledPath, XhciImodSetting.LegacyRwExe } : new[] { InstalledPath };
        foreach (var file in files)
        {
            try
            {
                // A folder that is a link is left alone: only the exact file name is ever deleted, never through a link.
                if (File.Exists(file) && !new DirectoryInfo(Path.GetDirectoryName(file)!).Attributes.HasFlag(FileAttributes.ReparsePoint)) File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"RW: {file} couldn't be deleted: {ex.Message}");
            }
        }
        return null;
    }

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
        // The copy the user dropped has done its job: one copy of the driver loader on disk, not two.
        try { File.Delete(DropPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"RW: {DropPath} couldn't be deleted: {ex.Message}"); }
        return null;
    }
    static byte[] Download(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("only https is allowed");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(2) };
        using var response = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } length && length != Size) throw new InvalidOperationException($"{length} bytes announced");
        // Never read past the pinned size, whatever the server sends.
        using var stream = response.Content.ReadAsStream();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > Size) throw new InvalidOperationException($"more than {Size} bytes received");
        }
        return buffer.ToArray();
    }
}
