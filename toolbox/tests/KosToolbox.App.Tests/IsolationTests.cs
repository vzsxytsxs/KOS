using System.IO;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The view-model tests never reach the host: the log folder, the ProgramData root and the data root are temp folders, and waking KOS Engine goes
/// to the test counter instead of the live engine's event. Each test that would write or signal asserts the redirect FIRST, so a broken
/// redirect fails it before anything is written or signalled.
/// </summary>
[Collection("AppPaths.DataRoot")] // reads the statics other classes point at their own temp folders
public sealed class IsolationTests
{
    static string Temp => Path.GetFullPath(Path.GetTempPath());
    static bool Under(string path, string root) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    static string Real(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    [Fact]
    public void ProgramData_and_data_roots_are_temp_folders_not_the_hosts()
    {
        Assert.True(Under(AppPaths.TheKosRoot, Temp), AppPaths.TheKosRoot);
        Assert.True(Under(AppPaths.DataRoot, Temp), AppPaths.DataRoot);
        Assert.False(Under(AppPaths.TheKosRoot, Real(Environment.SpecialFolder.CommonApplicationData)));
        Assert.False(Under(AppPaths.DataRoot, Real(Environment.SpecialFolder.LocalApplicationData) + @"\KOS"));
        Assert.True(Under(GovernorFanCurve.Directory, Temp), GovernorFanCurve.Directory); // the Governor config folder follows
    }

    [Fact]
    public void Toolbox_log_folder_is_under_the_temp_root_and_a_line_lands_there()
    {
        // The asserts come first: with a broken redirect the test fails here, before Log.Info could write the real log.
        Assert.True(Under(Log.Directory, Temp), Log.Directory);
        Assert.False(Under(Log.Directory, Real(Environment.SpecialFolder.CommonApplicationData)), Log.Directory);
        Assert.True(Under(Log.CurrentFile, Temp), Log.CurrentFile);

        Log.Info("isolation test line");
        Assert.True(File.Exists(Log.CurrentFile));
        Assert.Contains("isolation test line", File.ReadAllText(Log.CurrentFile));
    }

    [Fact]
    public void Waking_the_engine_goes_to_the_test_counter_and_never_to_the_live_engine()
    {
        // First assert the seam is the test one: only then call it (the production Waker would open the host's Local\KosGovernor.Reload).
        Assert.Same(TestSandbox.Waker, GovernorFanCurve.Waker);

        var before = TestSandbox.WakeCalls;
        GovernorFanCurve.WakeEngine();
        GovernorFanCurve.WakeEngine();
        Assert.Equal(before + 2, TestSandbox.WakeCalls);
    }
}
