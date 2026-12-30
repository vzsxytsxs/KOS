using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Where the post-setup lives: Windows\RunOnce.cmd (log, profile, ACL, the module list, cleanup, restart) and bin\2\RunOnce\*.cmd (one module each).</summary>
internal static class RunOnceFiles
{
    public static string Orchestrator() => Path.Combine(ImageImportTests.ImageRoot(), "src", "Windows", "RunOnce.cmd");
    public static string ModulesDir() => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "2", "RunOnce");
    public static string ModulePath(string name) => Path.Combine(ModulesDir(), name + ".cmd");

    static readonly Regex CallLine = new(@"^call ""%ProgramData%\\TheKOS\\bin\\2\\RunOnce\\(?<n>[^""\\]+)\.cmd"" \|\| call :KOSModuleError ""(?<e>[^""]+)""\s*$", RegexOptions.Compiled);

    /// <summary>The modules in the order the orchestrator runs them (its call lines).</summary>
    public static List<string> Order() =>
        File.ReadAllLines(Orchestrator()).Select(l => CallLine.Match(l)).Where(m => m.Success).Select(m => m.Groups["n"].Value).ToList();

    public static List<string> OnDisk() => Directory.GetFiles(ModulesDir(), "*.cmd").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal).ToList();

    /// <summary>The orchestrator, then every module in order: what the old single RunOnce.cmd held, for the tests that read what it writes.</summary>
    public static string AllText()
    {
        var sb = new StringBuilder(File.ReadAllText(Orchestrator()));
        foreach (var n in Order()) sb.Append('\n').Append(File.ReadAllText(ModulePath(n)));
        return sb.ToString();
    }

    public static List<string> AllLines() => AllText().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
}

/// <summary>
/// RunOnce is a list of modules run in an explicit order in one process (so they share every variable). Static rules here; the
/// L2 tests run the real helper entry (<c>--lib</c>) with cmd.exe on a temp folder. The old file's lines are the modules' lines
/// (proved once against the pre-split file, in the item's report).
/// </summary>
public class RunOnceModulesTests
{
    [Fact]
    public void DiagTrackIsStoppedBeforeItsLoggerIsTurnedOff()
    {
        // DiagTrack writes Autologger\Diagtrack-Listener\Start back to 1 when it stops (kos-test-p4n3): in the first session it still runs,
        // so module 42 disables it, stops it, and only then sets the logger's Start to 0
        var text = File.ReadAllText(RunOnceFiles.ModulePath("42-services-disable"));
        var disable = text.IndexOf("for %%z in (DiagTrack ", StringComparison.Ordinal);
        var stop = text.IndexOf("Stop-Service DiagTrack", StringComparison.Ordinal);
        var off = text.IndexOf(@"reg add ""HKLM\SYSTEM\CurrentControlSet\Control\WMI\Autologger\Diagtrack-Listener"" /v ""Start"" /t REG_DWORD /d ""0""", StringComparison.Ordinal);
        Assert.True(disable > 0 && stop > disable && off > stop, $"disable {disable}, stop {stop}, logger off {off}");
    }

    [Fact]
    public void TheOrchestratorRunsExactlyTheModulesOfTheFolder_InAscendingNumberOrder_EachOnce()
    {
        var order = RunOnceFiles.Order();
        Assert.NotEmpty(order);
        Assert.Equal(order.Count, order.Distinct().Count());
        Assert.Equal(RunOnceFiles.OnDisk(), order.Order(StringComparer.Ordinal).ToList()); // a file nobody calls, or a call with no file, fails here
        Assert.Equal(order, order.Order(StringComparer.Ordinal).ToList());                 // the number in the name is the order: the list reads top to bottom
        Assert.All(order, n => Assert.Matches(@"^\d\d-[a-z0-9-]+$", n));
    }

