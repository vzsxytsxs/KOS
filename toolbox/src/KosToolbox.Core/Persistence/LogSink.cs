using KosToolbox.Core.Execution;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Persistence;

/// <summary>
/// The one daily-log implementation (Toolbox, KOS Firewall, KOS Equalizer, governor interface and engine), parameterised by the app name,
/// the file prefix and the limits. Each process writes to exactly one of two folders, chosen by whether it is elevated:
/// <list type="bullet">
/// <item>Elevated: <c>%ProgramData%\TheKOS\ElevatedLogs\&lt;app&gt;</c>, writable only by administrators. It is made with
/// <see cref="AdminFolder"/> (born protected, a link or a foreign owner is refused, the ACL of an existing folder is never rewritten), so a standard user
/// cannot plant a link there for an elevated process to append to or prune through. The old user-writable <c>Logs\Toolbox</c> and <c>Logs\Governor</c>
/// are never written, pruned or re-protected by this code.</item>
/// <item>Not elevated: <c>%LOCALAPPDATA%\KOS\Toolbox\Logs</c> (<see cref="AppPaths.UserLogsDirectory"/>), the user's own profile.</item>
/// </list>
/// A file or folder that is a link is never written to or deleted through. Size-based rotation (<c>.1.log</c>, <c>.2.log</c>) and age/count retention.
/// If writing fails the destination doesn't change: <see cref="Problem"/> says why so the UI can report it.
/// Native AOT safe (no reflection, COM or WPF): the engine writes through it.
/// </summary>
public sealed class LogSink
{
    /// <summary>The folder under TheKOS for the logs of elevated processes (a new name: the old Logs folder can be user-owned on existing PCs).</summary>
    public const string ElevatedFolder = "ElevatedLogs";
    public const long DefaultMaxFileBytes = 5 * 1024 * 1024;
    public const int DefaultRetentionDays = 30, DefaultMaxFiles = 60;

    readonly string _app, _prefix;
    readonly Func<string> _programDataRoot, _userDirectory;
    readonly long _maxFileBytes;
    readonly int _retentionDays, _maxFiles;
    readonly object _gate = new();
    string? _problem;
    string? _preparedDirectory;

    /// <param name="app">Folder name under ElevatedLogs, for example "Toolbox" or "Governor".</param>
    /// <param name="prefix">File name prefix: "toolbox" gives toolbox-20261011.log.</param>
    /// <param name="programDataRoot">The TheKOS folder under ProgramData (read at every use: tests move it).</param>
    /// <param name="userDirectory">Where a process that is not elevated writes (read at every use).</param>
    public LogSink(string app, string prefix, Func<string> programDataRoot, Func<string> userDirectory,
        long maxFileBytes = DefaultMaxFileBytes, int retentionDays = DefaultRetentionDays, int maxFiles = DefaultMaxFiles)
    {
        (_app, _prefix, _programDataRoot, _userDirectory) = (app, prefix, programDataRoot, userDirectory);
        (_maxFileBytes, _retentionDays, _maxFiles) = (maxFileBytes, retentionDays, maxFiles);
    }

    /// <summary>Whether this process writes the admin-only folder. Replaceable by the tests of this assembly only.</summary>
    internal Func<bool> IsElevated { get; set; } = () => Elevation.IsAdmin;

    /// <summary>Null when the log is being written; otherwise the reason, in English.</summary>
    public string? Problem { get => _problem; private set { _problem = value; ProblemChanged?.Invoke(); } }
    public event Action? ProblemChanged;

    public string ElevatedDirectory => Path.Combine(_programDataRoot(), ElevatedFolder, _app);
    public string UserDirectory => _userDirectory();
    /// <summary>The folder this process writes.</summary>
    public string Directory => IsElevated() ? ElevatedDirectory : UserDirectory;
    public string CurrentFile => FileFor(Directory, DateTime.Now, 0);

    string FileFor(string dir, DateTime day, int part) =>
        Path.Combine(dir, part == 0 ? $"{_prefix}-{day:yyyyMMdd}.log" : $"{_prefix}-{day:yyyyMMdd}.{part}.log");

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    /// <summary>Prepares the folder of this process and applies retention to it; a failure is kept in <see cref="Problem"/>.</summary>
    public void Initialize()
    {
        try
        {
            lock (_gate) Prepare(Directory);
            Prune();
        }
        catch (Exception ex) { Problem = $"The log folder {Directory} can't be prepared: {ex.Message}"; }
    }

    /// <summary>
    /// Makes sure the folder is usable. The elevated one is created and checked once per path with <see cref="AdminFolder"/>; after that only the
    /// (cheap) link check runs per line. The user's one is created if missing and refused when it is a link.
    /// </summary>
    void Prepare(string dir)
    {
        if (IsElevated())
        {
            if (!string.Equals(_preparedDirectory, dir, StringComparison.OrdinalIgnoreCase))
            {
                AdminFolder.Prepare(_programDataRoot(), Path.GetDirectoryName(dir)!); // ElevatedLogs, then the app folder: each born protected
                AdminFolder.Prepare(_programDataRoot(), dir);
                _preparedDirectory = dir;
            }
            else if (AdminFolder.IsLink(dir)) throw new InvalidOperationException(Txt.FolderIsLink(dir));
        }
        else
        {
            if (AdminFolder.IsLink(dir)) throw new InvalidOperationException(Txt.FolderIsLink(dir));
            System.IO.Directory.CreateDirectory(dir);
            if (AdminFolder.IsLink(dir)) throw new InvalidOperationException(Txt.FolderIsLink(dir));
        }
    }

