using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Tests;
using Xunit;
using Xunit.Abstractions;

namespace KosGovernor.Core.Tests;

[CollectionDefinition(nameof(StateOwnerAlone), DisableParallelization = true)]
public sealed class StateOwnerAlone { }

/// <summary>Sets the default owner of the test process's token, so it runs alone and puts the sandbox's owner back after.</summary>
[Collection(nameof(StateOwnerAlone))]
public sealed class StateOwnerTests(ITestOutputHelper output) : IDisposable
{
    public void Dispose() => TestTokenOwner.Apply();

    /// <summary>
    /// The gamemode journal is written in place no more: a rewrite replaces one an earlier engine left owned by the user (UAC off, started from Git Bash), which
    /// RestoreJournal refuses, instead of writing into it and keeping that owner forever.
    /// </summary>
    [Fact]
    public void The_gamemode_journal_rewrite_replaces_a_file_left_owned_by_the_user()
    {
        if (!Elevation.IsAdmin) { output.WriteLine("NOT RUN: needs an elevated shell; not exercised in this run."); return; }
        Assert.True(TestTokenOwner.Set(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)));
        ConfigStore.PrepareDirectory();
        var path = Path.Combine(ConfigStore.Directory, "gamemode-state.json");
        File.WriteAllText(path, "{}");
        var acl = new FileSecurity();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        new FileInfo(path).SetAccessControl(acl);
        Assert.NotNull(ConfigStore.OwnerProblem(path)); // the premise
        try
        {
            GamemodeSystem.Save(new GamemodeSystemState());
            Assert.Null(ConfigStore.OwnerProblem(path));
        }
        finally { File.Delete(path); }
    }
}
