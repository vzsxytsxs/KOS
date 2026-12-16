using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Safety;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

[CollectionDefinition(nameof(ProcessTokenOwner), DisableParallelization = true)]
public sealed class ProcessTokenOwner { }

/// <summary>
/// The owner of the files KOS writes in its admin folders, whatever started the program. These tests change the default owner of the test process's token,
/// so they run alone (no other test creates a file meanwhile) and put back the sandbox's owner after.
/// </summary>
[Collection(nameof(ProcessTokenOwner))]
public sealed class DefaultOwnerTests(ITestOutputHelper output) : IDisposable
{
    static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    static SecurityIdentifier User => WindowsIdentity.GetCurrent().User!;
    readonly string _dir = TestLinks.NewTemp("kos-owner-");
    RawAcl? _dacl;

    public void Dispose()
    {
        TestTokenOwner.Apply();
        if (_dacl is { } dacl) AdminFolder.WithProcessToken(t => AdminFolder.SetDefaultDacl(t, dacl));
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp: left to the OS */ }
    }

    static SecurityIdentifier OwnerOf(string file) => (SecurityIdentifier)new FileInfo(file).GetAccessControl().GetOwner(typeof(SecurityIdentifier))!;

    string NewFile(string name) { var f = Path.Combine(_dir, name); File.WriteAllText(f, "x"); return f; }

    /// <summary>What a file an earlier KOS run made under Git Bash with UAC off looks like (2026-12-16: config.json, director.json, ...).</summary>
    static void OwnByUser(string file)
    {
        var acl = new FileSecurity();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        new FileInfo(file).SetAccessControl(acl);
        Assert.NotNull(AdminFolder.OwnerProblem(file)); // the premise: every reader refuses it
    }

    [Fact]
    public void A_program_started_by_a_launcher_that_made_the_user_the_default_owner_creates_files_the_Administrators_group_owns()
    {
        if (TestLinks.NotElevated(output)) return;
        Assert.True(AdminFolder.WithProcessToken(t => (_dacl = AdminFolder.DefaultDacl(t)) is not null));
        // Git Bash's runtime does both; with UAC off a KOS program started from it inherited them (measured 2026-12-16: owner and a full-access ACE for the user)
        Assert.True(TestTokenOwner.Set(User));
        var gitBash = new RawAcl(GenericAcl.AclRevision, 2);
        gitBash.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x10000000, User, false, null));
        Assert.True(AdminFolder.WithProcessToken(t => AdminFolder.SetDefaultDacl(t, gitBash)));
        Assert.Equal(User, OwnerOf(NewFile("before.txt"))); // the premise: what config.json got on 2026-12-16

        Assert.True(AdminFolder.UseAdministratorsAsDefaultOwner());

        var after = NewFile("after.txt");
        Assert.Equal(Admins, OwnerOf(after));
        Assert.Null(AdminFolder.OwnerProblem(after));
        RawAcl? now = null;
        Assert.True(AdminFolder.WithProcessToken(t => (now = AdminFolder.DefaultDacl(t)) is not null));
        var aces = now!.Cast<CommonAce>().ToList();
        Assert.DoesNotContain(aces, a => a.SecurityIdentifier == User);
        Assert.Contains(aces, a => a.SecurityIdentifier == Admins && a.AccessMask == 0x10000000);
        Assert.Contains(aces, a => a.SecurityIdentifier.IsWellKnown(WellKnownSidType.LocalSystemSid) && a.AccessMask == 0x10000000);
    }

    [Fact]
    public void ReplaceFile_leaves_a_file_this_process_owns_where_one_owned_by_the_user_was()
    {
        if (TestLinks.NotElevated(output)) return;
        Assert.True(TestTokenOwner.Set(Admins));
        var file = NewFile("state.json");
        OwnByUser(file);

        AdminFolder.ReplaceFile(file, "{}");

        Assert.Equal("{}", File.ReadAllText(file));
        Assert.Null(AdminFolder.OwnerProblem(file));
        Assert.False(File.Exists(file + ".tmp"));
    }

    /// <summary>The writers whose readers check the owner: a rewrite heals a file left owned by the user instead of keeping (or refusing) it.</summary>
    [Fact]
    public void The_toolbox_state_writers_replace_a_file_left_owned_by_the_user()
    {
        if (TestLinks.NotElevated(output)) return;
        Assert.True(TestTokenOwner.Set(Admins));

        GpuTuner.PrepareDirectory(GpuTuner.SignInDirectory);
        var clock = Path.Combine(GpuTuner.SignInDirectory, "gpu-clock-lock.json");
        File.WriteAllText(clock, "{}");
        OwnByUser(clock);
        ClockLockRecord.Write("00000000:01:00.0", 1500);
        Assert.Null(AdminFolder.OwnerProblem(clock));
        Assert.Equal(1500, ClockLockRecord.Read("00000000:01:00.0")); // and its reader takes it again
        ClockLockRecord.Write("00000000:01:00.0", 0);

        GpuTuner.PrepareDirectory(GuardFiles.Folder);
        var pending = GuardFiles.Pending;
        File.WriteAllText(pending, "");
        OwnByUser(pending);
        GuardFiles.Write(pending, "x"); // refused (threw) before: the safety net could never be armed again
        Assert.Null(AdminFolder.OwnerProblem(pending));
        File.Delete(pending);

        GpuTuner.PrepareDirectory(KosSnapshots.Folder);
        File.WriteAllText(KosSnapshots.MachineLastGood, "{}");
        OwnByUser(KosSnapshots.MachineLastGood);
        KosSnapshots.SaveMachine(new KosSnapshot());
        Assert.Null(AdminFolder.OwnerProblem(KosSnapshots.MachineLastGood));
        File.Delete(KosSnapshots.MachineLastGood);
    }
}