    /// <summary>Removes logs of this process's folder older than the retention and keeps at most the limit; nothing is touched through a link or in a refused folder.</summary>
    public List<string> Prune()
    {
        try
        {
            var dir = Directory;
            if (!System.IO.Directory.Exists(dir)) return new();
            if ((IsElevated() ? AdminFolder.Problem(_programDataRoot(), dir) : (AdminFolder.IsLink(dir) ? Txt.FolderIsLink(dir) : null)) is not null) return new();
            return Prune(System.IO.Directory.GetFiles(dir, _prefix + "-*.log"), DateTime.Now);
        }
        catch (Exception) { return new(); } // log housekeeping must never stop a process (the engine calls it at start); the next start tries again
    }

    /// <summary>
    /// Retention for the given files: a file that is a link is left alone (never counted, never deleted). A file dated more than a day
    /// in the future was written while the clock was wrong (a PC that started in 2116): it would never get old and would hold one of
    /// the newest places, so it counts as the oldest instead, the first to go past the limit. Not deleted by its date: with the clock
    /// behind (a flat clock battery), every real log looks like that, and the history stays until the clock is right.
    /// </summary>
    internal List<string> Prune(IEnumerable<string> files, DateTime now)
    {
        var all = files.Select(f => new FileInfo(f)).Where(f => f.Exists && !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList();
        var ordered = all.OrderBy(f => f.LastWriteTime > now.AddDays(1)).ThenByDescending(f => f.LastWriteTime);
        var remove = ordered.Where((f, i) => i >= _maxFiles || f.LastWriteTime < now.AddDays(-_retentionDays)).Select(f => f.FullName).ToList();
        foreach (var f in remove) { try { File.Delete(f); } catch { /* in use by the other process; tries again next time */ } }
        return remove;
    }

    /// <summary>Today's file that still has room for the line; past the size limit, opens the next part.</summary>
    internal string Target(DateTime now, Func<string, long> sizeOf)
    {
        var dir = Directory;
        for (var part = 0; ; part++)
        {
            var f = FileFor(dir, now, part);
            if (sizeOf(f) < _maxFileBytes) return f;
        }
    }

    static long SizeOf(string f) { var i = new FileInfo(f); return i.Exists ? i.Length : 0; }

    /// <summary>
    /// A message as it goes into the file: text from outside (a phone's setting name, a file name, a device's) can't start a line that looks
    /// like an entry of its own. Each line break (CR, LF, CR LF) continues the entry on a new line that starts with <see cref="Continuation"/>
    /// (stack traces stay readable, and no search or parser can take it for an entry); every other control character, the Unicode line and
    /// paragraph separators and every format character (zero-width ones, bidi marks and overrides, soft hyphen, BOM, tag characters) become a
    /// visible \uXXXX (each half of a surrogate pair). A backslash stays as it is: the escapes show what was hidden, the text is still the sender's.
    /// </summary>
    internal static string Clean(string? message)
    {
        message ??= "";
        var b = new System.Text.StringBuilder(message.Length + 16);
        for (var i = 0; i < message.Length; i++)
        {
            var c = message[i];
            if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < message.Length && message[i + 1] == '\n') i++;
                b.Append(Environment.NewLine).Append(Continuation);
            }
            else if (c != '\t' && (char.IsControl(c) || (int)c is 0x2028 or 0x2029 || IsFormat(message, i)))
                b.Append("\\u").Append(((int)c).ToString("X4"));
            else b.Append(c);
        }
        return b.ToString();
    }

    /// <summary>What starts each further line of an entry: a timestamp can't start like it.</summary>
    internal const string Continuation = "    | ";

    // the category of a surrogate pair is read at its first half: the second half of a format pair goes with it
    static bool IsFormat(string s, int i) => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(s, i) == System.Globalization.UnicodeCategory.Format
        || (char.IsLowSurrogate(s[i]) && i > 0 && char.IsHighSurrogate(s[i - 1])
            && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(s, i - 1) == System.Globalization.UnicodeCategory.Format);

    public void Write(string level, string message)
    {
        var now = DateTime.Now;
        var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [pid {Environment.ProcessId}{(IsElevated() ? ", admin" : "")}] {Clean(message)}{Environment.NewLine}";
        lock (_gate)
        {
            Exception? last = null;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Prepare(Directory);
                    var file = Target(now, SizeOf);
                    if (AdminFolder.IsLink(file)) throw new InvalidOperationException(Txt.LogFileIsLink(file));
                    File.AppendAllText(file, line);
                    if (_problem is not null) Problem = null;
                    return;
                }
                catch (InvalidOperationException ex) { last = ex; _preparedDirectory = null; break; } // refused folder or link: no point in trying again
                catch (IOException ex) { last = ex; _preparedDirectory = null; Thread.Sleep(30); } // the other process is writing, or the folder went away
                catch (UnauthorizedAccessException ex) { last = ex; break; }
            }
            var text = $"The log can't be written to {Directory}: {last?.Message}";
            if (_problem != text) Problem = text;
        }
    }
}
