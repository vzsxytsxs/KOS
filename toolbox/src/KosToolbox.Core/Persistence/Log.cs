namespace KosToolbox.Core.Persistence;

/// <summary>
/// The toolbox log: daily files named toolbox-yyyyMMdd.log, written by the Toolbox, KOS Firewall, KOS Equalizer and by everything that logs through the toolbox's
/// Core (the governor and the engine too). An elevated process writes %ProgramData%\TheKOS\ElevatedLogs\Toolbox (administrators only); the normal
/// (not elevated) Toolbox writes %LOCALAPPDATA%\KOS\Toolbox\Logs. The implementation, the folder rules and the rotation are <see cref="LogSink"/>;
/// this is only the toolbox's instance of it. <see cref="Problem"/> describes a failure to write so the UI can report it.
/// </summary>
public static class Log
{
    public const long MaxFileBytes = LogSink.DefaultMaxFileBytes;
    public const int RetentionDays = LogSink.DefaultRetentionDays, MaxFiles = LogSink.DefaultMaxFiles;

    internal static readonly LogSink Sink = new("Toolbox", "toolbox", () => AppPaths.TheKosRoot, () => AppPaths.UserLogsDirectory);

    /// <summary>Null when the log is being written; otherwise the reason, in English.</summary>
    public static string? Problem => Sink.Problem;
    public static event Action? ProblemChanged { add => Sink.ProblemChanged += value; remove => Sink.ProblemChanged -= value; }

    /// <summary>The folder this process writes (the administrators' one when elevated, the user's otherwise).</summary>
    public static string Directory => Sink.Directory;
    /// <summary>The folder every elevated process writes (the elevated Toolbox job, Firewall, Equalizer, the engine).</summary>
    public static string ElevatedDirectory => Sink.ElevatedDirectory;
    /// <summary>The folder the normal Toolbox writes, in the user's profile.</summary>
    public static string UserDirectory => Sink.UserDirectory;
    public static string CurrentFile => Sink.CurrentFile;

    public static void Info(string message) => Sink.Info(message);
    public static void Warn(string message) => Sink.Warn(message);
    public static void Error(string message, Exception? ex = null) => Sink.Error(message, ex);

    /// <summary>Prepares this process's log folder and applies retention to it (see <see cref="LogSink"/>).</summary>
    public static void Initialize() => Sink.Initialize();

    internal static List<string> Prune(IEnumerable<string> files, DateTime now) => Sink.Prune(files, now);
    internal static string Target(DateTime now, Func<string, long> sizeOf) => Sink.Target(now, sizeOf);
}
