using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using KosToolbox.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// L2 test of the tree check the KOS uninstaller runs before it deletes a log tree by path (FolderTreeProblem in installer\KOS-Setup.iss). The PowerShell the script builds is
/// taken from the .iss itself (its string literals joined, Dir and Found filled in) and run on temp trees made here: nothing outside this test's temp folder is touched, and
/// Inno itself is not run. A folder not owned by SYSTEM/Administrators/TrustedInstaller, a link or hard link, or a folder that someone else can write in is refused and named;
/// files owned by a user are fine.
/// </summary>
public sealed class InstallerTreeCheckTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-treecheck-");
    readonly ITestOutputHelper _out;
    public InstallerTreeCheckTests(ITestOutputHelper output) => _out = output;
    public void Dispose() => TestLinks.Delete(_root);

    static string Iss() => File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", "KOS-Setup.iss")).Replace("\r\n", "\n");

    /// <summary>The PowerShell FolderTreeProblem passes to Powershell(): the Pascal string literals ('' is a quote) joined, Dir and Found replaced as the procedure escapes them.</summary>
    static string Script(string dir, string found)
    {
        var iss = Iss();
        var start = iss.IndexOf("function FolderTreeProblem(", StringComparison.Ordinal);
        Assert.True(start >= 0, "FolderTreeProblem is not in the script");
        var call = iss.IndexOf("Powershell(", start, StringComparison.Ordinal) + "Powershell(".Length;
        var end = iss.IndexOf(") <> 0 then", call, StringComparison.Ordinal);
        var expr = iss[call..end];
        var sb = new StringBuilder();
        for (var i = 0; i < expr.Length;)
        {
            var c = expr[i];
            if (c == '\'')
            {
                for (i++; ; i++)
                {
                    if (expr[i] == '\'') { if (i + 1 < expr.Length && expr[i + 1] == '\'') { sb.Append('\''); i++; continue; } i++; break; }
                    sb.Append(expr[i]);
                }
            }
            else if (char.IsLetter(c))
            {
                var j = i;
                while (j < expr.Length && char.IsLetterOrDigit(expr[j])) j++;
                sb.Append(expr[i..j] switch { "Dir" => dir.Replace("'", "''"), "Found" => found.Replace("'", "''"), var other => throw new InvalidOperationException("unknown name in the script: " + other) });
                i = j;
            }
            else i++; // spaces, '+' and line breaks between the pieces
        }
        return sb.ToString();
    }

    (int Exit, string Offender) Check(string dir)
    {
        var found = Path.Combine(_root, "offender-" + Guid.NewGuid().ToString("N") + ".txt");
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(dir, found)))) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        // A runner started from PowerShell 7 hands its PSModulePath down: Windows PowerShell 5.1 would then load PowerShell 7's security module and fail on Get-Acl. KOS Setup runs it with the system's own path.
        psi.Environment.Remove("PSModulePath");
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEnd();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        var offender = File.Exists(found) ? File.ReadAllText(found).Trim() : "";
        if (p.ExitCode is not (0 or 2)) offender += $" [stdout: {stdout.Trim()}] [stderr: {stderr.Trim()}]"; // an exit that isn't a verdict: show what PowerShell said
        return (p.ExitCode, offender);
    }

    string Folder(string relative)
    {
        var dir = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(dir)!);
        AdminFolder.Prepare(_root, dir); // born protected: owner Administrators, SYSTEM and Administrators full control, Users read and run
        return dir;
    }

    static void OwnFile(string file)
    {
        var info = new FileInfo(file);
        var acl = info.GetAccessControl();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        info.SetAccessControl(acl);
    }

    static void Grant(string dir, SecurityIdentifier who, FileSystemRights rights, InheritanceFlags inherit = InheritanceFlags.None, PropagationFlags prop = PropagationFlags.None)
    {
        var info = new DirectoryInfo(dir);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(who, rights, inherit, prop, AccessControlType.Allow));
        info.SetAccessControl(acl);
    }

    static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null), AuthUsers = new(WellKnownSidType.AuthenticatedUserSid, null), Everyone = new(WellKnownSidType.WorldSid, null);

    // ---------- passes ----------

    [Fact]
    public void A_tree_of_admin_folders_passes_even_with_files_a_user_owns_and_Users_read_access()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var toolbox = Folder(@"Logs\Toolbox");
        File.WriteAllText(Path.Combine(toolbox, "toolbox-20200101.log"), "old normal-Toolbox log");
        OwnFile(Path.Combine(toolbox, "toolbox-20200101.log")); // the old normal Toolbox's logs belong to the user
        File.WriteAllText(Path.Combine(logs, "admin.log"), "x");

        var (exit, offender) = Check(logs);

        Assert.True(exit == 0, $"exit {exit}: {offender}");
        Assert.Equal("", offender);
    }

    [Fact]
    public void An_inherit_only_entry_that_applies_to_what_is_created_later_does_not_count_and_a_quote_in_a_folder_name_is_fine()
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Folder("it's logs");
        Grant(tree, Users, FileSystemRights.Modify, InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly);

        var (exit, offender) = Check(tree);

        Assert.True(exit == 0, offender);
    }

    // ---------- refusals ----------

    [Fact]
    public void A_folder_inside_that_a_user_owns_is_refused_and_named()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var inner = Directory.CreateDirectory(Path.Combine(logs, "mine")).FullName;
        TestLinks.OwnByCurrentUser(inner);

        var (exit, offender) = Check(logs);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains(inner, offender);
        Assert.Contains("not owned", offender);
    }

    [Fact]
    public void A_folder_several_levels_down_is_looked_at_too()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var a = Folder(@"Logs\a");
        var b = Folder(@"Logs\a\b");
        Grant(Folder(@"Logs\a\b\c"), Users, FileSystemRights.Modify, InheritanceFlags.None);

        var (exit, offender) = Check(logs);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains(Path.Combine(b, "c"), offender);
    }

    [Fact]
    public void An_entry_that_cannot_be_read_stops_the_check_with_its_own_exit_code()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var closed = Folder(@"Logs\closed");
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var info = new DirectoryInfo(closed);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(everyone, FileSystemRights.ListDirectory | FileSystemRights.ReadData, AccessControlType.Deny));
        info.SetAccessControl(acl);
        try
        {
            var (exit, offender) = Check(logs);

            Assert.True(exit == 3, $"exit {exit}: {offender}"); // not 0: what can't be read is not trusted
            Assert.Contains("could not be read", offender);
        }
        finally
        {
            var open = info.GetAccessControl();
            open.RemoveAccessRule(new FileSystemAccessRule(everyone, FileSystemRights.ListDirectory | FileSystemRights.ReadData, AccessControlType.Deny));
            info.SetAccessControl(open); // so the temp folder can be cleaned up
        }
    }

    [Fact]
    public void The_top_folder_owned_by_a_user_is_refused()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Directory.CreateDirectory(Path.Combine(_root, "Logs")).FullName;
        TestLinks.OwnByCurrentUser(logs);

        var (exit, offender) = Check(logs);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains(logs, offender);
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("AuthenticatedUsers")]
    [InlineData("Everyone")]
    public void The_old_modify_entry_for_Users_or_anyone_wide_on_a_folder_is_refused(string who)
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var toolbox = Folder(@"Logs\Toolbox");
        Grant(toolbox, who switch { "Users" => Users, "AuthenticatedUsers" => AuthUsers, _ => Everyone }, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit); // what older versions set: Users:(OI)(CI)(M)

        var (exit, offender) = Check(logs);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains(toolbox, offender);
        Assert.Contains("can still write", offender);
    }

    [Theory]
    [InlineData(FileSystemRights.WriteData)]
    [InlineData(FileSystemRights.AppendData)]
    [InlineData(FileSystemRights.DeleteSubdirectoriesAndFiles)]
    [InlineData(FileSystemRights.Delete)]
    [InlineData(FileSystemRights.ChangePermissions)]
    [InlineData(FileSystemRights.TakeOwnership)]
    public void Each_right_that_writes_adds_deletes_or_takes_over_is_enough_to_refuse(FileSystemRights right)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Folder("Logs");
        Grant(tree, Users, right);

        var (exit, offender) = Check(tree);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains(tree, offender);
    }

    [Fact]
    public void A_junction_inside_the_tree_or_as_the_tree_is_refused_as_a_link()
    {
        if (TestLinks.NotElevated(_out)) return;
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var logs = Folder("Logs");
        var link = Path.Combine(logs, "j");
        TestLinks.Junction(link, target);
        var inside = Check(logs);
        Assert.True(inside.Exit == 2, $"exit {inside.Exit}: {inside.Offender}");
        Assert.Contains("a link", inside.Offender);
        Assert.Contains(link, inside.Offender);

        var top = Path.Combine(_root, "Linked");
        TestLinks.Junction(top, target);
        var asTree = Check(top);
        Assert.True(asTree.Exit == 2, $"exit {asTree.Exit}: {asTree.Offender}");
        Assert.Contains("a link", asTree.Offender);
    }

    [Fact]
    public void A_hard_link_inside_the_tree_is_refused()
    {
        if (TestLinks.NotElevated(_out)) return;
        var logs = Folder("Logs");
        var original = Path.Combine(_root, "original.txt");
        File.WriteAllText(original, "x");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{Path.Combine(logs, "hard.log")}\" \"{original}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();
        Assert.True(File.Exists(Path.Combine(logs, "hard.log")), "mklink /H failed");

        var (exit, offender) = Check(logs);

        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("hard.log", offender);
    }
}
