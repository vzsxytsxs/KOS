using System.IO;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Settings log card reports the folder this process writes and both folders the user can open (nothing is opened: only the paths and the commands are read).</summary>
[Collection("AppPaths.DataRoot")] // reads the statics other classes point at their own temp folders
public sealed class LogStatusTests
{
    static bool Under(string path, string root) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void The_card_names_the_users_folder_the_administrators_folder_and_the_one_this_process_writes()
    {
        var vm = new LogStatusViewModel();

        Assert.Equal(Path.Combine(AppPaths.DataRoot, "Logs"), vm.UserDirectory);
        Assert.Equal(Path.Combine(AppPaths.TheKosRoot, "ElevatedLogs", "Toolbox"), vm.ElevatedDirectory);
        Assert.Equal(Elevation.IsAdmin ? vm.ElevatedDirectory : vm.UserDirectory, vm.Directory);
        Assert.NotEqual(vm.UserDirectory, vm.ElevatedDirectory);
        Assert.True(Under(vm.UserDirectory, Path.GetTempPath()), vm.UserDirectory); // the sandbox is in effect
        Assert.NotNull(vm.OpenUserCommand);
        Assert.NotNull(vm.OpenElevatedCommand);
    }

    [Fact]
    public void The_problem_of_the_log_is_the_view_models_problem_and_there_is_no_permissions_fix_any_more()
    {
        var vm = new LogStatusViewModel();

        Assert.Equal(Log.Problem, vm.Problem);
        Assert.Equal(Log.Problem is not null, vm.HasProblem);
        Assert.Null(typeof(LogStatusViewModel).GetProperty("FixCommand")); // the user-writable folder and its grant are gone
    }
}
