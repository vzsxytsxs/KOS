using System.Diagnostics;
using KosToolbox.Core.Execution;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The governor's folder now uses the shared rule (AdminFolder): same refusals as before, in a temp root.</summary>
[Collection("ConfigStore.Root")]
public sealed class ConfigStoreFolderTests : IDisposable
{
    readonly string _saved = ConfigStore.Root;
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-govfolder-" + Guid.NewGuid().ToString("N"));

    public ConfigStoreFolderTests() { Directory.CreateDirectory(_root); ConfigStore.Root = _root; }

    public void Dispose()
    {
        ConfigStore.Root = _saved;
        try { var link = ConfigStore.Directory; if (Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(link); } catch (IOException) { /* temp cleanup */ }
        try { Directory.Delete(_root, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    [Fact]
    public void A_missing_folder_has_no_problem_and_prepare_creates_it_protected()
    {
        Assert.StartsWith(_root, ConfigStore.Directory);
        Assert.Null(ConfigStore.FolderProblem());
        if (!Elevation.IsAdmin) return; // only an administrator can make the Administrators group the owner
        ConfigStore.PrepareDirectory();
        Assert.True(Directory.Exists(ConfigStore.Directory));
        Assert.Null(ConfigStore.FolderProblem());
        Assert.True(new DirectoryInfo(ConfigStore.Directory).GetAccessControl().AreAccessRulesProtected);
    }

    [Fact]
    public void A_junction_in_place_of_the_folder_is_refused_and_nothing_is_written_through_it()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{ConfigStore.Directory}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();

        Assert.NotNull(ConfigStore.FolderProblem());
        Assert.Throws<InvalidOperationException>(() => ConfigStore.PrepareDirectory());
        Assert.Throws<InvalidOperationException>(() => ConfigStore.Load());
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }
}
