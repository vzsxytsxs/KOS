using System.Text.RegularExpressions;
using KosToolbox.Core.Setup;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The image's side of the first boot, read from the checkout (it runs only in a VM): the KOS apps the build copies are KOS Setup's parts, the
/// .NET runtime script downloads exactly the manifest's pinned file and checks it before it runs it, and the assistant opens from a Run entry
/// of the user, only after the post-setup restart, which RunOnce registers as its last module.
/// </summary>
public class FirstBootImageTests
{
    static string Image() => ImageImportTests.ImageRoot();
    static string Repo() => Path.GetFullPath(Path.Combine(Image(), ".."));
    static string Bin3(string name) => File.ReadAllText(Path.Combine(Image(), "src", "ProgramData", "TheKOS", "bin", "3", name));

    [Fact]
    public void TheImageCarriesEveryKosSetupApp_FromItsPublishFolder()
    {
        var iss = File.ReadAllText(Path.Combine(Repo(), "installer", "KOS-Setup.iss"));
        var setup = Regex.Matches(Regex.Match(iss, @"function PartExe\(Part: String\): String;.*?end;\s*end;", RegexOptions.Singleline).Value, @"'(\w+)': Result := '(\w+\.exe)'")
            .Select(m => $"{m.Groups[1].Value}={m.Groups[2].Value}").Order(StringComparer.Ordinal).ToList();
        var apps = File.ReadAllText(Path.Combine(Image(), "building", "kos-apps.ps1"));
        var image = Regex.Matches(Regex.Match(apps, @"\$KosApps = \[ordered\]@\{(.*?)\}").Groups[1].Value, @"(\w+) = '(\w+\.exe)'")
            .Select(m => $"{m.Groups[1].Value}={m.Groups[2].Value}").Order(StringComparer.Ordinal).ToList();
        Assert.Equal(5, setup.Count);
        Assert.Equal(setup, image);
        var step = File.ReadAllText(Path.Combine(Image(), "building", "steps", "install", "14-kos-apps.ps1"));
        Assert.Contains(@"Program Files\KOS\$part", step);
        Assert.Contains("throw \"Publish these first", step);   // a missing app stops the build
        Assert.Contains("/XF *.pdb", step);
        Assert.Contains("Get-MissingKosApps", File.ReadAllText(Path.Combine(Image(), "building", "preflight.ps1")));
    }

    [Fact]
    public void TheRuntimeScriptDownloadsTheManifestsPinnedFile_AndNothingElse()
    {
        var text = Bin3("dotnet-runtime.ps1");
        var entry = DownloadManifest.Require("dotnet-8");
        Assert.Equal(entry.Url, Regex.Match(text, @"(?m)^\$Url = '([^']+)'$").Groups[1].Value);
        Assert.Equal(entry.Sha256, Regex.Match(text, @"(?m)^\$Sha256 = '([0-9A-F]{64})'$").Groups[1].Value);
        Assert.Equal(entry.Size?.ToString(), Regex.Match(text, @"(?m)^\$Size = (\d+)$").Groups[1].Value);
        Assert.Equal(".NET", entry.Publisher);
        Assert.Equal([entry.Url!], Regex.Matches(text, "https?://[^\"'\\s)`]+").Select(m => m.Value).Distinct());
        // KOS Setup compares the runtime's signer name exactly: the release script's default must be the same one.
        var release = File.ReadAllText(Path.Combine(Repo(), "installer", "build-release.ps1"));
        Assert.Equal(entry.Publisher, Regex.Match(release, @"\[string\]\$RuntimeSigner = '([^']+)'").Groups[1].Value);
    }

    [Fact]
    public void TheRuntimeScriptChecksSizeAndHashBeforeItRunsTheInstaller_AndReadsTheRuntimeBack()
    {
        var text = Bin3("dotnet-runtime.ps1");
        var size = text.IndexOf("if ($length -ne $Size) { throw", StringComparison.Ordinal);
        var hash = text.IndexOf("if ($hash -ne $Sha256) { throw", StringComparison.Ordinal);
        var run = text.IndexOf("Start-Process -FilePath $file", StringComparison.Ordinal);
        Assert.True(size > 0 && hash > size && run > hash, $"size {size}, hash {hash}, run {run}");
        Assert.True(text.LastIndexOf("if (Test-Runtime) {", StringComparison.Ordinal) > run, "the runtime is read back after the installer");
        Assert.Contains("GetFolderPath('CommonApplicationData')", text); // not $env:ProgramData, which a user can set: this runs elevated
    }

    [Fact]
    public void TheAssistantOpensFromTheUsersRunEntry_OnlyAfterThePostSetupRestart_AndRunOnceRegistersItLast()
    {
        var text = Bin3("first-boot.ps1");
        Assert.Contains(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'", text);  // not RunOnce: Explorer would run it in RunOnce's own session, before the restart, and delete it
        Assert.DoesNotContain(@"CurrentVersion\RunOnce", text);
        var gate = text.IndexOf("if (-not $ready -or $boot -le [long]$ready) { exit 0 }", StringComparison.Ordinal);
        var start = text.IndexOf("Start-Process -FilePath $toolbox -ArgumentList '--first-boot'", StringComparison.Ordinal);
        var remove = text.LastIndexOf("Remove-ItemProperty -Path $runKey -Name 'KOSFirstBoot'", StringComparison.Ordinal);
        Assert.True(gate > 0 && start > gate && remove > start, $"gate {gate}, start {start}, remove {remove}");
        Assert.Contains("-Verb RunAs", text); // the runtime install asks for administrator; the assistant itself starts unelevated
        Assert.DoesNotContain("-Verb RunAs", text[start..]);

        var orch = File.ReadAllText(Path.Combine(Image(), "src", "Windows", "RunOnce.cmd"));
        var modules = Regex.Matches(orch, @"RunOnce\\(\d\d-[a-z0-9-]+)\.cmd").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal("84-first-boot", modules[^1]);
        var module = File.ReadAllText(Path.Combine(Image(), "src", "ProgramData", "TheKOS", "bin", "2", "RunOnce", "84-first-boot.cmd"));
        Assert.Contains(@"KosEngine.exe"" --setup sign-in on", module);
        Assert.Contains(@"dotnet-runtime.ps1"" -Install", module);
        Assert.Contains(@"first-boot.ps1"" -Register", module);
    }
}
