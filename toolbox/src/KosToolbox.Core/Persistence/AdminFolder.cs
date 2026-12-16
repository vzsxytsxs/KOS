using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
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
    /// Creates <paramref name="dir"/> protected if it doesn't exist; an existing one is only checked, never changed. Throws with the reason when
    /// <paramref name="root"/> or the folder is a link, when the folder has a foreign owner, or when the ROOT isn't owned by SYSTEM, Administrators or TrustedInstaller
    /// (whoever owns the root can rename or replace what is in it, so a user-owned TheKOS folder makes every elevated writer refuse). A root that doesn't exist is
    /// made protected too, like the folders in it. The root's owner is checked here and not in <see cref="Problem"/> because other callers pass a drive root.
    /// </summary>
    public static void Prepare(string root, string dir)
    {
        if (!Directory.Exists(root)) Create(root);
        if (Problem(root, dir) is { } problem) throw new InvalidOperationException(problem);
        if (OwnerProblem(root) is { } rootProblem) throw new InvalidOperationException(rootProblem);
        if (Directory.Exists(dir)) return;
        Create(dir);
        if (Problem(root, dir) is { } after) throw new InvalidOperationException(after);
        if (OwnerProblem(root) is { } rootAfter) throw new InvalidOperationException(rootAfter);
    }

    static void Create(string dir)
    {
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
    }

    /// <summary>
    /// Makes the Administrators group the default owner of every file and folder this process creates, as it is in a token UAC elevated. With UAC
    /// off there is no elevation to reset it, so a KOS program keeps the default owner of whatever started it (Git Bash's runtime sets it to the user,
    /// and its children inherit it): the files it then writes in the admin folders are owned by the user, and every reader here refuses them.
    /// First thing in every KOS executable. False, changing nothing, when the token can't make the group an owner (a standard user's).
    /// </summary>
    public static bool UseAdministratorsAsDefaultOwner()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustDefault, out var token)) return false;
        try { return SetDefaultOwner(token, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)); }
        finally { CloseHandle(token); }
    }

    /// <summary>TokenOwner: a TOKEN_OWNER (one pointer to the SID), here one block with the pointer first and the SID after it.</summary>
    internal static bool SetDefaultOwner(IntPtr token, SecurityIdentifier owner)
    {
        var block = Marshal.AllocHGlobal(IntPtr.Size + owner.BinaryLength);
        try
        {
            var sid = new byte[owner.BinaryLength];
            owner.GetBinaryForm(sid, 0);
            Marshal.WriteIntPtr(block, block + IntPtr.Size);
            Marshal.Copy(sid, 0, block + IntPtr.Size, sid.Length);
            return SetTokenInformation(token, TokenOwnerClass, block, IntPtr.Size);
        }
        finally { Marshal.FreeHGlobal(block); }
    }

    const uint TokenAdjustDefault = 0x80;
    const int TokenOwnerClass = 4;
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    /// <summary>
    /// Writes <paramref name="text"/> to a new .tmp beside <paramref name="path"/> and moves it over the file: the file that results is the one this
    /// process created, with its owner, so a rewrite also replaces a file an earlier process left owned by the user (an in-place write keeps the old owner).
    /// </summary>
    public static void ReplaceFile(string path, string text, Encoding? encoding = null)
    {
        var tmp = path + ".tmp";
        File.Delete(tmp); // an old .tmp could be a hard link to another file
        File.WriteAllText(tmp, text, encoding ?? new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Null if the root and the folder are not links and the folder (when it exists) is owned by SYSTEM, Administrators or TrustedInstaller. Never throws.</summary>
    public static string? Problem(string root, string dir) =>
        LinkProblem(root) ?? LinkProblem(dir) ?? (Directory.Exists(dir) ? OwnerProblem(dir) : null);

    /// <summary>True for an existing file or folder that is a reparse point (junction, symbolic link, mount point), and for one whose attributes can't be read (can't tell: not trusted). Never throws.</summary>
    public static bool IsLink(string path) => LinkProblem(path) is not null;

    /// <summary>Null if the path isn't there or is not a reparse point; otherwise why it is refused. An error other than "not there" counts as refused (fail closed) and is reported, not thrown.</summary>
    static string? LinkProblem(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ? Txt.FolderIsLink(path) : null; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; } // not there: nothing to follow
        catch (Exception ex) { return Txt.LinkUnknown(path, ex.Message); } // unreadable or an invalid path: can't tell, so not used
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

    // GENERIC_ALL and GENERIC_WRITE too: an ACE can hold them unmapped (an inheritable one written by hand).
    static readonly FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete
        | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | (FileSystemRights)0x50000000;

    /// <summary>Null when only SYSTEM, Administrators, TrustedInstaller and the creator owner can write (in) the file or folder; else who can.</summary>
    public static string? WritableByOthers(FileSystemSecurity acl)
    {
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow || (rule.FileSystemRights & WriteRights) == 0) continue;
            var sid = (SecurityIdentifier)rule.IdentityReference;
            if (sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || sid.IsWellKnown(WellKnownSidType.CreatorOwnerSid) || sid.Value == TrustedInstallerSid) continue;
            return Txt.WritableByOthers(sid.Value);
        }
        return null;
    }

    /// <summary>
    /// Null when the file or folder is not a link, SYSTEM/Administrators/TrustedInstaller own it and nobody else can write (in) it: what an
    /// elevated process needs before it runs or reads it, now and later (no standard user can change such a file afterwards). Never throws.
    /// </summary>
    public static string? TrustProblem(string path)
    {
        if (LinkProblem(path) is { } link) return link;
        if (OwnerProblem(path) is { } owner) return owner;
        try { return WritableByOthers(Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl()) is { } w ? $"{path}: {w}" : null; }
        catch (Exception ex) { return Txt.ToolOwnerUnknown(path, ex.Message); }
    }
}
