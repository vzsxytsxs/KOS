using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The tools folder lets only administrators write. When the Toolbox is not elevated, the tools that can be told where to keep their settings are started with that
/// pointed at the user's profile; when it is elevated, and for every other tool, nothing changes.
/// </summary>
public class ToolLaunchTests
{
    const string Root = @"C:\ProgramData\TheKOS\tools";
    const string State = @"C:\Users\test user\AppData\Local\KOS\Toolbox\tools-state"; // a space in the profile name: the path is quoted

    [Theory]
    [InlineData("DevManView", "DevManView.exe", "DevManView.cfg")]
    [InlineData("NetworkLatencyView", "NetworkLatencyView.exe", "NetworkLatencyView.cfg")]
    public void ANonElevatedLaunchPointsTheConfigToTheUsersProfile(string folder, string exe, string cfg)
    {
        var path = Path.Combine(Root, folder, exe);
        var (args, cwd, state) = ToolDiscovery.LaunchFor(path, elevated: false, State);
        Assert.Equal($"/cfg \"{Path.Combine(State, folder, cfg)}\"", args);
        Assert.Equal(Path.Combine(Root, folder), cwd);        // still starts from its own folder (its DLLs and language files)
        Assert.Equal(Path.Combine(State, folder), state);
    }

    [Fact]
    public void YCruncherStartsInItsStateFolderSoItsValidationFilesAreWrittenThere()
    {
        var (args, cwd, state) = ToolDiscovery.LaunchFor(Path.Combine(Root, "y-cruncher", "y-cruncher.exe"), elevated: false, State);
        Assert.Equal("", args);
        Assert.Equal(Path.Combine(State, "y-cruncher"), cwd);
        Assert.Equal(cwd, state);
    }

    [Theory]
    [InlineData("DevManView", "DevManView.exe")]
    [InlineData("NetworkLatencyView", "NetworkLatencyView.exe")]
    [InlineData("y-cruncher", "y-cruncher.exe")]
    public void AnElevatedToolIsStartedAsBefore(string folder, string exe)
    {
        var (args, cwd, state) = ToolDiscovery.LaunchFor(Path.Combine(Root, folder, exe), elevated: true, State);
        Assert.Equal("", args);
        Assert.Equal(Path.Combine(Root, folder), cwd);
        Assert.Null(state);
    }

    [Theory]
    [InlineData("CPUZ_3.01", "cpuz_x64.exe")]
    [InlineData("Serviwin", "ServiWin.exe")]
    [InlineData("WizTree", "WizTree64.exe")]
    public void AToolWithNoWayToMoveItsSettingsIsStartedAsBefore(string folder, string exe)
    {
        var (args, cwd, state) = ToolDiscovery.LaunchFor(Path.Combine(Root, folder, exe), elevated: false, State);
        Assert.Equal("", args);
        Assert.Equal(Path.Combine(Root, folder), cwd);
        Assert.Null(state);
    }

    [Theory]
    [InlineData("DEVMANVIEW.EXE")]
    [InlineData("NETWORKLATENCYVIEW.EXE")]
    [InlineData("Y-CRUNCHER.EXE")]
    public void TheFileNameIsMatchedWithoutCase(string exe)
    {
        var (_, _, state) = ToolDiscovery.LaunchFor(Path.Combine(Root, "x", exe), elevated: false, State);
        Assert.NotNull(state);
    }
}
