using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The image's scripts and the build run commands as TrustedInstaller through superUser, the way it was checked to work (step 0 of the phase):
/// always /ws (wait for the command, in the caller's console, and return its exit code: PowerRun /SW:0 returned before the command ended), superUser
/// by its full path, its bare targets never looked up in the current folder, no PowerRun left, no waiting loop that only existed because PowerRun
/// returned early, and verify-iso's functional check pins the manifest's file.
/// </summary>
public class ImageSuperUserTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    static IEnumerable<(string Name, string[] Lines)> Scripts() =>
        Directory.EnumerateFiles(Path.Combine(Repo(), "image", "src"), "*", SearchOption.AllDirectories)
            .Append(Path.Combine(Repo(), @"image\building\prepareiso.cmd"))
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".cmd" or ".bat")
            .Select(f => (Path.GetRelativePath(Repo(), f), File.ReadAllLines(f)));

    static bool Comment(string line) => Regex.IsMatch(line.Trim(), @"^(?i)(@?rem\b|::|echo\b)");

    /// <summary>Reg.exe's verb is "delete": "reg del" fails with "Invalid Argument/Option" (TextInputHost Enable-Disable's enable did, until 2026-12-18).</summary>
    [Fact]
    public void NoScriptCallsRegDel()
    {
        var bad = Scripts().SelectMany(s => s.Lines.Select((l, i) => (s.Name, l, i)))
            .Where(x => !Comment(x.l) && Regex.IsMatch(x.l, @"(?i)\breg(\.exe)?\s+del\s")).Select(x => $"{x.Name}:{x.i + 1}").ToList();
        Assert.Empty(bad);
    }

    /// <summary>TextInputHost's enable removes only the Debugger value its disable wrote: the IFEO keys can hold exploit protection's mitigations.</summary>
    [Fact]
    public void TextInputHostEnableDeletesOnlyTheDebuggerValue()
    {
        var deletes = Scripts().Single(s => s.Name.EndsWith("TextInputHost Enable-Disable.bat")).Lines
            .Where(l => !Comment(l) && Regex.IsMatch(l, @"(?i)\breg(\.exe)?\s+delete\s")).ToList();
        Assert.Equal(2, deletes.Count);
        Assert.All(deletes, l => Assert.Matches(@"(?i)\bdelete\s+""[^""]+""\s+/v\s+Debugger\s+/f\s*$", l));
    }

    [Fact]
    public void EverySuperUserCallWaits_AndNamesSuperUserByItsFullPath()
    {
        var problems = new List<string>();
        var calls = 0;
        foreach (var (name, lines) in Scripts())
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (Comment(l)) continue;
                // A call: superUser64.exe (or the variable holding it) followed by its options.
                foreach (Match m in Regex.Matches(l, @"(?i)(?<exe>[^\s(]*superUser64\.exe""?|""%superUser%"")\s+(?<opt>/\S+)"))
                {
                    calls++;
                    if (m.Groups["opt"].Value != "/ws") problems.Add($"{name}:{i + 1}: superUser without /ws ({m.Groups["opt"].Value})");
                    var exe = m.Groups["exe"].Value;
                    // %SystemRoot%, as everywhere else in the scripts. A user can set it (and windir) in HKCU\Environment: the launchers pin both.
                    if (!exe.StartsWith("%SystemRoot%\\", StringComparison.Ordinal) && !exe.StartsWith("\"%", StringComparison.Ordinal))
                        problems.Add($"{name}:{i + 1}: superUser not by its full path ({exe})");
                }
                if (Regex.IsMatch(l, @"(?i)\bpowerrun\b")) problems.Add($"{name}:{i + 1}: PowerRun");
            }
        Assert.True(calls > 250, $"only {calls} superUser calls found: the scan is broken");
        Assert.Empty(problems);
        // The variables the scripts call superUser through hold the Windows folder's or the manifest's copy.
        var utilman = File.ReadAllText(Path.Combine(Repo(), @"image\src\ProgramData\TheKOS\Setup\3-Support\Windows Features\Utilman Enable-Disable.cmd"));
        Assert.Contains(@"set ""SUPERUSER=%SystemRoot%\superUser64.exe""", utilman);
        // Both copies run cmd.exe by its full path, never looked up.
        Assert.Equal(new[] { @"""%CMD%"" /d /c copy", @"""%CMD%"" /d /c copy" }, Regex.Matches(utilman, @"""%SUPERUSER%"" /ws (\S+ /d /c copy)").Select(m => m.Groups[1].Value));
        Assert.DoesNotMatch(new Regex(@"(?i)%windir%"), utilman);
        var prepare = File.ReadAllText(Path.Combine(Repo(), @"image\building\prepareiso.cmd"));
        Assert.Contains(@"set ""superUser=%~dp0..\src\Windows\superUser64.exe""", prepare);
        Assert.Contains(@"set TI=""%superUser%"" /ws ""%SystemRoot%\System32\cmd.exe""", prepare);
        Assert.True(Regex.Matches(prepare, @"%TI% /c ").Count >= 18, "prepareiso's TrustedInstaller deletes go through %TI%");
    }

    /// <summary>
    /// Most targets are bare names (Reg.exe, schtasks.exe), which CreateProcess also looks up in the current folder unless NoDefaultCurrentDirectoryInExePath is
    /// set: superUser gets the script's environment, so every image script that runs it sets the variable before its first call (the RunOnce modules get it
    /// from RunOnce.cmd, which calls them in its own process). prepareiso.cmd runs cmd.exe by its full path.
    /// </summary>
    [Fact]
    public void EveryImageScriptThatRunsSuperUserSkipsTheCurrentFolder()
    {
        const string Set = @"set ""NoDefaultCurrentDirectoryInExePath=1""";
        var src = Path.Combine(Repo(), "image", "src");
        int First(string[] lines, Func<string, bool> f) => Array.FindIndex(lines, l => !Comment(l) && f(l));
        var runOnce = File.ReadAllLines(Path.Combine(src, "Windows", "RunOnce.cmd"));
        var set = Array.IndexOf(runOnce, Set);
        Assert.True(set > 0 && set < First(runOnce, l => l.StartsWith("SETLOCAL", StringComparison.OrdinalIgnoreCase)) && set < First(runOnce, l => l.TrimStart().StartsWith("call ", StringComparison.OrdinalIgnoreCase)),
            "RunOnce.cmd sets it for its modules, before setlocal and before any call");
        var problems = new List<string>();
        var checkedFiles = 0;
        foreach (var (name, lines) in Scripts().Where(s => s.Name.StartsWith(@"image\src", StringComparison.OrdinalIgnoreCase)))
        {
            var call = First(lines, l => Regex.IsMatch(l, @"(?i)superUser64\.exe|""%superUser%"""));
            if (call < 0) continue;
            checkedFiles++;
            if (name.Contains(@"\bin\2\RunOnce\", StringComparison.OrdinalIgnoreCase)) continue;
            var own = Array.FindIndex(lines, l => l.Trim() == Set);
            if (own < 0 || own > call) problems.Add($"{name}: no {Set} before line {call + 1}");
        }
        Assert.True(checkedFiles >= 25, $"only {checkedFiles} scripts run superUser: the scan is broken");
        Assert.Empty(problems);
    }

    /// <summary>
    /// Nothing in the image leads to PowerRun any more: no shortcut to it (the Start menu's Tools and Setup\3-Support\Services had one), and the build
    /// leaves out a PowerRun.exe a checkout still has from an older restore-dependencies run (git-ignored, so robocopy would copy it).
    /// </summary>
    [Fact]
    public void NoShortcutOrCopyOfPowerRunShipsInTheImage()
    {
        var links = Directory.EnumerateFiles(Path.Combine(Repo(), "image", "src"), "*.lnk", SearchOption.AllDirectories).ToList();
        Assert.True(links.Count >= 5, $"only {links.Count} shortcuts found: the scan is broken");
        bool Names(byte[] b, System.Text.Encoding e) => e.GetString(b).Contains("powerrun", StringComparison.OrdinalIgnoreCase);
        Assert.Empty(links.Where(f => { var b = File.ReadAllBytes(f); return Names(b, System.Text.Encoding.Latin1) || Names(b, System.Text.Encoding.Unicode) || Names(b[1..], System.Text.Encoding.Unicode); })
            .Select(f => Path.GetRelativePath(Repo(), f)));
        var copy = File.ReadAllText(Path.Combine(Repo(), @"image\building\steps\install\10-copy-src.ps1"));
        Assert.Matches(new Regex(@"(?m)^robocopy \$src \$Mount [^\r\n]*/XF ""Defender Enable-Disable\.cmd"" PowerRun\.exe\s*$"), copy);
    }

    /// <summary>
    /// startup.vbs starts the logon scripts elevated (cleanup.cmd, startuptweaks.cmd run %SystemRoot%\superUser64.exe): windir and SystemRoot come from
    /// Windows itself (GetSpecialFolder(0)) before the first Run, never from what a user set in HKCU\Environment.
    /// </summary>
    [Fact]
    public void StartupVbsPinsTheWindowsFolderBeforeStartingAnything()
    {
        var vbs = File.ReadAllText(Path.Combine(Repo(), @"image\src\ProgramData\TheKOS\bin\3\startup.vbs")).Replace("\r\n", "\n");
        var firstRun = vbs.IndexOf("WshShell.Run ", StringComparison.Ordinal);
        Assert.True(firstRun > 0);
        foreach (var line in new[] { "win = CreateObject(\"Scripting.FileSystemObject\").GetSpecialFolder(0).Path\n", "Set env = WshShell.Environment(\"Process\")\n", "env(\"windir\") = win\n", "env(\"SystemRoot\") = win\n" })
        {
            var at = vbs.IndexOf(line, StringComparison.Ordinal);
            Assert.True(at >= 0 && at < firstRun, line);
        }
    }

    [Fact]
    public void TheWaitsThatOnlyExistedBecausePowerRunReturnedEarlyAreGone()
    {
        string Read(string rel) => File.ReadAllText(Path.Combine(Repo(), rel));
        var installers = Read(@"image\src\ProgramData\TheKOS\bin\2\RunOnce\20-installers.cmd");
        Assert.DoesNotContain("ping -n", installers);
        Assert.Contains(@"if not exist ""!KOS_SMEH!\StartMenuExperienceHost.old"" call", installers); // still read back once
        var start = Read(@"image\src\ProgramData\TheKOS\Setup\3-Support\Windows Features\Start Menu Enable-Disable.bat");
        // Read back once after each rename (the loop that stays waits for Open-Shell to close, not for superUser).
        Assert.DoesNotMatch(new Regex(@"(?is)for /l [^\n]*\([^)]*StartMenuExperienceHost"), start);
        Assert.Contains("Rename-Item -Path \"%SMEH%\\StartMenuExperienceHost.old\" -NewName \"StartMenuExperienceHost.exe\"\r\n:: superUser waits for the rename: Open-Shell is only turned off once the Windows Start menu is back.\r\nif exist \"%SMEH%\\StartMenuExperienceHost.exe\" goto e_openshell", start);
        Assert.Contains("-NewName \"StartMenuExperienceHost.old\"\r\n:: superUser waits for the rename: read back once before reporting.\r\nif exist \"%SMEH%\\StartMenuExperienceHost.old\" if not exist \"%SMEH%\\StartMenuExperienceHost.exe\" goto d_done", start);
        // Windows' quick settings: off with 3 only, back with 1 and 2; an older .old is replaced (a Windows update puts the .exe back), and both ways read back.
        Assert.Contains("if \"%input%\"==\"3\" (call :shellhost_off) else (call :shellhost_on)\r\nif errorlevel 1 goto shellhost_failed", start);
        Assert.Contains(":e_done\r\ncall :shellhost_on || goto shellhost_failed", start);
        Assert.Contains("Move-Item -Force -Path \"%SHOST%.exe\" -Destination \"%SHOST%.old\"", start);
        Assert.Contains("if exist \"%SHOST%.old\" if not exist \"%SHOST%.exe\" exit /b 0\r\nexit /b 1", start);
        Assert.Contains("-NewName \"ShellHost.exe\"\r\nif not exist \"%SHOST%.exe\" exit /b 1", start);
        Assert.Contains("Move-Item -Force -Path \"!KOS_SHOST!.exe\" -Destination \"!KOS_SHOST!.old\"", installers);
        var seh = Read(@"image\src\ProgramData\TheKOS\Setup\3-Support\Windows Features\ShellExperienceHost Enable-Disable.bat");
        Assert.Contains("Move-Item -Force -Path \"%SEH%.exe\" -Destination \"%SEH%.old\"", seh);
        Assert.Contains("if exist \"%SEH%.old\" if not exist \"%SEH%.exe\" goto done\r\ngoto failed", seh);
        Assert.Contains("-NewName \"ShellExperienceHost.exe\"\r\nif exist \"%SEH%.exe\" goto done\r\ngoto failed", seh);
        var tih = Read(@"image\src\ProgramData\TheKOS\Setup\3-Support\Windows Features\TextInputHost Enable-Disable.bat");
        Assert.Contains("Image File Execution Options\\TextInputHost.exe\" /v Debugger >nul 2>&1 && goto failed\r\nif not exist \"%TIH%.exe\"", tih); // still blocked: not on
        Assert.Contains("Move-Item -Force -Path \"%TIH%.exe\" -Destination \"%TIH%.old\"", tih);
        Assert.Contains("if exist \"%TIH%.old\" if not exist \"%TIH%.exe\" goto done\r\ngoto failed", tih);
        Assert.Contains("-NewName \"TextInputHost.exe\"\r\nif exist \"%TIH%.exe\" goto done\r\ngoto failed", tih);
        Assert.Contains(@"(Test-Path ""$env:SystemRoot\System32\ShellHost.old"") -and -not (Test-Path ""$env:SystemRoot\System32\ShellHost.exe"")", Read(@"image\tests\verify-iso.ps1"));
        // A Start menu rename that fails leaves the quick settings no worse off.
        Assert.Contains("call :shellhost_on\r\necho The Windows Start menu could not be restored", start);
        Assert.Contains("if not \"%input%\"==\"3\" call :shellhost_on\r\necho The Windows Start menu could not be turned off.", start);
        // KosStart.exe hands a press to Windows' own quick settings only while their file is there.
        Assert.Contains("claimPanel ? g_windowsQuick : g_windowsStart", Read(@"shell\start\KosStart.cpp"));
        Assert.Contains("if (panel && !claimPanel && g_windowsQuick)", Read(@"shell\start\KosStart.cpp"));
        Assert.Contains("if (!(g_windowsQuick = WindowsQuickThere()))", Read(@"shell\start\Panel.h"));
        Assert.Contains("if (key && !XamlTaskbar() && WindowsQuickThere())", Read(@"shell\start\Panel.h"));
        foreach (var rel in new[] { @"image\src\ProgramData\TheKOS\Setup\3-Support\Windows Features\Windows Update Enable-Disable.cmd", @"image\src\ProgramData\TheKOS\bin\2\DeviceProfile.cmd" })
        {
            var text = Read(rel);
            var label = text.IndexOf("\n:checkStart\r\n", StringComparison.Ordinal); // the label, not a call
            Assert.True(label > 0, rel);
            var check = text[label..];
            check = check[..(check.IndexOf("exit /b 1", StringComparison.Ordinal) + 9)];
            Assert.DoesNotContain("for /l", check);
            Assert.DoesNotContain("timeout", check);
            Assert.Contains("reg query", check);
        }
        var build = Read(@"image\building\build.ps1");
        Assert.DoesNotContain("Wait-MountFree", build);
    }

    [Fact]
    public void VerifyIsoRunsSuperUserForRealAndPinsTheManifestsFile()
    {
        var verify = File.ReadAllText(Path.Combine(Repo(), @"image\tests\verify-iso.ps1"));
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(Repo(), "manifests", "dependencies.json")))!["dependencies"]!.AsArray()
            .Single(d => (string?)d!["id"] == "superuser")!;
        var sha = ((string?)manifest["files"]![0]!["sha256"])!.ToUpperInvariant();
        Assert.Contains($"$hash -eq '{sha}'", verify);
        // Functional, not just the file: a command as TrustedInstaller read back, and an exit code that comes back.
        Assert.Contains(@"& $su /ws (Join-Path $env:windir 'System32\whoami.exe') /groups", verify);
        Assert.Contains("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", verify);
        Assert.Contains(@"& $su /ws (Join-Path $env:windir 'System32\cmd.exe') /d /c exit 7", verify);
        Assert.Contains("$LASTEXITCODE -eq 7", verify);
    }
}
