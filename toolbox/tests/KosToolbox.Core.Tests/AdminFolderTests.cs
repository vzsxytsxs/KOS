using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The one folder rule under ProgramData\TheKOS (toolbox and governor share it): L2, temp folders only.</summary>
public sealed class AdminFolderTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-adminfolder-");
    public void Dispose() => TestLinks.Delete(_root);

    [Fact]
    public void Prepare_creates_a_protected_folder_owned_by_the_administrators()
    {
        if (!Elevation.IsAdmin) return; // only an administrator can make the Administrators group the owner; CI and the dev shell are elevated
        var dir = Path.Combine(_root, "Logs");
        AdminFolder.Prepare(_root, dir);

        var acl = new DirectoryInfo(dir).GetAccessControl();
        Assert.True(acl.AreAccessRulesProtected);
        Assert.Equal(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), acl.GetOwner(typeof(SecurityIdentifier)));
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        var usersRules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Where(r => r.IdentityReference == users).ToList();
        Assert.NotEmpty(usersRules); // read and run is there
        foreach (var rule in usersRules) Assert.Equal((FileSystemRights)0, rule.FileSystemRights & write);
        Assert.Null(AdminFolder.Problem(_root, dir));
    }

    [Fact]
    public void A_junction_is_refused_as_the_folder_and_as_the_root()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "target")).FullName;
        var dir = Path.Combine(_root, "linked");
        TestLinks.Junction(dir, target);
        Assert.Contains(dir, AdminFolder.Problem(_root, dir));
        Assert.Throws<InvalidOperationException>(() => AdminFolder.Prepare(_root, dir));

        var linkedRoot = Path.Combine(_root, "linkedroot");
        TestLinks.Junction(linkedRoot, target);
        Assert.Contains(linkedRoot, AdminFolder.Problem(linkedRoot, Path.Combine(linkedRoot, "x")));
        Assert.False(Directory.Exists(Path.Combine(target, "x"))); // nothing was created through the link
    }

    [Fact]
    public void A_folder_owned_by_a_user_is_refused_and_its_ACL_is_not_rewritten()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "mine")).FullName;
        TestLinks.OwnByCurrentUser(dir);
        var before = TestLinks.Sddl(dir);

        Assert.NotNull(AdminFolder.Problem(_root, dir));
        Assert.Throws<InvalidOperationException>(() => AdminFolder.Prepare(_root, dir));
        Assert.Equal(before, TestLinks.Sddl(dir));
    }

    [Fact]
    public void An_existing_folder_of_the_administrators_is_used_as_it_is_and_its_ACL_is_never_rewritten()
    {
        if (!Elevation.IsAdmin) return; // the folder made by an elevated test is owned by the Administrators group
        var dir = Directory.CreateDirectory(Path.Combine(_root, "existing")).FullName;
        var info = new DirectoryInfo(dir);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(acl);
        var before = TestLinks.Sddl(dir);

        AdminFolder.Prepare(_root, dir);

        Assert.Equal(before, TestLinks.Sddl(dir)); // it did not tighten or loosen anything
    }

    [Fact]
    public void Owners_system_administrators_and_trustedinstaller_pass_and_a_user_does_not()
    {
        // cmd.exe belongs to TrustedInstaller on a Windows install (read only: nothing is changed).
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        Assert.Null(AdminFolder.OwnerProblem(cmd));
        // A path that doesn't exist can't be read: refused, with a reason, never "fine".
        Assert.NotNull(AdminFolder.OwnerProblem(Path.Combine(_root, "missing.txt")));
        var mine = Directory.CreateDirectory(Path.Combine(_root, "owned-by-me")).FullName;
        TestLinks.OwnByCurrentUser(mine);
        Assert.NotNull(AdminFolder.OwnerProblem(mine));
    }

    [Fact]
    public void IsLink_sees_a_junction_and_nothing_else()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "t")).FullName;
        var link = Path.Combine(_root, "l");
        TestLinks.Junction(link, target);
        Assert.True(AdminFolder.IsLink(link));
        Assert.False(AdminFolder.IsLink(target));
        Assert.False(AdminFolder.IsLink(Path.Combine(_root, "absent")));
    }
}
