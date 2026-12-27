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
    [Fact]
    public void AFailedFirstBootStart_EndsTheToolboxEvenWhenItsDialogFails()
    {
        // ShowFirstBootAsync isn't awaited: a throw from the dialog in its catch would be lost and leave a process with no window holding the
        // single-instance lock. The shutdown sits in a finally around the dialog (App.xaml.cs can't run in a test; its shape is read).
        var app = File.ReadAllText(Path.Combine(Repo(), "toolbox", "src", "KosToolbox", "App.xaml.cs"));
        var start = app.IndexOf("Task ShowFirstBootAsync(", StringComparison.Ordinal);
        var body = app[start..app.IndexOf("void ShowMain(", start, StringComparison.Ordinal)];
        var shutdown = Regex.Match(body, @"try \{ Dialog\.Show\([^\n]+\); \}\s*finally \{ if \(MainWindow is not \{ IsVisible: true \}\) Shutdown\(1\); \}");
        Assert.True(shutdown.Success, "the first-boot catch must shut down in a finally around Dialog.Show");
        Assert.Single(Regex.Matches(body, @"Dialog\.Show\("));
    }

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
        Assert.Equal(8, setup.Count); // toolbox, governor, engine, firewall, builder, photos, video, tasks (KOS Equalizer is the toolbox's tab since Phase 17)
        Assert.Equal(setup, image);
        var step = File.ReadAllText(Path.Combine(Image(), "building", "steps", "install", "14-kos-apps.ps1"));
        Assert.Contains(@"Program Files\KOS\$part", step);
        Assert.Contains("throw \"Publish these first", step);   // a missing app stops the build
        Assert.Contains("/XF *.pdb", step);
        Assert.True(step.IndexOf("Assert-NoLinkInPath $dest", StringComparison.Ordinal) is var guard && guard > 0 && guard < step.IndexOf("robocopy", StringComparison.Ordinal),
            "no link on the way into the image before the copy");
        Assert.Contains("Get-MissingKosApps", File.ReadAllText(Path.Combine(Image(), "building", "preflight.ps1")));
    }

    [Fact]
    public void TheGameRuntimesScriptInstallsEveryRuntimeTheAssistantKnows_WithTheCatalogsPinsAndSwitches()
    {
        var text = Bin3("game-runtimes.ps1");
        var rows = Regex.Matches(text, @"(?m)^    @\{ Id = '([^']+)'; Name = '([^']*)'; Arguments = @\(([^)]*)\); Url = '([^']+)'; Sha256 = '([0-9A-F]{64})'; Size = (\d+) \}\r?$");
        Assert.Equal(FirstBoot.Runtimes.Order(StringComparer.Ordinal), rows.Select(r => r.Groups[1].Value).Order(StringComparer.Ordinal));
        foreach (Match r in rows)
        {
            var entry = DownloadManifest.Require(r.Groups[1].Value);
            Assert.Equal((entry.Url, entry.Sha256, entry.Size?.ToString(), "Microsoft Corporation"), (r.Groups[4].Value, r.Groups[5].Value, r.Groups[6].Value, entry.Publisher));
            var app = SetupCatalog.Find(entry.Id)!;
            Assert.Equal(app.Arguments, Regex.Matches(r.Groups[3].Value, "'([^']*)'").Select(m => m.Groups[1].Value));
            if (app.DetectFile is null) Assert.Equal(app.Detect[0], r.Groups[2].Value);
        }
        // nothing runs before the hash and Microsoft's signature; DirectX's inner setup is checked too
        var hash = text.IndexOf("if ($hash -ne $p.Sha256)", StringComparison.Ordinal);
        var signed = text.IndexOf("Test-Signer $file", hash, StringComparison.Ordinal);
        var firstRun = text.IndexOf("Start-Process -FilePath $file", StringComparison.Ordinal);
        Assert.True(hash > 0 && signed > hash && firstRun > signed);
        Assert.True(text.LastIndexOf("Test-Signer $file", StringComparison.Ordinal) < text.LastIndexOf("Start-Process -FilePath $file", StringComparison.Ordinal));
        Assert.Contains(@"game-runtimes.ps1"" -Install", File.ReadAllText(Path.Combine(Image(), "src", "ProgramData", "TheKOS", "bin", "2", "RunOnce", "84-first-boot.cmd")));
        Assert.Contains("-AtSignIn", Bin3("first-boot.ps1"));
        // installers unpack into the protected folder, never the user's TEMP; at sign-in nothing is elevated before the user says yes
        var folder = text.IndexOf("CreateDirectory($dir, $acl)", StringComparison.Ordinal);
        var temp = text.IndexOf("$env:TEMP = $env:TMP =", StringComparison.Ordinal);
        Assert.True(folder > 0 && temp > folder && firstRun > temp);
        var no = text.IndexOf("if ($answer -ne 'Yes') { Remove-ItemProperty", StringComparison.Ordinal);
        Assert.True(no > 0 && text.IndexOf("-Verb RunAs", StringComparison.Ordinal) > no);
    }

    [Theory]
    [InlineData("vc14-x64", "Microsoft Visual C++ v14 Redistributable (x64) - 14.52.37025", true)]
    [InlineData("vc14-x64", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810", true)]
    [InlineData("vc14-x64", "Microsoft Visual C++ v14 Redistributable (x86) - 14.52.37025", false)]
    [InlineData("vc14-x86", "Microsoft Visual C++ 2015-2022 Redistributable (x86) - 14.40.33810", true)]
    [InlineData("vc14-x86", "Microsoft Visual C++ v14 Redistributable (x64) - 14.52.37025", false)]
    public void TheVersion14RuntimeOfOneArchitectureIsNotTakenForTheOther(string id, string installed, bool same) =>
        Assert.Equal(same, Regex.IsMatch(installed, SetupCatalog.Find(id)!.Detect[0]));

    [Fact]
    public void TheRuntimeScriptDownloadsTheManifestsPinnedFile_AndNothingElse()
    {
        var text = Bin3("dotnet-runtime.ps1");
        var entry = DownloadManifest.Require("dotnet-8");
        Assert.Equal(entry.Url, Regex.Match(text, @"(?m)^\$Url = '([^']+)'$").Groups[1].Value);
        Assert.Equal(entry.Sha256, Regex.Match(text, @"(?m)^\$Sha256 = '([0-9A-F]{64})'$").Groups[1].Value);
        Assert.Equal(entry.Size?.ToString(), Regex.Match(text, @"(?m)^\$Size = (\d+)$").Groups[1].Value);
        Assert.Equal(".NET", entry.Publisher);
        Assert.Equal(entry.Publisher, Regex.Match(text, @"(?m)^\$Signer = '([^']+)'").Groups[1].Value);
        Assert.Equal([entry.Url!], Regex.Matches(text, "https?://[^\"'\\s)`]+").Select(m => m.Value).Distinct());
        // KOS Setup compares the runtime's signer name exactly: the release script's default must be the same one.
        var release = File.ReadAllText(Path.Combine(Repo(), "installer", "build-release.ps1"));
        Assert.Equal(entry.Publisher, Regex.Match(release, @"\[string\]\$RuntimeSigner = '([^']+)'").Groups[1].Value);
    }

    [Fact]
    public void TheRuntimeScriptChecksSizeHashAndSignerBeforeItRunsTheInstaller_AndReadsTheRuntimeBack()
    {
        var text = Bin3("dotnet-runtime.ps1");
        var size = text.IndexOf("if ($length -ne $Size) { throw", StringComparison.Ordinal);
        var hash = text.IndexOf("if ($hash -ne $Sha256) { throw", StringComparison.Ordinal);
        var signer = text.IndexOf("if ($signature.Status -ne 'Valid' -or $signerName -cne $Signer) { throw", StringComparison.Ordinal);
        var run = text.IndexOf("Start-Process -FilePath $file", StringComparison.Ordinal);
        Assert.True(size > 0 && hash > size && signer > hash && run > signer, $"size {size}, hash {hash}, signer {signer}, run {run}");
        // The folder it runs from is new, made in a TheKOS that is no link and owned by SYSTEM or Administrators, born owned by Administrators with a
        // protected ACL; it is removed without recursion (a link planted in it is never followed).
        var link = text.IndexOf("if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw", StringComparison.Ordinal);
        var parentOwner = text.IndexOf("if ($parentOwner -notin 'S-1-5-18', 'S-1-5-32-544') { throw", StringComparison.Ordinal);
        Assert.True(link > 0 && parentOwner > link, $"link {link}, parent owner {parentOwner}");
        Assert.Contains("$dir = Join-Path $theKos ('dotnet-' + [guid]::NewGuid()", text);
        Assert.DoesNotContain("-Recurse", text);
        Assert.Contains("[IO.Directory]::Delete($dir, $false)", text);
        var fresh = text.IndexOf("[guid]::NewGuid()", StringComparison.Ordinal);
        var born = text.IndexOf("[void][IO.Directory]::CreateDirectory($dir, $acl)", StringComparison.Ordinal);
        var owner = text.IndexOf("if ($owner -ne 'S-1-5-32-544') { throw", StringComparison.Ordinal);
        Assert.True(fresh > 0 && born > parentOwner && owner > born && size > owner, $"fresh {fresh}, born {born}, owner {owner}, size {size}");
        Assert.Contains("$acl.SetAccessRuleProtection($true, $false)", text);
        Assert.True(text.LastIndexOf("if (Test-Runtime) {", StringComparison.Ordinal) > run, "the runtime is read back after the installer");
        Assert.Contains("GetFolderPath('CommonApplicationData')", text); // not $env:ProgramData, which a user can set: this runs elevated
    }

    [Fact]
    public void TheAssistantOpensFromTheUsersRunEntry_OnlyAfterThePostSetupRestart_AndRunOnceRegistersItLast()
    {
        var text = Bin3("first-boot.ps1");
        Assert.Contains(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'", text);  // not RunOnce: Explorer would run it in RunOnce's own session, before the restart, and delete it
        Assert.DoesNotContain(@"CurrentVersion\RunOnce", text);
        // System32's powershell.exe, never one found through PATH: named once, then used through $ps in its five places.
        Assert.Contains(@"$ps = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "powershell\\.exe", RegexOptions.IgnoreCase));
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(text, @"(-Value ""`""\$ps`"" |& \$ps |Start-Process \$ps )").Count);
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
        // The image copies KOS Photos' folder without KOS Setup: its "Open with" entries and Start menu shortcut are written here, by the app itself.
        Assert.Contains(@"KOS\photos\KosPhotos.exe"" --register", module);
        Assert.Contains(@"KOS\video\KosVideo.exe"" --register", module);
        Assert.Contains(@"KOS\tasks\KosTasks.exe"" --register", module);
    }

    [Fact]
    public void RegisteringTheFirstBoot_KeepsTheValuesOtherModulesWroteInTheKosKey()
    {
        // ISO 20261212: New-Item -Force on an existing registry key recreates it empty, so 84-first-boot -Register wiped currentver, Profile and
        // forceDisableWup that earlier RunOnce modules wrote. Run first-boot's -Register block against a test key of HKCU that holds a value.
        var sub = @"Software\KosTests\" + Guid.NewGuid().ToString("N");
        var key = @"HKCU:\" + sub;
        var register = Regex.Match(Bin3("first-boot.ps1"), @"(?ms)^if \(\$Register\) \{\r?\n(.*?)^    exit 0").Groups[1].Value;
        Assert.NotEmpty(register);
        string RunAgainstKey(string code) => ImageLanguageTests.Run(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
                $"$ErrorActionPreference = 'Stop'; $kosKey = '{key}'; $runKey = '{key}-run'; $ps = 'ps'; $here = 'here'; " +
                $"New-Item -Path $runKey -Force | Out-Null; New-Item -Path $kosKey -Force | Out-Null; Set-ItemProperty -Path $kosKey -Name currentver -Value 'kept'\n{code}\n" +
                "(Get-ItemProperty -Path $kosKey).currentver")));
        try
        {
            Assert.Equal("kept", RunAgainstKey(register).Split('\n')[^1].Trim());
            Assert.NotNull(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(sub)!.GetValue("FirstBootReady"));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(sub + "-run", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void AToolboxPublishedAsATestBuild_StopsTheImageBuild()
    {
        var root = Directory.CreateTempSubdirectory("kos-apps-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "installer"));
            var key = File.ReadAllText(Path.Combine(Repo(), "installer", "kos-release.ispublickey"));
            File.WriteAllText(Path.Combine(root, "installer", "kos-release.ispublickey"), key);
            var keyId = Regex.Match(key, @"(?m)^key-id (\S+)").Groups[1].Value;
            var exe = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "toolbox", "publish", "win-x64")).FullName, "KosToolbox.exe");
            string? Problem()
            {
                var script = ". '" + Path.Combine(Image(), "building", "kos-apps.ps1").Replace("'", "''") + "'; $KosAppsRoot = '" + root.Replace("'", "''") + "'; Get-KosTestBuildProblem";
                var (exit, stdout, stderr) = IssPowershell.Run(script, root);
                Assert.True(exit == 0, stderr);
                return stdout.Trim() is { Length: > 0 } s ? s : null;
            }
            byte[] Build(string? testSwitch, bool releaseKey) =>
                [.. new byte[64], .. System.Text.Encoding.Unicode.GetBytes(testSwitch ?? "--first-boot"), .. new byte[2], // UTF-16 at an even offset, as in the exe
                 .. System.Text.Encoding.Latin1.GetBytes(releaseKey ? keyId : "another-key"), .. new byte[64]];
            Assert.Null(Problem()); // not published: the missing-app check says so
            File.WriteAllBytes(exe, Build(null, releaseKey: true));
            Assert.Null(Problem());
            foreach (var testSwitch in new[] { "KOS_UPDATE_SOURCE", "--update-test", "--tweak-harness", "--kos-check" })
            {
                File.WriteAllBytes(exe, Build(testSwitch, releaseKey: true));
                Assert.Contains("is a test build (it contains " + testSwitch, Problem());
            }
            File.WriteAllBytes(exe, Build(null, releaseKey: false));
            Assert.Contains("does not embed the KOS release key", Problem());
            var step = File.ReadAllText(Path.Combine(Image(), "building", "steps", "install", "14-kos-apps.ps1"));
            var guard = step.IndexOf("if ($testBuild = Get-KosTestBuildProblem) { throw $testBuild }", StringComparison.Ordinal);
            Assert.True(guard >= 0 && guard < step.IndexOf("robocopy", StringComparison.Ordinal), $"the install step's guard (at {guard}) must come before the copy");
            Assert.Contains("elseif ($testBuild = Get-KosTestBuildProblem) { Add-Check 'apps' 'fail' $testBuild }", File.ReadAllText(Path.Combine(Image(), "building", "preflight.ps1")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
