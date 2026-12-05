using System.Diagnostics;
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
    public void Dispose() => TestLinks.Delete(_root);

    public static TheoryData<string> Walks => new() { "CheckTree", "FolderTreeProblem" };

    (int Exit, string Offender) Walk(string procedure, string dir, Func<string, string>? edit = null)
    {
        var found = Path.Combine(_root, "offender-" + Guid.NewGuid().ToString("N") + ".txt");
        var script = IssPowershell.Script(procedure, null, new Dictionary<string, string> { ["Dir"] = dir, ["Found"] = found, ["Own"] = "$false" });
        if (edit is not null) script = edit(script);
        var (exit, stdout, stderr) = IssPowershell.Run(script, _root);
        var offender = File.Exists(found) ? File.ReadAllText(found).Trim() : "";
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
        // The counter's failure (the open or the read refused) stands in for the call: making Windows refuse an open for attributes to an elevated administrator
        // takes more than an ACL (the folder's list right grants it).
        var (exit, offender) = Walk(procedure, tree, s =>
        {
            Assert.Contains("[KosLinks]::Count($e.FullName)", s);
            return s.Replace("[KosLinks]::Count($e.FullName)", "-1");
        });
        Assert.True(exit == 2, $"exit {exit}: {offender}");
        Assert.Contains("could not be counted", offender);
        Assert.Contains(file, offender);
    }

    [Fact]
    public void NeitherWalkStillTrustsLinkType_AndTheCounterHasNoDoubleQuote()
    {
        foreach (var walk in new[] { "CheckTree", "FolderTreeProblem" })
        {
            var body = IssPowershell.Procedure(walk);
            Assert.DoesNotContain("LinkType", body);
            Assert.Contains("Powershell(LinkCounter + ", body);
        }
        Assert.DoesNotContain("\"", IssPowershell.StringFunction("LinkCounter")!); // Powershell(...) passes the command inside -Command "..."
        Assert.Contains("CreateFileW(path, 0x80, 7,", IssPowershell.StringFunction("LinkCounter")!); // FILE_READ_ATTRIBUTES, share read|write|delete
    }
}
