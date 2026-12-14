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
    public void TheRegFileWritesNoCommandThatNamesAFolderRunOnceDeletes()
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
    public void BasicAndAdvancedWriteTheSameUacOffValues()
    {
        // User decision 2026-12-13: Basic leaves UAC off exactly as Advanced does. Only the ISO runs the script, so the two branches are compared as text here.
        var lines = Read(Src("ProgramData", "TheKOS", "Setup", "3-Support", "Windows Features", "Security Profile Basic-Advanced.cmd")).Split('\n').Select(l => l.Trim()).ToList();
        List<string> Uac(string label)
        {
            var start = lines.IndexOf(label);
            Assert.True(start >= 0, $"{label} was not found");
            var body = lines.Skip(start + 1).TakeWhile(l => l != "goto done").ToList();
            return body.Where(l => l.Contains("\"EnableLUA ", StringComparison.Ordinal) || l.Contains(@"Services\luafv"" /v Start", StringComparison.Ordinal)).ToList();
        }
        var basic = Uac(":basic");
        Assert.Equal(2, basic.Count);
        Assert.Equal(Uac(":advanced"), basic);
        Assert.Contains("\"EnableLUA 0\" \"ConsentPromptBehaviorAdmin 0\" \"ConsentPromptBehaviorUser 0\" \"PromptOnSecureDesktop 0\"", basic[0]);
        Assert.Contains("/v Start /t REG_DWORD /d 4 ", basic[1]);
    }

    [Fact]
    public void ACutOffSecurityProfilePromptNeverSelectsAdvanced()
    {
        // `if errorlevel 2` is true for every code from 2 up, and `choice` returns 255 when it fails or is cut off (the second ISO gate run saw RunOnce killed in this prompt by a
        // restart): only the exact answer A (code 2) may pick the profile that turns DEP, the mitigations and the firewall rules off.
        var lines = Read(Src("Windows", "RunOnce.cmd")).Split('\n').Select(l => l.Trim()).ToList();
        var choose = lines.FindIndex(l => l.StartsWith("choice /c BA", StringComparison.Ordinal));
        Assert.True(choose >= 0, "the profile prompt was not found");
        // Basic is set BEFORE the prompt (a set after choice would reset the errorlevel and Advanced could never be selected: the behaviour test below proves the order works)
        Assert.Equal(@"set ""KOS_PROFILE=basic""", lines[choose - 1]);
        var after = lines.Skip(choose + 1).Take(8).Where(l => l.Contains("KOS_PROFILE=") && !l.StartsWith("::")).ToList();
        // exactly 2, and no %errorlevel% (a variable of that name would win over the real code)
        Assert.Equal(@"if errorlevel 2 if not errorlevel 3 set ""KOS_PROFILE=advanced""", Assert.Single(after));
    }

    [Theory]
    [InlineData(0, "basic")]     // Ctrl+C / Ctrl+Break
    [InlineData(1, "basic")]     // B
    [InlineData(2, "advanced")]  // A
    [InlineData(3, "basic")]
    [InlineData(255, "basic")]   // the prompt failed or was cut off
    public void TheRealProfileLineOfRunOnceAnswersTheWayChoiceCodesRequire(int code, string expected)
    {
        // L2: the two real lines of RunOnce.cmd that turn choice's errorlevel into the profile, run by cmd.exe after a child that exits with the code
        var lines = Read(Src("Windows", "RunOnce.cmd")).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var choose = lines.FindIndex(l => l.StartsWith("choice /c BA", StringComparison.Ordinal));
        var before = lines[choose - 1];
        var decide = lines.Skip(choose + 1).Take(8).Single(l => l.Contains("KOS_PROFILE=") && !l.StartsWith("::"));
        var dir = Directory.CreateTempSubdirectory("kos-profile-").FullName;
        try
        {
            var bat = Path.Combine(dir, "t.cmd");
            File.WriteAllText(bat, $"@echo off\r\n{before}\r\ncmd /c exit {code}\r\n{decide}\r\necho PROFILE=%KOS_PROFILE%\r\n");
            var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"{bat}\"") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            Assert.True(p.WaitForExit(30_000));
            Assert.Contains("PROFILE=" + expected, output);
        }
        finally { Directory.Delete(dir, true); }
    }

    static string Step12() => Path.Combine(ImageImportTests.ImageRoot(), "building", "steps", "install", "12-legacy-files.ps1");

    [Theory]
    [InlineData(@"..\..\..\outside.txt")]
    [InlineData(@"..\..\ProgramData\TheKOS2\x.txt")] // a sibling whose name starts like the root
    [InlineData(@"C:\Windows\x.txt")]
    public void Step12RefusesAnEntryThatLeavesProgramDataTheKos(string entry)
    {
        // The list is in the repository, but the delete runs in backup mode on the build PC: an entry must stay inside ProgramData\TheKOS of the mounted image.
        var dir = Directory.CreateTempSubdirectory("kos-step12b-").FullName;
        try
        {
            var stepDir = Path.Combine(dir, "building", "steps", "install"); Directory.CreateDirectory(stepDir);
            Directory.CreateDirectory(Path.Combine(dir, "tests"));
            File.Copy(Step12(), Path.Combine(stepDir, "12-legacy-files.ps1"));
            File.WriteAllText(Path.Combine(dir, "tests", "legacy-files.txt"), entry + "\r\n");
            var mount = Path.Combine(dir, "mount"); Directory.CreateDirectory(Path.Combine(mount, "ProgramData", "TheKOS2"));
            var outside = Path.Combine(dir, "outside.txt"); File.WriteAllText(outside, "x");
            var sibling = Path.Combine(mount, "ProgramData", "TheKOS2", "x.txt"); File.WriteAllText(sibling, "x");
            var (code, output) = RunStep12(mount, stepDir: stepDir);
            Assert.NotEqual(0, code);
            Assert.Contains("outside ProgramData", output);
            Assert.True(File.Exists(outside) && File.Exists(sibling), "nothing outside the root may be deleted");
        }
        finally { Directory.Delete(dir, true); }
    }

    static List<string> ListedLegacyFiles() => File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), "tests", "legacy-files.txt"))
        .Where(l => l.Trim().Length > 0 && !l.StartsWith('#')).ToList();

    [Fact]
    public void TheLegacyListOfTheBuildIsTheOneVerifyIsoChecks()
    {
        // build step 12 removes what tests\legacy-files.txt names; verify-iso.ps1 (it runs inside a VM, alone) carries its own copy of the same list
        var verify = Read(Path.Combine(ImageImportTests.ImageRoot(), "tests", "verify-iso.ps1"));
        var inVerify = Regex.Match(verify, @"foreach \(\$rel in (?<list>'[^\r\n]*?)\) \{").Groups["list"].Value;
        var verified = Regex.Matches(inVerify, "'([^']+)'").Select(m => m.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.NotEmpty(verified);
        Assert.Equal(verified, ListedLegacyFiles().OrderBy(x => x, StringComparer.Ordinal).ToList());
    }

    /// <summary>Runs build step 12 in Windows PowerShell against a folder laid out like a mounted image. Remove-ImageFiles is a plain delete unless <paramref name="realPurge"/>: then it is build.ps1's own
    /// Invoke-Purge / Remove-ImageFiles (robocopy in backup mode), taken from the script by its syntax tree. Whatever the step writes (errors included) comes back in the text.</summary>
    static (int Code, string Output) RunStep12(string mount, string? stepDir = null, bool realPurge = false)
    {
        var step = stepDir is null ? Step12() : Path.Combine(stepDir, "12-legacy-files.ps1");
        var functions = realPurge
            ? "$ast = [Management.Automation.Language.Parser]::ParseFile('" + Path.Combine(ImageImportTests.ImageRoot(), "building", "build.ps1") + "', [ref]$null, [ref]$null); " +
              "foreach ($n in 'Invoke-Purge', 'Remove-ImageFiles') { $f = $ast.Find({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq $n }, $true); . ([scriptblock]::Create($f.Extent.Text)) }; "
            : "function Remove-ImageFiles([string]$Dir, [string[]]$Names) { foreach ($n in $Names) { Remove-Item -LiteralPath (Join-Path $Dir $n) -Force } }; ";
        var script = functions + $"try {{ & '{step}' '{mount}' 'C:/unused'; exit 0 }} catch {{ Write-Output $_.Exception.Message; exit 1 }}";
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)))
        { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        psi.Environment.Remove("PSModulePath");
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000));
        return (p.ExitCode, output);
    }

    static void Junction(string link, string target)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd(); Assert.True(p.WaitForExit(30_000)); Assert.Equal(0, p.ExitCode);
    }

    [Fact]
    public void Step12DeletesWithTheRealBackupModePurgeAndLeavesTheNeighboursAlone()
    {
        // L2: the same layout as the test above, but the delete is build.ps1's own robocopy call (Invoke-Purge), not a stand-in
        var mount = Directory.CreateTempSubdirectory("kos-step12r-").FullName;
        try
        {
            var kos = Path.Combine(mount, "ProgramData", "TheKOS");
            var present = ListedLegacyFiles().Select(r => Path.Combine(kos, r)).ToList();
            var neighbours = present.Select(f => Path.Combine(Path.GetDirectoryName(f)!, "stays.cmd")).ToList();
            foreach (var f in present.Concat(neighbours)) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
            var sameNameDeeper = Path.Combine(Path.GetDirectoryName(present[0])!, "sub", Path.GetFileName(present[0]));
            Directory.CreateDirectory(Path.GetDirectoryName(sameNameDeeper)!); File.WriteAllText(sameNameDeeper, "x"); // only the file at its own level goes

            var (code, output) = RunStep12(mount, realPurge: true);
            Assert.True(code == 0, output);
            Assert.All(present, f => Assert.False(File.Exists(f), $"{f} should be gone"));
            Assert.All(neighbours.Append(sameNameDeeper), f => Assert.True(File.Exists(f), $"{f} should stay"));
        }
        finally { Directory.Delete(mount, true); }
    }

    [Fact]
    public void Step12NeverDeletesThroughAJunctionInTheFoldersAboveTheFile()
    {
        // A junction at ProgramData\TheKOSin pointing at a folder of the build PC: robocopy would follow it in backup mode and delete there. The step must refuse and delete nothing.
        var dir = Directory.CreateTempSubdirectory("kos-step12j-").FullName;
        try
        {
            var mount = Path.Combine(dir, "mount"); var kos = Path.Combine(mount, "ProgramData", "TheKOS"); Directory.CreateDirectory(kos);
            var buildPc = Path.Combine(dir, "buildpc"); Directory.CreateDirectory(buildPc);
            // a listed file directly in bin\ (the junction replaces bin\ itself)
            var victim = Path.Combine(buildPc, Path.GetFileName(ListedLegacyFiles().First(l => l.StartsWith(@"bin\", StringComparison.OrdinalIgnoreCase) && l.Count(c => c == '\\') == 1)));
            File.WriteAllText(victim, "x");
            Junction(Path.Combine(kos, "bin"), buildPc);

            var (code, output) = RunStep12(mount, realPurge: true);
            Assert.NotEqual(0, code);
            Assert.Contains("behind a link", output);
            Assert.True(File.Exists(victim), "the file on the build PC must not be deleted");
        }
        finally
        {
            var link = Path.Combine(dir, "mount", "ProgramData", "TheKOS", "bin");
            if (Directory.Exists(link)) Directory.Delete(link); // the junction itself, not what it points at
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Step12RemovesExactlyTheListedFilesFromAMountedImageAndNothingElse()
    {
        // L2: the real step runs in Windows PowerShell on a folder laid out like a mounted image. Remove-ImageFiles (build.ps1's robocopy purge) is replaced by a plain delete of the
        // named files in the named folder, which is what it does.
        var mount = Directory.CreateTempSubdirectory("kos-step12-").FullName;
        try
        {
            var kos = Path.Combine(mount, "ProgramData", "TheKOS");
            var present = ListedLegacyFiles().Select(r => Path.Combine(kos, r)).ToList();
            var neighbours = present.Select(f => Path.Combine(Path.GetDirectoryName(f)!, "stays.cmd")).Append(Path.Combine(kos, "bin", "3", "XHCI-IMOD-Interval.ps1")).ToList();
            foreach (var f in present.Concat(neighbours)) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
            File.Delete(present[^1]); // the LAST listed file is already absent: the step must not complain (and every other entry, the first included, must be removed)

            var (code, output) = RunStep12(mount);
            Assert.True(code == 0, output);

            Assert.All(present, f => Assert.False(File.Exists(f), $"{f} should be gone"));
            Assert.All(neighbours, f => Assert.True(File.Exists(f), $"{f} should stay"));
            Assert.Equal(present.Count - 1, Regex.Matches(output, "Removing the legacy file").Count); // the absent one is skipped silently
        }
        finally { Directory.Delete(mount, true); }
    }
}
