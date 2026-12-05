using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using KosToolbox.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// L2 test of how KOS Setup's two tree walks (CheckTree before it locks and extracts, FolderTreeProblem before the uninstaller deletes by path) find hard links: every file's
/// names are counted through a handle opened for attributes only (LinkCounter in installer\KOS-Setup.iss), so a user holding the file open with no sharing can't hide a hard link
/// any more, and a count that can't be read refuses (fail closed). The PowerShell is the .iss's own (IssPowershell), run on temp trees made here; Inno itself is not run.
/// </summary>
public sealed class InstallerLinkCountTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-linkcount-");
    readonly ITestOutputHelper _out;
    public InstallerLinkCountTests(ITestOutputHelper output) => _out = output;
    public void Dispose()
    {
        // Through \\?\ so the names ending in a dot or a space are deleted as they are (not rewritten to their neighbours).
        try { Directory.Delete(@"\\?\" + _root, true); } catch (IOException) { /* temp cleanup: left to the OS */ } catch (UnauthorizedAccessException) { /* idem */ }
        TestLinks.Delete(_root);
    }

    public static TheoryData<string> Walks => new() { "CheckTree", "FolderTreeProblem" };

    (int Exit, string Offender) Walk(string procedure, string dir, Func<string, string>? edit = null)
    {
        var found = Path.Combine(_root, "offender-" + Guid.NewGuid().ToString("N") + ".txt");
        var script = IssPowershell.Script(procedure, null, new Dictionary<string, string> { ["Dir"] = dir, ["Found"] = found, ["Own"] = "$false" });
        if (edit is not null) script = edit(script);
        var (exit, stdout, stderr) = IssPowershell.Run(script, _root);
        var offender = File.Exists(found) ? File.ReadAllText(found).TrimEnd('\r', '\n') : ""; // a trailing space can be part of the name
        if (exit is not (0 or 2)) offender += $" [stdout: {stdout.Trim()}] [stderr: {stderr.Trim()}]";
        return (exit, offender);
    }

    string Tree(string name)
    {
        var dir = Path.Combine(_root, name);
        AdminFolder.Prepare(_root, dir);
        return dir;
    }

    static void HardLink(string link, string target)
    {
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();
        Assert.True(File.Exists(link), "mklink /H failed");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLinkW(string link, string target, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte deleteFile, uint size);

    /// <summary>A hard link whose name Win32 would rewrite (a trailing dot or space): made through \\?\, as a user can.</summary>
    static void RawHardLink(string link, string target) =>
        Assert.True(CreateHardLinkW(@"\\?\" + link, @"\\?\" + target, IntPtr.Zero), "CreateHardLinkW failed: " + Marshal.GetLastWin32Error());

    /// <summary>Marks the file for deletion and keeps it open: it stays listed in its folder, but every new open of it fails until the handle closes.</summary>
    static SafeFileHandle DeletePending(string path)
    {
        var h = CreateFileW(path, 0x00010000 | 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero); // DELETE | GENERIC_READ, share read|write|delete, OPEN_EXISTING
        Assert.False(h.IsInvalid, "open failed: " + Marshal.GetLastWin32Error());
        byte delete = 1;
        Assert.True(SetFileInformationByHandle(h, 4, ref delete, 1), "FileDispositionInfo failed: " + Marshal.GetLastWin32Error());
        return h;
    }

    long Count(string path)
    {
        var script = IssPowershell.StringFunction("LinkCounter") + "[KosLinks]::Count('" + IssPowershell.PsQuote(path) + "')";
        var (exit, stdout, stderr) = IssPowershell.Run(script, _root);
        Assert.True(exit == 0, $"exit {exit} [stderr: {stderr.Trim()}]");
        return long.Parse(stdout.Trim());
    }

    [Fact]
    public void TheCounterReadsOneNameForAFile_TwoForAHardLink_AndMinusOneWhenTheFileCantBeOpened()
    {
        var file = Path.Combine(_root, "plain.txt");
        File.WriteAllText(file, "x");
        Assert.Equal(1, Count(file));
        HardLink(Path.Combine(_root, "second.txt"), file);
        Assert.Equal(2, Count(file));
        Assert.Equal(-1, Count(Path.Combine(_root, "not-there.txt")));
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(2, Count(file)); // held open with no sharing: an open for attributes only still reads it
        // A name with a trailing dot: without \\?\ Windows drops the dot and counts plain.txt's twin instead.
        var other = Path.Combine(_root, "other.txt");
        File.WriteAllText(other, "y");
        RawHardLink(file + ".", other);
        Assert.Equal(2, Count(@"\\?\" + file + "."));
        var pending = Path.Combine(_root, "pending.txt");
        File.WriteAllText(pending, "z");
        using (DeletePending(pending))
            Assert.Equal(-1, Count(pending)); // a real open that fails
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void AFileWithOneNamePasses(string procedure)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("Plain");
        File.WriteAllText(Path.Combine(tree, "a.txt"), "x");
        var (exit, offender) = Walk(procedure, tree);
        Assert.True(exit == 0, $"exit {exit}: {offender}");
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void AHardLinkIsRefused_EvenWhileSomeoneHoldsItsTargetOpenWithNoSharing(string procedure)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("Linked");
        var target = Path.Combine(_root, "admin-file.txt");
        File.WriteAllText(target, "x");
        var link = Path.Combine(tree, "hard.log");
        HardLink(link, target);
        using var hold = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None); // what hid the link from PowerShell's LinkType
        var (exit, offender) = Walk(procedure, tree);
        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("a hard link (2 names)", offender);
        Assert.Contains(link, offender);
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void AFileWhoseNamesCantBeCountedIsRefused(string procedure)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("Unreadable");
        var file = Path.Combine(tree, "a.txt");
        File.WriteAllText(file, "x");
        // Delete-pending: still listed, but no open succeeds (an ACL can't refuse an elevated administrator's open for attributes).
        using (DeletePending(file))
        {
            var (exit, offender) = Walk(procedure, tree);
            Assert.True(exit == 2, $"exit {exit}: {offender}");
            Assert.Contains("a file whose names could not be counted: " + file, offender);
        }
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void ACountOfZero_IsRefusedAsNotCounted(string procedure)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("Zero");
        var file = Path.Combine(tree, "a.txt");
        File.WriteAllText(file, "x");
        var (exit, offender) = Walk(procedure, tree, s =>
        {
            Assert.Contains(@"[KosLinks]::Count('\\?\' + $e.FullName)", s);
            return s.Replace(@"[KosLinks]::Count('\\?\' + $e.FullName)", "0"); // what a file pending delete can report
        });
        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("a file whose names could not be counted: " + file, offender);
    }

    [Theory]
    [InlineData("CheckTree", ".")]
    [InlineData("CheckTree", " ")]
    [InlineData("FolderTreeProblem", ".")]
    [InlineData("FolderTreeProblem", " ")]
    public void AFolderWhoseNameEndsInADotOrASpace_BesideOneWithoutIt_IsRefused(string procedure, string end)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("TrailingFolder");
        Directory.CreateDirectory(Path.Combine(tree, "sub")); // what Win32 would list instead
        var hidden = Path.Combine(tree, "sub" + end);
        Directory.CreateDirectory(@"\\?\" + hidden);
        var target = Path.Combine(_root, "users-file.txt");
        File.WriteAllText(target, "y");
        RawHardLink(Path.Combine(hidden, "x.txt"), target); // never seen if the walk went into "sub" instead
        var (exit, offender) = Walk(procedure, tree);
        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("a name that ends in a dot or a space: " + hidden, offender);
    }

    [Theory]
    [InlineData("CheckTree", ".")]
    [InlineData("CheckTree", " ")]
    [InlineData("FolderTreeProblem", ".")]
    [InlineData("FolderTreeProblem", " ")]
    public void AHardLinkWhoseNameEndsInADotOrASpace_BesideAFileWithoutIt_IsRefused(string procedure, string end)
    {
        if (TestLinks.NotElevated(_out)) return;
        var tree = Tree("Trailing");
        var decoy = Path.Combine(tree, "foo.cmd");
        File.WriteAllText(decoy, "x"); // what Win32 would open instead of the link
        var target = Path.Combine(_root, "users-file.txt");
        File.WriteAllText(target, "y");
        RawHardLink(decoy + end, target);
        var (exit, offender) = Walk(procedure, tree);
        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("a name that ends in a dot or a space: " + decoy + end, offender);
    }

    [Fact]
    public void NeitherWalkStillTrustsLinkType_AndTheCounterHasNoDoubleQuote()
    {
        foreach (var walk in new[] { "CheckTree", "FolderTreeProblem" })
        {
            var body = IssPowershell.Procedure(walk);
            Assert.DoesNotContain("LinkType", body);
            Assert.Contains("Powershell(LinkCounter + ", body);
            Assert.Contains(@"[KosLinks]::Count(''\\?\'' + $e.FullName)", body); // the entry itself, never a name Win32 rewrote
        }
        Assert.DoesNotContain("\"", IssPowershell.StringFunction("LinkCounter")!); // Powershell(...) passes the command inside -Command "..."
        Assert.Contains("CreateFileW(path, 0x80, 7,", IssPowershell.StringFunction("LinkCounter")!); // FILE_READ_ATTRIBUTES, share read|write|delete
    }
}
