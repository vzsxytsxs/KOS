using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KosToolbox.Core.Tests;

/// <summary>Helpers for the link and owner tests: everything happens inside a temp folder the test owns (a junction needs neither administrator nor developer mode).</summary>
internal static class TestLinks
{
    public static string NewTemp(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Makes <paramref name="link"/> a junction to <paramref name="target"/> (the link path must not exist).</summary>
    public static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        if (!new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("mklink /J failed");
    }

    /// <summary>Makes the current user the owner of the folder: what a folder a standard user created beforehand looks like.</summary>
    public static void OwnByCurrentUser(string path)
    {
        var info = new DirectoryInfo(path);
        var acl = info.GetAccessControl();
        acl.SetOwner(WindowsIdentity.GetCurrent().User!);
        info.SetAccessControl(acl);
    }

    public static string Sddl(string path) => new DirectoryInfo(path).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);

    /// <summary>Unlinks every junction without touching its target, then deletes the folder tree.</summary>
    public static void Delete(string dir)
    {
        try { foreach (var d in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories).Where(d => new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList()) Directory.Delete(d); }
        catch (IOException) { /* temp cleanup: left to the OS */ }
        try { Directory.Delete(dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }
}
