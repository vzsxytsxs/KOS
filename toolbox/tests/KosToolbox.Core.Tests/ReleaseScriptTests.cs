using System.Diagnostics;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// installer\build-release.ps1 never signs with a key it wasn't given: -SigningKey has no default, and the script stops on its first
/// statements without one. The script itself is never run here (it would build a release): its parameters and its leading key checks
/// are taken from its syntax tree and only those run, with a throwaway key file in a temp folder.
/// </summary>
public sealed class ReleaseScriptTests
{
    static string Script() => Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "installer", "build-release.ps1");

    /// <summary>The param block plus the statements at the top of the script that look at $SigningKey, run with <paramref name="args"/>.</summary>
    static string RunKeyChecks(string args)
    {
        var script =
            "$ast = [Management.Automation.Language.Parser]::ParseFile('" + Script() + "', [ref]$null, [ref]$null); " +
            "$key = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'SigningKey' }; " +
            "Write-Output ('default: ' + [bool]$key.DefaultValue); " +
            "$checks = @(); foreach ($s in $ast.EndBlock.Statements) { if ($s.Extent.Text -notmatch '\\$SigningKey') { break }; $checks += $s.Extent.Text }; " +
            "Write-Output ('checks: ' + $checks.Count); " +
            "$sb = [scriptblock]::Create($ast.ParamBlock.Extent.Text + [Environment]::NewLine + ($checks -join [Environment]::NewLine)); " +
            "try { & $sb " + args + "; Write-Output 'passed' } catch { Write-Output ('stopped: ' + $_.Exception.Message) }";
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)))
        { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        psi.Environment.Remove("PSModulePath");
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000));
        return output;
    }

    /// <summary>Runs, alone, the script's statements whose text matches <paramref name="pattern"/>, after <paramref name="setup"/>; returns what they output or the error.</summary>
    static string RunStatements(string pattern, string setup)
    {
        var script =
            "$ast = [Management.Automation.Language.Parser]::ParseFile('" + Script() + "', [ref]$null, [ref]$null); " +
            "$picked = @($ast.EndBlock.Statements | Where-Object { $_.Extent.Text -match '" + pattern.Replace("'", "''") + "' } | ForEach-Object { $_.Extent.Text }); " +
            "Write-Output ('picked: ' + $picked.Count); " +
            "try { " + setup + "; . ([scriptblock]::Create($picked -join [Environment]::NewLine)); Write-Output ($ini -join '|') } catch { Write-Output ('stopped: ' + $_.Exception.Message) }";
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)))
        { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        psi.Environment.Remove("PSModulePath");
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000));
        return output;
    }

    [Fact]
    public void TheManifestCarriesAnExpiryTheToolboxAccepts_AndAnOutOfRangeValidityStops()
    {
        var output = RunStatements(@"^\$ini = @\('\[release\]'", "$Version = '2026.12.7'; $ValidDays = 10");
        Assert.Contains("picked: 1", output);
        var expected = DateTime.Now.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("[release]|version=2026.12.7|expires=" + expected + "|", output);
        var line = output[output.IndexOf("[release]", StringComparison.Ordinal)..].Split('\n')[0].Trim();
        var parsed = KosToolbox.Core.Update.ReleaseManifest.Parse(System.Text.Encoding.ASCII.GetBytes(
            line.Replace("|", "\n") + "\n[installer]\nfile=KOS-Setup.exe\nsha256=" + new string('a', 64) + "\nsize=1\n"));
        Assert.Equal(DateOnly.ParseExact(expected, "yyyy-MM-dd"), parsed.Expires);
        foreach (var days in new[] { 0, 731 })
            Assert.Contains("stopped: -ValidDays must be 1 to 730", RunStatements(@"^if \(\$ValidDays", "$ValidDays = " + days));
        Assert.Contains("picked: 1", RunStatements(@"^if \(\$ValidDays", "$ValidDays = 365"));
        Assert.DoesNotContain("stopped", RunStatements(@"^if \(\$ValidDays", "$ValidDays = 365"));
    }

    [Fact]
    public void WithoutSigningKeyTheScriptStopsFirst_AndThereIsNoDefaultKey()
    {
        var output = RunKeyChecks("");
        Assert.Contains("default: False", output);   // no path to the release key (or any key) as a default
        Assert.DoesNotContain("checks: 0", output);   // the checks are the first statements, before anything is read or built
        Assert.Contains("stopped: -SigningKey is required", output);
        Assert.Contains("Nothing was built.", output);
    }

    [Fact]
    public void AKeyFileThatIsntThereStops_AndAGivenTestKeyPasses()
    {
        var dir = Directory.CreateTempSubdirectory("kos-release-key-");
        try
        {
            var missing = Path.Combine(dir.FullName, "missing.isprivatekey");
            Assert.Contains("stopped: -SigningKey: there is no key file at " + missing, RunKeyChecks($"-SigningKey '{missing}'"));
            var key = Path.Combine(dir.FullName, "test.isprivatekey");
            File.WriteAllText(key, "a throwaway test key: only its presence is checked here");
            Assert.Contains("passed", RunKeyChecks($"-SigningKey '{key}'"));
        }
        finally { dir.Delete(true); }
    }
}
