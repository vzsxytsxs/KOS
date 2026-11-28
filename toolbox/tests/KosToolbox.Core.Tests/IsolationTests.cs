using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Core tests never reach the host: the ProgramData root, the Toolbox log folder, the Governor folder and the data root are temp folders, and waking KOS Engine goes to the
/// test counter. These assert the redirect itself, so a broken one fails here before any other test can write the real log.
/// </summary>
public sealed class IsolationTests
{
    static string Temp => Path.GetFullPath(Path.GetTempPath());
    static bool Under(string path, string root) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void TheProgramDataAndDataRootsAreTempFoldersNotTheHosts()
    {
        Assert.True(Under(AppPaths.TheKosRoot, Temp), AppPaths.TheKosRoot);
        Assert.True(Under(AppPaths.DataRoot, Temp), AppPaths.DataRoot);
        Assert.False(Under(AppPaths.TheKosRoot, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)));
        Assert.False(Under(AppPaths.DataRoot, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\KOS"));
    }

    [Fact]
    public void TheToolboxLogAndTheGovernorFolderFollowTheTempRoot()
    {
        Assert.True(Under(Log.Directory, Temp), Log.Directory);
        Assert.True(Under(Log.CurrentFile, Temp), Log.CurrentFile);
        Assert.True(Under(GovernorFanCurve.Directory, Temp), GovernorFanCurve.Directory);
    }

    [Fact]
    public void WakingTheEngineGoesToTheTestCounterNotToTheLiveEngine()
    {
        Assert.Same(TestSandbox.Waker, GovernorFanCurve.Waker);
        var before = TestSandbox.WakeCalls;
        GovernorFanCurve.WakeEngine();
        Assert.Equal(before + 1, TestSandbox.WakeCalls);
    }
}
