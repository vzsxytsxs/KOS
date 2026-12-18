using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Windows.Management.Deployment;

namespace KosToolbox.Core.Setup;

public sealed record WingetResult(string Name, string Id, string Version);
public sealed record WingetDetails(string Id, string? Publisher, string? Version, string? License, string? LicenseUrl);

/// <summary>
/// winget (Microsoft's App Installer), the extra path for programs that are not in KOS's pinned list: a search on the Install page and
/// the cards with a fixed winget id. Only the "winget" source (Microsoft's repository) is used. A search reads winget's local index;
/// details and installs ask cdn.winget.microsoft.com, and an install downloads from the installer's own host (docs/network.md).
/// Nothing here passes --force or --ignore-security-hash, and package agreements are accepted only by the install job, after a click.
/// </summary>
public static partial class Winget
{
    public const string Family = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";
    public const string Publisher = "Microsoft Corporation";
    public const string SourceUrl = "https://cdn.winget.microsoft.com/cache";
    public const int NoPackage = unchecked((int)0x8A150014);
    static readonly int[] NoNetwork = { unchecked((int)0x80072EFD), unchecked((int)0x80072EE7), unchecked((int)0x80072EE2), unchecked((int)0x8A15000F) };
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly JsonDocumentOptions Jsonc = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>A winget package id: dot-separated parts of letters, digits and + _ - (no spaces, quotes, slashes or a leading dash).</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9+_\-]{0,31}(\.[A-Za-z0-9+_\-]{1,32}){1,7}\z")]
    public static partial Regex Id();

    /// <summary>What may be searched: 2-64 letters, digits, spaces and + . _ - starting with a letter or digit.</summary>
    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} +._\-]{1,63}\z")]
    public static partial Regex Query();

    // Seams for tests.
    internal static Func<string?> InstallLocation = PackageFolder;
    internal static Func<string, string?> SignerOf = Installer.Signer;
    internal static Func<string, string?> OwnerProblemOf = AdminFolder.OwnerProblem;
    internal static Func<bool> AppxOff = () => Apps.StoreDownloader.ServicesDisabled;
    internal static Func<(string? Exe, string? Problem)> Locate = Find;
    internal static Func<string> SettingsFile = () => SettingsPath;
    internal static Func<string, string, TimeSpan, CancellationToken, Task<ProcessResult>> Run =
        (exe, args, timeout, ct) => ProcessRunner.RunAsync(exe, args, timeout: timeout, ct: ct, encoding: Utf8);

    static string? PackageFolder()
    {
        try { return new PackageManager().FindPackagesForUser("", Family).Select(p => p.InstalledLocation.Path).FirstOrDefault(); }
        catch (Exception ex) { Log.Warn($"winget: App Installer not found ({ex.Message})"); return null; }
    }

    /// <summary>
    /// winget.exe inside App Installer's own folder (never the per-user alias in WindowsApps, which a standard user can replace), signed by
    /// Microsoft and owned by SYSTEM, Administrators or TrustedInstaller; else why it can't be used.
    /// </summary>
    public static (string? Exe, string? Problem) Find()
    {
        if (AppxOff()) return (null, Txt.WingetAppxOff);
        if (InstallLocation() is not { } dir) return (null, Txt.WingetMissing);
        var exe = Path.Combine(dir, "winget.exe");
        if (!File.Exists(exe)) return (null, Txt.WingetMissing);
        var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(exe).StartsWith(apps, StringComparison.OrdinalIgnoreCase)) return (null, Txt.WingetWrongPlace(exe));
        if (SignerOf(exe) is var signer && signer != Publisher) return (null, Txt.WingetWrongSigner(exe, signer));
        if (OwnerProblemOf(exe) is { } owner) return (null, owner);
        return (exe, null);
    }

    public static string SearchArgs(string query) =>
        $"search --query {ProcessRunner.Quote(query)} --source winget --disable-interactivity";
    public static string ShowArgs(string id) => $"show --id {CheckId(id)} --exact --source winget --disable-interactivity";
    public static string InstallArgs(string id) =>
        $"install --id {CheckId(id)} --exact --source winget --silent --accept-package-agreements --disable-interactivity";
    public static string ListArgs(string id) => $"list --id {CheckId(id)} --exact --disable-interactivity";

    /// <summary>The package's folder in Microsoft's winget-pkgs repository (its manifests: license, publisher, installer links).</summary>
    public static string ManifestUrl(string id) => $"https://github.com/microsoft/winget-pkgs/tree/HEAD/manifests/{char.ToLowerInvariant(CheckId(id)[0])}/{id.Replace('.', '/')}";

    static string CheckId(string id) => Id().IsMatch(id) ? id : throw new ArgumentException($"Not a winget id: {id}");

    /// <summary>The search, or why it couldn't run (and what to do).</summary>
    public static async Task<(IReadOnlyList<WingetResult> Results, string? Problem)> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (!Query().IsMatch(query)) return ([], Txt.WingetBadQuery);
        var (exe, problem) = Locate();
        if (exe is null) return ([], problem);
        if (EnsureSettings(SettingsFile()) is { } settings) return ([], settings); // telemetry off before winget runs at all
        var r = await Run(exe, SearchArgs(query), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (r.ExitCode == NoPackage) return ([], null);
        if (Failure(r) is { } failure) return ([], failure);
        return ParseSearch(r.Output) is { } list ? (list, null) : ([], Txt.WingetUnreadable);
    }

    /// <summary>The package's details (publisher, version, license), or why they couldn't be read.</summary>
    public static async Task<(WingetDetails? Details, string? Problem)> ShowAsync(string id, CancellationToken ct)
    {
        var (exe, problem) = Locate();
        if (exe is null) return (null, problem);
        if (EnsureSettings(SettingsFile()) is { } settings) return (null, settings);
        var r = await Run(exe, ShowArgs(id), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (Failure(r) is { } failure) return (null, failure);
        return ParseShow(r.Output, id) is { } d ? (d, null) : (null, Txt.WingetUnreadable);
    }

    static string? Failure(ProcessResult r) =>
        r.TimedOut ? Txt.WingetTimedOut
        : NoNetwork.Contains(r.ExitCode) ? Txt.WingetNoNetwork
        : r.ExitCode == NoPackage ? Txt.WingetNotFound
        : r.ExitCode != 0 ? Txt.WingetFailed(r.ExitCode)
        : null;

    /// <summary>winget's progress redraws a line with \r: only what is left after the last one is the line.</summary>
    static IEnumerable<string> Lines(string output) => output.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]);

    /// <summary>
    /// The result table, by the header's column positions (English or Portuguese headers; another language returns null, nothing guessed).
    /// A row whose id doesn't read as a winget id (cut with "…", or shifted by wide characters in the name) is left out.
    /// </summary>
    public static IReadOnlyList<WingetResult>? ParseSearch(string output)
    {
        var lines = Lines(output).ToList();
        var dash = lines.FindIndex(l => l.Length >= 10 && l.All(c => c == '-'));
        if (dash < 1) return null;
        var header = lines[dash - 1];
        var starts = Enumerable.Range(0, header.Length).Where(i => header[i] != ' ' && (i == 0 || header[i - 1] == ' ')).ToList();
        if (starts.Count < 3) return null;
        string Cell(string line, int col) => starts[col] >= line.Length ? "" :
            (col + 1 < starts.Count ? line[starts[col]..Math.Min(line.Length, starts[col + 1])] : line[starts[col]..]).Trim();
        var names = Enumerable.Range(0, 3).Select(c => Cell(header, c)).ToArray();
        if (!(names is ["Name", "Id", "Version"] or ["Nome", "ID", "Versão"])) return null;
        return lines.Skip(dash + 1).Select(l => new WingetResult(Cell(l, 0), Cell(l, 1), Cell(l, 2)))
            .Where(r => r.Name.Length > 0 && Id().IsMatch(r.Id)).ToList();
    }

    /// <summary>
    /// "Label: value" lines of winget show (English or Portuguese), for the package <paramref name="id"/> only: null when the output doesn't
    /// name it as [id] or has none of the labels. A license link is kept only when it is an https address.
    /// </summary>
    public static WingetDetails? ParseShow(string output, string id)
    {
        if (!output.Contains($"[{id}]", StringComparison.OrdinalIgnoreCase)) return null;
        var values = new Dictionary<string, string>();
        foreach (var line in Lines(output))
        {
            var colon = line.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0 && line[0] != ' ') values.TryAdd(line[..colon], line[(colon + 2)..].Trim());
        }
        string? Get(string en, string pt) => values.TryGetValue(en, out var v) || values.TryGetValue(pt, out v) ? v : null;
        var url = Get("License Url", "URL da licença");
        if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)) url = null;
        var d = new WingetDetails(id, Get("Publisher", "Fornecedor"), Get("Version", "Versão"), Get("License", "Licença"), url);
        return d.Publisher is null && d.Version is null && d.License is null ? null : d;
    }

    // ---------- the install job (elevated, after a click) ----------

    public static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", Family, "LocalState", "settings.json");

    static bool SettingsOk(JsonNode? root) =>
        (root?["telemetry"] as JsonObject)?["disable"]?.GetValueKind() == JsonValueKind.True
        && (root?["network"] as JsonObject)?["downloader"] is JsonValue d && d.GetValueKind() == JsonValueKind.String && (string?)d == "wininet";

    /// <summary>
    /// winget's own settings get telemetry off and the WinINet downloader (not Delivery Optimization), keeping what else is there, and are
    /// read back; null when both hold, else why not.
    /// </summary>
    public static string? EnsureSettings(string path)
    {
        try
        {
            using var held = SettingsHandle.Open(path, write: true, out var problem);
            if (held is null) return problem;
            var root = held.Text.Length == 0 ? new JsonObject() : JsonNode.Parse(held.Text, documentOptions: Jsonc) as JsonObject ?? throw new JsonException("not an object");
            if (!SettingsOk(root) || !StrictJson(held.Text)) // rewritten also when only winget's stricter reading would fail (a trailing comma)
            {
                Section(root, "telemetry")["disable"] = true;
                Section(root, "network")["downloader"] = "wininet";
                held.Replace(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            return SettingsOk(JsonNode.Parse(held.Reread(), documentOptions: Jsonc)) ? null : Txt.WingetSettingsNotKept(path);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) // a repeated key throws ArgumentException
        {
            return Txt.WingetSettingsUnreadable(path, ex.Message);
        }
    }

    /// <summary>
    /// winget's settings file, opened by handle in a way that a standard user (who owns LocalState and every folder above it) can't redirect,
    /// since an elevated Toolbox reads and writes it with administrator rights. LocalState is opened first without delete sharing and its real
    /// path must be the expected one, so no junction is on the way and no folder from LocalState up can be renamed or replaced while this is
    /// open. The file is then opened relative to that folder handle, never by path again and never through a reparse point (so a mount point
    /// set on LocalState after the check leads nowhere; a new file is made only there), must have one name only (no hard link to another
    /// file) and its real path is checked too. Everything is read and written through that handle; held with read sharing only, nobody can
    /// change the file until disposed.
    /// </summary>
    internal sealed class SettingsHandle : IDisposable
    {
        readonly SafeFileHandle _dir;
        readonly FileStream _file;
        public string Text { get; private set; }

        /// <summary>Tests: runs between the folder's check and the file's open, where a swap would land.</summary>
        internal static Action<string>? AfterFolderCheck;

        SettingsHandle(SafeFileHandle dir, FileStream file) { _dir = dir; _file = file; Text = Reread(); }

        /// <summary>Null (and why) when LocalState or the file is a link or not there to open; IO errors throw.</summary>
        public static SettingsHandle? Open(string path, bool write, out string? problem)
        {
            var file = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(file)!;
            var d = CreateFile(@"\\?\" + dir, ReadAttributes, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
            if (d.IsInvalid) { d.Dispose(); problem = Txt.WingetSettingsUnreadable(path, new System.ComponentModel.Win32Exception().Message); return null; }
            if (!string.Equals(FinalPath(d), dir, StringComparison.OrdinalIgnoreCase)) { d.Dispose(); problem = Txt.FolderIsLink(dir); return null; }
            AfterFolderCheck?.Invoke(dir);
            var access = (write ? GenericRead | GenericWrite : GenericRead) | Synchronize;
            var status = OpenIn(d, Path.GetFileName(file), access, FileOpen, out var f);
            if (status == NameNotFound && write) { f.Dispose(); status = OpenIn(d, Path.GetFileName(file), access, FileCreate, out f); }
            if (status != 0)
            {
                f.Dispose(); d.Dispose();
                problem = status is ReparseEncountered or ReparseNotResolved ?Txt.FolderIsLink(file) : Txt.WingetSettingsUnreadable(path, new System.ComponentModel.Win32Exception((int)RtlNtStatusToDosError(status)).Message);
                return null;
            }
            if (!string.Equals(FinalPath(f), file, StringComparison.OrdinalIgnoreCase) || !OneName(f)) { f.Dispose(); d.Dispose(); problem = Txt.FolderIsLink(file); return null; }
            problem = null;
            return new SettingsHandle(d, new FileStream(f, write ? FileAccess.ReadWrite : FileAccess.Read));
        }

        public string Reread()
        {
            _file.Position = 0;
            var bytes = new byte[_file.Length];
            _file.ReadExactly(bytes);
            return Text = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
        }

        public void Replace(string text)
        {
            var bytes = Utf8.GetBytes(text);
            _file.Position = 0;
            _file.Write(bytes);
            _file.SetLength(bytes.Length);
            _file.Flush(true);
        }

        public void Dispose() { _file.Dispose(); _dir.Dispose(); }

        static string? FinalPath(SafeFileHandle h)
        {
            var buffer = new char[1024];
            var length = GetFinalPathNameByHandle(h, buffer, (uint)buffer.Length, 0);
            if (length == 0 || length > buffer.Length) return null;
            var text = new string(buffer, 0, (int)length);
            return text.StartsWith(@"\\?\", StringComparison.Ordinal) && !text.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? text[4..] : null;
        }

        /// <summary>NtCreateFile of <paramref name="name"/> inside the folder handle, case-insensitive and refusing any reparse point (OBJ_DONT_REPARSE).</summary>
        static int OpenIn(SafeFileHandle dir, string name, uint access, uint disposition, out SafeFileHandle file)
        {
            var text = Marshal.StringToHGlobalUni(name);
            var unicode = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
            try
            {
                Marshal.StructureToPtr(new UnicodeString { Length = (ushort)(name.Length * 2), MaximumLength = (ushort)(name.Length * 2), Buffer = text }, unicode, false);
                var attributes = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>(), RootDirectory = dir.DangerousGetHandle(), ObjectName = unicode, Attributes = CaseInsensitive | DontReparse };
                return NtCreateFile(out file, access, ref attributes, out _, IntPtr.Zero, 0x80, ShareRead, disposition, NonDirectoryFile | SynchronousIo, IntPtr.Zero, 0);
            }
            finally { Marshal.FreeHGlobal(unicode); Marshal.FreeHGlobal(text); }
        }

        static bool OneName(SafeFileHandle f) =>
            GetFileInformationByHandleEx(f, 1, out var info, (uint)Marshal.SizeOf<StandardInfo>()) && info.NumberOfLinks == 1 && info.Directory == 0;

        [StructLayout(LayoutKind.Sequential)] struct UnicodeString { public ushort Length, MaximumLength; public IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] struct ObjectAttributes { public int Length; public IntPtr RootDirectory, ObjectName; public uint Attributes; public IntPtr SecurityDescriptor, SecurityQualityOfService; }
        [StructLayout(LayoutKind.Sequential)] struct IoStatusBlock { public IntPtr Status, Information; }
        [StructLayout(LayoutKind.Sequential)] struct StandardInfo { public long AllocationSize, EndOfFile; public uint NumberOfLinks; public byte DeletePending, Directory; }

        const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, Synchronize = 0x100000, ReadAttributes = 0x80, ShareRead = 1, ShareWrite = 2, OpenExisting = 3, BackupSemantics = 0x02000000;
        const uint FileOpen = 1, FileCreate = 2, NonDirectoryFile = 0x40, SynchronousIo = 0x20, CaseInsensitive = 0x40, DontReparse = 0x1000;
        const int NameNotFound = unchecked((int)0xC0000034), ReparseEncountered = unchecked((int)0xC000050B), ReparseNotResolved = unchecked((int)0xC0000280); // the second: the folder became a mount point after its check

        [DllImport("ntdll.dll")]
        static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatusBlock io, IntPtr allocationSize, uint fileAttributes, uint share, uint disposition, uint options, IntPtr ea, uint eaLength);

        [DllImport("ntdll.dll")]
        static extern uint RtlNtStatusToDosError(int status);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass, out StandardInfo info, uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle file, char[] path, uint length, uint flags);
    }

    static readonly JsonDocumentOptions Strict = new() { CommentHandling = JsonCommentHandling.Skip };

    static bool StrictJson(string text)
    {
        try { JsonDocument.Parse(text, Strict).Dispose(); return true; }
        catch (JsonException) { return false; }
    }

    static JsonObject Section(JsonObject root, string name) => root[name] as JsonObject ?? (JsonObject)(root[name] = new JsonObject());

    static readonly string[] InstallRoots = { "portablePackageUserRoot", "portablePackageMachineRoot", "defaultInstallRoot" };

    /// <summary>An install folder set in winget's settings (a portable package's or the default one) refuses the install: KOS installs only where the package itself says.</summary>
    public static string? InstallRootProblem(string json)
    {
        var behavior = JsonNode.Parse(json, documentOptions: Jsonc)?["installBehavior"] as JsonObject;
        return InstallRoots.FirstOrDefault(k => behavior?[k] is not null) is { } set ? Txt.WingetInstallRootSet(set) : null;
    }

    /// <summary>
    /// The settings winget will read during the install, checked once and then held: opened read only with read sharing, so nobody can change
    /// them (or move LocalState) between this check and the end of the install. Null with why when they are not as KOS needs.
    /// </summary>
    static SettingsHandle? HoldSettings(string path, out string? problem)
    {
        SettingsHandle? held = null;
        try
        {
            held = SettingsHandle.Open(path, write: false, out problem);
            if (held is null) return null;
            // strict JSON (comments only, as winget reads it): a file winget couldn't parse would make it fall back to settings it keeps elsewhere
            var root = JsonNode.Parse(held.Text, documentOptions: Strict) as JsonObject;
            problem = SettingsOk(root) ? InstallRootProblem(held.Text) : Txt.WingetSettingsNotKept(path);
            if (problem is null) return held;
            held.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            held?.Dispose();
            problem = Txt.WingetSettingsUnreadable(path, ex.Message);
            return null;
        }
    }

    /// <summary>"winget settings export" names the settings file winget reads; it must be the one KOS checked.</summary>
    public static string? SettingsFileProblem(string export, string path)
    {
        try
        {
            var file = (string?)JsonNode.Parse(export[export.IndexOf('{')..], documentOptions: Jsonc)?["userSettingsFile"];
            return file is not null && string.Equals(Path.GetFullPath(file), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ? null : Txt.WingetSettingsElsewhere(file ?? "?", path);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or NotSupportedException) { return Txt.WingetUnreadable; }
    }

    /// <summary>
    /// "winget settings export": an administrator setting that skips the installer's hash or the malware scan, or a settings file it can't
    /// read, refuses the install (null when none is on).
    /// </summary>
    public static string? AdminSettingsProblem(string export)
    {
        try
        {
            var admin = JsonNode.Parse(export[export.IndexOf('{')..], documentOptions: Jsonc)?["adminSettings"] as JsonObject;
            if (admin is null) return Txt.WingetUnreadable;
            var on = new[] { "InstallerHashOverride", "LocalArchiveMalwareScanOverride", "BypassCertificatePinningForMicrosoftStore" }
                .Where(k => admin[k]?.GetValueKind() == JsonValueKind.True).ToList();
            return on.Count == 0 ? null : Txt.WingetAdminSettingOn(string.Join(", ", on));
        }
        catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException or InvalidOperationException) { return Txt.WingetUnreadable; }
    }

    /// <summary>"winget source list": the winget source must point to Microsoft's repository (an administrator could have replaced it).</summary>
    public static string? SourceProblem(string list) =>
        Lines(list).Any(l => Regex.IsMatch(l, @"^winget\s+" + Regex.Escape(SourceUrl) + @"(\s|$)")) ? null : Txt.WingetSourceChanged;

    /// <summary>
    /// The elevated job: checks winget, its settings and source, recreates %windir%\Temp if it is missing (installers running as SYSTEM
    /// need it), installs the package and reads it back with "winget list". ExitOk only when winget lists it afterwards.
    /// </summary>
    public static async Task<int> InstallAsync(string id, CancellationToken ct)
    {
        CheckId(id);
        var (exe, problem) = Locate();
        if (exe is null) return Refuse(problem!);
        if (EnsureSettings(SettingsFile()) is { } settings) return Refuse(settings);
        using var held = HoldSettings(SettingsFile(), out var heldProblem); // kept until winget has exited
        if (held is null) return Refuse(heldProblem!);
        var export = await Run(exe, "settings export", TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
        if ((export.ExitCode != 0 ? Txt.WingetFailed(export.ExitCode) : AdminSettingsProblem(export.Output) ?? SettingsFileProblem(export.Output, SettingsFile())) is { } admin) return Refuse(admin);
        var sources = await Run(exe, "source list --disable-interactivity", TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
        if (SourceProblem(sources.Output) is { } source) return Refuse(source);
        EnsureWindowsTemp();
        var r = await Run(exe, InstallArgs(id), TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
        Log.Info($"winget install {id}: exit {r.ExitCode}{(r.TimedOut ? " (timed out)" : "")}\n{r.Output}");
        var listed = await Run(exe, ListArgs(id), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        var ok = listed.ExitCode == 0 && listed.Output.Contains(id, StringComparison.OrdinalIgnoreCase);
        Log.Info($"winget list {id}: exit {listed.ExitCode}, {(ok ? "installed" : "not listed")}");
        return ok ? ElevatedJob.ExitOk : ElevatedJob.ExitFailed;

        static int Refuse(string why) { Log.Warn($"winget install refused: {why}"); return ElevatedJob.ExitRefused; }
    }

    /// <summary>Windows' own: SYSTEM and Administrators full control, a creator full control of what it made, Users may create and traverse but not list; not inherited.</summary>
    internal const string WindowsTempSddl = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;FA;;;CO)(A;CI;0x100026;;;BU)";
    internal static string WindowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");

    /// <summary>Older KOS cleanup scripts deleted %windir%\Temp itself; MSI and MSIX installs as SYSTEM fail without it.</summary>
    internal static void EnsureWindowsTemp()
    {
        if (Directory.Exists(WindowsTemp)) return;
        var acl = new DirectorySecurity();
        acl.SetSecurityDescriptorSddlForm(WindowsTempSddl);
        new DirectoryInfo(WindowsTemp).Create(acl);
        Log.Info($"winget: {WindowsTemp} was missing; created.");
    }
}