    [Fact]
    public void EveryCallLineNamesTheSameModuleInItsErrorHandler()
    {
        var lines = File.ReadAllLines(RunOnceFiles.Orchestrator()).Where(l => l.StartsWith("call \"%ProgramData%\\TheKOS\\bin\\2\\RunOnce\\", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        foreach (var l in lines)
        {
            var m = Regex.Match(l, @"RunOnce\\(?<n>[^""\\]+)\.cmd"" \|\| call :KOSModuleError ""(?<e>[^""]+)""\s*$");
            Assert.True(m.Success, "not the module call shape: " + l);
            Assert.Equal(m.Groups["n"].Value, m.Groups["e"].Value);
        }
    }

    [Fact]
    public void TheAclIsSetBeforeTheFirstModuleRuns()
    {
        // The modules sit in bin\2: no module is read from a folder that ordinary users can still write.
        var lines = File.ReadAllLines(RunOnceFiles.Orchestrator()).Select(l => l.Trim()).ToList();
        var first = lines.FindIndex(l => l.StartsWith("call \"%ProgramData%\\TheKOS\\bin\\2\\RunOnce\\", StringComparison.Ordinal));
        Assert.True(first > 0);
        foreach (var dir in new[] { "TheKOS", @"TheKOS\bin", @"TheKOS\Setup", @"TheKOS\tools" })
        {
            var at = lines.FindIndex(l => l.StartsWith($"icacls \"%ProgramData%\\{dir}\" /inheritance:r /grant:r *S-1-5-18:", StringComparison.Ordinal));
            Assert.True(at >= 0 && at < first, $"icacls for {dir} must come before the first module");
            Assert.Contains("*S-1-5-32-544:(OI)(CI)F", lines[at]);
            Assert.Contains("*S-1-5-32-545:(OI)(CI)RX", lines[at]);
        }
    }

    [Fact]
    public void EveryModuleIsCrlf_StartsByNamingItselfInTheLog_AndEndsWithExitB()
    {
        foreach (var n in RunOnceFiles.OnDisk())
        {
            var text = File.ReadAllText(RunOnceFiles.ModulePath(n));
            Assert.False(Regex.IsMatch(text, @"(?<!\r)\n"), $"{n}: a bare LF breaks call/goto label lookup in cmd");
            var lines = text.Split("\r\n");
            Assert.Contains($"call \"%KOS_LIB%\" --lib :KOSLog \"module\" \"START\" \"0\" \"{n}\"", lines);
            Assert.Equal("exit /b 0", lines[^2]); // the last line before the final CRLF
            Assert.Equal("", lines[^1]);
        }
    }

    [Fact]
    public void AModuleCallsOnlyLabelsItDefinesAndGotosOnlyItsOwn_TheHelpersGoThroughTheLib()
    {
        foreach (var n in RunOnceFiles.OnDisk())
        {
            var lines = File.ReadAllLines(RunOnceFiles.ModulePath(n)).Select(l => l.Trim()).ToList();
            var labels = lines.Where(l => Regex.IsMatch(l, @"^:\w")).Select(l => l[1..].Split(' ')[0].ToLowerInvariant()).ToHashSet();
            foreach (var l in lines.Where(l => !l.StartsWith("::", StringComparison.Ordinal)))
            {
                foreach (Match m in Regex.Matches(l, @"\b(?:call\s+:|goto\s+:?)(?<t>\w+)", RegexOptions.IgnoreCase))
                {
                    var t = m.Groups["t"].Value.ToLowerInvariant();
                    if (t == "eof") continue;
                    Assert.True(labels.Contains(t), $"{n}: '{l}' jumps to :{t}, which this file does not define (a helper is called through the lib: call \"%KOS_LIB%\" --lib :KOSLog ...)");
                }
            }
        }
    }

    [Fact]
    public void TheHelpersTheModulesUseExistInTheOrchestrator_AndEveryModuleReachesThemByTheLib()
    {
        var orch = File.ReadAllText(RunOnceFiles.Orchestrator());
        Assert.Matches(@"(?m)^:KOSLog\r?$", orch);
        Assert.Matches(@"(?m)^:KOSResult\r?$", orch);
        Assert.Matches(@"(?m)^:KOSModuleError\r?$", orch);
        Assert.Matches(@"(?ms)^if /i ""%~1""==""--lib"" \(\r?\n\s+goto KOSLib\r?\n\)", orch);  // before the setlocal, and as a block (see Generate-KosExpected: a bare "if ... goto" would be read as a skip)
        Assert.True(orch.IndexOf("--lib", StringComparison.Ordinal) < orch.IndexOf("SETLOCAL", StringComparison.OrdinalIgnoreCase), "the --lib entry comes before the setlocal, so a module's counters survive");
        foreach (var n in RunOnceFiles.OnDisk())
        {
            var text = File.ReadAllText(RunOnceFiles.ModulePath(n));
            Assert.DoesNotMatch(@"(?m)^\s*(?:if .*)?\bcall :KOS(Log|Result)\b", text);
        }
    }

    // ---------------- L2: the real --lib entry, run by cmd.exe in a temp folder ----------------

    static (int Exit, string Probe, string Log) RunHarness(string moduleBody, bool moduleMissing = false)
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-runonce-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.Copy(RunOnceFiles.Orchestrator(), Path.Combine(dir, "lib.cmd"));
            File.WriteAllText(Path.Combine(dir, "m1.cmd"), moduleBody.Replace("\n", "\r\n"));
            var run = string.Join("\r\n",
                "@echo off", "setlocal EnableDelayedExpansion",
                "set \"KOS_LOG_ENABLED=1\"", "set \"KOS_LOG_WARN=0\"", "set \"KOS_LOG_FAIL=0\"",
                "set \"KOS_LOG_FILE=%~dp0log.txt\"", "set \"KOS_PROBE=%~dp0probe.txt\"", "set \"KOS_LIB=%~dp0lib.cmd\"",
                moduleMissing ? "call \"%~dp0nothere.cmd\" 2>nul || call \"%KOS_LIB%\" --lib :KOSModuleError \"nothere\""
                              : "call \"%~dp0m1.cmd\" || call \"%KOS_LIB%\" --lib :KOSModuleError \"m1\"",
                "echo after warn=!KOS_LOG_WARN! fail=!KOS_LOG_FAIL! var=!KOS_FROM_MODULE!>>\"%KOS_PROBE%\"", "");
            File.WriteAllText(Path.Combine(dir, "run.cmd"), run);
            var psi = new ProcessStartInfo("cmd.exe", $"/c \"\"{Path.Combine(dir, "run.cmd")}\"\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            _ = p.StandardError.ReadToEndAsync(); p.StandardOutput.ReadToEnd();
            Assert.True(p.WaitForExit(60_000), "the harness hung");
            string Read(string f) => File.Exists(Path.Combine(dir, f)) ? File.ReadAllText(Path.Combine(dir, f)) : "";
            return (p.ExitCode, Read("probe.txt"), Read("log.txt"));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { /* a temp folder cleanup: the OS removes it later */ } }
    }

    [Fact]
    public void AModuleThatLogsThroughTheLib_SharesTheCountersAndItsVariablesWithTheCaller()
    {
        var (exit, probe, log) = RunHarness(string.Join("\n",
            "@echo off",
            "call \"%KOS_LIB%\" --lib :KOSLog \"m1\" \"WARN\" \"7\" \"from module one\" \"999\"",
            "call \"%KOS_LIB%\" --lib :KOSResult \"res\" \"5\" \"211\" \"A result\"",
            "call \"%KOS_LIB%\" --lib :KOSResult \"fine\" \"0\" \"211\" \"Fine\"",
            "set \"KOS_FROM_MODULE=seen\"",
            "echo inside warn=!KOS_LOG_WARN!>>\"%KOS_PROBE%\"",
            "exit /b 0", ""));
        Assert.Equal(0, exit);
        Assert.Contains("inside warn=2", probe);                       // the counter counted inside the module...
        Assert.Contains("after warn=2 fail=0 var=seen", probe);        // ...and the caller sees it and the module's variable
        Assert.Contains("event=m1 status=WARN native_exit=7 kos_code=999 detail=from module one", log);
        Assert.Contains("event=res status=WARN native_exit=5 kos_code=211 detail=A result", log);  // KOSResult reaches KOSLog by the same entry
        Assert.Contains("event=fine status=OK native_exit=0 kos_code=0 detail=Fine", log);
    }

    [Fact]
    public void TheLibEntryReachesOnlyTheHelpers_AnArgumentIsNeverRunAsText()
    {
        var (_, probe, log) = RunHarness(string.Join("\n",
            "@echo off",
            "call \"%KOS_LIB%\" --lib \":KOSLog & echo INJECTED>>%KOS_PROBE%\" \"m1\" \"OK\" \"0\" \"x\" \"0\"",
            "call \"%KOS_LIB%\" --lib :NoSuchLabel || echo REACHED>>%KOS_PROBE%",
            "exit /b 0", ""));
        Assert.DoesNotContain("INJECTED", probe);
        Assert.Contains("REACHED", probe);                 // an unknown label returns 1 and the module goes on...
        Assert.DoesNotContain("event=m1", log);             // ...and the lookalike was not taken for :KOSLog
    }

    [Fact]
    public void TheModuleListOfVerifyIsoIsTheCallListOfTheOrchestrator()
    {
        var verify = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "tests", "verify-iso.ps1"));
        var m = Regex.Match(verify, @"\$expectedModules = @\((?<l>[^)]*)\)");
        Assert.True(m.Success, "verify-iso.ps1 has no $expectedModules list");
        var listed = Regex.Matches(m.Groups["l"].Value, @"'([^']+)'").Select(x => x.Groups[1].Value).ToList();
        Assert.Equal(RunOnceFiles.Order(), listed);
    }

    [Fact]
    public void AModuleThatIsNotThereIsAFailInTheLog_AndTheRunGoesOn()
    {
        var (exit, probe, log) = RunHarness("@echo off\nexit /b 0\n", moduleMissing: true);
        Assert.Equal(0, exit);
        Assert.Contains("event=module-error status=FAIL native_exit=1 kos_code=601 detail=Module nothere is missing or ended with an error", log);
        Assert.Contains("after warn=0 fail=1", probe); // the final status of the run will say COMPLETED_WITH_ERRORS
    }

    [Fact]
    public void AModuleThatExitsNonZeroIsAnErrorToo()
    {
        var (_, probe, log) = RunHarness("@echo off\nexit /b 3\n");
        Assert.Contains("event=module-error status=FAIL", log);
        Assert.Contains("fail=1", probe);
    }
}
