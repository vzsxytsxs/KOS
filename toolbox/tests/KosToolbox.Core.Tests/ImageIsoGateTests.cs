using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Defects the first real ISO build and install (Phase 3 item 0, VM kos-test-iso1) found in the image, kept from coming back. Text checks of the image files: nothing is run.
/// </summary>
public class ImageIsoGateTests
{
    static string Src(params string[] parts) => Path.Combine([ImageImportTests.ImageRoot(), "src", .. parts]);
    static string Read(string path) => File.ReadAllText(path);

    /// <summary>The folders under TheKOS that RunOnce.cmd deletes at its end ("bin\1", "bin\2"), as they are written there.</summary>
    static List<string> DeletedByRunOnce() =>
        Regex.Matches(Read(Src("Windows", "RunOnce.cmd")), @"rmdir /s /q ""%programdata%\\TheKOS\\(?<dir>[^""]+?)""", RegexOptions.IgnoreCase)
            .Select(m => m.Groups["dir"].Value.TrimEnd('\\')).ToList();

    [Fact]
    public void TheRunOnceCleanupStillDeletesBin1AndBin2()
    {
        // the premise of the next test: if this list changes, the premise has to be looked at again
        var deleted = DeletedByRunOnce();
        Assert.Contains(@"bin\1", deleted, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(@"bin\2", deleted, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoRegistryValueOfTheImageNamesAFileInAFolderThatRunOnceDeletes_ExceptTheRegFilesOwnImport()
    {
        // The Take Ownership verbs ran bin\2\TakeOwnership.ps1 and RunOnce deleted bin\2 at its end: on an installed image the context-menu command pointed at nothing.
        // TheKOS_reg.reg lives in bin\2 and is imported before that; the commands it writes are for the finished system, so they must not name a deleted folder.
        var reg = Read(Src("ProgramData", "TheKOS", "bin", "2", "TheKOS_reg.reg"));
        foreach (var dir in DeletedByRunOnce())
        {
            var escaped = @"ProgramData\\TheKOS\\" + dir.Replace(@"\", @"\\") + @"\\";
            var hits = reg.Split('\n').Where(l => !l.TrimStart().StartsWith(';') && l.Contains(escaped, StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.True(hits.Count == 0, $"TheKOS_reg.reg writes a command that names {dir}, which RunOnce.cmd deletes: {hits.FirstOrDefault()?.Trim()}");
        }
    }

    [Fact]
    public void TheTakeOwnershipHelperLivesInAFolderThatStays()
    {
        Assert.True(File.Exists(Src("ProgramData", "TheKOS", "bin", "3", "TakeOwnership.ps1")));
        Assert.False(File.Exists(Src("ProgramData", "TheKOS", "bin", "2", "TakeOwnership.ps1")));
    }

    [Fact]
    public void TheBuildRemovesTheSameLegacyFilesThatVerifyIsoChecksAreGone()
    {
        // A base that already went through an older build still holds the files the repository stopped shipping, and robocopy /E does not delete them:
        // step 10 removes them and tests\verify-iso.ps1 ("Legacy updater") fails if one is left. The two lists are the same.
        var step = Read(Path.Combine(ImageImportTests.ImageRoot(), "building", "steps", "install", "10-copy-src.ps1"));
        Assert.Contains(@"tests\legacy-files.txt", step); // the step reads the shared list
        var listed = File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), "tests", "legacy-files.txt"))
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#')).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var verify = Read(Path.Combine(ImageImportTests.ImageRoot(), "tests", "verify-iso.ps1"));
        var inVerify = Regex.Match(verify, @"foreach \(\$rel in (?<list>'[^\r\n]*?)\) \{").Groups["list"].Value;
        var verified = Regex.Matches(inVerify, "'([^']+)'").Select(m => m.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.NotEmpty(verified);
        Assert.Equal(verified, listed);
    }
}
