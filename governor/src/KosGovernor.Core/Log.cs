using KosToolbox.Core.Persistence;

namespace KosGovernor.Core;

/// <summary>
/// The governor's log (governor-yyyyMMdd.log; interface and engine, both elevated): the governor's instance of <see cref="LogSink"/>, which holds the
/// folder rules (administrators only under %ProgramData%\TheKOS\ElevatedLogs\Governor, never through a link), rotation and retention.
/// </summary>
public static class Log
{
    internal static readonly LogSink Sink = new("Governor", "governor", () => ConfigStore.Root, () => AppPaths.UserLogsDirectory);

    /// <summary>The folder this process writes.</summary>
    public static string Directory => Sink.Directory;
    /// <summary>Null when the log is being written; otherwise the reason.</summary>
    public static string? Problem => Sink.Problem;

    public static void Info(string message) => Sink.Info(message);
    public static void Warn(string message) => Sink.Warn(message);
    public static void Error(string message, Exception? ex = null) => Sink.Error(message, ex);

    /// <summary>Applies the retention to this process's folder (nothing is created; the first line prepares it).</summary>
    public static void Prune() => Sink.Prune();
}
