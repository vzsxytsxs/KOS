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
    /// <param name="usersRead">False: a new folder isn't even readable by standard users (what is in it can tell them about the kernel).</param>
    public static void Prepare(string root, string dir, bool usersRead = true)
    {
        if (!Directory.Exists(root)) Create(root);
        if (Problem(root, dir) is { } problem) throw new InvalidOperationException(problem);
        if (OwnerProblem(root) is { } rootProblem) throw new InvalidOperationException(rootProblem);
        if (Directory.Exists(dir)) return;
        Create(dir, usersRead);
        if (Problem(root, dir) is { } after) throw new InvalidOperationException(after);
        if (OwnerProblem(root) is { } rootAfter) throw new InvalidOperationException(rootAfter);
    }

    static void Create(string dir, bool usersRead = true)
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
        if (usersRead) acl.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, inherit, PropagationFlags.None, AccessControlType.Allow));
        // Created already with the protected descriptor; if another process creates the folder first, nothing changes and the re-read refuses.
        new DirectoryInfo(dir).Create(acl);
    }

    /// <summary>
    /// Makes the Administrators group the default owner of every file and folder this process creates, as it is in a token UAC elevated. With UAC
    /// off there is no elevation to reset it, so a KOS program keeps the default owner of whatever started it (Git Bash's runtime sets it to the user,
    /// and its children inherit it): the files it then writes in the admin folders are owned by the user, and every reader here refuses them.
    /// The default DACL goes back too (kernel objects and pipes made without a descriptor): Git Bash's gives the user full access; this one is what
    /// Explorer's and the sign-in task's tokens have (Administrators and SYSTEM full, the logon session read and run).
    /// First thing in every KOS executable. False, changing nothing, when the token can't make the group an owner (a standard user's).
    /// </summary>
    public static bool UseAdministratorsAsDefaultOwner() => WithProcessToken(token =>
        SetDefaultOwner(token, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)) && SetDefaultDacl(token, ElevatedDefaultDacl(LogonSid(token))));

    /// <summary>Runs <paramref name="use"/> with this process's token open to query and change its defaults; false when it can't be opened.</summary>
    internal static bool WithProcessToken(Func<IntPtr, bool> use)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustDefault | TokenQuery, out var token)) return false;
        try { return use(token); }
        finally { CloseHandle(token); }
    }

    /// <summary>TokenOwner: a TOKEN_OWNER (one pointer to the SID).</summary>
    internal static bool SetDefaultOwner(IntPtr token, SecurityIdentifier owner)
    {
        var sid = new byte[owner.BinaryLength];
        owner.GetBinaryForm(sid, 0);
        return SetPointed(token, TokenOwnerClass, sid);
    }

    /// <summary>TokenDefaultDacl: a TOKEN_DEFAULT_DACL (one pointer to the ACL).</summary>
    internal static bool SetDefaultDacl(IntPtr token, RawAcl acl)
    {
        var bytes = new byte[acl.BinaryLength];
        acl.GetBinaryForm(bytes, 0);
        return SetPointed(token, TokenDefaultDaclClass, bytes);
    }

    internal static RawAcl ElevatedDefaultDacl(SecurityIdentifier? logon)
    {
        var acl = new RawAcl(GenericAcl.AclRevision, 3);
        acl.InsertAce(0, Allow(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), GenericAll));
        acl.InsertAce(1, Allow(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), GenericAll));
        if (logon is not null) acl.InsertAce(2, Allow(logon, GenericReadExecute));
        return acl;
    }

    static CommonAce Allow(SecurityIdentifier sid, int mask) => new(AceFlags.None, AceQualifier.AccessAllowed, mask, sid, false, null);

    /// <summary>The token's default DACL; null when it has none or can't be read.</summary>
    internal static RawAcl? DefaultDacl(IntPtr token) => Query(token, TokenDefaultDaclClass, buffer =>
    {
        var acl = Marshal.ReadIntPtr(buffer);
        if (acl == IntPtr.Zero) return null;
        var bytes = new byte[(ushort)Marshal.ReadInt16(acl, 2)]; // ACL.AclSize
        Marshal.Copy(acl, bytes, 0, bytes.Length);
        return new RawAcl(bytes, 0);
    });

    /// <summary>The logon session's SID (TokenLogonSid: a TOKEN_GROUPS, its first group); null when the token has none.</summary>
    static SecurityIdentifier? LogonSid(IntPtr token) => Query(token, TokenLogonSidClass, buffer =>
        Marshal.ReadInt32(buffer) > 0 ? new SecurityIdentifier(Marshal.ReadIntPtr(buffer, IntPtr.Size)) : null);

    static T? Query<T>(IntPtr token, int infoClass, Func<IntPtr, T?> read) where T : class
    {
        GetTokenInformation(token, infoClass, IntPtr.Zero, 0, out var size); // the size first
        if (size <= 0) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try { return GetTokenInformation(token, infoClass, buffer, size, out _) ? read(buffer) : null; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>A structure holding one pointer to <paramref name="data"/>: one block, the pointer first and the data after it.</summary>
    static bool SetPointed(IntPtr token, int infoClass, byte[] data)
    {
        var block = Marshal.AllocHGlobal(IntPtr.Size + data.Length);
        try
        {
            Marshal.WriteIntPtr(block, block + IntPtr.Size);
            Marshal.Copy(data, 0, block + IntPtr.Size, data.Length);
            return SetTokenInformation(token, infoClass, block, IntPtr.Size);
        }
        finally { Marshal.FreeHGlobal(block); }
    }

    const uint TokenAdjustDefault = 0x80, TokenQuery = 0x8;
    const int TokenOwnerClass = 4, TokenDefaultDaclClass = 6, TokenLogonSidClass = 28;
    const int GenericAll = 0x10000000, GenericReadExecute = unchecked((int)0xA0000000);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returned);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    /// <summary>
    /// Writes <paramref name="text"/> to a new .tmp beside <paramref name="path"/> and moves it over the file: the file that results is the one this
    /// process created, with its owner, so a rewrite also replaces a file an earlier process left owned by the user (an in-place write keeps the old owner).
    /// Only into a folder <see cref="Prepare"/> accepted first: in one a standard user can write, the .tmp or the target could be planted.
    /// </summary>
    public static void ReplaceFile(string path, string text, Encoding? encoding = null)
    {
        // The one trace of an earlier wrong-owner run, or of tampering, before it is replaced (a link is reported as such: its owner is the target's).
        if (File.Exists(path) && (LinkProblem(path) ?? OwnerProblem(path)) is { } foreign) Log.Warn($"Replacing {path}: {foreign}");
        var tmp = path + ".tmp";
        File.Delete(tmp); // an old .tmp could be a hard link to another file
        // CreateNew: a .tmp someone made between the delete and here fails the write instead of being moved over the file.
        using (var w = new StreamWriter(new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None), encoding ?? new UTF8Encoding(false))) w.Write(text);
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
