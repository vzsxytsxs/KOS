using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>The one folder rule under ProgramData\TheKOS (toolbox and governor share it): L2, temp folders only.</summary>
public sealed class AdminFolderTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-adminfolder-");
    readonly ITestOutputHelper _out;
    public AdminFolderTests(ITestOutputHelper output) => _out = output;
    public void Dispose() => TestLinks.Delete(_root);

    [Fact]
    public void Prepare_creates_a_protected_folder_owned_by_the_administrators()
    {
        if (TestLinks.NotElevated(_out)) return; // only an administrator can make the Administrators group the owner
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
    public void A_folder_for_administrators_only_gives_nobody_else_anything()
    {
        if (TestLinks.NotElevated(_out)) return;
        var dir = Path.Combine(_root, "Stutters");
        AdminFolder.Prepare(_root, dir, usersRead: false);
        File.WriteAllText(Path.Combine(dir, "ring.etl"), "x");
        SecurityIdentifier[] allowed = [new(WellKnownSidType.BuiltinAdministratorsSid, null), new(WellKnownSidType.LocalSystemSid, null)];
        foreach (FileSystemSecurity acl in new FileSystemSecurity[] { new DirectoryInfo(dir).GetAccessControl(), new FileInfo(Path.Combine(dir, "ring.etl")).GetAccessControl() })
            Assert.All(acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(), r => Assert.Contains((SecurityIdentifier)r.IdentityReference, allowed));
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
    public void A_root_owned_by_a_user_makes_Prepare_refuse_and_create_nothing_but_Problem_leaves_the_root_to_its_callers()
    {
        var root = Directory.CreateDirectory(Path.Combine(_root, "theKos")).FullName;
        TestLinks.OwnByCurrentUser(root);
        var dir = Path.Combine(root, "Logs");

        var ex = Assert.Throws<InvalidOperationException>(() => AdminFolder.Prepare(root, dir));

        Assert.Contains(root, ex.Message);
        Assert.False(Directory.Exists(dir));
        // JunkCleaner passes a drive or ProgramData as the root: Problem must not judge its owner.
        Assert.Null(AdminFolder.Problem(root, dir));
    }

    [Fact]
    public void A_root_that_does_not_exist_is_made_protected_like_the_folders_in_it()
    {
        if (TestLinks.NotElevated(_out)) return;
        var root = Path.Combine(_root, "newKos");
        var dir = Path.Combine(root, "Logs");

        AdminFolder.Prepare(root, dir);

        Assert.True(new DirectoryInfo(root).GetAccessControl().AreAccessRulesProtected);
        Assert.Null(AdminFolder.OwnerProblem(root));
        Assert.Null(AdminFolder.Problem(root, dir));
    }

    [Fact]
    public void An_existing_folder_of_the_administrators_is_used_as_it_is_and_its_ACL_is_never_rewritten()
    {
        if (TestLinks.NotElevated(_out)) return;
        var dir = Directory.CreateDirectory(Path.Combine(_root, "existing")).FullName;
        TestLinks.OwnByAdministrators(dir); // explicit: the default owner of an elevated token depends on the PC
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

    /// <summary>
    /// The guard for every "if not elevated, return" in these tests: in an elevated shell the owner CAN be set, so none of them can be silently skipped by a PC where it
    /// couldn't. (xUnit 2 has no runtime skip; a shell that isn't elevated says "NOT RUN" in each test's output instead.)
    /// </summary>
    [Fact]
    public void An_elevated_shell_can_set_the_token_owner_and_make_a_folder_owned_by_the_Administrators_group()
    {
        if (TestLinks.NotElevated(_out)) return;
        Assert.True(TestTokenOwner.Apply(), "this elevated shell could not set the default owner of its token: the owner-dependent tests can't be trusted here");
        var made = Directory.CreateDirectory(Path.Combine(_root, "made")).FullName;
        // What the sandbox promised (KOS_TEST_TOKEN_OWNER=user is the deliberate way to run the suite as a shell whose elevated token defaults to the user, as one started from Git Bash).
        var expected = Environment.GetEnvironmentVariable("KOS_TEST_TOKEN_OWNER") == "user" ? System.Security.Principal.WindowsIdentity.GetCurrent().User! : new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        Assert.Equal(expected, new DirectoryInfo(made).GetAccessControl().GetOwner(typeof(SecurityIdentifier)));
        TestLinks.OwnByAdministrators(made); // explicit, whatever the default was: throws when it can't
        Assert.Null(AdminFolder.OwnerProblem(made));
    }

    [Fact]
    public void A_path_that_cannot_be_read_is_refused_with_a_reason_and_never_throws()
    {
        const string invalid = @"C:\foo:bar\baz"; // File.GetAttributes throws IOException for it, not FileNotFound
        Assert.Throws<IOException>(() => File.GetAttributes(invalid)); // the premise of this test
        Assert.True(AdminFolder.IsLink(invalid)); // can't tell: not trusted
        var problem = AdminFolder.Problem(_root, invalid);
        Assert.NotNull(problem);
        Assert.Contains("Couldn't check", problem);
        Assert.NotNull(AdminFolder.Problem(invalid, Path.Combine(_root, "x")));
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
