using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The governor's log is the shared implementation (LogSink) with the governor's names: first tests of it (temp folders only, the sandbox moves both roots).</summary>
[Collection("ConfigStore.Root")]
public sealed class GovernorLogTests
{
    [Fact]
    public void The_governor_log_goes_to_its_own_administrators_folder_when_elevated_and_to_the_profile_otherwise()
    {
        var elevated = Path.Combine(ConfigStore.Root, "ElevatedLogs", "Governor");
        Assert.Equal(elevated, Log.Sink.ElevatedDirectory);
        Assert.Equal(Path.Combine(AppPaths.DataRoot, "Logs"), Log.Sink.UserDirectory);
        Assert.Equal(Elevation.IsAdmin ? elevated : Log.Sink.UserDirectory, Log.Directory);
        // The old Logs\Governor, which users could write, is not where it goes any more.
        Assert.NotEqual(Path.Combine(ConfigStore.Root, "Logs", "Governor"), Log.Directory);
    }

    [Fact]
    public void A_line_lands_in_a_governor_dated_file_of_that_folder_with_the_process_marker()
    {
        var dir = Log.Directory;
        Assert.StartsWith(Path.GetTempPath(), dir, StringComparison.OrdinalIgnoreCase); // the sandbox is in effect: nothing below can reach the host

        Log.Info("governor log test line");

        var file = Directory.GetFiles(dir, "governor-*.log").OrderBy(f => f, StringComparer.Ordinal).First(f => ReadShared(f).Contains("governor log test line"));
        var line = ReadShared(file).Split('\n').Last(l => l.Contains("governor log test line"));
        Assert.Contains("[INFO]", line);
        Assert.Contains($"[pid {Environment.ProcessId}", line);
        if (Elevation.IsAdmin) Assert.Contains(", admin]", line);
        Assert.Null(Log.Problem);
    }

    // Tests of other classes run in parallel and append to the same sandbox log: File.ReadAllText shares only with readers and
    // throws IOException when a write is open at that moment.
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Prune_removes_only_governor_logs_older_than_the_retention_from_its_own_folder()
    {
        Log.Info("makes the folder");
        var dir = Log.Directory;
        var old = Path.Combine(dir, "governor-20200101.log");
        File.WriteAllText(old, "x");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-45));
        var foreign = Path.Combine(dir, "toolbox-20200101.log");
        File.WriteAllText(foreign, "x");
        File.SetLastWriteTime(foreign, DateTime.Now.AddDays(-45));
        try
        {
            Log.Prune();

            Assert.False(File.Exists(old));
            Assert.True(File.Exists(foreign));
            Assert.True(Directory.GetFiles(dir, "governor-*.log").Length >= 1); // today's stays
        }
        finally { try { File.Delete(foreign); File.Delete(old); } catch (IOException) { /* temp cleanup: the sandbox is deleted at exit */ } }
    }
}
