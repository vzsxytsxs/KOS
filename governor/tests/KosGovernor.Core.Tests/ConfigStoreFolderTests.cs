using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using Xunit;
using Xunit.Abstractions;

namespace KosGovernor.Core.Tests;

/// <summary>The governor's folder now uses the shared rule (AdminFolder): same refusals as before, in a temp root.</summary>
[Collection("ConfigStore.Root")]
public sealed class ConfigStoreFolderTests : IDisposable
{
    readonly string _saved = ConfigStore.Root;
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-govfolder-" + Guid.NewGuid().ToString("N"));

    readonly ITestOutputHelper _out;

    public ConfigStoreFolderTests(ITestOutputHelper output)
    {
        _out = output;
        Directory.CreateDirectory(_root);
        if (Elevation.IsAdmin)
        {
            // The root is "TheKOS" for this test: owned by the Administrators group, set explicitly (the default owner of an elevated token depends on the PC).
            var info = new DirectoryInfo(_root);
            var acl = info.GetAccessControl();
            acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            info.SetAccessControl(acl);
        }
        ConfigStore.Root = _root;
    }

    public void Dispose()
    {
        var link = Path.Combine(_root, "Governor"); // this test's folder, worked out before the root is put back
        ConfigStore.Root = _saved;
        try { if (Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(link); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup */ }
        try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup: left to the OS */ }
    }

    [Fact]
    public void A_missing_folder_has_no_problem_and_prepare_creates_it_protected()
    {
        Assert.StartsWith(_root, ConfigStore.Directory);
        Assert.Null(ConfigStore.FolderProblem());
        if (!Elevation.IsAdmin) { _out.WriteLine("NOT RUN (A_missing_folder_has_no_problem_and_prepare_creates_it_protected, second half): needs an elevated shell; not exercised in this run."); return; }
        ConfigStore.PrepareDirectory();
        Assert.True(Directory.Exists(ConfigStore.Directory));
        Assert.Null(ConfigStore.FolderProblem());
        Assert.True(new DirectoryInfo(ConfigStore.Directory).GetAccessControl().AreAccessRulesProtected);
    }

    [Fact]
    public void A_TheKOS_root_owned_by_a_user_is_refused_and_the_governor_folder_is_not_created()
    {
        var info = new DirectoryInfo(_root);
        var acl = info.GetAccessControl();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        info.SetAccessControl(acl);

        Assert.Throws<InvalidOperationException>(() => ConfigStore.PrepareDirectory());

        Assert.False(Directory.Exists(ConfigStore.Directory));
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
