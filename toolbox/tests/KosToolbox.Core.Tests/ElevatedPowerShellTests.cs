using System.Diagnostics;
using System.Text.RegularExpressions;
using KosToolbox.Core.Execution;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Every powershell.exe KOS starts as administrator or SYSTEM loads modules only from Windows' folders and skips the profile. Windows
/// PowerShell 5.1 puts the user's Documents\WindowsPowerShell\Modules (or an HKCU PSModulePath) first unless PSModulePath is exactly
/// its own folder: a standard user's module there would be loaded elevated through command auto-discovery. Each kind of start is pinned
/// here: ProcessRunner (every Toolbox, Governor, Engine and Builder child), the Installer's .ps1, KOS Setup, the image's .cmd/.bat, the
/// superUser commands (SYSTEM, which may get another environment than ours) and the .ps1 that start elevated without our environment (RunAs, a verb, a task).
/// </summary>
public class ElevatedPowerShellTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    const string CmdPin = @"set ""PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules""";
    // superUser's child (SYSTEM, with the caller's environment): System32's powershell by its full path (no search through superUser's or the
    // current folder) and its own pin, whatever the caller's environment holds.
    const string SuperUserPin = @"%SystemRoot%\superUser64.exe /ws ""%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules';";
    const string Ps1Pin = @"$env:PSModulePath = ""$PSHOME\Modules""";
    // powershell as a command (not "...\PowerShell\ScriptBlockLogging" or "Microsoft-Hyper-V-Management-PowerShell").
    static readonly Regex Command = new(@"(?i)(?<=^|[\s('""&|\\])powershell(\.exe)?""?(?=\s|$)");
    static bool NotCode(string line) => Regex.IsMatch(line.Trim(), @"^(?i)(@?rem\b|::|echo\b|title\b|set\s+"")");
    static bool HasNoProfile(string line) => Regex.IsMatch(line, @"(?i)\s-NoP(rofile)?\b");

    /// <summary>A module folder like the user's Documents\WindowsPowerShell\Modules, with one command that says it ran.</summary>
    sealed class PlantedModule : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "kos-psmod-" + Guid.NewGuid().ToString("N"));
        readonly string? _old = Environment.GetEnvironmentVariable("PSModulePath");
        public PlantedModule()
        {
            var module = Directory.CreateDirectory(Path.Combine(Folder, "KosPlanted")).FullName;
            File.WriteAllText(Path.Combine(module, "KosPlanted.psm1"), "function Invoke-KosPlanted { 'PLANTED-RAN' }\r\nExport-ModuleMember -Function Invoke-KosPlanted\r\n");
            // What an elevated process started from the user's session hands down: the planted folder first.
            Environment.SetEnvironmentVariable("PSModulePath", Folder + ";" + _old);
        }
        public void Dispose()
        {
            Environment.SetEnvironmentVariable("PSModulePath", _old);
            Directory.Delete(Folder, recursive: true);
        }
    }

    /// <summary>Starts a process with this test process's environment as it is (no pin), like a parent that sets nothing.</summary>
    static string Inherited(string exe, string arguments)
    {
        var psi = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEnd();
        p.WaitForExit();
        return output.Result + error;
    }

    const string Probe = "-NoProfile -NonInteractive -Command \"$env:PSModulePath; Invoke-KosPlanted\"";

    [Fact]
    public async Task ProcessRunnersPowerShellDoesNotLoadAModuleFromTheInheritedPath()
    {
        using var planted = new PlantedModule();
        // Control: the same command with the inherited path runs the planted module, so the module and the probe work.
        Assert.Contains("PLANTED-RAN", Inherited(PowerShell, Probe));

        var r = await ProcessRunner.RunAsync(PowerShell, Probe);
        Assert.DoesNotContain("PLANTED-RAN", r.Output);
        Assert.Contains("Invoke-KosPlanted", r.Output); // "is not recognized"
        var path = r.Output.Split('\n')[0].Trim();
        Assert.DoesNotContain(planted.Folder, path, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), path, StringComparison.OrdinalIgnoreCase);
        // PowerShell adds Program Files' folder (administrators only) to the pinned one, nothing else.
        Assert.Equal(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsPowerShell\Modules"), ProcessRunner.SystemModulePath },
            path.Split(';'), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ACallersEnvironmentCannotOverrideThePin()
    {
        using var planted = new PlantedModule();
        var r = await ProcessRunner.RunAsync(PowerShell, Probe, environment: new Dictionary<string, string> { ["PSModulePath"] = planted.Folder });
        Assert.DoesNotContain("PLANTED-RAN", r.Output);
        Assert.DoesNotContain(planted.Folder, r.Output.Split('\n')[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheMachineDefaultIsNotAPin()
    {
        // Why the pin is System32's folder alone: the machine's own value (Program Files;System32 on Windows, more folders on a CI runner)
        // makes 5.1 put the user's folder first.
        var psi = new ProcessStartInfo(PowerShell, "-NoProfile -NonInteractive -Command \"$env:PSModulePath\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        psi.Environment["PSModulePath"] = Environment.GetEnvironmentVariable("PSModulePath", EnvironmentVariableTarget.Machine);
        using var p = Process.Start(psi)!;
        var path = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        // The user's folder: an HKCU PSModulePath when one is set, else Documents' (wherever Documents is, OneDrive included).
        var user = Environment.GetEnvironmentVariable("PSModulePath", EnvironmentVariableTarget.User)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"WindowsPowerShell\Modules");
        Assert.StartsWith(user + ";", path.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheAppsOwnEnvironmentIsPinnedOnceCoreLoads()
    {
        // What an app starts through ShellExecute or Process.Start (no ProcessRunner) inherits this. This class is the only one in the
        // test process that changes PSModulePath, and its tests run one at a time, each putting the value back.
        Assert.Equal(ProcessRunner.SystemModulePath, Environment.GetEnvironmentVariable("PSModulePath"));
        // The same for the Windows folder: the KOS scripts a child runs call %SystemRoot%\superUser64.exe as TrustedInstaller.
        Assert.Equal(Path.GetDirectoryName(Environment.SystemDirectory), ProcessRunner.WindowsFolder);
        Assert.Equal(ProcessRunner.WindowsFolder, Environment.GetEnvironmentVariable("windir"));
        Assert.Equal(ProcessRunner.WindowsFolder, Environment.GetEnvironmentVariable("SystemRoot"));
        // Here both already hold Windows' folder: the pin is checked against what a user's HKCU\Environment would hand an elevated app.
        try
        {
            Environment.SetEnvironmentVariable("windir", @"C:\planted");
            Environment.SetEnvironmentVariable("SystemRoot", @"C:\planted");
            ProcessRunner.PinOwnEnvironment();
            Assert.Equal(ProcessRunner.WindowsFolder, Environment.GetEnvironmentVariable("windir"));
            Assert.Equal(ProcessRunner.WindowsFolder, Environment.GetEnvironmentVariable("SystemRoot"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("windir", ProcessRunner.WindowsFolder);
            Environment.SetEnvironmentVariable("SystemRoot", ProcessRunner.WindowsFolder);
        }
    }

    [Fact]
    public async Task EveryChildGetsTheWindowsFolderFromWindows_WhateverTheCallerPasses()
    {
        // What a user's HKCU\Environment windir or SystemRoot would hand an elevated app: the child still gets Windows' own folder.
        var r = await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c echo %windir%;%SystemRoot%",
            environment: new Dictionary<string, string> { ["windir"] = @"C:\planted", ["SystemRoot"] = @"C:\planted" });
        Assert.Equal(0, r.ExitCode);
        Assert.Equal(ProcessRunner.WindowsFolder + ";" + ProcessRunner.WindowsFolder, r.Output.Trim());
    }

    [Fact]
    public void ChocolateyThroughRunAsPinsItBeforeStartingChoco()
    {
        // powershell.exe stands in for choco.exe: it prints the two values choco would use, then exits with a code of its own.
        var psi = Setup.Chocolatey.ElevatedStart(PowerShell, "-NoProfile -NonInteractive -Command $env:PSModulePath;$env:ChocolateyInstall;exit 7");
        Assert.Equal("runas", psi.Verb);
        // The same command line, run here without RunAs, from a parent with a planted module path and a user's own ChocolateyInstall
        // (what RunAs would hand down from HKCU\Environment): both pins hold and choco's code comes back.
        using var planted = new PlantedModule();
        var run = new ProcessStartInfo(psi.FileName, psi.Arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        run.Environment["ChocolateyInstall"] = planted.Folder;
        using var p = Process.Start(run)!;
        var output = p.StandardOutput.ReadToEnd().Trim().Split('\n').Select(l => l.Trim()).ToArray();
        p.WaitForExit();
        Assert.Equal(7, p.ExitCode);
        Assert.DoesNotContain(planted.Folder, output[0], StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(ProcessRunner.SystemModulePath, output[0], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Path.GetDirectoryName(PowerShell), output[1], StringComparer.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => Setup.Chocolatey.ElevatedStart(@"C:\a&b\choco.exe", "upgrade x -y"));
    }

    [Fact]
    public void TheInstallersScriptStartIsPinned()
    {
        var psi = Setup.Installer.StartInfo(@"C:\x\SpotX-run.ps1");
        Assert.Equal(ProcessRunner.SystemModulePath, psi.Environment["PSModulePath"]);
        Assert.Contains("-NoProfile", psi.ArgumentList);
    }

    [Fact]
    public void TheCmdAndPs1PinsStopAPlantedModule()
    {
        using var planted = new PlantedModule();
        var dir = Directory.CreateDirectory(Path.Combine(planted.Folder, "scripts")).FullName;
        var cmd = Path.Combine(dir, "pinned.cmd");
        File.WriteAllText(cmd, "@echo off\r\n" + CmdPin + "\r\npowershell.exe " + Probe + "\r\n");
        var ps1 = Path.Combine(dir, "pinned.ps1");
        File.WriteAllText(ps1, "param([switch]$X)\r\n" + Ps1Pin + "\r\n$env:PSModulePath; Invoke-KosPlanted\r\n");

        var fromCmd = Inherited(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"\"{cmd}\"\"");
        var fromPs1 = Inherited(PowerShell, $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{ps1}\"");
        foreach (var output in new[] { fromCmd, fromPs1 })
        {
            Assert.DoesNotContain("PLANTED-RAN", output);
            Assert.Contains("Invoke-KosPlanted", output);
            Assert.DoesNotContain(planted.Folder, output.Split('\n')[0], StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The image's .cmd/.bat (what the Toolbox runs, what a user double-clicks, the first boot, the logon task).</summary>
    static IEnumerable<(string File, string[] Lines)> Batches() =>
        Directory.EnumerateFiles(Path.Combine(Repo(), "image", "src"), "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".cmd" or ".bat")
            .Select(f => (f, File.ReadAllLines(f)));

    static List<int> Starts(string[] lines) =>
        Enumerable.Range(0, lines.Length).Where(i => !NotCode(lines[i]) && Command.IsMatch(lines[i])).ToList();

    [Fact]
    public void EveryImageBatchThatStartsPowerShellPinsTheModulePathFirst()
    {
        var modules = Path.Combine(Repo(), @"image\src\ProgramData\TheKOS\bin\2\RunOnce");
        var problems = new List<string>();
        var checkedFiles = 0;
        foreach (var (file, lines) in Batches())
        {
            var starts = Starts(lines);
            if (starts.Count == 0) continue;
            checkedFiles++;
            var name = Path.GetRelativePath(Repo(), file);
            foreach (var i in starts.Where(i => !HasNoProfile(lines[i]))) problems.Add($"{name}:{i + 1}: no -NoProfile");
            foreach (var i in starts.Where(i => Regex.IsMatch(lines[i], @"(?i)\bsuperUser64\b") && !lines[i].Contains(SuperUserPin, StringComparison.Ordinal)))
                problems.Add($"{name}:{i + 1}: superUser's powershell (runs as SYSTEM) doesn't pin PSModulePath itself");
            foreach (var i in Enumerable.Range(0, lines.Length).Where(i => Regex.IsMatch(lines[i], @"(?i)\bpowerrun\b")))
                problems.Add($"{name}:{i + 1}: PowerRun is gone (superUser replaced it)");
            // RunOnce's modules are only called by RunOnce.cmd, which pins it for all of them (checked below).
            if (Path.GetDirectoryName(file) == modules) continue;
            var pin = Array.IndexOf(lines, CmdPin);
            if (pin < 0 || pin > starts[0]) problems.Add($"{name}: no {CmdPin} before line {starts[0] + 1}");
        }
        var runOnce = File.ReadAllLines(Path.Combine(Repo(), @"image\src\Windows\RunOnce.cmd"));
        var firstCall = Array.FindIndex(runOnce, l => Regex.IsMatch(l, @"(?i)^\s*call\b"));
        var runOncePin = Array.IndexOf(runOnce, CmdPin);
        if (runOncePin < 0 || runOncePin > firstCall) problems.Add("RunOnce.cmd: the pin is not before its first call (its modules count on it)");
        Assert.True(checkedFiles > 50, $"only {checkedFiles} scripts start powershell: the scan is broken");
        Assert.Empty(problems);
    }

    /// <summary>
    /// A .ps1 started elevated by something that doesn't pass our environment: it relaunches itself or another script through RunAs, it
    /// registers a task, or an Explorer verb in TheKOS_reg.reg starts it. Its first statement (after param) pins PSModulePath.
    /// </summary>
    [Fact]
    public void EveryScriptStartedElevatedWithoutOurEnvironmentPinsItself()
    {
        var thekos = Path.Combine(Repo(), @"image\src\ProgramData\TheKOS");
        var scripts = Directory.EnumerateFiles(Path.Combine(Repo(), "image", "src"), "*.ps1", SearchOption.AllDirectories).ToList();
        // first-boot.ps1 (a Run entry, not elevated) starts dotnet-runtime.ps1 through RunAs.
        var mustPin = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(thekos, "bin", "3", "dotnet-runtime.ps1") };
        foreach (var s in scripts)
        {
            var text = File.ReadAllText(s);
            if (Regex.IsMatch(text, @"(?i)-Verb[\s:]+['""]?RunAs") || Regex.IsMatch(text, @"(?i)schtasks(\.exe)?\s+/Create")) mustPin.Add(s);
        }
        var reg = File.ReadAllText(Path.Combine(thekos, @"bin\2\TheKOS_reg.reg"));
        foreach (Match m in Regex.Matches(reg, @"(?im)^.*powershell\.exe.*-File\s+\\""C:\\\\ProgramData\\\\TheKOS\\\\([^""]+?\.ps1)\\"".*$"))
            mustPin.Add(Path.Combine(thekos, m.Groups[1].Value.Replace(@"\\", @"\")));
        Assert.Contains(Path.Combine(thekos, @"bin\3\TakeOwnership.ps1"), mustPin);  // the Explorer verb and its own RunAs
        Assert.Contains(Path.Combine(thekos, @"bin\3\dotnet-runtime.ps1"), mustPin);  // first-boot.ps1 starts it through RunAs
        Assert.Contains(Path.Combine(thekos, @"bin\3\XHCI-IMOD-Interval.ps1"), mustPin); // its own SYSTEM task
        Assert.Contains(Path.Combine(thekos, @"Setup\3-Support\Services\ServiceBackupUI.ps1"), mustPin);

        var problems = new List<string>();
        foreach (var s in mustPin)
        {
            Assert.True(File.Exists(s), s);
            if (FirstStatementAfterParam(File.ReadAllLines(s)) is not { } first || !first.StartsWith(Ps1Pin, StringComparison.Ordinal))
                problems.Add(Path.GetRelativePath(Repo(), s));
        }
        Assert.Empty(problems);
    }

    static string? FirstStatementAfterParam(string[] lines)
    {
        var code = lines.Select(l => l.TrimStart('\uFEFF').Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        if (code.Count == 0) return null;
        if (!code[0].StartsWith("param", StringComparison.OrdinalIgnoreCase)) return code[0];
        var depth = 0;
        for (var i = 0; i < code.Count; i++)
        {
            depth += code[i].Count(c => c == '(') - code[i].Count(c => c == ')');
            if (depth == 0) return i + 1 < code.Count ? code[i + 1] : null;
        }
        return null;
    }

    [Fact]
    public void KosSetupPinsItForEveryPowerShellItStarts()
    {
        var iss = File.ReadAllText(Path.Combine(Repo(), @"installer\KOS-Setup.iss"));
        Assert.Contains("SetEnvironmentVariable('PSModulePath', ExpandConstant('{sys}\\WindowsPowerShell\\v1.0\\Modules'))", iss);
        foreach (var entry in new[] { "function InitializeSetup: Boolean;", "function InitializeUninstall: Boolean;" })
        {
            var body = iss[iss.IndexOf(entry, StringComparison.Ordinal)..];
            body = body[(body.IndexOf("begin", StringComparison.Ordinal) + 5)..];
            body = body[..body.IndexOf("\nend;", StringComparison.Ordinal)];
            var first = body.Split('\n').Select(l => l.Trim()).First(l => l.Length > 0 && l != "Result := True;");
            Assert.Equal("PinPowerShellModules;", first);
        }
        // Each start up to its first ";" (the PowerShell code inside has more, after -NoProfile).
        var starts = Regex.Matches(iss, @"powershell\.exe'\)[^;]*", RegexOptions.IgnoreCase).Select(m => m.Value).ToList();
        Assert.Equal(3, starts.Count);
        Assert.All(starts, l => Assert.Contains("-NoProfile", l));
        // The rename runs through superUser as SYSTEM: that command pins it itself, whatever environment it gets.
        Assert.Contains(@"'"" -NoProfile $env:PSModulePath=''' + ExpandConstant('{sys}\WindowsPowerShell\v1.0\Modules') + '''; Rename-Item", iss);
    }

    [Fact]
    public void EveryPowerShellStartInTheAppsIsPinned()
    {
        var problems = new List<string>();
        foreach (var dir in new[] { @"toolbox\src", @"governor\src", @"builder\src" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Repo(), dir), "*.cs", SearchOption.AllDirectories)
                         .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\")))
            {
                var text = File.ReadAllText(file);
                if (!text.Contains("powershell.exe", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Path.GetRelativePath(Repo(), file);
                // A start of its own (not through ProcessRunner) must set the pin in its environment.
                foreach (Match m in Regex.Matches(text, @"new ProcessStartInfo\((?:(?!;).)*?powershell\.exe(?:(?!;).)*;", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                    if (!m.Value.Contains("SystemModulePath", StringComparison.Ordinal)) problems.Add($"{name}: a ProcessStartInfo of powershell.exe without the pin");
                if (Regex.IsMatch(text, @"Process\.Start\(\s*(@?""[^""]*powershell|\w*[Pp]ower[Ss]hell\w*\s*,)", RegexOptions.IgnoreCase))
                    problems.Add($"{name}: Process.Start of powershell (no environment of its own)");
                // Every PowerShell command line skips the profile.
                foreach (Match m in Regex.Matches(text, @"""[^""\r\n]*-(Command|File|EncodedCommand)\b[^""\r\n]*"""))
                    if (m.Value.Trim('"').Contains(' ') && !m.Value.Contains("-NoProfile", StringComparison.Ordinal)) problems.Add($"{name}: {m.Value} without -NoProfile");
            }
        Assert.Empty(problems);
    }
}
