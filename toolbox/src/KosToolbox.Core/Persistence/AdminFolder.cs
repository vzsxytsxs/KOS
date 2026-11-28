using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Persistence;

/// <summary>
/// The one rule for a folder under %ProgramData%\TheKOS that only administrators may write (config, state and logs the elevated
/// processes read, apply or append to). The folder is born protected (owner Administrators, no inheritance, SYSTEM and Administrators
/// full control, Users read and run); the ACL of an existing folder is never rewritten (between the check and the write the path could
/// become a link); a folder or root that is a link, or an existing folder not owned by SYSTEM, Administrators or TrustedInstaller, is refused.
/// Used by the Toolbox, KOS Firewall, KOS Equalizer, the governor and the engine (no reflection, COM or WPF: safe for Native AOT).
/// </summary>
public static class AdminFolder
{
    /// <summary>The owner of files that Windows itself installs (the TrustedInstaller service SID).</summary>
    const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    /// <summary>
    /// Creates <paramref name="dir"/> protected if it doesn't exist; an existing one is only checked, never changed. Throws with the
    /// reason when <paramref name="root"/> or the folder is a link or the folder has a foreign owner.
    /// </summary>
    public static void Prepare(string root, string dir)
    {
        Directory.CreateDirectory(root);
        if (Problem(root, dir) is { } problem) throw new InvalidOperationException(problem);
        if (Directory.Exists(dir)) return;
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var acl = new DirectorySecurity();
        acl.SetOwner(admins);
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, inherit, PropagationFlags.None, AccessControlType.Allow));
        // Created already with the protected descriptor; if another process creates the folder first, nothing changes and the re-read refuses.
        new DirectoryInfo(dir).Create(acl);
        if (Problem(root, dir) is { } after) throw new InvalidOperationException(after);
    }

    /// <summary>Null if the root and the folder are not links and the folder (when it exists) is owned by SYSTEM, Administrators or TrustedInstaller.</summary>
    public static string? Problem(string root, string dir) =>
        (new[] { root, dir }.FirstOrDefault(IsLink) is { } link ? Txt.FolderIsLink(link) : null)
        ?? (Directory.Exists(dir) ? OwnerProblem(dir) : null);

    /// <summary>True for an existing file or folder that is a reparse point (junction, symbolic link, mount point).</summary>
    public static bool IsLink(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; } // not there: nothing to follow
    }

    /// <summary>
    /// Null if the file or folder is owned by SYSTEM or the Administrators group. TrustedInstaller is accepted too: Windows' own files carry it
    /// and a standard user can't make it the owner of anything. With the toolbox elevated, a program (or a file it reads) not owned by one of
    /// them may have been replaced by a standard user.
    /// </summary>
    public static string? OwnerProblem(string path)
    {
        try
        {
            var owner = (Directory.Exists(path) ? (FileSystemSecurity)new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl())
                .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner is not null && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || owner.Value == TrustedInstallerSid)) return null;
            return Txt.ToolOwnerProblem(path, owner?.Value);
        }
        catch (Exception ex) { return Txt.ToolOwnerUnknown(path, ex.Message); }
    }
}
