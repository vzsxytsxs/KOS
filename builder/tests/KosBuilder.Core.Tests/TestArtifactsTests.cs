using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: image\tests\test-artifacts.ps1 (what verify-iso.ps1 and check-release-iso.ps1 refuse in a released image) in a real Windows
/// PowerShell, on a temp folder as the Windows drive and a temporary HKCU key as the SOFTWARE hive.
/// </summary>
public class TestArtifactsTests : IDisposable
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory, _ => "the test checkout") ?? throw new InvalidOperationException("image\\building not found.");
    static string Tests => Path.GetFullPath(Path.Combine(Engine.Folder, "..", "tests"));
    readonly string _root = Directory.CreateTempSubdirectory("kos-artifacts-").FullName;
    readonly string _key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");

    public TestArtifactsTests()
    {
        // what a clean install has: Winlogon with AutoAdminLogon "0", a scheduled task tree without KosAgent
        using var w = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\Winlogon");
        w.SetValue("AutoAdminLogon", "0");
        w.SetValue("DefaultUserName", "someone");
        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\OtherTask").Dispose();
        Directory.CreateDirectory(Path.Combine(_root, @"Windows\System32\Tasks"));
    }

    public void Dispose()
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        Directory.Delete(_root, true);
    }

    async Task<string[]> Find(string accounts = "'jkhgx', 'Owner'", params string[] unattend)
    {
        var file = Path.Combine(_root, $"t-{Guid.NewGuid():N}.ps1");
        var list = string.Join(", ", unattend.Select(u => $"'{u}'"));
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Path.Combine(Tests, "test-artifacts.ps1")}}'
            $r = Find-TestArtifacts -Software 'HKCU:\{{_key}}' -Root '{{_root}}' -Accounts @({{accounts}}) -Unattend @({{list}})
            "count=$($r.Count)"
            $r | ForEach-Object { "found: $_" }
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(1), default);
        Assert.True(r.ExitCode == 0, r.Output);
        Assert.Contains("count=", r.Output);
        return r.Output.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("found: ")).Select(l => l[7..]).ToArray();
    }

    string Unattend(string name, string body)
    {
        var f = Path.Combine(_root, name);
        File.WriteAllText(f, $"""<?xml version="1.0" encoding="utf-8"?><unattend xmlns="urn:schemas-microsoft-com:unattend">{body}</unattend>""");
        return f;
    }

    [Fact]
    public async Task ACleanSystemHasNothing()
    {
        // KOS's real answer file only hides OOBE pages: shaped like it, it isn't a finding
        var kos = Unattend("autounattend.xml", "<settings pass=\"oobeSystem\"><component name=\"Microsoft-Windows-Shell-Setup\"><OOBE><HideEULAPage>true</HideEULAPage></OOBE></component></settings>");
        Assert.Empty(await Find(unattend: kos));
    }

    [Fact]
    public async Task TheAgentFolderAndItsTaskAreFound()
    {
        Directory.CreateDirectory(Path.Combine(_root, "kosagent"));
        File.WriteAllText(Path.Combine(_root, @"Windows\System32\Tasks\KosAgent"), "<Task/>");
        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\KosAgent").Dispose();
        var found = await Find();
        Assert.Equal(3, found.Length);
        Assert.Contains(found, f => f.Contains("kosagent"));
        Assert.Contains(found, f => f.Contains("KosAgent task file"));
        Assert.Contains(found, f => f.Contains("KosAgent scheduled task"));
    }

    [Fact]
    public async Task OfflineATestAccountIsFoundByItsProfile()
    {
        // an image has no account list: the profile folder and the ProfileList entry give a test account away
        Directory.CreateDirectory(Path.Combine(_root, @"Users\Tester"));
        using (var p = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\ProfileList\S-1-5-21-1-2-3-1001"))
            p.SetValue("ProfileImagePath", @"C:\Users\jkhg", Microsoft.Win32.RegistryValueKind.ExpandString);
        using (var p = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\ProfileList\S-1-5-21-1-2-3-1002"))
            p.SetValue("ProfileImagePath", @"C:\Users\Owner", Microsoft.Win32.RegistryValueKind.ExpandString);
        var found = await Find("");
        Assert.Equal(2, found.Length);
        Assert.Contains(found, f => f == "the profile folder of the test account tester");
        Assert.Contains(found, f => f == "the profile of the test account jkhg");
    }

    [Fact]
    public async Task TheAgentStartedByARunValueOrSetupCompleteIsFound()
    {
        using (var r = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key + @"\Microsoft\Windows\CurrentVersion\RunOnce"))
        {
            r.SetValue("Agent", @"powershell -File E:\Bootstrap.ps1");
            r.SetValue("Fine", @"C:\Windows\RunOnce.cmd");
        }
        Directory.CreateDirectory(Path.Combine(_root, @"Windows\Setup\Scripts"));
        File.WriteAllText(Path.Combine(_root, @"Windows\Setup\Scripts\SetupComplete.cmd"), @"xcopy E:\x C:\KosAgent\");
        var found = await Find();
        Assert.Equal(2, found.Length);
        Assert.Contains(found, f => f == @"the test agent in Microsoft\Windows\CurrentVersion\RunOnce\Agent");
        Assert.Contains(found, f => f == "the test agent in SetupComplete.cmd");
    }

    [Theory]
    [InlineData("1")]
    [InlineData(" 1")]
    [InlineData("yes")]
    public async Task AutomaticSignInIsFound(string value)
    {
        using (var w = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\Winlogon", true)!)
            w.SetValue("AutoAdminLogon", value);
        Assert.Contains(await Find(), f => f.StartsWith("automatic sign-in"));
    }

    [Fact]
    public async Task AStoredPasswordIsFoundEvenEmpty()
    {
        using (var w = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(_key + @"\Microsoft\Windows NT\CurrentVersion\Winlogon", true)!)
            w.SetValue("DefaultPassword", "");
        Assert.Contains(await Find(), f => f.Contains("DefaultPassword"));
    }

    [Theory]
    [InlineData("tester")]
    [InlineData("jkhg")]
    [InlineData("TESTER")]
    public async Task TheTestAccountsAreFound(string name) =>
        Assert.Contains(await Find($"'Owner', '{name}'"), f => f.Contains("test account"));

    [Theory]
    [InlineData("<settings pass=\"oobeSystem\"><component><AutoLogon><Enabled>true</Enabled></AutoLogon></component></settings>", "automatic sign-in in")]
    [InlineData("<settings><component><UserAccounts><LocalAccounts><LocalAccount><Name>tester</Name></LocalAccount></LocalAccounts></UserAccounts></component></settings>", "accounts or a password in")]
    [InlineData("<settings><component><x:AdministratorPassword xmlns:x=\"urn:a\"/></component></settings>", "accounts or a password in")]
    [InlineData("<settings><component><FirstLogonCommands><SynchronousCommand><CommandLine>powershell -File E:\\bootstrap.ps1</CommandLine></SynchronousCommand></FirstLogonCommands></component></settings>", "the test agent in")]
    public async Task AnAnswerFileThatSignsInMakesAccountsOrRunsTheAgentIsFound(string body, string expected)
    {
        var f = Unattend("unattend.xml", body);
        Assert.Contains(await Find(unattend: f), x => x.StartsWith(expected) && x.EndsWith("unattend.xml"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWrongHiveOrDriveIsAnErrorNotACleanResult(bool hive)
    {
        // a hive loaded under another name or an empty mount folder would otherwise find nothing and pass
        if (hive) Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_key + @"\Microsoft\Windows NT\CurrentVersion\Winlogon");
        else Directory.Delete(Path.Combine(_root, @"Windows\System32\Tasks"));
        var file = Path.Combine(_root, "t.ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Path.Combine(Tests, "test-artifacts.ps1")}}'
            $r = Find-TestArtifacts -Software 'HKCU:\{{_key}}' -Root '{{_root}}'
            "count=$($r.Count)"
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(1), default);
        Assert.NotEqual(0, r.ExitCode);
        Assert.DoesNotContain("count=", r.Output);
        Assert.Contains(hive ? "not a Windows SOFTWARE hive" : "not a Windows drive", r.Output);
    }

    [Fact]
    public async Task AnswerFilesAloneNeedNoHive()
    {
        var f = Unattend("autounattend.xml", "<settings><component><AutoLogon/></component></settings>");
        var file = Path.Combine(_root, "t.ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Path.Combine(Tests, "test-artifacts.ps1")}}'
            Find-TestArtifacts -UnattendOnly -Unattend @('{{f}}') | ForEach-Object { "found: $_" }
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(1), default);
        Assert.True(r.ExitCode == 0, r.Output);
        Assert.Contains("found: automatic sign-in in autounattend.xml", r.Output);
    }

    [Theory]
    [InlineData("check-release-iso.ps1")]
    [InlineData("verify-iso.ps1")]
    [InlineData("test-artifacts.ps1")]
    [InlineData("image-owners.ps1")]
    public async Task TheScriptsParseInWindowsPowerShell(string name)
    {
        // they only run elevated against an ISO or an installed system; a parse error ("$hive:") would show only there
        var file = Path.Combine(_root, "p.ps1");
        File.WriteAllText(file, $$"""
            $e = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile('{{Path.Combine(Tests, name)}}', [ref]$null, [ref]$e)
            "errors=$($e.Count)"; $e | ForEach-Object { "$($_.Extent.StartLineNumber): $($_.Message)" }
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(1), default);
        Assert.Contains("errors=0", r.Output);
    }

    [Fact]
    public void VerifyIsoFailsOnThemUnlessItRunsInATestVm()
    {
        // verify-iso.ps1 runs the check, a missing helper is a FAIL (not a silent pass), and only -TestVm turns findings into INFO
        var verify = File.ReadAllText(Path.Combine(Tests, "verify-iso.ps1"));
        Assert.Contains("[switch]$TestVm", verify);
        Assert.Contains("Find-TestArtifacts", verify);
        Assert.Contains("Write-Result 'FAIL' 'Test artifacts' \"not checked:", verify);
        Assert.Contains("$(if ($TestVm) { 'INFO' } else { 'FAIL' })", verify);
        Assert.Contains("Find-TestArtifacts", File.ReadAllText(Path.Combine(Tests, "check-release-iso.ps1")));
    }
}
