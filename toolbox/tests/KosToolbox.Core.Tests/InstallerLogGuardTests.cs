using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Setup's treatment of the old user-writable TheKOS\Logs\Toolbox, read from the script (Inno is not run here; the VM does that): the old Users grant is
/// removed only behind an owner and link check and without /T, a user-owned log tree is never deleted by path, and the elevated apps' log folders are checked
/// like the rest of the root. A raw delete or a grant that comes back fails these.
/// </summary>
public sealed class InstallerLogGuardTests
{
    static string Iss() => File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", "KOS-Setup.iss")).Replace("\r\n", "\n");

    static string Procedure(string iss, string name)
    {
        var m = Regex.Match(iss, @"^(procedure|function) " + Regex.Escape(name) + @"\b.*?^end;", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(m.Success, name + " is not in the script");
        return m.Value;
    }

    [Fact]
    public void No_Users_modify_grant_is_ever_added_to_the_log_folders()
    {
        Assert.DoesNotContain(":(OI)(CI)M", Iss());
        Assert.DoesNotContain("/grant *S-1-5-32-545:(OI)(CI)M", Iss());
    }

    [Fact]
    public void The_old_Users_grant_is_removed_only_when_Logs_and_Logs_Toolbox_are_admin_owned_non_links_and_never_with_recursion()
    {
        var body = Procedure(Iss(), "RemoveLegacyLogGrant");
        Assert.Contains("/remove:g *S-1-5-32-545 /L", body);
        Assert.DoesNotContain("/T", body);
        var ownerLogs = body.IndexOf("OwnedByAdmins(Logs)", StringComparison.Ordinal);
        var ownerToolbox = body.IndexOf("OwnedByAdmins(Toolbox)", StringComparison.Ordinal);
        var remove = body.IndexOf("/remove:g", StringComparison.Ordinal);
        Assert.True(ownerLogs >= 0 && ownerToolbox >= 0 && ownerLogs < remove && ownerToolbox < remove, "the owner and link checks must come before the icacls call");
        Assert.Contains("Exit;", body); // a folder that fails the check is skipped, not changed
        Assert.DoesNotContain("RaiseException", body); // and nothing is refused
        Assert.DoesNotContain("DelTree", body); // nor deleted
        Assert.Contains("RemoveLegacyLogGrant(Dir);", Procedure(Iss(), "LockRoot"));
    }

    [Fact]
    public void The_helper_it_uses_is_defined_and_checks_for_a_link_and_the_owner()
    {
        var body = Procedure(Iss(), "OwnedByAdmins");
        Assert.Contains("ReparsePoint", body);
        Assert.Contains("S-1-5-32-544", body);
        Assert.Contains("S-1-5-18", body);
    }

    [Fact]
    public void The_uninstall_never_deletes_a_log_tree_by_path_without_the_check()
    {
        var iss = Iss();
        var delLogs = Procedure(iss, "DelLogs"); // the only place that deletes the log trees, behind SafeToDelete
        Assert.Contains("LogsSafeToDelete(Data)", delLogs);
        Assert.Contains("SafeToDelete(Data + '\\ElevatedLogs')", delLogs);
        var elsewhere = iss.Replace(delLogs, "");
        Assert.DoesNotContain("DelIf(Data + '\\Logs')", elsewhere);
        Assert.DoesNotContain("DelIf(Data + '\\ElevatedLogs')", elsewhere);
        Assert.DoesNotContain("DelTree(Data + '\\Logs'", elsewhere);
        var logsSafe = Procedure(iss, "LogsSafeToDelete");
        Assert.Contains("SafeToDelete(Data + '\\Logs')", logsSafe);
        var safe = Procedure(iss, "SafeToDelete");
        Assert.Contains("OwnedByAdmins(Path)", safe);
        Assert.Contains("FolderTreeProblem(Path)", safe); // every folder's owner and permissions, and no link anywhere inside
        Assert.DoesNotContain("CheckTree", safe); // the old check looked at links only
        // the third branch (the whole TheKOS folder of a Windows that is not a KOS install) goes through the same check, folder by folder
        Assert.DoesNotContain("    DelIf(Data);\n  DelIf(ExpandConstant('{localappdata}", iss);
        Assert.Contains("DelDataGuarded(Data);", iss);
        var guarded = Procedure(iss, "DelDataGuarded");
        Assert.Contains("if SafeToDelete(Path) then DelIf(Path);", guarded);
        Assert.DoesNotContain("DelIf(Data)", guarded);
    }

    [Fact]
    public void The_elevated_log_folders_are_checked_like_the_rest_of_the_root_before_anything_is_changed()
    {
        var lockRoot = Procedure(Iss(), "LockRoot");
        var check = lockRoot.IndexOf("CheckFolder(Dir + '\\ElevatedLogs');", StringComparison.Ordinal);
        Assert.True(check >= 0);
        Assert.True(check < lockRoot.IndexOf("/inheritance:r", StringComparison.Ordinal), "checked before the permissions are changed");
        Assert.Contains("CheckFolder(Dir + '\\ElevatedLogs\\Toolbox');", lockRoot);
        Assert.Contains("CheckFolder(Dir + '\\ElevatedLogs\\Governor');", lockRoot);
    }
}
